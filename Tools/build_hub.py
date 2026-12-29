"""Build the one-page project explainer, "Lead Rush II explained".

  python Tools/build_hub.py            writes Lead_Rush_II_Explained.html (repo root, one self-contained file; the same
                                       file is published as the claude.ai artifact, where the guide becomes a chatbot)
  python Tools/build_hub.py --strict   also fails on any Clay hard-rule hit in the visible text

Sources are in Docs/Hub/src (shell, css, js, one HTML + JS file per tab, glossary.json, digest.md). The data is read from
the repository at build time: every HLI v3 bench record, the ledgers, the weapon definitions, the shipped bot profile and
the docs that feed the guide's knowledge base. Run it again after a bench or a doc change and the page is up to date.
"""
import argparse
import base64
import csv
import datetime
import html
import io
import json
import math
import re
import statistics
import subprocess
import sys
from collections import Counter, OrderedDict
from pathlib import Path

ROOT = Path(__file__).resolve().parent.parent
SRC = ROOT / "Docs" / "Hub" / "src"
OUT = ROOT / "Lead_Rush_II_Explained.html"
REPO_URL = "https://github.com/Tokey/Lead-Rush-II"


def read(p):
    return Path(p).read_text(encoding="utf-8")


def git(*args):
    try:
        return subprocess.run(["git", "-C", str(ROOT), *args], capture_output=True, text=True, encoding="utf-8").stdout.strip()
    except OSError:
        return ""


def rnd(v, d=2):
    return None if v is None else round(float(v), d)


# ----------------------------------------------------------------------------------------------------------- HLI v3
def feature_meanings():
    out = {}
    f = ROOT / "Docs/Research/HLI_v3/FEATURES.md"
    if f.exists():
        for line in read(f).splitlines():
            m = re.match(r"^\|\s*`([A-Z]_[A-Za-z0-9_]+)`\s*\|\s*(.*?)\s*\|\s*(.*?)\s*\|", line)
            if m:
                out[m.group(1)] = [m.group(2), m.group(3)]
    return out


def load_hli():
    cfg = json.loads(read(SRC / "hli_pools.json"))
    bad = cfg.get("confounded", {})
    pool_of = {t: name for name, p in cfg["pools"].items() for t in p["tags"]}
    runs, last, raw = [], None, {}
    for f in sorted((ROOT / "Docs/Research/HLI_v3/iterations").glob("v3i*.json")):
        if f.name.endswith("_profile.json"):
            continue
        d = json.loads(read(f))
        g = d["groups"].get("HumanFitted")
        if not g:
            continue
        ci = g.get("hli_ci80") or [None, None]
        raw[d["tag"]] = (float(g["hli"]), float(g.get("c2st_auc") or 0), float(g.get("hli_seg_mean") or 0))
        runs.append({
            "tag": d["tag"], "time": (d.get("time") or "")[:16].replace("T", " "), "note": d.get("note", ""),
            "hz": [round(x) for x in d.get("hz", [])], "fv": d.get("feature_version"),
            "hli": rnd(g["hli"]), "lo": rnd(ci[0], 1), "hi": rnd(ci[1], 1), "seg": rnd(g.get("hli_seg_mean")),
            "auc": rnd(g.get("c2st_auc"), 3), "C": rnd(g.get("C"), 3), "gate": rnd(g.get("gate"), 3),
            "nseg": g.get("n_segments"), "kd": rnd(g.get("kd")), "acc": rnd(g.get("acc"), 3), "psi": rnd(g.get("psi"), 1),
            "dom": {k: rnd(v, 3) for k, v in (g.get("domains") or {}).items()},
            "tells": [t["feature"] for t in (g.get("tells") or [])[:4]],
            "hl": rnd((d["groups"].get("HumanLike") or {}).get("hli"), 1),
            "bad": bad.get(d["tag"]), "pool": pool_of.get(d["tag"]),
            "segs": [rnd(x, 1) for x in g["explain"]["segments"]["hli_seg"]] if g.get("explain") else None,
        })
        if d["tag"] not in bad:
            last = (d, g)
    d, g = last
    e = g["explain"]
    mean = feature_meanings()
    detail = {
        "tag": d["tag"], "calibration": d.get("calibration"), "maps": [m.replace("LR2_", "") for m in d.get("maps", [])],
        "final": e["final"], "constants": e["constants"],
        "segs": e["segments"]["hli_seg"], "hsegs": e["segments"]["human_hli_seg"],
        "gate": {k: e["segments"].get(k) for k in ("gate_mean", "gate_lt1_share", "gate_human_mean", "n_biomech")},
        "domains": [{"d": x["domain"], "name": x["name"], "w": x["omega"], "n": x["n_features"], "S": rnd(x["S"], 4),
                     "Sh": rnd(x["S_human"], 4), "J": rnd(x["J"], 4)} for x in e["domains"]],
        "features": [[x["feature"], x["domain"], x["category"], rnd(x["similarity"], 3), rnd(x["loss"], 4), rnd(x["bot"], 4),
                      rnd(x["human"], 4), rnd(x["z_median"], 2)] + mean.get(x["feature"], ["", ""]) for x in e["features"]],
        "det": [[t["window_feature"], rnd(t["gain_share"], 3), rnd(t["human_median"], 3), rnd(t["bot_median"], 3)]
                for t in (g.get("detector_top") or [])],
    }
    by = {r["tag"]: r for r in runs}
    pools = OrderedDict()
    for name, p in cfg["pools"].items():
        rs = [by[t] for t in p["tags"] if t in by]
        if not rs:
            continue
        v = [raw[r["tag"]][0] for r in rs]  # unrounded scores, so the pooled mean and SD match the method document
        pools[name] = {"label": p["label"], "tags": [r["tag"] for r in rs], "n": len(rs), "mean": rnd(statistics.mean(v)),
                       "sd": rnd(statistics.stdev(v)) if len(v) > 1 else None, "lo": rnd(min(v)), "hi": rnd(max(v)),
                       "auc": rnd(statistics.mean([raw[r["tag"]][1] for r in rs]), 3), "seg": rnd(statistics.mean([raw[r["tag"]][2] for r in rs]), 1),
                       "nogate": p.get("nogate")}
    valid = [r for r in runs if not r["bad"]]
    best = max(valid, key=lambda r: r["hli"])
    suff_p = ROOT / "Docs/Research/HLI_v3/sufficiency.json"
    suff = [[c["k_matches"], c["alive_minutes_mean"], c["psi_heldout_mean"], c["psi_heldout_sd"], c["hli_heldout_mean"], c["hli_heldout_sd"]]
            for c in json.loads(read(suff_p))["curve"]] if suff_p.exists() else []
    return {"runs": runs, "detail": detail, "pools": pools, "target": 90, "human_mean": rnd(statistics.mean(detail["hsegs"])),
            "latest": valid[-1], "best": best, "shipped": cfg.get("shipped", {}), "suff": suff}


