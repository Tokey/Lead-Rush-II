"""Bench rounds: several profiles in turns, scored with HLI v3.2, kept in Docs/Research/HLI_v3/rounds/<name>.json and shown in ROUNDS.md.

    py -3 Tools/hli3/rounds.py add <name> "<what was asked>" "<arm>|<what it is>|<tag>+<tag>.." ["<arm>|..."] [--say "<what was decided>"]
    py -3 Tools/hli3/rounds.py page                 writes ROUNDS.md again from the stored rounds

The first arm is the one the others are compared with (exact Mann-Whitney test on the v3.2 of the single benches).
"""
from __future__ import annotations

import json
import sys
from datetime import datetime
from pathlib import Path

import numpy as np

sys.path.insert(0, str(Path(__file__).resolve().parents[1]))
sys.path.insert(0, str(Path(__file__).resolve().parent))

ROOT = Path(__file__).resolve().parents[2]
DIR = ROOT / "Docs" / "Research" / "HLI_v3" / "rounds"
PAGE = ROOT / "Docs" / "Research" / "HLI_v3" / "ROUNDS.md"


def stored() -> list[dict]:
    return sorted((json.loads(f.read_text(encoding="utf-8")) for f in DIR.glob("*.json")), key=lambda r: r["time"])


def newest() -> dict | None:
    r = stored()
    return r[-1] if r else None


def add(name, asked, arms, say=""):
    import v32
    from scipy.stats import mannwhitneyu
    arms = [a.split("|") for a in arms]
    one = v32.scores([t for _, _, tags in arms for t in tags.split("+")])
    rec = {"name": name, "time": datetime.now().isoformat(timespec="minutes"), "asked": asked, "decided": say, "calibration": v32.calibration()["version"], "arms": []}
    first = None
    for arm, what, tags in arms:
        tags = [t for t in tags.split("+") if t in one]
        x = np.array([one[t][1]["hli32"] for t in tags], float)
        first = x if first is None else first
        p = float(mannwhitneyu(first, x, alternative="two-sided", method="exact").pvalue) if x is not first and len(x) and len(first) else None
        rec["arms"].append({"arm": arm, "what": what, "benches": tags, "v32": [round(float(v), 2) for v in x], "v32_mean": round(float(x.mean()), 2),
                            "v32_sd": round(float(x.std(ddof=1)), 2) if len(x) > 1 else None, "v31_mean": round(float(np.mean([one[t][0]["hli31"] for t in tags])), 2),
                            "segments": round(float(np.mean([one[t][1]["seg_mean"] for t in tags])), 1), "auc": round(float(np.mean([one[t][1]["auc"] for t in tags])), 3),
                            "p_against_first": None if p is None else round(p, 4)})
    DIR.mkdir(parents=True, exist_ok=True)
    (DIR / f"{name}.json").write_text(json.dumps(rec, indent=1), encoding="utf-8")
    page()
    return rec


def page():
    out = ["# Bench rounds of the fitted bot (HLI v3.2)", "",
           "Written by `Tools/hli3/rounds.py`. A round plays several profiles in turns, so that a slow or a fast hour of the PC touches all of them alike. "
           "Every bench is four maps of 120 s. The score is [HLI v3.2](HLI_V3_METHOD.md#hli-v32-12-22): the newest matches of the player count double, the target is 90, "
           "and the detector would read 0.509 for the player. The p value is an exact Mann-Whitney test against the first profile of the round. "
           "A profile replaces the shipped one only after 8 benches per profile, p under 0.05, and a second set of runs that says the same.", ""]
    for r in reversed(stored()):
        out += [f"## {r['name']} ({r['time'].replace('T', ' ')})", "", r["asked"], "",
                "| Profile | What it is | Benches | HLI v3.2 | SD | Single benches | HLI v3.1 | Segments | Detector AUC | p |", "|---|---|---|---|---|---|---|---|---|---|"]
        for a in r["arms"]:
            out.append(f"| {a['arm']} | {a['what']} | {len(a['benches'])} | **{a['v32_mean']}** | {a['v32_sd'] if a['v32_sd'] is not None else ''} | {', '.join(map(str, a['v32']))} | "
                       f"{a['v31_mean']} | {a['segments']} | {a['auc']} | {a['p_against_first'] if a['p_against_first'] is not None else ''} |")
        out += ["", r["decided"], ""] if r.get("decided") else [""]
    PAGE.write_text("\n".join(out).rstrip() + "\n", encoding="utf-8", newline="\n")


def sentence() -> str:
    """The state of the newest round for the README."""
    r = newest()
    if r is None:
        return ""
    show = lambda a: f"**{a['v32_mean']}** ({len(a['benches'])} bench{'es' if len(a['benches']) != 1 else ''}, detector AUC {a['auc']})"
    ship = next((a for x in reversed(stored()) for a in x["arms"] if a["arm"] == "b0"), None)
    best = max((a for a in r["arms"] if a["arm"] != "b0"), key=lambda a: a["v32_mean"])
    return ((f"the shipped fitted bot scores {show(ship)}. " if ship else "") + f"The best profile of the newest round, `{best['arm']}` ({best['what']}), scores {show(best)}. ")


def html() -> str:
    """The rounds as tables for the hub page."""
    from html import escape as e
    out = []
    for r in reversed(stored()):
        rows = "".join(f"<tr><td><code>{e(a['arm'])}</code></td><td>{e(a['what'])}</td><td>{len(a['benches'])}</td><td><b>{a['v32_mean']}</b></td><td>{'' if a['v32_sd'] is None else a['v32_sd']}</td>"
                       f"<td>{a['auc']}</td><td>{a['segments']}</td><td>{'' if a['p_against_first'] is None else a['p_against_first']}</td></tr>" for a in r["arms"])
        out.append(f"<h3>{e(r['name'])}, {e(r['time'].replace('T', ' '))}</h3><p>{e(r['asked'])}</p><div class=\"tablewrap\"><table><thead><tr><th>Profile</th><th>What it is</th><th>Benches</th><th>HLI v3.2</th><th>SD</th>"
                   f"<th>Detector AUC</th><th>Segments</th><th>p</th></tr></thead><tbody>{rows}</tbody></table></div>" + (f"<p>{e(r['decided'])}</p>" if r.get("decided") else ""))
    return "\n".join(out)


if __name__ == "__main__":
    a = sys.argv[1:]
    if a[:1] == ["page"]:
        page()
    elif a[:1] == ["add"] and len(a) >= 4:
        say = a[a.index("--say") + 1] if "--say" in a else ""
        arms = [x for x in a[3:] if "|" in x and x != say]
        for r in add(a[1], a[2], arms, say)["arms"]:
            print(f"{r['arm']:6s} n {len(r['benches'])}  v3.2 {r['v32_mean']} (SD {r['v32_sd']})  v3.1 {r['v31_mean']}  segments {r['segments']}  AUC {r['auc']}  p {r['p_against_first']}")
    else:
        print(__doc__)
