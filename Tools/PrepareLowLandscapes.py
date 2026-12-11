"""Prepare naturally low, unwarped Poly Haven environments."""
import argparse
from pathlib import Path

import numpy as np
import OpenEXR
from PIL import Image

from PrepareObservatoryMedia import trace_guided

# Guide the horizon edge search on the native equirectangular projection.
# Coordinates are measured on the corresponding 1200x600 previews.
PROFILES = {
    "Field": ("sunflowers", 0.70, [
        (0, 303), (80, 302), (180, 301), (290, 300), (400, 301), (530, 300),
        (650, 300), (760, 300), (840, 300), (950, 296), (1000, 295), (1100, 297), (1200, 303),
    ]),
    "Prairie": ("evening_road_01", 0.88, [
        (0, 297), (40, 288), (105, 292), (180, 289), (239, 289), (320, 290), (390, 294),
        (450, 291), (520, 294), (600, 294), (666, 297), (733, 297), (800, 298),
        (850, 298), (900, 299), (950, 299), (1040, 299), (1100, 292), (1140, 287), (1200, 297),
    ]),
}


def build(original, output):
    for landscape, (name, exposure, guides) in PROFILES.items():
        texture = OpenEXR.File(str(original / f"{name}.exr"), separate_channels=True)
        channels = texture.channels()
        light = np.stack([channels[channel].pixels for channel in "RGB"], axis=2).astype(np.float32)
        linear = np.maximum(0, light * exposure)
        pixels = (np.clip((linear / (1 + linear)) ** (1 / 2.2), 0, 1) * 255).astype(np.uint8)
        height, width = pixels.shape[:2]
        scale = width / 1200
        start = int(272 * scale)
        end = int(325 * scale)
        x, y = np.asarray(guides).T
        hint = np.interp(np.arange(width) / scale, x, y) * scale - start
        line = trace_guided(pixels[start:end].astype(np.float32), hint, scale, 8) + start
        line = np.median([np.roll(line, offset) for offset in (-1, 0, 1)], axis=0)
        alpha = np.clip((np.arange(height)[:, None] - line[None, :] + 0.7) / 1.9, 0, 1)
        mask = Image.fromarray(np.uint8(alpha * 255))
        fill = np.arange(width)
        line_int = line.astype(int)
        for above in range(-9, 2):
            pixels[line_int + above, fill] = pixels[line_int + 3, fill]
        photo = Image.fromarray(pixels)
        photo.putalpha(mask)
        photo.save(output / f"{landscape}Panorama.png")
        altitude = (0.5 - (line + 0.5) / height) * np.pi
        (output / f"{landscape}Horizon.txt").write_text(
            "\n".join(f"{item:.6f}" for item in altitude[::2]) + "\n", encoding="utf-8")
        print(landscape, "horizon median/p95/max", np.percentile(np.rad2deg(altitude), [50, 95, 100]))
        preview = Image.new("RGB", photo.size, (50, 111, 160))
        preview.paste(photo, mask=mask)
        preview.resize((1200, 600)).crop((0, 235, 1200, 390)).save(original / f"{landscape}-mask.jpg")


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("original", type=Path)
    parser.add_argument("output", type=Path)
    options = parser.parse_args()
    build(options.original, options.output)