# ----------------------------------------------------------------------------------------------------------- ledgers
def rows(name):
    p = ROOT / "Docs/AI_Collaboration/data" / name
    if not p.exists():
        return []
    with open(p, encoding="utf-8", newline="") as fh:
        return list(csv.DictReader(fh))


def md_table(rel, ncol):
    """Rows of the first Markdown table with ncol columns in a generated summary file, as lists of plain strings."""
    p = ROOT / rel
    if not p.exists():
        return []
    out = []
    for line in p.read_text(encoding="utf-8").splitlines():
        if not line.startswith("|") or set(line) <= set("|-: "):
            continue
        cells = [c.strip().replace("**", "").replace("`", "") for c in line.strip().strip("|").split("|")]
        if len(cells) == ncol:
            out.append(cells)
    return out[1:] if out else []


def load_ledgers():
    tasks, bugs, prompts, feats, sugg = rows("tasks.csv"), rows("bugs.csv"), rows("prompts.csv"), rows("features.csv"), rows("suggestions.csv")

    def span(rs, key):
        vals = sorted(m.group(0) for m in (re.match(r"\d{4}-\d{2}-\d{2}", (r.get(key) or "").strip()) for r in rs) if m)
        return [vals[0], vals[-1]] if vals else [None, None]

    def top(rs, key, n=12):
        return [[k or "(blank)", v] for k, v in Counter((r.get(key) or "").strip() for r in rs).most_common(n)]

    def num(v):
        try:
            f = float(v)
            return int(f) if f == int(f) else round(f, 3)
        except (TypeError, ValueError):
            return None

    method = {r.get("id", ""): [r.get("method", ""), 1 if (r.get("measured_wrong_thing") or "").strip().lower() == "true" else 0] for r in rows("qa_defects_by_method.csv")}
    usage = rows("antigravity_usage.csv")
    tok = Counter()
    for r in usage:
        try:
            tok[(r.get("normalized_model") or r.get("model") or "?").strip()] += int(float(r.get("total_tokens") or 0))
        except ValueError:
            pass
    return {
        "tasks": {"n": len(tasks), "span": span(tasks, "when"), "by_agent": top(tasks, "agent"), "by_model": top(tasks, "model", 20),
                  "by_kind": top(tasks, "kind"), "by_outcome": top(tasks, "outcome"), "by_difficulty": top(tasks, "difficulty"),
                  "dots": [[r.get("id", ""), (r.get("when") or "")[5:16], r.get("agent", ""), r.get("model", ""), r.get("kind", ""), r.get("outcome", ""), r.get("difficulty", ""),
                            (r.get("title") or "")[:100]] for r in tasks]},
        "bugs": {"n": len(bugs), "span": span(bugs, "found"), "by_finder": top(bugs, "found_by_agent"), "by_cause": top(bugs, "caused_by_agent"),
                 "by_stage": top(bugs, "stage"), "by_found_by": top(bugs, "found_by"),
                 "dots": [[r.get("id", ""), (r.get("found") or "")[5:16], r.get("found_by", ""), r.get("stage", ""), r.get("caused_by_agent", ""), r.get("status", ""),
                           (r.get("description") or "")[:190], method.get(r.get("id", ""), ["", ""])[0], method.get(r.get("id", ""), ["", ""])[1]] for r in bugs]},
        "prompts": {"n": len(prompts), "span": span(prompts, "date"), "by_date": sorted(top(prompts, "date", 60)), "by_pattern": top(prompts, "pattern"),
                    "by_to": top(prompts, "to"), "by_spec": top(prompts, "spec"), "by_source": top(prompts, "source"),
                    "rows": [[r.get("pid", ""), (r.get("date") or "")[5:], r.get("time_et", ""), r.get("to", ""), r.get("pattern", ""), r.get("spec", ""), num(r.get("words")),
                              " ".join((r.get("text") or "").split())[:150]] for r in prompts if (r.get("source") or "").strip() == "verbatim" and (r.get("pattern") or "").strip()]},
        "features": {"n": len(feats), "span": span(feats, "date"), "by_origin": top(feats, "origin"), "by_agent": top(feats, "agent"),
                     "by_outcome": top(feats, "outcome"), "by_area": top(feats, "area", 20),
                     "dots": [[r.get("origin", ""), r.get("agent", ""), r.get("area", ""), r.get("outcome", ""), (r.get("date") or "")[5:], (r.get("feature") or "")[:90]] for r in feats]},
        "suggestions": {"n": len(sugg), "adopted": sum(1 for r in sugg if (r.get("adopted") or "").strip().lower() in ("yes", "y", "true", "1", "adopted")),
                        "rows": [[r.get("id", ""), (r.get("when") or "")[5:16], r.get("agent", ""), (r.get("suggestion") or "")[:120], r.get("adopted", ""), r.get("kind", "")] for r in sugg]},
        "pose": [[r.get("run", "").replace("LR2_PoseCheck", "PoseCheck"), (r.get("finished") or "")[5:16], r.get("runner", ""), num(r.get("walk_foot_slide")), num(r.get("sprint_foot_slide")),
                  num(r.get("mag_travel_m")), num(r.get("end_jump_walking")), num(r.get("killcam_lens_y")), num(r.get("screenshots"))] for r in sorted(rows("qa_pose_runs.csv"), key=lambda r: r.get("finished") or "")],
        "token_rows": [[r.get("agent", ""), r.get("model", ""), r.get("source_type", ""), num(r.get("input_tokens")), num(r.get("output_tokens")), num(r.get("total_tokens")), (r.get("phase") or "")[:70]] for r in rows("token_estimates.csv")],
        "antigravity_tokens": [[k, v] for k, v in tok.most_common()],
        "score": md_table("Docs/AI_Collaboration/figures/summary.md", 12),
        "energy": md_table("Docs/AI_Collaboration/figures/energy_water_summary.md", 7),
    }


