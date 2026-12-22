# Turing tab: Replay Studio (12-11)

The Replay Studio provides two ways to watch recorded matches, next to the existing blind Turing study.
Both are in **Play → Spectate → Turing**, on the tab's toolbar.

## WATCH MATCH

**WATCH MATCH** plays the log match picked in *SOURCE MATCH LOG*, start to end. Every soldier is replayed from the log, the player and every bot included.

The viewer watches with the normal spectator camera:

| Key | What it does |
|---|---|
| Mouse buttons / arrow keys | Follow anyone |
| V | Switch eye / chase / free view |
| F | Free-fly (WASD, Q/E, Shift) |
| Space | Auto director |

The viewer adds playback controls:

| Key | What it does |
|---|---|
| K | Pause |
| J / L | Back / forward 10 s |
| , / . | Slower / faster (0.25x to 4x) |
| Home | Restart |
| Click the bar | Jump to that point |

Hit markers and kill skulls are shown for the soldier whose eye view is being watched (this option can be turned off). Nothing is recorded during viewing.

WATCH MATCH uses the viewer rows of the Replay Studio settings (below): start view, whether the camera stays on the player or the auto director cuts to kills, start speed, and hit markers.

## SIDE-BY-SIDE

Each showcase takes one of the player's recorded matches and puts the player and one bot from that same match side by side, with A on the left and B on the right. Both sides are replays of the same match, so nothing about "replay vs live" identifies a side. The only difference is how each one played.

When the clip ends, the decision panel docks at the bottom of the screen and the same clip replays from its start, as often as needed, until the viewer picks (or it freezes on its last frame, if set). F8 opens the panel early. The results show how many times each showcase replayed. The answers come at the end (or after each pick, if set), with the score and a CSV in `Logs/TuringTests/SideBySide/`. A `.config.json` next to the CSV records the settings used.

The following keys apply during a showcase:

| Key | What it does |
|---|---|
| 1 / 2 | Hear the left / right side |
| F8 | Decide now |
| A / D or arrows | Pick left / right |
| Numpad 1-5 | Confidence |
| Enter | Submit (and go on after an answer) |
| Esc | Pause menu; quitting there saves the results so far |

## Replay Studio settings

**SIDE-BY-SIDE** opens the settings dialog. Every setting is saved when it is changed. RESET TO DEFAULTS restores all of them.

**What is shown**

| Setting | Choices | Default |
|---|---|---|
| Showcases | 1-30 | 18 |
| Length of each | 15 s to 30 min | 90 s |
| Longer than a match | stop at the match end, or go on in another match with the same kind of bot | stop |
| Bots shown | all, human-like only, human-like + LLM, LLM only, dumb only | all |
| Sessions | all, or one session folder (for example `6_Tokey_nda4`) | all |
| Moments | all, one by one (gunfight → calm → intense); gunfights; intense; calm / slow; busiest; match start; random | all, one by one |
| Moment must fit | both sides at once, or either side | both sides |
| Max per match | 1-6 or no limit | 2 |
| Human's side | random, always left, always right | random |

**How it looks**

| Setting | Choices | Default |
|---|---|---|
| View | through their eyes, or a chase camera behind each | eyes |
| Crosshair dot | on / off | on |
| Hit markers | on / off, per side (kill marks use the skull colours) | off |
| Name tags | hidden (Subject_N) or real names | hidden |
| Audio starts on | left / right | left |
| Playback speed | 0.5x to 2x | 1x |
| Moment name | shown in the banner, or hidden | shown |

**Judging**

| Setting | Choices | Default |
|---|---|---|
| Answers shown | at the end, or after each pick | at the end |
| Confidence | ask 1-5, or do not ask | ask |
| Decision timer | none, or 10-120 s; no pick in time counts as unanswered | none |
| When the clip ends | replay the same clip until the viewer picks, or freeze on its last frame | replay |
| F8 (decide early) | freezes the clip, or the clip keeps playing | freezes |

**Watch match (full replay)**

| Setting | Choices | Default |
|---|---|---|
| Start view | chase, eye, free cam | eye |
| Camera | stay on the human, or auto director | stay on the human |
| Start speed | 0.25x to 4x | 1x |
| Hit markers | on / off | on |

