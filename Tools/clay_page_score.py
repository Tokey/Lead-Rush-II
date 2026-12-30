"""Score the prose of the explainer page with ClayValuator (task B425).

  python Tools/clay_page_score.py                      every tab and the whole page, from the built page
  python Tools/clay_page_score.py --fresh              build to a private temporary file first, then score
  python Tools/clay_page_score.py --zone game          one tab (repeat for more), from a private fresh build with --fresh
  python Tools/clay_page_score.py --zone game --section game-score
  python Tools/clay_page_score.py --src Docs/Hub/src/tabs/01-game.html [a_variant.html ...]
                                                       expand the macros of source files and score each one
  python Tools/clay_page_score.py --text draft.md [...]     score plain Markdown drafts (no extraction)
  options: --model dev|sealed   --exact (bfloat16 embeddings, slow)   --json F   --dump DIR (write the extracted texts)   --components

Run it with the Python of Project Clay (H:/Project Clay/Clay/.venv/Scripts/python.exe, or set CLAY_ROOT).
Project Clay is only read. Processor only, 4 threads, below normal priority. The model is loaded once per run, and every
file named on one command line is scored by that one process. Window embeddings are cached in --cache, so a second run
on an edited tab only embeds what changed. Embeddings are computed in float32 for speed; --exact gives the
number of `python -m clayvaluator score` on the dumped text. --model sealed is the final judge and is not for the writing loop.

WHAT IS SCORED (these rules are fixed). The built page is read, each tab in document order:
  the tab title and lead; section headings; paragraphs; list items; figure and table captions; notes and cards; for each
  interactive figure its title (data-title), its instruction line (data-do) and its caption; for each quiz the question
  and the explanation (why); table cells that are sentences (8 words or more, or 4 words or more ending in . ? !); in the
  glossary tab every entry (term as heading, definition and "more" as paragraphs, alphabetic as the page sorts them).
  Each block is one paragraph. Headings, note labels and summaries are written as Markdown headings: ClayValuator reads
  those as section titles, not as running text, as it does in a paper. A paragraph without end punctuation gets a
  period, so that the Markdown reader cannot take it for a heading.

WHAT IS LEFT OUT, and why:
  script, style, images, canvas, SVG              not prose
  header bar, tab strip, footer, guide panel, nav   chrome of the page, not a tab
  buttons (except glossary terms inside a sentence), inputs, labels, outputs     controls
  table header cells, table cells that are not sentences     names, numbers, single words
  number tiles (.tiles), date chips (.tag), tab eyebrow      labels and values, not sentences
  formula blocks (.formula), wire samples (.wire), <pre>     code
  quiz answer options                                  choices, not statements
  blocks under 4 words without end punctuation, and single words      labels
  text that the figures write with JavaScript (readouts, messages, legends, details shown on a click, the prompt and
  ledger rows)                                       it changes with the reader's input, and it holds the ledger data
                                                     and the quotes of the owner; none of it is standing text of the page
  the knowledge base and digest of the guide          not shown on the page
Moving visible prose into one of the left-out places to change a score is not allowed.
"""
import argparse
import contextlib
import glob
import hashlib
import io
import json
import os
import re
import sys
import tempfile
import time
from html.parser import HTMLParser
from pathlib import Path

os.environ["CUDA_VISIBLE_DEVICES"] = "-1"
for _v in ("OMP_NUM_THREADS", "MKL_NUM_THREADS", "OPENBLAS_NUM_THREADS"):
    os.environ[_v] = "4"
os.environ.setdefault("HF_HUB_OFFLINE", "1")
os.environ.setdefault("TOKENIZERS_PARALLELISM", "false")
os.environ.setdefault("HF_HUB_DISABLE_PROGRESS_BARS", "1")
sys.dont_write_bytecode = True  # nothing is written into Project Clay

ROOT = Path(__file__).resolve().parent.parent
PAGE = ROOT / "Lead_Rush_II_Explained.html"
CLAY = Path(os.environ.get("CLAY_ROOT", "H:/Project Clay/Clay"))

