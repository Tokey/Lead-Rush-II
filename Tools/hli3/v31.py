"""HLI v3.1: the repaired headline beside HLI v3. HLI v3 (score.py, hli3_eval.py) is not changed by this file.

What differs from v3, one line each (reasons in Docs/Research/HLI_v3/HLI_V3_METHOD.md, "HLI v3.1"):
  S1  no gate in the headline. A bounded gate without fitted coefficients is reported beside it, and gate trips per 100
      segments are counted.
  S2  detector at fixed window counts on both sides, a frozen human window set, the same maps on both sides, the control
      built like the test (one sitting of the player against the other sittings), AUC with its SD, no 0.02 floor.
  S4  segments of 120 s for bench and reference; gunplay domains use MK18 segments of the new-gunplay sittings only.
  S6  three more measures: trigger release after the last round, strafe change with no rest, still hand while roaming.

    py -3 Tools/hli3/v31.py rescore      score every bench on this disk with v3 and v3.1, write the table
    py -3 Tools/hli3/v31.py human        the player: leave one match out, and each sitting held out
    py -3 Tools/hli3/v31.py accept       the acceptance checks on the 8 runs of the shipped profile
"""
from __future__ import annotations

import os
os.environ.setdefault("OMP_NUM_THREADS", "4")

import hashlib
import json
import math
import pickle
import sys
import warnings
from pathlib import Path

import numpy as np
import pandas as pd

sys.path.insert(0, str(Path(__file__).resolve().parents[1]))
warnings.filterwarnings("ignore")

from hli3 import data as D, features as F, score as S  # noqa: E402

VERSION = "x1"                       # bump when anything below changes what a segment or a calibration holds
HUMAN = ("2aiA", "nda4", "3hjH", "Rq4f")          # frozen: later recordings do not move v3.1 until this is changed
SITTINGS = {"2aiA": "2aiA", "nda4": "nda4", "3hjH": "3hjH", "Rq4f": "3hjH"}   # Rq4f is one match, same gunplay as 3hjH
NEW_GUN = ("2aiA", "nda4")
SEG = 120.0
MIN_PART = 110.0                     # a last part shorter than this is dropped, so all segments have one length
GRID_DEG = 0.042                     # the smallest mouse step in the player's logs (degrees per count)
N_BOT_MAP, N_HUM_MAP, DRAWS = 20, 100, 10     # detector windows per map, both sides, and random draws averaged
FITTED = {"A_psd_slope", "D_ms_slope", "D_ms_icpt", "D_dur_slope", "D_fitts_a", "D_fitts_b"}   # regression coefficients
GATE_CAP, GATE_FLOOR = 1.0, 0.8
SCORES_JSON = D.ROOT / "Docs" / "Research" / "HLI_v3" / "v31_scores.json"


# ---------------------------------------------------------------------------------------------------- segments

def segments(duration: float) -> list[tuple[float, float]]:
    out, t0 = [], 0.0
    while duration - t0 >= MIN_PART:
        out.append((t0, min(t0 + SEG, duration)))
        t0 += SEG
    return out


# ---------------------------------------------------------------------------------------------------- new measures (S6)

def release_times(t, firing, ammo, alive) -> list[tuple[float, float]]:
    """(time of the run-out, seconds the trigger stayed down after it) for every magazine emptied with the trigger down."""
    out = []
    hit = np.flatnonzero((ammo[1:] == 0) & (ammo[:-1] > 0) & (firing[:-1] == 1) & (alive[1:] == 1)) + 1
    up = np.flatnonzero((firing == 0) | (alive == 0))
    for i in hit:
        k = np.searchsorted(up, i)
        if k < len(up):
            out.append((float(t[i]), float(t[up[k]] - t[i])))
    return out


def strafe_changes(t, x, alive) -> list[tuple[float, bool]]:
    """(time, no frame at rest) for every left<->right change of the strafe axis within 0.5 s, inside one life."""
    s = np.sign(np.round(x))
    nz = np.flatnonzero((s != 0) & (alive == 1))
    life = np.cumsum(np.r_[0, np.diff(alive.astype(np.int8)) != 0])
    out = []
    for a, b in zip(nz[:-1], nz[1:]):
        if s[a] != s[b] and life[a] == life[b] and t[b] - t[a] <= 0.5:
            out.append((float(t[b]), bool(b == a + 1)))
    return out


