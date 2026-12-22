# Logging and telemetry

This page describes the log of a match: which files a match leaves, when their rows are taken, how they are saved, and how they are checked. The current format is schema 7 (`schemaVersion: 7`), written since 2026-12-21. The meaning of every column is in [`DATA_COLUMNS.md`](Research/DATA_COLUMNS.md). The playback of a log is in [`TURING_REPLAY_STUDIO.md`](Research/TURING_REPLAY_STUDIO.md).

## Status and compatibility

`Meta_<tag>.json` names the schema of the files beside it. A reader has to branch on `schemaVersion`, because schema 6 changed the meaning of several columns without renaming them. In schema 7, every column of schema 5 has its schema 5 meaning again, the columns that schema 6 added are kept, and the new columns stand at the end of each table. No schema removed or moved a column.

Archives also hold matches of schemas 2 to 6, which [Older schemas](#older-schemas) describes. The Python tools read all of them through one loader, [`telemetry_schema.py`](../Tools/telemetry_schema.py).

| Part of the log | Source |
|---|---|
| Rows of `Ticks`, `Events`, `Flicks`, `Recoil` and `Targets` | [`ExperimentTelemetryRecorder.cs`](../Assets/LR2/Runtime/World/ExperimentTelemetryRecorder.cs) |
| Rows of `Input`, `Keys` and `Mouse` | [`ExperimentTelemetryRecorder.Input.cs`](../Assets/LR2/Runtime/World/ExperimentTelemetryRecorder.Input.cs) |
| Saving, CSV headers, folders of a match, saving screen | [`ExperimentTelemetryRecorder.Save.cs`](../Assets/LR2/Runtime/World/ExperimentTelemetryRecorder.Save.cs) |
| Row blocks in memory, CSV writer | [`TelemetryStore.cs`](../Assets/LR2/Runtime/World/TelemetryStore.cs) |
| `Meta` and the build stamp | [`TelemetryMeta.cs`](../Assets/LR2/Runtime/World/TelemetryMeta.cs), [`LR2BuildStamp.cs`](../Assets/LR2/Editor/LR2BuildStamp.cs) |
| Pose log | [`PoseRecorder.cs`](../Assets/LR2/Runtime/World/PoseRecorder.cs), [`LR2PoseFormat.cs`](../Assets/LR2/Runtime/World/LR2PoseFormat.cs) |
| Session folders and session files | [`ExperimentPaths.cs`](../Assets/LR2/Runtime/Game/ExperimentPaths.cs), [`ExperimentSession.cs`](../Assets/LR2/Runtime/Game/ExperimentSession.cs) |

## What is recorded

A match is logged when it belongs to an Experiments session, when the setting `RecordTelemetry` is on, or when the command line asks for it (`-lr2RecordTelemetry` or a log folder). The setting is on by default. Its menu row, **RECORD TELEMETRY**, stands only in the AI vs AI section of the lobby and applies to the matches of every section. Replays, Turing test sessions and network matches (LAN and online) leave no match log.

The rows begin with the first frame of play and end with the frame in which the match ends, that frame included. The countdown is not logged. By default, `Ticks` holds one row per soldier and rendered frame (`sampleHz: 0`). The Experiments tab also offers 60, 30 and 20 samples per second, and a preset file can hold any rate from 10 to 240. At such a fixed rate, the look deltas, the recoil deltas and the mouse counts of a row are sums over the frames of the sample, and a button counts as held when it was held in any of these frames. `measuredSampleHz` in `Meta` is the rate that was reached. The weather is logged once per second (`WORLD`), and the zone of a flag match four times per second (`ZONE`).

Both editions of the game write the same files in the same schema. They differ in what can be played and in the update rate of far bots:

| | Research edition | Public edition (`LR2_PUBLIC`) |
|---|---|---|
| Skirmish and AI vs AI | logged | logged |
| Experiments, Turing test, LLM bots with their `LlmCalls` | available | not in this edition |
| Benches and the input probe | available | not in this edition |
| Far bots during a recorded match | full rate, `botThrottle: false` | reduced rate, `botThrottle: true` |

The game updates a far bot at a reduced rate to save processor time. A bot is far when it is more than 30 m from the viewing camera, outside a cone of about 75 degrees around the viewing direction, and drawn by no camera, while it sees no target, is not under fire, was not hit recently, and has been alive for more than 1 s. Such a bot thinks half as often, perceives less often, moves its skeleton in every third frame only, and loses its additional body motion. A log would show it coarser than a near bot, so the Research edition gives every bot the full rate while a match is recorded. `botThrottle: true` says that the rule was active, not how often it applied. Scripted runs, Aim Lab, Experiments, Turing test sessions, replays and the killcam use the full rate in both editions. Skirmish and AI vs AI matches recorded from 2026-12-15 on in schemas 5 and 6 hold far bots at the reduced rate, and their `Meta` does not say so.

## Files and folders

`Data/` lies beside the executable; in the editor it lies in the project root.

```text
Data/
├── SessionState.csv
└── Logs/
    ├── Skirmish/                                          matches with a player, Aim Lab included
    │   └── adhoc_<yyyyMMdd_HHmmss>_<operator>_<run>/      one folder per match
    │       ├── SessionInfo_0_<operator>_<run>.csv
    │       ├── SessionLog_0_<operator>_<run>.csv
    │       └── match_01_adhoc/                            tag 0_<operator>_<run>_m01
    ├── AIvsAI/                                            matches without a player, same layout
    ├── Experiments/
    │   └── <session>_<operator>_<run>/                    one folder per session
    │       ├── SessionInfo_<session>_<operator>_<run>.csv
    │       ├── SessionLog_<session>_<operator>_<run>.csv
    │       ├── Ratings_<session>_<operator>_<run>.csv     only when ratings are asked for
    │       ├── match_01_<condition>/                      tag <session>_<operator>_<run>_m01
    │       └── match_02_<condition>_unfinished/
    ├── BotRecordings/                                     bench matches that the Turing test replays as bot trials
    └── TuringTests/                                       results of the Turing test and of Side by Side
```

`<operator>` is the player name (at most 24 characters), in which an underscore replaces every run of characters other than Latin letters, digits and hyphens. `<run>` consists of four random letters or digits. The time in the name of an ad hoc folder is the local time at which the save began; the start of play is `startedUtc` in `Meta`. A condition such as `player_h2_d0_l1_f0` names the role of the person (`player` or `aivsai`) and the number of `HumanLike`, `DumbRobotic`, `LlmEnhanced` and `HumanFitted` bots. In ad hoc matches, `condition_tag` is `skirmish`, `aivsai`, `aimlab` or `quickplay`.

A log folder can be given on the command line (`-lr2TelemetryOut <dir>`, read by `-lr2AimBench` and `-lr2InputProbe` only). The files then go straight into `<dir>` with the tag `cli_<operator>_m01`. The session files go into the folder above it: `SessionInfo_0_<operator>_cli.csv`, which is written once, and `SessionLog_cli_<operator>.csv`. When a `Ticks` file with the same tag is already there, all files of the new match get the suffix `_2`, then `_3`, and so on.

All files of one match share one tag:

| File | One row is | Columns | Written |
|---|---|---:|---|
| `Ticks_<tag>.csv` | one soldier in one sample | 120 | always |
| `Events_<tag>.csv` | one event | 21 | always |
| `Flicks_<tag>.csv` | one fast turn of a view | 21 | always |
| `Recoil_<tag>.csv` | one shot | 62 | always |
| `Targets_<tag>.csv` | one drone in one sample | 19 | when a drone was alive in the match |
| `Input_<tag>.csv` | one rendered frame of the local player | 29 | when a soldier is controlled at this PC |
| `Keys_<tag>.csv` | one press or release of a key or button | 10 | as `Input` |
| `Mouse_<tag>.csv` | one report of the mouse | 5 | as `Input` |
| `Summary_<tag>.csv` | one soldier | 31 | always |
| `Pose_<tag>.lr2p` | binary: the drawn body of every soldier | | when poses are recorded |
| `LlmCalls_<tag>.jsonl` | one call of a language model, as one JSON object without API keys | | when LLM bots made calls |
| `Meta_<tag>.json` | the match: build, rules, settings, result, list of files | | always, as the last file |

`Flicks`, `Recoil`, `Keys` and `Mouse` may hold only their header, for example when nobody touched the mouse.

The session files stand one level above the matches:

| File | Content |
|---|---|
| `SessionState.csv` | `nextSessionId,lastUpdatedIso`. The number of the next session. Experiments and the Turing test share it, and it advances when every match of an experiment is finished or a Turing test is exported |
| `SessionInfo_*.csv` | `key,value`. Hardware, operating system, display, input devices, settings (`lr2.*`) and, for Experiments, the hash of the configuration |
| `SessionLog_*.csv` | One row per finished match, 21 columns: `session_id,run_id,match_index,condition_tag,label,map,mode,blind_mode,duration_s,alpha_score,bravo_score,human_kills,human_deaths,human_acc_pct,human_hs_pct,frame_count,avg_frame_ms,p95_frame_ms,p99_frame_ms,slow_frames_33ms,written_iso` |
| `Ratings_*.csv` | One blind rating per row, 8 columns: `session_id,run_id,queue_idx,match_idx,label,condition,rating_0_100,note` |

The CSV files of a match are UTF-8 without a byte order mark, with CRLF line ends and one header line. No field is quoted: a comma or a control character in a text becomes a space, and a double quote becomes an apostrophe. A number that is not known is an empty field. The session files use LF line ends and may hold quoted fields.

## Clocks

| Column | Meaning |
|---|---|
| `match_time` | clock of the game since the start of play, in s with 5 decimals; it stands still in a pause |
| `real_time_s` | clock of the PC since the same moment, in s with 5 decimals (6 in `Keys` and `Mouse`); it runs on in a pause |
| `frame` | number of the rendered frame since the start of the program |

Rows of the same frame carry the same `match_time` in `Ticks`, `Events` and `Input`, also when an event was raised in a physics step. A pose carries the `match_time` of its frame as a 32-bit float. In `Ticks`, `Events` and `Input`, `real_time_s` is read when the row is taken, which is some ms after the frame began. In `Keys` and `Mouse`, `real_time_s` is the time stamp of the device event, while `frame` (and `match_time` in `Keys`) belong to the frame that read the event. `frame` therefore joins `Keys` and `Mouse` with `Input` and `Ticks`. The UTC time of a row is `startedUtc` in `Meta` plus `real_time_s`.

In a pause, `Ticks` and the pose log stop while `Input` goes on. The frame in which Esc is pressed was still played, so it has its rows in `Ticks` and `Input`; `PAUSE` is written in the frame after it, with the same `match_time`. The standing frames are those from the `frame` of `PAUSE` up to the one before the `frame` of `RESUME`. The events `PAUSE` and `RESUME` mark the pause, and `RESUME` holds its length in s in the column `damage`. `Meta` holds the sum in `pausedSeconds` and the number in `pauseCount`.

## Memory and saving

During play, nothing is written to the disk. The rows wait in memory in blocks of a fixed size (4,096 rows for `Ticks`, `Targets` and `Input`, 2,048 for `Events`, 1,024 for `Keys`, 512 for `Flicks` and `Recoil`, 16,384 for `Mouse`), and a worker thread has the next block ready. The growing lists of earlier versions copied themselves when they were full, which cost 8 to 20 ms in one frame at 65,000 and 131,000 rows. The number of rows has no upper limit. Poses are compressed during the match and wait in memory as well.

A row of `Ticks` takes 408 B in memory and about 600 B in the file, and a pose sample takes 1.0 to 1.3 KB in both. For example, one match of the player session `5_Tokey_2aiA` has 5 soldiers, 253 s and 152.5 samples per second, which makes 192,915 rows of `Ticks`. In schema 7, a match of this size takes about 79 MB in memory and 115 MB on the disk, plus 77 to 98 MB of poses at 60 samples per second.

`Meta.recorderCost` holds the average and the maximum time in ms that the recorder took on the main thread in a rendered frame. The first frame is left out of the maximum, and the pose log and the event handlers are not part of either number. A bench match of 2026-12-22 with 5 soldiers, alone on the PC at 217 samples per second, has an average of 0.29 ms and a maximum of 1.4 ms. Seven more test matches, for which three or four games ran on the PC at once, have averages of 0.29 to 0.48 ms and maxima of 2.4 to 5.0 ms.

A match is saved in this order:

1. The save begins at the end of the frame in which the match ended, after the last row and the last pose. The last `SHOT`, `KILL` and `DEATH` of the match are therefore in the log.
2. The main thread collects what belongs to Unity: settings, devices, rules, soldiers and guns.
3. A worker thread writes `Ticks`, `Events`, `Flicks`, `Recoil`, `Targets`, `Input`, `Keys`, `Mouse`, `Pose`, `LlmCalls`, `Summary` and `Meta`. Every file except `LlmCalls` is written as `<file>.part` and renamed when it is complete. A file that fails does not stop the others.
4. `Meta` is the last file of the match. A folder without it holds a save that did not finish.
5. A finished match gets its row in `SessionLog`.

Before the first file, the free space of the drive is compared with an estimate: 50 MB, plus 700 B per row of `Ticks`, 200 B per event, 500 B per shot, 250 B per row of `Input`, 40 B per mouse report and 1,500 B per pose sample. When the space is too small and the drive of the user profile has more, or when the folder or `Ticks` cannot be written, all files of the match go to a spare folder in the user profile:

```text
%USERPROFILE%\AppData\LocalLow\DefaultCompany\Lead Rush II\Data\Logs\<category>\adhoc_<operator>_<run>\match_01_adhoc
```

A match in the spare folder has no row in `SessionLog`. The HLI tools do not search this folder, and the Turing test reads it only when it is given as the custom folder.

When the folder of an Experiments session cannot be made at START EXPERIMENT, the whole session goes to `...\Data\Logs\Experiments\<session>_<operator>_<run>` in the user profile, with `SessionLog` and `Ratings`, and the banner at its end names the folder.

`Meta.saveErrors` lists what went wrong. It is empty when everything was written:

| Entry | Meaning |
|---|---|
| `<kind>: <exception type>` | this file (or the `folder`) could not be written, for example `Keys: IOException` |
| `Pose: <n> pieces lost` | this number of pose chunks could not be compressed and is missing in the pose log |
| `the drive of the game is full` | the free space was below the estimate, and the drive of the user profile had more |
| `the folder of the game cannot be written, saved in the user profile` | the match folder could not be created, so the spare folder was used from the start |
| `moved to the user profile` | the save began again in the spare folder |

When the disk refuses a write, the half file is deleted, so that it does not take the room of the files after it. A `.part` file that remains comes from another error or from a process that was stopped during the save. The full message with its path is only in `Player.log`. A failure of `Meta` itself or of the row in `SessionLog` comes too late for `saveErrors` and is shown only on the saving screen and in `Player.log`.

`Meta.counts` holds the number of collected rows (`ticks`, `events`, `flicks`, `recoilShots`, `targetTicks`), and `Meta.files` the number of written rows per file (samples for `Pose`, lines for `LlmCalls`). A reply of a language model that arrives after the save of a finished match is appended to `LlmCalls`, so this file may hold more lines than `Meta.files` states.

The saving screen (`SAVING EXPERIMENT TELEMETRY`) stays for at least 0.55 s, and the end screen of the match waits for it. When something failed, it shows `NOT EVERYTHING WAS SAVED` with the entries for 6 s. When the save could not begin, it shows `SAVE FAILED · THIS MATCH IS NOT ON DISK (SEE PLAYER.LOG)`. When the game is closed during a save, the process waits for the files for up to 30 s.

## Unfinished matches

A match that is left before its end is saved as well and marked as unfinished, provided that at least 20 s of match time have passed. A shorter match leaves nothing. An unfinished match differs from a finished one as follows:

- Its folder is `<match folder>_unfinished`, or `<dir>/match_unfinished` with a log folder on the command line.
- `Meta` holds `completed: false` and the reason in `endReason`.
- Its last event is `MATCH_STATE` with `Left` in `weapon` and `reason=<endReason>` in `extra`.
- It has no row in `SessionLog`.

| `endReason` | `completed` | Cause |
|---|---|---|
| `time_limit`, `sudden_death`, `score_limit` | `true` | the rules of the match |
| `ended_early` | `true` | a script ended the match, for example a bench |
| `ended` | `true` | the match manager was already gone, so the cause is not known |
| `restart`, `quit_to_menu`, `quit` | `false` | the match was restarted, left for the menu, or left by closing the game |
| `session_aborted` | `false` | the Experiments session was aborted |
| `scene_unloaded` | `false` | the scene was unloaded in another way |

A match whose end was reached in the same frame in which it was left counts as finished. The loader raises `UnfinishedMatch` for an unfinished match unless it is called with `include_unfinished=True`, and the HLI tools and the Turing test pass over it. A scripted run keeps an unfinished match only when a log folder is given on the command line. A crash or a killed process leaves no log, because the rows are in memory until the save. In an Experiments session, the screen after a quit match states whether it was kept (`THE QUIT MATCH IS KEPT AS UNFINISHED`) or not (`WAS NOT RECORDED`).

## Input, Keys and Mouse

These files exist only for a soldier that is controlled at this PC. They hold the input as it arrived, while `Ticks` holds what the game made of it in a frame.

`Input` has one row per rendered frame from the start to the end of play, also while the player is dead, in a menu or in a pause. In the rows of a living player (`alive` 1), the turn of the view follows from the counts of the mouse and from the stick:

```text
look_yaw_deg   =   mouse_dx_counts * look_deg_per_count + stick_yaw_deg
look_pitch_deg = - mouse_dy_counts * look_deg_per_count + stick_pitch_deg
```

With the setting `InvertY`, the mouse term of the pitch has the opposite sign. Over the 3,952 rows of the living player in a test match, the two sides differ by less than 0.0001 degrees. `look_deg_per_count` is 0 in a frame in which the mouse did not turn the view (dead, in a pause, with a free cursor or with the order wheel open). The one exception is the last frame of a pause that a click on RESUME ends: the view has the mouse back in that frame. The row of the frame in which the player dies still holds the factor of its read, while both turns are 0. While the player is dead, the two columns of the stick keep the value of the last living frame, which is 0 without a gamepad. `shown_fps` and `render_latency_ms` are empty when the frame presenter is not showing.

`Keys` has one row per press or release of a key or button with a function in the game. `action` is the name of the binding, or `MoveUp`, `MoveDown`, `MoveLeft`, `MoveRight`, `Pause` (Escape), `Scoreboard` (Tab), `GrenadeAlt` (left Alt), `Chat` (T), `FullMap` (M) and `OrderWheel` (V). A step of the mouse wheel is one row `NextWeapon` with the control `scroll` and `down` 1, without a release. A key that is held when play begins gets a press. When the bindings change during a match, open presses are closed by a release with an empty `control`. Nothing is written while a chat line is typed, so the line cannot be read back from the file.

`Mouse` has one row per report of the mouse with movement or with a change of a button. `dx_counts` and `dy_counts` are the counts of the device: `dx_counts` > 0 is a movement to the right, and `dy_counts` > 0 a movement away from the player, which turns the view up. `buttons` is a mask of the held buttons (1 left, 2 right, 4 middle, 8 back, 16 forward). By default, the Input System of Unity merges the reports that arrive between two frames. A player build switches this merging off during a recorded match, so every report keeps its own time, and the game reads the same sum as before. In the editor, the merging stays on.

## Pose log

`Pose_<tag>.lr2p` holds every soldier as drawn: the world pose of the root, the world pose and vertical field of view of the eye camera, and the local position, the local rotation and the active state of every transform of the body and its equipment (273 to 305 transforms in the test matches). The values are the exact 32-bit floats of the game. Effects that live for a moment are left out (`[LR2_*`, `Barrel Heat Glow`, `B329 rebar`, `HeldGrenadeVisual`, `Lens Glass`).

The default rate is 60 samples per second and soldier (setting `PoseHz`; 0 takes every rendered frame, and the maximum is 240). Samples are taken on rendered frames only, and the frame in which a match ends always has one. The setting `RecordPoses` is on by default and has no menu row. `-lr2NoPoses` switches the pose log off for one run, and `-lr2PoseHz N` sets its rate. The HLI bench passes `-lr2NoPoses`. Without poses, `Meta.poseFile` is empty.

The file is binary and little-endian. It starts with the four letters `LR2P`, the version as a 16-bit number (2), the length of a JSON text in bytes, and this text in UTF-8, which names the `Ticks` file, the rate, the build, the scene and the soldiers. Records follow, and each begins with one byte for its kind. Numbers without a stated type are 32-bit integers:

| Record | Content |
|---|---|
| 1, table | `participant_id`, segment, number of transforms *n*, and for each transform the length of its path (16 bits), the path in UTF-8 and the index of its parent (-1 for the root). A new table with the next segment number follows when the transforms of a soldier change |
| 2, chunk | `participant_id`, segment, number of samples (at most 240), words per sample, `match_time` of the first and the last sample (32-bit floats), length of the data before and after compression, CRC32 of the data before compression, and the compressed data |
| 255, end | no content; a file without this record was cut short |

A path joins the names of the transforms with `/`, and `#k` marks the *k*-th further sibling of the same name. A sample consists of 32-bit words: `match_time`; position (3 words) and rotation (4 words, x, y, z, w) of the root; position (3) and rotation (4) of the eye camera and its vertical field of view, all 0 without a camera; the flags (1 alive, 2 camera, 4 first-person body); local position (3) and local rotation (4) of every transform except the root, in the order of the table; and one bit per transform, which is set when the transform is active. These are 17 + 7 (*n* - 1) words plus one word for every 32 transforms or part of them.

Before the compression (Deflate without a header), each word is replaced by the difference of its bits from the sample before (modulo 2^32, zigzag-coded), and the bytes are sorted by word, then by their place in the word, then by sample. The first sample of a chunk keeps its bits, so every chunk can be read alone. Version 1 used XOR in place of the difference and chunks of 60 samples.

## Meta, build stamp and privacy

`Meta_<tag>.json` holds what cannot be read from the rows:

| Group | Members |
|---|---|
| Identity | `schemaVersion`, `sessionId`, `runId`, `matchIndex`, `conditionTag`, `label`, `logCategory`, `scene`, `mode`, `llmMode`, `blind`, `operatorName` |
| Outcome and time | `completed`, `endReason`, `startedUtc`, `endedUtc`, `durationSeconds` (match time), `realSeconds`, `pausedSeconds`, `pauseCount`, `result` |
| Sampling and files | `sampleHz`, `sampleMode`, `measuredSampleHz`, `queueBacked`, `ticksFile`, `poseFile`, `counts`, `files`, `saveErrors`, `recorderCost`, `frameDelivery` |
| Build and launch | `buildVersion`, `unityVersion`, `build`, `run`, `commandLine` |
| Rules and soldiers | `rules`, `actorsAtStart`, `actors`, `weapons`, `botProfile`, `botNumbers`, `botThrottle`, `bounds`, and `aimLab` in Aim Lab |
| Player and machine | `inputSettings`, `input`, `audio`, `display`, `presenter`, `graphics` |
| Switches, settings, weather | `gunplayFlags`, `settingsStart`, `settingsChanged`, `debugHudSettings`, `weather` |

`inputSettings` holds the sensitivity, the ADS multiplier, the field of view and `invertY` at the start of play. A change during the match is in `settingsChanged` and in the event `SETTING_CHANGED`. `botProfile` holds the fitted behavior file of the bots with its SHA-256, and `botNumbers` the values of the skill levels and behavior profiles that the bots of this match played with. A part of `Meta` that cannot be read is `{}`, and `Player.log` names it once.

The build stamp names the source of a build, since the version number alone stays the same for many builds. Before every player build, [`LR2BuildStamp.cs`](../Assets/LR2/Editor/LR2BuildStamp.cs) writes `Assets/LR2/Resources/LR2/LR2BuildStamp.json`, which git ignores. A build does not fail for its stamp. `Meta.build` holds these values and what the running program states about itself:

| Member | Meaning |
|---|---|
| `commit`, `branch` | the commit that was checked out |
| `dirty`, `untracked` | whether `Assets`, `Packages` or `ProjectSettings` differed from the commit, and the number of new files in them |
| `diffHash` | SHA-1 of these differences and new files, empty without any |
| `ignoredCodeHash` | SHA-1 of the scripts under `Assets` that git ignores (purchased packages). Two builds with the same `commit`, `diffHash` and `ignoredCodeHash` come from the same code |
| `builtUtc`, `guid`, `unity`, `edition`, `bundleVersion` | time of the build, a random identifier of its own, Unity version, edition, version number |
| `stamped`, `stampMatchesRunningCode` | whether a stamp was found, and whether it belongs to the running code (`false` in the editor) |
| `runtimeEdition`, `version`, `buildGuid`, `isEditor`, `isBatchMode`, `developmentBuild`, `scriptingBackend`, `runtime` | values of the running program |

`Meta.run` describes the launch: `launchId`, `matchOrdinalInLaunch`, `secondsSinceLaunch`, `automationReason` (the flag that makes it a scripted run, or `batchmode`; `null` when a person plays) and `plainLaunch` (`true` without a script and without any `-lr2` switch).

A log is written so that it can be passed on. In the command line, in the text settings and in the device names, the user folder, the Windows user name and the machine name are replaced by `%USERPROFILE%`, `%USERNAME%` and `%COMPUTERNAME%`. In the command line, the value of a flag becomes `***` when the flag or the value looks like a key, a token or a password, and when the flag names a serial number, an e-mail address, a user name, or the name or address of a network match. `settingsStart` leaves out the player name, `saveErrors` holds no paths, and the build stamp holds no user, machine or path. Four kinds of personal data remain: the player name of the game (in `operatorName`, `actors`, `result`, `display_name`, `SessionInfo` and the names of folders and files), the hardware list in `SessionInfo`, the device names in `Meta.input`, and the requests and replies in `LlmCalls`.

## Units and sign conventions

| Columns | Unit | Convention |
|---|---|---|
| `match_time`, `real_time_s`, `*_age_s`, `*_rtt_s`, `dt_*`, `*_window_s` | s | `incoming_hit_age_s` = -1 before the first hit |
| `frame_dt_ms`, `render_latency_ms` | ms | |
| `pos_*`, `eye_*`, `*_dist*`, `wall_clear_*`, `radius_m` | m | world axes; `nearest_enemy_dist` = -1 without an enemy, `crosshair_ray_dist` = -1 when nothing is hit within 100 m, `near_cover_dist` at most 12 m, `wall_clear_*` at most 15 m |
| `vel_*`, `speed` | m/s | `speed` is horizontal in `Ticks` and holds all three axes in `Targets` |
| `yaw`, `pitch`, `cam_*`, `aim_yaw`, `aim_pitch` | degrees | yaw grows to the right, pitch grows **downward** |
| `raw_look_dx`, `raw_look_dy` | degrees | the turn that the player or bot asks for: > 0 to the right, > 0 **downward** |
| `recoil_dx`, `recoil_dy` | degrees | recoil pattern plus view kick plus flinch; `recoil_dy` < 0 is a climb of the view |
| `err_yaw_deg`, `err_pitch_deg` | degrees | view against the chest of the target: > 0 the view is to the right of it, > 0 the view is **above** it |
| `aim_err_yaw_deg`, `aim_err_pitch_deg` | degrees | the same for the line of the gun; empty without a target |
| `sight_off_yaw_deg`, `sight_off_pitch_deg` | degrees | line of the gun minus view; pitch > 0 is lower than the view |
| `recoil_kick_pitch`, `raw_pulldown_pitch`, `net_pitch_drift`, `yaw_weave` | degrees | sums since the shot before in the same burst (a gap of more than 0.36 s begins a new burst); `raw_pulldown_pitch` > 0 pulls down, `net_pitch_drift` is the sum of the first two, `yaw_weave` the sum of the absolute yaw steps |
| `post_*` in `Recoil` | degrees | the same sums over the window after the shot |
| `ang_vel_*`, `peak_ang_vel` | degrees/s | |
| `incoming_hit_rel_yaw` | degrees | > 0 the attacker is to the right |
| `lean` | -1 to 1 | < 0 to the left |
| `move_x`, `move_y` | -1 to 1 | > 0 to the right, > 0 forward; `raw_wasd_*` hold the same values |
| `mouse_d*_counts`, `dx_counts`, `dy_counts` | counts | sign of the device: x > 0 to the right, y > 0 away from the player, which turns the view up |
| `*_pct` | percent | 0 to 100 |
| `*_duty`, `aim_blend`, `ads_eased`, `reload_progress` | share | 0 to 1 |
| `hp`, `armor`, `damage*` | points | |
| `chest_los_mask`, `head_los_mask`, `on_screen_mask` | bit mask | bit `participant_id - 1` |
| `participant_id`, `actor_id`, `*target_id` | number | soldiers from 1, drones from 1001, 0 = none |

`has_visible_enemy` and the columns that belong to it use the rules of schema 5 (85 m, field of view of the setting). The masks and the columns of the aim target reach 260 m. In the rows of a dead soldier, look, recoil, buttons and perception are 0, `nearest_enemy_dist`, `near_cover_dist` and `crosshair_ray_dist` are -1, and the errors and the distance of the aim target are empty.

## Loader, checks and tests

**Loader.** `telemetry_schema.load_match(<match folder>)` returns the tables `ticks`, `events`, `flicks`, `recoil` and `summary` with the meaning of schema 7, together with `meta`, `schema`, `gate` and `notes` (what was repaired and what could not be). `load_rows` returns the same as rows of text, `load_input`, `load_keys` and `load_mouse` read the three input files, and `headers(<kind>, <version>)` gives the exact header of a file.

**Validator.** [`validate_telemetry_schema.py`](../Tools/validate_telemetry_schema.py) checks matches of every schema and changes nothing:

```powershell
# one match, one session or any folder above them
py -3 Tools/validate_telemetry_schema.py "Data/Logs/Skirmish/<adhoc folder>"

# Skirmish, Experiments and AIvsAI, here or in another copy of the game
py -3 Tools/validate_telemetry_schema.py --all
py -3 Tools/validate_telemetry_schema.py --all --logs-root "H:/Unity Projects/Builds/Lead Rush 2/Data/Logs"
```

It prints one line per match, the errors, and a line that starts with `PASS` or `FAILED`; the exit code is 1 when there is any error. For every schema it checks the exact headers, the width and number of the rows, the members of `Meta` and the session files. With `--all`, a missing category folder is an error. `--check-poses` adds the header of the pose logs of schemas 5 and 6. A match of schema 7 is also checked against itself:

- `Meta`: `completed` agrees with the name of the folder, the build stamp is there, `saveErrors` is empty, no `.part` file is left, and every file holds the number of rows that `Meta.files` states. A folder with data and without `Meta` is an error.
- `Ticks`: `match_time` and `frame` never go back, each soldier has one row per frame, and the rows of the dead hold no input and no perception.
- `Events`, `Recoil`, `Summary`: every hit of a gun has a `SHOT` of the same soldier in the same frame, every shot has its row in `Recoil`, and kills, deaths, shots and hits agree with `Summary` (a flag capture adds 3 kills that have no `KILL` event).
- `Input`, `Keys`, `Mouse`: all three files exist when a person played, `Input` leaves out no frame, presses and releases of an action alternate, and the sums of `Mouse` and `Input` agree within 1 % of the travel or 5 counts.
- `Pose`: every chunk can be decoded, the file belongs to this `Ticks` file, and at least 99.5 % of the pose times are times of `Ticks`.

**Pose reader.** [`lr2p_read.py`](../Tools/lr2p/lr2p_read.py) decodes a pose log outside Unity, checks every chunk against its CRC, and reports the rate, the size and, with `--ticks`, the distance between the root and the position in `Ticks`. Its exit code is 1 when the file is cut short, damaged, or when the `Ticks` file belongs to another match: 95 % of the distances must be under 0.05 m.

```powershell
python -I Tools/lr2p/lr2p_read.py <folder>/Pose_<tag>.lr2p --ticks <folder>/Ticks_<tag>.csv [--json <out.json>]
```

**Unit tests.** `py -3 -m unittest discover -s Tools/tests` tests the headers (also against the source of the recorder), the loader, the analysis of key presses, the pose reader with the `Ticks` of another match, the flags of the bench script against the code of the game, the choice of new recordings for the HLI, and the validator with one damaged match per check. The tests make their matches in a temporary folder and read no log.

**Input probe.** [`LR2InputProbe.cs`](../Assets/LR2/Runtime/World/LR2InputProbe.cs) (Research edition) plays a match with a simulated mouse and keyboard, so that `Input`, `Keys` and `Mouse` can be compared with what was sent. It sends one mouse report per ms, clicks of 60 to 200 ms, aiming, walking, jumps, reloads, grenades and the scoreboard. It is made for a run without a window, and it counts as a scripted run.

| Flag | Effect |
|---|---|
| `-lr2InputProbe <s>` | drives the local player for this time (20 s when no number follows) |
| `-lr2InputProbeScene <scene>` | loads this map first, with the player and four Human bots of difficulty 3 in a free-for-all of 900 s |
| `-lr2InputProbeScore <n>` | score limit of that match (default 999) |
| `-lr2InputProbeThen end\|menu\|restart\|quit` | what happens afterwards; `end` (default) ends the match, the other three leave it unfinished |
| `-lr2InputProbePause <s>` | pauses the match twice for 1 s, each time this long after play began or went on; Esc ends the first pause, a click on RESUME the second |
| `-lr2TelemetryOut <dir>` | folder of the match log |
| `-lr2OutDir <dir>` | folder of `inputprobe.txt` (default `Logs`): number of reports, sums of the counts, number of key and button changes |

```powershell
& "<build>/Lead Rush II.exe" -batchmode -lr2InputProbe 40 -lr2InputProbeScene LR2_Saltworks -lr2InputProbeScore 4 -lr2TelemetryOut "<dir>/tel" -lr2OutDir "<dir>" -lr2Mute -logFile "<dir>/player.log"
```

In the test of the build of commit `80cd3157`, the probe sent 39,321 mouse reports with sums of -229 and 1,406 counts and 188 changes of keys and buttons within 40 s. `Mouse` holds the same 39,321 movements with the same sums and 107 more rows for the mouse buttons. `Keys` holds the 188 changes and two releases of buttons that were held when the probe stopped.

[Recording human matches](TOOLING.md#recording-human-matches-for-the-hli-and-the-turing-test) lists the conditions for a match that serves the HLI and the Turing test.

## Older schemas

Columns were only added, always at the end of a table:

| Schema | Written | Samples per second | `Ticks` | `Events` | `Flicks` | `Recoil` | `Summary` | New in `Meta` and files |
|---|---|---|---:|---:|---:|---:|---:|---|
| 2 | from 2026-11-24 | 20 (60 in the archived matches) | 51 | 19 | 20 | 20 | 26 | |
| 3 | from 2026-11-29 | 20 | 61 | 19 | 20 | 20 | 26 | `measuredSampleHz` |
| 4 | from 2026-12-02 | 20 | 68 | 19 | 20 | 20 | 31 | `logCategory`, `debugHudSettings` |
| 5 | from 2026-12-06 (committed on 2026-12-10), up to Alpha 1.5 | every frame | 71 | 19 | 20 | 20 | 31 | `operatorName`, `targetTicks`, `Targets` (19 columns), pose log from build 12.12.26.1 |
| 6 | 2026-12-21, Alpha 1.6 only | every frame | 91 | 19 | 20 | 30 | 31 | `buildVersion`, `unityVersion`, `ticksFile`, `poseFile`, `graphics`, `gunplayFlags` |
| 7 | from 2026-12-21 | every frame | 120 | 21 | 21 | 62 | 31 | `Input` (29), `Keys` (10), `Mouse` (5) and the other members of `Meta` |

The rates are the defaults; the rate of a match is in its `Meta`.

**Schema 5** changed its events while it was in use. From 2026-12-10 on, a shot at a soldier with spawn protection is a `SHIELD_BLOCK` in place of a `HIT` with 0 damage. From build 12.11.26.5 on, `SHOT` holds the end of the shot (`end=x;y;z` in `extra`), `GRENADE_THROW` the velocity (`vel=x;y;z`), the damage of a blast is a `HIT` with the weapon `FragGrenade` or `Explosion` and the extra `blast` (before that, with the name of the thrower's gun), and `GRENADE_EXPLODE` and `EXPLOSION` hold the place and radius of a blast.

**Schema 6** has different meanings under the same names: `err_*` is measured against the line of the gun, `recoil_dx` and `recoil_dy` lack the flinch, the sums in `Recoil` cover the time after the shot, visibility uses the current field of view of the camera and 260 m, and `Flicks` is found in the look input in place of the view. It exists only in the bot recording `TOKEYFIT_1221_v6` and in matches played with Alpha 1.6.

Schemas 2 to 6 share these faults:

- The rows of a dead soldier repeat the last input before the death. Up to schema 5, they still hold perception as well.
- `hit_target` in `Recoil` stands on the shot before the one that hit.
- The hits in `Summary` include the hits of the knife, and up to schema 5 the blasts as well. A blast from before build 12.11.26.5 carries the name of a gun and cannot be told from its hits.
- A match that ended on its score lacks its last `SHOT`, `KILL` and `DEATH`.
- A match that was left early was not saved at all.
- `match_time` has 3 decimals.
- In schema 5, rows were also written during a pause, with a `match_time` that stands still. None of the 98 archived matches of schema 5 holds such rows.

The loader repairs what the files allow:

| Schema | Repair |
|---|---|
| 2 to 6 | input and perception of dead soldiers are cleared, `hit_target` is taken from the events, and `Summary` counts hits of guns only |
| 2 to 5 | `Recoil` gets `match_time`, `dist_m` and `dt_since_prev_shot`; `TARGET_ACQUIRED` of dead soldiers is dropped |
| 6 | the flinch is added back, the aim errors are turned from the line of the gun to the view, visibility is limited to 85 m where it follows from the logged distance, flicks that began while the soldier was dead are dropped, and the sums and bursts of `Recoil` are built again from `Ticks` |

The field of view behind the visibility of schema 6 cannot be repaired. The loader marks these matches with `gate: live_fov`, and they stay out of human reference sets.
