"""Full copy of a mod manager profile and of the game's LocalLow folder, to put both back exactly after test runs.

    python profile-snapshot.py take <dir> [profile name]     copy both, with a manifest (size, mtime, MD5 of every file)
    python profile-snapshot.py restore <dir> [profile name]  put back every file that differs, delete the files added since
    python profile-snapshot.py verify <dir> [profile name]   compare both with the manifest; exit 1 on any difference

The game must be closed. Run-scenario.sh only adds and removes its own files; the game and the mods also rewrite
existing ones at each launch (BepInEx/config, BepInEx/cache, LogOutput.log, saves and progression in LocalLow), which
only a full copy can put back.
"""
import hashlib
import json
import os
import shutil
import sys

LOCALLOW = os.path.join(os.environ["USERPROFILE"], "AppData", "LocalLow", "ZeekerssRBLX", "Lethal Company")


def profile_dir(name):
    return os.path.join(os.environ["APPDATA"], "Thunderstore Mod Manager", "DataFolder", "LethalCompany", "profiles", name)


def md5(path):
    digest = hashlib.md5()
    with open(path, "rb") as stream:
        for block in iter(lambda: stream.read(1 << 20), b""):
            digest.update(block)
    return digest.hexdigest()


def manifest(root):
    """Relative path to [size, mtime_ns, md5] for files, and to mtime_ns for directories (key ending with '/')."""
    files, dirs = {}, {}
    for current, _, names in os.walk(root):
        rel_dir = os.path.relpath(current, root).replace("\\", "/")
        dirs[rel_dir + "/"] = os.stat(current).st_mtime_ns  # the root itself is "./"
        for name in names:
            path = os.path.join(current, name)
            rel = name if rel_dir == "." else rel_dir + "/" + name
            stat = os.stat(path)
            files[rel] = [stat.st_size, stat.st_mtime_ns, md5(path)]
    return files, dirs


def areas(profile_name):
    return {"profile": profile_dir(profile_name), "locallow": LOCALLOW}


def take(snapshot, profile_name):
    os.makedirs(snapshot)
    result = {}
    for area, root in areas(profile_name).items():
        files, dirs = manifest(root)
        shutil.copytree(root, os.path.join(snapshot, area), copy_function=shutil.copy2)
        result[area] = {"root": root, "files": files, "dirs": dirs}
        print(f"{area}: {len(files)} files, {len(dirs)} directories copied from {root}")
    with open(os.path.join(snapshot, "manifest.json"), "w", encoding="utf-8") as stream:
        json.dump(result, stream)


def load(snapshot):
    with open(os.path.join(snapshot, "manifest.json"), encoding="utf-8") as stream:
        return json.load(stream)


def differences(saved, root):
    files, dirs = manifest(root)
    out = []
    for rel in sorted(set(saved["files"]) | set(files)):
        old, new = saved["files"].get(rel), files.get(rel)
        if new is None:
            out.append(("missing", rel))
        elif old is None:
            out.append(("added", rel))
        elif old[2] != new[2] or old[0] != new[0]:
            out.append(("content", rel))
        elif old[1] != new[1]:
            out.append(("mtime", rel))
    for rel in sorted(set(saved["dirs"]) | set(dirs)):
        if rel not in dirs:
            out.append(("missing", rel))
        elif rel not in saved["dirs"]:
            out.append(("added", rel))
        elif saved["dirs"][rel] != dirs[rel]:
            out.append(("dirdate", rel))
    return out


def restore(snapshot, profile_name):
    saved = load(snapshot)
    for area, root in areas(profile_name).items():
        copy = os.path.join(snapshot, area)
        changed = 0
        # A path that cannot be put back (locked, read-only) is reported and skipped, so the rest is still restored;
        # verify then lists what is left.
        for kind, rel in differences(saved[area], root):
            path = os.path.join(root, rel)
            try:
                if kind == "added":
                    if rel.endswith("/"):
                        continue  # removed below, once emptied
                    os.remove(path)
                elif rel.endswith("/"):
                    os.makedirs(path, exist_ok=True)
                    continue
                elif kind in ("missing", "content"):
                    os.makedirs(os.path.dirname(path), exist_ok=True)
                    shutil.copy2(os.path.join(copy, rel), path)
                else:
                    mtime = saved[area]["files"][rel][1]
                    os.utime(path, ns=(mtime, mtime))
            except OSError as error:
                print(f"{area}: FAILED  {rel}: {error}")
                continue
            changed += 1
            print(f"{area}: {kind:7} {rel}")
        # Directories added since the snapshot, deepest first, then every directory's date.
        _, dirs = manifest(root)
        for rel in sorted((d for d in dirs if d not in saved[area]["dirs"]), key=len, reverse=True):
            try:
                os.rmdir(os.path.join(root, rel))
                print(f"{area}: removed directory {rel}")
            except OSError as error:
                print(f"{area}: FAILED  {rel}: {error}")
        for rel, mtime in sorted(saved[area]["dirs"].items(), key=lambda d: len(d[0]), reverse=True):
            try:
                os.utime(os.path.join(root, rel), ns=(mtime, mtime))
            except OSError as error:
                print(f"{area}: FAILED  {rel}: {error}")
        print(f"{area}: {changed} file(s) put back or removed")


def verify(snapshot, profile_name):
    saved = load(snapshot)
    total = 0
    for area, root in areas(profile_name).items():
        diff = differences(saved[area], root)
        for kind, rel in diff:
            print(f"{area}: {kind:7} {rel}")
        print(f"{area}: {len(saved[area]['files'])} files (size, date, MD5) and {len(saved[area]['dirs'])} directories (date) compared, {len(diff)} difference(s)")
        total += len(diff)
    return total


def main():
    if len(sys.argv) < 3 or sys.argv[1] not in ("take", "restore", "verify"):
        print(__doc__)
        return 2
    command, snapshot = sys.argv[1], os.path.abspath(sys.argv[2])
    profile_name = sys.argv[3] if len(sys.argv) > 3 else "v81 - immersion"
    if command == "take":
        take(snapshot, profile_name)
    elif command == "restore":
        restore(snapshot, profile_name)
    else:
        return 1 if verify(snapshot, profile_name) else 0
    return 0


if __name__ == "__main__":
    sys.exit(main())