def on_count_grid(d, q=GRID_DEG):
    """What a mouse would send for this motion: whole counts, the rest carried to the next frame."""
    c = np.trunc(np.cumsum(np.nan_to_num(d)) / q)
    return np.diff(c, prepend=0.0)


def hand_windows(t, dx, dy, busy) -> list[tuple[float, bool]]:
    """(window start, hand still) for every 50 ms window in which nobody is in view and nothing is fired."""
    if not len(t):
        return []
    k = np.floor(t / 0.05 + 1e-9).astype(np.int64)
    k0 = k[0]
    n = int(k[-1] - k0) + 1
    moved = np.bincount(k - k0, weights=(np.abs(dx) > 1e-6).astype(float) + (np.abs(dy) > 1e-6), minlength=n)
    bad = np.bincount(k - k0, weights=busy.astype(float), minlength=n)
    cnt = np.bincount(k - k0, minlength=n)
    ok = (cnt > 0) & (bad == 0)
    return [((k0 + i) * 0.05, bool(moved[i] == 0)) for i in np.flatnonzero(ok)]


def new_measures(tk: pd.DataFrame, is_human: bool, weapon_names: list, parts: list) -> list[dict]:
    """One actor's raw ticks, sorted by time -> one dict per segment."""
    t = tk["match_time"].to_numpy(float)
    alive = (tk["alive"].to_numpy() == 1).astype(np.int8)
    firing = tk["is_firing"].to_numpy()
    rel = release_times(t, firing, tk["ammo_mag"].to_numpy(), alive)
    stc = strafe_changes(t, tk["raw_wasd_x"].to_numpy(float), alive)
    dx, dy = tk["raw_look_dx"].to_numpy(float), tk["raw_look_dy"].to_numpy(float)
    if not is_human:
        dx, dy = on_count_grid(dx), on_count_grid(dy)
    busy = (alive == 0) | (firing == 1) | (tk["has_visible_enemy"].to_numpy() == 1)
    hand = hand_windows(t, dx, dy, busy)
    mk18 = np.array([("mk18" in str(n).lower()) for n in weapon_names] + [False])
    is_mk18 = mk18[tk["weapon_code"].to_numpy().astype(int)] if "weapon_code" in tk.columns else np.zeros(len(t), bool)
    out = []
    for t0, t1 in parts:
        r = [d for tt, d in rel if t0 <= tt < t1]
        s = [n for tt, n in stc if t0 <= tt < t1]
        h = [st for tt, st in hand if t0 <= tt < t1]
        m = (t >= t0) & (t < t1) & (alive == 1)
        out.append({"H_release50": float(np.median(r)) if len(r) >= 2 else np.nan,
                    "B_strafe_norest": (sum(s) + 0.5) / (len(s) + 1.0) if len(s) >= 4 else np.nan,
                    "A_hand_still": float(np.mean(h)) if len(h) >= 100 else np.nan,
                    "mk18_share": float(is_mk18[m].mean()) if m.any() else np.nan})
    return out


def extract_match(m: D.Match) -> pd.DataFrame:
    p = D._cache_dir(m) / f"features_v31_{F.FEATURE_VERSION}{VERSION}.parquet"
    if p.exists():
        return pd.read_parquet(p)
    keep = F.match_segments
    F.match_segments = segments
    try:
        df = pd.DataFrame(F.extract_match(m))
    finally:
        F.match_segments = keep
    if len(df):
        raw = D.load_raw(m)
        tk = raw["ticks"]
        names = raw["codes"].get("weapon", [])
        parts = segments(float(m.meta.get("durationSeconds") or tk["match_time"].max()))
        extra = {}
        for aid, a in tk.groupby("participant_id"):
            sub = df[df["actor_id"] == int(aid)]
            if not len(sub):
                continue
            nm = new_measures(a.sort_values("match_time", kind="stable"), bool((sub["group"] == "Human").iloc[0]), names,
                              parts)
            for i, row in sub.iterrows():
                extra[i] = nm[int(row["seg"])]
        df = df.join(pd.DataFrame.from_dict(extra, orient="index"))
    p.parent.mkdir(parents=True, exist_ok=True)
    df.to_parquet(p, index=False)
    return df


