# Lead Rush II: Data Layout and Column Reference (telemetry schema 7)

This document lists every file that a match leaves on disk and every column in it, with its unit, its sign, and the cases in which it is empty. It describes telemetry schema 7 (`"schemaVersion": 7` in `Meta_*.json`), which is in the code since 2026-12-21. Archives of the schemas 2 to 6 remain in use, so Section 13 states what they hold instead. [`LOGGING_AND_TELEMETRY.md`](../LOGGING_AND_TELEMETRY.md) describes how the recorder works and how a match is recorded, checked, and replayed.

Three rules hold for every analysis:

1. A tool reads a match through `load_match()` in `Tools/telemetry_schema.py` and not straight from the CSV files. Schema 6 changed the meaning of several schema 5 columns without new names. The loader returns every schema with the meaning given here.
2. An empty field means that the value is not known or does not apply. A 0 is a value, except where a table says that 0 stands for "no target" or "none".
3. `py -3 Tools/validate_telemetry_schema.py <folder>` checks the headers, the row counts, and the links between the files of a match before the match is used.

```python
import sys; sys.path.insert(0, "Tools")
import telemetry_schema as TS

match = TS.load_match(match_dir)       # the folder that holds Meta_*.json
ticks, events, flicks, recoil, summary = (match[k] for k in TS.KINDS)
keys = TS.load_keys(match_dir)         # also load_input, load_mouse; None without a local player
```

The sources of this document are the recorder (`Assets/LR2/Runtime/World/ExperimentTelemetryRecorder.cs`, `.Input.cs`, and `.Save.cs`, `TelemetryMeta.cs`, `TelemetryStore.cs`, `PoseRecorder.cs`), the paths (`Assets/LR2/Runtime/Game/ExperimentPaths.cs`), and the headers of every schema version in `Tools/telemetry_schema.py`. Where this document and the code differ, the code is right.

| Section | Content |
|---|---|
| 1 | Folders, file names, which file exists when |
| 2 | Conventions: format, clocks, ids, signs |
| 3 | `Ticks` (120 columns) and the bit tables |
| 4 | `Events` (21 columns) and every event type |
| 5, 6, 7 | `Flicks` (21), `Recoil` (62), `Targets` (19) |
| 8 | `Input` (29), `Keys` (10), `Mouse` (5) |
| 9, 10 | `Summary` (31), `Meta` |
| 11, 12 | `Pose` and `LlmCalls`, session files |
| 13 | Schemas 2 to 7: what changed and what the loader repairs |
| 14 | Command-line switches |

---

## 1. Folders and files

### 1.1 Folder tree

`Data/` lies beside `Lead Rush II.exe`. In the Unity editor it lies in the project root. Git ignores `Data/Logs/` and `Data/SessionState.csv`.

```text
Data/
├── SessionState.csv                                  number of the next experiment session
├── Presets/
│   ├── <name>.json                                   presets of the Experiments tab
│   └── TuringTest_<name>.json                        presets of the Turing Test tab
├── Profiles/
│   └── human_behavior_fit.json                       fitted behaviour of the HumanFitted bots
└── Logs/
    ├── Skirmish/
    │   └── adhoc_<yyyyMMdd_HHmmss>_<operator>_<runId>/
    │       ├── SessionInfo_0_<operator>_<runId>.csv
    │       ├── SessionLog_0_<operator>_<runId>.csv
    │       └── match_01_adhoc/                       the files of the match (Section 1.3)
    ├── AIvsAI/                                       same layout as Skirmish
    ├── Experiments/
    │   └── <sessionId>_<operator>_<runId>/
    │       ├── SessionInfo_<sessionId>_<operator>_<runId>.csv
    │       ├── SessionLog_<sessionId>_<operator>_<runId>.csv
    │       ├── Ratings_<sessionId>_<operator>_<runId>.csv      only when a rating was given
    │       ├── match_01_<condition_tag>/
    │       └── match_02_<condition_tag>/
    └── TuringTests/
        └── <sessionId>_Turing_<runId>/
            ├── TuringRatings_<sessionId>_<runId>.csv
            └── TuringSummary_<sessionId>_<runId>.json
```

### 1.2 Names

| Part of a name | Meaning |
|---|---|
| `<operator>` | Player name from the settings, reduced to letters, digits, `-`, and `_`, at most 24 characters; `Operator` when nothing remains |
| `<sessionId>` | Number of the experiment session, from `SessionState.csv`; 0 outside Experiments |
| `<runId>` | Four characters drawn for each session from an alphabet without `0`, `O`, `I`, and `l`; `cli` in a command-line run |
| `<condition_tag>` | In Experiments `player_h<n>_d<n>_l<n>_f<n>` or `aivsai_h<n>_d<n>_l<n>_f<n>`: the count of bots of the archetypes HumanLike (`h`), DumbRobotic (`d`), LlmEnhanced (`l`), and HumanFitted (`f`). Outside Experiments `skirmish`, `aivsai`, `aimlab`, or `quickplay` |
| `<tag>` | Shared by all files of one match: `<sessionId>_<operator>_<runId>_mNN` in Experiments, `0_<operator>_<runId>_m01` in Skirmish and AI vs AI, `cli_<operator>_mNN` in a command-line run |

A log is never written over an older one. When the folder already holds a Ticks file with the same tag, all files of the new match get the tag with `_2`, `_3`, and so on. `Meta.ticksFile` names the Ticks file that belongs to a Meta file.

### 1.3 Files of one match

| File | One row per | Columns | When it exists |
|---|---|---:|---|
| `Ticks_<tag>.csv` | soldier and sample | 120 | always |
| `Events_<tag>.csv` | event | 21 | always |
| `Flicks_<tag>.csv` | fast turn of the view | 21 | always |
| `Recoil_<tag>.csv` | shot | 62 | always |
| `Summary_<tag>.csv` | soldier | 31 | always |
| `Meta_<tag>.json` | (one JSON object) | | always; written last |
| `Targets_<tag>.csv` | living drone and sample | 19 | only when a drone was in the match (Aim Lab, seeker drones) |
| `Input_<tag>.csv` | rendered frame | 29 | **only with a local player** |
| `Keys_<tag>.csv` | press or release | 10 | **only with a local player** |
| `Mouse_<tag>.csv` | report of the mouse | 5 | **only with a local player** |
| `Pose_<tag>.lr2p` | (binary) | | unless the pose log is off |
| `LlmCalls_<tag>.jsonl` | call of a language model | | only when a language model was called |

A local player is a soldier that the person at the PC controls. A spectated AI vs AI match has none, so it has no Input, Keys, and Mouse file. A player who does nothing still counts: Input then has a row for every frame, and Keys and Mouse hold only their header. The Ticks columns `mouse_dx_counts`, `mouse_dy_counts`, and `look_deg_per_count` hold values only in the rows of a local player.

`Meta.files` lists the files that were written, with their row counts. The name of a file ends in `.part` until the file is complete, so a file with such a name is cut off and no tool reads it. After an error of the disk the incomplete file is removed. `Meta.saveErrors` names every file that could not be written.

### 1.4 When a match is logged

- **Experiments** are always logged. **Skirmish** and **AI vs AI** matches are logged while the setting `RecordTelemetry` is on, which is the default, or when the game was started with `-lr2RecordTelemetry`.
- Replay Studio and Turing tests on one PC write no match log.
- In a **network match**, every PC writes a log of its own to `Data/Logs/Multiplayer/<session>/`. The tables have the same columns, and four more files describe the bullets, the connection, the rounds of a two-PC Turing test, and the network settings. The section "Network matches" of `Docs/LOGGING_AND_TELEMETRY.md` lists them.
- The recorder samples every rendered frame by default (`Meta.sampleHz` 0, shown as `1:1 FPS`). An experiment can ask for 60, 30, or 20 samples per second; a preset file can hold any rate from 10 to 240. At a fixed rate the turns and mouse counts of the frames between two samples are summed, `is_firing` and `input_mask` hold what happened in any of these frames, and the frame in which the match ends is sampled in any case. `Meta.measuredSampleHz` is the rate that was reached.
- No sample is taken during a pause.

### 1.5 Matches that did not end, and saves that failed

- A match that is left after at least 20 s of play is saved as well, in a folder of its own: `<match folder>_unfinished`, or the subfolder `match_unfinished` in a command-line run. Its Meta says `"completed": false` with the `endReason` `quit`, `restart`, `quit_to_menu`, `session_aborted`, or `scene_unloaded`, and in a network match also `left` or `returned_to_lobby`. It adds no row to the SessionLog. `load_match()` refuses such a match with `UnfinishedMatch` unless it is called with `include_unfinished=True`. A scripted run saves an unfinished match only when it has a log folder of its own (`-lr2TelemetryOut`).
- When the folder of the game cannot be written, or its drive is nearly full and that of the user profile has more room, the files go to `<persistentDataPath>/Data/Logs/<category>/adhoc_<operator>_<runId>/match_01_adhoc/` in the user profile. `Meta.saveErrors` names the reason.
- With `-lr2TelemetryOut <dir>` the files of the match lie directly in `<dir>`. Its parent folder gets `SessionInfo_0_<operator>_cli.csv`, once, and `SessionLog_cli_<operator>.csv`.

---

## 2. Conventions

### 2.1 Format

- The CSV files of a match are UTF-8 without a byte-order mark. Each line ends with CR LF, and the first line is the header.
- No field is quoted. In a text a comma or a control character becomes a space and a double quote becomes a single quote, so a line can be split at its commas.
- Numbers use a point and a fixed count of decimals, given in the column **Dec.** of the tables, and are rounded half away from zero. A number that is not finite or larger than 1e12 is written as an empty field.
- Flags are 0 or 1.

### 2.2 The first four columns

Every CSV file of a match except Mouse starts with these columns.

| # | Column | Unit | Meaning |
|---:|---|---|---|
| 1 | `session_id` | number | Experiment session; 0 outside Experiments |
| 2 | `run_id` | text | Run id of the session; `cli` in a command-line run |
| 3 | `match_index` | number | Place of the match in the order played, from 1; always 1 outside Experiments |
| 4 | `condition_tag` | text | See Section 1.2 |

### 2.3 Clocks

| Column | Unit | Meaning |
|---|---|---|
| `match_time` | s | Time since play began, on the clock of the game. It stands still in a pause. An event that arises inside a physics step carries the time of its frame |
| `real_time_s` | s | Time since the same moment, on the clock of the PC. It runs on in a pause. Every row holds the moment at which it was made, so rows of one frame can differ by some milliseconds |
| `frame` | count | Number of the rendered frame since the game was started. Rows of different files with the same `frame` belong together |

A row of Ticks, Targets, or Input holds the state at the end of its frame: the recorder runs after the body motion, the bodycam, and the camera shake, and before the pose log. An event row holds the values of the moment at which the event arose inside the frame, so its view or position can differ from the Ticks row of the same frame.

### 2.4 Ids and masks

- Participants are numbered from 1. `Meta.actors` states who each number is. Drones are numbered from 1001. An id of 0 means nobody.
- In a mask of soldiers, participant *p* has the bit value 2^(p-1). At most 31 soldiers fit; drones have no bit.
- A mask of buttons or states is the sum of the values in its table (Section 3.2).

### 2.5 Axes and signs

Positions are in metres in the world axes of Unity: x and z lie on the ground, y points up. `yaw` is 0 along +z and grows clockwise as seen from above. `pitch` is 0 at the horizon and grows downward.

