"""Export the render-only HYG 4.0 supplement (little-endian float32 RA°, Dec°, V, B−V)."""
import argparse
import csv
import gzip
import math
from pathlib import Path
import struct


def position_key(ra, dec):
    return round(ra, 7), round(dec, 7)


def build(hyg, bright_catalogue, output):
    seen = set()
    for line in bright_catalogue.read_text(encoding="utf-8-sig").splitlines():
        ra, dec, *_ = line.split("\t")
        seen.add(position_key(float(ra), float(dec)))

    count = 0
    with gzip.open(hyg, "rt", encoding="utf-8", newline="") as source, output.open("wb") as destination:
        for row in csv.DictReader(source):
            if row["id"] == "0" or not row["mag"] or not row["ra"] or not row["dec"]:
                continue
            ra, dec, mag = (float(row[field]) for field in ("ra", "dec", "mag"))
            if not (math.isfinite(ra) and math.isfinite(dec) and 6.5 < mag <= 9.5):
                continue
            key = position_key(ra, dec)
            if key in seen:
                continue
            seen.add(key)
            color = float(row["ci"] or .65)
            destination.write(struct.pack("<ffff", ra * 15, dec, mag, color if math.isfinite(color) else .65))
            count += 1
    print(f"{count} supplemental stars through apparent magnitude 9.5")


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("hyg", type=Path)
    parser.add_argument("bright_catalogue", type=Path)
    parser.add_argument("output", type=Path)
    args = parser.parse_args()
    build(args.hyg, args.bright_catalogue, args.output)