# ----------------------------------------------------------------------------------------------------------- game data
def default_barrel(stem):
    """Name of the barrel attachment a gun spawns with: the first entry of barrelAttachments in its prefab ('' if none)."""
    p = ROOT / "Assets/LR2/Prefabs/Weapons" / ("LR2_" + stem[3:] + ".prefab")
    if not p.exists():
        return ""
    t = read(p)
    m = re.search(r"^[ \t]*barrelAttachments:[ \t]*\n[ \t]*attachments:[ \t]*\n[ \t]*-[ \t]*\{fileID:[ \t]*(-?\d+)\}", t, re.M)
    if not m:
        return ""

    def block(fid, cls=r"\d+"):
        b = re.search(r"^--- !u!" + cls + r" &" + fid + r"\b.*?(?=^--- !u!|\Z)", t, re.M | re.S)
        return b.group(0) if b else ""

    go = re.search(r"m_GameObject:[ \t]*\{fileID:[ \t]*(-?\d+)\}", block(m.group(1)))
    nm = re.search(r"^[ \t]*m_Name:[ \t]*(\S.*)$", block(go.group(1), "1") if go else "", re.M)
    return nm.group(1).strip() if nm else ""


def fits_suppressor(name):  # the same test as LR2Firearm.RefreshSuppressor
    n = name.lower()
    return bool(n) and not n.startswith("empty") and ("suppress" in n or "supperss" in n or "silenc" in n)