VOID = {"img", "input", "br", "meta", "link", "hr", "source", "area", "base", "col", "embed", "wbr"}
SKIP_TAGS = {"script", "style", "nav", "input", "label", "output", "select", "textarea", "svg", "canvas", "thead", "th",
             "pre", "img", "template"}
SKIP_CLASSES = {"eyebrow", "tag", "formula", "wire", "tiles", "toc", "gl-tools"}
BLOCK = {"p", "li", "figcaption", "summary", "h1", "h2", "h3", "h4", "h5", "h6", "td", "div", "section", "ul", "ol", "table",
         "tbody", "tr", "figure", "header", "details", "dd", "dt"}
HEADING = {"h1", "h2", "h3", "h4", "h5", "h6", "summary"}


# ------------------------------------------------------------------------------------------------------------ extraction
class Node:
    def __init__(self, tag, attrs):
        self.tag, self.attrs, self.kids = tag, dict(attrs), []

    @property
    def classes(self):
        return set((self.attrs.get("class") or "").split())


class Tree(HTMLParser):
    def __init__(self):
        super().__init__(convert_charrefs=True)
        self.root = Node("root", {})
        self.stack = [self.root]

    def handle_starttag(self, tag, attrs):
        n = Node(tag, attrs)
        self.stack[-1].kids.append(n)
        if tag not in VOID:
            self.stack.append(n)

    def handle_startendtag(self, tag, attrs):
        self.stack[-1].kids.append(Node(tag, attrs))

    def handle_endtag(self, tag):
        for i in range(len(self.stack) - 1, 0, -1):
            if self.stack[i].tag == tag:
                del self.stack[i:]
                return

    def handle_data(self, data):
        self.stack[-1].kids.append(data)


def parse_html(text):
    t = Tree()
    t.feed(text)
    t.close()
    return t.root


def find(node, pred):
    for k in node.kids:
        if isinstance(k, Node):
            if pred(k):
                yield k
            else:
                yield from find(k, pred)


def clean(s):
    return re.sub(r"\s+", " ", s).strip()


class Blocks:
    """Blocks of one tab as (kind, text), kind 'h' (heading) or 'p'."""

    def __init__(self):
        self.out, self.buf = [], []

    def add(self, kind, text):
        t = clean(text)
        words = len(t.split())
        if words < 2 or not re.search(r"[A-Za-z]", t):
            return
        if kind == "p":
            ended = re.search(r"[.?!][\"')\]]*$", t)
            if words < 4 and not ended:
                return
            if not ended:
                t = t.rstrip(":;,") + "."
        self.out.append((kind, t))

    def flush(self, kind="p"):
        t = "".join(self.buf)
        self.buf = []
        if t.strip():
            self.add(kind, t)

    def walk(self, n):
        if isinstance(n, str):
            self.buf.append(n)
            return
        cls = n.classes
        if n.tag in SKIP_TAGS or cls & SKIP_CLASSES or (n.tag == "button" and "g" not in cls):
            return
        if n.tag == "br":
            self.buf.append(" ")
            return
        if n.tag == "td":
            self.flush()
            inner = Blocks()
            for k in n.kids:
                inner.walk(k)
            inner.flush()
            t = clean(" ".join(x for _, x in inner.out) if inner.out else text_of(n))
            w = len(t.split())
            if w >= 8 or (w >= 4 and re.search(r"[.?!][\"')\]]*$", t)):
                self.add("p", t)
            return
        kind = "h" if n.tag in HEADING or (n.tag == "b" and "k" in cls) else None
        block = n.tag in BLOCK or kind == "h"
        if block:
            self.flush()
        if n.tag == "figure" and "ride" in cls:
            self.add("h", n.attrs.get("data-title") or "")
            self.add("p", n.attrs.get("data-do") or "")
        if n.attrs.get("data-quiz"):
            for q in json.loads(n.attrs["data-quiz"]):
                self.add("p", strip_inline(q.get("q", "")))
                self.add("p", strip_inline(q.get("why", "")))
        for k in n.kids:
            self.walk(k)
        if block:
            self.flush(kind or "p")