| Quantity | A positive value means |
|---|---|
| `yaw` and every turn in yaw | to the right |
| `pitch` and every turn in pitch | down. Recoil that lifts the view is negative |
| `err_yaw_deg`, `aim_err_yaw_deg` | the view, or the aim line, points to the right of the target |
| `err_pitch_deg`, `aim_err_pitch_deg` | the view, or the aim line, points above the target |
| mouse counts in x and y | to the right, and up. This is the sign of the device, so y is opposite to `pitch` |
| `move_x`, `move_y`, `lean` | right, forward, right |

### 2.6 View and aim line

The **view** is the direction given by `yaw` and `pitch`. The **aim line** is the direction in which a round leaves before spread. For the local player the aim line follows the sight as it is drawn, and the moving body and gun can carry the sight away from the middle of the view. `sight_off_yaw_deg` and `sight_off_pitch_deg` hold this difference. For bots both directions are the same. `err_*` always refers to the view and `aim_err_*` always refers to the aim line.

---

## 3. `Ticks_*.csv` (120 columns)

One row per soldier and sample, for living and dead soldiers (Section 3.4). The rows of one sample share `match_time`, `real_time_s`, `frame`, and `frame_dt_ms`. A sum "over the sample" runs over the rendered frames since the previous sample; at the default rate this is the frame itself.

### 3.1 Columns

| # | Column | Unit or values | Dec. | Meaning |
|---:|---|---|---:|---|
| 1 to 4 | `session_id`, `run_id`, `match_index`, `condition_tag` | | | Section 2.2 |
| 5 | `match_time` | s | 5 | Section 2.3 |
| 6 | `participant_id` | id | | The soldier of this row |
| 7 | `display_name` | text | | Name shown in the game |
| 8 | `is_human` | 0, 1 | | 1 for the local player |
| 9 | `archetype` | text | | `HumanLike` (Human bot with values from the literature), `HumanFitted` (Human bot fitted to recorded matches), `DumbRobotic` (Dumb bot), or `LlmEnhanced` (LLM bot). The local player has `HumanLike` as well, so `is_human` is needed to tell him from such a bot |
| 10 | `difficulty` | index | | Tier of a bot: 0 Recruit, 1 Regular, 2 Hardened, 3 Veteran, 4 God. -1 for the player. An adaptive bot has 2 here and its moving tier in `bot_tier_cont` |
| 11 | `team` | text | | `None`, `Alpha`, `Bravo`, `Charlie`, `Delta` |
| 12 | `alive` | 0, 1 | | |
| 13, 14, 15 | `pos_x`, `pos_y`, `pos_z` | m | 3 | Position of the feet |
| 16, 17, 18 | `vel_x`, `vel_y`, `vel_z` | m/s | 3 | Velocity |
| 19 | `speed` | m/s | 3 | Horizontal speed, from x and z only |
| 20 | `yaw` | deg | 4 | View direction, 0 to 360 |
| 21 | `pitch` | deg | 4 | View direction, positive = down |
| 22, 23 | `raw_look_dx`, `raw_look_dy` | deg | 4 | Turn of the view by the soldier's own hand over the sample, before recoil: mouse and stick of the player, steering of a bot. At the end of the pitch range the view stops while `raw_look_dy` goes on |
| 24, 25 | `recoil_dx`, `recoil_dy` | deg | 4 | Turn of the view over the sample that the hand did not make: recoil pattern, view kick, and flinch. Negative `recoil_dy` = up |
| 26, 27 | `ang_vel_yaw`, `ang_vel_pitch` | deg/s | 2 | Total change of the view divided by the time since the previous sample |
| 28, 29 | `move_x`, `move_y` | -1 to 1 | 3 | Movement input that the soldier used. A diagonal on the keyboard gives 0.707 on both axes |
| 30, 31, 32, 33 | `is_sprinting`, `is_crouching`, `is_proning`, `is_aiming` | 0, 1 | | State of the soldier |
| 34 | `aim_blend` | 0 to 1 | 3 | Progress of raising the sight, linear in time |
| 35 | `lean` | -1 to 1 | 2 | Lean input |
| 36 | `is_firing` | 0, 1 | | 1 when the trigger was held in any frame of the sample, also when the gun could not fire |
| 37 | `is_reloading` | 0, 1 | | |
| 38 | `weapon` | text | | Object name of the item in hand, for example `LR2_Mk18(Clone)` |
| 39 | `ammo_mag` | count | | Rounds in the gun. After a reload with rounds left it can be `mag_cap` + 1. 0 without a firearm in hand |
| 40, 41 | `hp`, `armor` | points | 1 | Health and body armour left |
| 42 | `has_visible_enemy` | 0, 1 | | 1 when at least one enemy is in view (rule in Section 3.5) |
| 43 | `nearest_enemy_dist` | m | 2 | Distance from the eye to the chest of `target_id`; -1 without a target |
| 44, 45 | `err_yaw_deg`, `err_pitch_deg` | deg | 3 | View against the chest of `target_id`; 0 without a target |
| 46 | `err_total_deg` | deg | 3 | Angle between the view and the line to that chest; 0 without a target |
| 47 | `enemy_vel_lat` | m/s | 2 | Horizontal velocity of `target_id` minus the own velocity, across the line between them; positive = to the right; 0 without a target |
| 48 | `near_cover_dist` | m | 2 | Distance to the nearest cover point of the map, at most 12; -1 for a dead soldier |
| 49 | `bot_goal` | text | | `Idle`, `Patrol`, `Investigate`, `Hunt`, `Engage`, `TakeCover`, `Retreat`, `Flank`, `FollowLeader`, `HoldPosition`, `MoveTo`, `Resupply`. The player has `Idle` |
| 50 | `bot_order` | text | | Order that the bot has received: `None`, `FreeRoam`, `HoldPosition`, `MoveTo`, `Attack`, `FollowLeader`, `Flank`, `Retreat` |
| 51 | `is_flicking` | 0, 1 | | 1 while the flick detector (Section 5) has an open flick or while the bot itself performs one |
| 52 | `has_los_360` | 0, 1 | | 1 when a living enemy has a clear line to its chest or head within 85 m, in any direction |
| 53 | `visible_enemy_count` | count | | Enemies in view (rule in Section 3.5) |
| 54 | `target_id` | id | | The nearest enemy in view; without one, the nearest enemy with a clear line within 85 m; without one, the nearest living enemy. In Aim Lab the enemy in view at the smallest angle to the view comes first. 0 = none |
| 55 | `target_in_fov` | 0, 1 | | Same value as `has_visible_enemy` |
| 56, 57 | `is_grounded`, `is_sliding` | 0, 1 | | |
| 58, 59 | `raw_wasd_x`, `raw_wasd_y` | -1 to 1 | 2 | `move_x` and `move_y` once more, with two decimals, for older tools |
| 60 | `incoming_hit_rel_yaw` | deg | 1 | Direction of the last attacker relative to the view at the moment of the hit, -180 to 180; 0 before the first hit |
| 61 | `incoming_hit_age_s` | s | 3 | Time since that hit; -1 before the first hit. Damage by the soldier himself and damage without an attacker do not count |
| 62 | `optic` | text | | Name of the sight in use, `Iron` for iron sights, empty without a firearm in hand |
| 63 | `virtual_keymask` | mask | | State of the soldier as key caps (Section 3.2) |
| 64 | `bot_planned_action` | text | | `<goal>/<micro action>`, for example `Engage/None`. Micro actions: `None`, `SprintTo`, `StrafeFire`, `CrouchPeek`, `HoldAngle`, `ThrowFrag`, `FallBackReload`, `ProneAmbush`. Empty for the player |
| 65 | `llm_mode` | text | | `Off`, `Commander`, `TacticalMicro`, `AvatarPilot`; one value for the whole match |
| 66 | `llm_last_rtt_s` | s | 3 | Duration of the last call of the language model that commands this bot; 0 = none |
| 67, 68 | `kills`, `deaths` | count | | Running totals. A captured tower adds 3 to `kills` |
| 69 | `crosshair_ray_dist` | m | 2 | Distance along the aim line to the first hit box or surface, up to 100 m; -1 when there is none and for a dead soldier |
| 70, 71 | `wall_clear_left`, `wall_clear_right` | m | 2 | Free room to the left and right at 1.15 m above the feet, at most 15; 15 for a dead soldier |
| 72, 73 | `recoil_pat_dx`, `recoil_pat_dy` | deg | 4 | Part of `recoil_dx` and `recoil_dy` that comes from the recoil pattern of the gun |
| 74, 75 | `view_kick_dx`, `view_kick_dy` | deg | 4 | Part that comes from the kick of single shots and its way back |
| 76, 77 | `flinch_dx`, `flinch_dy` | deg | 4 | Part that comes from hits taken. The local player takes the share `Meta.gunplayFlags.playerAimPunch` of it |
| 78, 79 | `body_view_pitch`, `body_view_yaw` | deg | 3 | Turn that the moving body adds to the drawn view, before the setting `CameraShake` scales it. It is not part of `yaw` and `pitch`; 0 without body motion |
| 80, 81 | `sight_off_yaw_deg`, `sight_off_pitch_deg` | deg | 3 | Aim line minus view; positive = right and down; always 0 for bots |
| 82 | `ads_eased` | 0 to 1 | 3 | Progress of raising the sight as it is drawn, with easing |
| 83 | `is_point_aiming` | 0, 1 | | 1 while the gun is held in the point-aim pose |
| 84 | `spread_deg` | deg | 3 | Half angle of the current spread cone; 0 without a firearm in hand |
| 85 | `fov_deg` | deg | 2 | Vertical field of view of the soldier's camera at this moment. A soldier without a camera, such as a bot that nobody watches, has the hip value of the settings |
| 86 | `mag_cap` | count | | Size of the magazine |
| 87 | `is_suppressed` | 0, 1 | | |
| 88 | `fire_mode` | index | | 0 semi, 1 burst, 2 auto |
| 89 | `reload_kind` | index | | 0 no reload; 1 tactical, with rounds left, the clip ends early; 2 full, with an empty magazine or a gun without the short reload |
| 90 | `grenades_left` | count | | |
| 91 | `ui_overlay_mask` | mask | | Section 3.2 |
| 92 | `frame` | count | | Section 2.3 |
| 93 | `real_time_s` | s | 5 | Section 2.3 |
| 94 | `frame_dt_ms` | ms | 3 | Duration of this rendered frame on the clock of the PC |
| 95, 96, 97 | `eye_x`, `eye_y`, `eye_z` | m | 4 | Point from which the soldier looks and aims |
| 98 | `input_mask` | mask | | Buttons that the soldier's controller acted on, for player and bots alike (Section 3.2) |
| 99 | `gun_mask` | mask | | State of the gun and what keeps it from firing (Section 3.2) |
| 100 | `move_state` | index | | 0 idle, 1 walking, 2 sprinting, 3 in the air, 4 sliding, 5 mantling |
| 101 | `ammo_reserve` | count | | Rounds left outside the gun |
| 102 | `reload_progress` | 0 to 1 | 3 | Part of the whole reload clip that has played; 0 without a reload. A reload can end before 1 |
| 103, 104 | `mouse_dx_counts`, `mouse_dy_counts` | counts | 2 | Mouse counts over the sample, before any sensitivity; also while the player is dead; empty for bots |
| 105 | `look_deg_per_count` | deg | 6 | Degrees that one count turned the view in this frame, with every sensitivity in it. 0 when the view did not take the mouse (dead, order wheel open, cursor free); empty for bots |
| 106, 107 | `chest_los_mask`, `head_los_mask` | mask of soldiers | | Living enemies with a clear line from the eye to the chest, and to the head, up to 260 m and in any direction |
| 108 | `on_screen_mask` | mask of soldiers | | Those of the two masks whose clear point lies inside the picture that the view, `fov_deg`, and the shape of the window give |
| 109 | `aim_target_id` | id | | Enemy with a clear line to chest or head within 260 m whose chest lies at the smallest angle to the aim line; it can be a drone; 0 = none |
| 110, 111 | `aim_err_yaw_deg`, `aim_err_pitch_deg` | deg | 3 | Aim line against the chest of `aim_target_id`; empty without one |
| 112 | `aim_head_err_deg` | deg | 3 | Angle between the aim line and the line to its head; empty without a target |
| 113 | `aim_target_dist` | m | 2 | Distance from the eye to its chest; empty without a target |
| 114 | `crosshair_target_id` | id | | Living soldier, enemy or friend, or drone that the aim line meets first within 260 m; 0 = none |
| 115 | `crosshair_zone` | text | | Zone of the hit box that it meets: `Generic`, `Head`, `Neck`, `UpperTorso`, `LowerTorso`, `Arm`, `Leg`; empty without a soldier or drone |
| 116 | `scope_fov_deg` | deg | 2 | Vertical field of view of the picture inside a magnified scope; empty when the scope draws no picture of its own |
| 117 | `bot_threat_id` | id | | Enemy that the perception of the bot ranks first; 0 = none; empty for the player |
| 118 | `bot_detection` | 0 to 1.25 | 3 | How far the bot has noticed that enemy; from 1 on the enemy counts as spotted; empty for the player |
| 119 | `bot_known_enemies` | count | | Enemies that the bot knows of; empty for the player |
| 120 | `bot_tier_cont` | -0.8 to 4 | 2 | Tier of the bot; for an adaptive bot the tier it has at this moment; empty for the player. Since 12-23, in a match that somebody plays for themselves outside of an experiment, an adaptive bot can go below 0 (the old Recruit); in such a match without adaptive bots a rival Recruit has -0.8 and a rival Regular 0.15 here. `difficulty` keeps the tier of the lobby |

