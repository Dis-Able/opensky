"""Estimate photographic black levels and build masks centred on catalogued clusters."""
import argparse
from pathlib import Path

import numpy as np
from PIL import Image

from PrepareCalibratedPlates import locate


# Use the physical centres of both members in each wide field. The diameter
# overrides cover loose halos underestimated by the catalog, such as NGC 3532.
CLUSTERS = {
    "M7": (("M7", 22),),
    "M13": (("M13", 17),),
    "M4": (("M4", 28),),
    "M11": (("M11", 15),),
    "M22": (("M22", 13),),
    "NGC104": (("NGC104", 30),),
    "NGC3532": (("NGC3532", 25),),
    "NGC4755": (("NGC4755", 9),),
    "NGC5139": (("NGC5139", 33),),
    "DoublePerseus": (("NGC869", 19), ("NGC884", 17)),
    "M46M47": (("M46", 30), ("M47", 26)),
    "M35": (("M35", 35), ("NGC2158", 10)),
    "M44": (("M44", 95),),
    "M39": (("M39", 35),),
    "M36": (("M36", 16),),
    "M37": (("M37", 28),),
    "M38": (("M38", 26), ("NGC1907", 9)),
    "M6": (("M6", 27),),
    "IC2602": (("IC2602", 70),),
    "IC2391": (("IC2391", 50),),
    "NGC3293": (("NGC3293", 12),),
    "NGC2516": (("NGC2516", 43),),
    "M41": (("M41", 45),),
    "M34": (("M34", 39),),
    "M48": (("M48", 55),),
    "M50": (("M50", 25),),
    "M93": (("M93", 21),),
    "M23": (("M23", 33),),
    "M25": (("M25", 43),),
    "NGC2451": (("NGC2451", 48),),
    "NGC2547": (("NGC2547", 31),),
    "NGC2477": (("NGC2477", 36),),
    "NGC457": (("NGC457", 20),),
    "NGC663": (("NGC663", 23),),
    "NGC6633": (("NGC6633", 42),),
    "IC4756": (("IC4756", 62),),
    "M3": (("M3", 18),),
    "M5": (("M5", 22),),
    "M15": (("M15", 19),),
    "M55": (("M55", 22),),
    "NGC2362": (("NGC2362", 14),),
    "IC4665": (("IC4665", 66),),
}
NEAR_INFRARED = {"M8", "B33", "NGC104", "NGC3372"}
NARROWBAND = {"NGC6992", "NGC6960"}
REFLECTION = {"M45", "M78", "M20"}
LUMINANCE = np.array([.2126, .7152, .0722], dtype=np.float32)


def read_positions(path):
    positions = {}
    for line in path.read_text(encoding="utf-8").splitlines():
        identifier, messier, _, ra, dec, *_ = line.split("\t")
        point = (float(ra), float(dec))
        positions[identifier] = point
        if messier:
            positions[messier] = point
    return positions


def analyse(path):
    with Image.open(path) as image:
        rgb = np.asarray(image.convert("RGB"), dtype=np.float32) / 255
    rgb = np.where(rgb <= .04045, rgb / 12.92, ((rgb + .055) / 1.055) ** 2.4)
    h, w = rgb.shape[:2]
    y, x = np.ogrid[:h, :w]
    radius = np.maximum(abs(2 * (x + .5) / w - 1), abs(2 * (y + .5) / h - 1))
    edge = (radius > .68) & (radius < .93)
    # Ignore padded black borders when estimating the actual photographed sky.
    background = rgb[edge & (rgb.max(axis=2) > .0004)]
    if len(background) < 500:
        return (0., 0., 0., .0014, 1.)
    black = np.clip(np.quantile(background, .26, axis=0) * .9, 0, .13)
    residual = np.maximum(rgb - black, 0) @ LUMINANCE
    noise = float(np.clip(np.quantile(residual[edge], .39) * .8, .0012, .045))
    white = float(np.quantile(residual[radius < .89], .997))
    exposure = float(np.clip(.44 / max(white, .1), .68, 2.05))
    return (*black, noise, exposure)


def cluster_regions(code, geometry, positions):
    if code not in CLUSTERS:
        return [0.] * 8
    row = geometry[code]
    regions = []
    for identifier, diameter in CLUSTERS[code]:
        uv = locate(*positions[identifier], row)
        if uv is None or any(value < 0 or value > 1 for value in uv):
            raise ValueError(f"{identifier} is outside its photographic field {code}")
        regions.extend((*uv, row[2] / (diameter * .5), row[3] / (diameter * .5)))
    return regions + [0.] * (8 - len(regions))


def build(plates, updates, geometry_path, catalog, output):
    photos = {path.stem.removesuffix("Preview"): path for path in plates.glob("*Preview.jpg")}
    if updates:
        photos.update((path.stem.removesuffix("Preview"), path) for path in updates.glob("*Preview.jpg"))
    positions = read_positions(catalog)
    geometry = {}
    for line in geometry_path.read_text(encoding="utf-8").splitlines():
        code, *row = line.split("\t")
        geometry[code] = tuple(map(float, row))

    rows = []
    for code, path in sorted(photos.items()):
        regions = cluster_regions(code, geometry, positions)
        color = .37 if code in NEAR_INFRARED else .53 if code in CLUSTERS or code in NARROWBAND else .72 if code in REFLECTION else .64
        values = (*analyse(path), color, *regions)
        rows.append("\t".join((code, *(f"{value:.6f}" for value in values))))
    output.write_text("\n".join(rows) + "\n", encoding="utf-8")
    print(f"Prepared appearance for {len(rows)} photographic fields.")


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("plates", type=Path)
    parser.add_argument("geometry", type=Path)
    parser.add_argument("catalog", type=Path)
    parser.add_argument("output", type=Path)
    parser.add_argument("--updates", type=Path)
    args = parser.parse_args()
    build(args.plates, args.updates, args.geometry, args.catalog, args.output)
