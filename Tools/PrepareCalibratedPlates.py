"""Import calibrated AVM or CDS HiPS2FITS plates and match bright photo stars."""
import argparse
import math
from pathlib import Path
import re
from shutil import copyfile
import xml.etree.ElementTree as ET

import numpy as np
from PIL import Image

PLATES = ("M42", "M45", "M1", "M20", "EagleOmega", "ScorpiusNebulae",
          "NGC2237", "NGC6992", "NGC6960", "NGC7000")
DETAIL_PLATES = {"M31", "EagleOmega"}
RDF = "{http://www.w3.org/1999/02/22-rdf-syntax-ns#}"


def avm(path):
    packet = re.search(rb"<x:xmpmeta.*?</x:xmpmeta>", path.read_bytes(), re.S)
    node = next(item for item in ET.fromstring(packet[0]).iter()
                if any(key.endswith("}Spatial.CoordsystemProjection") for key in item.attrib))
    ns = next(key.split("}")[0] + "}Spatial." for key in node.attrib
              if key.endswith("}Spatial.CoordsystemProjection"))
    if node.attrib[ns + "CoordsystemProjection"] != "TAN":
        raise ValueError(f"{path.stem}: the source image needs TAN astrometry")

    def vector(field):
        return [float(item.text) for item in node.find(ns + field).iter(RDF + "li")]

    a, d = vector("ReferenceValue")
    w, h = vector("ReferenceDimension")
    dx, dy = vector("Scale")
    x, y = vector("ReferencePixel")
    roll = float(node.attrib[ns + "Rotation"])
    return (a, d, abs(w * dx * 60), abs(h * dy * 60), roll,
            (x - .5) / w, (y - .5) / h, 1 if dx < 0 else -1, 1 if dy > 0 else -1)


def survey_wcs(image):
    """Read the axis-aligned FITS WCS stored in the CDS JPEG comment."""
    comment = image.info.get("comment", b"")
    if not comment.startswith(b"WCSAXES"):
        return None
    fields = {}
    for offset in range(0, len(comment), 80):
        card = comment[offset:offset + 80].decode("ascii")
        key = card[:8].strip()
        if key == "END":
            break
        if card[8:10] == "= ":
            fields[key] = card[10:].split("/", 1)[0].strip().strip("'").strip()
    if (fields.get("WCSAXES"), fields.get("CTYPE1"), fields.get("CTYPE2"),
            fields.get("CUNIT1"), fields.get("CUNIT2"), fields.get("RADESYS")) != (
            "2", "RA---TAN", "DEC--TAN", "deg", "deg", "ICRS"):
        raise ValueError("The CDS source needs an ICRS TAN WCS in degrees.")
    if any(re.fullmatch(r"(?:PC|CD|PV|PS)\d+_\d+|CROTA\d+", key) for key in fields):
        raise ValueError("A rotated or distorted CDS source is unsupported.")
    w, h = image.size
    a, d, dx, dy, x, y = (float(fields[key]) for key in
                           ("CRVAL1", "CRVAL2", "CDELT1", "CDELT2", "CRPIX1", "CRPIX2"))
    if not all(map(math.isfinite, (a, d, dx, dy, x, y))) or dx == 0 or dy == 0:
        raise ValueError("Invalid coordinate or pixel scale in the CDS WCS.")
    return (a, d, abs(w * dx * 60), abs(h * dy * 60), 0.,
            (x - .5) / w, (y - .5) / h, 1 if dx < 0 else -1, 1 if dy > 0 else -1)


def locate(ra, dec, calibration):
    """Project a J2000 position to normalized FITS image coordinates (origin at bottom left)."""
    a, d, width, height, roll, ox, oy, sign_x, sign_y = calibration
    ra_delta = math.radians(ra - a)
    d, declination, roll = map(math.radians, (d, dec, roll))
    denominator = math.sin(d) * math.sin(declination) + math.cos(d) * math.cos(declination) * math.cos(ra_delta)
    if denominator <= 0:
        return None
    east = math.cos(declination) * math.sin(ra_delta) / denominator
    north = (math.cos(d) * math.sin(declination) - math.sin(d) * math.cos(declination) *
             math.cos(ra_delta)) / denominator
    x = (-east * math.cos(roll) - north * math.sin(roll)) * sign_x
    y = (-east * math.sin(roll) + north * math.cos(roll)) * sign_y
    return ox + math.degrees(x) * 60 / width, oy + math.degrees(y) * 60 / height