### 3.2 Bit tables

**`input_mask`** (Ticks, Input). The buttons as the controller of the soldier used them in this sample. For the player this is the input after toggles and menus, for a bot what its brain pressed. The times of the real keys are in `Keys_*.csv`.

| Value | Button | Value | Button | Value | Button |
|---:|---|---:|---|---:|---|
| 1 | fire (held) | 256 | reload (press) | 65536 | attachment slot chosen |
| 2 | aim (effective: held or toggled) | 512 | grenade (press) | 131072 | forward (`move_y` > 0.25) |
| 4 | sprint (effective) | 1024 | fire mode (press) | 262144 | back (`move_y` < -0.25) |
| 8 | jump (press) | 2048 | next sight on the gun (press) | 524288 | left (`move_x` < -0.25) |
| 16 | crouch (press) | 4096 | inspect (press) | 1048576 | right (`move_x` > 0.25) |
| 32 | crouch (held) | 8192 | interact (press) | 2097152 | lean left (input < -0.15) |
| 64 | slide (press) | 16384 | next weapon (press) | 4194304 | lean right (input > 0.15) |
| 128 | prone (press) | 32768 | weapon slot chosen | 8388608 | quick knife (press; from Alpha 1.10) |

**`gun_mask`** (Ticks, Input).

| Value | State | Value | State |
|---:|---|---:|---|
| 1 | reloading | 32 | throwing a grenade |
| 2 | switching the weapon | 64 | attachments are being edited |
| 4 | gun is not ready yet after it was drawn | 128 | intro inspection |
| 8 | blocked after a sprint | 256 | magazine empty |
| 16 | sprinting | 512 | the gun can fire now |

**`ui_overlay_mask`** (Ticks, Input). Bots only ever have the value 8.

| Value | State | Value | State |
|---:|---|---:|---|
| 1 | order wheel open | 64 | chat line is being typed |
| 2 | full map open | 128 | attachments are being edited |
| 4 | laser on | 256 | cursor free, so the game reads no look input |
| 8 | gun blocked after a sprint | 512 | window without focus |
| 16 | scoreboard shown | 1024 | killcam plays |
| 32 | pause menu or settings open | | |

**`virtual_keymask`** (Ticks). The state of the soldier as the key caps of the debug HUD show it. For bots, the values 64, 8192, and 16384 are also set by the input of the bot.

| Value | State | Value | State | Value | State |
|---:|---|---:|---|---:|---|
| 1 | forward | 32 | lean right | 1024 | sliding |
| 2 | left | 64 | sprinting | 2048 | reloading |
| 4 | back | 128 | crouching | 4096 | throwing a grenade |
| 8 | right | 256 | prone | 8192 | aiming |
| 16 | lean left | 512 | in the air | 16384 | firing |

**`buttons`** (Mouse): 1 left, 2 right, 4 middle, 8 back, 16 forward.

**`chest_los_mask`, `head_los_mask`, `on_screen_mask`** (Ticks): participant 1 has the value 1, participant 2 the value 2, participant 3 the value 4, participant 4 the value 8, and so on.

### 3.3 Relations between the columns

For a living soldier these relations hold up to the rounding of the columns:

- `recoil_dx` = `recoil_pat_dx` + `view_kick_dx` + `flinch_dx`, and the same for `dy`.
- Change of `yaw` since the previous sample = `raw_look_dx` + `recoil_dx`. The same holds for `pitch`, except at the end of the pitch range.
- For the same target, `err_yaw_deg` = `aim_err_yaw_deg` - `sight_off_yaw_deg` and `err_pitch_deg` = `aim_err_pitch_deg` + `sight_off_pitch_deg`.
- For the player at the default rate, without a gamepad, `raw_look_dx` = `mouse_dx_counts` × `look_deg_per_count` and `raw_look_dy` = -`mouse_dy_counts` × `look_deg_per_count`. With the setting InvertY the second sign turns. A gamepad stick adds on top (`stick_yaw_deg` and `stick_pitch_deg` in Input).
- `look_deg_per_count` = `Meta.input.degreesPerCount` × `mouseSensitivity`, and while aiming also × `adsSensitivityMult` × the multiplier of the sight. The multiplier of the sight does not jump. After the start of aiming it moves from 1 to its value with a time constant of 0.125 s, so 90 % of the way takes 0.29 s, and after the end of aiming it returns to 1 in the same way without an effect on the view.

### 3.4 Rows of a dead soldier

A dead soldier keeps his rows, with `alive` = 0:

- Everything that comes from the hands or the eyes is 0: `raw_look_*`, `recoil_*` and its parts, `move_*`, `raw_wasd_*`, `lean`, `is_firing`, `is_flicking`, `input_mask`, `gun_mask`, `virtual_keymask`, `sight_off_*`, the three soldier masks, `has_visible_enemy`, `has_los_360`, `visible_enemy_count`, `target_id`, `target_in_fov`, `err_*`, `enemy_vel_lat`, `aim_target_id`, `crosshair_target_id`, `bot_threat_id`, `bot_detection`, and `bot_known_enemies`.
- `ang_vel_yaw` and `ang_vel_pitch` are not cleared. They hold the change of the view since the previous sample, so the first row after a death can be different from 0; the rows after it are 0.
- `nearest_enemy_dist`, `near_cover_dist`, and `crosshair_ray_dist` are -1, and `wall_clear_*` is 15.
- `aim_err_*`, `aim_head_err_deg`, `aim_target_dist`, and `crosshair_zone` are empty.
- Position, view, weapon, ammunition, `incoming_hit_rel_yaw`, `bot_goal`, and `bot_planned_action` keep their last values. `hp`, `armor`, and the velocity are 0.
- `kills`, `deaths`, and `incoming_hit_age_s` go on, and so do `mouse_dx_counts` and `mouse_dy_counts`, because the hand of the player goes on.

### 3.5 When an enemy is in view

`has_visible_enemy`, `target_in_fov`, and `visible_enemy_count` count a living enemy when all of the following hold:

1. The line from the eye to its chest or to its head is clear.
2. Its chest is less than 85 m away.
3. The difference in yaw between the view and the line to its chest is at most half the horizontal field of view, and the difference in pitch is at most half the vertical one. The field of view is the hip value of the settings, for every soldier and also while he aims. The horizontal half is limited to 35 to 75 deg and the vertical half to 22 to 45 deg.

The rule is the one of schema 5. It leaves out how the sight narrows the picture, so the time in view does not depend on how often a soldier aims. The columns `chest_los_mask`, `head_los_mask`, and `on_screen_mask` give the exact picture for a study of what a person could see.

---

## 4. `Events_*.csv` (21 columns)

One row per event, in the order in which the events arose. Within a frame, the `HIT` row of a round stands before its `SHOT` row, and the `KILL` row stands after the `HIT` row that caused it.

### 4.1 Columns

| # | Column | Unit or values | Dec. | Meaning |
|---:|---|---|---:|---|
| 1 to 4 | `session_id`, `run_id`, `match_index`, `condition_tag` | | | Section 2.2 |
| 5 | `match_time` | s | 5 | Section 2.3 |
| 6 | `event_type` | text | | Sections 4.2 to 4.9 |
| 7 | `actor_id` | id | | Who did it; 0 = nobody or not known |
| 8 | `target_id` | id | | Whom it concerns; 0 = nobody |
| 9, 10, 11 | `pos_x`, `pos_y`, `pos_z` | m | 3 | Place of the event |
| 12, 13 | `yaw`, `pitch` | deg | 3 | View of the actor at that moment, where the tables below do not say otherwise |
| 14 | `dist_m` | see type | 2 | A distance, and for some types a radius, an area, a duration, or a count |
| 15 | `err_deg` | see type | 3 | An angle, and for `FIRST_SHOT_ON_TARGET` a time |
| 16 | `damage` | see type | 2 | Damage, points, an amount, or a progress |
| 17 | `zone` | text | | Zone of the hit in `HIT`, `DAMAGE_TAKEN`, and `SHIELD_BLOCK`. In `KILL` and `DEATH` it is `Head` for a headshot and otherwise `UpperTorso` as a filler. In every other type `UpperTorso` or `Generic` is a filler without meaning |
| 18 | `weapon` | see type | | A weapon, or the name of the thing that the event is about |
| 19 | `extra` | text | | Words and `key=value` pairs joined by `;` |
| 20 | `frame` | count | | Section 2.3 |
| 21 | `real_time_s` | s | 5 | Section 2.3 |

A field that the tables below do not mention is 0 or empty. Guns have two names: the object name, for example `LR2_Mk18(Clone)`, which the Ticks use as well, and the short name, for example `MK18`, which the Recoil file uses.

### 4.2 Course of the match

`actor_id`, `target_id`, position, and view are 0 in these rows.