def text_of(n):
    if isinstance(n, str):
        return n
    if n.tag in SKIP_TAGS:
        return ""
    return "".join(text_of(k) for k in n.kids)


def strip_inline(s):
    return clean(re.sub(r"<[^>]+>", "", s))


def blocks_of(node):
    b = Blocks()
    b.walk(node)
    b.flush()
    return b.out


def glossary_blocks(g):
    b = Blocks()
    for k in sorted(g, key=lambda k: g[k]["t"].lower()):
        e = g[k]
        t = clean(strip_inline(e["t"]))
        if t:
            b.out.append(("h", t))
        b.add("p", strip_inline(e.get("d", "")))
        b.add("p", strip_inline(e.get("more", "")))
    return b.out


def extract_page(html_text):
    """{tab id: {'title', 'blocks', 'sections': {section id: blocks}}} of a built page, in page order."""
    m = re.search(r'<script type="application/json" id="lr-data">(.*?)</script>', html_text, re.S)
    data = json.loads(m.group(1)) if m else {}
    root = parse_html(re.sub(r"<script\b.*?</script>", " ", html_text, flags=re.S))
    zones = {}
    for z in find(root, lambda n: n.tag == "section" and "zone" in n.classes):
        blocks = blocks_of(z)
        zid = z.attrs.get("id", "?")
        if zid == "glossary":
            blocks += glossary_blocks(data.get("glossary", {}))
        secs = {s.attrs.get("id", "?"): blocks_of(s) for s in find(z, lambda n: n.tag == "section" and "sec" in n.classes)}
        zones[zid] = {"title": z.attrs.get("aria-label", zid), "blocks": blocks, "sections": secs}
    return zones


def to_markdown(blocks):
    return "\n\n".join(("## " + t) if k == "h" else t for k, t in blocks) + "\n"


def n_words(blocks):
    return sum(len(t.split()) for k, t in blocks if k == "p")


# --------------------------------------------------------------------------------------------------------------- building
def build_private():
    """Run Tools/build_hub.py into a temporary file (the page in the repository is not touched) and keep its Builder."""
    sys.path.insert(0, str(ROOT / "Tools"))
    import build_hub
    fd, tmp = tempfile.mkstemp(suffix=".html", prefix="lrhub_")
    os.close(fd)
    build_hub.OUT = Path(tmp)
    kept = []
    init = build_hub.Builder.__init__

    def keep(self, *a, **k):
        init(self, *a, **k)
        kept.append(self)

    build_hub.Builder.__init__ = keep
    argv, sys.argv = sys.argv, ["build_hub.py"]
    log = io.StringIO()
    try:
        with contextlib.redirect_stdout(log):
            build_hub.main()
    except SystemExit:
        print("BUILD PROBLEMS:\n" + "\n".join(l for l in log.getvalue().splitlines() if "PROBLEM" in l or "STYLE" in l), file=sys.stderr)
    finally:
        sys.argv = argv
    page = Path(tmp).read_text(encoding="utf-8")
    os.unlink(tmp)
    return page, kept[0]


def extract_source(path, builder):
    raw = Path(path).read_text(encoding="utf-8")
    if "<!--HLI_ROUNDS-->" in raw:
        import build_hub
        raw = raw.replace("<!--HLI_ROUNDS-->", build_hub.hli_rounds())
    head = re.match(r'\s*<!--tab id="([a-z0-9]+)" nav="([^"]+)" title="([^"]+)" kicker="([^"]*)"-->', raw)
    before = len(builder.problems)
    body = builder.expand(raw[head.end():] if head else raw, Path(path).name)
    for p in builder.problems[before:]:
        print("BUILD PROBLEM " + p, file=sys.stderr)
    if head:
        body = f"<h1>{head.group(3)}</h1>" + body
    blocks = blocks_of(parse_html(body))
    if head and head.group(1) == "glossary":
        blocks += glossary_blocks(builder.glossary)
    return blocks


