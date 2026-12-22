# Logging and telemetry

This page describes the telemetry layout and schemas written by the current logger and enforced by [`validate_telemetry_schema.py`](../Tools/validate_telemetry_schema.py).

## Status and compatibility

The current `ExperimentTelemetryRecorder` writes `schemaVersion: 6` (since Dec 21): 91 `Ticks` columns (schema 5's 71 plus 20 gunplay, recoil-split, sight-offset, and overlay fields), 30 `Recoil` columns (schema 5's 20 plus 10 attribution and context fields), 31 `Summary` columns, an optional `Targets_*.csv` for Aim Lab and seeker drones, `operatorName`, `buildVersion`, `unityVersion`, `ticksFile`, `poseFile`, `graphics`, and `gunplayFlags` in `Meta`. Schema 5 wrote 71 `Ticks` columns and 20 `Recoil` columns; schema 4 wrote 68 `Ticks` columns and 31 `Summary` columns. Archived sessions in `Data/Logs/` also include schema 2, 3, 4, and 5 logs. New output is categorized beneath `Data/Logs/Skirmish/`, `Data/Logs/Experiments/`, or `Data/Logs/AIvsAI/`; match metadata records the category and a `debugHudSettings` object. These facts are visible in [`ExperimentTelemetryRecorder.cs`](../Assets/LR2/Runtime/World/ExperimentTelemetryRecorder.cs), [`ExperimentPaths.cs`](../Assets/LR2/Runtime/Game/ExperimentPaths.cs), and [`ExperimentSession.cs`](../Assets/LR2/Runtime/Game/ExperimentSession.cs).

The validator accepts schema 2 to 6 archives, applying each version's exact column counts and requiring `logCategory` and an object-valued `debugHudSettings` for schemas 4 to 6, plus `buildVersion`, `unityVersion`, `graphics`, and `gunplayFlags` for schema 6. Passing `--check-poses` also verifies LR2P magic bytes and header JSON on every `Pose_*.lr2p` file present.

The live verification on `2026-12-02` followed `D157` (moving `LR2Settings` / `PlayerPrefs`, `tr.combatant.stats`, and `LLMCommander` snapshot reads onto the main thread before `Task.Run` in `ExperimentTelemetryRecorder`, plus saving `SkirmishSetup` before scene load in `MainMenuController.StartSkirmishMatch`). All three live match folders (`Skirmish`, `Experiments`, `AIvsAI`) were generated in Unity via `LR2VerificationAndMediaSuite` and verified with `python Tools/validate_telemetry_schema.py --all` (`PASS: 3 match folder(s) validated; schema version(s): 4`).

## Intended `Data/Logs/` layout

```text
Data/
├── SessionState.csv
└── Logs/
    ├── Skirmish/
    │   └── adhoc_<timestamp>_<runId>/
    ├── Experiments/
    │   └── <sessionId>_<runId>/
    └── AIvsAI/
        └── adhoc_<timestamp>_<runId>/
            ├── SessionInfo_<sessionId>_<runId>.csv
            ├── SessionLog_<sessionId>_<runId>.csv
            ├── Ratings_<sessionId>_<runId>.csv       # optional
            └── match_01_<condition>/
                ├── Ticks_<matchTag>.csv
                ├── Events_<matchTag>.csv
                ├── Flicks_<matchTag>.csv
                ├── Recoil_<matchTag>.csv
                ├── Summary_<matchTag>.csv
                ├── Meta_<matchTag>.json
                ├── Pose_<matchTag>.lr2p                # full-body poses, lossless (B212, 12.12.26.1 on)
                └── LlmCalls_<matchTag>.jsonl           # when LLM calls are recorded
```

`SessionState.csv` is the global session-ID counter (`nextSessionId,lastUpdatedIso`). Each run folder has a unique run ID, and match files use unique output names to avoid truncating prior files. `SessionInfo` is a `key,value` hardware, OS, display, input, settings, and configuration-hash audit. `SessionLog` appends one match row (21 columns); `Ratings` is optional and contains blind human ratings (8 columns).

The session-level table headers are:

- `SessionInfo_*.csv` has the header `key,value`; keys are namespaced as `session.*`, `app.*`, `system.*`, `display.*`, `quality.*`, `input.*`, `lr2.*`, and (when an experiment config is present) `config.*`.
- `SessionLog_*.csv` (21) has the header `session_id,run_id,match_index,condition_tag,label,map,mode,blind_mode,duration_s,alpha_score,bravo_score,human_kills,human_deaths,human_acc_pct,human_hs_pct,frame_count,avg_frame_ms,p95_frame_ms,p99_frame_ms,slow_frames_33ms,written_iso`.
- `Ratings_*.csv` (8) has the header `session_id,run_id,queue_idx,match_idx,label,condition,rating_0_100,note`.
- `LlmCalls_*.jsonl` holds one JSON object per non-empty line and is written beside the match telemetry when LLM calls occur. API keys are not included.

## Collection and flush behavior

The recorder's stated design is to collect preallocated value-struct samples in memory, not synchronously flush each tick to disk. The starting capacities are 65,536 tick samples, 4,096 events, 1,024 flicks, 2,048 recoil shots, 32,768 target samples, and 32,768 frame-time samples. Raw look and recoil deltas are accumulated between samples. At match end, snapshots are serialized on `Task.Run` while the user sees the saving overlay. The relevant code is the recorder's `BeginSave`, `WriteTicksCsv`, and summary/meta writer in [`ExperimentTelemetryRecorder.cs`](../Assets/LR2/Runtime/World/ExperimentTelemetryRecorder.cs).

The Dec 10 changes are as follows. A match that is quit before it ends is still not written: the recorder does no file I/O mid-round, and quitting an experiment tells the participant the match was not recorded. Three things changed: closing the game while the end-of-match save is still writing now waits up to 30 s for the writer (`Application.quitting`), so the CSVs are no longer cut off; the `LlmCalls_*.jsonl` append and the background writer now share one lock; and a shot absorbed by a spawn shield is logged as a `SHIELD_BLOCK` event instead of a zero-damage `HIT` (see [`DATA_COLUMNS.md`](Research/DATA_COLUMNS.md)).

