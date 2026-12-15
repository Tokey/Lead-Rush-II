# Lead Rush II: Experimental Data Layout & Telemetry Column Schema (`schemaVersion: 5`)

Lead Rush II is modeled on the InvasionFramerate study logging architecture (`ExperimentPaths.cs`, `ExperimentSession.cs`, `ExperimentTelemetryRecorder.cs`). The game writes all experimental presets, fitted behavior profiles, and zero-stutter match logs into a self-contained external `Data/` folder beside the launched executable (or `<project root>/Data/` in the Unity Editor), rather than inside OS `AppData`.

> The design goal is zero mid-match GC allocations or synchronous disk flushes. Every gameplay tick sample and combat event is recorded into pre-allocated value-struct buffers (`65,536` ticks / `4,096` events / `1,024` flicks / `2,048` recoil shots / `32,768` target samples / `32,768` frame times) and written on a background thread (`Task.Run`) at round end behind the full-screen `SAVING EXPERIMENT TELEMETRY` progress overlay.

---

## 1. External `Data/` Directory Hierarchy (`ExperimentPaths.cs`)

```text
<Lead Rush II.exe dir | Project root>/
└── Data/
    ├── SessionState.csv                        # Next participant/session integer ID + ISO timestamp (committed only when completed)
    ├── Presets/
    │   └── <session_slug>.json                 # Shareable JSON ExperimentSessionConfig presets exported from Experiments tab
    ├── Profiles/
    │   └── human_behavior_fit.json             # Offline fitted human parameters loaded by HumanBehaviorProfileLoader (shared across HumanLike & HumanFitted)
    └── Logs/                                   # Git-ignored participant telemetry, grouped by run category
        ├── Skirmish/adhoc_<timestamp>_<runId>/
        ├── Experiments/<sessionId>_<runId>/
        └── AIvsAI/adhoc_<timestamp>_<runId>/
            ├── SessionInfo_<sessionId>_<runId>.csv   # Hardware, OS, display, input device, LR2Settings & config SHA-256
            ├── SessionLog_<sessionId>_<runId>.csv    # One summary row appended per completed match + frame delivery stats
            ├── Ratings_<sessionId>_<runId>.csv       # Optional 0–100 subjective Blind Turing ratings & notes
            └── match_01_<condition_tag>/             # e.g. match_01_player_h2_d0_l1_f0/
                ├── Ticks_<matchTag>.csv              # Every frame (default) or 60 / 30 / 20 Hz continuous kinematics, mouse/recoil deltas & gaze error (71 cols)
                ├── Events_<matchTag>.csv             # Discrete transitions (TARGET_ACQUIRED, FIRST_SHOT_ON_TARGET, SHOT, HIT, SHIELD_BLOCK, DAMAGE_TAKEN, KILL, DEATH, RELOAD_*, WEAPON_SWITCH, JUMP, SLIDE_IN, GRENADE_*, DRONE_SPAWN, EXPLOSION)
                ├── Flicks_<matchTag>.csv             # Segmented ballistic saccades & casual eye scans (time-to-peak, overshoot)
                ├── Recoil_<matchTag>.csv             # Per-shot burst spray compensation, yaw weave & post-flight hit outcome
                ├── Targets_<matchTag>.csv            # Optional 19-column Aim Lab and seeker drone state
                ├── Summary_<matchTag>.csv            # Per-participant K/D, damage, reloads, LLM orders and category (31 cols)
                ├── Meta_<matchTag>.json              # Schema v5 metadata, operatorName, targetTicks, category, debug HUD settings and frameDelivery audit
                ├── Pose_<matchTag>.lr2p              # Lossless 60 Hz full-body pose log (B212)
                └── LlmCalls_<matchTag>.jsonl         # Optional LLM request/response trace; excludes API keys
```

