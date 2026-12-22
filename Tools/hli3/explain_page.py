"""Per-term HLI v3 page: every term of the equation as evaluated for one bench run's TOKEY FIT bots, next to the same term
for the player's own matches (each scored without itself).

    cd Tools && py -3 -m hli3.explain_page                  # latest run in Docs/Research/HLI_v3/iterations
    cd Tools && py -3 -m hli3.explain_page --tag v3i04      # a given run (scored live if its record predates the export)

Writes Docs/Research/HLI_v3/hli-v3-terms.html (self-contained; view it through htmlpreview, see the Markdown links).
"""
from __future__ import annotations

import argparse
import html
import json
import math
import sys
from pathlib import Path

import numpy as np

sys.path.insert(0, str(Path(__file__).resolve().parents[1]))
from hli3 import catalog, data as D, features as F  # noqa: E402

DOC = D.ROOT / "Docs" / "Research" / "HLI_v3"
OUT = DOC / "hli-v3-terms.html"


def _latest_tag() -> str:
    best = None
    for f in (DOC / "iterations").glob("*.json"):
        if f.name.endswith("_profile.json"):
            continue
        e = json.loads(f.read_text(encoding="utf-8"))
        if best is None or e.get("time", "") > best[0]:
            best = (e.get("time", ""), e["tag"])
    return best[1]


def _entry(tag: str) -> dict:
    e = json.loads((DOC / "iterations" / f"{tag}.json").read_text(encoding="utf-8"))
    g = e.get("groups", {}).get("HumanFitted", {})
    if "explain" in g and e.get("feature_version") == F.FEATURE_VERSION:
        return e
    # older record: score the same telemetry again with the current features (nothing is written back)
    import hli3_eval as E  # noqa: E402
    cal = E.get_calibration(verbose=False)
    ms = D.discover_bench(Path(e["tel"]), tag)
    df = F.extract(ms, verbose=False)
    W = E.windows_for(ms)
    G = df[df["group"] == "HumanFitted"]
    e = dict(e)
    e["groups"] = {"HumanFitted": E.score_group(cal, G, W[W["group"] == "HumanFitted"])}
    e["feature_version"] = F.FEATURE_VERSION
    e["note"] = (e.get("note", "") + f" [re-scored with {F.FEATURE_VERSION} for this page]").strip()
    return e


def esc(x) -> str:
    return html.escape(str(x))


def fmt(v, nd=3):
    if v is None or (isinstance(v, float) and not math.isfinite(v)):
        return "-"
    if isinstance(v, (int, np.integer)):
        return str(v)
    a = abs(v)
    if a >= 100:
        return f"{v:.0f}"
    if a >= 10:
        return f"{v:.1f}"
    return f"{v:.{nd}f}"


def meter(v: float, vmax: float = 1.0, cls: str = "bot") -> str:
    """A thin single-value bar (0..vmax); the number sits beside it in text ink."""
    w = 0.0 if v is None or not math.isfinite(v) else max(0.0, min(1.0, v / vmax)) * 100
    return f'<span class="meter"><span class="fill {cls}" style="width:{w:.1f}%"></span></span>'