def load_weapons():
    out = []
    for f in sorted((ROOT / "Assets/LR2/Data/Weapons").glob("WD_*.asset")):
        t = read(f)

        def num(key, default=None):
            m = re.search(r"^\s*" + key + r":\s*([-0-9.eE]+)\s*$", t, re.M)
            return float(m.group(1)) if m else default

        name = re.search(r"^\s*displayName:\s*(.+)$", t, re.M)
        steps = [[float(a), float(b)] for a, b in re.findall(r"-\s*maxDistance:\s*([-0-9.]+)\s*\n\s*damage:\s*([-0-9.]+)", t)]
        out.append({"id": f.stem, "name": name.group(1).strip() if name else f.stem, "rpm": num("rpm"), "mag": num("magazineSize"),
                    "steps": steps, "head": num("headMultiplier"), "neck": num("neckMultiplier"), "upper": num("upperTorsoMultiplier"),
                    "lower": num("lowerTorsoMultiplier"), "limb": num("limbMultiplier"), "ads": num("adsTime"), "s2f": num("sprintToFireTime"),
                    "reload": num("reloadTime"), "reloadEmpty": num("emptyReloadTime"), "hip": num("hipSpread"), "adsSpread": num("adsSpread"),
                    "range": num("effectiveRange"), "auto": num("allowAuto"), "pellets": num("pellets"), "suppressed": num("suppressed"),
                    "wclass": num("weaponClass"), "barrel": default_barrel(f.stem), "suppDefault": fits_suppressor(default_barrel(f.stem))})
    return out


def load_profile():
    p = ROOT / "Data/Profiles/human_behavior_fit.json"
    if not p.exists():
        return {"knobs": [], "n": 0}
    cur = json.loads(read(p))
    old_p = ROOT / "Data/Profiles/human_behavior_fit_v3i27.json"
    old = json.loads(read(old_p)) if old_p.exists() else {}
    knobs = []
    for k, v in cur.items():
        if isinstance(v, (int, float)) and not isinstance(v, bool):
            knobs.append([k, v, old.get(k) if isinstance(old.get(k), (int, float)) and old.get(k) != v else None, 0 if k in old else 1])
        elif isinstance(v, bool):
            knobs.append([k, 1 if v else 0, None, 0 if k in old else 1])
    return {"knobs": knobs, "n": len(cur), "source": str(cur.get("sourceSession", ""))[:240], "tierScale": cur.get("tierScale")}


# ----------------------------------------------------------------------------------------------------------- images
_img_cache = {}


def data_uri(rel, width):
    key = (rel, width)
    if key not in _img_cache:
        from PIL import Image
        im = Image.open(ROOT / rel).convert("RGB")
        if im.width > width:
            im = im.resize((width, round(im.height * width / im.width)), Image.LANCZOS)
        buf = io.BytesIO()
        im.save(buf, "JPEG", quality=72, optimize=True, progressive=True)
        _img_cache[key] = "data:image/jpeg;base64," + base64.b64encode(buf.getvalue()).decode("ascii")
    return _img_cache[key]


# ----------------------------------------------------------------------------------------------------------- templating
def nice(v):
    """A number as the page prints it: no trailing .0."""
    if v is None:
        return "n/a"
    return str(int(v)) if float(v).is_integer() else str(round(float(v), 3))


def slug(s):
    return re.sub(r"[^a-z0-9]+", "-", s.lower()).strip("-")


def flatten(d, prefix="", out=None):
    out = {} if out is None else out
    for k, v in d.items():
        key = prefix + str(k)
        if isinstance(v, dict):
            flatten(v, key + ".", out)
        else:
            out[key] = v
    return out


class Builder:
    def __init__(self, facts, glossary):
        self.facts, self.glossary, self.problems = facts, glossary, []

    def expand(self, text, where):
        def fact(m):
            k = m.group(1).strip()
            if k not in self.facts:
                self.problems.append(f"{where}: unknown fact {{{{{k}}}}}")
                return "?"
            return html.escape(str(self.facts[k]))

        def gloss(m):
            label, key = m.group(1), (m.group(2) or slug(m.group(1)))
            if key not in self.glossary:
                self.problems.append(f"{where}: glossary key '{key}' is not in glossary.json")
            return f'<button type="button" class="g" data-g="{key}">{label}</button>'

        def src(m):
            path, label = m.group(1).strip(), (m.group(2) or m.group(1)).strip()
            if not (ROOT / path).exists():
                self.problems.append(f"{where}: source path does not exist: {path}")
            return f'<a class="src" href="{REPO_URL}/blob/main/{path}">{html.escape(label)}</a>'

        def img(m):
            tag = m.group(0)
            rel = re.search(r'data-img="([^"]+)"', tag).group(1)
            w = int((re.search(r'data-w="(\d+)"', tag) or [0, "640"])[1])
            if not (ROOT / rel).exists():
                self.problems.append(f"{where}: image does not exist: {rel}")
                return tag
            return tag.replace(f'data-img="{rel}"', f'src="{data_uri(rel, w)}"')

        text = re.sub(r"\{\{([^{}]+)\}\}", fact, text)
        text = re.sub(r"\[\[([^\[\]|]+)(?:\|([a-z0-9-]+))?\]\]", gloss, text)
        text = re.sub(r"\(\(([^()|]+)(?:\|([^()]+))?\)\)", src, text)
        text = re.sub(r"<img\b[^>]*data-img=[^>]*>", img, text)
        return text