# ---------------------------------------------------------------------------------------------------------------- scoring
class Scorer:
    """ClayValuator, loaded once. score(markdown) -> dict."""

    def __init__(self, model="dev", cache=None, exact=False):
        self.exact = exact
        try:  # below normal priority: games are measured on this machine
            if os.name == "nt":
                import ctypes
                k = ctypes.windll.kernel32
                k.GetCurrentProcess.restype = ctypes.c_void_p
                k.SetPriorityClass.argtypes = [ctypes.c_void_p, ctypes.c_uint32]
                k.SetPriorityClass(k.GetCurrentProcess(), 0x4000)
            else:
                os.nice(10)
        except Exception:  # noqa: BLE001
            pass
        sys.path.insert(0, str(CLAY / "evaluator"))
        import numpy as np
        import logging
        import torch
        for noisy in ("huggingface_hub", "sentence_transformers", "transformers"):
            logging.getLogger(noisy).setLevel(logging.CRITICAL)
        torch.set_num_threads(4)
        from clayvaluator import embed
        from clayvaluator.score import Evaluator, NothingToScore
        self.np, self.NothingToScore = np, NothingToScore
        self._cache_embeddings(embed, cache)
        self.ev = Evaluator(CLAY, model)

    def _cache_embeddings(self, embed, cache):
        np = self.np
        self.cache_dir = Path(cache) if cache else None
        store, new = {}, {}
        if self.cache_dir and self.cache_dir.exists():
            for f in glob.glob(str(self.cache_dir / "*.npz")):
                try:
                    with np.load(f) as z:
                        store.update({k: z[k] for k in z.files})
                except Exception:  # noqa: BLE001  (a file another process is writing)
                    pass

        def cached(chunks, key, batch_size=64):
            if not chunks:
                return np.zeros((0, 768), dtype=np.float32)
            wins = [embed.windows(ch["sents"]) for ch in chunks]
            name = {w: key + ("_x_" if self.exact else "_f_") + hashlib.sha1(w.encode("utf-8")).hexdigest() for ws in wins for w in ws}
            todo = [w for w, h in name.items() if h not in store]
            if todo:
                m = embed.get_model(key)
                if not self.exact:
                    m.float()  # the checkpoints load as bfloat16, which is 4 to 6 times slower on a processor
                E = m.encode(todo, batch_size=8, normalize_embeddings=True, show_progress_bar=False,
                                                convert_to_numpy=True)
                for w, e in zip(todo, E):
                    store[name[w]] = new[name[w]] = e
            out = np.zeros((len(chunks), 768), dtype=np.float32)
            for i, ws in enumerate(wins):
                v = np.mean([store[name[w]] for w in ws], axis=0)
                out[i] = v / (np.linalg.norm(v) or 1.0)
            return out

        embed.embed_chunks = cached
        self._new = new

    def save_cache(self):
        if self.cache_dir and self._new:
            self.cache_dir.mkdir(parents=True, exist_ok=True)
            tmp = self.cache_dir / f"{os.getpid()}_{time.time_ns()}.tmp"
            with open(tmp, "wb") as fh:
                self.np.savez(fh, **self._new)
            tmp.replace(tmp.with_suffix(".npz"))
            self._new.clear()

    def score(self, markdown, name=""):
        from clayvaluator.ingest import extract_text
        from clayvaluator.features import parse_document
        try:
            rep = self.ev.score_parsed(parse_document(extract_text(markdown, is_text=True)), source=name, with_text=False)
        except self.NothingToScore as e:
            return {"name": name, "error": str(e)}
        s, np = rep["scores"], self.np
        comps = {}
        for p in ("tokey", "claypool"):
            keys = rep["chunks"][0]["components"][p]
            comps[p] = {c: round(float(np.average([ch["components"][p][c] for ch in rep["chunks"]],
                                                  weights=[ch["n_words"] for ch in rep["chunks"]])), 3) for c in keys}
        return {"name": name, "words": rep["n_words"], "chunks": len(rep["chunks"]),
                "student": round(100 * s["tokey"]["score"], 2), "advisor": round(100 * s["claypool"]["score"], 2),
                "blend": round(100 * s["blend"]["score"], 2),
                "copy_guard": rep["copy_guard"].get("status"), "copy_dropped": len(rep["copy_guard"].get("dropped") or []),
                "components": comps, "register": rep["register"],
                "habits": [h for h in rep.get("habits", []) if h["scope"] == "document"],
                "actions": rep["actions"][:14],
                "chunk_scores": [{"first": c["first"], "n_words": c["n_words"], "student": round(100 * c["tokey"], 1),
                                  "advisor": round(100 * c["claypool"], 1), "blend": round(100 * c["blend"], 1)} for c in rep["chunks"]]}


