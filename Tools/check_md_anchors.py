"""List Markdown links whose #anchor no longer matches a heading in the target file.

  python Tools/check_md_anchors.py [--ref HEAD]

Checks every tracked .md file (archives excluded). With --ref it also reports whether the link was already broken at
that revision, so a style pass can be held to "no new broken anchors". Exit code 1 when a new one exists.
"""
import re
import subprocess
import sys
from pathlib import Path

ROOT = Path(__file__).resolve().parent.parent
LINK = re.compile(r"\]\(([^)\s#]*)#([^)\s]+)\)")


def slugs(text):
    out, seen, fenced = set(), {}, False
    for line in text.splitlines():
        if line.strip().startswith("```"):
            fenced = not fenced
        m = None if fenced else re.match(r"^#{1,6}\s+(.+?)\s*#*\s*$", line)
        if not m:
            continue
        h = re.sub(r"\[([^\]]*)\]\([^)]*\)", r"\1", m.group(1))
        h = re.sub(r"[`*_~]", "", h).strip().lower()
        s = re.sub(r"[^\w\- ]", "", h, flags=re.U).replace(" ", "-")
        k = seen.get(s, 0)
        seen[s] = k + 1
        out.add(s if k == 0 else f"{s}-{k}")
    for a in re.findall(r"""<a\s+(?:name|id)=["']([^"']+)["']""", text):
        out.add(a.lower())
    return out


def at(rev, rel):
    r = subprocess.run(["git", "-C", str(ROOT), "show", f"{rev}:{rel}"], capture_output=True)
    return r.stdout.decode("utf-8", "replace") if r.returncode == 0 else None


def main():
    rev = sys.argv[sys.argv.index("--ref") + 1] if "--ref" in sys.argv else "HEAD"
    files = subprocess.run(["git", "-C", str(ROOT), "ls-files", "*.md"], capture_output=True, text=True).stdout.split("\n")
    files = [f for f in files if f and "/archive/" not in f and not f.startswith(("Assets/", "Packages/"))]
    new = old = 0
    cache = {}
    for rel in files:
        p = ROOT / rel
        if not p.exists():
            continue
        text = p.read_text(encoding="utf-8", errors="replace")
        for target, anchor in LINK.findall(text):
            if target.startswith(("http:", "https:")) or (target and not target.lower().endswith(".md")):
                continue
            trel = rel if not target else (Path(rel).parent / target).as_posix()
            trel = str(Path(trel)).replace("\\", "/")
            tp = (ROOT / trel).resolve()
            if not tp.exists():
                continue
            key = str(tp)
            if key not in cache:
                cache[key] = slugs(tp.read_text(encoding="utf-8", errors="replace"))
            if anchor.lower() in cache[key]:
                continue
            trel_git = tp.relative_to(ROOT).as_posix()
            before = at(rev, trel_git)
            was_ok = before is not None and anchor.lower() in slugs(before)
            if was_ok:
                new += 1
                print(f"NEW  {rel} -> {trel_git}#{anchor}")
            else:
                old += 1
    print(f"new broken anchors: {new}; broken before the change as well: {old}")
    return 1 if new else 0


if __name__ == "__main__":
    sys.exit(main())