def windows(m: D.Match) -> pd.DataFrame:
    w = S.match_windows(m)
    return w.assign(scene=m.scene) if len(w) else w


def load_bench(ms: list) -> tuple[pd.DataFrame, pd.DataFrame]:
    fs = [extract_match(m) for m in ms]
    ws = [windows(m) for m in ms]
    return (pd.concat([f for f in fs if len(f)], ignore_index=True),
            pd.concat([w for w in ws if len(w)], ignore_index=True))


# ---------------------------------------------------------------------------------------------------- detector (S2)

def _draw(W: pd.DataFrame, per_map: dict, rng) -> pd.DataFrame:
    idx = []
    for scene, n in per_map.items():
        pool = np.flatnonzero((W["scene"] == scene).to_numpy())
        idx.extend(rng.choice(pool, size=min(n, len(pool)), replace=False))
    return W.iloc[np.sort(idx)]


def detector(Wh: pd.DataFrame, Wc: pd.DataFrame, draws: int = DRAWS, seed: int = 0) -> dict:
    """AUC of the classifier, candidate windows Wc against player windows Wh, at fixed counts per map on both sides.
    Every draw takes ONE candidate match per map, so eight benches pooled look to the classifier like one bench."""
    cols = [c for c in Wh.columns if c not in ("source", "match", "actor_id", "group", "scene")]
    maps = sorted(set(Wc["scene"]) & set(Wh["scene"]))
    if not maps:
        return {"auc": np.nan, "auc_sd": np.nan, "n_bot": 0, "n_hum": 0}
    held = {s: sorted(Wc.loc[Wc["scene"] == s, "match"].unique()) for s in maps}
    nb = {s: N_BOT_MAP for s in maps}
    used = []
    nh = {s: min(N_HUM_MAP, int((Wh["scene"] == s).sum())) for s in maps}
    rng = np.random.default_rng(seed)
    aucs = []
    for k in range(draws):
        one = Wc[Wc["match"].isin([held[s][rng.integers(len(held[s]))] for s in maps])]
        b, h = _draw(one, nb, rng), _draw(Wh, nh, rng)
        used.append(len(b))
        aucs.append(S.c2st_auc(h[cols], b[cols], h["match"], b["match"] + "_" + b["actor_id"].astype(str), seed=k))
    aucs = np.array([a for a in aucs if np.isfinite(a)])
    return {"auc": float(aucs.mean()) if len(aucs) else np.nan, "auc_sd": float(aucs.std()) if len(aucs) else np.nan,
            "n_bot": int(round(float(np.mean(used)))), "n_hum": int(sum(nh.values()))}


def control(Wh: pd.DataFrame) -> dict:
    """The player against himself, built like the test: a bench-sized draw of one sitting against the other sittings."""
    sit = Wh["source"].map(SITTINGS)
    out = {}
    for s in sorted(sit.unique()):
        if (sit != s).sum() and (sit == s).sum():
            out[s] = detector(Wh[sit != s], Wh[sit == s], draws=3 * DRAWS)["auc"]
    return out


def c_of(auc: float, auc_ref: float) -> float:
    if not np.isfinite(auc):
        return 1.0
    return float(np.clip((1.0 - auc) / (1.0 - auc_ref), 0.0, 1.0))


# ---------------------------------------------------------------------------------------------------- calibration

def human_data() -> tuple[pd.DataFrame, pd.DataFrame]:
    ms = [m for s in HUMAN for m in D.discover_human(s)]
    fs = pd.concat([x for x in (extract_match(m) for m in ms) if len(x)], ignore_index=True)
    Wh = pd.concat([x for x in (windows(m) for m in ms) if len(x)], ignore_index=True)
    return fs[fs["group"] == "Human"].reset_index(drop=True), Wh[Wh["group"] == "Human"].reset_index(drop=True)


def gunplay_mask_sources(H: pd.DataFrame) -> pd.DataFrame:
    """Gunplay domains take the sources 2aiA and nda4 (score.py): their segments with another gun get another name."""
    H = H.copy()
    other = H["source"].isin(NEW_GUN) & ~(H["mk18_share"] >= 0.9)
    H.loc[other, "source"] = H.loc[other, "source"] + "_othergun"
    return H


