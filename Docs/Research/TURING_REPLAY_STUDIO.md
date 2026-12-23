# Turing tab: Replay Studio (12-11)

The Replay Studio provides two ways to watch recorded matches, next to the existing blind Turing study.
Both are in **Play → Spectate → Turing**, on the tab's toolbar.

This page describes the code of 12-22 (telemetry schema 7, commit `80cd3157`). Facts about older builds and older logs stay in, because matches recorded with them are still replayed.

## Source match

The blind study and WATCH MATCH replay one recorded match, the source match. *SOURCE MATCH LOG* in the left column of the tab shows it as session / match · map. SIDE-BY-SIDE does not use it: a showcase can come from any match of the list below (see its *Sessions* setting).

**The list.** The tab reads every match folder (a folder with a `Meta_*.json`) under `Data/Logs` next to the program, subfolders included. A preset can name one more folder (`customLogsDir`), and the Unity editor also reads the logs of the play build. The match whose Meta file was written last comes first. Up to Alpha 1.6 the matches of session `4_Tokey_3hjH` came first, which were played with older guns.

The list leaves out:

| Left out | Recognised by | Reason |
|---|---|---|
| Unfinished matches | folder name ends in `_unfinished` | The match was left before its end. Schema 7 saves such a match from 20 s of play on (Meta `completed` = false); older schemas did not save it. |
| Bot recordings | `BotRecordings` in the path | Bench runs. A person in them is a seat that nobody plays in. |
| Matches without a person | no row with `is_human` = 1 in `Summary_*.csv` | AI vs AI. |
| Seats nobody played in | `shots` = 0 in the person's row of the Summary | Scripted runs start a match with a player who does nothing. |
| Aim Lab drills | `mode` = `AimLab` in Meta | A drill on drones is no match. |
| Incomplete folders | no `Summary_*.csv` or no `Ticks_*.csv` | There is nothing to replay. |

**A choice by hand.** Without a choice the tab shows the newest match, so a new recording becomes the source by itself. The arrows of *SOURCE MATCH LOG* pick another match. That choice is saved with the settings of the tab and holds, also after a restart of the game, until another match is chosen, RESET is pressed or the folder of the match is gone. RESCAN reads the folders again and keeps the choice. SAVE JSON writes the match on screen into the preset, and LOAD JSON brings it back as a choice by hand. Settings saved by an older build hold the match that the build had picked on its own, and that match is ignored.

**At the start of a study** the tab reads the folders once more. With *MAP: SYNC FROM LOG* the map, the mode and the number of soldiers come from the source match. With *MAP: MANUAL BELOW* the human trials play on the chosen map as well, so it has to be the map of the source match. Live bots get the gun and the sight that the person carries in the first rows of the Ticks (an unknown gun counts as AK-12, an unknown sight as the holographic sight). The summary JSON of the study names the source match (`config.sourceMatchDir`). When the list is empty, a Human bot takes the place of the person in every human trial, the first practice clip is labelled PRACTICE 1/2 · HUMAN-FITTED BOT (NO HUMAN LOG FOUND), and the game log warns that the session has no person to detect.

## WATCH MATCH