def main():
    ap = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    ap.add_argument("--page", default=str(PAGE))
    ap.add_argument("--fresh", action="store_true")
    ap.add_argument("--zone", action="append", default=[])
    ap.add_argument("--section", action="append", default=[])
    ap.add_argument("--src", nargs="+", default=[])
    ap.add_argument("--text", nargs="+", default=[])
    ap.add_argument("--model", default="dev", choices=["dev", "sealed"])
    ap.add_argument("--json")
    ap.add_argument("--dump")
    ap.add_argument("--no-score", action="store_true", help="only extract (with --dump)")
    ap.add_argument("--components", action="store_true")
    ap.add_argument("--exact", action="store_true", help="embed in bfloat16 as `-m clayvaluator score` does (slow)")
    ap.add_argument("--cache", default=str(Path(tempfile.gettempdir()) / "clay_page_emb"))
    a = ap.parse_args()

    jobs = []  # (name, markdown, prose words)
    if a.text:
        jobs = [(Path(f).name, Path(f).read_text(encoding="utf-8"), None) for f in a.text]
    elif a.src:
        _, builder = build_private()
        for f in a.src:
            b = extract_source(f, builder)
            jobs.append((Path(f).name, to_markdown(b), n_words(b)))
    else:
        page = build_private()[0] if a.fresh else Path(a.page).read_text(encoding="utf-8")
        zones = extract_page(page)
        for z in a.zone:
            if z not in zones:
                ap.error(f"no tab '{z}'; tabs: {', '.join(zones)}")
        pick = a.zone or list(zones)
        if a.section:
            for s in a.section:
                found = [zones[z]["sections"][s] for z in pick if s in zones[z]["sections"]]
                if not found:
                    ap.error(f"no section '{s}'")
                jobs.append((s, to_markdown(found[0]), n_words(found[0])))
        else:
            jobs = [(z, to_markdown(zones[z]["blocks"]), n_words(zones[z]["blocks"])) for z in pick]
            if not a.zone:
                every = [x for z in zones.values() for x in z["blocks"]]
                jobs.append(("WHOLE", to_markdown(every), n_words(every)))

    if a.dump:
        d = Path(a.dump)
        d.mkdir(parents=True, exist_ok=True)
        for name, md, _ in jobs:
            (d / (re.sub(r"\.(html|md)$", "", name) + ".md")).write_text(md, encoding="utf-8", newline="\n")
    if a.no_score:
        for name, _, w in jobs:
            print(f"{name:20s} {w} words")
        return

    sc = Scorer(a.model, a.cache, a.exact)
    out = []
    print(f"model {a.model} | scores in %, blend = 0.6 student + 0.4 advisor")
    print(f"{'text':22s} {'words':>6s} {'student':>8s} {'advisor':>8s} {'blend':>7s}  copy guard")
    for name, md, _ in jobs:
        r = sc.score(md, name)
        sc.save_cache()
        out.append(r)
        if "error" in r:
            print(f"{name:22s} {r['error']}")
            continue
        print(f"{name:22s} {r['words']:6d} {r['student']:8.2f} {r['advisor']:8.2f} {r['blend']:7.2f}  "
              f"{r['copy_guard']} ({r['copy_dropped']} dropped)", flush=True)
        if a.components:
            for p, label in (("tokey", "student"), ("claypool", "advisor")):
                print(f"    {label}: " + " ".join(f"{c}={v:.2f}" for c, v in r["components"][p].items()))
    if a.json:
        Path(a.json).write_text(json.dumps(out, indent=1, default=float), encoding="utf-8")


if __name__ == "__main__":
    main()