def build(entry: dict) -> str:
    g = entry["groups"]["HumanFitted"]
    x = g["explain"]
    fin, segs, cons = x["final"], x["segments"], x["constants"]
    seg = np.array(segs["hli_seg"], float)
    hseg = np.array(segs["human_hli_seg"], float)
    human_mean = float(np.nanmean(hseg))
    q = lambda a, p: float(np.nanpercentile(a, p)) if len(a) else float("nan")
    tot_loss = sum(d["log_loss"] for d in x["domains"]) or 1.0
    om_sum = sum(d["omega"] for d in x["domains"]) or 1.0
    det = g.get("detector_top", [])
    feats = x["features"]

    css = """
:root{--surface:#ffffff;--ink:#191919;--ink2:#666666;--rule:#e6e6e6;--bot:#257de0;--hum:#f47230;--track:#efefef}
@media (prefers-color-scheme:dark){:root{--surface:#191919;--ink:#efefef;--ink2:#9c9c9c;--rule:#333333;--bot:#338ced;--hum:#e76624;--track:#383838}}
body{background:var(--surface);color:var(--ink);font:15px/1.5 system-ui,-apple-system,Segoe UI,Roboto,sans-serif;margin:0}
main{max-width:1060px;margin:0 auto;padding:24px 20px 60px}
h1{font-size:24px;margin:0 0 4px}h2{font-size:19px;margin:34px 0 8px;border-top:1px solid var(--rule);padding-top:18px}
h3{font-size:16px;margin:20px 0 6px}.sub{color:var(--ink2)}p{max-width:860px}
code,.eq{font-family:ui-monospace,Consolas,monospace}.eq{background:var(--track);padding:10px 14px;border-radius:6px;display:block;overflow-x:auto;white-space:pre}
table{border-collapse:collapse;width:100%;margin:8px 0 4px;font-size:13.5px}th,td{padding:5px 8px;border-bottom:1px solid var(--rule);text-align:left;vertical-align:top}
th{color:var(--ink2);font-weight:600}td.n{text-align:right;font-variant-numeric:tabular-nums;white-space:nowrap}
.meter{display:inline-block;width:110px;height:8px;background:var(--track);border-radius:4px;vertical-align:middle;margin-right:6px}
.fill{display:block;height:8px;border-radius:4px}.fill.bot{background:var(--bot)}.fill.hum{background:var(--hum)}
.key{display:inline-flex;align-items:center;gap:6px;margin-right:16px;color:var(--ink2);font-size:13px}.sw{width:12px;height:8px;border-radius:4px;display:inline-block}
.big{font-size:34px;font-weight:700}.tiles{display:flex;gap:14px;flex-wrap:wrap;margin:10px 0}.tile{border:1px solid var(--rule);border-radius:8px;padding:10px 14px;min-width:150px}
.tile .lab{color:var(--ink2);font-size:12.5px}details{margin:8px 0}summary{cursor:pointer;color:var(--ink2)}
"""
    key = ('<span class="key"><span class="sw" style="background:var(--bot)"></span>TOKEY FIT bots</span>'
           '<span class="key"><span class="sw" style="background:var(--hum)"></span>The player\'s own matches (each scored without itself)</span>')
    o = []
    o.append(f"<!DOCTYPE html><html lang='en'><head><meta charset='utf-8'><meta name='viewport' content='width=device-width,initial-scale=1'>"
             f"<title>HLI v3, term by term: {esc(entry['tag'])}</title><style>{css}</style></head><body><main>")
    o.append(f"<h1>HLI v3, term by term: run {esc(entry['tag'])}</h1>")
    o.append(f"<p class='sub'>{esc(entry.get('time', '')[:16].replace('T', ' '))} · feature version {esc(entry.get('feature_version', ''))} · "
             f"{segs['n']} two-minute bot segments vs {len(hseg)} player segments · generated by <code>Tools/hli3/explain_page.py</code> · "
             f"change: {esc(entry.get('note', ''))}</p>")
    o.append("<p>This page shows HLI v3. HLI v3.1 (Tools/hli3/v31.py) is a second score with a different ruler: the two must not be compared with each other. One run decides nothing; a profile is replaced only after 8 benches per arm run in turns. HLI v3.1 is not a share of being human: bad old bots read about 50 to 60 on it.</p>")
    o.append("<div class='tiles'>"
             f"<div class='tile'><div class='lab'>TOKEY FIT HLI v3</div><div class='big'>{fin['hli']:.1f}</div><div class='lab'>target 90</div></div>"
             f"<div class='tile'><div class='lab'>Player's own matches</div><div class='big'>{100 * (human_mean / 100) ** (1 - cons['omega_c2st']):.1f}</div>"
             "<div class='lab'>same equation, C = 1</div></div>"
             f"<div class='tile'><div class='lab'>Segment term (bots)</div><div class='big'>{fin['seg_term']:.3f}</div><div class='lab'>(mean segment / 100)^{1 - cons['omega_c2st']:.2f}</div></div>"
             f"<div class='tile'><div class='lab'>Detector term (bots)</div><div class='big'>{fin['C_term']:.3f}</div><div class='lab'>C^{cons['omega_c2st']:.2f}, C = {fin['C']:.3f}</div></div>"
             "</div>")

    # ------------------------------------------------------------------ 1 the final line
    o.append("<h2>1. The final line</h2>")
    o.append(f"<span class='eq'>HLI = 100 × (mean segment score / 100)^{1 - cons['omega_c2st']:.2f} × C^{cons['omega_c2st']:.2f}\n"
             f"    = 100 × ({fin['seg_mean']:.2f} / 100)^{1 - cons['omega_c2st']:.2f} × {fin['C']:.4f}^{cons['omega_c2st']:.2f}\n"
             f"    = 100 × {fin['seg_term']:.4f} × {fin['C_term']:.4f} = {fin['hli']:.2f}</span>")
    best_seg = 100 * fin["seg_term"]
    best_c = 100 * fin["C_term"]
    need_auc = 1 - (1 - fin["auc_ref"]) * (0.9 / max(1e-6, (min(1.0, human_mean / 100)) ** (1 - cons["omega_c2st"]))) ** (1 / cons["omega_c2st"])
    o.append(f"<p>Two things hold the score down. If the detector could not tell the bots from the player (C = 1), the score would be "
             f"<b>{best_seg:.1f}</b>, set by the segment scores alone. If every segment scored 100, the detector term alone would give "
             f"<b>{best_c:.1f}</b>. To reach 90 with segments as good as the player's own ({human_mean:.1f}), the detector's AUC has to fall "
             f"to about <b>{max(0.5, need_auc):.2f}</b> or lower (now {fmt(fin['auc'])}).</p>")

    # ------------------------------------------------------------------ 2 detector
    o.append("<h2>2. The detector term C</h2>")
    o.append("<p>A gradient-boosted classifier (LightGBM) sees 10-second windows of play, summarised as ~30 numbers each, and tries to "
             "tell the bots' windows from the player's. Its cross-validated AUC is 0.5 when it cannot tell them apart and 1.0 when it always "
             "can. AUC_ref is what the same classifier gets when it tries to tell one set of the player's matches from another, "
             "plus one standard deviation, floored at 0.5.</p>")
    o.append(f"<span class='eq'>AUC_ref = min(0.9, max(0.5, {fin['auc_ctrl']:.3f}) + {fin['auc_ctrl_sd']:.3f}) = {fin['auc_ref']:.3f}\n"
             f"C = clip((1 − AUC) / (1 − AUC_ref), 0.02, 1) = clip((1 − {fmt(fin['auc'], 4)}) / (1 − {fin['auc_ref']:.3f}), 0.02, 1) = {fin['C']:.4f}</span>")
    if det:
        o.append("<h3>What the detector leans on most (share of its splitting gain)</h3><table><tr><th>Window feature</th><th>Gain share</th>"
                 "<th class='n'>Bots (median)</th><th class='n'>Player (median)</th></tr>")
        for r in det:
            o.append(f"<tr><td><code>{esc(r['window_feature'])}</code></td><td>{meter(r['gain_share'], max(d['gain_share'] for d in det))}"
                     f"{r['gain_share']:.2f}</td><td class='n'>{fmt(r['bot_median'])}</td><td class='n'>{fmt(r['human_median'])}</td></tr>")
        o.append("</table>")

    # ------------------------------------------------------------------ 3 segments
    o.append("<h2>3. The segment term</h2>")
    o.append("<p>Each two-minute piece of one actor's play is scored on its own. The score multiplies a biomechanics gate by a weighted "
             "geometric mean of the 14 domain scores.</p>")
    o.append(f"<span class='eq'>HLI_seg = 100 × G × exp( Σ_d ω_d · ln S_d / Σ_d ω_d )</span>")
    o.append(f"<p>{key}</p><table><tr><th></th><th class='n'>n</th><th class='n'>mean</th><th class='n'>p10</th><th class='n'>median</th>"
             "<th class='n'>p90</th><th>mean on a 0-100 bar</th></tr>")
    for lab, a, cls in (("TOKEY FIT bots", seg, "bot"), ("Player's own matches", hseg, "hum")):
        o.append(f"<tr><td>{lab}</td><td class='n'>{len(a)}</td><td class='n'>{np.nanmean(a):.1f}</td><td class='n'>{q(a, 10):.1f}</td>"
                 f"<td class='n'>{q(a, 50):.1f}</td><td class='n'>{q(a, 90):.1f}</td><td>{meter(np.nanmean(a), 100, cls)}</td></tr>")
    o.append("</table>")

    o.append("<h3>3a. Biomechanics gate G</h3>")
    o.append(f"<span class='eq'>G = exp( −{cons['gate_k']} × Σ_biomech max(0, |z| − {cons['gate_z']:.0f}) )</span>")
    over = ", ".join(f"<code>{esc(f)}</code> (z {z:+.2f})" for f, z in segs["gate_over"]) or "none"
    o.append(f"<p>Physical-motor measures ({segs['n_biomech']} of them: flick speed-size law, tremor, sub-movements, timing) more than 3 tolerances "
             f"from the player's cut the whole segment. Mean G: bots <b>{segs['gate_mean']:.3f}</b> (gated in {100 * segs['gate_lt1_share']:.0f} % of "
             f"segments), player <b>{segs['gate_human_mean']:.3f}</b>. Median beyond 3: {over}.</p>")

    o.append("<h3>3b. Domain scores S_d</h3>")
    o.append("<p>Each domain blends its features' similarities (weighted mean, power 0.8) with a joint term J_d (power 0.2) that catches "
             "combinations the player never shows even when each feature alone looks fine. The last column is each domain's share of the "
             "segment score lost, ω_d · (−ln S_d), so the rows that cost the most are the ones to fix.</p>")
    o.append(f"<span class='eq'>S_d = ( Σ_f w_f s_f / Σ_f w_f )^{1 - cons['beta_joint']:.1f} × J_d^{cons['beta_joint']:.1f}      "
             f"J_d = exp( −½ · max(0, (D²_d − q90_d) / q90_d) ),  D²_d = joint Mahalanobis distance of the domain's z-scores</span>")
    o.append(f"<p>{key}</p><table><tr><th>Domain</th><th class='n'>ω</th><th class='n'>features</th><th>S_d bots</th><th>S_d player</th>"
             "<th class='n'>J_d bots</th><th class='n'>J_d player</th><th>share of the loss</th></tr>")
    for d in sorted(x["domains"], key=lambda r: -r["log_loss"]):
        o.append(f"<tr><td>{esc(d['domain'])} {esc(d['name'])}</td><td class='n'>{d['omega']:.2f}</td><td class='n'>{d['n_features']}</td>"
                 f"<td>{meter(d['S'])}{d['S']:.3f}</td><td>{meter(d['S_human'] or 0, 1, 'hum')}{fmt(d['S_human'])}</td>"
                 f"<td class='n'>{fmt(d.get('J'))}</td><td class='n'>{fmt(d.get('J_human'))}</td>"
                 f"<td>{meter(d['log_loss'] / tot_loss, max(r['log_loss'] for r in x['domains']) / tot_loss)}{100 * d['log_loss'] / tot_loss:.0f} %</td></tr>")
    o.append(f"</table><p class='sub'>exp(−Σ ω·(−ln S_d) / Σ ω) = {math.exp(-tot_loss / om_sum):.3f}; times the mean gate gives about the segment mean "
             "(the mean of products differs slightly from the product of means).</p>")

    # ------------------------------------------------------------------ 4 features
    o.append("<h2>4. Feature similarities s_f</h2>")
    o.append("<p>Every measure is transformed (log for durations and speeds, logit for shares, none for signed values), then compared with the "
             "player's distribution. The tolerance widens by a calibrated factor c (so the player's own held-out matches pass) and by κ, an "
             "allowance for how much the measure is expected to differ between people (0.10 for biomechanics up to 0.90 for rare actions). "
             "Within one tolerance a measure counts as fully human. σ_f is the player's robust spread (1.4826 × MAD), but never less "
             "than half their 10-90 % range in SD units: a measure the player usually shows 0 times (crouch toggles, close-range taps) "
             "would otherwise get a spread of almost 0, and one event would read as 5+ σ. The Player column is the value the reference "
             "is centred on: the newest session (2aiA) for the gunplay domains E, G, H, J and L, all sessions for the rest.</p>")
    o.append("<span class='eq'>z_f = (T(x) − μ_f) / √( (c_f · σ_f)² + κ_f² )      s_f = exp( −½ · max(0, |z_f| − 1)² )      "
             "loss_f = (1 − s_f) · w_f · ω_d</span>")
    kap = ", ".join(f"{k} {v}" for k, v in cons["kappa"].items())
    o.append(f"<p class='sub'>κ by category: {esc(kap)}. Weight w by category: {esc(', '.join(f'{k} {v}' for k, v in cons['cat_weight'].items()))}.</p>")

    def rows(fs):
        out = ["<table><tr><th>Feature</th><th>Meaning</th><th>Cat.</th><th class='n'>c</th><th class='n'>κ</th><th class='n'>z (median)</th>"
               "<th>s</th><th class='n'>Bots</th><th class='n'>Player</th><th class='n'>loss</th></tr>"]
        for r in fs:
            mean, unit = catalog.describe(r["feature"])
            out.append(f"<tr><td><code>{esc(r['feature'])}</code></td><td>{esc(mean)}{(' (' + esc(unit) + ')') if unit else ''}</td>"
                       f"<td>{esc(r['category'])}</td><td class='n'>{fmt(r['scale_c'], 2)}</td><td class='n'>{fmt(r['kappa'], 2)}</td>"
                       f"<td class='n'>{r['z_median']:+.2f}</td><td>{meter(r['similarity'])}{r['similarity']:.2f}</td>"
                       f"<td class='n'>{fmt(r['bot'])}</td><td class='n'>{fmt(r['human'])}</td><td class='n'>{r['loss']:.4f}</td></tr>")
        out.append("</table>")
        return "".join(out)

    o.append(f"<h3>The 30 measures that cost the most</h3>{rows(feats[:30])}")
    o.append(f"<details><summary>All {len(feats)} measures</summary>{rows(feats)}</details>")
    o.append("<h2>Read more</h2><p>Method and validation: <code>Docs/Research/HLI_v3/HLI_V3_METHOD.md</code>. Run history: "
             "<code>Docs/Research/HLI_v3/ITERATIONS.md</code>. By-range gunplay: <code>Docs/Research/HLI_v3/BY_RANGE.md</code>. "
             "Colours: TOKEY FIT bots blue, the player orange (reference palette slots 1-2).</p>")
    o.append("</main></body></html>")
    return "\n".join(o)


def write(entry: dict, out: Path = OUT) -> Path:
    out.write_text(build(entry), encoding="utf-8", newline="\n")
    return out


def main(argv=None):
    ap = argparse.ArgumentParser()
    ap.add_argument("--tag", default=None)
    ap.add_argument("--out", default=str(OUT))
    a = ap.parse_args(argv)
    tag = a.tag or _latest_tag()
    p = write(_entry(tag), Path(a.out))
    print("wrote", p)


if __name__ == "__main__":
    main()