| `event_type` | Written when | `damage` | `weapon` | `extra` |
|---|---|---|---|---|
| `MATCH_STATE` | the state of the match changes: `Playing` at the start of play, `Ended` at its end, `Left` when the match is left early | | the new state | `prev=<state before>`; for `Left` `reason=<endReason>` |
| `PAUSE` | the first frame in which the clock of the game stands still; the frame of the key press before it was still played | | | |
| `RESUME` | it runs again, or the match is left during a pause | duration of the pause in s, on the clock of the PC | | |
| `FOCUS_LOST`, `FOCUS_GAINED` | the window of the game loses or gets the focus | | | |
| `SETTING_CHANGED` | a setting of the game changes during the match | | name of the setting | `from=<value>;to=<value>` |

### 4.3 Seeing, shooting, and being hit

| `event_type` | Written when | `actor_id` / `target_id` | `pos_*`; `yaw`, `pitch` | `dist_m` | `err_deg` | `damage` | `weapon` | `extra` |
|---|---|---|---|---|---|---|---|---|
| `TARGET_ACQUIRED` | an enemy comes into view (Section 3.5), or the enemy of `target_id` changes to another one in view | soldier / enemy | own feet; own view | eye to chest | angle between view and chest | | | |
| `FIRST_SHOT_ON_TARGET` | the first shot after `TARGET_ACQUIRED` while an enemy is in view | shooter / enemy | origin of the round; own view | eye to chest | **time in s** since `TARGET_ACQUIRED` | | short name | |
| `SHOT` | a soldier fires | shooter / last enemy that was in view, which can be out of view or dead by now; 0 = none | origin of the round; own view | eye to chest of that enemy while it lives, otherwise length of the path of the round | root of `err_yaw_deg`² + `err_pitch_deg`² of the view; 0 without a living target | | short name | `supp` or `loud`, `end=<x>;<y>;<z>` (end point of the first round), `tv=1` or `tv=0` (target in view), `hit=<id>` when the round hit a soldier or drone |
| `HIT` | a soldier damages somebody else, a drone included | attacker / victim | point of the hit; view of the attacker | between the two soldiers | angle between the aim line and the chest of the victim | armour and health taken | object name of the gun in hand; `FragGrenade` for a grenade; `Explosion` for another explosion | words `armor_break`, `lethal`, `blast` when they apply; then `armor=1`, `break=1` when they apply; always `arm=<armour taken>`, `pen=0` or `pen=1` (through cover), `type=<damage type>`, `gun=<name>` |
| `SHIELD_BLOCK` | a shot reaches a soldier whose spawn shield is up; it is not a hit | attacker / victim | point of the hit; view of the attacker | between the two soldiers | | | object name | `spawn_shield` |
| `DAMAGE_TAKEN` | a soldier loses health or armour | victim / attacker; 0 = nobody, the own id for own damage | feet and view of the victim | to the attacker; 0 for own damage and without an attacker | direction of the attacker relative to the view, -180 to 180, positive = right; 0 in the same cases | armour and health taken | | `<health left>`, `arm=`, `type=`, `gun=` |
| `KILL` | a soldier or drone dies | killer / victim; the same id twice for own damage; killer 0 when not known | place of the victim; view of the killer | distance of the kill | | | name that the damage carries, for example `MK18` or `Frag` | `hs` for a headshot; `drone;life=<s>` for a drone; then `wb=0` or `wb=1` (through cover), `type=` |
| `DEATH` | the same moment, from the side of the victim | victim / killer | as in `KILL`, with the view of the killer | as in `KILL` | | | as in `KILL` | as in `KILL` |
| `NEAR_MISS` | a round passes within 4.2 m of the head of another living soldier, enemy or friend; not when it ends within 0.35 m of that head, and not when the point nearest to the head lies within 1 m of the muzzle | listener / shooter | point of the path nearest to the head; view of the listener | that nearest distance | angle between the view of the listener and the shooter | | | |
| `MELEE_SWING` | a soldier swings the knife | soldier / 0 | eye; own view | | | | `Knife` | |
| `MELEE_STRIKE` | the swing reaches its moment of contact; before the `HIT` that it causes. A swing without this row was broken off | soldier / victim or 0 | point of contact; own view | distance to it | | | `Knife` | `hit=soldier`, `hit=world`, or `hit=none` |

The damage types are `Bullet`, `Melee`, `Explosion`, `Contact`, `Fall`, `Environment`, and `Suicide`. When none of the leading words applies, `extra` starts with `;`, for example `;arm=0.0;pen=0;type=Bullet;gun=MK18`. Damage that a soldier does to himself and damage without an attacker give a `DAMAGE_TAKEN` row and no `HIT` row.

### 4.4 Grenades and explosions

The view is 0 in the two explosion rows.

| `event_type` | Written when | `actor_id` | `pos_*` | `dist_m` | `weapon` | `extra` |
|---|---|---|---|---|---|---|
| `GRENADE_THROW` | the grenade leaves the hand; `yaw` and `pitch` are the view at that moment | thrower | point of release | | `FragGrenade` | `left=<grenades left>;spd=<m/s>;vel=<x>;<y>;<z>` |
| `GRENADE_EXPLODE` | a thrown grenade explodes | thrower | centre | distance at which it is heard | `FragGrenade` | `src=frag` |
| `EXPLOSION` | something else explodes | who caused it; 0 = not known | centre | distance at which it is heard: 48 m for a drum or prop, 45 m for a drone | `Explosion` | `src=drum`, `src=prop`, `src=drone`, or `src=unknown` |

`dist_m` is not the radius of the damage.

### 4.5 Stance, movement, and gun of one soldier

`actor_id` is the soldier, the position is that of his feet, and the view is his own.

| `event_type` | Written when | `weapon` | `extra` |
|---|---|---|---|
| `RESPAWN` | a soldier lives again after a death; the first spawn of a match has no row | | |
| `ADS_IN`, `ADS_OUT` | aiming begins, ends | | |
| `CROUCH_IN`, `CROUCH_OUT` | crouching begins, ends | | |
| `SPRINT_IN`, `SPRINT_OUT` | sprinting begins, ends | | |
| `JUMP` | the soldier leaves the ground with more than 2.2 m/s upward | object name | |
| `SLIDE_IN`, `MANTLE`, `ROLL` | a slide, a climb over an edge, a roll out of a high fall begins (`ROLL` from Alpha 1.10) | object name | |
| `INSPECT_IN`, `INSPECT_OUT` | editing of attachments or the intro inspection begins, ends | object name | |
| `RELOAD_START` | a reload begins | object name | rounds in the magazine |
| `RELOAD_END` | a reload ends with more rounds than it began with | object name | rounds in the magazine |
| `RELOAD_CANCEL` | a reload ends without more rounds; a reload that ends with the death of the soldier has no end row | object name | rounds in the magazine |
| `WEAPON_SWITCH_START` | the change to another item begins | item in hand at that moment | |
| `WEAPON_SWITCH` | another item is in the hand | the new item | the item before |
| `SUPPRESSOR_TOGGLE` | a suppressor is fitted or taken off | object name | `1` or `0` |
| `OPTIC_SWITCH` | another sight is used | object name | name of the sight, or `Iron` |
| `FIRE_MODE_SWITCH` | the fire mode changes | object name | `Semi`, `Burst`, or `Auto` |

The stance rows are also written when a death ends the state.

### 4.6 Points, supplies, orders, and drones

| `event_type` | Written when | `actor_id` / `target_id` | `pos_*` | `dist_m` | `damage` | `weapon` | `extra` |
|---|---|---|---|---|---|---|---|
| `SCORE` | a soldier gets points | soldier / 0 | his feet | | points | reason: `KILL` (100), `ASSIST` (25), `DRONE KILL`, `DRONE DESTROYED`, `TOWER CAPTURED` (300) | |
| `MEDAL` | a soldier gets a medal | soldier / 0 | his feet | | points | id of the medal | title shown |
| `AMMO_RESUPPLY` | a soldier takes ammunition or armour from a station | soldier / 0 | the station | | rounds added; 0 when only armour was added | | `amt=<rounds>` |
| `GRENADE_RECHARGE` | a soldier takes grenades from a station | soldier / 0 | the station | | grenades added | `FragGrenade` | `amt=<grenades>` |
| `ORDER_CALLED` | the player calls an order to his team | player / 0 | his feet | | | `RUSH`, `FLANK RIGHT`, `COVER ME`, `FOLLOW ME`, `HOLD`, `FLANK LEFT` | name of the bot that answers; empty when none does |
| `DRONE_SPAWN` | a drone appears | 0 / drone | its centre | its radius in m | its health | `aimlab` or `seeker` | `r=<radius>;hp=<health>` |

The ids of the medals are `first_blood`, `headshot`, `wallbang`, `longshot`, `point_blank`, `revenge`, `comeback`, `double_kill`, `triple_kill`, `multi_kill`, `streak3`, `streak5`, `streak7`, `streak10`, `flag_cap`, and `sudden_death`. The last one marks the start of the extra time, with the local player as actor. `TOWER CAPTURED` adds 3 to the kills of the soldier and 3 to the score of his team without a `KILL` row.

### 4.7 What the player hears and is shown

| `event_type` | Written when | `actor_id` / `target_id` | `pos_*` | `dist_m` | `weapon` | `extra` |
|---|---|---|---|---|---|---|
| `NOISE` | a soldier steps, lands, or reloads, or a grenade bounces, and somebody who may react to it is alive within 40 m: the local player, or an enemy of the source | source, 0 = not known / the local player when he is one of these listeners, otherwise the nearest of them | place of the noise | distance at which it is heard | `Footstep` (steps and landings), `Reload`, `Impact` | `tag=bounce` for a grenade; `ears=<id>/<id>`: every enemy of the source within 40 m |
| `HUD_MARK` | the HUD marks an enemy, moves the mark by more than 1 m, or prolongs it by at least 0.5 s; not in Aim Lab | soldier whose HUD is on the screen / marked enemy | marked place | life of the mark in s | `Shot` (heard firing), `Spotted` (seen by a team-mate), `Revenge` (the killer, after the respawn) | |

A noise of a team-mate has the local player as target, but he is not in `ears=`, which lists enemies of the source only. A listener within 40 m does not have to hear the noise: `dist_m` says how far it carries. In a spectated match, `HUD_MARK` rows have the watched bot as actor.

### 4.8 Flag zones

These rows exist only in matches with a flag zone. The zone moves after a capture and after a while without one.

| `event_type` | Written when | `actor_id` | `dist_m` | `damage` | `weapon` | `extra` |
|---|---|---|---|---|---|---|
| `ZONE_ACTIVE` | play begins, and each time the zone moves | 0 | outer radius in m | core radius in m | name of the sector | |
| `ZONE` | at most four times per second | soldier in the lead | outer radius in m | progress | name of the sector | `state=Idle`, `Capturing`, `Losing`, or `Contested` |
| `ZONE_STATE` | the state changes | soldier in the lead | | progress | name of the sector | as in `ZONE` |

The position is the flag. The progress runs from -1 to 1 and is seen from the local player: positive when he or his team leads, negative when another soldier or team leads. Without a local player it is 0 or negative. `Capturing` and `Losing` follow the same view. In a match without teams, `actor_id` is the soldier with the strongest hold on the zone at that moment. In a match with teams it is always 0.

### 4.9 World

`actor_id` is the soldier who caused the event, where one is known. The view is his, or 0.

