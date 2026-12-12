"""Check the reviewed source tree or create an archive using only its allow-list."""
import argparse
import hashlib
import json
from pathlib import Path, PurePosixPath
import re
import subprocess
import tempfile
import zipfile

ROOT = Path(__file__).resolve().parents[1]
INDEX = ROOT / "SOURCE.sha256"
ALLOWED_ROOT = {".gitignore", ".gitattributes", "README.md", "ANDROID_BUILD.md",
                "LICENSE", "THIRD_PARTY.md", "CONTRIBUTING.md", "PRIVACY.md"}
ALLOWED_DIRS = {"Assets", "Packages", "ProjectSettings", "Tools", "Licenses", "Docs"}
SECRET_SUFFIXES = {".keystore", ".jks", ".p12", ".pfx", ".pem", ".der", ".key", ".apk",
                   ".aab", ".csproj", ".sln", ".log", ".env", ".dll", ".aar", ".so", ".exe"}
GENERATED = re.compile(r"^Assets/Resources/PXR_(?:Debug|PICODebug|PicoDebug)", re.I)
LOCAL = re.compile(rb"(?i)(?:[a-z]:[\\/]+(?:Users|Unity|Pico)[\\/]|[/]Users/[^/\r\n]+/|"
                   rb"-----BEGIN (?:RSA |EC |OPENSSH )?PRIVATE KEY-----|gh[pousr]_[a-z0-9]{30,}|"
                   rb"https?://[^/\s:@]+:[^/\s@]+@|(?:127\.0\.0\.1|localhost):7890)")


def require(condition, message):
    if not condition:
        raise ValueError(message)


def inspect(name):
    relative = PurePosixPath(name)
    path = ROOT / relative
    require(relative.parts and not relative.is_absolute() and relative.as_posix() == name and
            not any(c in name for c in "\\:\r\n") and ".." not in relative.parts, f"Invalid path {name!r}")
    require(name in ALLOWED_ROOT or relative.parts[0] in ALLOWED_DIRS, f"Unreviewed path {name}")
    require(path.resolve().is_relative_to(ROOT) and not path.is_symlink() and path.is_file(), f"Missing or linked {name}")
    require(path.suffix.lower() not in SECRET_SUFFIXES and not GENERATED.match(name) and
            not any(part.startswith(".env") or part == "__pycache__" for part in relative.parts), f"Local file {name}")
    data = path.read_bytes()
    if b"\0" not in data[:1024]:
        require(not LOCAL.search(data), f"Local path or credential pattern in {name}")
        if path.suffix in {".asset", ".json", ".xml"}:
            for line in data.splitlines():
                match = re.match(rb'^\s*"?(appID|deviceSN|cloudProjectId|organizationId|AndroidKeyaliasName|appSecret)"?\s*:\s*(.*)$', line, re.I)
                if match:
                    require(match[2].strip(b' \t",') in (b"", b"[]", b"null"), f"Review {match[1].decode()} in {name}")
    return data


def digest(data):
    return hashlib.sha256(data).hexdigest()