def strip_tags(s):
    s = re.sub(r"<(script|style)\b.*?</\1>", " ", s, flags=re.S | re.I)
    s = re.sub(r"<[^>]+>", " ", s)
    return re.sub(r"\s+", " ", html.unescape(s)).strip()


CONTR = re.compile(r"\b(don't|doesn't|didn't|can't|won't|isn't|aren't|wasn't|weren't|it's|that's|there's|we're|they're|let's|"
                   r"haven't|hasn't|wouldn't|couldn't|shouldn't|you're|we've|I'm|we'll|you'll|what's|here's)\b", re.I)


def lint(prose):
    hits = []
    for name, rx in (("em dash", re.compile("—")), ("contraction", CONTR), ("second person", re.compile(r"\b(you|your|yours)\b", re.I)),
                     ("exclamation mark", re.compile(r"[A-Za-z]!(?!=)")), ("novelty claim", re.compile(r"\b(novel|to the best of our knowledge)\b", re.I))):
        for m in rx.finditer(prose.replace("’", "'")):
            hits.append((name, prose[max(0, m.start() - 50):m.end() + 40]))
    return hits


# ----------------------------------------------------------------------------------------------------------- knowledge base
KB_DOCS = [  # (path, kind): kind "doc" = living document, "hist" = dated record
    ("README.md", "doc"), ("CLAUDE_HANDOFF.md", "doc"), ("THIRD_PARTY_ASSETS.md", "doc"),
    ("Docs/TOOLING.md", "doc"), ("Docs/PROJECT_HISTORY.md", "doc"), ("Docs/LIGHTING.md", "doc"),
    ("Docs/LOGGING_AND_TELEMETRY.md", "doc"), ("Docs/LR2_Bot_Explainer.md", "doc"), ("Docs/Guides/LLM_BOT_IMPLEMENTATION.md", "doc"),
    ("Docs/Research/DATA_COLUMNS.md", "doc"), ("Docs/Research/TURING_REPLAY_STUDIO.md", "doc"),
    ("Docs/Research/HLI_v3/README.md", "doc"), ("Docs/Research/HLI_v3/HLI_V3_METHOD.md", "doc"), ("Docs/Research/HLI_v3/FEATURES.md", "doc"),
    ("Docs/Research/HLI_v3/BY_RANGE.md", "doc"), ("Docs/Research/HLI_v3/BREAKDOWN_2aiA.md", "doc"),
    ("Docs/Research/HUMAN_LIKENESS_EVALUATION.md", "hist"),
    ("Docs/AI_Collaboration/README.md", "doc"), ("Docs/AI_Collaboration/PROTOCOL.md", "doc"), ("Docs/AI_Collaboration/QA_PROCESS.md", "doc"),
    ("Docs/AI_Collaboration/CONTINUITY.md", "doc"), ("Docs/AI_Collaboration/LLM_BOT_STUDY.md", "hist"),
    ("Docs/AI_Collaboration/DECISION_PROVENANCE.md", "doc"), ("Docs/AI_Collaboration/RESEARCH_LOG.md", "hist"),
    ("Docs/AI_Collaboration/ARTIFACTS.md", "doc"), ("Docs/AI_Collaboration/PROMPTS.md", "hist"), ("Docs/AI_Collaboration/FEATURES_TABLE.md", "hist"),
    ("Docs/LR2_HumanBot_Research_Spec.md", "doc"), ("Docs/Presentation/README.md", "doc"), ("Docs/Presentation/APPENDIX_DATA.md", "doc"),
    ("Docs/AI_Collaboration/data/README.md", "doc"), ("Docs/AI_Collaboration/figures/summary.md", "doc"),
    ("Docs/AI_Collaboration/figures/energy_water_summary.md", "doc"), ("Docs/AI_Collaboration/figures/token_summary.md", "doc"),
    ("Docs/AI_Collaboration/figures/score_breakdown.md", "doc"), ("Docs/AI_Collaboration/figures/qa_summary.md", "doc"),
    ("Docs/AI_Collaboration/figures/protocol_periods.md", "doc"), ("Docs/AI_Collaboration/figures/provenance_summary.md", "doc"),
    ("Docs/AI_Collaboration/figures/unbundled_fair_summary.md", "doc"), ("Docs/AI_Collaboration/figures/family_summary.md", "doc"),
    ("Docs/Updates/2026-11-19.md", "hist"), ("Docs/Updates/2026-11-20.md", "hist"), ("Docs/Updates/2026-11-22.md", "hist"),
    ("Docs/Updates/2026-11-23.md", "hist"), ("Docs/Updates/2026-11-24.md", "hist"), ("Docs/Updates/2026-11-29.md", "hist"),
    ("Docs/Updates/2026-12-29.md", "hist"),
]