The Dec 11 changes apply from build `12.11.26.5` on (schema stays 5, the Replay Studio uses them to recreate a match). `SHOT` rows add `;end=x;y;z` to the extra field (where the shot ended). Blast damage is a `HIT` with weapon `FragGrenade` (a blast within 6 s of the soldier's own throw) or `Explosion` (barrels, drones) and extra `blast`; it used to carry the thrower's gun name. New events `GRENADE_EXPLODE` (a frag going off) and `EXPLOSION` (other blasts) carry position and radius. `GRENADE_THROW` adds the throw velocity (`vel=x;y;z`). Bench matches of `TOKEY FIT` bots are kept as `Data/Logs/BotRecordings/<name>` (for example `TOKEYFIT_v3i21`) and shipped with the build; the Turing study replays them as bot trials. Details are in [`TURING_REPLAY_STUDIO.md`](Research/TURING_REPLAY_STUDIO.md#can-a-log-recreate-a-match).

The Dec 12 changes apply from build `12.12.26.1` on (CSV schema stays 5). With telemetry on, every match also writes `Pose_<matchTag>.lr2p`: every soldier's full transform tree (~310 transforms: root, eye camera and FOV, every bone, gun and attachment, active bits) at 60 samples a second, lossless (float32 bits, integer delta, byte-plane shuffle, Deflate, CRC32 per 4 s chunk). It is named after the Ticks file actually written (`Ticks_X_2.csv` gives `Pose_X_2.lr2p`), and its header names that Ticks file. A 60 s, 4-soldier match was 18.2 MB in format v1 and 15.2 MB in v2 (8.6x smaller than the raw floats). Recording had no measurable frame cost. The switches are `LR2Settings.RecordPoses` (`v12.RecordPoses`, default on), `PoseHz` (`v12.PoseHz`, 60, 0 = every frame), `-lr2NoPoses`, `-lr2PoseHz N`. HLI benches pass `-lr2NoPoses`. Format, playback and checks are described in [`TURING_REPLAY_STUDIO.md`](Research/TURING_REPLAY_STUDIO.md#pose-log-replays-show-what-was-drawn-b212-build-1212261-on).

The Dec 21 changes upgrade telemetry to `schemaVersion: 6` so new gunplay and HLI datasets can be collected without missing signals or cross-term contamination:

- Pause guard in both `ExperimentTelemetryRecorder` and `PoseRecorder` skips sampling when `Time.timeScale <= 0` or `Time.deltaTime <= 0`, preventing duplicate timestamps during pauses.
- Separated recoil, view kick, and flinch deltas in `SoldierController` (`LastPatternRecoilDelta`, `LastViewKickDelta`, `LastFlinchDelta`); `LastRecoilKickDelta` now excludes flinch while applying all three unchanged to the view.
- Post-shot `Recoil_*.csv` windowing with once-per-frame `AccumulateFrameLook` (called before flushing in `OnShotFired`) and an RPM-bounded `recoilFlushWindow` (`0.13 s` semi, `clamp(60 / rpm * 1.15, 0.09, 0.13) s` automatic). Every shot including `shot_idx = 1` and trailing burst-end shots is captured without automatic downward recovery bleed, and `BeginSave()` flushes pending windows cleanly.
- Voluntary `Flicks_*.csv` segmentation driven by `rawVelYaw` and `rawVelPitch` rather than post-recoil angular velocity.
- Drawn-sight aim error (`sc.AimDirection`), active camera `fieldOfView` for `target_in_fov`, LOS cap raised from `85 m` to `260 m`, dead-actor zeroing for aim/cover/sight-offset probes, and explosion hits excluded from bullet hit/headshot accuracy counters.
- New event types: `GRENADE_RECHARGE`, `AMMO_RESUPPLY`, `OPTIC_SWITCH`, `SUPPRESSOR_TOGGLE`, `FIRE_MODE_SWITCH`, `ORDER_CALLED`, `WALL_HOLE`, and `WALL_COLLAPSE` (`RELOAD_START` and `RELOAD_END` `extra` remain strictly numeric).
- Single synchronized `matchTag` across `Ticks`, `Events`, `Flicks`, `Recoil`, `Summary`, `Meta`, `Targets`, `Pose`, and `LlmCalls`.
- Rich `Meta_*.json` adds `buildVersion`, `unityVersion`, `ticksFile`, `poseFile`, `graphics`, and `gunplayFlags`, all captured on the main thread before `Task.Run`. `SessionInfo_*.csv` gains 17 additional `lr2.*` settings rows.
- `PoseRecorder` filters transient FX children (`[LR2_*`, `Barrel Heat Glow`, `B329 rebar`, `HeldGrenadeVisual`, `Lens Glass`) and compares filtered transform lists before starting a new segment table, preventing B269 droplet hierarchy churn. `LR2PoseFormat` initializes its CRC table eagerly for thread safety across background chunk encodes.

## Match schemas

| File | Schema 2 / 3 archives | Schema 4 | Schema 5 (Dec 7+) | Schema 6 current writer (Dec 21+) |
|---|---:|---:|---:|---:|
| `Ticks_*.csv` | Schema 2: 51 cols; schema 3: 61 cols | 68 cols; append `optic,virtual_keymask,bot_planned_action,llm_mode,llm_last_rtt_s,kills,deaths` | 71 cols; append `crosshair_ray_dist,wall_clear_left,wall_clear_right` | 91 cols; append `recoil_pat_dx,recoil_pat_dy,view_kick_dx,view_kick_dy,flinch_dx,flinch_dy,body_view_pitch,body_view_yaw,sight_off_yaw_deg,sight_off_pitch_deg,ads_eased,is_point_aiming,spread_deg,fov_deg,mag_cap,is_suppressed,fire_mode,reload_kind,grenades_left,ui_overlay_mask` |
| `Events_*.csv` | 19 cols | 19 cols | 19 cols; `GRENADE_THROW`, `DRONE_SPAWN`, `SHIELD_BLOCK`, `GRENADE_EXPLODE`, `EXPLOSION` | 19 cols; plus `GRENADE_RECHARGE`, `AMMO_RESUPPLY`, `OPTIC_SWITCH`, `SUPPRESSOR_TOGGLE`, `FIRE_MODE_SWITCH`, `ORDER_CALLED`, `WALL_HOLE`, `WALL_COLLAPSE` |
| `Flicks_*.csv` | 20 cols | 20 cols | 20 cols | 20 cols (voluntary raw look velocity) |
| `Recoil_*.csv` | 20 cols | 20 cols | 20 cols | 30 cols; append `match_time,dist_m,dt_since_prev_shot,is_suppressed,fire_mode,optic,recoil_pat_pitch,view_kick_pitch,flinch_pitch,sight_off_pitch_deg` |
| `Targets_*.csv` | none | none | optional, 19 cols | optional, 19 cols |
| `Summary_*.csv` | 26 cols | 31 cols | 31 cols | 31 cols |
| `Meta_*.json` | Schema 2 or 3 | `schemaVersion: 4`, `logCategory`, `debugHudSettings` | `schemaVersion: 5`, `operatorName`, `targetTicks` | `schemaVersion: 6`, `buildVersion`, `unityVersion`, `ticksFile`, `poseFile`, `graphics`, `gunplayFlags` |

The first 61 tick and 26 summary fields are documented in [`DATA_COLUMNS.md`](Research/DATA_COLUMNS.md), including the exact units and meaning of each base column. `Events`, `Flicks`, `Recoil`, and the session-level CSV headers are checked against the recorder's emitted headers by the validator.

[`analyze_experiment_session.py`](../Tools/analyze_experiment_session.py) discovers match folders recursively so it can process category/session nesting as well as archived layouts.

## Units and sign conventions

| Fields | Unit | Convention |
|---|---|---|
| `match_time`, event times, durations, `*_age_s`, `*_rtt_s` | seconds | Elapsed time; `incoming_hit_age_s = -1` means no hit has been recorded. |
| `pos_*`, `*_dist*`, `near_cover_dist`, `speed`, `vel_*` | metres, metres/second | World-space positions and velocity. |
| `yaw`, `pitch`, look/recoil deltas, aim errors, angular velocity, flick angles | degrees (angular velocity is deg/s) | View `+pitch` points down. `err_pitch_deg > 0` means the crosshair is above the target; target-relative error is not the same as view pitch. |
| `raw_look_dx`, `raw_look_dy` | degrees | Positive `dx` turns right; **positive `raw_look_dy` is a downward look step**. |
| `recoil_dx`, `recoil_dy` | degrees | `recoil_dy < 0` is upward weapon climb; the compensating climb magnitude is `-recoil_dy`. |
| `recoil_kick_pitch`, `raw_pulldown_pitch`, `net_pitch_drift`, `yaw_weave` | degrees | Positive raw pull-down is voluntary downward compensation; compare with the signed upward recoil kick. |
| `hp`, `armor`, `damage*` | points | Health, armor, or damage points as recorded. |
| `acc_pct`, `hs_pct`, duty ratios, `aim_blend`, `rating_0_100` | percent or fraction as named | `*_pct` fields are 0–100; duty ratios and `aim_blend` are 0–1. |
| `kills`, `deaths`, `reloads`, `llm_orders_received`, `virtual_keymask` | counts / bit mask | Event counts are non-negative integers; `virtual_keymask` encodes virtual-input key state. |
| `optic`, `bot_planned_action`, `llm_mode`, `log_category` | categorical text | Identifiers/status values, not numeric measurements. `log_category` is `Skirmish`, `Experiments`, or `AIvsAI`. |

## Validation

The validator runs from the repository root:

```powershell
# One session (schema 2 to 5)
python Tools/validate_telemetry_schema.py Data/Logs/2_bqnq

# All three intended categories
python Tools/validate_telemetry_schema.py --all

# A different deployment's log root
python Tools/validate_telemetry_schema.py --all --logs-root "E:\Lead Rush II\Data\Logs"
```

A pose log is checked with the reader below (it decodes every chunk outside Unity; with `--ticks` it compares the root position with the Ticks CSV):

```powershell
python -I Tools/lr2p/lr2p_read.py Data/Logs/<...>/Pose_<matchTag>.lr2p --ticks Data/Logs/<...>/Ticks_<matchTag>.csv
```

The validator checks required match files, exact header order and widths, row widths, metadata version and row counts, schema-4 and schema-5 metadata fields, session-level CSV headers, and JSONL record validity. Missing category directories are reported as errors rather than silently treated as successfully checked.