def validate(names):
    files = set(names)
    require(len(files) == len(names) == len({s.casefold() for s in names}), "Duplicate or case-colliding paths")
    for name in names:
        if not name.startswith("Assets/"):
            continue
        if name.endswith(".meta"):
            asset = name[:-5]
            require(asset in files or any(k.startswith(asset + "/") for k in files), "Orphan .meta " + name)
        else:
            path = PurePosixPath(name)
            # Unity imports an Android library directory as one plugin with one .meta.
            android_plugins = PurePosixPath("Assets/Plugins/Android")
            path = next((parent for parent in path.parents
                         if parent.parent == android_plugins and parent.suffix == ".androidlib"), path)
            while path != PurePosixPath("Assets"):
                require(str(path) + ".meta" in files, "Missing .meta for " + str(path))
                path = path.parent
    deps = json.loads((ROOT / "Packages/manifest.json").read_text("utf-8-sig"))["dependencies"]
    lock = json.loads((ROOT / "Packages/packages-lock.json").read_text("utf-8-sig"))["dependencies"]
    for key, value in deps.items():
        require(key in lock and lock[key]["version"] == value, f"Unresolved direct dependency {key}")
    for key, dep in lock.items():
        require(dep["source"] in {"git", "registry", "builtin"}, "Local dependency " + key)
        if dep["source"] == "git":
            sha = dep.get("hash", "")
            require(re.fullmatch("[a-f0-9]{40}", sha) and dep["version"].endswith("#" + sha), "Unpinned Git dependency " + key)
    base = "Assets/Planetarium/Resources/"
    notices = (ROOT / base / "SourceNotices.txt").read_text("utf-8-sig")
    geometry = (ROOT / base / "DeepSky/PlateAvm.txt").read_text("utf-8-sig").splitlines()
    plates = {row.split("\t")[0] for row in geometry}
    targets = (ROOT / "Assets/Planetarium/DeepSkyTargets.cs").read_text("utf-8-sig")
    expected = re.findall(r'From(?:Dss|Avm)\("[^"]+", "([^"]+)"', targets)
    require(len(plates) == len(geometry) == len(expected) and set(expected) == plates, "Plate index mismatch")
    for code in plates:
        require(base + "DeepSky/" + code + "Preview.jpg" in files, "Missing plate " + code)
    for name in names:
        if ((name.startswith(base + "DeepSky/") and name.endswith(".jpg")) or
                (name.startswith(base + "Music/") and name.endswith(".ogg"))):
            require(name.removeprefix("Assets/Planetarium/") in notices, "Missing credit " + name)
    for file in ("README.md", "THIRD_PARTY.md", "ANDROID_BUILD.md", "PRIVACY.md", "CONTRIBUTING.md"):
        for target in re.findall(r"\]\(([^)]+)\)", (ROOT / file).read_text("utf-8")):
            if target == INDEX.name or target.startswith(("https://", "#")):
                continue
            require(target.split("#")[0].replace("%20", " ") in files, f"Missing link in {file}: {target}")


def refresh():
    tracked = subprocess.check_output(["git", "ls-files", "-z", "--cached"], cwd=ROOT)
    names = sorted(n.decode("utf-8") for n in tracked.split(b"\0") if n and n != b"SOURCE.sha256")
    validate(names)
    content = "".join(f"{digest(inspect(n))}  {n}\n" for n in names)
    INDEX.write_text(content, encoding="utf-8", newline="\n")


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--refresh", action="store_true", help="Reindex reviewed files already tracked by Git")
    parser.add_argument("--zip", type=Path, help="Write a new ZIP with one OpenSky/ project directory")
    args = parser.parse_args()
    if args.refresh:
        refresh()
    entries = [row.split("  ", 1) for row in INDEX.read_text("utf-8").splitlines()]
    validate([name for _, name in entries])
    for expected, name in entries:
        require(digest(inspect(name)) == expected, "Changed file " + name)
    print(f"Verified {len(entries)} indexed files.")
    if args.zip:
        dest = args.zip.resolve()
        require(dest.suffix.lower() == ".zip" and not dest.exists(), "Choose a new .zip path")
        dest.parent.mkdir(exist_ok=True, parents=True)
        with tempfile.TemporaryDirectory(dir=dest.parent) as temp:
            archive = Path(temp) / "OpenSky.zip"
            with zipfile.ZipFile(archive, "w", compression=zipfile.ZIP_DEFLATED, compresslevel=6) as z:
                for expected, name in entries + [(digest(INDEX.read_bytes()), INDEX.name)]:
                    data = INDEX.read_bytes() if name == INDEX.name else inspect(name)
                    require(digest(data) == expected, "File changed while packing " + name)
                    item = zipfile.ZipInfo("OpenSky/" + name)
                    item.compress_type = zipfile.ZIP_DEFLATED
                    item.external_attr = 0o100644 << 16
                    item.create_system = 3
                    z.writestr(item, data)
            with zipfile.ZipFile(archive) as z:
                require(z.testzip() is None, "ZIP CRC failure")
            archive.rename(dest)
        print(f"SHA-256 {digest(dest.read_bytes())}  {dest.name}")


if __name__ == "__main__":
    main()
