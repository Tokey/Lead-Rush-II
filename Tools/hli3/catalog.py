"""Plain-English definition and unit of every HLI v3 feature (used by the reports, the docs and the hub chatbot)."""

from __future__ import annotations

KEYS = {"none": "no movement key", "W": "W only (forward)", "S": "S only (backpedal)", "A": "A only (strafe left)",
        "D": "D only (strafe right)", "WA": "W+A", "WD": "W+D", "SA": "S+A", "SD": "S+D"}
RANGES = {"cqb": "under 8 m", "close": "8-15 m", "mid": "15-30 m", "far": "over 30 m"}

DOC = {
    # A look-around
    "A_w50": ("Median view-turn speed while roaming (no enemy in view, not firing)", "deg/s"),
    "A_w75": ("75th percentile of view-turn speed while roaming", "deg/s"),
    "A_w90": ("90th percentile of view-turn speed while roaming", "deg/s"),
    "A_w99": ("99th percentile of view-turn speed while roaming (fastest pans)", "deg/s"),
    "A_still": ("Share of roaming time with the view almost still (< 5 deg/s)", "share"),
    "A_fast": ("Share of roaming time turning faster than 180 deg/s", "share"),
    "A_yaw_share": ("How much of the roaming view motion is left-right (yaw) instead of up-down", "share"),
    "A_pitch50": ("Median view pitch while roaming (+ = looking down)", "deg"),
    "A_pitch_iqr": ("Spread (IQR) of view pitch while roaming", "deg"),
    "A_pan_rate": ("Pans per minute of roaming (a pan = a turn of >= 15 deg faster than 60 deg/s)", "1/min"),
    "A_pan_amp50": ("Median pan size", "deg"), "A_pan_amp90": ("90th percentile pan size", "deg"),
    "A_pan_pv50": ("Median peak speed of a pan", "deg/s"), "A_pan_pv90": ("90th percentile peak pan speed", "deg/s"),
    "A_pan_dur50": ("Median pan duration", "s"),
    "A_bigturn_rate": ("Turns of 90 deg or more per minute of roaming (checking behind)", "1/min"),
    "A_rev_rate": ("Left/right scan reversals per minute of roaming", "1/min"),
    "A_dwell50": ("Median time the view holds still between movements while roaming", "s"),
    "A_dwell90": ("90th percentile hold-still time while roaming", "s"),
    "A_sprint_w50": ("Median view-turn speed while sprinting (do they look around while running?)", "deg/s"),
    "A_sprint_w90": ("90th percentile view-turn speed while sprinting", "deg/s"),
    "A_sprint_still": ("Share of sprint time with the view almost still", "share"),
    "A_look_move50": ("Median angle between where they look and where they run (roaming, > 1.5 m/s)", "deg"),
    "A_look_move_gt45": ("Share of running time looking more than 45 deg away from the run direction", "share"),
    "A_yaw_cover10": ("Share of the 12 compass sectors looked at in each 10 s of roaming", "share"),
    "A_psd_slope": ("Slope of the view-speed spectrum 0.5-15 Hz while roaming (smoothness signature)", "log-log"),
    "A_hi_band": ("4-12 Hz over 0.5-4 Hz view-speed power while roaming (hand tremor / micro-corrections)", "ratio"),
    # B movement
    "B_spd25": ("25th percentile movement speed (alive)", "m/s"), "B_spd50": ("Median movement speed", "m/s"),
    "B_spd75": ("75th percentile movement speed", "m/s"), "B_spd90": ("90th percentile movement speed", "m/s"),
    "B_spd_mean": ("Mean movement speed", "m/s"), "B_still": ("Share of alive time standing still (< 0.3 m/s)", "share"),
    "B_walk": ("Share of alive time walking/running but not sprinting", "share"),
    "B_sprint": ("Share of alive time sprinting", "share"),
    "B_sprint_roam": ("Share of roaming time sprinting", "share"),
    "B_sprint_rate": ("Sprint starts per minute", "1/min"),
    "B_sprint_dur50": ("Median sprint length", "s"), "B_sprint_dur90": ("90th percentile sprint length", "s"),
    "B_sprint_gap50": ("Median time between sprints", "s"),
    "B_crouch": ("Share of alive time crouched", "share"), "B_crouch_tog": ("Crouches per minute", "1/min"),
    "B_prone": ("Share of alive time prone", "share"), "B_air": ("Share of alive time in the air", "share"),
    "B_jump_rate": ("Jumps per minute", "1/min"), "B_slide_rate": ("Slides per minute", "1/min"),
    "B_strafe_rev": ("Strafe direction changes (A<->D) per minute", "1/min"),
    "B_strafe_rev_combat": ("Strafe direction changes per minute while an enemy is in view", "1/min"),
    "B_strafe_iri_cv": ("Irregularity of the strafe rhythm in combat (CV of time between reversals)", "CV"),
    "B_acc90": ("90th percentile speed change per second (how hard they accelerate/brake)", "m/s^2"),
    "B_stop50": ("Median time to stop from a run (> 4 m/s to < 0.5 m/s)", "s"),
    "B_strafe_share": ("Share of moving time strafing sideways", "share"),
    "B_fwd_share": ("Share of moving time moving forward", "share"),
    "B_back_share": ("Share of moving time moving backward", "share"),
    "B_dist_pm": ("Distance travelled per minute alive", "m/min"),
    "B_path_str3": ("Straightness of 3 s path pieces (1 = dead straight)", "ratio"),
    "B_ads_move": ("Share of aim-down-sight time spent moving", "share"), "B_ads": ("Share of alive time aiming down sights", "share"),
    # C positioning
    "C_cover_near": ("Share of alive time within 2.5 m of cover", "share"), "C_cover50": ("Median distance to cover", "m"),
    "C_wall50": ("Median distance to the nearest side wall", "m"), "C_wall_near": ("Share of time hugging a wall (< 1 m)", "share"),
    "C_ray50": ("Median crosshair sightline length while roaming (how far they look)", "m"),
    "C_ray90": ("90th percentile crosshair sightline while roaming", "m"),
    "C_ray_short": ("Share of roaming time with the crosshair on something closer than 3 m", "share"),
    "C_height50": ("Median standing height (vertical play)", "m"), "C_height90": ("90th percentile standing height", "m"),
    "C_high_share": ("Share of time standing higher than 1.5 m", "share"),
    "C_rgyr50": ("Median area covered per life (radius of gyration)", "m"),
    "C_spawn_contact50": ("Median time from spawn to first enemy in view", "s"),
    "C_life50": ("Median life length", "s"), "C_cell_entropy": ("Spread of time over 4 m map cells (entropy)", "nats"),
    "C_cells_pm": ("New 4 m map cells visited per minute", "1/min"),
    "C_camp": ("Share of time within 3 m of where they were 10 s earlier (holding a spot)", "share"),
    # D flicks
    "D_rate_combat": ("Flicks per minute with an enemy in view", "1/min"), "D_rate_all": ("Flicks per minute alive", "1/min"),
    "D_dur50": ("Median flick duration", "s"), "D_dur90": ("90th percentile flick duration", "s"),
    "D_amp50": ("Median flick size", "deg"), "D_amp90": ("90th percentile flick size", "deg"),
    "D_pv50": ("Median flick peak speed", "deg/s"), "D_pv90": ("90th percentile flick peak speed", "deg/s"),
    "D_ms_slope": ("Main sequence: how peak speed grows with flick size (log-log slope)", "slope"),
    "D_ms_icpt": ("Main sequence intercept", "log10 deg/s"),
    "D_dur_slope": ("How flick duration grows with size (s per bit)", "s/bit"),
    "D_fitts_b": ("Fitts' law slope for combat flicks (target size from distance)", "s/bit"),
    "D_fitts_a": ("Fitts' law intercept", "s"),
    "D_ttp_mean": ("Where in the flick the peak speed comes (0 = start, 1 = end)", "fraction"),
    "D_ttp_sd": ("Spread of the time-to-peak", "fraction"),
    "D_str50": ("Flick path straightness (1 = straight line)", "ratio"),
    "D_over_rate": ("Share of combat flicks that pass the target and come back (overshoot)", "share"),
    "D_over50": ("Median overshoot size", "deg"), "D_ferr50": ("Median aim error right after a combat flick", "deg"),
    "D_subs_mean": ("Small corrective movements in the 0.3 s after a flick", "count"),
    # E tracking
    "E_err25": ("25th percentile aim error to the enemy chest while tracking", "deg"),
    "E_err50": ("Median aim error while tracking", "deg"), "E_err75": ("75th percentile aim error", "deg"),
    "E_err90": ("90th percentile aim error", "deg"),
    "E_bias_yaw": ("Median left/right aim offset (+ = right of chest)", "deg"),
    "E_bias_pitch": ("Median up/down aim offset (+ = above chest)", "deg"),
    "E_sd_yaw": ("Spread of left/right aim error", "deg"), "E_sd_pitch": ("Spread of up/down aim error", "deg"),
    "E_still": ("Share of tracking time with the view nearly still (< 3 deg/s)", "share"),
    "E_w50": ("Median view speed while tracking", "deg/s"), "E_w90": ("90th percentile view speed while tracking", "deg/s"),
    "E_on2": ("Share of tracking time within 2 deg of the chest", "share"),
    "E_on5": ("Share of tracking time within 5 deg of the chest", "share"),
    "E_track_gain": ("How much of a moving target's angular speed the view follows", "gain"),
    "E_track_lag": ("Delay of the view behind a moving target", "s"),
    "E_jerk90": ("90th percentile change of view speed while tracking", "deg/s^2"),
    "E_tremor": ("4-12 Hz over 0.5-4 Hz view-speed power while tracking (tremor)", "ratio"),
    "E_err_dist_slope": ("How aim error changes with distance (log-log slope)", "slope"),
    "E_acq_err50": ("Median crosshair distance from the enemy when it first appears (crosshair placement)", "deg"),
    "E_acq_err90": ("90th percentile crosshair distance at first sight", "deg"),
    "E_acq_pitch50": ("Median up/down crosshair offset at first sight", "deg"),
    # F timing
    "F_rt25": ("25th percentile time from enemy in view to the first shot at it", "s"),
    "F_rt50": ("Median first-shot reaction time", "s"), "F_rt75": ("75th percentile first-shot reaction time", "s"),
    "F_rt_sub140": ("Share of first shots under 140 ms after the enemy appears (pre-aimed or anticipated)", "share"),
    "F_rt_tail": ("Slow-tail ratio of reaction time (p90 / median)", "ratio"),
    "F_ads_lead50": ("Median time from enemy in view to aiming down sights", "s"),
    "F_ads_lead_share": ("Share of enemy sightings followed by aiming down sights within 1.5 s", "share"),
    "F_ads_at_first_shot": ("Share of first shots fired while aiming down sights", "share"),
    "F_hit_turn50": ("Median time to turn toward an attacker who hit from > 45 deg off the view", "s"),
    "F_hit_turn_share": ("Share of such hits after which they turn to the attacker within 2 s", "share"),
    "F_switch50": ("Median time from a kill to the first shot at the next enemy", "s"),
    "F_reload_delay50": ("Median time from the last shot to starting a reload", "s"),
    "F_los_shot50": ("Median time from an enemy coming into view to any shot", "s"),
    # G recoil
    "G_gain": ("Recoil compensation: mouse pull-down divided by the gun's upward kick (shots 2+)", "ratio"),
    "G_gain_sd": ("Burst-to-burst spread of the compensation ratio", "ratio"),
    "G_drift_slope": ("How fast the aim drifts up per shot in a spray (shots 2-12)", "deg/shot"),
    "G_comp_onset": ("Pull-down in shots 2-3 relative to shots 6-10 (how late compensation starts)", "ratio"),
    "G_weave_sd": ("Spread of sideways aim correction during sprays", "deg"),
    "G_hit_1": ("Hit rate of the first shot of a burst", "share"), "G_hit_2_4": ("Hit rate of shots 2-4", "share"),
    "G_hit_5_9": ("Hit rate of shots 5-9", "share"), "G_hit_10p": ("Hit rate of shot 10 and later", "share"),
    "G_err_growth": ("Aim error growth per shot in a spray", "deg/shot"),
    # H fire discipline
    "H_shots_pm": ("Shots per minute alive", "1/min"), "H_fire_duty": ("Share of alive time with the trigger held", "share"),
    "H_b1": ("Share of bursts that are single taps", "share"), "H_b2_3": ("Share of 2-3 round bursts", "share"),
    "H_b4_7": ("Share of 4-7 round bursts", "share"), "H_b8_15": ("Share of 8-15 round sprays", "share"),
    "H_b16p": ("Share of 16+ round sprays", "share"), "H_blen_mean": ("Mean burst length", "shots"),
    "H_blen50": ("Median burst length", "shots"), "H_blen_cv": ("Variation of burst length", "CV"),
    "H_blen_far": ("Mean burst length when the enemy is over 25 m away", "shots"),
    "H_blen_close": ("Mean burst length when the enemy is under 10 m away", "shots"),
    "H_offtarget": ("Share of shots fired more than 20 deg off any enemy (pre-fire, spam, suppression)", "share"),
    "H_move_fire": ("Share of shots fired while moving faster than 1 m/s", "share"),
    "H_first_spd50": ("Median speed at the first shot of a burst (counter-strafe / stop-to-shoot)", "m/s"),
    "H_ads_shots": ("Share of shots fired aiming down sights", "share"),
    "H_hip_close": ("Share of shots under 8 m fired from the hip", "share"),
    "H_crouch_fire": ("Share of shots fired crouched", "share"),
    "H_isi_cv": ("Irregularity of the time between shots inside a burst (CV; 0 = machine-perfect)", "CV"),
    "H_gap50": ("Median pause between bursts (pauses under 3 s)", "s"),
    # I engagements
    "I_rate": ("Engagements per minute (enemy in view, gaps < 1 s merged)", "1/min"),
    "I_dur50": ("Median engagement length", "s"), "I_dur90": ("90th percentile engagement length", "s"),
    "I_kill_share": ("Share of engagements with a kill", "share"), "I_death_share": ("Share of engagements ending in their death", "share"),
    "I_first_share": ("Share of engagements where they fire first", "share"),
    "I_win_first": ("Share of engagements won (kill) when they fired first", "share"),
    "I_dmg_ep": ("Median damage dealt per engagement", "hp"),
    "I_approach50": ("Median closing speed toward the enemy during an engagement (- = pushing)", "m/s"),
    "I_retreat_low": ("Share of low-health engagements they leave alive without a kill (disengage)", "share"),
    "I_expo": ("Share of alive time some enemy has line of sight to them (exposure)", "share"),
    "I_peek_rate": ("Enemy-in-view onsets per minute (peeks / contacts)", "1/min"),
    "I_peek50": ("Median length of one continuous view of an enemy", "s"),
    "I_multi": ("Share of combat time with 2 or more enemies in view", "share"),
    "I_ttk50": ("Median time from their first hit on an enemy to the kill", "s"),
    "I_ttd50": ("Median time from the first damage they take to their death", "s"),
    # K tactics
    "K_reload_left50": ("Median rounds left in the magazine when reloading", "rounds"),
    "K_reload_ratio50": ("Median magazine fraction left when reloading", "share"),
    "K_reload_tac": ("Share of reloads with 30%+ of the magazine left (tactical reloads)", "share"),
    "K_reload_combat": ("Share of reloads started with an enemy in view", "share"),
    "K_reload_rate": ("Reloads per minute", "1/min"), "K_reload_cancel": ("Share of reloads cancelled", "share"),
    "K_nade_rate": ("Grenades thrown per minute", "1/min"), "K_nade_blind": ("Share of grenades thrown with no enemy in view", "share"),
    "K_nade_dist50": ("Median enemy distance at a grenade throw", "m"), "K_nade_dmg_per": ("Grenade damage per throw", "hp"),
    "K_switch_rate": ("Weapon switches per minute", "1/min"), "K_lean_duty": ("Share of alive time leaning", "share"),
    "K_death_back": ("Share of deaths where the killing hit came from behind (> 90 deg)", "share"),
    "K_death_reload": ("Share of deaths while reloading", "share"), "K_death_sprint": ("Share of deaths while sprinting", "share"),
    "K_death_ads": ("Share of deaths while aiming down sights", "share"), "K_kills_per_life": ("Mean kills per life", "kills"),
    # L outcomes
    "L_kd": ("Kills per death", "ratio"), "L_kpm": ("Kills per minute alive", "1/min"), "L_dpm": ("Deaths per minute alive", "1/min"),
    "L_acc": ("Hits per shot", "share"), "L_hs": ("Share of hits that are headshots", "share"),
    "L_dmg_pm": ("Damage dealt per minute alive", "hp/min"), "L_taken_pm": ("Damage taken per minute alive", "hp/min"),
    # M rhythm
    "M_trans_ent": ("Unpredictability of the next 0.25 s action (entropy rate of the action sequence)", "bits"),
    "M_stay": ("Chance the action stays the same from one 0.25 s step to the next", "share"),
    "M_sprint_fire": ("Chance a sprint step is followed directly by firing", "share"),
    "M_fire_reload": ("Chance a firing step is followed directly by reloading", "share"),
    "M_still_move": ("Chance a standing step is followed by moving", "share"),
    "M_sprint_ads": ("Chance a sprint step is followed by aiming down sights", "share"),
    "M_burst_shots": ("Burstiness of shot timing (-1 regular, 0 random, +1 clustered)", "B"),
    "M_burst_pans": ("Burstiness of pan timing", "B"), "M_burst_ads": ("Burstiness of aim-down-sight timing", "B"),
    "M_ac_peak": ("Strongest repeat (autocorrelation 0.25-3 s) in roaming view speed (robotic periodicity)", "r"),
    # X hi-res
    "X_dur50": ("Median flick duration from the in-game flick detector (>= 100 Hz data)", "s"),
    "X_pv50": ("Median flick peak speed from the in-game detector", "deg/s"),
    "X_ttp_mean": ("Mean time-to-peak from the in-game detector", "fraction"),
    "X_str50": ("Median flick straightness from the in-game detector", "ratio"),
    "X_over50": ("Median overshoot from the in-game detector", "deg"),
    "X_ferr50": ("Median final error from the in-game detector", "deg"),
}
for k, v in KEYS.items():
    DOC[f"B_key_{k}"] = (f"Share of alive time pressing {v}", "share")
