"""HLI v3 scoring: the equation, human calibration, the classifier detector, and the Playstyle Similarity Index.

The equation (one ~2-minute segment s of one actor; reference = human segments R):

  1. transform   y_f = T_f(x_f)            logit for shares, log for positive amounts, identity for signed values
  2. reference   mu_f  = weighted median of y_f over R          (sessions weighted; gunplay domains: newest session only)
                 sig_f = weighted MAD * 1.4826 over R            (match-to-match spread of ONE player, same segment size)
  3. any-human   sig*_f = sqrt(sig_f^2 + kappa_f^2)               kappa_f = between-player spread prior of the feature's
                                                                  category (biomech 0.10, skill 0.35, context 0.35,
                                                                  style 0.55, rare actions 0.90); kappa = 0 gives the
                                                                  Playstyle Similarity Index (PSI) of that one player
  4. similarity  z_f = (y_f - mu_f) / sig*_f,    s_f = exp(-0.5 * max(0, |z_f| - tau)^2),   tau = 1
  5. domain      S_d = [ sum_f w_f s_f / sum_f w_f ]^(1-beta) * J_d^beta        beta = 0.2
                 J_d = exp(-0.5 * max(0, (D2_d - q90_d) / q90_d))      joint term: D2_d = shrunk-Mahalanobis distance
                                                                        of the domain's z-vector (human correlations),
                                                                        q90_d = its 90th percentile over held-out humans
  6. gate        G = exp(-0.25 * sum_{f in biomech} max(0, |z_f| - 3))           physiologically implausible values
  7. segment     HLI_seg = 100 * G * prod_d S_d^(omega_d)                         (omega over the domains present)
  8. group       HLI = 100 * (mean_s HLI_seg / 100)^(1-omega_C) * C^(omega_C)     omega_C = 0.15
                 C = clip((1 - AUC) / (1 - AUC_ctrl), 0.02, 1)          AUC: LightGBM classifier, bot vs human 10 s
                                                                        windows, cross-validated by match;
                                                                        AUC_ctrl: same classifier on human vs human
Humans are checked leave-one-match-out: each human match is scored against a reference built without it.
"""

from __future__ import annotations

import json
import math
from dataclasses import dataclass, field

import numpy as np
import pandas as pd

from . import features as F

TAU = 1.0
BETA_JOINT = 0.2
OMEGA_C2ST = 0.15
GATE_Z = 3.0
GATE_K = 0.25

DOMAIN_WEIGHTS = {
    "A": 0.10, "B": 0.10, "C": 0.06, "D": 0.10, "E": 0.09, "F": 0.08, "G": 0.07, "H": 0.08,
    "I": 0.07, "J": 0.05, "K": 0.05, "L": 0.04, "M": 0.06, "X": 0.05,
}

KAPPA = {"biomech": 0.10, "skill": 0.35, "context": 0.35, "style": 0.55, "rare": 0.90}
CAT_WEIGHT = {"biomech": 1.5, "skill": 1.0, "context": 0.7, "style": 1.0, "rare": 0.5}

# ---------------------------------------------------------------------------------------------------- feature spec