Matches are about 3 minutes long. With "stop at the match end", a 30-minute showcase is cut to its match. With "go on in another match", it continues in the player's other matches, each time with a bot of the same kind (shown as PART k/K). The default 18 × 90 s is about 30 minutes including the picks.

Bots come from the player's matches, so they are the archetypes that the player played against: HumanLike, LLM, or Dumb. TOKEY FIT bots only exist in bench logs with no human in them. Pairing them with the player needs two matches on screen at once, and that is a later step.

## Moments

The developer's request was: "Pick meaningful moments, and moments that are similar for both bot and the player." Every possible clip start (every 0.5 s) is scored for each watched soldier from the logged events:

| Moment | What counts |
|---|---|
| Gunfight | The soldier fires at least twice and hits or gets hit. The fight starts 1-6 s into the clip, so the lead-up shows. |
| Intense | The most combat: hits, kills (x3), damage taken, deaths (x2), grenades, shots (x0.15). |
| Calm / slow | No shots by the soldier (none in the 2 s before either), no damage either way, no death, and no recent respawn. |
| Busiest | The old rule: the most of the soldier's own shots, hits, kills and throws. |

Side by side, the window must fit both soldiers at once (the lower of the two scores), so the viewer compares the human and the bot in the same kind of activity. If no window fits both, it falls back to either side and the banner says "(CLOSEST)". A random window among the good ones (60 % of the best for gunfights, 85 % for intense) keeps repeated showcases from one match apart.

The banner and the CSVs name the moment that the clip shows, which may differ from the moment asked for:
- "GUNFIGHT" is a window of the asked kind.
- "GUNFIGHT (CLOSEST)" fits only one side, or (calm) nothing was calm and the least busy window was taken.
- "BUSIEST (NO GUNFIGHT FOUND)" means that the match had no window of that kind, so the busiest one plays.
- "MATCH START" / "RANDOM" are shown for those settings.

"All, one by one" walks gunfight → calm → intense over the showcases.

## When a clip ends and restarts

- A bar under the banner shows where the clip is. It turns amber, and the clock says **ENDS IN 3, 2, 1**, in the last 3 s. The clock counts real seconds, so at 2x speed it still says 3 when three seconds are left.
- The restart message counts only unpaused time, so it is not missed behind the pause menu or a load hitch.
- When the clip wraps, a short dark flash appears with "CLIP ENDED · REPLAYING FROM THE START · REPLAY n" in the middle of the screen.
- A showcase that goes on in another match shows "PART k / K" the same way.
- The results list and the CSV record how many times each showcase replayed.

## Blind study: recorded bots, moments and loops

The blind study (one soldier per trial, judged human or bot) has three new settings in the left column of the Turing tab:

| Setting | Choices | Default |
|---|---|---|
| Moments | as above | all, one by one |
| Moment name | shown / hidden | shown |
| Bots | **recorded (replayed)** or live | recorded |
| When a clip ends | replays until rated, or ends then rate | replays until rated |

**Why recorded bots.** A live bot cannot be rewound or picked by moment. A bot trial with "recorded" replays a bot of the right kind from a logged match:
- TOKEY FIT comes from the bench runs shipped with the build in `Data/Logs/BotRecordings`. In play build `12.12.26.6`, that folder is `TOKEYFIT_v3i27` (single-run peak 87.39, replicate 82.96; 5-run `v3i27` baseline mean 79.01, SD 4.39). In the repository on 12-14, `Data/Profiles/human_behavior_fit.json` moved to Candidate P (`v3i74` 82.20, `v3i76` 76.65, mean 79.43), pending the next play build. Bench runs do not record pose logs, so these bots replay re-simulated. To ship another run, stage its telemetry folder under `<project>/Data/Logs/BotRecordings/` and rebuild. The build pipeline copies the folder next to the exe and merges, so first delete the old folder from both places. A run that needs no new code can instead be copied straight into the build's `Data/Logs/BotRecordings/` (with its profile into `Data/Profiles/`).
- HumanLike, LLM and Dumb come from the player's own matches.
- The exact kind comes first: bench runs log TOKEY FIT bots as "HumanFitted", while the player's own matches log "HumanLike". TOKEY FIT trials take a bench recording first, Research trials one of the player's matches first. Both kinds run the same fit, so one stands in for the other when a kind has no recording.

