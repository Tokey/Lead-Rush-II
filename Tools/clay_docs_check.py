"""Fact-preservation check for a style rewrite of a doc (Clay pass).

Compares a rewritten Markdown or HTML file with a reference version (default: the same path at git HEAD) and lists
what the rewrite lost: numbers, links, image paths, code spans, headings, table rows. A style pass may change
sentences, never facts, so every "missing" line is a defect unless the note next to it explains why.

  python Tools/clay_docs_check.py <file> [<file> ...] [--ref <git-rev>] [--ref-file <path>] [--max 40]

It also counts the hard-rule violations that are cheap to detect (em dashes, contractions, exclamation marks,
second person) in prose, outside code. Exit code 1 when anything is missing.
"""
import collections
import html
import re
import subprocess
import sys
from pathlib import Path

ROOT = Path(__file__).resolve().parent.parent

NUM = re.compile(r"(?<![A-Za-z_])[-+]?\d[\d,]*(?:\.\d+)?%?")
LINK = re.compile(r"\]\(([^)\s]+)")
HREF = re.compile(r"""(?:href|src)\s*=\s*["']([^"']+)["']""", re.I)
URL = re.compile(r"https?://[^\s)>\"'`\]]+")
CODE = re.compile(r"`([^`\n]+)`")
FENCE = re.compile(r"^(```|~~~)")
CONTR = re.compile(
    r"\b(don't|doesn't|didn't|can't|won't|isn't|aren't|wasn't|weren't|it's|that's|there's|we're|they're|let's|"
    r"haven't|hasn't|wouldn't|couldn't|shouldn't|you're|we've|I'm|we'll|you'll)\b", re.I)
SECOND = re.compile(r"\b(you|your|yours)\b", re.I)


def ref_text(path: Path, rev: str) -> str:
    rel = path.resolve().relative_to(ROOT).as_posix()
    out = subprocess.run(["git", "-C", str(ROOT), "show", f"{rev}:{rel}"], capture_output=True)
    if out.returncode != 0:
        raise SystemExit(f"no {rel} at {rev}")
    return out.stdout.decode("utf-8", "replace")


def norm_num(tok: str) -> str:
    t = tok.replace(",", "").lstrip("+")
    if t.endswith("%"):
        t = t[:-1]
    if "." in t:
        t = t.rstrip("0").rstrip(".")
    return t or "0"


def split(text: str, is_html: bool):
    """Return (prose, code) where code holds fenced blocks, inline code and, for HTML, tags, scripts and styles."""
    if is_html:
        code = "\n".join(re.findall(r"<(?:script|style)\b.*?</(?:script|style)>", text, flags=re.S | re.I))
        body = re.sub(r"<(?:script|style)\b.*?</(?:script|style)>", " ", text, flags=re.S | re.I)
        prose = html.unescape(re.sub(r"<[^>]+>", " ", body))
        return prose, code
    prose, code, fenced = [], [], False
    for line in text.splitlines():
        if FENCE.match(line.strip()):
            fenced = not fenced
            continue
        (code if fenced else prose).append(line)
    return "\n".join(prose), "\n".join(code)


def facts(text: str, is_html: bool):
    prose, code = split(text, is_html)
    f = {}
    f["number"] = collections.Counter(norm_num(m.group(0)) for m in NUM.finditer(prose))
    links = LINK.findall(text) + HREF.findall(text) + URL.findall(text)
    f["link"] = collections.Counter(l.rstrip(".,;") for l in links)
    f["code span"] = collections.Counter(c.strip() for c in CODE.findall(prose)) if not is_html else collections.Counter()
    heads = re.findall(r"^#{1,6}\s+(.+?)\s*$", text, flags=re.M) if not is_html else \
        [re.sub(r"<[^>]+>", "", h).strip() for h in re.findall(r"<h[1-6][^>]*>(.*?)</h[1-6]>", text, flags=re.S | re.I)]
    f["heading"] = collections.Counter(heads)
    f["code block line"] = collections.Counter(l.strip() for l in code.splitlines() if l.strip()) if not is_html else collections.Counter()
    f["table rows"] = sum(1 for l in text.splitlines() if l.lstrip().startswith("|")) if not is_html else len(re.findall(r"<tr\b", text, flags=re.I))
    f["words"] = len(re.findall(r"\w+", prose))
    return f, prose


def lint(prose: str):
    prose = CODE.sub(" ", prose)
    prose = URL.sub(" ", prose)
    return {
        "em dash": prose.count("—"),
        "contraction": len(CONTR.findall(prose.replace("’", "'"))),
        "exclamation": len(re.findall(r"[A-Za-z]!(?:\s|$)", prose)),
        "second person": len(SECOND.findall(prose)),
    }


def main(argv):
    files, rev, ref_file, cap = [], "HEAD", None, 40
    it = iter(argv)
    for a in it:
        if a == "--ref":
            rev = next(it)
        elif a == "--ref-file":
            ref_file = next(it)
        elif a == "--max":
            cap = int(next(it))
        else:
            files.append(a)
    if not files:
        raise SystemExit(__doc__)
    bad = 0
    for name in files:
        p = Path(name)
        is_html = p.suffix.lower() in (".html", ".htm")
        new = p.read_text(encoding="utf-8", errors="replace")
        old = Path(ref_file).read_text(encoding="utf-8", errors="replace") if ref_file else ref_text(p, rev)
        fo, prose_o = facts(old, is_html)
        fn, prose_n = facts(new, is_html)
        print(f"== {name}")
        print(f"   words {fo['words']} -> {fn['words']} ({(fn['words'] - fo['words']) / max(1, fo['words']):+.0%}); "
              f"table rows {fo['table rows']} -> {fn['table rows']}")
        lo, ln = lint(prose_o), lint(prose_n)
        print("   hard rules (reference -> now): " + ", ".join(f"{k} {lo[k]} -> {ln[k]}" for k in lo))
        for kind in ("number", "link", "code span", "heading", "code block line"):
            missing = fo[kind] - fn[kind]
            n = sum(missing.values())
            if not n:
                continue
            bad += n
            print(f"   MISSING {kind}: {n} of {sum(fo[kind].values())}")
            for item, c in missing.most_common(cap):
                print(f"      {item}" + (f"  (x{c})" if c > 1 else ""))
            if len(missing) > cap:
                print(f"      ... {len(missing) - cap} more")
        if fn["table rows"] < fo["table rows"]:
            bad += fo["table rows"] - fn["table rows"]
            print(f"   MISSING table rows: {fo['table rows'] - fn['table rows']}")
    print(f"TOTAL missing items: {bad}")
    return 1 if bad else 0


if __name__ == "__main__":
    sys.exit(main(sys.argv[1:]))
