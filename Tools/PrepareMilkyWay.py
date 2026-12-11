"""Calibrate the ESO/S. Brunier panorama and attenuate compact stellar peaks."""

import argparse
from pathlib import Path

import numpy as np
from PIL import Image, ImageFilter


# Backward map from a true Galactic unit vector to the direction in the ESO
# montage. Fitted against 864 HYG stars measured in the public 6000×3000 image.
# The first-order terms account for the camera montage's rotation. Second-
# and third-order spherical terms correct the remaining stitching distortion.
ASTROMETRIC_CORRECTION = np.array([
    [-0.0000314996, -0.0001476200,  0.0011225736],
    [-0.0019718634, -0.0552402010,  0.0307861116],
    [ 0.0566366283, -0.0019016005, -0.0174503435],
    [-0.0290712444,  0.0183669933, -0.0004913204],
    [ 0.0002143086,  0.0002569077, -0.0001039867],
    [-0.0003192117, -0.0018157957,  0.0002912596],
    [-0.0015916171, -0.0001014686, -0.0005124591],
    [-0.0000220679, -0.0001965045,  0.0000251955],
    [ 0.0000173726, -0.0000515318, -0.0005409239],
    [-0.0004438613,  0.0000573042, -0.0000189446],
    [ 0.0017775147, -0.0013303645, -0.0013286878],
    [ 0.0000908969, -0.0000673891,  0.0001939352],
    [ 0.0001101642, -0.0001122927, -0.0000147385],
    [-0.0000269700,  0.0000515786, -0.0002709034],
    [-0.0007411237, -0.0007337797, -0.0003661683],
    [-0.0001023597,  0.0002721810, -0.0000550899],
], dtype=np.float32)


def resample_registered(galactic_rgb):
    height, width, _ = galactic_rgb.shape
    corrected = np.empty_like(galactic_rgb)
    lon = np.pi * (1 - 2 * (np.arange(width, dtype=np.float32) + .5) / width)
    cos_lon, sin_lon = np.cos(lon), np.sin(lon)
    for start in range(0, height, 64):
        rows = np.arange(start, min(start + 64, height), dtype=np.float32)[:, None]
        lat = np.pi * (.5 - (rows + .5) / height)
        x = np.cos(lat) * cos_lon
        y = np.cos(lat) * sin_lon
        z = np.broadcast_to(np.sin(lat), x.shape)
        xx, yy, zz = x * x, y * y, z * z
        basis = np.stack((np.ones_like(x), x, y, z, x * y, y * z, z * x,
            xx - yy, 3 * zz - 1, y * (3 * xx - yy), x * y * z,
            y * (5 * zz - 1), z * (5 * zz - 3), x * (5 * zz - 1),
            z * (xx - yy), x * (xx - 3 * yy)), axis=-1)
        u, v, t = np.moveaxis(np.stack((x, y, z), axis=-1) + basis @ ASTROMETRIC_CORRECTION, -1, 0)

        # Preserve the longitude seam and sample at pixel centres. The
        # corrected image uses the renderer's existing Galactic UV convention.
        source_x = width * (.5 - np.arctan2(v, u) / (2 * np.pi)) - .5
        source_y = np.clip(height * (.5 - np.arctan2(t, np.hypot(u, v)) / np.pi) - .5, 0, height - 1)
        left = np.floor(source_x).astype(np.int32)
        top = np.floor(source_y).astype(np.int32)
        fx = (source_x - left)[..., None]
        fy = (source_y - top)[..., None]
        right = (left + 1) % width
        left %= width
        bottom = np.minimum(top + 1, height - 1)
        upper = galactic_rgb[top, left] * (1 - fx) + galactic_rgb[top, right] * fx
        lower = galactic_rgb[bottom, left] * (1 - fx) + galactic_rgb[bottom, right] * fx
        corrected[start:start + len(rows)] = np.rint(upper * (1 - fy) + lower * fy).astype(np.uint8)
    return corrected


def prepare(source, output):
    with Image.open(source) as image:
        if image.size != (6000, 3000):
            raise ValueError("Expected the full 6000 × 3000 ESO eso0932a panorama.")
        photo = image.convert("RGB")
    # Filter against a wrapped neighbourhood at the galactic longitude seam.
    w, h = photo.size
    pad = 3
    wrapped = Image.new("RGB", (w + 2 * pad, h))
    wrapped.paste(photo, (pad, 0))
    wrapped.paste(photo.crop((w - pad, 0, w, h)), (0, 0))
    wrapped.paste(photo.crop((0, 0, pad, h)), (w + pad, 0))
    neighbourhood = wrapped.filter(ImageFilter.MedianFilter(5)).crop((pad, 0, w + pad, h))

    # Reduce bright, compact excess over its surroundings, such as foreground star cores.
    # Leave dim residuals and negative residuals (fine dust lanes) in the source.
    source_rgb = np.asarray(photo)
    local_rgb = np.asarray(neighbourhood)
    graded = np.empty_like(source_rgb)
    for top in range(0, h, 128):
        rows = slice(top, top + 128)
        rgb = source_rgb[rows].astype(np.float32)
        local = local_rgb[rows].astype(np.float32)
        high = np.maximum(rgb - local, 0)
        peak = high.max(axis=2)
        limit = 6 + .10 * local.max(axis=2)
        t = np.clip((peak - limit) / 35, 0, 1)
        factor = .92 * t * t * (3 - 2 * t)
        graded[rows] = np.rint(rgb - high * factor[..., None]).astype(np.uint8)
    Image.fromarray(resample_registered(graded)).save(output, quality=94, subsampling=0)


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("source", type=Path)
    parser.add_argument("output", type=Path)
    args = parser.parse_args()
    prepare(args.source, args.output)