PROB = {
    "H_tap_share", "A_still", "A_fast", "A_yaw_share", "A_sprint_still", "A_look_move_gt45", "A_yaw_cover10",
    "B_still", "B_walk", "B_sprint", "B_sprint_roam", "B_crouch", "B_prone", "B_air", "B_strafe_share", "B_fwd_share",
    "B_back_share", "B_ads_move", "B_ads",
    "C_cover_near", "C_wall_near", "C_ray_short", "C_high_share", "C_camp",
    "D_over_rate", "E_still", "E_on2", "E_on5",
    "F_rt_sub140", "F_ads_lead_share", "F_ads_at_first_shot", "F_hit_turn_share",
    "G_hit_1", "G_hit_2_4", "G_hit_5_9", "G_hit_10p",
    "H_b1", "H_b2_3", "H_b4_7", "H_b8_15", "H_b16p", "H_offtarget", "H_move_fire", "H_ads_shots", "H_hip_close",
    "H_crouch_fire", "H_fire_duty",
    "I_kill_share", "I_death_share", "I_first_share", "I_win_first", "I_retreat_low", "I_expo", "I_multi",
    "K_reload_tac", "K_reload_combat", "K_reload_cancel", "K_nade_blind", "K_lean_duty", "K_death_back",
    "K_death_reload", "K_death_sprint", "K_death_ads",
    "L_acc", "L_hs", "M_stay", "M_sprint_fire", "M_fire_reload", "M_still_move", "M_sprint_ads",
    "A_hand_still", "B_strafe_norest",     # HLI v3.1 only (v31.py)
}
PROB_PREFIX = ("B_key_", "J_share_", "J_ads_", "J_acc_", "J_tap_")
SIGNED_PREFIX = ("J_aimv_",)   # f2: crosshair height vs chest by range, degrees, either sign
SIGNED = {
    "A_pitch50", "A_psd_slope", "E_bias_yaw", "E_bias_pitch", "E_err_dist_slope", "E_track_gain",
    "D_ms_slope", "D_ms_icpt", "D_dur_slope", "D_fitts_b", "D_fitts_a", "G_gain", "G_drift_slope", "G_comp_onset",
    "I_approach50", "M_burst_shots", "M_burst_pans", "M_burst_ads", "M_ac_peak",
}
BIOMECH = {
    "A_psd_slope", "A_hi_band", "A_dwell50", "A_dwell90", "A_pan_pv50", "A_pan_pv90", "A_pan_dur50", "A_w99",
    "B_acc90", "B_stop50", "B_strafe_iri_cv",
    "D_dur50", "D_dur90", "D_pv50", "D_pv90", "D_ms_slope", "D_ms_icpt", "D_dur_slope", "D_fitts_b", "D_fitts_a",
    "D_ttp_mean", "D_ttp_sd", "D_str50", "D_subs_mean", "D_over_rate", "D_over50",
    "E_tremor", "E_jerk90", "E_track_lag", "F_rt_tail", "F_rt25", "H_isi_cv",
    "M_burst_shots", "M_burst_pans", "M_burst_ads", "M_ac_peak",
    "X_dur50", "X_pv50", "X_ttp_mean", "X_str50", "X_over50", "X_ferr50",
}
SKILL_PREFIX = ("E_err", "E_on", "E_sd_", "E_acq", "G_", "J_acc_", "L_")
SKILL = {"E_err_dist_slope", "E_track_gain", "F_rt50", "F_rt75", "F_rt_sub140", "F_hit_turn50", "F_hit_turn_share",
         "F_switch50", "I_ttk50", "I_ttd50", "I_first_share", "I_win_first", "I_dmg_ep", "D_ferr50", "H_offtarget"}
CONTEXT = {"I_rate", "I_dur50", "I_dur90", "I_kill_share", "I_death_share", "I_approach50", "I_retreat_low", "I_expo",
           "I_peek_rate", "I_peek50", "I_multi", "C_spawn_contact50", "C_life50", "K_death_back", "K_death_reload",
           "K_death_sprint", "K_death_ads", "K_kills_per_life"}
RARE = {"B_crouch", "B_crouch_tog", "B_prone", "B_air", "B_jump_rate", "B_slide_rate", "K_lean_duty", "K_nade_rate",
        "K_nade_blind", "K_nade_dist50", "K_nade_dmg_per", "K_switch_rate", "H_crouch_fire", "K_reload_cancel"}


def feature_spec(cols: list[str]) -> pd.DataFrame:
    rows = []
    for c in cols:
        dom = c[0]
        if c in PROB or c.startswith(PROB_PREFIX):
            tr = "logit"
        elif c in SIGNED or c.startswith(SIGNED_PREFIX):
            tr = "id"
        else:
            tr = "log"
        if c in RARE:
            cat = "rare"
        elif c in BIOMECH:
            cat = "biomech"
        elif c in SKILL or c.startswith(SKILL_PREFIX):
            cat = "skill"
        elif c in CONTEXT:
            cat = "context"
        else:
            cat = "style"
        rows.append({"feature": c, "domain": dom, "transform": tr, "category": cat,
                     "kappa": KAPPA[cat], "weight": CAT_WEIGHT[cat], "gunplay": dom in F.GUNPLAY_DOMAINS})
    return pd.DataFrame(rows).set_index("feature")


def transform(col: np.ndarray, tr: str, offset: float) -> np.ndarray:
    x = np.asarray(col, dtype=float)
    if tr == "logit":
        p = np.clip(x, 0.01, 0.99)
        return np.log(p / (1 - p))
    if tr == "log":
        return np.log(np.clip(x, 0.0, None) + offset)
    return x