def match_star(image, x, y, radius):
    h, w = image.shape
    xx, yy = round(x * w - .5), round((1 - y) * h - .5)
    padding = max(12, radius * 3)
    if not (padding <= xx < w - padding and padding <= yy < h - padding):
        return None
    cutout = image[yy-radius:yy+radius+1, xx-radius:xx+radius+1]
    gy, gx = np.ogrid[-radius:radius+1, -radius:radius+1]
    distance = np.hypot(gx, gy)
    # Prefer the peak closest to the catalogue direction. Reject diffuse bright patches.
    fitness = np.where(distance <= radius, cutout - 0.12 * distance / radius, -1)
    dy, dx = np.unravel_index(np.argmax(fitness), fitness.shape)
    peak = float(cutout[dy, dx])
    cx = xx + dx - radius
    cy = yy + dy - radius
    ring = max(10, radius * 2)
    surrounding = image[yy-ring:yy+ring+1, xx-ring:xx+ring+1]
    background = np.percentile(surrounding, 40)
    central = image[cy-2:cy+3, cx-2:cx+3].mean()
    if peak < .43 or (peak - background < .07 and central < .91):
        return None
    return float(distance[dy, dx])


def isolate_andromeda(image):
    """Feather out photographic foreground around M31, retaining both companion galaxies."""
    width, height = image.size
    yy, xx = np.ogrid[:height, :width]
    xx, yy = xx / width, yy / height
    dx, dy = xx - .508, (yy - .497) * height / width
    roll = math.radians(50)
    major = dx * math.cos(roll) + dy * math.sin(roll)
    minor = -dx * math.sin(roll) + dy * math.cos(roll)
    disk = np.hypot(major / .28, minor / .082)
    companion = np.hypot((xx - .579) / .032, (yy - .386) / .073)
    feather = np.clip((1.16 - np.minimum(disk, companion)) / .46, 0, 1)
    weight = feather * feather * (3 - 2 * feather)
    pixels = np.asarray(image)
    return Image.fromarray(np.rint(pixels * weight[..., None]).astype(np.uint8))


def crop_field(image, calibration, field_arcminutes):
    """Crop around the FITS reference pixel and carry its TAN calibration to the new image."""
    ra, dec, width, height, roll, ox, oy, sx, sy = calibration
    w, h = image.size
    crop_w = min(w, round(w * field_arcminutes / width))
    crop_h = min(h, round(h * field_arcminutes / height))
    left = min(w - crop_w, max(0, round(w * ox - crop_w / 2)))
    top = min(h - crop_h, max(0, round(h * (1 - oy) - crop_h / 2)))
    image = image.crop((left, top, left + crop_w, top + crop_h))
    return image, (ra, dec, width * crop_w / w, height * crop_h / h, roll,
                   (ox * w - left) / crop_w, (oy * h - (h - top - crop_h)) / crop_h, sx, sy)


def save_detail(image, output):
    detail = image.copy()
    detail.thumbnail((1536, 1536), Image.Resampling.LANCZOS)
    detail.save(output, quality=92, subsampling=0)


def install_survey_details(originals, output, plates):
    """Import direct high-resolution cutouts sharing the exact preview WCS."""
    geometry = {}
    for line in (output / "PlateAvm.txt").read_text(encoding="utf-8").splitlines():
        code, *row = line.split("\t")
        geometry[code] = tuple(map(float, row))
    for code in plates:
        plate = originals / f"{code}.jpg"
        with Image.open(plate) as image, Image.open(output / f"{code}Preview.jpg") as preview:
            matrix = survey_wcs(image)
            if matrix is None or not np.allclose(matrix, geometry[code], rtol=0, atol=1e-7):
                raise ValueError(f"{code}: detail and preview need the same normalized WCS")
            if image.width <= preview.width or image.height <= preview.height:
                raise ValueError(f"{code}: the detail needs more pixels than its preview")
            image.verify()

    for code in plates:
        # Keep the original survey pixels and their coordinate metadata.
        copyfile(originals / f"{code}.jpg", output / f"{code}.jpg")