def fit(H: pd.DataFrame, Wh: pd.DataFrame) -> dict:
    fc = F.feature_columns(H)
    G = gunplay_mask_sources(H)
    cal = S.calibrate(G, fc, 1.0)
    ctl = control(Wh)
    return {"fc": fc, "cal": cal, "ref": S.fit_calibrated(G, fc, cal), "H": G, "Wh": Wh, "control": ctl,
            "auc_ref": max(0.5, float(np.mean(list(ctl.values())))) if ctl else 0.5}


def calibration(verbose=True) -> dict:
    H, Wh = human_data()
    key = hashlib.sha1(pd.util.hash_pandas_object(H[["match", "seg", "alive_s"]], index=False).values.tobytes()
                       ).hexdigest()[:10] + f"_{F.FEATURE_VERSION}{VERSION}"
    p = D.CACHE / f"calibration31_{key}.pkl"
    if p.exists():
        return pickle.load(open(p, "rb"))
    if verbose:
        print(f"HLI v3.1 calibrating on {len(H)} segments / {H['match'].nunique()} matches ({key}) ...", flush=True)
    out = fit(H, Wh)
    out["key"] = key
    out["loo"] = S.human_loo(out["H"], out["fc"], 1.0, nested=True)
    pickle.dump(out, open(p, "wb"))
    return out


# ---------------------------------------------------------------------------------------------------- scoring

def biomech_z(cal, sc: pd.DataFrame) -> pd.DataFrame:
    return sc[["z_" + f for f in cal["ref"].spec.index
               if cal["ref"].spec.at[f, "category"] == "biomech" and "z_" + f in sc.columns]]


def bounded_gate(Z: pd.DataFrame) -> np.ndarray:
    """exp(-0.25 x sum of excess over 3 tolerances), fitted coefficients left out, each measure at most 1, floor 0.8."""
    Z = Z.drop(columns=[c for c in Z.columns if c[2:] in FITTED])
    ex = np.clip(np.nan_to_num(np.abs(Z.to_numpy(float))) - S.GATE_Z, 0.0, GATE_CAP).sum(axis=1)
    return np.maximum(np.exp(-S.GATE_K * ex), GATE_FLOOR)


def segment_scores(cal, G: pd.DataFrame) -> pd.DataFrame:
    return S.score_segments(cal["ref"], G, cal["cal"].q90)


def score_group(cal, G: pd.DataFrame, Wg: pd.DataFrame, draws: int = DRAWS, B: int = 2000) -> dict:
    sc = segment_scores(cal, G)
    seg = sc["HLI_seg_nogate"].to_numpy(float)
    det = detector(cal["Wh"], Wg, draws) if len(Wg) >= 20 else {"auc": np.nan, "auc_sd": np.nan, "n_bot": 0, "n_hum": 0}
    C = c_of(det["auc"], cal["auc_ref"])
    hli = S.group_hli(seg, C)
    rng = np.random.default_rng(7)
    means = rng.choice(seg, size=(B, len(seg)), replace=True).mean(axis=1)
    aucs = rng.normal(det["auc"], det["auc_sd"], B) if np.isfinite(det["auc"]) else np.full(B, np.nan)
    boot = np.array([S.group_hli(np.array([m]), c_of(a, cal["auc_ref"])) for m, a in zip(means, aucs)])
    Z = biomech_z(cal, sc)
    trips = (np.abs(Z) > S.GATE_Z).sum()
    n = len(G)
    return {"hli31": round(hli, 2), "spread": round(float(boot.std()), 2), "seg_mean": round(float(seg.mean()), 2),
            "auc": None if not np.isfinite(det["auc"]) else round(det["auc"], 3),
            "auc_sd": None if not np.isfinite(det["auc_sd"]) else round(det["auc_sd"], 3),
            "auc_ref": round(cal["auc_ref"], 3), "C": round(C, 3), "windows_bot": det["n_bot"],
            "windows_player": det["n_hum"], "n_segments": int(n),
            "gate_bounded": round(float(bounded_gate(Z).mean()), 3),
            "trips_per_100": {c[2:]: round(100.0 * int(v) / n, 1) for c, v in trips.items() if v},
            "trips_total_per_100": round(100.0 * float(trips.sum()) / n, 1)}