| `event_type` | Written when | `actor_id` | `pos_*` | `dist_m` | `weapon` | `extra` |
|---|---|---|---|---|---|---|
| `PROP_BREAK` | a prop breaks | attacker, 0 = not known | its centre | | path of the prop in the scene | `by=bullet`, `by=blast`, or, for the parts of a dumpster, also `by=collapse` |
| `LAMP_BREAK`, `LAMP_FALL` | a lamp goes out, falls down | attacker, 0 = not known | its centre | | path of the lamp | `by=bullet`, `by=blast`, or `by=wall` (what held it is gone) |
| `WALL_CELLS` | cells of a wall are removed; at most one row per wall in 0.08 s | who caused all of them; 0 for bullets and for several causes | middle of the cells | count of the cells | path of the wall | `nu=<columns>;nv=<rows>;exit=<0 or 1, the face of the wall that the first shots came out of; since 12-22>;side=<1 or -1, brick walls since 12-23: the blow went towards the front or the back>;cells=<runs>` |
| `WALL_HOLE` | a hole opens in a wall | thrower; 0 for bullets | its centre | its radius in m | path of the wall | `src=bullet` or `src=blast` |
| `WALL_COLLAPSE` | a piece of a wall falls | who caused it; 0 = not known | centre of the piece | its area in m² | path of the wall | `u0=;v0=;u1=;v1=`, the rectangle on the wall in m |
| `WEATHER` | the weather changes; the first row is at the start of play | 0 | | | name of the new preset | `from=<preset before>;blend_s=<s>;by=<cause>` |
| `WORLD` | once per second, where the map has weather | 0 | | | name of the preset | `dark=;gold=;storm=;rain=;night=;flash=;weather=` |
| `LIGHTNING` | a bolt strikes | 0 | the bolt | | | |

- A path names the objects from the root of the scene down, for example `Saltworks#0/Environment#0/Props#1/SM_Jersey#37`. The number after `#` is the place of the object among its siblings.
- In `by=`, everything that is no explosion counts as `bullet` for a prop, and everything that is no bullet counts as `blast` for a lamp.
- The index of a cell in `cells=` is row × `nu` + column. A run is written as `start-count`, or as `start` for a single cell, and the runs are joined by points: `18-17.108-18.200`.
- In `WALL_COLLAPSE`, u runs along the length of the wall and v runs up from its foot.
- The causes of `WEATHER` are `start` (the preset that play begins with), `arc` (the course over the time of the match), `cycle` (the change after a holding time), `key` (the player pressed F7), and `tool` (a script).

`WALL_DAMAGED` and `ATTACHMENT_CHANGED` exist in the code as names for an event without a kind. No part of the game raises one at present.

---

## 5. `Flicks_*.csv` (21 columns)

One row per flick. The detector works on the total speed of the view, which is the root of `ang_vel_yaw`² + `ang_vel_pitch`². A flick starts at the first sample with at least 95 deg/s. It ends at the last sample with at least 35 deg/s when the speed then stays below 35 deg/s for 0.035 s. It also ends after 0.75 s, at the death of the soldier, and with the match. Only flicks that last at least 0.04 s and turn the view by at least 5.5 deg are written.

| # | Column | Unit or values | Dec. | Meaning |
|---:|---|---|---:|---|
| 1 to 4 | `session_id`, `run_id`, `match_index`, `condition_tag` | | | Section 2.2 |
| 5 | `actor_id` | id | | The soldier |
| 6, 7, 8 | `is_human`, `archetype`, `difficulty` | | | As in Ticks |
| 9, 10 | `start_t`, `end_t` | s | 5 | `match_time` of the first and last sample |
| 11 | `duration_s` | s | 4 | `end_t` - `start_t` |
| 12 | `start_ang_deg` | deg | 3 | Net turn from start to end. In spite of its name it is not the aim error at the start |
| 13 | `peak_ang_vel` | deg/s | 2 | Highest speed |
| 14 | `time_to_peak_frac` | 0 to 1 | 3 | Time from the start to the highest speed, as a part of the duration |
| 15 | `path_len_deg` | deg | 3 | Length of the path that the view took, with the turn of the first sample, which the net turn leaves out |
| 16 | `straightness_ratio` | 0 to 1 | 4 | Net turn divided by the path; 1 = straight |
| 17 | `overshoot_deg` | deg | 3 | Largest turn beyond the place where the chest of the target was at the start; 0 when the flick is no combat flick |
| 18 | `final_err_deg` | deg | 3 | Angle between the view and the chest of the target at the end; 0 without a target |
| 19 | `reaction_latency_s` | s | 4 | Time from `TARGET_ACQUIRED` to the start, limited to 0 to 3; 0 when the flick is no combat flick |
| 20 | `is_combat` | 0, 1 | | 1 when an enemy was in view at the start |
| 21 | `detector` | text | | `view`: the detector ran on the speed of the view |

---

## 6. `Recoil_*.csv` (62 columns)

One row per shot, written when the window after the shot closes. The columns 14 to 17 describe the time **before** the shot, as in schema 5. The columns 27 to 29 and 31 to 37 describe the window **after** it. A burst ends when more than 0.36 s pass between two shots.

| # | Column | Unit or values | Dec. | Meaning |
|---:|---|---|---:|---|
| 1 to 4 | `session_id`, `run_id`, `match_index`, `condition_tag` | | | Section 2.2 |
| 5 | `actor_id` | id | | The shooter |
| 6, 7, 8 | `is_human`, `archetype`, `difficulty` | | | As in Ticks |
| 9 | `burst_id` | count | | Number of the burst of this soldier, from 1 |
| 10 | `shot_idx` | count | | Place of the shot in the burst, from 1 |
| 11 | `weapon` | text | | Short name, for example `MK18` |
| 12 | `is_ads` | 0, 1 | | The shooter was aiming |
| 13 | `dt_since_burst_start` | s | 4 | Time since the first shot of the burst |
| 14 | `recoil_kick_pitch` | deg | 4 | Sum of `recoil_dy` from the frame of the previous shot to the frame before this shot; 0 for the first shot of a burst; negative = up |
| 15 | `raw_pulldown_pitch` | deg | 4 | Sum of `raw_look_dy` over the same frames; positive = the hand pulls down |
| 16 | `net_pitch_drift` | deg | 4 | Sum of the two columns before |
| 17 | `yaw_weave` | deg | 4 | Sum of the size of `raw_look_dx` over the same frames |
| 18, 19 | `err_yaw_deg`, `err_pitch_deg` | deg | 3 | View against the chest of `target_id`; 0 without a living target |
| 20 | `hit_target` | 0, 1 | | A bullet of this very shot hit a soldier or drone |
| 21 | `match_time` | s | 5 | Time of the shot |
| 22 | `dist_m` | m | 2 | As in the `SHOT` event |
| 23 | `dt_since_prev_shot` | s | 4 | Time since the previous shot of this soldier; empty for his first shot |
| 24 | `is_suppressed` | 0, 1 | | |
| 25 | `fire_mode` | index | | 0 semi, 1 burst, 2 auto |
| 26 | `optic` | text | | As in Ticks |
| 27, 28, 29 | `recoil_pat_pitch`, `view_kick_pitch`, `flinch_pitch` | deg | 4 | Sums of the three parts of the recoil in pitch in the window after the shot |
| 30 | `sight_off_pitch_deg` | deg | 3 | Aim line minus view in pitch at the shot, positive = down |
| 31 | `post_window_s` | s | 4 | Length of the window after the shot |
| 32 | `post_closed_by` | text | | What closed it: `next_shot`, `time`, `death`, `reload`, `switch`, `end` |
| 33 | `post_kick_pitch` | deg | 4 | `recoil_pat_pitch` + `view_kick_pitch`; negative = up |
| 34 | `post_kick_yaw` | deg | 4 | Pattern and view kick in yaw in the window |
| 35 | `post_pulldown_pitch` | deg | 4 | Own look in pitch in the window; positive = down |
| 36 | `post_look_yaw` | deg | 4 | Own look in yaw in the window |
| 37 | `post_yaw_weave` | deg | 4 | Sum of the size of the own look in yaw in the window |
| 38 | `target_id` | id | | Last enemy that was in view; 0 = none |
| 39 | `target_visible` | 0, 1 | | That enemy was in view at the shot |
| 40 | `hit_target_id` | id | | Who was hit; 0 = nobody. It can differ from `target_id` |
| 41 | `hit_zone` | text | | Zone of the hit; empty without one |
| 42 | `hit_damage` | points | 2 | Armour and health taken by the shot |
| 43 | `hit_kill` | 0, 1 | | The shot killed |
| 44 | `hit_through_cover` | 0, 1 | | The round had passed through cover |
| 45 | `spread_deg` | deg | 4 | Half angle of the cone that the round was drawn from, before this shot widened it |
| 46 | `sight_off_yaw_deg` | deg | 3 | Aim line minus view in yaw at the shot, positive = right |
| 47, 48 | `aim_err_yaw_deg`, `aim_err_pitch_deg` | deg | 3 | Aim line against the chest of `target_id`; empty without a living target |
| 49, 50 | `aim_yaw`, `aim_pitch` | deg | 4 | Direction of the aim line. Its yaw runs from -180 to 180, unlike `yaw` in the Ticks |
| 51, 52 | `round_yaw`, `round_pitch` | deg | 4 | Direction of the first round after spread, in the same ranges |
| 53 | `pellets` | count | | Rounds of this shot |
| 54 | `spray_idx` | count | | Place in the spray that the recoil pattern uses, from 0. It starts again after 0.3 s without a shot, so it can differ from `shot_idx` - 1 |
| 55, 56 | `pattern_pitch_deg`, `pattern_yaw_deg` | deg | 4 | Kick that the pattern commands for this round; negative = up; positive = right |
| 57 | `punch` | factor | 4 | Kick strength of the gun × strength of this shot |
| 58 | `feel_strength` | factor | 4 | Strength of this shot from the shot variety; 1 = an ordinary round |
| 59 | `feel_lean` | deg | 3 | Lean of the kick to the right |
| 60 | `feel_settle` | factor | 4 | How the gun comes back: 1 = in its own time, more = loose hands, less = a firm grip |
| 61 | `is_point_aiming` | 0, 1 | | As in Ticks |
| 62 | `ammo_after` | count | | Rounds in the gun after the shot |

The window after a shot starts with the frame after the shot. It ends with the next shot, whose frame it includes, or after 1.15 times the interval of the fire rate, limited to 0.09 to 0.13 s (0.13 s in semi-automatic fire). It can only close at a frame, so `post_window_s` can be longer by one frame. A death, a reload, a change of the weapon, and the end of the match close it earlier.

---

## 7. `Targets_*.csv` (19 columns)

One row per living drone and sample. The file exists only when at least one drone was in the match.

| # | Column | Unit or values | Dec. | Meaning |
|---:|---|---|---:|---|
| 1 to 4 | `session_id`, `run_id`, `match_index`, `condition_tag` | | | Section 2.2 |
| 5 | `match_time` | s | 5 | |
| 6 | `target_id` | id | | From 1001 |
| 7 | `target_type` | text | | `aimlab_drone` or `seeker_drone` |
| 8 | `alive` | 1 | | Always 1; a destroyed drone has no rows |
| 9, 10, 11 | `pos_x`, `pos_y`, `pos_z` | m | 3 | Centre |
| 12, 13, 14 | `vel_x`, `vel_y`, `vel_z` | m/s | 3 | Velocity |
| 15 | `speed` | m/s | 3 | Speed in all three axes |
| 16, 17 | `hp`, `max_hp` | points | 1 | Health left, full health |
| 18 | `radius_m` | m | 3 | Radius |
| 19 | `age_s` | s | 3 | Time since the drone appeared |