### Collision & Abandonment Safety
1. `SessionState.csv` has peek-first semantics. `ExperimentPaths.PeekNextSessionId()` reads the next integer ID without incrementing on launch; `AdvanceSessionId()` only commits `completedSessionId + 1` once every match in the queued experiment finishes cleanly. If a participant quits mid-session, `runId` (`4` unambiguous alphanumeric characters) prevents folder collisions.
2. `UniqueFile` deduplicates output files. Every CSV/JSON output passes through `ExperimentPaths.UniqueFile(dir, prefix, idTag, ext)`, which automatically appends `_2`, `_3`, … if a file already exists so that prior participant data is never truncated or overwritten.
3. The rows are self-identifying. Every CSV carries `session_id`, `run_id`, `match_index`, and `condition_tag` (`{player|aivsai}_h{n}_d{n}_l{n}_f{n}`), so `Tools/analyze_experiment_session.py` can ingest mixed folders directly.

---

## 2. Session-Level Index & Audit Files

### `SessionState.csv`
| Column | Type | Description |
|---|---|---|
| `nextSessionId` | `int` | Next sequential integer session counter (starts at `1`) |
| `lastUpdatedIso` | `string` | Local ISO-8601 timestamp when last updated |

### `SessionInfo_<sessionId>_<runId>.csv`
The file is a key-value hardware and configuration audit written once at session start:
- `session.sessionId`, `session.runId`, `session.writtenIso`
- `app.productName`, `app.version`, `app.unityVersion`, `app.platform`, `app.isEditor`, `app.buildGuid`
- `system.os`, `system.cpu`, `system.cpuCount`, `system.memoryMB`, `system.gpu`, `system.gpuApi`, `system.gpuMemoryMB`
- `display.width`, `display.height`, `display.fullScreenMode`, `display.refreshHz`, `display.dpi`, `quality.level`, `quality.vSyncCount`
- `input.mouse`, `input.keyboard`
- `lr2.playerName`, `lr2.mouseSensitivity`, `lr2.adsSensitivityMult`, `lr2.fov`, `lr2.invertY`, `lr2.upscalerMode`, `lr2.recordTelemetry`
- `config.sessionSha256`, `config.sessionBytes` (SHA-256 digest of `ExperimentSessionConfig` JSON for exact protocol verification)

### `SessionLog_<sessionId>_<runId>.csv`
One row is appended atomically at the end of each match (`21` columns):
`session_id`, `run_id`, `match_index`, `condition_tag`, `label`, `map`, `mode`, `blind_mode`, `duration_s`, `alpha_score`, `bravo_score`, `human_kills`, `human_deaths`, `human_acc_pct`, `human_hs_pct`, `frame_count`, `avg_frame_ms`, `p95_frame_ms`, `p99_frame_ms`, `slow_frames_33ms`, `written_iso`

### `Ratings_<sessionId>_<runId>.csv`
A row is appended when **Prompt Human Rating** is enabled in the Experiments tab (`8` columns):
`session_id`, `run_id`, `queue_idx`, `match_idx`, `label`, `condition`, `rating_0_100`, `note`
*(Note, `queue_idx` is the execution order that matches the `match_0N_*` folders; `match_idx` & `label` reflect the blinded schedule.)*

---

## 3. Per-Match Telemetry Tables (`ExperimentTelemetryRecorder.cs`)

> The sampling cadence is selectable in the Experiments tab as **`1:1 FPS`** (one sample per game frame, the default, `sampleHz: 0` in `Meta_*.json`), **`60 Hz`**, **`30 Hz`**, or **`20 Hz`**. At a fixed rate `ExperimentTelemetryRecorder` uses cumulative deadline stepping (`_nextSampleAt += _sampleInterval`) to prevent frame-tail drift and exports the true observed cadence in `Meta_*.json` (`measuredSampleHz`). Between ticks, `SoldierController` reports lossless per-frame voluntary look deltas (`raw_look_dx/dy`) vs. procedural recoil kick (`recoil_dx/dy`).