def line(r: dict) -> str:
    return (f"HLI v3.1 {r['hli31']:6.2f} +- {r['spread']:.2f}  (segments {r['seg_mean']:.1f}, detector AUC {r['auc']} "
            f"+- {r['auc_sd']} against player {r['auc_ref']}, C {r['C']}, {r['windows_bot']}+{r['windows_player']} windows)  "
            f"bounded gate {r['gate_bounded']}, trips/100 {r['trips_total_per_100']} "
            f"(E_tremor {r['trips_per_100'].get('E_tremor', 0.0)})")


def bench_scores(ms: list, groups=("HumanFitted", "HumanLike")) -> dict:
    cal = calibration()
    df, W = load_bench(ms)
    return {g: {**score_group(cal, df[df["group"] == g], W[W["group"] == g]), "calibration31": cal["key"]}
            for g in groups if (df["group"] == g).any()}


# ---------------------------------------------------------------------------------------------------- the player

def human_check(cal) -> dict:
    """Leave one match out (segments), and each sitting held out of everything (reference, tolerances, control, detector)."""
    loo = cal["loo"]
    v = loo["HLI_seg_nogate"].to_numpy(float)
    low = loo.loc[loo["HLI_seg_nogate"].idxmin()]
    out = {"loo": {"segments": len(v), "mean": round(float(v.mean()), 2), "min": round(float(v.min()), 2),
                   "under_80": int((v < 80).sum()), "lowest": f"{low['match']} seg {int(low['seg'])}",
                   "with_v3_gate_min": round(float(loo["HLI_seg"].min()), 2)}, "sittings": {}}
    Z = loo[[c for c in loo.columns if c.startswith("z_")]]
    Z = biomech_z(cal, Z)
    out["loo"]["trips_total_per_100"] = round(100.0 * float((np.abs(Z) > S.GATE_Z).sum().sum()) / len(loo), 1)
    out["loo"]["trips_E_tremor_per_100"] = round(100.0 * float((np.abs(Z.get("z_E_tremor")) > S.GATE_Z).sum()) / len(loo), 2)
    H0, W0 = human_data()
    sit, wsit = H0["source"].map(SITTINGS), W0["source"].map(SITTINGS)
    for s in sorted(sit.unique()):
        c = fit(H0[sit != s].reset_index(drop=True), W0[wsit != s].reset_index(drop=True))
        r = score_group(c, H0[sit == s], W0[wsit == s])
        out["sittings"][s] = {k: r[k] for k in ("hli31", "spread", "seg_mean", "auc", "auc_ref", "C", "n_segments")}
    return out


# ---------------------------------------------------------------------------------------------------- every old bench

def bench_dirs() -> list[tuple[str, Path]]:
    logs = D.ROOT / "Logs"
    out = [(p.name.split("Tel_")[1], p) for p in logs.glob("LR2_HLI3_Tel_*")]
    out += [(p.name.split("Tel_")[1], p) for p in logs.glob("LR2_OldVsNew_Tel_iter*")]
    return sorted(out, key=lambda t: (not t[0].startswith("iter"), int("".join(c for c in t[0] if c.isdigit()) or 0), t[0]))


def _matches(item):
    tag, path = item
    return D.discover_bench(path, tag if not tag.startswith("iter") else None)


def _warm(item):
    try:
        for m in _matches(item):
            extract_match(m)
            windows(m)
        return item[0], None
    except Exception as ex:
        return item[0], f"{type(ex).__name__}: {ex}"


def old_v3() -> dict:
    """The number every old bench was published with."""
    hist = D.ROOT / "Logs" / "LR2_HLI_SelfImprove"
    out = {}
    ed = hist / "hli3_rescored_editor_benches.json"
    if ed.exists():
        for e in json.loads(ed.read_text(encoding="utf-8")):
            out[e["tag"].replace("LR2_OldVsNew_Tel_", "")] = {"hli": e.get("HumanFitted", {}).get("hli"),
                                                              "calibration": "26e85c7966_f1", "fv": "f1"}
    for e in json.loads((hist / "hli3_history.json").read_text(encoding="utf-8")):
        out[e["tag"]] = {"hli": e.get("groups", {}).get("HumanFitted", {}).get("hli"),
                         "calibration": e.get("calibration"), "fv": e.get("feature_version")}
    return out