---

## 8. The hand of the player: `Input`, `Keys`, `Mouse`

These three files exist only with a local player. The Ticks hold what the game made of the input once per frame. These files hold what came in.

### 8.1 `Input_*.csv` (29 columns)

One row per rendered frame from the start of play to the end of the match, also while the player is dead, in a menu, or in a pause.

| # | Column | Unit or values | Dec. | Meaning |
|---:|---|---|---:|---|
| 1 to 4 | `session_id`, `run_id`, `match_index`, `condition_tag` | | | Section 2.2 |
| 5, 6, 7 | `match_time`, `real_time_s`, `frame` | s, s, count | 5, 5 | Section 2.3 |
| 8 | `frame_dt_ms` | ms | 3 | Duration of the frame on the clock of the PC |
| 9 | `time_scale` | factor | 2 | Speed of the clock at the end of the frame: 0 from the frame in which Esc is pressed on, 1 again in the last frame of the pause; the clock itself follows one frame later |
| 10 | `alive` | 0, 1 | | |
| 11, 12 | `mouse_dx_counts`, `mouse_dy_counts` | counts | 2 | Mouse counts of this frame before any sensitivity, right and up |
| 13 | `scroll` | device unit | 1 | Scroll wheel in this frame |
| 14, 15 | `stick_yaw_deg`, `stick_pitch_deg` | deg | 4 | Turn that a gamepad stick gave in this frame, right and down |
| 16, 17 | `look_yaw_deg`, `look_pitch_deg` | deg | 4 | Turn of the view by the player's own hand in this frame, from mouse and stick; 0 while dead or paused, except in the frame in which a click on RESUME ends the pause |
| 18 | `look_deg_per_count` | deg | 6 | As in Ticks; also 0 in a pause, except in the frame in which a click on RESUME ends it |
| 19, 20, 21 | `input_mask`, `gun_mask`, `ui_overlay_mask` | mask | | Section 3.2, for this frame. The first two are 0 while the player is dead |
| 22, 23 | `yaw`, `pitch` | deg | 4 | View |
| 24, 25 | `cam_yaw`, `cam_pitch` | deg | 4 | Direction of the camera that draws the picture, with shake and body motion |
| 26 | `cam_roll` | deg | 3 | Roll of that camera; positive = its right side is up |
| 27 | `fov_deg` | deg | 3 | Its vertical field of view |
| 28 | `shown_fps` | 1/s | 1 | Pictures per second on the display with frame generation or frame warp; empty while neither is active |
| 29 | `render_latency_ms` | ms | 2 | Time from the input to the picture that the frame presenter reports; empty in the same cases |

### 8.2 `Keys_*.csv` (10 columns)

One row per press and one per release of a key or button that has a meaning in the game.

| # | Column | Unit or values | Dec. | Meaning |
|---:|---|---|---:|---|
| 1 to 4 | `session_id`, `run_id`, `match_index`, `condition_tag` | | | Section 2.2 |
| 5 | `real_time_s` | s | 6 | Time of the event of the device, which lies before the frame that used it |
| 6 | `match_time` | s | 5 | Time of the frame that used it |
| 7 | `frame` | count | | That frame |
| 8 | `action` | text | | What the key does |
| 9 | `control` | text | | Path of the key on its device, for example `/Keyboard/w` or `/Mouse/leftButton`; `scroll` for the wheel |
| 10 | `down` | 0, 1 | | 1 = pressed, 0 = released |

- The actions are `Fire`, `Aim`, `Sprint`, `Jump`, `Crouch`, `CrouchHold`, `Prone`, `Reload`, `LeanLeft`, `LeanRight`, `Slot1`, `Slot2`, `Slot3`, `Slot4`, `NextWeapon`, `Interact`, `Laser`, `Grenade`, `CycleScope`, `FireMode`, `Inspect`, `MoveUp`, `MoveDown`, `MoveLeft`, `MoveRight`, `Pause` (Escape), `Scoreboard` (Tab), `GrenadeAlt` (left Alt), `Chat` (T), `FullMap` (M), and `OrderWheel` (V). The keys in parentheses are the defaults.
- The recorder keeps one state per action. Presses and releases of an action therefore alternate, also when two keys are bound to it.
- A step of the scroll wheel is a `NextWeapon` press without a release.
- A key that is held when play begins is logged as pressed at that moment. A key that is held when the match ends has no release.
- Nothing is logged while a chat line is typed. After a change of the key bindings, the keys that were held get a release with an empty `control`.

### 8.3 `Mouse_*.csv` (5 columns)

One row per report of the mouse that moves it or changes a button. The file has no session columns. In a build the recorder keeps the reports that arrive between two frames apart. In the Unity editor the Input System merges them, so the file has at most a few rows per frame there.

| # | Column | Unit or values | Dec. | Meaning |
|---:|---|---|---:|---|
| 1 | `real_time_s` | s | 6 | Time of the report |
| 2 | `frame` | count | | Frame that used it |
| 3, 4 | `dx_counts`, `dy_counts` | counts | 2 | Movement, right and up |
| 5 | `buttons` | mask | | Buttons held after the report (Section 3.2) |

---

## 9. `Summary_*.csv` (31 columns)

One row per soldier.

| # | Column | Unit or values | Dec. | Meaning |
|---:|---|---|---:|---|
| 1 to 4 | `session_id`, `run_id`, `match_index`, `condition_tag` | | | Section 2.2 |
| 5 to 10 | `participant_id`, `display_name`, `is_human`, `archetype`, `difficulty`, `team` | | | As in Ticks |
| 11, 12, 13, 14 | `kills`, `deaths`, `assists`, `score` | count, points | | Totals of the game at the end. A captured tower counts as 3 kills |
| 15 | `kd` | ratio | 2 | `kills` / `deaths`, with at least 1 for `deaths` |
| 16 | `shots` | count | | Shots fired |
| 17 | `hits` | count | | Hits by bullets on others. Blasts and the knife do not count |
| 18 | `acc_pct` | % | 2 | `hits` / `shots` |
| 19 | `headshots` | count | | Hits by bullets on the head |
| 20 | `hs_pct` | % | 2 | `headshots` / `hits` |
| 21 | `avg_flick_s` | s | 3 | Mean duration of the flicks; 0 without any |
| 22 | `avg_react_s` | s | 3 | Mean time from `TARGET_ACQUIRED` to the first shot, over the times between 0.04 and 2.5 s; 0 without any |
| 23 | `strafe_flips` | count | | Changes of the side of `move_x`, counted beyond 0.35 |
| 24, 25, 26 | `crouch_duty`, `ads_duty`, `sprint_duty` | 0 to 1 | 3 | Part of the living samples spent crouching, aiming, sprinting |
| 27 | `damage_dealt` | points | 1 | Damage done to others, armour included |
| 28 | `damage_taken` | points | 1 | Damage taken from others |
| 29 | `reloads` | count | | Reloads that ended with more rounds |
| 30 | `llm_orders_received` | count | | Orders of a language model that reached this bot |
| 31 | `log_category` | text | | `Skirmish`, `Experiments`, or `AIvsAI` |

---

## 10. `Meta_*.json`

One JSON object, written after all other files of the match. The keys of schema 6 keep their names and places. A block that could not be read is `{}`. The log of a normal match has 56 members at the top level; `aimLab` is there only in Aim Lab.

### 10.1 The match

| Member | Meaning |
|---|---|
| `schemaVersion` | 7 |
| `completed` | `false` when the match was left early (Section 1.5) |
| `endReason` | `time_limit`, `sudden_death`, `score_limit`, `ended_early` (a script ended the match), `ended`; for an unfinished match a reason of Section 1.5 |
| `startedUtc`, `endedUtc` | Start of play and time of the save, UTC |
| `buildVersion`, `unityVersion` | Version of the game and of the engine |
| `sessionId`, `runId`, `matchIndex`, `conditionTag` | As in the CSV files |
| `operatorName` | Player name of the settings |
| `logCategory` | `Skirmish`, `Experiments`, or `AIvsAI` |
| `debugHudSettings` | `botDebugHudMode`, `spectatorViewMode`, `recordTelemetry` |
| `scene`, `mode`, `label` | Map; `Duel`, `FreeForAll`, `TeamDeathmatch`, `CaptureTheFlag`, `FreeForAllCaptureTheFlag`, or `AimLab`; name of the match in the menu or the experiment |
| `llmMode`, `blind` | Mode of the language model; whether the names of the bots were hidden |
| `durationSeconds`, `realSeconds` | Length of play on the clock of the game and on the clock of the PC |
| `pausedSeconds`, `pauseCount` | Pauses in it |
| `sampleHz`, `sampleMode`, `measuredSampleHz` | 0 and `uncapped_1to1` for every rendered frame, else the fixed rate and `fixed_hz`; samples per soldier and second that were reached |
| `queueBacked` | Always `true`; kept for older tools |
| `bounds` | `minX`, `maxX`, `minZ`, `maxZ` of the walkable area in m |
| `aimLab` | Only in Aim Lab: `planeCenter`, `planeSize`, `playerPos`, `botPos` in m |

### 10.2 Rules, result, and soldiers

| Member | Meaning |
|---|---|
| `rules` | Every field of the match settings (`displayName`, `description`, `mode`, `scoreLimit`, `timeLimitSeconds`, `countdownSeconds`, `respawnDelay`, `friendlyBots`, `enemyBots`, `spawnOrbs`, `maxOrbs`, `orbSpawnInterval`, and the others), and what follows from them: `effectiveBotTeamAlignment`, `isTeamMode`, `suddenDeathSeconds`, `map`, `netRole`, `session`, `playerTeam`, `spectating`, `blind`. `botsFrom` says where the bots come from: `skirmishBots` (then the list `skirmishBots`), `settings` (then `botDifficulty`, `botDifficultyName`, `botTeamMode`, `botTeamModeName`), or `network` (then see `net.players`). An experiment adds `experimentMatch` `adaptiveRule` is there only for a live match with adaptive bots since 12-23: the rule (`rule`, `seed`, `kind`), the levels at its start and end, and `rows`, one entry every 2 s with the fields that `columns` names (score of the player, score of the strongest rival, wanted share, level of the rivals and of the team mates, and how many may go for the player at once) |
| `result` | `endReason`, `ended`, `teamMode`, `winnerTeam`, `winnerName`, `draw`, `localPlayerWon`, `suddenDeath`, `playingSeconds`, `timeRemaining`, `teamScores`. The winner fields are `null` when the match did not come to an end |
| `actorsAtStart`, `actors` | One object per participant, at the start of play and at the end: `id` (the participant id of the CSV files), `name`, `isHuman`, `team`, `archetype`, `subtype`, `tier`, `adaptive`, `continuousTier`, `primary`, `secondary`, `optic`, `suppressed`, `secondarySuppressed`. `archetype`, `subtype`, `tier`, and `continuousTier` are `null` for the player, and `subtype` is `null` for `DumbRobotic` and `LlmEnhanced` bots |
| `weapons` | One object per kind of gun in the match: every number of its definition, `asset`, and `users` (participant ids) |
| `botProfile` | The fitted behaviour that the game has loaded and that `HumanFitted` bots use: `file`, `sha256`, `sourceSession`, `fittedAtUtc`, `humanSamplesUsed`, `matchesLoaded` (`false` when the file was changed after the game had read it), `values` |
| `botNumbers` | What each bot played with. `levels` has one object per skill level: `actors` (participant ids), `asset`, `values`. `profiles` has one object per behaviour profile: `actors`, `values`; the text `botProfile` in place of the values stands for those of the member `botProfile`. `DumbRobotic` and `LlmEnhanced` bots have no profile. This member is in logs since 2026-12-22 |

