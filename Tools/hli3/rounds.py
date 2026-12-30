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


LABELS = {  # short names for the tables of the hub page; Docs/Hub/src/hli_rounds.html describes the profiles in full
    'repairs of the night (trigger tail, sprint length, recoil, reload by fill)': 'four repairs of the night before',
    "b0h with the player's way of using the keys": 'b0h with new key rules',
    'b0h with rules for the view (contact, after a string, reload, after a kill)': 'b0h with new view rules',
    "look and keys from the player's recordings, first working form (f7 and f8)": 'first recordings (f7 and f8)',
    'f8 with three engine faults repaired and a price on calm seconds and wild flicks': 'f8 with repairs, fewer calm pieces',
    "f9 with the player's habit of reloading half full magazines": 'f9 with reloads of the player',
    "pieces of the player's own play, with his reload habit": 'recordings with reloads of the player',
    'f10 that also looks at the places where enemies appear': 'f10 looking at expected places',
    'f10 with repaired keys: at walls, at respawn, between two pieces': 'f10 with repaired keys',
    'g1 that keeps the trigger down for a moment when the enemy goes out of sight': 'g1 with a held trigger',
    "pieces of the player's own play, with his reload habit and repaired keys": 'recordings with repaired keys',
    'the bot in the game (recorded pieces of the player)': 'the bot in the game',
    'g1, reloads more often with a half empty magazine, longer sprays': 'g1 with other reloads, longer sprays',
    'the bot in the game, on the build of 12-23': 'g1 on the build of 12-23',
    'the same bot with the movement of Alpha 1.10': 'g1 with Alpha 1.10 movement',
    'b0h with look settings and drifting habits': 'b0h with view settings, drifting habits',
    'b0h with look settings at a middle size': 'b0h with moderate view settings',
}


def _table(rs) -> str:
    """The stored results of some rounds as one table for the hub page."""
    from html import escape as e
    show = lambda v: "" if v is None else v
    rows = "".join(f"<tr><td>{e(r['name'].removeprefix('round')) + ', ' + e(r['time'][5:].replace('T', ' ')) if a is r['arms'][0] else ''}</td><td><code>{e(a['arm'])}</code></td>"
                   f"<td>{e(LABELS.get(a['what'], a['what']))}</td><td>{len(a['benches'])}</td><td><b>{a['v32_mean']}</b></td><td>{show(a['v32_sd'])}</td><td>{a['auc']}</td>"
                   f"<td>{a['segments']}</td><td>{show(a['p_against_first'])}</td></tr>" for r in rs for a in r["arms"])
    return ("<div class=\"tablewrap\"><table><thead><tr><th>Round</th><th>Profile</th><th>What it is</th><th>Benches</th><th>HLI v3.2</th><th>SD</th>"
            f"<th>Detector AUC</th><th>Segments</th><th>p</th></tr></thead><tbody>{rows}</tbody></table></div>")


def html() -> str:
    """The rounds for the hub page: the text of Docs/Hub/src/hli_rounds.html with the stored results in its tables.
    A stored round that the text does not name yet comes first, with the words of its record."""
    import re
    from html import escape as e
    text = re.sub(r"\s*<!-- .*?-->\s*", "", (ROOT / "Docs/Hub/src/hli_rounds.html").read_text(encoding="utf-8"), count=1, flags=re.S)
    by = {r["name"]: r for r in stored()}
    named = {f"round{n}" for m in re.findall(r"<!--ROUNDS ([\d,]+)-->", text) for n in m.split(",")}
    out = [f"<h3>{e(r['name'])}, {e(r['time'].replace('T', ' '))}</h3><p>{e(r['asked'])}</p>{_table([r])}" + (f"<p>{e(r['decided'])}</p>" if r.get("decided") else "")
           for r in reversed(stored()) if r["name"] not in named]
    return "\n".join(out + [re.sub(r"<!--ROUNDS ([\d,]+)-->", lambda m: _table([by[f"round{n}"] for n in m[1].split(",")]), text)])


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