# ---------------------------------------------------------------------------------------------------- weighted stats

def wquantile(x, w, q):
    x = np.asarray(x, float)
    w = np.asarray(w, float)
    ok = np.isfinite(x) & (w > 0)
    x, w = x[ok], w[ok]
    if x.size == 0:
        return np.nan
    o = np.argsort(x)
    x, w = x[o], w[o]
    cw = np.cumsum(w) - 0.5 * w
    return float(np.interp(q * w.sum(), cw, x))


# ---------------------------------------------------------------------------------------------------- reference

@dataclass
class Reference:
    spec: pd.DataFrame
    mu: pd.Series
    sig: pd.Series            # one player's match-to-match spread (transformed scale)
    sig_eff: pd.Series        # with the between-player prior
    offset: pd.Series
    kappa_scale: float
    joint: dict = field(default_factory=dict)   # domain -> (features, inverse correlation, q90 of D2)
    n_matches: int = 0

    def z(self, df: pd.DataFrame) -> pd.DataFrame:
        out = {}
        for f in self.spec.index:
            if f not in df.columns:
                continue
            y = transform(df[f].to_numpy(), self.spec.at[f, "transform"], self.offset[f])
            out[f] = (y - self.mu[f]) / self.sig_eff[f]
        return pd.DataFrame(out, index=df.index)


def session_weight(df: pd.DataFrame) -> np.ndarray:
    from .data import HUMAN_SESSIONS
    return df["source"].map(lambda s: HUMAN_SESSIONS.get(s, {}).get("weight", 1.0)).to_numpy(float)


def conformal_scale(H: pd.DataFrame, cols: list[str], kappa_scale: float) -> pd.Series:
    """Per-feature tolerance multiplier c_f >= 1 so that held-out human matches are calibrated:
    c_f = clip(q90(|z_f| over leave-one-match-out human segments) / 1.645, 1, 4). Uses humans only."""
    zs = []
    for mk in H["match"].unique():
        ref = fit_reference(H[H["match"] != mk], cols, kappa_scale, joint=False)
        zs.append(ref.z(H[H["match"] == mk]))
    Z = pd.concat(zs)
    out = {}
    for f in cols:
        v = np.abs(Z[f].to_numpy(float)) if f in Z.columns else np.array([])
        v = v[np.isfinite(v)]
        out[f] = float(np.clip(np.percentile(v, 90) / 1.645, 1.0, 4.0)) if v.size >= 8 else 1.0
    return pd.Series(out)


TIE_SPREAD = 0.5   # s3: lower bound on a feature's human spread, as a share of its 10-90 % range in sd units


def _new_gunplay(newest) -> tuple:
    """The sessions played with the new gunplay (12-11: 2aiA and nda4); `newest` may name one session or several."""
    from . import data as D
    if newest == "2aiA":
        return tuple(D.NEW_GUNPLAY)
    return tuple(newest) if isinstance(newest, (list, tuple)) else (newest,)


def ref_median(H: pd.DataFrame, f: str, spec: pd.DataFrame, newest: str = "2aiA") -> float:
    """The human value a feature is centred on, chosen the way fit_reference chooses it (gunplay-domain
    features use only the newest-gunplay session), as a raw, untransformed median."""
    if f not in H.columns:
        return float("nan")
    sel = np.ones(len(H), bool)
    if f in spec.index and spec.at[f, "gunplay"]:
        s2 = H["source"].isin(_new_gunplay(newest)).to_numpy()
        if s2.sum() >= 6:
            sel = s2
    return wquantile(H[f].to_numpy(float)[sel], session_weight(H)[sel], 0.5)