### A. `Ticks_*.csv` (`71` Columns; schema 5 appends three fields to schema 4)
| # | Column | Unit / Values | Meaning |
|---:|---|---|---|
| 1–4 | `session_id, run_id, match_index, condition_tag` | string/int | Session identity & condition descriptor (`player_h2_d0_l1_f0`) |
| 5 | `match_time` | `s` | Seconds elapsed since match start |
| 6–8 | `participant_id, display_name, is_human` | `int, str, 0\|1` | Combatant actor index, callsign/gamertag, `1` for local player |
| 9–11 | `archetype, difficulty, team` | enum, `0..4`, enum | `HumanLike`, `DumbRobotic`, `LlmEnhanced`, `HumanFitted` & tier (`0..4`) |
| 12 | `alive` | `0\|1` | Whether combatant is alive on this sample |
| 13–15 | `pos_x, pos_y, pos_z` | `m` | World position in active arena |
| 16–19 | `vel_x, vel_y, vel_z, speed` | `m/s` | Instantaneous world velocity components & horizontal/3D speed |
| 20–21 | `yaw, pitch` | `deg` | View orientation (camera pitch grows downward: `+pitch` = looking down, negative = looking up) |
| 22–23 | `raw_look_dx, raw_look_dy` | `deg` | Summed voluntary mouse / bot-input rotation deltas since last tick (`+dx` = turn right; **`+raw_look_dy` = downward look step**, matching `pitch` sign and opposite negative recoil kick) |
| 24–25 | `recoil_dx, recoil_dy` | `deg` | Summed weapon recoil kick injected into view orientation since last tick (`recoil_dy < 0` = upward climb) |
| 26–27 | `ang_vel_yaw, ang_vel_pitch` | `deg/s` | Instantaneous angular velocity of view orientation over actual sample `dt` |
| 28–29 | `move_x, move_y` | `-1..+1` | Strafe (`move_x` `L/R`) and forward/back (`move_y`) smoothed locomotion inputs |
| 30–34 | `is_sprinting, is_crouching, is_proning, is_aiming, aim_blend` | `0\|1`, `0..1` | Movement stance, ADS active bit, and continuous ADS blend weight |
| 35–38 | `lean, is_firing, is_reloading, weapon` | `deg/unit`, `0\|1`, str | Procedural lean (`-1..+1`), trigger state, reload active state, equipped gun ID |
| 39–41 | `ammo_mag, hp, armor` | int, pts, pts | Current magazine rounds, health, and body armour |
| 42 | `has_visible_enemy` | `0\|1` | `1` if any hostile has unobstructed line-of-sight **inside front-hemisphere FOV** (and matches bot perception when engaging) |
| 43 | `nearest_enemy_dist` | `m` | Euclidean distance to nearest in-FOV visible (or tracked) hostile |
| 44–46 | `err_yaw_deg, err_pitch_deg, err_total_deg` | `deg` | Crosshair angular offset measured to **target `ChestPosition`** (`err_yaw > 0` right of chest, `err_pitch > 0` above chest) |
| 47 | `enemy_vel_lat` | `m/s` | Signed horizontal screen-plane velocity of target relative to shooter velocity (`+` = moving right across crosshair) |
| 48 | `near_cover_dist` | `m` | Distance to nearest tagged `CoverPoint` (`2.5 m` cover-proximity threshold) |
| 49–50 | `bot_goal, bot_order` | enum | `TacticalBotBrain` active goal (`Engage`, `SeekCover`, `Flank`, `Resupply`, …) and active LLM `BotOrder` |
| 51 | `is_flicking` | `0\|1` | `1` while ballistic saccade detector is inside an active flick |
| 52 | `has_los_360` | `0\|1` | `1` if any hostile has unobstructed 360-degree line-of-sight regardless of view FOV |
| 53 | `visible_enemy_count` | `int` | Number of alive hostiles with unobstructed in-FOV line-of-sight |
| 54 | `target_id` | `int` | `participant_id` of `nearest` hostile whose `err_*` is logged on this tick (`0` if none) |
| 55 | `target_in_fov` | `0\|1` | `1` if `target_id` is both unobstructed and inside camera/bot FOV cone |
| 56–57 | `is_grounded, is_sliding` | `0\|1` | Authoritative `SoldierMovement.IsGrounded` and active slide state |
| 58–59 | `raw_wasd_x, raw_wasd_y` | `-1..+1` | Raw unsmoothed keyboard `A/D` and `S/W` press state (bots log quantized `moveInput`) |
| 60–61 | `incoming_hit_rel_yaw, incoming_hit_age_s` | `deg, s` | Relative yaw (`±180°`) to last attacker hit on this combatant and seconds elapsed (`-1` if unhit) |
| 62 | `optic` | string | Active scope name, `Iron` for iron sights, or empty when no firearm is held |
| 63 | `virtual_keymask` | bit mask | Bot input state using the same bit assignments as the debug HUD input keycaps |
| 64 | `bot_planned_action` | string | Current bot goal and active micro-action, separated by `/` |
| 65–66 | `llm_mode, llm_last_rtt_s` | enum, `s` | Configured LLM integration mode and most recent response time for the controlling commander |
| 67–68 | `kills, deaths` | count | Cumulative combatant kill and death totals at this sample |
| 69–71 | `crosshair_ray_dist, wall_clear_left, wall_clear_right` | `m` | Crosshair forward ray distance and left/right wall clearance (`schemaVersion: 5`) |

