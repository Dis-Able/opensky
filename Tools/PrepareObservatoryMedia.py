"""Build Unity panorama masks and deep-sky images from their credited originals."""

import argparse
from pathlib import Path

import numpy as np
from PIL import Image


# Approximate sky boundaries for the two panoramas with gray, low-contrast skies.
# Coordinates use a 1200 x 600 equirectangular preview, measured from the top left.
HORIZONS = {
    "Prairie": [
        (0, 293), (33, 294), (60, 295), (101, 296), (136, 291), (158, 291),
        (171, 294), (186, 283), (196, 283), (211, 289), (230, 283), (249, 282),
        (270, 279), (280, 279), (294, 284), (312, 279), (335, 280), (350, 282),
        (373, 279), (386, 279), (397, 290), (409, 281), (427, 290), (449, 284),
        (469, 284), (486, 289), (505, 285), (526, 288), (542, 291), (570, 292),
        (600, 292), (650, 293), (690, 294), (725, 297), (771, 298), (809, 296),
        (850, 296), (875, 294), (900, 291), (953, 288), (980, 290), (1020, 293),
        (1060, 292), (1100, 290), (1150, 293), (1200, 293),
    ],
    "Field": [
        (0, 284), (26, 283), (45, 290), (64, 283), (84, 282), (115, 288),
        (132, 267), (142, 266), (151, 284), (165, 294), (184, 292), (204, 289),
        (243, 286), (253, 294), (269, 289), (290, 291), (321, 291), (347, 289),
        (375, 292), (388, 287), (414, 289), (430, 292), (445, 275), (456, 278),
        (471, 293), (501, 291), (519, 283), (534, 293), (558, 290), (619, 288),
        (657, 292), (691, 287), (715, 293), (746, 292), (760, 277), (780, 248),
        (794, 243), (818, 224), (834, 226), (852, 246), (874, 226), (897, 208),
        (908, 237), (926, 239), (941, 225), (957, 222), (979, 228), (995, 232),
        (1009, 253), (1034, 274), (1050, 284), (1084, 276), (1100, 279), (1117, 289),
        (1144, 289), (1178, 291), (1198, 284), (1200, 284),
    ],
    "Beach": [
        (0, 271), (21, 277), (42, 277), (60, 277), (81, 277), (106, 276),
        (116, 273), (133, 280), (168, 283), (201, 282), (226, 281), (250, 279),
        (269, 285), (284, 275), (312, 278), (328, 276), (357, 279), (379, 289),
        (395, 280), (409, 282), (421, 293), (440, 287), (476, 284), (518, 281),
        (544, 283), (565, 288), (583, 296), (608, 298), (680, 300), (820, 300),
        (851, 300), (882, 294), (909, 285), (928, 278), (950, 265), (972, 259),
        (1008, 256), (1037, 253), (1060, 254), (1084, 258), (1110, 264),
        (1130, 267), (1149, 269), (1174, 266), (1200, 271),
    ],
}


def trace_blue_sky(rgb, fallback):
    red, green, blue = rgb.transpose(2, 0, 1)
    sky = (blue > red + 13) & (blue > green + 6)
    first_ground = ~(sky | np.roll(sky, -1, axis=0) | np.roll(sky, -2, axis=0))
    columns = np.arange(rgb.shape[1])
    line = np.argmax(first_ground, axis=0)
    line[~first_ground[line, columns]] = fallback
    return line


def trace_guided(rgb, hint, source_scale, tolerance):
    y = np.arange(rgb.shape[0])[:, None]
    above = (np.roll(rgb, 2, axis=0) + np.roll(rgb, 5, axis=0)) * 0.5
    below = (np.roll(rgb, -2, axis=0) + np.roll(rgb, -5, axis=0)) * 0.5
    color_edge = np.sqrt(np.mean((above - below) ** 2, axis=2))
    luminance_change = (above.mean(axis=2) - below.mean(axis=2)).clip(0, 42)
    distance = np.abs(y - hint[None, :]) / source_scale
    score = color_edge + 0.22 * luminance_change - 1.9 * distance
    score[distance > tolerance] = -1e6

    # Keep the horizon connected while giving the path room for roof edges and tree crowns.
    previous = score[:, 0].copy()
    paths = np.empty(score.shape, dtype=np.int8)
    steps = np.arange(-6, 7)
    for x in range(1, score.shape[1]):
        options = np.stack([np.roll(previous, step) - abs(step) * 1.12 for step in steps])
        choices = options.argmax(axis=0)
        paths[:, x] = steps[choices]
        previous = score[:, x] + options[choices, np.arange(score.shape[0])]
    line = np.empty(score.shape[1], dtype=int)
    line[-1] = previous.argmax()
    for x in range(len(line) - 1, 0, -1):
        line[x - 1] = (line[x] - paths[line[x], x]) % len(previous)
    return line


