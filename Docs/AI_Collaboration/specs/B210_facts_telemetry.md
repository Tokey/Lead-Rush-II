# B210 Fact Sheet: Telemetry, Schemas, and Pose Logs

## Directory Layout and Categories
- External `Data/` root: resolved beside the executable (`<project root>/Data/` in Editor, `<exe dir>/Data/` in standalone builds) via `ExperimentPaths.Root` (`Assets/LR2/Runtime/Game/ExperimentPaths.cs:29-39`).
- Log categories (`ExperimentLogCategory`): 3 folders under `Data/Logs/` (`Skirmish`, `Experiments`, `AIvsAI`), plus `Data/Logs/BotRecordings/<name>` for shipped Turing bot trials (`Assets/LR2/Runtime/Game/ExperimentPaths.cs:13,52-57`, `Docs/LOGGING_AND_TELEMETRY.md:54`).
- Session index files: `Data/SessionState.csv` (`nextSessionId,lastUpdatedIso` with peek-first semantics), `SessionInfo_<sessionId>_<runId>.csv` (`key,value` hardware/config/SHA-256 audit), `SessionLog_<sessionId>_<runId>.csv` (21 columns), and optional `Ratings_<sessionId>_<runId>.csv` (8 columns) (`Docs/LOGGING_AND_TELEMETRY.md:39-45`, `Docs/Research/DATA_COLUMNS.md:37`).
- Per-match files inside `match_01_<condition>/`: `Ticks_<matchTag>.csv`, `Events_<matchTag>.csv`, `Flicks_<matchTag>.csv`, `Recoil_<matchTag>.csv`, `Summary_<matchTag>.csv`, `Meta_<matchTag>.json`, `Pose_<matchTag>.lr2p` (B212, `12.12.26.1`+), optional `Targets_<matchTag>.csv`, and optional `LlmCalls_<matchTag>.jsonl` (`Docs/LOGGING_AND_TELEMETRY.md:7,28-36`).

## Recorder Buffers and Flush Behavior
- Pre-allocated RAM capacities: 32,768 tick samples, 4,096 events, 1,024 flicks, 2,048 recoil shots, and 16,384 frame-time samples (`Docs/LOGGING_AND_TELEMETRY.md:50`, `Docs/Research/DATA_COLUMNS.md:5`).
- End-of-match async save: collects value structs at 20 to 60 Hz in RAM without mid-round disk flushes, then serializes CSVs and JSON on `Task.Run` behind a saving overlay; `Application.quitting` waits up to 30 s for an in-flight save, and `LlmCalls_*.jsonl` shares a lock with the background writer (`Assets/LR2/Runtime/World/ExperimentTelemetryRecorder.cs:25-27`, `Docs/LOGGING_AND_TELEMETRY.md:52`).

## Schema Versions and Column Counts
- Current writer version (`ExperimentTelemetryRecorder.cs`): `"schemaVersion": 5` (`Assets/LR2/Runtime/World/ExperimentTelemetryRecorder.cs:1679`, `Docs/LOGGING_AND_TELEMETRY.md:7`).
- Doc discrepancy on `schemaVersion`: `Docs/LOGGING_AND_TELEMETRY.md:7,62` states schema 5 with 71 `Ticks` columns (`Meta_*.json` `schemaVersion: 5`), whereas `Docs/Research/DATA_COLUMNS.md:27,32` still lists 68 `Ticks` columns and `Schema v4` for `Meta_*.json`.
- Validator column counts (`Tools/validate_telemetry_schema.py`): `Ticks` has 51 (v2), 61 (v3), 68 (v4), or 71 (v5) columns; `Events` has 19 columns; `Flicks` has 20 columns; `Recoil` has 20 columns; optional `Targets` has 19 columns; `Summary` has 26 (v2/v3) or 31 (v4/v5) columns (`Tools/validate_telemetry_schema.py:14-60`, `Docs/LOGGING_AND_TELEMETRY.md:62-68`).
- Dec 10 and Dec 11 event additions (schema stays 5): spawn-shield blocks log `SHIELD_BLOCK` instead of zero-damage `HIT`; `SHOT` appends `;end=x;y;z`; `GRENADE_THROW` appends `vel=x;y;z`; blast damage uses `FragGrenade` or `Explosion` with `blast`; `GRENADE_EXPLODE` and `EXPLOSION` log position and radius (`Docs/LOGGING_AND_TELEMETRY.md:52-54`).

## Lossless Pose Log Format (`LR2P`)
- File format (`LR2PoseFormat.cs`): magic `"LR2P"` (`0x5032524C`), version `2` (version 1 used XOR, version 2 uses wrapping 32-bit integer delta + zigzag coding), `FramesPerChunk = 240`, byte-plane shuffle, raw Deflate, and CRC32 per chunk (`Assets/LR2/Runtime/World/LR2PoseFormat.cs:16-33,46-70`).
- Record layout: `HeadWords = 17` (`t`, root pos 3, root rot 4, camera pos 3, camera rot 4, fov, flags) plus 7 words per additional transform and active bitmask words; new table record (`RecTable = 1`) starts when a soldier's hierarchy changes (`Assets/LR2/Runtime/World/LR2PoseFormat.cs:24-26,35-41`).
- Measured size and cost (`Docs/LOGGING_AND_TELEMETRY.md:56`): ~310 transforms per soldier at 60 Hz; a 60 s, 4-soldier match is 15.2 MB in v2 (8.6x smaller than raw float32) vs 18.2 MB in v1; controlled by `LR2Settings.RecordPoses` (default on), `PoseHz` (60), `-lr2NoPoses`, and `-lr2PoseHz N`.
- External reader and check: `Tools/lr2p/lr2p_read.py` decodes and CRC-checks every chunk outside Unity and compares root positions against `Ticks_*.csv` (`Tools/lr2p/lr2p_read.py:1-10`).

## Terms
- `schemaVersion: 5`: Current telemetry format written by `ExperimentTelemetryRecorder.cs` adding 3 spatial ray/clearance tick columns (`crosshair_ray_dist`, `wall_clear_left`, `wall_clear_right`), `operatorName`, and optional `Targets_*.csv`.
- `LR2P`: Lossless binary pose log (`Pose_<matchTag>.lr2p`) storing full soldier transform hierarchies at 60 Hz using zigzag float-bit deltas, byte-plane shuffling, Deflate, and CRC32.
- `UniqueFile`: Output path helper in `ExperimentPaths.cs` that appends `_2`, `_3`, and so on to avoid overwriting existing session files.
- `validate_telemetry_schema.py`: Python validator enforcing schema 2 to 5 column counts, `logCategory`, and `debugHudSettings` metadata.