Every trial is then a replay, like the human trials. Loops and moments apply the same way to all of them, and "replay vs live" no longer identifies a trial.

- Recordings on the same map and mode as the human log are picked first, then the same mode, then any.
- If some bot type has no recording, that trial plays live and moments and loops are off for the whole session, so trials stay alike. The log records this.
- Each source walks the moment cycle from the same start, so human and bot trials show the same kinds of moment.

**The loop.** The clip replays until it is rated. The verdict card docks in the bottom-right corner without dimming the screen, so the clip stays visible:
- F8 (or RATE NOW) opens it early.
- H hides and shows it (not while a note is being typed).
- The mouse stays free while the card shows, in every camera mode.
- The match clock no longer ends the trial; the top bar counts down the clip instead.
- As a safety measure, if a recording's files are missing, that trial plays on the normal clock; if a replay does not start within 5 s, or the clip is under 1 s, the trial goes straight to the normal rating card.

The ratings CSV gains `loop_passes`, `moment` and `from_recording`.

## Review fixes (12-11 17:00)

A read-only review (3 claude-sonnet-5-5 agents) checked this work before the build. The review found the issues below, and all of them were fixed:

| Found | Fixed |
|---|---|
| TOKEY FIT trials looked only for "HumanFitted" recordings; the player's own matches log "HumanLike" only. Without bench recordings the default session fell back to live bots, with loops and moments off. | The exact kind first, then the other human-like kind; TOKEY FIT prefers the bench recordings. |
| H typed into the notes box also hid the card. | H only works when no text field has focus. |
| In chase or switchable camera modes the spectator camera re-locked the mouse every frame, so the docked card could not be clicked. | The camera leaves the mouse free while the card shows. |
| The trial's rules (1-hour loop clock, score 999, no orbs, 1.5 s respawn) were saved as the player's normal rules for that mode. The Replay Studio did the same. | They are used for that match only; the player's own saved rules are restored immediately. |
| A missing recording left a 1-hour empty trial. | Normal clock, and a 5 s no-replay guard. |
| A clip under 1 s restarted every frame. | It is rated or frozen instead. |
| ENDS IN counted clip seconds, so it ran twice as fast at 2x; the amber bar and the label disagreed at 3.05 s. | Real seconds, one threshold. |
| The restart message could expire unseen while paused. | It counts unpaused time and hides behind the pause menu. |
| Later parts of a long showcase used their planned length for the clock and bar. | Each part writes back its real length when it loads. |
| The CSVs named the asked moment, not the one shown. | They name the moment shown (see Moments). |
| A side-by-side save from before moments lost its "at match start" or "random" choice. | Old saves keep it; bad values reset to "all, one by one". |

## Can a log recreate a match?

A log recreates a match almost completely. `Ticks_*.csv` has one row per soldier per frame (~150 Hz), for the player and every bot. Each row holds:
- position, velocity, yaw and pitch;
- stance, sprint, ADS, lean, slide and reload;
- weapon, ammo, health and armour.

`Events_*.csv` adds shots, hits, kills, respawns, reloads, ADS changes and grenade throws for everyone.

The replayer drives real soldiers from these logs.

The following were fixed on 12-11:
- Crouch and prone are toggle inputs. The replayer used to send the logged state every frame, so a crouched soldier flickered between stances. It now toggles once on a change.
- Slide, lean and weapon switches (for example to the pistol) are now replayed.