def fit_reference(H: pd.DataFrame, cols: list[str], kappa_scale: float = 1.0, newest: str = "2aiA",
                  joint: bool = True, scale: pd.Series | None = None) -> Reference:
    """H: human segments. Gunplay-domain features use only the newest-gunplay session."""
    spec = feature_spec(cols)
    w_all = session_weight(H)
    mu, sig, off = {}, {}, {}
    for f in cols:
        sel = H["source"].isin(_new_gunplay(newest)).to_numpy() if spec.at[f, "gunplay"] else np.ones(len(H), bool)
        if spec.at[f, "gunplay"] and sel.sum() < 6:
            sel = np.ones(len(H), bool)
        x = H[f].to_numpy(float)[sel]
        w = w_all[sel]
        med_raw = wquantile(x, w, 0.5)
        off[f] = max(1e-3, 0.05 * abs(med_raw)) if np.isfinite(med_raw) else 1e-3
        y = transform(x, spec.at[f, "transform"], off[f])
        m = wquantile(y, w, 0.5)
        mad = wquantile(np.abs(y - m), w, 0.5) * 1.4826
        p10, p90 = wquantile(y, w, 0.1), wquantile(y, w, 0.9)
        if spec.at[f, "transform"] == "id":
            floor = max(1e-3, 0.05 * max(abs(m) if np.isfinite(m) else 0, (p90 - p10) if np.isfinite(p90) else 0))
        else:
            floor = 0.05
        # s3: when many matches tie at the median (a player who usually does something 0 times) the MAD collapses
        # and one event reads as 5+ sigma; the 10-90 % range bounds the spread from below. For a bell-shaped
        # feature (p90 - p10) / 2.563 is about the MAD, so the bound (half of it) never binds there.
        tie = TIE_SPREAD * (p90 - p10) / 2.563 if np.isfinite(p90) and np.isfinite(p10) else 0.0
        mu[f] = m
        sig[f] = max(mad if np.isfinite(mad) else floor, floor, tie)
    mu, sig, off = pd.Series(mu), pd.Series(sig), pd.Series(off)
    kap = spec["kappa"] * kappa_scale
    if kappa_scale > 0:
        # kappa is a between-player spread on the transformed scale; for identity features scale it by the
        # feature's own spread so it is unit-free
        kap = kap.where(spec["transform"] != "id", kap * sig.clip(lower=1e-3) * 2.0)
    if scale is not None:
        sig = sig * scale.reindex(sig.index).fillna(1.0)
    sig_eff = np.sqrt(sig ** 2 + kap.reindex(sig.index) ** 2)
    ref = Reference(spec, mu, sig, sig_eff, off, kappa_scale, n_matches=H["match"].nunique())
    if joint:
        Z = ref.z(H)
        for d in sorted(spec["domain"].unique()):
            fs = [f for f in spec.index[spec["domain"] == d] if Z[f].notna().mean() > 0.8]
            if len(fs) < 3:
                continue
            Zd = Z[fs].fillna(0.0).to_numpy()
            C = np.corrcoef(Zd, rowvar=False)
            C = np.nan_to_num(C)
            np.fill_diagonal(C, 1.0)
            C = 0.5 * C + 0.5 * np.eye(len(fs))          # fixed shrinkage toward independence
            Ci = np.linalg.pinv(C)
            ref.joint[d] = (fs, Ci, None)
    return ref


def joint_d2(ref: Reference, Z: pd.DataFrame, d: str) -> np.ndarray:
    fs, Ci, _ = ref.joint[d]
    Zd = Z.reindex(columns=fs).fillna(0.0).clip(-6, 6).to_numpy()
    return np.einsum("ij,jk,ik->i", Zd, Ci, Zd) / len(fs)


# ---------------------------------------------------------------------------------------------------- segment scores