**WATCH MATCH** plays the match in *SOURCE MATCH LOG* (see [Source match](#source-match)), start to end. Every soldier is replayed from the log, the player and every bot included.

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

Each showcase takes one of the player's recorded matches and puts the player and one bot from that same match side by side, with A on the left and B on the right. Both sides are replays of the same match, so nothing about "replay vs live" identifies a side. What remains is how each one played, and the few places where the match itself treats a person and a bot differently (see [Known cues](#known-cues-that-give-a-bot-or-the-person-away)). Since 12-22 the matches in which the person carries the gun and the sight of the bots come first. The others are used only when those do not fill the study.

The clip begins when the loading curtain opens (since 12-22). Behind the curtain both soldiers stand in the first picture of the clip, in silence, and no clock runs. The blind study waits in the same way when all its trials are recordings. Next to live trials it does not: those already play behind the curtain, and a silent start would tell the recordings apart. Up to Alpha 1.6 the clock ran behind it, so the first second or more of every showcase was never seen.

When the clip ends, the decision panel docks at the bottom of the screen and the same clip replays from its start, as often as needed, until the viewer picks (or it freezes on its last frame, if set). F8 opens the panel early. The results show how many times each showcase replayed. The answers come at the end (or after each pick, if set), with the score and a CSV in `Logs/TuringTests/SideBySide/`. A `.config.json` next to the CSV records the settings used. Since 12-22 both files are written after every answer, under one name with the start time of the study, so a crash costs no more than the showcase on the screen. When the folder of the game cannot be written, they go to the same path below the game's folder in `AppData/LocalLow`.

The following keys apply during a showcase:

| Key | What it does |
|---|---|
| 1 / 2 | Hear the left / right side |
| F8 | Decide now |
| A / D or arrows | Pick left / right |
| Numpad 1-5 | Confidence |
| Enter | Submit (and go on after an answer) |
| Esc | Pause menu |

RESTART in the pause menu plays the same seconds of the match again, and the time watched so far still counts. MAIN MENU, QUIT and closing the window all write the answers given so far (since 12-22; before, RESTART drew another window and QUIT lost the answers). The blind study keeps its ratings on QUIT and after a closed window too.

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
| Max per match | 1-6 or no limit | 3 (2 before 12-22) |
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

Matches are about 3 minutes long. With "stop at the match end", a 30-minute showcase is cut to its match. With "go on in another match", it continues in the player's other matches, each time with a bot of the same kind (shown as PART k/K). Since 12-22 such a showcase plans 55 % of the length of each match, because the time after a death is left out (see [When a clip ends and restarts](#when-a-clip-ends-and-restarts)). The default 18 × 90 s is about 30 minutes including the picks.

Bots come from the player's matches, so they are the kinds that the player played against. *Human-like* covers both kinds of Human bot: RESEARCH, logged as `HumanLike`, and TOKEY FIT, logged as `HumanFitted`. The Skirmish lobby offers both next to the player, and a new slot starts as TOKEY FIT. The player's matches that existed on 12-11 hold `HumanLike` only.

## Moments

The developer's request was: "Pick meaningful moments, and moments that are similar for both bot and the player." Every possible clip start (every 0.5 s) is scored for each watched soldier from the logged events:

| Moment | What counts |
|---|---|
| Gunfight | The soldier fires at least twice and hits or gets hit. The fight starts 1-6 s into the clip, so the lead-up shows. |
| Intense | The most combat by the soldier: hits, kills (x3), grenades, shots (x0.15). Up to Alpha 1.6 damage taken and deaths (x2) counted as well. |
| Calm / slow | No shots by the soldier (none in the 2 s before either), no damage either way, no death, and no recent respawn. |
| Busiest | The old rule: the most of the soldier's own shots, hits, kills and throws. |

Side by side, the window must fit both soldiers at once (the lower of the two scores), so the viewer compares the human and the bot in the same kind of activity. If no window fits both, it falls back to either side and the banner says "(CLOSEST)". A random window among the good ones (60 % of the best for gunfights, 85 % for intense) keeps repeated showcases from one match apart.

Since 12-22 every clip follows three more rules, the same for the person and the bots:
- A window in which a watched soldier is dead or dies is taken only when no other window fits the moment.
- Of the good windows, one with the fewest hits on the watched soldiers is taken, because the push of a hit shows who the person is (see [Known cues](#known-cues-that-give-a-bot-or-the-person-away)).
- A window of which the session has shown more than a quarter before is taken only when there is no other. A clip never lasts longer than its match.

The banner of a showcase and both CSVs name the moment that the clip shows, which may differ from the moment asked for:
- "GUNFIGHT" is a window of the asked kind.
- "GUNFIGHT (CLOSEST)" fits only one side, or (calm) nothing was calm and the least busy window was taken.
- "BUSIEST (NO GUNFIGHT FOUND)" means that the match had no window of that kind, so the busiest one plays.
- "MATCH START" / "RANDOM" are shown for those settings.

The top bar of the blind study names only the moment asked for since 12-22, because it depends on the soldier whether a moment of that kind is found.

"All, one by one" walks gunfight → calm → intense over the showcases.

## When a clip ends and restarts

- A bar under the banner shows where the clip is. It turns amber, and the clock says **ENDS IN 3, 2, 1**, in the last 3 s. The clock counts real seconds, so at 2x speed it still says 3 when three seconds are left.
- The restart message counts only unpaused time, so it is not missed behind the pause menu or a load hitch.
- When the clip wraps, a short dark flash appears with "CLIP ENDED · REPLAYING FROM THE START · REPLAY n" in the middle of the screen.
- A showcase that goes on in another match shows "PART k / K" the same way.
- The results list and the CSV record how many times each showcase replayed.
- When a watched soldier dies, the clip leaves the rest of the wait out (since 12-22), because the person waits longer for the respawn than a bot does. In the blind study the dead soldier is shown for 1.5 s, and the clip goes on with his respawn. Side by side both halves share one clock: 1.5 s after the death the picture turns dark for a moment, and both halves go on 8 s after the death, or 1 s after the respawn when that is later. The time that is left out does not count as time of the clip. WATCH MATCH shows the match as it was.

## Blind study: recorded bots, moments and loops

The blind study (one soldier per trial, judged human or bot) has four new settings in the left column of the Turing tab:

| Setting | Choices | Default |
|---|---|---|
| Moments | as above | all, one by one |
| Moment name | shown / hidden | shown |
| Bots | **recorded (replayed)** or live | recorded |
| When a clip ends | replays until rated, or ends then rate | replays until rated |

**Why recorded bots.** A live bot cannot be rewound or picked by moment. A bot trial with "recorded" replays a bot of the right kind from a logged match. Since 12-22 a bot of that kind from the person's own match comes first. When it has none, the recordings made in the same way as that match are searched before all others: schema 7 with a pose log, older ones with a pose log, or those without. Each search follows these rules:
- TOKEY FIT comes from the bench runs shipped with the build in `Data/Logs/BotRecordings`. Since 12-21 that folder is `TOKEYFIT_1221_v6`: two free-for-all matches of 90 s on Saltworks and Deadsector, with pose logs. Each holds eight TOKEY FIT bots and an idle player (`is_human` = 1) who never moves or shoots. It replaced `TOKEYFIT_v3i27`, the folder of play build `12.12.26.6` (single-run peak 87.39, replicate 82.96; 5-run `v3i27` baseline mean 79.01, SD 4.39), which had no pose logs. In between, on 12-14, `Data/Profiles/human_behavior_fit.json` moved to Candidate P (`v3i74` 82.20, `v3i76` 76.65, mean 79.43). To ship another run, stage its telemetry folder under `<project>/Data/Logs/BotRecordings/` and rebuild. The build pipeline copies the folder next to the exe and merges, so first delete the old folder from both places. A run that needs no new code can instead be copied straight into the build's `Data/Logs/BotRecordings/` (with its profile into `Data/Profiles/`).
- HumanLike, LLM and Dumb come from the player's own matches.
- The exact kind comes first, then the source. TOKEY FIT bots are logged as "HumanFitted" and RESEARCH bots as "HumanLike", in the bench and in the player's matches. TOKEY FIT trials take a bench recording as long as there is one, RESEARCH trials one of the player's matches. Both kinds run the same fit, so one stands in for the other when a kind has no recording.

Every trial is then a replay, like the human trials. Loops and moments apply the same way to all of them, and "replay vs live" no longer identifies a trial.

- Among the recordings of one source, those on the same map and mode as the human log are picked first, then the same mode, then any. The source counts more than the map, so a TOKEY FIT trial can play on another map than the human trials when the person's match holds no TOKEY FIT bot (see Known cues).
- Unfinished matches are left out here as well. An Aim Lab drill is not, so its bot can be picked when nothing closer exists.
- If some bot type has no recording, that trial plays live and moments and loops are off for the whole session, so trials stay alike. The log records this.
- Each source walks the moment cycle from the same start, so human and bot trials show the same kinds of moment.
- All blind clips of a session have one length (since 12-22): the length that is set, or less when a match is too short for it (70 % of the shortest match, in steps of 5 s, at least 15 s).
- An amber line on the setup page says where a session falls short (since 12-22): the person has another gun or sight than the bots, bots play live, clips come from older recordings or from other matches, or clips are shorter than set. The settings of SIDE-BY-SIDE have such a line for the gun, for older recordings and for a lack of matches.

**A fault of older builds.** From 12-11 to Alpha 1.6 a recorded bot trial showed the person of the recording whenever the recording held one (a row with `is_human` = 1): the person took the place of the bot that the trial had asked for. A check of the logged matches on 12-22 gives the person for 196 of 196 bots from matches with such a row, and the right bot for 222 of 222 bots from AI vs AI matches. The ratings CSV of those builds does not name the recording, so a rating with `from_recording` = 1 does not tell whether the viewer saw the bot or the person. Since 12-22 the trial shows the soldier that it names.

**The loop.** The clip replays until it is rated. The verdict card docks in the bottom-right corner without dimming the screen, so the clip stays visible:
- F8 (or RATE NOW) opens it early.
- H hides and shows it (not while a note is being typed).
- The mouse stays free while the card shows, in every camera mode.
- The match clock no longer ends the trial; the top bar counts down the clip instead.
- As a safety measure, if a recording's files are missing, that trial plays on the normal clock; if a replay does not start within 5 s, or the clip is under 1 s, the trial goes straight to the normal rating card.

The ratings CSV gains `loop_passes`, `moment` and `from_recording`. Since 12-22 it also names the clip that was judged: `match_dir` (the match folder below `Data/Logs`), `actor_id`, `clip_start_s`, `clip_len_s`, `from_pose_log`, `rec_build`, `rec_schema` and `test_build`. `true_subtype`, `true_difficulty` and `true_llm_mode` are the settings of the tab, also for a recorded bot that was played with other values. The side-by-side CSV names the match, the kind of bot and the start of the clip (`clip_start_s`), and since 12-22 `human_id`, `bot_id`, `parts` (match, person, bot, start and seconds of every part), `from_pose_log`, `rec_build`, `rec_schema` and `test_build`.

## Known cues that give a bot or the person away

In some places the match itself treats the person (the local player of the recorded match) and a bot differently. A viewer who knows these places can tell the two apart without judging how they play, so they are limits of every study that uses the recordings. [TOOLING](../TOOLING.md#recording-human-matches-for-the-hli-and-the-turing-test) lists the conditions under which a match for the study is recorded. The state is that of the code on 12-22:

| Cue | A bot | The person | Shows in |
|---|---|---|---|
| Gun | MK18, holographic sight, no suppressor | the gun, sight and muzzle chosen in the lobby | every clip of a match with another gun |
| Push of a hit | full | 0.33 of it on the body, the gun and the camera, 0.1 or less of it on the aim | clips with a hit, most in the eye view; without a pose log only the aim |
| Time between death and respawn | 2.00 s | 4.20 s, or 6.31 s after a headshot | WATCH MATCH; up to Alpha 1.6 every clip with a death |
| Dot and round | the round mostly ends below the red dot | the round ends at the dot | eye view with a pose log |
| Team | any team | always Alpha | team modes |
| Kind of recording | another match, another map or an older schema when the source match has no bot of that kind | the source match | blind study |

**Gun.** In Skirmish and Experiments every bot carries the first rifle of its prefab, an MK18 with the holographic sight and a bare muzzle (`SoldierController`). The person carries what the lobby says, by default an AK-12. In four schema 7 test matches all 25 bots have the MK18 with 30 rounds in the magazine and the person an FAL with 20. Only the live bots of a blind trial and the bots of Aim Lab get another gun, that of the trial or of the player. The gun is part of the pose log and cannot be changed after the match. The cue is absent when the person plays the MK18 with the holographic sight and no suppressor and keeps that loadout for the whole match. In the sitting `7_Tokey_EWTx` (12-22) that holds for 6 of 12 matches, and SIDE-BY-SIDE takes those first.

**Push of a hit.** A hit pushes the body, the gun and the camera of the person with 0.33 and the aim with 0.1 of what a bot gets (`LR2BodyMotion.PlayerPush` and `SoldierController.PlayerAimPunch`, both since 12-18). The part of the aim push that follows the turn of the body carries both factors, so the aim gets 0.1 or less. In 16 schema 7 test matches one bullet turns the aim of a bot by 0.95 degrees in the median (89 hits) and that of the person by 0.01 to 0.13 degrees (4 hits). The soldier whose picture hardly moves at a hit is the person. A replay without a pose log does not push the body at a hit, so only the turn of the aim is left there. Since schema 7 Meta names both factors (`gunplayFlags.playerPush`, `gunplayFlags.playerAimPunch`), and since schema 6 the Ticks hold the push of the aim in columns of its own (`flinch_dx`, `flinch_dy`, in degrees), so an analysis can take it out of the aim. The picture in the pose log cannot be corrected.

**Time between death and respawn.** A bot returns after the RESPAWN time of the rules. The person also waits until the killcam has played (`KillcamDirector.ExtraRespawnDelay`). In 19 matches of the sessions `6_Tokey_nda4` and `5_Tokey_2aiA` the bots are dead for 2.00 s in all 1,843 deaths, the person for 4.20 s, or 6.31 s after a headshot (392 deaths). WATCH MATCH shows this time as it was, and up to Alpha 1.6 every clip did: the soldier who stays down two to three times as long is the person. Since 12-22 the clips of the blind study and of SIDE-BY-SIDE leave the wait out (see [When a clip ends and restarts](#when-a-clip-ends-and-restarts)). In newer matches the person waits longer still: since 12-17 the killcam starts at least 0.7 s later (B272) and not before the death voice has ended (B288). By the constants in the code that is at least 4.9 s, or 7.0 s after a headshot; it is not measured. After a death by the own grenade there is no killcam, and the person returns like a bot. CALM clips contain no death. The cue is absent when the RESPAWN time is at least as long as the killcam, because then everybody waits equally long; it has to be set in the lobby before the match is recorded.

**Dot and round.** The round of a bot leaves along the middle of its look, while its gun and the dot of the sight are drawn with recoil and body motion. The round of the person leaves along the sight as it was last drawn (`SoldierController.FollowDrawnSight`, B274, since 12-17). In nine schema 7 test matches the drawn dot of an aiming bot is 0.66 degrees off the line of its round in the median and 1.11 degrees at the 90th percentile (2,423 shots). That is 23 cm and 52 cm at the target, and the dot mostly stands above the hit. For the first shot of a burst the median is 0.19 degrees. In an eye view with a pose log the tracer of a bot therefore mostly ends below its dot, that of the person at the dot.

**Team.** In team deathmatch and capture the flag the person is always on team Alpha (B116). The uniform shows the team in every replay, and the score line of the blind study names the team of the watched soldier. A soldier of another team is therefore a bot; a soldier of Alpha can be either. A free-for-all match has no teams, and all replayed soldiers wear the same uniform.

**Kind of recording.** In the blind study the bot of a trial can come from another recording than the person, and the difference between the recordings then shows:
- When the source match holds no TOKEY FIT bot, such a trial can take a bench recording, whatever its map. The bench recordings are free-for-all matches on Saltworks and Deadsector, so with a source match on another map or in another mode the map separates the trials.
- On 12-22 no Dumb bot and no LLM bot in the logs of the play folder has a pose log (51 and 55 bots, all from schemas 4 and 5). Their trials are re-simulated, while the person of a newer match is shown from the pose log. A new match with a Dumb bot and an LLM bot adds such recordings.
- Walls that broke in a match of schema 6 or older stand whole in its replay (see [Can a log recreate a match?](#can-a-log-recreate-a-match)), so a soldier can walk or shoot through a whole wall. In the replay of a schema 7 match they break as they did. In a match recorded before the last change of the maps (12-19) the person can also walk through cover that was added later. In the bench recordings no wall breaks, and they were made on the present maps.

**Far bots in older recordings.** From build 12.15.26.4 (12-15) to Alpha 1.6 the game updated a bot at a reduced rate while it was more than 30 m from the camera of the match, out of its view and without a target: the body moved in one frame of three and without body motion, and the bot decided half as often. The pose log keeps the bot that way, and a replay that follows the bot shows it; the person is never drawn that way. Experiments, Aim Lab and automated runs, the bench included, were exempt. Since schema 7 the Research edition gives every bot the full rate while a match is recorded (Meta `botThrottle` = false), the Public edition does not (`botThrottle` = true). [LOGGING_AND_TELEMETRY](../LOGGING_AND_TELEMETRY.md) gives the exact conditions.

**Closed on 12-22.** Studies run with older builds also had these cues:
- A blind replay named every soldier `Subject_` with the number from the log, and the person always has number 1. The kill feed, the score line and the chat showed it. Now the watched soldier is `Subject_1` in every trial.
- The top bar added "(CLOSEST)" or "(NO CALM FOUND)" to the moment, which depends on the soldier. Now it names only the moment asked for.
- A replay credited no kill, so all scores stayed at 0 and the kill feed named no killer, while a trial with a live bot showed both. Now a replay credits every kill of the log.
- With the kills credited, the game chat would have made up lines of the soldiers in a replay. Now it stays silent about kills there. In a blind trial of a team mode the score labels read `WATCHING` and `OTHER TEAM` and name no team, because the person is always in team Alpha.
- A clip of the blind study or of SIDE-BY-SIDE showed the whole wait between death and respawn. Now it leaves the wait out.
- In SIDE-BY-SIDE the rain, the foot dust, the moving plants and cloth, the sparks and the anti-aliasing (with it DLSS) belonged to the left half only. Now both halves have them.
- In SIDE-BY-SIDE the shots, steps and reloads of both watched soldiers sounded like those of the viewer. Now only the soldier of the half that is heard sounds like that, and the other one is heard from where he stands.
- The storm of a match throws its lightning mostly into the view of the player: 43 % of the logged strikes (32 of 74) came down within 34 degrees of the middle of the person's view, and 29 % (94 of 325) of a bot's, in the eight matches of 12-22 that are not held out. A blind replay plays the strikes at their logged times and exchanges their places.
- F3 (what the bots think), F7 (calls a storm) and T (chat) worked in SIDE-BY-SIDE. Now they do nothing there.
- In SIDE-BY-SIDE the soldiers kept the numbers of the log as names, and the person always has number 1. Now A is `Subject_1` and B is `Subject_2`. That view draws no names at present.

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

A replay of a schema 7 log shows every soldier as drawn in the match and fires the logged shots again. Since 12-22 it also rebuilds the world of the match: broken walls, props and lamps, grenades, and in WATCH MATCH and SIDE-BY-SIDE the weather, the lightning and the light. The hits and the rounds leave blood, dust and holes again. This was checked against 16 logs outside the game and not yet on the screen. Capture zones and drones are not replayed. Names in capital letters are rows of `Events_*.csv`. [DATA_COLUMNS](DATA_COLUMNS.md) describes all columns, [LOGGING_AND_TELEMETRY](../LOGGING_AND_TELEMETRY.md) the recorder.

| In the match | In the log (schema 7) | In a replay |
|---|---|---|
| Body, gun in the hands, eye camera | `Pose_*.lr2p`, 60 samples a second | as drawn (see Pose log); without a pose log re-simulated from the Ticks |
| Position, yaw, pitch, stance, sprint, aim, lean, slide, weapon slot, reload, ammo, health, armour | `Ticks_*.csv`, one row per soldier and rendered frame | drives the replayed soldiers, interpolated between two rows |
| Shots | `SHOT` with the end point (`end=x;y;z`) and `supp` or `loud` | flash, shell, sound, a tracer to the logged end point, and dust and holes there and in the walls on the way; no damage |
| Hits, kills, jumps | `HIT`, `KILL`, `JUMP` | blood at the logged point, hit marks and kill skulls of the watched soldier, and the jump; only the pose log shows the push of a hit on the body |
| Grenades | `GRENADE_THROW`, `GRENADE_EXPLODE` | schema 7: the logged throw and the logged blast; older logs: thrown again, with another flight (see below) |
| Picture in a magnifying scope | `optic`, `scope_fov_deg` | drawn again by the camera of the scope (see [Scope pictures](#scope-pictures)) |
| Walls | `WALL_HOLE`, `WALL_CELLS`, `WALL_COLLAPSE` (schema 6: holes and collapses, without the cells) | schema 7: the same cells break and the same parts fall; older logs: not replayed |
| Props and lamps | `PROP_BREAK`, `LAMP_BREAK`, `LAMP_FALL` | break, go out and fall at the logged time |
| Weather | `WEATHER`, `LIGHTNING`, `WORLD` (1 row per second) | weather, wet ground, light and lightning as logged (see below) |
| Capture zones | `ZONE_ACTIVE`, `ZONE_STATE`, `ZONE` (4 rows per second) | not replayed |
| Drones | `DRONE_SPAWN`, `Targets_*.csv` | not replayed |
| Refills, changes of suppressor, sight and fire mode | `AMMO_RESUPPLY`, `GRENADE_RECHARGE`, `SUPPRESSOR_TOGGLE`, `OPTIC_SWITCH`, `FIRE_MODE_SWITCH` (since schema 6) | not read; ammo, suppressor and sight come from the Ticks |
| Keys and mouse of the person, HUD marks, noises, near misses | `Input_*.csv`, `Keys_*.csv`, `Mouse_*.csv`, `HUD_MARK`, `NOISE`, `NEAR_MISS` | not shown |

The rate of the Ticks is the frame rate of the match (`measuredSampleHz` in Meta): 88 to 200 rows per second and soldier in nine schema 7 test matches, 87.34 and 116.65 in the two matches of `TOKEYFIT_1221_v6`, about 150 in the matches of 12-11. The replayer finds the columns by name, so logs of older schemas play as well. The nine test matches hold no `LAMP_BREAK`, `LAMP_FALL` or `LIGHTNING` row. The sitting of 12-22 has them: 2 to 12 broken lamps in a match, and 12 to 17 strikes in each match with a storm (counted in 8 of its 12 matches).

**Limits of a replay**
- **Map of the build.** A replay loads the map of the running build. All four maps changed on several days between 12-14 and 12-19 (surfaces, cover, map edges; B214 to B341), and a match recorded before 12-19 plays on the map of today. Meta names the map (`scene`) and, since schema 7, the commit of the build (`build.commit`). `buildVersion` has stayed `12.16.26.2` since 12-16 and does not tell these builds apart.
- **Walls, props and lamps.** In the replay of a schema 7 log the cells that a round, a blast or a fall took out of a wall leave the same wall at the same time, and what broke before the clip is broken in its first picture. After a jump or a loop the world stands as at that moment. A row whose wall, prop or lamp the map of today does not have is skipped, and the game log counts such rows. A wall breaks in the shape that the running build gives it. The replayer does not read `gunplayFlags.wallShapeVersion`, so in a schema 7 log from before the facet breaks (no `wallShapeVersion` in Meta, or 1) the replay takes out the logged cells but shows facet edges where the match showed squares. In the replay of an older log the map stays whole, and a soldier can walk or shoot through a wall that had fallen in the match. The marks of the rounds are made while the clip plays. A jump or a loop clears them, and the marks from before the clip are not shown.
- **Railings.** When `gunplayFlags.bentMetal` is 1 or more, the replay bends and breaks the metal railings from the logged rounds and blasts, also after a jump. A fallen piece can come to rest in another place than in the match. In the replay of an older log the railings stay whole.
- **Weather.** WATCH MATCH and SIDE-BY-SIDE show the weather, the wet ground and the light that a schema 7 match had at that time. The rain is that of the log, second by second, and at the start of a clip the clouds and the water that runs off the walls are as they were. (Until 12-22 a clip that began in the shower after the start of a match or after a strike was dry.) Only the cloth of the soldiers begins every clip dry, in both halves, and soaks in about 30 s of heavy rain. The blind study does so only when every clip of the session comes from a match with the weather of live play, because a storm in the clips of one recording and never in those of another would tell them apart. WATCH MATCH also runs the clock of the match. The log of an older match does not say how long it could last: a match of whole half minutes is taken as ended by its clock, any other one gets eight minutes. The weather of the map follows that clock there. In the other cases the replay runs the weather of the map on a match clock of its own: 36,000 s in SIDE-BY-SIDE, and the length of the clip plus 3,600 s in a looping trial. The weather then stays in its first part, overcast on Saltworks and Foundry and drizzle on Deadsector and the Proving Grounds. A trial that ends with its clip runs the whole course of the weather within the clip. Both sides of a showcase share one scene and one weather. The strikes of a schema 7 log come at their logged times; in WATCH MATCH they come down where they did, in a blind view their places are exchanged (see [Known cues](#known-cues-that-give-a-bot-or-the-person-away)). In the replay of an older log the storm strikes at moments of its own.
- **Grenades.** In the replay of a schema 7 log the grenade leaves the logged hand with the logged velocity (`vel=`) and goes off where and when the log says. The arm starts 0.34 s earlier, the time from the start of a throw to the release (median of 145 throws in five schema 7 logs, 0.34 to 0.44 s). In the replay of an older log the soldier throws again at the time of the logged release and with its own aim, so the grenade leaves the hand that much later than in the match. In a replay of a 35 s match 15 of 16 throws came again. The blasts lay 8.3 m from the logged ones with the pose log (median, 3.2 to 83.5 m, n = 13) and 14.6 m without it (1.4 to 38.7 m). A replayed blast hurts nobody and can break a prop.
- **Kills.** The `alive` flag of the Ticks ends the life of a soldier before the `KILL` row of the same frame is read (all 188 kills of nine schema 7 test matches have that order). Since 12-22 the replay looks that row up at the death and credits the killer, so the kill feed names both and the score moves. The score counts from the start of the clip.
- **Shake of the picture.** At a hit and at the thunder of a strike closer than 300 m the game rolls the picture of the person for a moment (`CameraShake`). The roll is added while the frame is drawn and is not in the pose log, so a replay does not show it.
- **Capture zones.** The replay scene runs zones of its own and picks the next one itself, so the active zone can differ from that of the match.
- **Suppressor.** Since 12-22 the replayed gun gets and loses its suppressor as the Ticks say (`is_suppressed`, since schema 6), with and without a pose log. In the replay of an older log only a pose log shows a suppressor, and only one that belongs to its gun (AK-12, MK18, MK23), not the one that the game adds to the AK-74N, FAL and SVD.
- **End of old matches.** Up to schema 6 the log of a match that ended by score misses its last SHOT, KILL and DEATH.
- **Not logged.** The random seed of the match and the table of its spawn points are not logged; the place of every respawn is in its `RESPAWN` row.

The following were fixed on 12-11:
- Crouch and prone are toggle inputs. The replayer used to send the logged state every frame, so a crouched soldier flickered between stances. It now toggles once on a change.
- Slide, lean and weapon switches (for example to the pistol) are now replayed.

The following are logged from build 12.11.26.5 on:
- where each shot ended (`SHOT` extra `end=x;y;z`);
- blast damage as `HIT` rows with weapon `FragGrenade` and extra `blast` (before this they carried the thrower's gun name);
- a `GRENADE_EXPLODE` event;
- the throw velocity vector.

## Scope pictures

The picture in the lens of a magnifying scope (ACOG 4x, 1P29 4x, sniper 8x) is not in the log. A replay draws it again: `LR2ScopeView` runs a second camera behind the lens for a soldier that is alive, is watched in the eye view and holds a gun with that sight. The camera runs while the soldier aims or the sight is still raised, and the picture opens between 0.25 and 0.7 of the raise. The log holds the sight (`optic`) and, since schema 7, the vertical FOV of the lens picture in degrees (`scope_fov_deg`, empty while no lens picture is open).

- **One picture per pane.** The scopes of one kind share one texture, which is enough while one soldier looks through one scope. In SIDE-BY-SIDE two scopes of one kind can be open at once, so every scope that opens there gets a texture of its own, which goes away with its gun. In Alpha 1.6 the texture belonged to a component on the gun. A dying soldier's gun is copied for the drop, and the copy took the picture of the living gun with it.
- **A sight changed in the match.** Since 12-22 the replayed gun changes its sight when the Ticks do (`optic`), also with a pose log, so the lens of a magnifying scope fitted later gets its picture. Before, such a lens stayed without one. This follows from the code and is not tested in the game.

## Pose log: replays show what was drawn (B212, build 12.12.26.1 on)

**Why the old replays looked wrong.** The replayer rebuilt every soldier from the Ticks flags: position, yaw/pitch, stance, ADS, firing. It then ran the soldier's own animation stack on top and teleported the body each frame. Nothing in the logs held bones or animator state, so legs, arms, recoil and hit reactions were re-simulated and not replayed. The cause was missing data and not only a code bug.

**What is recorded now.** With telemetry on, every match also writes `Pose_<idTag>.lr2p` next to `Ticks_<idTag>.csv`. For every soldier, at 60 samples a second (`v12.PoseHz`, `-lr2PoseHz N`, 0 = every frame), it stores:
- the soldier's world position and rotation;
- the eye camera's world pose and vertical FOV;
- the local position and rotation of every other transform under the soldier (273 to 305 in the schema 7 test matches, about 310 in build 12.12.26.1: driver robot, visible SWAT body, fingers, guns and attachments);
- one active bit per transform;
- the flags alive, camera, and first-person body.

**Lossless and compact.** Values are the raw float32 bits. Each sample is stored as the difference from the one before (wrapping integer difference of the bits, zigzag-coded), byte-plane shuffled and deflated in 4 s chunks with a CRC32. Every step is exactly invertible, so the decoded floats are bit-identical. A new table starts when a soldier's hierarchy changes (the smoke of a hot barrel appears, the camera leaves the body of the player at a death). Since schema 6 short-lived effect objects and the grenade in the hand are left out of the tables and start no new one.

Since schema 7 a sample carries the `match_time` of the frame it was taken in, the frame in which the match ends is always sampled, and a paused match is not sampled.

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
- The recorded vertical FOV is kept on a screen of another shape, so a wider screen shows more at the sides. Until 12-21 the FOV was converted from the recording's aspect to the replay screen's.

The side-by-side view shows `POSE LOG` or `RE-SIM` and the build in the bottom-left corner. The setting is `usePoseLogs` in the Replay Studio config. The command-line flags are `-lr2NoPoses` (do not record) and `-lr2ReplayNoPoses` (replay the old way).

**Replay check** (`-lr2ReplayCheck <log dir>`, see [TOOLING](../TOOLING.md)). On build `12.12.26.2` with a 60 s, 4-bot Saltworks v2 recording, the replay took the `POSE LOG` path with 4 of 4 soldiers bound and posed in all 8 sampled moments, at 32-49 f/s, with 0 exceptions. `-lr2ReplayNoPoses` ran the same match re-simulated. Compared side by side, the pose path shows the recorded gun hold and sight framing; the re-simulated one differs there. Each soldier's alive flag drops within one sample of the logged KILL event. About 3 of ~311 transforms per soldier have no match at replay; these are effects spawned at runtime.

On 12-22 the check ran on a schema 7 match of 40 s with 5 soldiers. All 8 samples took the `POSE LOG` path with 5 of 5 soldiers bound and posed, at 74 to 125 f/s, and with `-lr2ReplayNoPoses` all 8 took the `RE-SIM` path, at 155 to 210 f/s, with 0 exceptions in both runs. 3 to 5 of the 275 to 305 transforms per soldier have no match at replay.

**Bench matches do not record poses** (`run_hli3_iteration.ps1` passes `-lr2NoPoses`), so HLI scores stay comparable. The recordings for the Turing study are made without that flag: `TOKEYFIT_1221_v6` has pose logs. `TOKEYFIT_v3i27`, the folder before it, predates B212 and replays re-simulated.

**Check a replay from the command line.** `"Lead Rush II.exe" -lr2ReplayCheck <logs folder> -lr2OutDir <out>` opens WATCH MATCH on the newest match in that folder with a pose log, or on the newest match when none has one. It takes 8 samples 3 s apart, alternates eye and chase view, saves a screenshot and a log line for each in `<out>/replaycheck` (path, soldiers bound, soldiers posed, f/s), and quits. The rules of the source match do not hold here: bench runs, idle seats and Aim Lab drills count, and a match of bots only is taken when the folder holds nothing else. Under `-batchmode` there is no screenshot, and the log lines are written all the same (until 12-22 such a run did not end). The exit code is 0 when all samples are done, 2 without a match, 3 when the viewer does not start and 4 when the replay does not start. The flag works in the Research edition only.

**Check a whole sitting side by side.** `"Lead Rush II.exe" -lr2SbsCheck <folder> -lr2SbsPairs 1-4 -lr2OutDir <out> -lr2Mute -lr2Hdr 0` plays a short piece of every pair of a sitting in the real SIDE-BY-SIDE view and works the controls as a judge does. (A display in HDR gives no pictures, hence `-lr2Hdr 0`.) Pairs 1 to 12 are the 12 matches once each, the next ones are the other bots of the same matches. Without `-lr2SbsPairs` it plays the first round. With the `Experiments` folder it takes all sessions; a list such as `1,38,14,39` then lets old and new log versions follow each other (`sbscheck_<part>.txt` lists which pair is which match).
- The pieces take turns: a gunfight, a death with the time that is left out, the end of a match, and something that breaks. So do the controls: pause menu, speeds and ears; jumps and the loop; an early decision; RESTART and running out of time. Every pair is then rated and followed by the next one. At the end come the answers page and the way back to the menu. When pair 1 is in the part, a second short study follows: a showcase that goes on in another match, and MAIN MENU in the middle of the next pair.
- For every pair it writes the load time, the longest frame, the frame rate, the drift between the halves in ms, the error of place, view, eye, zoom, gun and muzzle against the log, the walls, props, lamps, weather, light and rain that differ from it, the errors in the game log, and two pictures, all in `<out>/sbscheck`. The last line of `sbscheck_<part>.txt` is ALL IS WELL or a list of the faults.
- Exit code 0: all is well. 1: a pair has a fault. 2: no pairs. 3: the study did not start. 5: out of time. 6: fault of the check itself.
- It is silent, keyboard and mouse do nothing, and its made-up answers stay in `<out>/sbscheck/answers`. It takes about 16 s for a pair (an estimate, not measured).

**Switches for tests.** `-lr2OneRain` leaves the rain of the right half out, `-lr2NoReplayMarks` the blood, dust and holes of a replay. Scripted runs show those marks only with `-lr2ReplayMarks`.

## Dec 21 fixes and fresh `BotRecordings`

The Dec 21 pass updated replay fidelity, split-screen parity, two-PC blinding, and shipped bot recordings:

- **Weapon and optic mapping:** `TuringTestSession.MapScopeIndex` maps `TRIJICON`/`ACOG` to index `3` and `AIMPOINT` to index `2` (fixing SVD default ACOG mis-mapping to holographic). `ParseLogMatchInfo` scans `600` tick lines instead of `60`. `TelemetryMatchReplayer` selects the first primary-weapon frame (`slot == 0`), applies mid-clip optic changes when not using pose logs, parses `supp`/`loud` and `;end=x;y;z` from `SHOT.extra`, recognizes `armor_break`, and refills grenades before pulsing `GRENADE_THROW`.
- **Lifecycle and UI:** `TuringTestSession.RestartSession` preserves cached match templates, `AbortSession` deletes empty session folders, and `MainMenuController` clears the completion banner. `TuringTestHUD` tracks `MatchManager.Instance` across restarts, removes the `trialIndex == 0` Practice 1 fallback, and resets `CursorFree`. `GameMenuController` hides `Tab` scoreboard in Side-by-Side and hides the end-of-match overlay during Replay Studio. `ReplayStudio` uses a `36,000 s` match clock and clears `RevealReady` on pair restart. `HUDController.FullMap` ignores `M` while a `TMP_InputField` is focused and guards missing compass templates. `TuringTestTabView` stepper clamps match `SanitizeConfig` (excluding Aim Lab from fallback maps, bot count `1` to `10`, dumb bot difficulty `0` to `4`). Static resets (`SubsystemRegistration`) were added across replay and Turing controllers.
- **Hor+ pose replay:** `PoseReplayDriver` preserves recorded vertical FOV across aspect ratios (matching `LR2Settings.VerticalFov`) and sets dead ragdoll rigidbodies kinematic under pose replay.
- **Side-by-Side dual-camera parity:** `LR2ScopeView` gives a lens its own PiP `RenderTexture` in Side-by-Side mode (reworked on 12-22, see [Scope pictures](#scope-pictures)). `LR2NeuralLook` draws at the corner of the pane's own picture since 12-22, so the right pane is expected to show the look as well (from the code, not checked in a picture). `LR2LensRain` skips lens rain in Side-by-Side. `LR2CollimatedMark` tracks up to `4` windows instead of `1`. `LR2SightMarks` manages a `HashSet<Renderer>` while keeping intermediate RTHandle viewports. `WeaponLaser` aligns laser dots to `-beamDir` in Side-by-Side.
- **Two-PC Turing blinding and stability:** `NetLobby.Write` and `NetPlayer.Write` scrub `order`, `orderText`, and `pilot` bits per recipient for blind playtesters across both `LobbyState` and `LoadMatch`. `NetConsole.DrawTuring` hides round order, proctor bot settings, and `ANSWERS` from blind playtesters, and adds a proctor bot archetype stepper (`TOKEY FIT`, `HUMAN-LIKE`, `DUMB`). `NetSession.OnDisconnected` re-checks `Asking` completion to prevent soft-locks. Default `AddServerBot` archetype changed from `DumbRobotic` to `HumanLike`, and `StudyDefaultRoles` sets proctor bots to `HumanFitted` / `TokeyFit`.
- **Fresh `TOKEYFIT_1221_v6` recordings:** replaced the stale Dec 12 `TOKEYFIT_v3i27` folder with two 90 s schema v6 matches (`LR2_Saltworks` at `87.34 Hz` and `LR2_Deadsector` at `116.65 Hz`) recorded on Unity `7000.0.0b1` with gunplay v2 flags and full `Pose_*.lr2p` logs (`53.6 MB` and `53.0 MB`, `0.4 mm` median root agreement with `Ticks`, `2` segments per bot, `0` non-increasing ticks, `129/129` and `155/155` non-zero `shot_idx = 1` recoil rows). `-lr2ReplayCheck` passed on both `POSE LOG` (`9/9` bound and posed, `105` to `126 f/s`) and `RE-SIM` (`100` to `131 f/s`) paths with `0` exceptions. Each match holds eight TOKEY FIT bots and an idle player, because the bench of that day took its soldiers from the saved Skirmish lobby (fixed on 12-22).

## Dec 22 changes (telemetry schema 7)

- **Source match:** the newest match comes first, some matches are left out, a choice by hand is saved, presets carry their match, and the summary JSON names the source match (see [Source match](#source-match)).
- **Blind replays:** a trial shows the soldier that it names, the watched soldier is always `Subject_1`, and the top bar names only the moment asked for.
- **Scope pictures:** in Side-by-Side a scope gets its own texture when it opens and gives it back with its own gun.
- **Recording:** in the Research edition far bots keep the full rate while a match is recorded. Poses carry the match clock and include the last frame of the match. A match that is left early is saved, and walls, props, lamps, weather and zones have rows of their own.
- **Replay check:** it uses only the folder that it is given, takes every kind of seat and ends under `-batchmode` as well. With `-lr2ReplayWorld` it takes pictures of the biggest wall falls, a drum, a lamp and a dumpster of the match before, during and after they break, and after a jump past them and back.
- **The world of the match:** replays of schema 7 matches show the broken walls, falls, props, lamps and grenades of the log, and WATCH MATCH and SIDE-BY-SIDE its weather and light (see [Can a log recreate a match?](#can-a-log-recreate-a-match)).
- **Deaths in a clip:** a clip avoids a death of the watched soldier. If he dies, it leaves the wait for the respawn out (see [When a clip ends and restarts](#when-a-clip-ends-and-restarts)).
- **Alike recordings:** a bot clip comes from the person's own match if it can, else from a match recorded in the same way. The setup page says where that fails, and names a gun or sight that only the person has.
- **Side by side:** the clip begins when the curtain opens, the rules of the player's lobby no longer reach into a showcase (before, the first one had his 5 s countdown and his time and score limit), rain and effects show in both halves, only the heard soldier is at the ears, blood, dust, holes, lightning and the rain of the log are replayed, and matches with equal guns come first. `-lr2SbsCheck` plays through a whole sitting by itself.
- **Loading and frame time:** the pose log is unpacked 3 s ahead on a worker. Before, the main thread unpacked four soldiers in one frame every 4 s, which took 30 to 46 ms, 80 ms at worst (measured outside the game). Reading the Ticks of a clip takes 102 ms and 31 MB instead of 385 ms and 403 MB (mean of 147 windows in 49 files, all values the same).
- **Results:** every answer names its clip (see the columns under [Blind study](#blind-study-recorded-bots-moments-and-loops)). Side by side every answer is written at once.
- **The picks of the player:** map, gun, sight and muzzle are again what they were after a session or a replay, also after a crash.
- **Test on two computers:** the study file of the server has the new columns `bot_archetype`, `bot_subtype` and `interrupted`, and the shot log has `count` with closing rows for refused reports. The server measures the ping itself. Bots get neutral names. A test waits for a missing playtester or proctor, who can join again under the same name. The proctor may start a round by hand without running the lobby.