### B. `Events_*.csv` (`19` Columns)
`session_id, run_id, match_index, condition_tag, match_time, event_type, actor_id, target_id, pos_x, pos_y, pos_z, yaw, pitch, dist_m, err_deg, damage, zone, weapon, extra`
- The core `event_type` values are `TARGET_ACQUIRED` (new FOV-visible enemy locks timestamp), `FIRST_SHOT_ON_TARGET` (`err_deg` = reaction latency `dt`, `dist_m` = range to target chest), `SHOT`, `HIT` (attacker side), `DAMAGE_TAKEN` (victim side: `target_id` = attacker, `err_deg` = signed relative incoming yaw `±180°`, `extra` = HP remaining), `KILL`, `DEATH`, `ADS_IN`/`ADS_OUT`, `CROUCH_IN`/`CROUCH_OUT`, `SPRINT_IN`/`SPRINT_OUT`, `JUMP`, `SLIDE_IN`, `WEAPON_SWITCH`, `RELOAD_START`, `RELOAD_END` (mag increased), `RELOAD_CANCEL` (aborted before mag fill), `RESPAWN`.
- Grenades, drones, explosions, and spawn shields add five event types and extra fields: `GRENADE_THROW` (`yaw`/`pitch` = thrower view at release, `weapon` = `FragGrenade`, `extra` = `left=<grenades remaining>;spd=<release speed m/s>;vel=x;y;z`), `GRENADE_EXPLODE` and `EXPLOSION` (position and radius), `SHOT` (`;end=x;y;z`), `DRONE_SPAWN` (Aim Lab / seeker target: `target_id` = drone id, `dist_m` = radius, `damage` = max HP, `weapon` = `aimlab`/`seeker`), and `SHIELD_BLOCK` (shot absorbed by a spawn shield without damage; `extra` = `spawn_shield`). A shield block is not a `HIT` and no longer adds to hits, headshots, accuracy, assists, or the adaptive tracker. Logs written before Dec 10 counted these as zero-damage `HIT` rows plus a `DAMAGE_TAKEN` row on the victim.