# the five artifacts that the one page replaced (Docs/AI_Collaboration/ARTIFACTS.md)
DEAD_ARTIFACT = re.compile(r"(?:https?://)?claude\.ai/artifact/(?:HhDwuywk5baY69hsUqXs9P|A9w3NHWzNKcb5VJghzQhrg|N4m8D7u9hSv2Zjmvd1YkHs|Mj3oVBaf6NpdgRJSsxicPo|NrTa76HJCAAFzydVUuD2Zo)")


def clean_md(t):
    t = re.sub(r"<!--.*?-->", " ", t, flags=re.S)
    t = re.sub(r"!\[([^\]]*)\]\([^)]*\)", r"(image: \1)", t)
    t = re.sub(r"\[([^\]]+)\]\((?:[^()]|\([^()]*\))*\)", r"\1", t)
    t = re.sub(r"</?(?:picture|source|img|p|br|div|span|sub|sup|details|summary)\b[^>]*>", " ", t)
    return t


def chunk_md(path, kind, limit=1500):
    text = clean_md(read(ROOT / path))
    title, stack, buf, out, fence = path, [], [], [], False

    def flush():
        body = "\n".join(buf).strip()
        buf.clear()
        if len(body) < 40:
            return
        head = " > ".join([title] + [s for _, s in stack])
        parts, cur = [], ""
        for para in re.split(r"\n\s*\n", body):
            lines = [para] if len(para) <= limit else para.split("\n")
            for ln in lines:
                while len(ln) > limit:
                    cut = ln.rfind(". ", 0, limit)
                    cut = cut + 1 if cut > limit * 0.5 else limit
                    lines_piece, ln = ln[:cut], ln[cut:]
                    if cur:
                        parts.append(cur)
                        cur = ""
                    parts.append(lines_piece)
                if len(cur) + len(ln) + 1 > limit and cur:
                    parts.append(cur)
                    cur = ""
                cur = (cur + "\n" + ln).strip() if cur else ln
        if cur:
            parts.append(cur)
        for p in parts:
            out.append({"s": path, "t": head, "x": re.sub(r"[ \t]+", " ", p).strip(), "k": kind})

    first = True
    for line in text.splitlines():
        if re.match(r"^\s*(```|~~~)", line):
            fence = not fence
        m = None if fence else re.match(r"^(#{1,4})\s+(.*?)\s*#*\s*$", line)
        if m:
            flush()
            lvl, name = len(m.group(1)), re.sub(r"[`*]", "", m.group(2))
            if lvl == 1 and first:
                title, first = name, False
            else:
                while stack and stack[-1][0] >= lvl:
                    stack.pop()
                stack.append((lvl, name))
        else:
            buf.append(line)
    flush()
    return out


def page_chunks(zones):
    out = []
    for z in zones:
        secs = re.split(r'(?=<section class="sec")', z["html"])
        for s in secs:
            m = re.match(r'<section class="sec" id="([^"]+)"', s)
            if not m:
                continue
            h2 = re.search(r"<h2[^>]*>(.*?)</h2>", s, re.S)
            body = strip_tags(re.sub(r"\bdata-quiz='[^']*'", " ", s))
            caps = " ".join(f"Ride \"{t}\": {d}." for t, d in re.findall(r'data-title="([^"]*)"[^>]*data-do="([^"]*)"', s))
            out.append({"s": "page", "id": m.group(1), "t": z["title"] + " > " + (strip_tags(h2.group(1)) if h2 else m.group(1)),
                        "x": (body + " " + caps)[:2600], "k": "page"})
    return out