def score_segments(ref: Reference, df: pd.DataFrame, q90: dict | None = None) -> pd.DataFrame:
    """Per-segment: s_f per feature, S_d per domain, gate, HLI_seg. q90: joint-term calibration (domain -> q90)."""
    Z = ref.z(df)
    S = np.exp(-0.5 * np.clip(np.abs(Z) - TAU, 0, None) ** 2)
    S = S.where(Z.notna())
    out = pd.DataFrame(index=df.index)
    wts = ref.spec["weight"]
    logsum = np.zeros(len(df))
    wsum = np.zeros(len(df))
    for d, om in DOMAIN_WEIGHTS.items():
        fs = [f for f in ref.spec.index[ref.spec["domain"] == d] if f in S.columns]
        if not fs:
            continue
        Sd = S[fs]
        w = Sd.notna().to_numpy() * wts[fs].to_numpy()[None, :]
        num = np.nansum(Sd.to_numpy() * w, axis=1)
        den = w.sum(axis=1)
        sd = np.where(den > 0, num / np.maximum(den, 1e-9), np.nan)
        if d in ref.joint and q90 is not None and d in q90:
            d2 = joint_d2(ref, Z, d)
            Jd = np.exp(-0.5 * np.clip((d2 - q90[d]) / q90[d], 0, None))
            out[f"J_{d}"] = Jd
            sd = np.where(np.isfinite(sd), sd ** (1 - BETA_JOINT) * Jd ** BETA_JOINT, sd)
        out[f"S_{d}"] = sd
        ok = np.isfinite(sd)
        logsum[ok] += om * np.log(np.clip(sd[ok], 1e-6, 1))
        wsum[ok] += om
    bio = [f for f in ref.spec.index[ref.spec["category"] == "biomech"] if f in Z.columns]
    excess = np.nansum(np.clip(np.abs(Z[bio].to_numpy()) - GATE_Z, 0, None), axis=1)
    gate = np.exp(-GATE_K * excess)
    out["gate"] = gate
    out["HLI_seg"] = 100.0 * gate * np.exp(logsum / np.maximum(wsum, 1e-9))
    out["HLI_seg_nogate"] = 100.0 * np.exp(logsum / np.maximum(wsum, 1e-9))     # HLI v3.1 (v31.py)
    out = pd.concat([out, S.add_prefix("s_"), Z.add_prefix("z_")], axis=1)
    return out


def calibrate_joint(H: pd.DataFrame, cols: list[str], kappa_scale: float, scale: pd.Series | None = None) -> dict:
    """q90 of the joint distance over held-out human segments (leave-one-match-out)."""
    vals = {}
    for mk in H["match"].unique():
        tr = H[H["match"] != mk]
        te = H[H["match"] == mk]
        ref = fit_reference(tr, cols, kappa_scale, scale=scale)
        Z = ref.z(te)
        for d in ref.joint:
            vals.setdefault(d, []).extend(joint_d2(ref, Z, d).tolist())
    return {d: max(1.0, float(np.percentile(v, 90))) for d, v in vals.items()}


@dataclass
class Calibration:
    kappa_scale: float
    scale: pd.Series
    q90: dict


def calibrate(H: pd.DataFrame, cols: list[str], kappa_scale: float = 1.0) -> Calibration:
    sc = conformal_scale(H, cols, kappa_scale)
    return Calibration(kappa_scale, sc, calibrate_joint(H, cols, kappa_scale, sc))


def fit_calibrated(H: pd.DataFrame, cols: list[str], cal: Calibration) -> Reference:
    return fit_reference(H, cols, cal.kappa_scale, scale=cal.scale)


def human_loo(H: pd.DataFrame, cols: list[str], kappa_scale: float = 1.0, nested: bool = True,
              cal: Calibration | None = None) -> pd.DataFrame:
    """Every human match scored against a reference built without it. nested=True also re-runs the calibration
    without the held-out match (an honest estimate of how a NEW human session would score)."""
    parts = []
    for mk in H["match"].unique():
        tr = H[H["match"] != mk]
        te = H[H["match"] == mk]
        c = calibrate(tr, cols, kappa_scale) if nested else cal
        ref = fit_calibrated(tr, cols, c)
        sc = score_segments(ref, te, c.q90)
        parts.append(pd.concat([te[["source", "match", "scene", "group", "seg"]], sc], axis=1))
    return pd.concat(parts)


# ---------------------------------------------------------------------------------------------------- C2ST detector

WINDOW_S = 10.0


