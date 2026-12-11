"""Prepare mipmapped deep-sky source images and extract AVM TAN plate geometry."""
import argparse
from pathlib import Path
import re
import xml.etree.ElementTree as ET

from PIL import Image, ImageFilter

RDF = "{http://www.w3.org/1999/02/22-rdf-syntax-ns#}"


def build(media, resources):
    sky = resources / "DeepSky"
    rows = []
    for code in ("M7", "M8", "M51", "M57", "NGC5139"):
        source = media / f"{code}.jpg"
        packet = re.search(rb"<x:xmpmeta.*?</x:xmpmeta>", source.read_bytes(), re.S)
        tags = ET.fromstring(packet[0]).find(f".//{RDF}Description")
        avm = next(v[1:].split("}")[0] for v in tags.attrib if v.endswith("Spatial.CoordsystemProjection"))
        q = "{" + avm + "}Spatial."
        if tags.attrib[q + "CoordsystemProjection"] != "TAN":
            raise ValueError(f"{code}: unsupported WCS projection")

        def values(name):
            return [float(node.text) for node in tags.find(q + name).iter(RDF + "li")]

        dim = values("ReferenceDimension")
        px = values("ReferencePixel")
        scale = values("Scale")
        coordinates = values("ReferenceValue")
        roll = float(tags.attrib[q + "Rotation"])
        row = [code, *coordinates, abs(dim[0] * scale[0] * 60), abs(dim[1] * scale[1] * 60),
               roll, (px[0] - 0.5) / dim[0], (px[1] - 0.5) / dim[1],
               1 if scale[0] < 0 else -1, 1 if scale[1] > 0 else -1]
        rows.append("\t".join(str(v) for v in row))
        with Image.open(source) as file:
            image = file.convert("RGB")
            image.thumbnail((3072, 3072), Image.Resampling.LANCZOS)
            image.save(sky / f"{code}.jpg", quality=93, subsampling=0)

    (sky / "PlateAvm.txt").write_text("\n".join(rows) + "\n", encoding="utf-8")
    for photo in sorted(sky.glob("*.jpg")):
        if photo.stem.endswith("Preview") or photo.stem == "MilkyWay":
            continue
        with Image.open(photo) as source:
            image = source.convert("RGB")
            image.thumbnail((640, 640), Image.Resampling.LANCZOS)
            image.save(sky / (photo.stem + "Preview.jpg"), quality=87, subsampling=0)

    with Image.open(media / "milky.jpg") as source:
        # Suppress separately catalogued point stars. Keep diffuse dust lanes and nebulosity.
        image = source.convert("RGB").resize((4096, 2048), Image.Resampling.LANCZOS)
        image = image.filter(ImageFilter.GaussianBlur(3.2))
        image.save(sky / "MilkyWay.jpg", quality=93, subsampling=0)


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("media", type=Path)
    parser.add_argument("resources", type=Path)
    options = parser.parse_args()
    build(options.media, options.resources)