for k, v in RANGES.items():
    DOC[f"J_share_{k}"] = (f"Share of shots at enemies {v}", "share")
    DOC[f"J_ads_{k}"] = (f"Share of shots aimed down sights at {v}", "share")
    DOC[f"J_spd_{k}"] = (f"Median own speed when shooting at {v}", "m/s")
    DOC[f"J_acc_{k}"] = (f"Hits per shot at {v}", "share")
    DOC[f"J_tap_{k}"] = (f"Share of trigger presses at {v} that are taps (held under 0.25 s)", "share")
    DOC[f"J_aimv_{k}"] = (f"Crosshair height vs the chest at a burst's first shot, enemies {v} (+ = above)", "deg")
DOC["H_release50"] = ("HLI v3.1: median time the trigger stays down after the magazine runs out", "s")
DOC["B_strafe_norest"] = ("HLI v3.1: share of left/right strafe changes with no frame at rest", "share")
DOC["A_hand_still"] = ("HLI v3.1: share of 50 ms windows with no look input, nobody in view and not firing", "share")
DOC["H_tap_share"] = ("Share of trigger presses that are taps (held under 0.25 s)", "share")
DOC["H_tap_hold50"] = ("Median hold of a tap (press under 0.25 s)", "s")
DOC["H_spray_hold50"] = ("Median hold of a spray (press of 0.25 s or more)", "s")
DOC["H_tap_gap50"] = ("Median time from releasing a tap to the next press (gaps under 1.5 s)", "s")
DOC["H_spray_gap50"] = ("Median time from releasing a spray to the next press (gaps under 1.5 s)", "s")
DOC["J_shot_dist50"] = ("Median distance of the enemy they shoot at", "m")
DOC["J_shot_dist90"] = ("90th percentile distance of the enemy they shoot at", "m")
DOC["J_eng_dist50"] = ("Median enemy distance when an engagement starts", "m")


def describe(f: str) -> tuple[str, str]:
    return DOC.get(f, (f, ""))