def window_features(grid_actor: pd.DataFrame) -> pd.DataFrame:
    """10 s windows of one actor (valid frames only), 30 features, for the classifier."""
    a = grid_actor
    V = a["valid"].to_numpy()
    n = int(WINDOW_S * F.HZ)
    rows = []
    idx = np.flatnonzero(V)
    if idx.size < n:
        return pd.DataFrame()
    t = a["t"].to_numpy()
    for k in range(0, idx.size - n + 1, n):
        sl = idx[k:k + n]
        if t[sl[-1]] - t[sl[0]] > 2.5 * WINDOW_S:    # window spans a long death: skip
            continue
        w = a["w"].to_numpy()[sl]
        wy = a["w_yaw"].to_numpy()[sl]
        spd = a["speed"].to_numpy()[sl]
        vis = a["has_visible_enemy"].to_numpy()[sl] == 1
        fire = a["is_firing"].to_numpy()[sl] == 1
        ads = a["is_aiming"].to_numpy()[sl] == 1
        spr = a["is_sprinting"].to_numpy()[sl] == 1
        roam = ~vis & ~fire
        mx, my = a["move_x"].to_numpy()[sl], a["move_y"].to_numpy()[sl]
        kx = np.sign(np.round(a["raw_wasd_x"].to_numpy()[sl]))
        ky = np.sign(np.round(a["raw_wasd_y"].to_numpy()[sl]))
        yaw = a["yaw_u"].to_numpy()[sl]
        heading = np.degrees(np.arctan2(a["vel_x"].to_numpy()[sl], a["vel_z"].to_numpy()[sl]))
        mv = spd > 1.5
        err = a["err_total_deg"].to_numpy()[sl]
        trk = vis & (a["target_in_fov"].to_numpy()[sl] == 1) & (err < 45)
        ss = np.sign(mx) * (np.abs(mx) > 0.35)
        nz = ss[ss != 0]
        r = {
            "w50": np.percentile(w, 50), "w90": np.percentile(w, 90), "w99": np.percentile(w, 99),
            "still": np.mean(w < 5), "roam_w50": np.percentile(w[roam], 50) if roam.sum() > 10 else np.nan,
            "spr_w50": np.percentile(w[spr], 50) if spr.sum() > 10 else np.nan,
            "spd_mean": spd.mean(), "spd90": np.percentile(spd, 90), "spd_still": np.mean(spd < 0.3),
            "sprint": spr.mean(), "ads": ads.mean(), "fire": fire.mean(), "vis": vis.mean(),
            "crouch": np.mean(a["is_crouching"].to_numpy()[sl] == 1),
            "key_W": np.mean((kx == 0) & (ky == 1)), "key_S": np.mean(ky == -1), "key_AD": np.mean(kx != 0),
            "key_none": np.mean((kx == 0) & (ky == 0)),
            "look_move": np.median(np.abs(F.wrap180(heading[mv] - yaw[mv]))) if mv.sum() > 10 else np.nan,
            "strafe_rev": float(np.sum(nz[1:] != nz[:-1])) if nz.size > 1 else 0.0,
            "pitch_mean": a["pitch"].to_numpy()[sl].mean(), "pitch_sd": a["pitch"].to_numpy()[sl].std(),
            "err50": np.percentile(err[trk], 50) if trk.sum() > 10 else np.nan,
            "trk_still": np.mean(w[trk] < 3) if trk.sum() > 10 else np.nan,
            "hi_band": F.band_ratio(wy), "jerk90": np.percentile(np.abs(np.diff(wy)) * F.HZ, 90),
            "dir_rev": float(np.sum(np.diff(np.sign(wy[np.abs(wy) > 20])) != 0)) if (np.abs(wy) > 20).sum() > 2 else 0.0,
            "fwd": np.mean(my > 0.35), "back": np.mean(my < -0.35),
            "ammo_mean": a["ammo_mag"].to_numpy()[sl].mean(),
        }
        rows.append(r)
    return pd.DataFrame(rows)


def match_windows(m) -> pd.DataFrame:
    from . import data as D
    p = D._cache_dir(m) / f"windows_{F.FEATURE_VERSION}.parquet"
    if p.exists():
        return pd.read_parquet(p)
    raw = D.load_raw(m)
    at = D.actor_table(raw).set_index("actor_id")
    g = D.load_grid(m)
    parts = []
    for aid, a in g.groupby("actor_id"):
        if aid not in at.index:
            continue
        wf = window_features(a.reset_index(drop=True))
        if len(wf):
            wf.insert(0, "group", at.loc[aid, "group"])
            wf.insert(0, "actor_id", int(aid))
            wf.insert(0, "match", m.key)
            wf.insert(0, "source", m.source)
            parts.append(wf)
    out = pd.concat(parts, ignore_index=True) if parts else pd.DataFrame()
    out.to_parquet(p, index=False)
    return out