def build_landscape(original, destination, name, previews):
    width, height = 4096, 2048
    source = Image.open(original / f"{name}.jpg").convert("RGB")
    if source.size != (8192, 4096):
        raise ValueError(f"{name} is not the original 8K equirectangular panorama")
    source = source.resize((width, height), Image.Resampling.LANCZOS)
    scale = width / 1200
    top = int(154 * scale)
    bottom = int(323 * scale)
    region = np.asarray(source.crop((0, top, width, bottom))).astype(np.float32)
    if name in HORIZONS:
        x, y = np.array(HORIZONS[name]).T
        hint = np.interp(np.arange(width) / scale, x, y) * scale - top
        line = trace_guided(region, hint, scale, 6.5 if name == "Prairie" else 11) + top
    else:
        line = trace_blue_sky(region, int(300 * scale) - top) + top
    # A small three-sample median removes isolated hot pixels without rounding tree silhouettes.
    line = np.median([np.roll(line, offset) for offset in (-1, 0, 1)], axis=0)

    offset = 0
    if name == "Beach":
        offset = round((600 - 665) * scale)
    if offset:
        source = Image.fromarray(np.roll(np.asarray(source), offset, axis=1))
        line = np.roll(line, offset)

    alpha = np.clip((np.arange(height)[:, None] - line[None, :] + 0.7) / 1.9, 0, 1)
    if name not in HORIZONS:
        # Remove blue sky between branches as well as the sky above the outer contour.
        margin = int(height * 0.505)
        red, green, blue = np.asarray(source)[:margin].astype(np.float32).transpose(2, 0, 1)
        chroma = np.minimum((blue - green - 4) / 14, (blue - red - 8) / 20)
        blue_sky = chroma.clip(0, 1) * ((blue - 75) / 33).clip(0, 1)
        alpha[:margin] *= 1 - blue_sky
    elif name == "Prairie":
        # This bright original sky shows through gaps around the distant treeline.
        margin = int(301 * scale)
        x = np.arange(width) / scale
        sky_bottom = np.where((x >= 170) & (x <= 550), 296, 300.5) * scale
        luminance = np.asarray(source)[:margin].min(axis=2).astype(np.float32)
        sky = ((luminance - 103) / 18).clip(0, 1)
        alpha[:margin] *= 1 - sky * (np.arange(margin)[:, None] < sky_bottom[None, :])
        solid = alpha > 0.5
        line = np.argmax(solid & np.roll(solid, -1, axis=0) & np.roll(solid, -2, axis=0), axis=0)
    mask = Image.fromarray(np.uint8(alpha * 255))
    # Fill shared pixels around the edge with nearby foreground colors to avoid sky-colored mip fringes.
    color = np.asarray(source).copy()
    fill = np.arange(width)
    yline = line.astype(int).clip(0, height - 5)
    for above in range(-9, 2):
        color[(yline + above).clip(0, height - 1), fill] = color[yline + 3, fill]
    output = Image.fromarray(color)
    output.putalpha(mask)
    output.save(destination / f"{name}Panorama.png")
    altitude = (0.5 - (line + 0.5) / height) * np.pi
    (destination / f"{name}Horizon.txt").write_text(
        "\n".join(f"{item:.6f}" for item in altitude[::2]) + "\n", encoding="utf-8"
    )
    preview = Image.new("RGB", source.size, (91, 151, 205))
    preview.paste(output, mask=mask)
    preview.resize((1200, 600), Image.Resampling.LANCZOS).crop((0, 180, 1200, 440)).save(
        previews / f"{name}-mask.jpg", quality=94
    )


def build_deep_sky(original, destination):
    for code in ("M42", "M13", "M31", "M45"):
        photo = Image.open(original / f"{code}.jpg").convert("RGB")
        photo.thumbnail((2048, 2048), Image.Resampling.LANCZOS)
        photo.save(destination / f"{code}.jpg", quality=93, subsampling=0)


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("original", type=Path)
    parser.add_argument("resources", type=Path)
    args = parser.parse_args()
    for name in ("Desert", "Beach", "Field", "Prairie"):
        build_landscape(args.original, args.resources / "Landscapes", name, args.original)
    build_deep_sky(args.original, args.resources / "DeepSky")