### 10.3 Settings and devices

| Member | Meaning |
|---|---|
| `inputSettings` | `mouseSensitivity`, `adsSensitivityMult`, `fov`, `invertY` at the start of play |
| `settingsStart` | Every setting of the game at the start of play, without the name of the player |
| `settingsChanged` | One object per change during the match: `matchTime`, `name`, `from`, `to`; the same changes as the `SETTING_CHANGED` events |
| `input` | `degreesPerCount` (at sensitivity 1), `mouseSensitivity`, `adsSensitivityMult`, `invertY`, `toggleAim`, `toggleSprint`, `autoSprint`, `bindings`, `padBindings`, `gameBindings`, `mouse`, `keyboard`, `keyboardLayout`, `gamepad`, `lookPath` (a note on how counts become degrees), `opticSensitivity` (multiplier of each sight), `pointAimSensitivity`. The values are those at the end of the match. Without a local player `degreesPerCount` is `null` and `gameBindings` is absent |
| `display` | `width`, `height`, `aspect`, `fullScreenMode`, `refreshHz`, `vSyncCount`, `targetFrameRate`, `nativeWidth`, `nativeHeight`, `hdrActive`, `maxQueuedFrames`, `dpi` |
| `graphics` | `preset`, `upscaler`, `upscalerScalePct`, `rayTracing`, `frameGen` (factor of the frame generation, 1 = off), `frameWarp`, `reflexMode`, `hdrActive`, `neuralLook`, `dlss5Mod` |
| `presenter` | Frame generation and frame warp: `available`, `showing`, `factor`, `warp`, `wantedFactor`, `wantedWarp`, `shownFps`, `renderedFps`, `inputToDisplayMs`, `mouseToDisplayMs`, `shown`, `late`, `reflexMode`, with Reflex on also `reflexInputToRenderEndMs` and `reflexGpuMs`, and `match` with `samples` (one per second), `showingShare` (share of the samples in which the presenter was showing), and means over the samples in which it was showing. `shown` and `late` count since the presenter was started, also over earlier matches; `match` has both for this match alone, pauses included. Rates, latencies, `shown` and `late` are `null` when the presenter never showed a picture in the match |
| `audio` | `listenerVolume`, `master`, `sfx`, `music`, `ui`, `mutedForRun`, `speakerMode`, `sampleRate`, `dspBufferSize`, `masterLimiter` |
| `weather` | `present`; on a map with weather also the preset (`scene`, `preset`, `kind`, `presetIndex`, `fromIndex`, `blend`, `startPresetIndex`), its plan (`dynamicCycle`, `randomStart`, `holdTime`, `transitionTime`, `forced`, `arc`, `presets`), and its state at the end of the match (`newLook`, `darkMap`, `dark`, `gold`, `night`, `wind`, `rain`, `wetness`, `stormDeep`) |
| `gunplayFlags` | The switches that change how guns, bodies, walls, bullets, and bots behave: `recoilV2`, `bodyMotion`, `shotVariety`, `shotFromSeenSight`, `bulletDrop`, `wallBreach`, `wallCollapse`, `wallShapeVersion` (1: walls break in squares, 2: along the facets of their material, 3: the same with the halves of a brick and the parts of a block kept apart, 4: brick walls brick by brick, 3 and 4 since 12-22), `bentMetal` (0: railings stay whole, 1: they bend and break in the first set of rules, 2: a blast pushes them further, since 12-23), `breakHull`, `grenadeProps`, `playerAimPunch`, `playerPush`, `netGame`, `netGunModes`, `netConcealEffects`, `netAssistForAi`, and `switches` with every other switch as `class.member`. Of these the replay reads only `bentMetal`. It breaks walls in the shapes of the running build, so a log with squares (no `wallShapeVersion`, or 1) is replayed with facets |

### 10.4 Build, run, and files

| Member | Meaning |
|---|---|
| `build` | State of the code when the build was made: `commit`, `branch`, `dirty`, `diffHash`, `untracked`, `ignoredCodeHash`, `builtUtc`, `guid`, `unity`, `edition`, `bundleVersion`; `stamped` and `stampMatchesRunningCode` say whether this stamp exists and holds for the running code; from the running game: `runtimeEdition`, `version`, `buildGuid`, `isEditor`, `isBatchMode`, `developmentBuild`, `scriptingBackend`, `runtime` |
| `run` | `launchId` (one for each start of the game), `matchOrdinalInLaunch`, `secondsSinceLaunch`, `automationReason` (`null` when no script drives the game), `plainLaunch` (`true` when no script drives it and no `-lr2` switch was given) |
| `commandLine` | Arguments of the start. Secrets are replaced by `***`, and the names of the user, the PC, and the home folder by placeholders |
| `botThrottle` | `true` when the game may update distant bots less often. It is `false` in the Research edition while a match is recorded |
| `recorderCost` | `avgMs`, `maxMs`: time per frame that the recorder itself took on the main thread. `maxMs` leaves out the first frame |
| `frameDelivery` | Rendered frames outside pauses: `frameCount`, `avgFrameMs`, `p95FrameMs`, `p99FrameMs`, `slowFrames33ms` (frames longer than 33.3 ms), and `avgCpuMs`, `avgGpuMs`, `p99GpuMs`, which are 0 when they were not measured |
| `counts` | Rows collected: `ticks`, `events`, `flicks`, `recoilShots`, `targetTicks` |
| `files` | Files that were written, by kind, with their row counts; for `Pose` the count of samples of all soldiers |
| `ticksFile`, `poseFile` | Names of the Ticks file and the Pose file of this match; `poseFile` is empty without one |
| `saveErrors` | What went wrong in the save, in words; empty when everything was written |

---

## 11. Poses and calls of the language model

- **`Pose_<tag>.lr2p`** holds the full body of every soldier without loss: for each sample the place and turn of the root and of the camera, the field of view, flags, and the local position, rotation, and state of every transform of the skeleton. It is taken 60 times per second by default and in the frame in which the match ends. Its times are `match_time`, and its header names the Ticks file it belongs to. The setting `RecordPoses` or `-lr2NoPoses` turns it off; the setting `PoseHz` or `-lr2PoseHz <n>` sets the rate, where 0 means every rendered frame. [`LOGGING_AND_TELEMETRY.md`](../LOGGING_AND_TELEMETRY.md) describes the format, and `Tools/lr2p/lr2p_read.py` reads it.
- **`LlmCalls_<tag>.jsonl`** holds one JSON object per call of a language model: `t` (time at which the call was sent, in s on the clock of the game since the game was started, one decimal; it is not `match_time`), `team`, `model`, `status` (HTTP status), `ok`, `seconds` (duration), `promptTokens`, `completionTokens`, `remainingRequests`, `remainingTokens`, `issued` and `rejected` (orders), `note` (at most 1000 characters), `reply` (at most 4000 characters), and `state` (what the model was told). It holds no API key.

---

## 12. Session files

These files are UTF-8. A text with a comma or a quote is quoted. `SessionState.csv`, `SessionInfo_*.csv`, `SessionLog_*.csv`, and `Ratings_*.csv` have LF line ends and no byte-order mark. `TuringRatings_*.csv` is written on Windows with CR LF line ends and a byte-order mark.

**`SessionState.csv`** has one row: `nextSessionId` (from 1) and `lastUpdatedIso`. Starting an experiment reads the number without raising it. The number is raised only when every match of an experiment is finished or a Turing test is exported. An experiment that was broken off keeps its number, and the `runId` keeps its folder apart from the next one.

**`SessionInfo_*.csv`** has the columns `key` and `value` and is written once per session:

| Group | Keys |
|---|---|
| Session | `session.sessionId`, `session.runId`, `session.writtenIso`, `logCategory`, `debugHudSettings` |
| Game | `app.productName`, `app.version`, `app.unityVersion`, `app.platform`, `app.isEditor`, `app.buildGuid` |
| PC | `system.os`, `system.cpu`, `system.cpuCount`, `system.memoryMB`, `system.gpu`, `system.gpuApi`, `system.gpuMemoryMB` |
| Display | `display.width`, `display.height`, `display.fullScreenMode`, `display.refreshHz`, `display.dpi`, `quality.level`, `quality.vSyncCount` |
| Devices | `input.mouse`, `input.keyboard` |
| Player settings | `lr2.playerName`, `lr2.operatorTag`, `lr2.mouseSensitivity`, `lr2.adsSensitivityMult`, `lr2.fov`, `lr2.invertY`, `lr2.toggleAim`, `lr2.toggleSprint`, `lr2.laserEnabled`, `lr2.selectedMuzzle`, `lr2.minimapNorthUp`, `lr2.minimapRange` |
| Picture settings | `lr2.upscalerMode`, `lr2.upscalerQuality`, `lr2.graphicsPreset`, `lr2.rayTracing`, `lr2.frameGen`, `lr2.frameWarp`, `lr2.reflexMode`, `lr2.hdrOutput`, `lr2.neuralLook`, `lr2.dlss5Mod` |
| Log settings | `lr2.recordTelemetry`, `lr2.recordPoses`, `lr2.poseHz` |
| Experiment | `config.sessionSha256`, `config.sessionBytes`: hash and size of the configuration of the experiment; only in Experiments |

**`SessionLog_*.csv`** gets one row per finished match (21 columns): `session_id`, `run_id`, `match_index`, `condition_tag`, `label`, `map`, `mode`, `blind_mode`, `duration_s`, `alpha_score`, `bravo_score`, `human_kills`, `human_deaths`, `human_acc_pct`, `human_hs_pct`, `frame_count`, `avg_frame_ms`, `p95_frame_ms`, `p99_frame_ms`, `slow_frames_33ms`, `written_iso`. `alpha_score` and `bravo_score` are the sums of the kills of the soldiers of these teams. They are 0 in a match without teams. In Aim Lab they are the kills of the player and of the others.

**`Ratings_*.csv`** is written anew at every rating that a participant gives after a match of an experiment (8 columns): `session_id`, `run_id`, `queue_idx` (order played, the number in `match_NN`), `match_idx` (place in the configured list), `label`, `condition`, `rating_0_100`, `note`.

**`TuringRatings_*.csv`** has one row per trial of a Turing test (24 columns, with a byte-order mark; 16 up to Alpha 1.6): `trial_index`, `blind_label`, `true_source`, `true_subtype`, `true_difficulty`, `true_llm_mode`, `guessed_human`, `correct`, `human_likeness_0_100`, `confidence_1_5`, `watched_seconds`, `cue_tags`, `notes`, `loop_passes`, `moment`, `from_recording`, `match_dir` (match folder below `Data/Logs`), `actor_id` (the soldier that was shown), `clip_start_s`, `clip_len_s`, `from_pose_log`, `rec_build` and `rec_schema` (of the recording), `test_build` (of the test). `TuringSummary_*.json` beside it holds `sessionId`, `runId`, `completedUtc`, `config`, `scorecard`, and `ratings`. [`TURING_REPLAY_STUDIO.md`](TURING_REPLAY_STUDIO.md) describes the test.

---

