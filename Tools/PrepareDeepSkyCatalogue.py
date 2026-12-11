"""Convert the pinned OpenNGC CSV and addendum to the sky application's compact TSV."""
import argparse
import csv
from pathlib import Path
import re

TYPES = {
    "G": "G", "GPair": "G", "GTrpl": "G", "GGroup": "G",
    "OCl": "O", "GCl": "C", "*Ass": "O", "Cl+N": "N",
    "PN": "P", "HII": "N", "Neb": "N", "EmN": "N", "RfN": "N",
    "SNR": "R", "DrkN": "D",
}


def angle(value, ra=False):
    head, minutes, seconds = map(float, value.lstrip("+-").split(":"))
    direction = -1 if value.startswith("-") else 1
    return direction * (head + minutes / 60 + seconds / 3600) * (15 if ra else 1)


def identifier(value):
    return re.sub(r"^([A-Z]+)0+(?=\d)", r"\1", value)


def rows(paths):
    records = []
    seen = set()
    for path in paths:
        with path.open(encoding="utf-8-sig", newline="") as source:
            for row in csv.DictReader(source, delimiter=";"):
                kind = TYPES.get(row["Type"])
                code = identifier(row["Name"])
                if code in seen or not kind or not row["RA"] or not row["Dec"]:
                    continue
                seen.add(code)
                messier = "M" + str(int(row["M"])) if row["M"].isdigit() else ""
                size = row["MajAx"]
                mag = row["V-Mag"]  # Use visual measurements where available.
                alias = row["Common names"].split(",")[0].strip()
                aux = []
                for prefix in ("NGC", "IC"):
                    for value in re.findall(r"\d+[A-Z]?", row[prefix]):
                        aux.append(identifier(prefix + value))
                records.append((code, messier, kind, f'{angle(row["RA"], True):.6f}',
                                f'{angle(row["Dec"]):.6f}', size, mag, alias, ",".join(aux)))
    if "IC1318" not in seen:
        # OpenNGC omits this nebula. Use the SIMBAD IC 1318 ICRS position.
        records.append(("IC1318", "", "N", "304.200000", "41.956667", "", "", "Gamma Cygni Nebula", ""))
    return sorted(records)


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("ngc", type=Path)
    parser.add_argument("addendum", type=Path)
    parser.add_argument("output", type=Path)
    args = parser.parse_args()
    result = rows((args.ngc, args.addendum))
    args.output.write_text("\n".join("\t".join(row) for row in result) + "\n", encoding="utf-8")
    print(f"{len(result)} extended objects")
