"""Compile simplified ODbL time zone boundaries and CLDR aliases for offline use."""
import argparse
import io
import json
import struct
import xml.etree.ElementTree as ET
import zipfile

from shapely.geometry import shape


def build(archive, aliases, iana_aliases, destination):
    aliases = ET.parse(aliases).getroot().findall(".//mapZone")
    windows = {zone: row.attrib["other"] for row in aliases for zone in row.attrib["type"].split()}
    # CLDR Windows mappings may use the old tzdb spelling, e.g. Asia/Katmandu.
    for entry in ET.parse(iana_aliases).getroot().findall(".//type"):
        ids = entry.attrib.get("alias", "").split()
        replacement = next((windows[zone] for zone in ids if zone in windows), None)
        if replacement:
            for zone in ids:
                windows.setdefault(zone, replacement)
    with zipfile.ZipFile(archive) as source:
        member = next(name for name in source.namelist() if name.endswith(".json"))
        features = json.load(source.open(member))["features"]
    data = io.BytesIO()

    def integer(value):
        data.write(struct.pack("<i", value))

    def string(value):
        raw = value.encode()
        integer(len(raw))
        data.write(raw)

    # Keep small islands, and stay close enough to official boundaries for coarse location.
    integer(len(features))
    for entry in sorted(features, key=lambda item: item["properties"]["tzid"]):
        zone = entry["properties"]["tzid"]
        string(zone)
        string(windows.get(zone, ""))
        geometry = shape(entry["geometry"]).simplify(0.008, preserve_topology=True)
        polygons = list(geometry.geoms) if geometry.geom_type == "MultiPolygon" else [geometry]
        integer(len(polygons))
        for polygon in polygons:
            rings = [polygon.exterior, *polygon.interiors]
            integer(len(rings))
            for ring in rings:
                integer(len(ring.coords) - 1)
                for x, y in list(ring.coords)[:-1]:
                    data.write(struct.pack("<ii", round(x * 100000), round(y * 100000)))
    with open(destination, "wb") as output:
        output.write(data.getbuffer())


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("archive")
    parser.add_argument("cldr")
    parser.add_argument("iana_aliases")
    parser.add_argument("destination")
    options = parser.parse_args()
    build(options.archive, options.cldr, options.iana_aliases, options.destination)