def v3_again(tag: str, rec: dict) -> float | None:
    """HLI v3 computed again with the calibration and the cached per-match tables it was published with."""
    import hli3_eval as E
    pk = D.CACHE / f"calibration_{rec['calibration']}.pkl"
    base = D.CACHE / tag
    if not pk.exists() or not base.is_dir():
        return None
    dirs = sorted(d for d in base.iterdir() if d.is_dir() and "_" not in d.name)
    fs = [d / f"features_{rec['fv']}.parquet" for d in dirs]
    ws = [d / f"windows_{rec['fv']}.parquet" for d in dirs]
    fs, ws = [f for f in fs if f.exists()], [w for w in ws if w.exists()]
    if not fs or not ws:
        return None
    cal = pd.read_pickle(pk)
    df = pd.concat([pd.read_parquet(f) for f in fs], ignore_index=True)
    W = pd.concat([pd.read_parquet(w) for w in ws], ignore_index=True)
    G = df[df["group"] == "HumanFitted"]
    return E.score_group(cal, G, W[W["group"] == "HumanFitted"])["hli"] if len(G) else None


def cmd_rescore():
    from concurrent.futures import ProcessPoolExecutor
    cal = calibration()
    items = bench_dirs()
    os.environ["OMP_NUM_THREADS"] = "1"
    with ProcessPoolExecutor(4) as ex:
        for tag, err in ex.map(_warm, items):
            if err:
                print(f"  ! {tag}: {err}", flush=True)
    os.environ["OMP_NUM_THREADS"] = "4"
    old = old_v3()
    res = {}
    for item in items:
        tag = item[0]
        try:
            ms = _matches(item)
            g = bench_scores(ms)
        except Exception as ex:
            print(f"  ! {tag}: {type(ex).__name__}: {ex}", flush=True)
            res[tag] = unscored(tag, old.get(tag))
            continue
        if "HumanFitted" not in g:
            continue
        rec = old.get(tag)
        again = v3_again(tag, rec) if rec else None
        res[tag] = {"maps": len(ms), "v3": rec["hli"] if rec else None, "v3_again": again,
                    "v3_calibration": rec["calibration"] if rec else None,
                    "time": ms[0].meta.get("startedUtc") or "", **{"v31": g["HumanFitted"]},
                    "humanlike31": g.get("HumanLike", {}).get("hli31")}
        print(f"  {tag:7s} v3 {res[tag]['v3']} (again {again})  {line(g['HumanFitted'])}", flush=True)
    SCORES_JSON.write_text(json.dumps({"calibration31": cal["key"], "auc_ref": cal["auc_ref"], "control": cal["control"],
                                       "benches": res}, indent=1), encoding="utf-8", newline="")
    write_table()


def unscored(tag: str, rec: dict | None) -> dict:
    """A bench HLI v3.1 cannot score (matches of 60 to 90 s, shorter than one segment): it keeps its v3 number."""
    return {"maps": 0, "v3": rec["hli"] if rec else None, "v3_again": v3_again(tag, rec) if rec else None, "v31": None}


def shipped_line(b: dict) -> str:
    h3 = np.array([b[t]["v3"] for t in SHIPPED_RUNS if t in b])
    h31 = np.array([b[t]["v31"]["hli31"] for t in SHIPPED_RUNS if t in b])
    return (f"The {len(h31)} runs of the shipped profile ({', '.join(SHIPPED_RUNS)}): v3 {h3.mean():.2f} with a standard "
            f"deviation of {h3.std(ddof=1):.2f} between runs, v3.1 {h31.mean():.2f} with {h31.std(ddof=1):.2f}.")