The following are logged from build 12.11.26.5 on:
- where each shot ended (`SHOT` extra `end=x;y;z`);
- blast damage as `HIT` rows with weapon `FragGrenade` and extra `blast` (before this they carried the thrower's gun name);
- a `GRENADE_EXPLODE` event;
- the throw velocity vector.

The following are still not logged:
- the map seed and spawn table;
- pickups;
- per-soldier attachments beyond weapon and optic.

None of these change what a viewer sees in a match.

## Pose log: replays show what was drawn (B212, build 12.12.26.1 on)

**Why the old replays looked wrong.** The replayer rebuilt every soldier from the Ticks flags: position, yaw/pitch, stance, ADS, firing. It then ran the soldier's own animation stack on top and teleported the body each frame. Nothing in the logs held bones or animator state, so legs, arms, recoil and hit reactions were re-simulated and not replayed. The cause was missing data and not only a code bug.

**What is recorded now.** With telemetry on, every match also writes `Pose_<idTag>.lr2p` next to `Ticks_<idTag>.csv`. For every soldier, at 60 samples a second (`v12.PoseHz`, `-lr2PoseHz N`, 0 = every frame), it stores:
- the soldier's world position and rotation;
- the eye camera's world pose and vertical FOV;
- the local position and rotation of every other transform under the soldier (~310: driver robot, visible SWAT body, fingers, guns and attachments);
- one active bit per transform;
- the flags alive, camera, and first-person body.

**Lossless and compact.** Values are the raw float32 bits. Each sample is stored as the difference from the one before (wrapping integer difference of the bits, zigzag-coded), byte-plane shuffled and deflated in 4 s chunks with a CRC32. Every step is exactly invertible, so the decoded floats are bit-identical. A new table starts when a soldier's hierarchy changes (a grenade in hand, a gun dropped).

The format was measured on a 60 s Saltworks match with 4 bots (build 12.11.26.11, format v1):
- 3,591 samples per soldier at 59.9 Hz; every chunk decodes and passes its CRC outside Unity (`Tools/lr2p/lr2p_read.py`);
- root position matches the Ticks CSV to 0.5 mm median, which is the CSV's 3-decimal rounding;
- 18.2 MB for the match (1.24 KB per soldier-sample, 7.3x smaller than raw);
- no measurable frame cost: 11.1 ms average frame with poses and 13.8 ms without (run-to-run noise), same p95/p99.

Format v2 (12.12.26.1) uses the integer delta and 4 s chunks instead of XOR and 1 s chunks. A second 60 s, 4-bot Saltworks match in v2 was 15.2 MB (1.0 KB per soldier-sample, 8.6x smaller than raw, 17 % less than v1), with the same 0.5 mm agreement with Ticks. v1 files still load. Most of what is left is the low mantissa bits of ~140 animated bones; LZMA or longer chunks would save another 5-10 % at most.

**Playback.** `PoseReplayDriver` runs last in the frame (after the soldier's animation, the bone mirror, the bodycam and camera shake). It writes the recorded pose back: root, every local transform, active states, and the eye camera pose and FOV. Between samples it interpolates; on a sample it is exact. Where the log has nothing (before a soldier's first sample, a gap over 0.5 s, a transform the replayed body lacks), the re-simulated pose stays.

The playback has four safety checks:
- The header names the Ticks file it was saved with, so a replay never pairs poses with another match.
- A damaged chunk is skipped once with a warning; a truncated file keeps every whole record before the cut.
- The first-person body shift (the bone mirror moves the body 4.5 cm back for whoever is seen in first person) is undone or re-applied for the replay's own view.
- The FOV is converted from the recording's aspect to the replay screen's.

The side-by-side view shows `POSE LOG` or `RE-SIM` and the build in the bottom-left corner. The setting is `usePoseLogs` in the Replay Studio config. The command-line flags are `-lr2NoPoses` (do not record) and `-lr2ReplayNoPoses` (replay the old way).

**Replay check** (`-lr2ReplayCheck <log dir>`, see [TOOLING](../TOOLING.md)). On build `12.12.26.2` with a 60 s, 4-bot Saltworks v2 recording, the replay took the `POSE LOG` path with 4 of 4 soldiers bound and posed in all 8 sampled moments, at 32-49 f/s, with 0 exceptions. `-lr2ReplayNoPoses` ran the same match re-simulated. Compared side by side, the pose path shows the recorded gun hold and sight framing; the re-simulated one differs there. Each soldier's alive flag drops within one sample of the logged KILL event. About 3 of ~311 transforms per soldier have no match at replay; these are effects spawned at runtime.

**Bench matches do not record poses** (`run_hli3_iteration.ps1` passes `-lr2NoPoses`), so HLI scores stay comparable. The `TOKEY FIT` recordings shipped for the Turing study predate B212; they still replay re-simulated until they are re-recorded.

**Check a replay from the command line.** `"Lead Rush II.exe" -lr2ReplayCheck <logs folder> -lr2OutDir <out>` opens WATCH MATCH on the first logged match with a pose log. It alternates eye and chase view, saves a screenshot and a log line every 3 s (path, soldiers bound, soldiers posed), and quits.

## Dec 21 fixes and fresh `BotRecordings`

The Dec 21 pass updated replay fidelity, split-screen parity, two-PC blinding, and shipped bot recordings:

- **Weapon and optic mapping:** `TuringTestSession.MapScopeIndex` maps `TRIJICON`/`ACOG` to index `3` and `AIMPOINT` to index `2` (fixing SVD default ACOG mis-mapping to holographic). `ParseLogMatchInfo` scans `600` tick lines instead of `60`. `TelemetryMatchReplayer` selects the first primary-weapon frame (`slot == 0`), applies mid-clip optic changes when not using pose logs, parses `supp`/`loud` and `;end=x;y;z` from `SHOT.extra`, recognizes `armor_break`, and refills grenades before pulsing `GRENADE_THROW`.
- **Lifecycle and UI:** `TuringTestSession.RestartSession` preserves cached match templates, `AbortSession` deletes empty session folders, and `MainMenuController` clears the completion banner. `TuringTestHUD` tracks `MatchManager.Instance` across restarts, removes the `trialIndex == 0` Practice 1 fallback, and resets `CursorFree`. `GameMenuController` hides `Tab` scoreboard in Side-by-Side and hides the end-of-match overlay during Replay Studio. `ReplayStudio` uses a `36,000 s` match clock and clears `RevealReady` on pair restart. `HUDController.FullMap` ignores `M` while a `TMP_InputField` is focused and guards missing compass templates. `TuringTestTabView` stepper clamps match `SanitizeConfig` (excluding Aim Lab from fallback maps, bot count `1` to `10`, dumb bot difficulty `0` to `4`). Static resets (`SubsystemRegistration`) were added across replay and Turing controllers.
- **Hor+ pose replay:** `PoseReplayDriver` preserves recorded vertical FOV across aspect ratios (matching `LR2Settings.VerticalFov`) and sets dead ragdoll rigidbodies kinematic under pose replay.
- **Side-by-Side dual-camera parity:** `LR2ScopeView` clones PiP `RenderTexture` handles per lens when shared or in Side-by-Side mode and releases clones on destroy. `LR2NeuralLook` subtracts `pixelRect.min` (`_LR2NlRect`) before mask UV lookup on the right pane. `LR2LensRain` skips lens rain in Side-by-Side and fixes the `Gather()` swap-remove index bug. `LR2CollimatedMark` tracks up to `4` windows instead of `1`. `LR2SightMarks` manages a `HashSet<Renderer>` while keeping intermediate RTHandle viewports. `WeaponLaser` aligns laser dots to `-beamDir` in Side-by-Side.
- **Two-PC Turing blinding and stability:** `NetLobby.Write` and `NetPlayer.Write` scrub `order`, `orderText`, and `pilot` bits per recipient for blind playtesters across both `LobbyState` and `LoadMatch`. `NetConsole.DrawTuring` hides round order, proctor bot settings, and `ANSWERS` from blind playtesters, and adds a proctor bot archetype stepper (`TOKEY FIT`, `HUMAN-LIKE`, `DUMB`). `NetSession.OnDisconnected` re-checks `Asking` completion to prevent soft-locks. Default `AddServerBot` archetype changed from `DumbRobotic` to `HumanLike`, and `StudyDefaultRoles` sets proctor bots to `HumanFitted` / `TokeyFit`.
- **Fresh `TOKEYFIT_1221_v6` recordings:** replaced the stale Dec 12 `TOKEYFIT_v3i27` folder with two 90 s schema v6 matches (`LR2_Saltworks` at `87.34 Hz` and `LR2_Deadsector` at `116.65 Hz`) recorded on Unity `7000.0.0b1` with gunplay v2 flags and full `Pose_*.lr2p` logs (`53.6 MB` and `53.0 MB`, `0.4 mm` median root agreement with `Ticks`, `2` segments per bot, `0` non-increasing ticks, `129/129` and `155/155` non-zero `shot_idx = 1` recoil rows). `-lr2ReplayCheck` passed on both `POSE LOG` (`9/9` bound and posed, `105` to `126 f/s`) and `RE-SIM` (`100` to `131 f/s`) paths with `0` exceptions.

