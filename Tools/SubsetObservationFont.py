"""Subset Noto Sans SC for the planetarium UI and two sky-label styles (requires fonttools)."""

import argparse
from pathlib import Path

from fontTools import subset
from fontTools.ttLib import TTFont
from fontTools.varLib.instancer import instantiateVariableFont


def write_variant(source, path, requested, weight, family=None):
    font = TTFont(source)
    supported = set(font.getBestCmap())
    missing_chinese = {chr(code) for code in requested - supported
                       if 0x3400 <= code <= 0x9FFF or 0x20000 <= code <= 0x323AF}
    if missing_chinese:
        raise ValueError(f"Missing glyphs for {path.stem}: {sorted(missing_chinese)}")

    options = subset.Options()
    options.name_IDs = ["*"]
    selector = subset.Subsetter(options=options)
    selector.populate(unicodes=requested & supported)
    selector.subset(font)
    instantiateVariableFont(font, {"wght": weight}, inplace=True)

    if family:
        # Give embedded font variants distinct internal names as well as asset filenames.
        names = font["name"]
        values = {1: family, 2: "Regular", 3: family + " 1.0", 4: family,
                  6: family.replace(" ", "") + "-Regular", 16: family, 17: "Regular"}
        for record in list(names.names):
            if record.nameID in values:
                names.setName(values[record.nameID], record.nameID, record.platformID,
                              record.platEncID, record.langID)
    font.save(path)
    print(f"{path.name}: {len(requested & supported)} characters, {path.stat().st_size} bytes.")


def build(source, assets):
    resources = assets / "Resources"
    fonts = assets / "Editor" / "Fonts"
    fonts.mkdir(parents=True, exist_ok=True)
    ui_text = "".join((assets / name).read_text(encoding="utf-8")
                      for name in ("ObservatoryPanel.cs", "PlanetariumPrototype.cs", "EyeHandInput.cs",
                                   "ObservationClock.cs", "ObservationZones.cs", "ObservatoryOptions.cs", "SkyObjects.cs", "DeepSkyTargets.cs", "DeepSkyCatalogue.cs", "ObservatoryCatalogue.cs", "ObservatoryGallery.cs", "HorizonDirections.cs", "ObservatoryMusic.cs", "ChineseSkyCulture.cs",
                                   "ObservatoryNavigation.cs", "ObservatoryTargetCard.cs", "ObservatorySearch.cs", "SkySearch.cs"))
    ui_text += (resources / "ObservationCities.txt").read_text(encoding="utf-8")
    rows = [row.split("\t") for row in (resources / "HygBrightStars.txt").read_text(encoding="utf-8").splitlines()]
    names = "".join("".join(row[4:]) for row in rows)
    figures = "".join(row.split("\t")[0] for row in
                      (resources / "ConstellationNames.txt").read_text(encoding="utf-8").splitlines())
    culture = [row.split("\t", 3) for row in
               (resources / "ChineseSkyCulture.txt").read_text(encoding="utf-8").splitlines()]
    figures += "".join(row[1] for row in culture if row[0] == "F")
    aliases = {row[1]: row[2] for row in culture if row[0] == "S"}
    selectable_names = "".join(aliases.get(row[5], "") for row in rows if len(row) > 5)
    ui_characters = {ord(char) for char in (ui_text + names + figures + selectable_names) if ord(char) >= 32}
    ascii_characters = set(range(32, 127))
    write_variant(source, fonts / "ObservationFont.ttf", ui_characters | ascii_characters, 450)
    write_variant(source, fonts / "ConstellationFont.ttf", set(map(ord, figures + " ")) | ascii_characters,
                  350, "Planetarium Constellations")
    targets = "".join(row[6] for row in rows if len(row) > 6) + "太阳月球水星金星火星木星土星天王星海王星"
    targets += "".join(aliases.get(row[5], "") for row in rows if len(row) > 5 and float(row[2]) <= 2.75)
    write_variant(source, fonts / "ObjectLabelFont.ttf", set(map(ord, targets)) | ascii_characters,
                  585, "Planetarium Objects")


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("noto_sans_sc", type=Path)
    parser.add_argument("planetarium_assets", type=Path)
    args = parser.parse_args()
    build(args.noto_sans_sc, args.planetarium_assets)