def write_table():
    d = json.loads(SCORES_JSON.read_text(encoding="utf-8"))
    md = ["# Every old bench with HLI v3 and HLI v3.1", "",
          "Generated by `py -3 Tools/hli3/v31.py rescore`. TOKEY FIT bots only. `v3` is the number the bench was published "
          "with. `v3 again` is the same formula run today on the calibration and per-match tables of that time. `v3.1` is "
          f"on calibration `{d['calibration31']}` (the player against another sitting of himself: AUC {d['auc_ref']:.3f}). "
          "`spread` is one standard deviation from resampling the segments and the detector draws. It does not hold the "
          "run to run noise of playing the maps again.", "",
          "`v3` and `v3.1` use different rulers: do not compare a number of one with a number of the other. One run decides "
          "nothing; a profile is replaced only after 8 benches per arm run in turns. `v3.1` is not a share of being human: "
          "bad old bots read about 50 to 60 on it.", "",
          shipped_line(d["benches"]), "",
          "| Bench | v3 | v3 again | v3.1 | spread | Segment mean (v3.1) | Detector AUC | E_tremor trips per 100 |",
          "|---|---|---|---|---|---|---|---|"]
    f = lambda v: "-" if v is None else f"{v:.2f}"
    for tag, r in d["benches"].items():
        v = r["v31"]
        if v is None:
            md.append(f"| {tag} | {f(r['v3'])} | {f(r['v3_again'])} | - (matches shorter than a segment) | - | - | - | - |")
            continue
        md.append(f"| {tag}{'' if r['maps'] == 4 else f' ({r['maps']} maps)'} | {f(r['v3'])} | {f(r['v3_again'])} | "
                  f"**{v['hli31']:.2f}** | {v['spread']:.2f} | {v['seg_mean']:.2f} | {v['auc']} | "
                  f"{v['trips_per_100'].get('E_tremor', 0.0)} |")
    (SCORES_JSON.parent / "V31_SCORES.md").write_text("\n".join(md) + "\n", encoding="utf-8", newline="")


SHIPPED_RUNS = ["v3i27", "v3i28", "v3i35", "v3i57", "v3i58", "v3i69", "v3i71", "v3i75"]


def cmd_accept():
    cal = calibration()
    runs = [load_bench(D.discover_bench(D.ROOT / "Logs" / f"LR2_HLI3_Tel_{t}", t)) for t in SHIPPED_RUNS]
    one = [score_group(cal, df[df.group == "HumanFitted"], W[W.group == "HumanFitted"]) for df, W in runs]
    h = np.array([r["hli31"] for r in one])
    print(f"8 runs of the shipped profile: v3.1 mean {h.mean():.2f} SD {h.std(ddof=1):.2f}: "
          + " ".join(f"{x:.1f}" for x in h))
    for k in (1, 2, 4, 8):
        cs, au = [], []
        for i in range(0, 8, k):
            W = pd.concat([w.assign(match=t + "_" + w["match"]) for t, (_, w) in
                           zip(SHIPPED_RUNS[i:i + k], runs[i:i + k])], ignore_index=True)
            r = detector(cal["Wh"], W[W.group == "HumanFitted"], draws=DRAWS * k)
            cs.append(c_of(r["auc"], cal["auc_ref"]))
            au.append(r["auc"])
        print(f"  detector at {k} benches pooled: AUC {np.mean(au):.3f}  C {np.mean(cs):.3f}  (groups: "
              + " ".join(f"{c:.3f}" for c in cs) + ")")
    seg = pd.concat([df[df.group == "HumanFitted"] for df, _ in runs], ignore_index=True)
    sc = segment_scores(cal, seg)
    Z = biomech_z(cal, sc)
    print(f"bot E_tremor trips per 100 segments: {100 * (np.abs(Z['z_E_tremor']) > 3).mean():.1f}, all biomech "
          f"{100 * (np.abs(Z) > 3).sum().sum() / len(seg):.1f} ({len(seg)} segments)")
    print("player:", json.dumps(human_check(cal), indent=1))


def cmd_human():
    cal = calibration()
    print("control (one sitting against the others):", {k: round(v, 3) for k, v in cal["control"].items()},
          "-> AUC_ref", round(cal["auc_ref"], 3))
    print(json.dumps(human_check(cal), indent=1))


if __name__ == "__main__":
    sys.path.insert(0, str(Path(__file__).resolve().parents[1]))
    from hli3 import v31
    {"rescore": v31.cmd_rescore, "human": v31.cmd_human, "accept": v31.cmd_accept}[sys.argv[1]]()
