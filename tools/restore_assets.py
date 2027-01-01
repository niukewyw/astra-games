"""Restore the matching game data for a source checkout. Python 3.9+."""
import argparse
import hashlib
import json
import os
from pathlib import Path, PurePosixPath
import shutil
import sys
import tempfile
from urllib.request import Request, urlopen
from zipfile import ZipFile, BadZipFile

ROOT = Path(__file__).resolve().parents[1]
GAMES = {
    "iron-tide-exclusion": ("iron-tide-exclusion-core", "iron-tide-exclusion-textures"),
    "undertow": ("undertow",),
}
RELEASES = "https://github.com/niukewyw/astra-games/releases/download"
CHUNK = 1024 * 1024


def digest(stream, output=None, limit=None):
    sha = hashlib.sha256()
    size = 0
    while True:
        block = stream.read(CHUNK)
        if not block:
            break
        size += len(block)
        if limit is not None and size > limit:
            raise ValueError("File exceeds its expected length")
        sha.update(block)
        if output is not None:
            output.write(block)
    return [size, sha.hexdigest()]


def matches(file, expected):
    if file.stat().st_size != expected[0]:
        return False
    with file.open("rb") as src:
        return digest(src) == expected


def destination(root, member):
    path = PurePosixPath(member)
    if (not path.parts or path.is_absolute() or ".." in path.parts or
            "\\" in member or ":" in member or str(path) != member or
            path.parts[0] not in {"ArtSource", "Assets", "Content"}):
        raise ValueError(f"Invalid asset path: {member}")
    target = root.joinpath(*path.parts)
    # Reject links and Windows junctions, including ones in parent folders.
    if target.resolve() != target or target.is_symlink():
        raise ValueError(f"Unexpected redirect: {target}")
    return target


def obtain(info, folder, tmp):
    filename = info["archive"]
    expected = [info["size"], info["sha256"]]
    if folder is not None:
        file = folder / filename
        print(f"Checking {file}", flush=True)
        if not matches(file, expected):
            raise ValueError(f"Size or SHA-256 mismatch for {filename}")
        return file
    url = f'{RELEASES}/{info["release"]}/{filename}'
    file = tmp / filename
    print(f"Downloading {url} ({info['size'] / 2**20:.1f} MiB)", flush=True)
    with urlopen(Request(url, headers={"User-Agent": "astra-games-assets/1"}), timeout=120) as src:
        with file.open("xb") as dst:
            if digest(src, dst, info["size"]) != expected:
                raise ValueError(f"Size or SHA-256 mismatch for {filename}")
    return file


def install(game, folder=None, verify=False):
    root = ROOT / "games" / game
    if not root.is_dir() or root.resolve() != root:
        raise ValueError(f"Missing or redirected project directory: {root}")
    seen = set()
    plan = []
    for part in GAMES[game]:
        info = json.loads((ROOT / "tools" / "assets" / f"{part}.json").read_text(encoding="utf-8"))
        if seen.intersection(info["files"]):
            raise ValueError(f"Duplicate asset entries in {part}")
        seen.update(info["files"])
        missing = preflight(root, part, info, verify)
        if missing:
            plan.append((info, missing))
    for info, missing in plan:
        restore_pack(root, info, missing, folder)
    print(f"{game}: all {len(seen)} files verified.")


def preflight(root, game, info, verify):
    entries = info["files"]
    missing = {}
    changed = []
    for name, expected in entries.items():
        target = destination(root, name)
        if not target.exists():
            missing[name] = target
        elif not target.is_file() or not matches(target, expected):
            changed.append(name)
    if changed:
        raise ValueError(f"{game}: {len(changed)} modified file(s), including {changed[0]}. "
                         "Keep your edits or move those files aside before restoring.")
    if verify and missing:
        raise ValueError(f"{game}: {len(missing)} missing file(s), including {next(iter(missing))}")
    return missing


def restore_pack(root, info, missing, folder):
    entries = info["files"]
    game = info["archive"]
    # Verify the whole pack before installing any of its files. Completed
    # packs remain in place if the next download is interrupted.
    needed = sum(entries[n][0] for n in missing) + (info["size"] if folder is None else 0)
    if shutil.disk_usage(root).free < needed:
        raise OSError(f"{game}: allow at least {needed / 2**30:.2f} GiB of free space")
    with tempfile.TemporaryDirectory(dir=ROOT, prefix=".restore-") as work:
        tmp = Path(work)
        archive = obtain(info, folder, tmp)
        with ZipFile(archive) as z:
            if sorted(z.namelist()) != sorted(entries):
                raise ValueError("The archive does not match the asset list")
            for name in missing:
                expected = entries[name]
                out = tmp / name
                out.parent.mkdir(parents=True, exist_ok=True)
                with z.open(name) as src, out.open("xb") as dst:
                    if digest(src, dst, expected[0]) != expected:
                        raise ValueError(f"Corrupt asset: {name}")
        for name, target in missing.items():
            target.parent.mkdir(parents=True, exist_ok=True)
            # Use create-only operations so even a concurrent edit is safe.
            try:
                os.link(tmp / name, target)
            except FileExistsError:
                raise
            except OSError:  # Volumes without hard link support.
                with (tmp / name).open("rb") as src, target.open("xb") as dst:
                    shutil.copyfileobj(src, dst, CHUNK)
    print(f"{game}: restored {len(missing)} files.")


def main():
    ap = argparse.ArgumentParser(description=__doc__)
    ap.add_argument("game", choices=(*GAMES, "all"))
    group = ap.add_mutually_exclusive_group()
    group.add_argument("--from-dir", type=Path, metavar="FOLDER", help="Use ZIPs downloaded from Releases.")
    group.add_argument("--verify", action="store_true", help="Check local files only. Never download or write.")
    args = ap.parse_args()
    try:
        for name in (GAMES if args.game == "all" else [args.game]):
            install(name, args.from_dir, args.verify)
    except (OSError, ValueError, BadZipFile, EOFError) as err:
        sys.exit(f"Restore stopped. {err}")


if __name__ == "__main__":
    main()