def c2st_auc(Xh: pd.DataFrame, Xb: pd.DataFrame, groups_h, groups_b, seed=0, return_model=False):
    """Cross-validated AUC of a LightGBM classifier telling bot windows (1) from human windows (0), folds by group."""
    import lightgbm as lgb
    from sklearn.metrics import roc_auc_score
    from sklearn.model_selection import GroupKFold
    X = pd.concat([Xh, Xb], ignore_index=True)
    y = np.r_[np.zeros(len(Xh)), np.ones(len(Xb))]
    g = np.r_[np.asarray(groups_h, dtype=object), np.asarray(groups_b, dtype=object)]
    n_groups = len(set(g))
    k = min(5, n_groups)
    oof = np.full(len(X), np.nan)
    params = dict(n_estimators=200, learning_rate=0.05, num_leaves=15, min_child_samples=20, subsample=0.8,
                  subsample_freq=1, colsample_bytree=0.8, reg_lambda=1.0, random_state=seed, verbose=-1,
                  class_weight="balanced")
    for tr, te in GroupKFold(n_splits=k).split(X, y, g):
        if len(set(y[tr])) < 2 or len(set(y[te])) < 2:
            continue
        clf = lgb.LGBMClassifier(**params)
        clf.fit(X.iloc[tr], y[tr])
        oof[te] = clf.predict_proba(X.iloc[te])[:, 1]
    ok = np.isfinite(oof)
    auc = float(roc_auc_score(y[ok], oof[ok])) if ok.sum() > 10 and len(set(y[ok])) == 2 else float("nan")
    if return_model:
        clf = lgb.LGBMClassifier(**params)
        clf.fit(X, y)
        return auc, clf, X, y
    return auc


def c2st_control(Wh: pd.DataFrame, n_rep=6, seed=0) -> tuple[float, float]:
    """Human vs human: random halves of the human matches; returns mean and SD of the AUC."""
    rng = np.random.default_rng(seed)
    cols = [c for c in Wh.columns if c not in ("source", "match", "actor_id", "group")]
    ms = Wh["match"].unique()
    aucs = []
    for r in range(n_rep):
        half = set(rng.permutation(ms)[: len(ms) // 2])
        a = Wh[Wh["match"].isin(half)]
        b = Wh[~Wh["match"].isin(half)]
        aucs.append(c2st_auc(a[cols], b[cols], a["match"], b["match"], seed=r))
    aucs = [x for x in aucs if np.isfinite(x)]
    return float(np.mean(aucs)), float(np.std(aucs))


def detector_factor(auc: float, auc_ctrl: float, auc_ctrl_sd: float = 0.0) -> float:
    """C = clip((1 - AUC) / (1 - AUC_ref), 0.02, 1) with AUC_ref = max(0.5, human-vs-human AUC) + its SD
    (grouped cross-validation on few matches lands below 0.5 by chance; one SD is the noise allowance)."""
    if not np.isfinite(auc):
        return 1.0
    ref = min(0.9, max(0.5, auc_ctrl) + max(0.0, auc_ctrl_sd))
    return float(np.clip((1.0 - auc) / max(1e-6, 1.0 - ref), 0.02, 1.0))


def group_hli(seg_hli: np.ndarray, c: float) -> float:
    m = float(np.nanmean(seg_hli)) / 100.0
    return 100.0 * (m ** (1 - OMEGA_C2ST)) * (c ** OMEGA_C2ST)


# ---------------------------------------------------------------------------------------------------- tells

def top_tells(ref: Reference, sc: pd.DataFrame, df: pd.DataFrame, n=12) -> list[dict]:
    """Features that cost the most score, with the candidate and human values in real units."""
    zc = [c for c in sc.columns if c.startswith("z_")]
    rows = []
    for c in zc:
        f = c[2:]
        z = sc[c].to_numpy(float)
        if not np.isfinite(z).any():
            continue
        zm = float(np.nanmedian(z))
        s = float(np.nanmean(np.exp(-0.5 * np.clip(np.abs(z) - TAU, 0, None) ** 2)))
        dom = f[0]
        loss = (1 - s) * ref.spec.at[f, "weight"] * DOMAIN_WEIGHTS.get(dom, 0)
        rows.append({"feature": f, "domain": F.DOMAIN_NAMES.get(dom, dom), "z_median": round(zm, 2),
                     "similarity": round(s, 3), "loss": loss,
                     "bot_value": float(np.nanmedian(df[f])), "category": ref.spec.at[f, "category"]})
    rows.sort(key=lambda r: -r["loss"])
    return rows[:n]


def human_value(H: pd.DataFrame, f: str) -> float:
    return float(np.nanmedian(H[f]))
