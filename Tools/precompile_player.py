"""Compiles the script libraries of a built player ahead of time (B290).

The player ships its libraries as plain IL, so the runtime compiles every method at its first call, in the frame that calls it.
This tool runs Microsoft's crossgen2 over <build>/Managed and puts the libraries back with machine code beside the IL (ReadyToRun).
The IL stays in the file: when the runtime does not accept the machine code of a method, it compiles that method as before.

    py -3 Tools/precompile_player.py <build folder>              compile all libraries (the plain ones are kept, see --keep)
    py -3 Tools/precompile_player.py <build folder> --only LR2.Runtime.dll
    py -3 Tools/precompile_player.py <build folder> --check      say which libraries hold machine code, change nothing
    py -3 Tools/precompile_player.py <build folder> --undo       put the plain libraries back

crossgen2 comes from the public NuGet package microsoft.netcore.app.crossgen2.win-x64, in the version of the player's
System.Private.CoreLib. Lay the .nupkg in _Local/crossgen2_pkg/pkg.nupkg. The tool works at low priority.
"""
import argparse
import concurrent.futures
import hashlib
import json
import os
import shutil
import struct
import subprocess
import sys
import zipfile
from pathlib import Path

ROOT = Path(__file__).resolve().parent.parent
LOW = 0x4000 if os.name == "nt" else 0   # BELOW_NORMAL_PRIORITY_CLASS


def header(path):
    """(is a .NET library, holds machine code) from the CLR header of the file."""
    data = Path(path).read_bytes()
    if data[:2] != b"MZ":
        return False, False
    pe = struct.unpack_from("<I", data, 0x3C)[0]
    if data[pe:pe + 4] != b"PE\0\0":
        return False, False
    sections, optional = struct.unpack_from("<H", data, pe + 6)[0], struct.unpack_from("<H", data, pe + 20)[0]
    start = pe + 24
    folders = start + (112 if struct.unpack_from("<H", data, start)[0] == 0x20B else 96)
    rva = struct.unpack_from("<I", data, folders + 14 * 8)[0]
    if not rva:
        return False, False
    for i in range(sections):
        s = start + optional + i * 40
        size, at, raw_size, raw = struct.unpack_from("<IIII", data, s + 8)
        if at <= rva < at + max(size, raw_size):
            clr = raw + rva - at
            native = struct.unpack_from("<II", data, clr + 64)     # ManagedNativeHeader
            return True, native[0] != 0
    return False, False


def digest(path):
    return hashlib.sha256(Path(path).read_bytes()).hexdigest()


def compiler(package):
    """The path of crossgen2, unpacked beside its package."""
    target = package.parent / "unpacked"
    if not target.is_dir():
        with zipfile.ZipFile(package) as z:
            for name in z.namelist():
                if not (target / name).resolve().is_relative_to(target.resolve()):
                    raise SystemExit(f"the package holds a path outside its folder: {name}")
            z.extractall(target)
    for name in ("crossgen2.exe", "crossgen2.dll"):
        found = sorted(target.rglob(name))
        if found:
            return [str(found[0])] if name.endswith(".exe") else ["dotnet", str(found[0])]
    raise SystemExit(f"no crossgen2 in {package}")


def compile_one(tool, dll, managed, out, threads):
    target = out / dll.name
    line = tool + [str(dll), "-o", str(target), "-r", str(managed / "*.dll"), "--targetos", "windows", "--targetarch", "x64",
                   "-O", "--parallelism", str(threads)]
    done = subprocess.run(line, capture_output=True, text=True, creationflags=LOW)
    if done.returncode != 0 or not target.is_file() or not header(target)[1]:
        target.unlink(missing_ok=True)
        said = (done.stdout + done.stderr).strip().splitlines()
        return dll.name, said[0][:200] if said else f"exit {done.returncode}"
    return dll.name, None


