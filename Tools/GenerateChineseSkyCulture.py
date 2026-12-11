"""Convert Stellarium's Chinese sky culture to the offline Unity asset."""

import argparse
import csv
import gzip
import json
from pathlib import Path

from GenerateStarCatalog import HIP_BY_HD


PRIMARY_FIGURES = {"北斗", "北极", "勾陈", "织女", "河鼓", "天津"}
ENCLOSURES = ("紫微", "太微", "天市")
# ESA Gaia DR3, 5350358584482202880. No published proper motion for this source.
GAIA_POSITIONS = {"5350358584482202880": (161.264740754, -59.684458778)}
# Components without usable HYG entries. Coordinates are in degrees, epoch J2000.
HIP_POSITIONS = {
    78727: (241.0922202, -11.37296456),  # Xi Sco B, NEC / HD 144069
    115125: (349.777337106, -13.455250376),  # 94 Aqr B, SIMBAD
}


def export(culture_path, hyg_path, resources):
    culture = json.loads(culture_path.read_text(encoding="utf-8"))
    positions = {}
    with gzip.open(hyg_path, "rt", encoding="utf-8", newline="") as stream:
        for row in csv.DictReader(stream):
            hip = row["hip"] or HIP_BY_HD.get(row["hd"])
            if not hip or not row["ra"] or not row["dec"] or not row["mag"]:
                continue
            key, magnitude = int(hip), float(row["mag"])
            if key not in positions or magnitude < positions[key][0]:
                positions[key] = magnitude, float(row["ra"]) * 15, float(row["dec"])
    deep_sky = {}
    for line in (resources / "DeepSky" / "OpenNgcCatalogue.txt").read_text(encoding="utf-8").splitlines():
        fields = line.split("\t")
        deep_sky["DSO:" + fields[0]] = float(fields[3]), float(fields[4])

    def position(key):
        if isinstance(key, int):
            return positions[key][1:] if key in positions else HIP_POSITIONS.get(key)
        return GAIA_POSITIONS.get(key) or deep_sky.get(key)

    mansions = {entry["native"] + "宿" for entry in culture["lunar_system"]["names"]}
    figures = []
    unresolved = set()
    enclosures = {name: [] for name in ENCLOSURES}
    for entry in culture["constellations"]:
        name = entry["common_name"]["native"]
        chains = []
        for path in entry["lines"]:
            points = []
            for key in path:
                coordinate = position(key)
                if coordinate is None:
                    unresolved.add(key)
                    if points:
                        chains.append(points)
                    points = []
                    continue
                if not points or coordinate != points[-1]:
                    points.append(coordinate)
            if points:
                chains.append(points)
        if not chains:
            continue
        enclosure = next((base for base in ENCLOSURES if name in {base + "左垣", base + "右垣"}), None)
        if enclosure:
            enclosures[enclosure].extend(chains)
        figures.append((name, name in mansions or name in PRIMARY_FIGURES or enclosure is not None, not enclosure, chains))
    figures[:0] = [(name + "垣", True, True, chains) for name, chains in enclosures.items() if chains]
    aliases = {}
    for designation, names in culture["common_names"].items():
        if designation.startswith("HIP "):
            name = next((entry["native"] for entry in names if entry.get("native")), None)
            if name:
                aliases[designation] = name

    def encode(coordinates):
        return ";".join(f"{ra:.7f},{dec:.7f}" for ra, dec in coordinates)

    with (resources / "ChineseSkyCulture.txt").open("w", encoding="utf-8", newline="\n") as stream:
        for name, primary, label, chains in figures:
            # The combined Three Enclosure entries own the wide-angle labels;
            # their original wall entries retain their independent geometry.
            draw = name not in {base + "垣" for base in ENCLOSURES}
            flags = f"{'p' if primary else ''}{'l' if label else ''}{'d' if draw else ''}"
            stream.write("\t".join(["F", name, flags, *(encode(chain) for chain in chains)]) + "\n")
        for designation, name in aliases.items():
            stream.write(f"S\t{designation}\t{name}\n")
    print(f"{len(figures)} figures, {len(aliases)} Hipparcos aliases, {len(unresolved)} unresolved references")
    if unresolved:
        print("Missing coordinates:", sorted(map(str, unresolved)))


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("culture", type=Path)
    parser.add_argument("hyg", type=Path)
    parser.add_argument("resources", type=Path)
    args = parser.parse_args()
    export(args.culture, args.hyg, args.resources)