### C. `Flicks_*.csv` (`20` Columns)
`session_id, run_id, match_index, condition_tag, actor_id, is_human, archetype, difficulty, start_t, end_t, duration_s, start_ang_deg, peak_ang_vel, time_to_peak_frac, path_len_deg, straightness_ratio, overshoot_deg, final_err_deg, reaction_latency_s, is_combat`
- `time_to_peak_frac` is the fraction $\in [0, 1]$ of total flick duration at which `peak_ang_vel` occurred (`~0.35` human `2_bqnq` `Beta(1.25, 2.40)`).
- `straightness_ratio` is the chord angle `start_ang_deg / path_len_deg`, which quantifies curved wrist-bow vs. straight robotic interpolation.

### D. `Recoil_*.csv` (`20` Columns)
`session_id, run_id, match_index, condition_tag, actor_id, is_human, archetype, difficulty, burst_id, shot_idx, weapon, is_ads, dt_since_burst_start, recoil_kick_pitch, raw_pulldown_pitch, net_pitch_drift, yaw_weave, err_yaw_deg, err_pitch_deg, hit_target`
- For `raw_pulldown_pitch`, positive (`+deg`) values denote downward mouse compensation opposing upward (`-deg`) weapon kick (`ExperimentTelemetryRecorder` accumulates downward mouse delta during the inter-shot interval; `analyze_experiment_session.py` also chronologically cross-matches `SHOT -> HIT` up to `+0.25 s` so longer-range ballistic flight times register `hit_target=1`).

### E. `Summary_*.csv` (`31` Columns; schema 4 appends five fields)
`session_id, run_id, match_index, condition_tag, participant_id, display_name, is_human, archetype, difficulty, team, kills, deaths, assists, score, kd, shots, hits, acc_pct, headshots, hs_pct, avg_flick_s, avg_react_s, strafe_flips, crouch_duty, ads_duty, sprint_duty, damage_dealt, damage_taken, reloads, llm_orders_received, log_category`

### F. `Meta_*.json` (`schemaVersion: 5`)
The file records match identity, `operatorName`, `targetTicks`, `logCategory`, object-valued `debugHudSettings`, configured vs real sample rate (`sampleHz, measuredSampleHz`), player `inputSettings`, active arena bounds, exact row counts, and `frameDelivery`. Matches also write optional 19-column `Targets_*.csv` (Aim Lab and seeker drones) and lossless 60 Hz `Pose_*.lr2p` pose logs (see [`LOGGING_AND_TELEMETRY.md`](../LOGGING_AND_TELEMETRY.md)):
```json
"frameDelivery": {
  "frameCount": 6414,
  "avgFrameMs": 11.70,
  "p95FrameMs": 14.09,
  "p99FrameMs": 17.69,
  "slowFrames33ms": 18
}
```

---

## 4. Command-Line Telemetry & Bench Flags

| CLI Argument | Scope | Effect |
|---|---|---|
| `-lr2RecordTelemetry` | Player / Editor | Forces `ExperimentTelemetryRecorder` active even outside the Experiments tab |
| `-lr2TelemetryOut <dir>` | Bench CLI | Redirects match CSV/JSON output to `<dir>` (also updates `<parent(dir)>/SessionLog_cli.csv`) |
| `-lr2AimBench -lr2BenchSeconds 75` | `MediaDirector` | Launches AI-vs-AI benchmark run for fixed seconds before flushing telemetry and quitting (`-lr2QuitOnDone`) |
| `-lr2BenchArchetypes Alpha=DumbRobotic,Bravo=HumanLike` | `MediaDirector` | Assigns specific `BotArchetype` values (`HumanLike`, `DumbRobotic`, `LlmEnhanced`, `HumanFitted`) per team |
| `-lr2AlphaDiff <0..3>` / `-lr2BravoDiff <0..3>` | `MediaDirector` | Sets bot difficulty (`0=Recruit`, `1=Regular`, `2=Hardened`, `3=Veteran`) per team |
| `-lr2LlmTeams Alpha` `-lr2LlmMode Commander` | `LLMCommanderConfig` | Enables live Groq planning on designated teams |