def main():
    ap = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    ap.add_argument("build", type=Path)
    ap.add_argument("--package", type=Path, default=ROOT / "_Local/crossgen2_pkg/pkg.nupkg")
    ap.add_argument("--keep", type=Path, help="folder for the plain libraries (default: <build folder>_plain beside the build)")
    ap.add_argument("--only", action="append", help="name of a library; can be given more than once")
    ap.add_argument("--jobs", type=int, default=4, help="libraries at the same time")
    ap.add_argument("--threads", type=int, default=2, help="threads per library")
    ap.add_argument("--check", action="store_true")
    ap.add_argument("--undo", action="store_true")
    a = ap.parse_args()

    build = a.build.resolve()
    managed = build / "Managed"
    if not managed.is_dir():
        raise SystemExit(f"no Managed folder in {build}")
    keep = (a.keep or build.with_name(build.name + "_plain")).resolve()
    if keep.is_relative_to(build):
        raise SystemExit("--keep must lie outside the build, or the plain libraries would be shipped")

    # what this tool has put into the build (name: hash of the compiled library). Only those are its own to take out again: a library
    # with another hash belongs to a newer build, and its old copy must never go back into it
    listed = keep / "compiled.json"
    put = json.loads(listed.read_text()) if listed.is_file() else {}
    ours = {n: h for n, h in put.items() if (keep / n).is_file() and (managed / n).is_file() and digest(managed / n) == h}

    if a.undo:
        for n in sorted(ours):
            shutil.copy2(keep / n, managed / n)
        ready = [f.name for f in sorted(managed.glob("*.dll")) if header(f)[1] and f.name != "System.Private.CoreLib.dll"]
        print(f"{len(ours)} plain libraries put back")
        for n in ready:
            print("  still holds machine code, no plain copy:", n)
        return 0 if ours and not ready else 1

    kinds = {f: header(f) for f in sorted(managed.glob("*.dll"))}
    if a.check:
        ready = [f for f, k in kinds.items() if k[1]]
        plain = [f for f, k in kinds.items() if k[0] and not k[1]]
        print(f"{len(ready)} libraries with machine code, {len(plain)} without, {len(kinds) - len(ready) - len(plain)} not .NET")
        return 0

    todo = [f for f, k in kinds.items() if k[0] and not k[1] and (not a.only or f.name in a.only)]
    missing = set(a.only or []) - {f.name for f in kinds}
    if missing:
        raise SystemExit("not in the build: " + ", ".join(sorted(missing)))
    if not todo:
        print("nothing to compile: all named libraries hold machine code")
        return 0
    tool = compiler(a.package.resolve())
    # a copy stays as long as its library in the build is the one compiled from it; copies of an older build go
    keep.mkdir(parents=True, exist_ok=True)
    for f in keep.glob("*.dll"):
        if f.name not in ours:
            f.unlink()
    out = keep / "work"
    shutil.rmtree(out, ignore_errors=True)
    out.mkdir()
    before = sum(f.stat().st_size for f in todo)
    failed = []
    with concurrent.futures.ThreadPoolExecutor(max(1, a.jobs)) as pool:
        for name, fault in pool.map(lambda f: compile_one(tool, f, managed, out, max(1, a.threads)), todo):
            if fault:
                failed.append(f"{name}: {fault}")
    # swapped only now: every library was compiled against the plain ones
    made = sorted(out.glob("*.dll"))
    for f in made:
        shutil.copy2(managed / f.name, keep / f.name)
    listed.write_text(json.dumps({**ours, **{f.name: digest(f) for f in made}}, indent=1))
    for f in made:
        shutil.copyfile(f, managed / (f.name + ".new"))
        os.replace(managed / (f.name + ".new"), managed / f.name)     # whole or not at all
    after = sum((managed / f.name).stat().st_size for f in todo)
    shutil.rmtree(out, ignore_errors=True)
    print(f"{len(made)} of {len(todo)} libraries compiled, {before / 1e6:.1f} MB became {after / 1e6:.1f} MB; the plain ones are in {keep}")
    for line in failed:
        print("  stays plain:", line)
    return 0 if made else 1


if __name__ == "__main__":
    sys.exit(main())
