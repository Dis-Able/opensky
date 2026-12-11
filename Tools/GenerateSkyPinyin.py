"""Build offline name keys from the planetarium catalogues (pypinyin 0.55)."""
import re
from pathlib import Path

from pypinyin import lazy_pinyin


def pronunciations(name):
    # The traditional astronomical readings are shen and xiu.
    clean = re.sub(r"\[.*?\]|[?*]", "", name)
    parts = []
    for word in re.split(r"(参宿|宿)", clean.replace(" ", "")):
        if word == "参宿":
            parts.extend(("shen", "xiu"))
        elif word == "宿":
            parts.append("xiu")
        elif word:
            parts.extend(lazy_pinyin(word))
    initials = "".join(word[0] for word in parts)
    full = "".join(parts)
    keys = [initials, full]
    if "v" in full:
        keys.append(full.replace("v", "u"))
    if clean != name:
        keys.append(clean)
    return "|".join(dict.fromkeys(keys)).upper()


def build(assets):
    resources = assets / "Resources"
    names = set()
    for row in (resources / "HygBrightStars.txt").read_text(encoding="utf-8-sig").splitlines():
        names.add(row.split("\t")[6])
    for row in (resources / "ChineseSkyCulture.txt").read_text(encoding="utf-8-sig").splitlines():
        if row.startswith("S\t"):
            names.add(row.split("\t")[2])
    catalog = (assets / "DeepSkyCatalogue.cs").read_text(encoding="utf-8-sig")
    names.update(re.findall(r'\["[A-Z0-9]+"\]\s*=\s*"([^"]+)"', catalog))
    solar = (assets / "SkyObjects.cs").read_text(encoding="utf-8-sig")
    names.update(re.findall(r'new\(Body\.\w+, "([^"]+)"', solar))
    aliases = (assets / "SkySearch.cs").read_text(encoding="utf-8-sig")
    names.update(re.findall(r'Names\("([^"]+)"\)', aliases))
    lines = [name + "\t" + pronunciations(name) for name in sorted(names) if re.search(r"[\u3400-\u9fff]", name)]
    (resources / "SkyPinyin.txt").write_text("\n".join(lines) + "\n", encoding="utf-8")


if __name__ == "__main__":
    build(Path(__file__).resolve().parents[1] / "Assets" / "Planetarium")
