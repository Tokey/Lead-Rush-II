"""Check and apply a code draft that an agent wrote outside Assets/ (a Gemini command-line session has no shell and cannot
compile, and nothing may be saved under Assets/ while a Unity run plays).

A draft is a folder, for example Tools/drafts/B247_icons/:

    README.md            what it does, what to check, what is left
    new/<repo path>      complete new files, under the path they get in the repository
    edits.json           changes to existing files: [{"file": "<repo path>", "old": "<exact text>", "new": "<text>"}, ...]

    python Tools/apply_draft.py Tools/drafts/B247_icons           only checks and says what would change
    python Tools/apply_draft.py Tools/drafts/B247_icons --apply   checks everything first, then writes everything

Each "old" text must occur exactly once in the file as it stands when that edit is applied (edits run in order). Line endings
of the target file are kept. New files never replace an existing one unless --overwrite is given. If one check fails, nothing
is written.
"""
import argparse
import json
import sys
from pathlib import Path

ROOT = Path(__file__).resolve().parent.parent
ALLOWED = ("Assets/LR2/", "Docs/", "Tools/", "README.md", "ProjectSettings/ProjectSettings.asset", "Assets/Settings/")


def repo_path(text):
    """The path inside the repository, or None when it points somewhere else or is not a place drafts may write to."""
    rel = text.replace("\\", "/").lstrip("/")
    full = (ROOT / rel).resolve()
    try:
        inside = full.relative_to(ROOT).as_posix()
    except ValueError:
        return None
    return full if inside.startswith(ALLOWED) else None


def main():
    ap = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    ap.add_argument("draft")
    ap.add_argument("--apply", action="store_true")
    ap.add_argument("--overwrite", action="store_true", help="new/ files may replace existing files")
    a = ap.parse_args()

    draft = Path(a.draft).resolve()
    problems, texts, newlines, new_files = [], {}, {}, []

    edits_file = draft / "edits.json"
    edits = json.loads(edits_file.read_text(encoding="utf-8-sig")) if edits_file.exists() else []
    for i, e in enumerate(edits, 1):
        path = repo_path(e.get("file", ""))
        if path is None or not path.is_file():
            problems.append(f"edit {i}: no such file, or not a place drafts may change: {e.get('file')}")
            continue
        if path not in texts:
            raw = path.read_bytes().decode("utf-8")
            newlines[path] = "\r\n" if "\r\n" in raw else "\n"
            texts[path] = raw.replace("\r\n", "\n")
        old, new = e["old"].replace("\r\n", "\n"), e["new"].replace("\r\n", "\n")
        n = texts[path].count(old) if old else 0
        if n != 1:
            problems.append(f"edit {i} ({path.name}): the old text occurs {n} times, it has to occur once: {old[:90]!r}")
            continue
        texts[path] = texts[path].replace(old, new)

    new_root = draft / "new"
    for src in sorted(p for p in new_root.rglob("*") if p.is_file()) if new_root.is_dir() else []:
        rel = src.relative_to(new_root).as_posix()
        dst = repo_path(rel)
        if dst is None:
            problems.append(f"new file outside the allowed folders: {rel}")
        elif dst.exists() and not a.overwrite:
            problems.append(f"new file exists already (use --overwrite or an edit): {rel}")
        else:
            new_files.append((src, dst))

    for path in texts:
        print(f"edit  {path.relative_to(ROOT).as_posix()}")
    for _, dst in new_files:
        print(f"new   {dst.relative_to(ROOT).as_posix()}")
    if problems:
        print(f"\n{len(problems)} problem(s), nothing written:")
        for p in problems:
            print("  " + p)
        return 1
    if not a.apply:
        print(f"\nOK: {len(edits)} edit(s) in {len(texts)} file(s), {len(new_files)} new file(s). Nothing written (no --apply).")
        return 0

    for path, text in texts.items():
        path.write_bytes(text.replace("\n", newlines[path]).encode("utf-8"))
    for src, dst in new_files:
        dst.parent.mkdir(parents=True, exist_ok=True)
        dst.write_bytes(src.read_bytes())
    print(f"\napplied: {len(edits)} edit(s) in {len(texts)} file(s), {len(new_files)} new file(s)")
    return 0


if __name__ == "__main__":
    sys.exit(main())