# ----------------------------------------------------------------------------------------------------------- main
def hli_rounds():
    sys.path.insert(0, str(ROOT / "Tools/hli3"))
    import rounds
    return rounds.html()


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("--strict", action="store_true")
    args = ap.parse_args()

    hli = load_hli()
    hli["now"] = {k: v for k, v in json.loads(read(ROOT / "Docs/Research/HLI_v3/overview.json")).items() if k != "benches"}  # Tools/hli3/overview.py
    ledgers = load_ledgers()
    now = datetime.datetime.now()
    glossary = {}
    for gf in sorted(SRC.glob("glossary*.json")):  # glossary.json plus one glossary-<zone>.json per zone
        for k, v in json.loads(read(gf)).items():
            if k in glossary:
                print(f"  PROBLEM glossary key '{k}' is defined twice ({gf.name})")
            glossary[k] = v
    extra = json.loads(read(SRC / "facts.json")) if (SRC / "facts.json").exists() else {}
    data = {
        "hli": hli, "ledgers": ledgers, "weapons": load_weapons(), "profile": load_profile(), "glossary": glossary, "x": extra,
        "build": {"date": now.strftime("%Y-%m-%d"), "time": now.strftime("%H:%M"), "commit": git("rev-parse", "--short", "HEAD"),
                  "commits": int(git("rev-list", "--count", "HEAD") or 0), "repo": REPO_URL},
    }
    L, B = hli["latest"], hli["best"]
    facts = flatten({
        "build": data["build"],
        "hli": {"latest": {k: L[k] for k in ("tag", "hli", "lo", "hi", "auc", "seg", "time")}, "best": {"tag": B["tag"], "hli": B["hli"]},
                "n": len(hli["runs"]), "n_valid": len([r for r in hli["runs"] if not r["bad"]]), "human": hli["human_mean"], "target": hli["target"],
                "pool": {k: {"mean": round(v["mean"], 1), "sd": round(v["sd"], 1) if v["sd"] is not None else None, "n": v["n"], "auc": round(v["auc"], 2),
                             "seg": v["seg"], "nogate": round(v["nogate"], 1), "lo": round(v["lo"], 1), "hi": round(v["hi"], 1)} for k, v in hli["pools"].items()},
                "nfeat": len(hli["detail"]["features"]), "ndom": len(hli["detail"]["domains"]), "calib": hli["detail"]["calibration"],
                "nhseg": len(hli["detail"]["hsegs"]),
                "now": {**{k: v for k, v in hli["now"].items() if k != "arms"}, "round_time": hli["now"]["round_time"].replace("T", " "), "round": hli["now"]["round"].replace("round", ""),
                        "auc_text": f'{hli["now"]["shipped"]["auc"]:.2f}', "auc_in_100": round(100 * hli["now"]["shipped"]["auc"]),
                        "need_text": f'{hli["now"]["need_auc"]:.2f}'}},
        "led": {k: {"n": v["n"], "from": (v.get("span") or [None, None])[0], "to": (v.get("span") or [None, None])[1]} for k, v in ledgers.items() if isinstance(v, dict)},
        "x": extra,
        "p": dict({k[0]: nice(k[1]) for k in data["profile"]["knobs"]}, n=data["profile"]["n"],
                  reactMedian=f'{math.exp(next((k[1] for k in data["profile"]["knobs"] if k[0] == "reactMu"), -0.58)):.2f}'),
        "w": {w["id"][3:]: {"rpm": nice(w["rpm"]), "mag": nice(w["mag"]), "dmg": " / ".join(nice(s[1]) for s in w["steps"]),
                            "at": " and ".join(nice(s[0]) + " m" for s in w["steps"][:-1]), "ads": nice(w["ads"]),
                            "reload": nice(w["reload"]) + " / " + nice(w["reloadEmpty"])} for w in data["weapons"]},
    })

    supp = [w["name"] for w in data["weapons"] if w["suppDefault"] or w["suppressed"]]
    missing_prefabs = [w["id"] for w in data["weapons"] if not (ROOT / "Assets/LR2/Prefabs/Weapons" / ("LR2_" + w["id"][3:] + ".prefab")).exists()]
    facts["w.suppDefault"] = (", ".join(supp[:-1]) + " and " + supp[-1]) if len(supp) > 1 else (supp[0] if supp else "none")
    facts["w.suppN"] = str(len(supp))

    builder = Builder(facts, glossary)
    for wid in missing_prefabs:
        builder.problems.append(f"weapon prefab for {wid} is missing: the suppressor fact cannot be read")
    zones, js_parts = [], [read(SRC / "js/00-core.js"), read(SRC / "js/10-ride.js")]
    for f in sorted((SRC / "tabs").glob("*.html")):
        raw = read(f)
        if "<!--HLI_ROUNDS-->" in raw:      # the tables of the HLI rounds come from the stored round files
            raw = raw.replace("<!--HLI_ROUNDS-->", hli_rounds())
        m = re.match(r'\s*<!--tab id="([a-z0-9]+)" nav="([^"]+)" title="([^"]+)" kicker="([^"]*)"-->', raw)
        if not m:
            builder.problems.append(f"{f.name}: missing <!--tab ...--> header")
            continue
        body = builder.expand(raw[m.end():], f.name)
        lead = re.search(r'<p class="lead">.*?</p>', body, re.S)
        if lead:
            body = body.replace(lead.group(0), "", 1)
        zones.append({"id": m.group(1), "nav": m.group(2), "title": m.group(3), "kicker": m.group(4), "lead": lead.group(0) if lead else "", "html": body})
        jsf = f.with_suffix(".js")
        if jsf.exists():
            js_parts.append(read(jsf))
    js_parts += [read(SRC / "js/30-app.js"), read(SRC / "js/40-guide.js")]
    data["tabs"] = [{"id": z["id"], "title": z["title"], "nav": z["nav"]} for z in zones]

    nav = "\n".join(f'<a class="tab-b" href="#{z["id"]}" data-tab="{z["id"]}"><span class="n">{i:02d}<i></i></span><span class="t">{html.escape(z["nav"])}</span></a>'
                    for i, z in enumerate(zones))
    zhtml = "\n".join(
        f'<section class="zone" id="{z["id"]}" aria-label="{html.escape(z["title"])}">\n<header class="zone-head"><div class="eyebrow">Zone {i:02d} of {len(zones) - 1:02d} · {html.escape(z["kicker"])}</div>'
        f'<h1>{html.escape(z["title"])}</h1>{z["lead"]}<nav class="toc" aria-label="Sections of this zone"></nav></header>\n{z["html"]}\n</section>'
        for i, z in enumerate(zones))

    # knowledge base for the guide
    kb = page_chunks(zones)
    digest = read(SRC / "digest.md") if (SRC / "digest.md").exists() else ""
    for path, kind in KB_DOCS:
        if (ROOT / path).exists():
            for c in chunk_md(path, kind):  # dated records keep their text; the copy in the knowledge base must not offer dead links
                c["x"] = DEAD_ARTIFACT.sub("a Claude artifact that was deleted on 2026-12-14", c["x"])
                kb.append(c)
        else:
            builder.problems.append(f"knowledge base: missing {path}")
    kb_obj = {"digest": builder.expand(digest, "digest.md"), "built": data["build"]["date"], "chunks": kb}

    css = read(SRC / "css/base.css") + "\n" + read(SRC / "css/components.css")
    js = "\n".join(js_parts)
    shell = builder.expand(read(SRC / "shell.html"), "shell.html")

    def clean(o):  # JSON.parse in the browser rejects NaN and Infinity
        if isinstance(o, float):
            return o if math.isfinite(o) else None
        if isinstance(o, dict):
            return {k: clean(v) for k, v in o.items()}
        if isinstance(o, (list, tuple)):
            return [clean(v) for v in o]
        return o

    def j(o):
        return json.dumps(clean(o), ensure_ascii=False, separators=(",", ":"), allow_nan=False).replace("<", "\\u003c")

    def page(inline_kb):
        kb_tag = f'<script type="application/json" id="lr-kb">{j(kb_obj)}</script>' if inline_kb else ""
        return (shell.replace("/*CSS*/", css).replace("<!--NAV-->", nav).replace("<!--ZONES-->", zhtml)
                .replace("<!--DATA-->", f'<script type="application/json" id="lr-data">{j(data)}</script>{kb_tag}')
                .replace("/*JS*/", js.replace("</script", "<\\/script")))

    # checks
    ride_ids = re.findall(r'data-ride="([a-z0-9-]+)"', zhtml)
    coded = set(re.findall(r"LR\.ride\('([a-z0-9-]+)'", js))
    for r in ride_ids:
        if r not in coded:
            builder.problems.append(f"ride '{r}' has no LR.ride code")
    for r in sorted(coded - set(ride_ids)):
        builder.problems.append(f"LR.ride('{r}') has no figure in any tab")
    for r, c in Counter(ride_ids).items():
        if c > 1:
            builder.problems.append(f"ride id '{r}' is used {c} times")
    ids = re.findall(r'\bid="([^"]+)"', zhtml)
    for r, c in Counter(ids).items():
        if c > 1:
            builder.problems.append(f"duplicate id '{r}'")
    for k, g in glossary.items():
        if g.get("tab") and g["tab"] not in ids:
            builder.problems.append(f"glossary key '{k}': tab '{g['tab']}' is not the id of a zone or a section")
    out_html = page(True)
    for left in re.findall(r"\{\{[^}]*\}\}|\[\[[^\]]*\]\]", strip_tags(zhtml))[:10]:
        builder.problems.append(f"macro left in the page: {left}")
    hits = lint(strip_tags(shell.replace("<!--ZONES-->", zhtml)) + " " + " ".join(g["t"] + " " + g["d"] + " " + g.get("more", "") for g in glossary.values()))
    quiz_txt = " ".join(re.findall(r"data-quiz='([^']*)'", zhtml))
    hits += lint(html.unescape(quiz_txt))

    OUT.write_text(out_html, encoding="utf-8", newline="\n")

    words = len(strip_tags(zhtml).split())
    print(f"zones {len(zones)} | rides {len(ride_ids)} | glossary {len(glossary)} | visible words {words:,} | kb chunks {len(kb)}")
    print(f"HLI runs {len(hli['runs'])} (latest valid {L['tag']} = {L['hli']}; best {B['tag']} = {B['hli']}) | ledgers: tasks {ledgers['tasks']['n']}, defects {ledgers['bugs']['n']}, prompts {ledgers['prompts']['n']}")
    print(f"{OUT.name}: {OUT.stat().st_size / 1024:,.0f} KB (page {len(page(False)) / 1024:,.0f} KB + knowledge base {len(j(kb_obj)) / 1024:,.0f} KB)")
    for name, ctx_txt in hits[:60]:
        print(f"  STYLE {name}: ...{ctx_txt}...")
    if hits:
        print(f"style hits: {len(hits)}")
    for p in builder.problems:
        print("  PROBLEM " + p)
    if builder.problems or (args.strict and hits):
        sys.exit(1)


if __name__ == "__main__":
    main()