def build(originals, output, stars_path, plates):
    rows = dict((line.split("\t")[0], line) for line in
                (output / "PlateAvm.txt").read_text(encoding="utf-8").splitlines())
    matches = {}
    matches_path = output / "PlateStarMatches.txt"
    if matches_path.exists():
        for line in matches_path.read_text(encoding="utf-8").splitlines():
            index, code, delta, name, weight = line.split("\t")
            if code not in plates:
                matches[int(index)] = (code, float(delta), name, float(weight))
    stars = [line.split("\t") for line in stars_path.read_text(encoding="utf-8-sig").splitlines()]
    survey_codes = set()
    for code in plates:
        plate = originals / f"{code}.jpg"
        with Image.open(plate) as file:
            survey = survey_wcs(file)
            if survey is not None:
                survey_codes.add(code)
            matrix = survey if survey is not None else avm(plate)
            source = crop_field(file, matrix, 36) if code == "M13" else (file, matrix)
            image, matrix = source
            image = image.convert("RGB")
            limit = 4096 if code == "M31" else 3072
            image.thumbnail((limit, limit), Image.Resampling.LANCZOS)
            if code == "M31":
                image = isolate_andromeda(image)
            if code in DETAIL_PLATES:
                save_detail(image, output / f"{code}.jpg")
            preview = image.copy()
            preview.thumbnail((640, 640), Image.Resampling.LANCZOS)
            preview.save(output / f"{code}Preview.jpg", quality=88, subsampling=0)
        rows[code] = "\t".join([code, *(f"{x:.10g}" for x in matrix)])
        brightness = np.asarray(image, dtype=np.float32).mean(axis=2) / 255
        pixel_scale = matrix[2] * 60 / image.width
        radius = int(np.clip(round(12 / pixel_scale), 1 if survey is not None else 2, 12))
        checked = 0
        for index, row in enumerate(stars):
            if float(row[2]) > 6.5:
                continue
            uv = locate(float(row[0]) * 15, float(row[1]), matrix)
            if uv is None or not all(.04 < value < .96 for value in uv):
                continue
            distance = match_star(brightness, *uv, radius)
            if distance is None:
                continue
            delta = distance * pixel_scale
            prior = matches.get(index)
            if prior is None or (delta < prior[1] and (survey is None or prior[0] in survey_codes)):
                edge = max(abs(2 * component - 1) for component in uv)
                feather = min(1, max(0, (edge - .72) / (.995 - .72)))
                edge_weight = 1 - feather * feather * (3 - 2 * feather)
                matches[index] = (code, delta, row[5], edge_weight)
            checked += 1
        print(f"{code}: {image.size}, {checked} verified star-image peaks")
    (output / "PlateAvm.txt").write_text("\n".join(rows.values()) + "\n", encoding="utf-8")
    matches_path.write_text("\n".join(
        f"{index}\t{code}\t{delta:.2f}\t{name}\t{weight:.4f}" for index, (code, delta, name, weight) in sorted(matches.items()))
        + "\n", encoding="utf-8")


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("originals", type=Path)
    parser.add_argument("output", type=Path)
    parser.add_argument("stars", type=Path, nargs="?", help="Shipped HYG catalogue for preview star matching.")
    parser.add_argument("--plates", nargs="+", default=PLATES,
                        help="Plate codes to refresh; other plates remain in the generated metadata.")
    parser.add_argument("--survey-detail", action="store_true",
                        help="Import calibrated detail JPGs without changing previews or registration metadata.")
    args = parser.parse_args()
    if args.survey_detail:
        install_survey_details(args.originals, args.output, args.plates)
    elif args.stars is None:
        parser.error("stars is required to rebuild previews")
    else:
        build(args.originals, args.output, args.stars, args.plates)