## 13. Schemas 2 to 7

### 13.1 Overview

The numbers are the columns of each file. The date is the day on which the schema entered the code.

| Schema | Date | Ticks | Events | Flicks | Recoil | Targets | Summary | What is new |
|---:|---|---:|---:|---:|---:|---:|---:|---|
| 2 | 2026-11-24 | 51 | 19 | 20 | 20 | | 26 | Ticks 1 to 51, 20 samples per second by default |
| 3 | 2026-11-29 | 61 | 19 | 20 | 20 | | 26 | Ticks 52 to 61; the visibility rule of Section 3.5 and today's choice of `target_id`; `DAMAGE_TAKEN`, `DEATH`, `RELOAD_END`, `RELOAD_CANCEL`, `WEAPON_SWITCH`, `JUMP`, `SLIDE_IN` |
| 4 | 2026-12-02 | 68 | 19 | 20 | 20 | | 31 | Ticks 62 to 68, Summary 27 to 31; `LlmCalls` beside the match; the folders `Skirmish`, `Experiments`, `AIvsAI` |
| 5 | 2026-12-10 | 71 | 19 | 20 | 20 | 19 | 31 | Ticks 69 to 71; every rendered frame by default; Targets; drones as targets; the operator in folder and file names; `DRONE_SPAWN`, `GRENADE_THROW`, `SHIELD_BLOCK`; from 12-11 `GRENADE_EXPLODE`, `EXPLOSION`, and `end=` in `SHOT`; from 12-12 the Pose file |
| 6 | 2026-12-21 | 91 | 19 | 20 | 30 | 19 | 31 | Ticks 72 to 91, Recoil 21 to 30; `ticksFile` and `poseFile` in Meta; `AMMO_RESUPPLY`, `GRENADE_RECHARGE`, `SUPPRESSOR_TOGGLE`, `OPTIC_SWITCH`, `FIRE_MODE_SWITCH`, `ORDER_CALLED`, `WALL_HOLE`, `WALL_COLLAPSE`; several columns with a new meaning (Section 13.2) |
| 7 | 2026-12-21 | 120 | 21 | 21 | 62 | 19 | 31 | Ticks 92 to 120, Events 20 and 21, Flicks 21, Recoil 31 to 62; Input (29), Keys (10), Mouse (5); all other event types of Section 4; the long Meta; `_unfinished` folders; the schema 5 meaning again |

### 13.2 The columns that changed their meaning in schema 6

Schema 6 kept the names of these columns and gave them another meaning. Schema 7 gives them the meaning of schema 5 back. The values that schema 6 had introduced are in columns of their own in schema 7.

| Column | Schemas 5 and 7 | Schema 6 | Where schema 7 has the value of schema 6 |
|---|---|---|---|
| Ticks `recoil_dx`, `recoil_dy` | pattern + view kick + flinch | without flinch | `recoil_pat_*` + `view_kick_*` |
| Ticks and Recoil `err_yaw_deg`, `err_pitch_deg`, Ticks `err_total_deg`, `err_deg` of `SHOT` and `TARGET_ACQUIRED` | against the view | against the aim line. The two differ only for the player | `aim_err_*`, for the target at the smallest angle to the aim line |
| Ticks `has_visible_enemy`, `target_in_fov`, `visible_enemy_count`, `target_id`; `TARGET_ACQUIRED` | hip field of view of the settings around the view, up to 85 m | live field of view of the camera around the aim line (half angles limited to 10 to 75 deg and 6 to 45 deg), up to 260 m | `on_screen_mask` |
| Ticks `has_los_360` | up to 85 m | up to 260 m | `chest_los_mask`, `head_los_mask` |
| Ticks `is_flicking`, the Flicks file | speed of the whole view | speed of the own look input only | |
| Recoil `recoil_kick_pitch`, `raw_pulldown_pitch`, `net_pitch_drift`, `yaw_weave` | sums from the previous shot to this one, with flinch | sums in the window after the shot, without flinch | `post_kick_pitch`, `post_pulldown_pitch`, `post_yaw_weave` |
| Recoil `burst_id`, `shot_idx`, `dt_since_burst_start` | a burst breaks after 0.36 s | after 0.55 s in semi-automatic fire, else 0.36 s | |
| Recoil `dt_since_prev_shot` | schema 5 has no such column; schema 7 leaves it empty for the first shot | -1 for the first shot | |

`hits` in the Summary counted blasts as well up to schema 5, left the blasts out but counted the knife in schema 6, and counts only bullets in schema 7.

### 13.3 Other facts about older archives

- **Schema 2.** `has_visible_enemy` knows no field of view: it is 1 when the nearest living enemy has a clear line within 85 m, in any direction. The nearest enemy is also the one of `nearest_enemy_dist` and `err_*`. A bot whose brain sees its target has this target in all these columns instead. `enemy_vel_lat` is the size of the enemy's own velocity across the line, without a sign and without the velocity of the soldier. The loader leaves these columns as they are.
- **Schemas 2 to 4.** `dist_m` of `SHOT`, `err_deg` of `HIT`, and the view of `KILL` and `DEATH` are 0, and `weapon` of `HIT` is empty. A flick ended at the first sample below 35 deg/s, without the 0.035 s.
- **Schemas 2 to 5.** Rows were written during a pause, with a `match_time` that stood still.
- **Before 2026-12-10.** A shot into a spawn shield was a `HIT` row without damage and a `DAMAGE_TAKEN` row of the victim. It counted as a hit.
- **Up to schema 6.**
  - `match_time` has three decimals.
  - `hit_target` stands in the row of the shot **before** the one that hit, because the hit arrives before its shot is announced.
  - The rows of a dead soldier repeat the input of his last living frame. Up to schema 5 they also go on with the perception.
  - The last `SHOT`, `KILL`, and `DEATH` of a match that ended on score are missing.
  - Damage without an attacker and damage by the soldier himself have no `DAMAGE_TAKEN` row, and an explosion whose cause was not known has no row.
  - `extra` of `SHOT` holds only `supp` or `loud`, and since 12-11 `end=`. `extra` of `HIT` holds only `armor_break`, since schema 5 `lethal`, and since 12-11 `blast`. `extra` of `KILL` holds only `hs` and since schema 5 `drone;life=`.
  - `WALL_HOLE` and `WALL_COLLAPSE` (schema 6) name only the wall, without an actor and without `extra`.
  - A match that was left early left no files.

### 13.4 What `Tools/telemetry_schema.py` repairs

`load_match()` returns the tables of a schema 7 match as they were written. For an older match it repairs what the logged values allow, and it lists each repair in `match["notes"]`. `match["schema"]` and `match["gate"]` tell where the match comes from.

| Schemas | Repair |
|---|---|
| 2 to 6 | Input and perception in the rows of dead soldiers are cleared, as in Section 3.4 |
| 2 to 6 | `hit_target` is taken from the `HIT` rows by bullets of the same soldier in the same millisecond, so it stands in the row of its own shot |
| 2 to 6 | `hits`, `headshots`, `acc_pct`, and `hs_pct` of the Summary are counted again from the `HIT` rows by bullets |
| 2 to 5 | The Recoil rows get `match_time`, `dist_m`, and `dt_since_prev_shot` from the `SHOT` events: the k-th row of a soldier is his k-th shot, and a row without a shot stays empty. The first shot gets -1. The burst numbers stay as recorded |
| 2 to 5 | `TARGET_ACQUIRED` events of dead soldiers are removed |
| 6 | The flinch is added to `recoil_dx` and `recoil_dy` |
| 6 | `err_*` is moved from the aim line to the view (`err_yaw_deg` - `sight_off_yaw_deg`, `err_pitch_deg` + `sight_off_pitch_deg`), in the Ticks, the Recoil rows, `SHOT`, and `TARGET_ACQUIRED` |
| 6 | An enemy at 85 m or more counts as not visible, where the one logged distance allows this |
| 6 | The sums of the window after the shot move to `post_kick_pitch`, `post_pulldown_pitch`, and `post_yaw_weave`. The sums since the previous shot, the bursts, and their times are built again from the Ticks with a gap of 0.36 s |
| 6 | Flicks that started while their soldier was dead are removed |

Two things cannot be repaired. Schema 6 chose who is in view with the live field of view of the camera, so its matches carry `gate` = `live_fov` and must stay out of a human reference set. Its flick detector ran on the look input; its flicks are left as they were written.

---

## 14. Command-line switches for logs and benches

| Switch | Effect |
|---|---|
| `-lr2RecordTelemetry` | Records matches also when the setting `RecordTelemetry` is off |
| `-lr2TelemetryOut <dir>` | Writes the files of the match into `<dir>` (Section 1.5). Only `-lr2AimBench` and `-lr2InputProbe` read it |
| `-lr2NoPoses` | Writes no Pose file |
| `-lr2PoseHz <0 to 240>` | Samples per second of the Pose file; 0 = every rendered frame |
| `-lr2AimBench` | Plays one AI vs AI match without a player (Research edition). The score limit is 999, the time limit 900 s, and the countdown 2 s, so the bench ends the match |
| `-lr2BenchSeconds <s>` | Length of the bench; default 120 |
| `-lr2BenchScene <scene>` | Map; default `LR2_Saltworks` |
| `-lr2BenchMode <CTF or FFA>` | Capture the Flag or Free-For-All; without it Team Deathmatch |
| `-lr2BenchArchetypes Alpha=DumbRobotic,Bravo=HumanLike` | Archetype of the bots of each team; default `HumanLike` |
| `-lr2AlphaDiff <0 to 5>`, `-lr2BravoDiff <0 to 5>` | Tier of the bots of a team; 5 = adaptive. Without it the bots of a team get the tiers 0 to 3 in turn |
| `-lr2CloseMatch [seed]` | Adaptive bots of a scripted run follow the rule of live play (`Meta.rules.adaptiveRule`). In AI vs AI the first bot that is not adaptive stands for the player |
| `-lr2SoftTiers` | Rival Recruits and Regulars of a scripted run play at the easier levels of live play |
| `-lr2OldAdaptive` | Adaptive bots follow the old rule (before 12-23) in live play as well |
| `-lr2AlphaCount <0 to 12>`, `-lr2BravoCount <0 to 12>` | Bots of a team; default 4 |
| `-lr2NoCaptures` | The bench takes no pictures |
| `-lr2QuitOnDone` | Closes the game after the bench |
| `-lr2LlmTeams Alpha,Bravo` | Teams that a language model commands |
| `-lr2LlmMode <mode>` | `Commander`, `TacticalMicro`, or `AvatarPilot`, or its number (0 = off) |
| `-lr2LlmModel <name>`, `-lr2LlmInterval <3 to 60>` | Language model, and seconds between two of its calls |
| `-lr2InputProbe <s>` | Plays a made-up mouse and keyboard for the given time (default 20 s) to check Input, Keys, and Mouse without a person (Research edition) |
| `-lr2InputProbeThen <end, menu, restart, or quit>` | How the probe leaves the match; default `end` |
| `-lr2InputProbeScene <scene>`, `-lr2InputProbeScore <n>` | Map that the probe loads first, and score limit of its match |
| `-lr2InputProbePause <s>` | Pauses the match of the probe twice for 1 s (Esc, then a click on RESUME) |
| `-lr2LiveSenses` | Bots in a scripted run fill their sight meter by the rule of live play (`Meta.gunplayFlags.switches`, `BotPerception.LiveSenses`) |
