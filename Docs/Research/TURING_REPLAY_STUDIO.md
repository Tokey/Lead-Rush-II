# Turing tab: Replay Studio (12-11)

Two ways to watch recorded matches, next to the existing blind Turing study.
Find them in **Play → Spectate → Turing**, on the tab's toolbar.

## WATCH MATCH

**WATCH MATCH** plays the log match picked in *SOURCE MATCH LOG*, start to end. Every soldier is replayed from the log: you and every bot.

You watch with the normal spectator camera:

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

Hit markers and kill skulls show for whoever you watch through their eyes (can be turned off). Nothing is recorded while you watch.

WATCH MATCH uses the viewer rows of the Replay Studio settings (below): start view, whether the camera stays on you or the auto director cuts to kills, start speed, and hit markers.

## SIDE-BY-SIDE

Each showcase takes one of your recorded matches and puts **you** and **one bot from that same match** side by side: A on the left, B on the right. Both sides are replays of the same match, so nothing about "replay vs live" gives a side away. The only difference is how each one played.

When the clip ends, the decision panel docks at the bottom of the screen and the same clip replays from its start, as often as needed, until you pick (or it freezes on its last frame, if set). F8 opens the panel early. The results show how many times each showcase replayed. The answers come at the end (or after each pick, if set), with the score and a CSV in `Logs/TuringTests/SideBySide/`. A `.config.json` next to the CSV records the settings used.

While watching:

| Key | What it does |
|---|---|
| 1 / 2 | Hear the left / right side |
| F8 | Decide now |
| A / D or arrows | Pick left / right |
| Numpad 1-5 | Confidence |
| Enter | Submit (and go on after an answer) |
| Esc | Pause menu; quitting there saves the results so far |

## Replay Studio settings

**SIDE-BY-SIDE** opens the settings dialog. Every setting saves as you change it. RESET TO DEFAULTS puts them all back.

**What is shown**

| Setting | Choices | Default |
|---|---|---|
| Showcases | 1-30 | 18 |
| Length of each | 15 s to 30 min | 90 s |
| Longer than a match | stop at the match end, or go on in another match with the same kind of bot | stop |
| Bots shown | all, human-like only, human-like + LLM, LLM only, dumb only | all |
| Sessions | all, or one session folder (for example `6_Tokey_nda4`) | all |
| Clip starts | at the action, at match start, random | at the action |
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

**Judging**

| Setting | Choices | Default |
|---|---|---|
| Answers shown | at the end, or after each pick | at the end |
| Confidence | ask 1-5, or don't ask | ask |
| Decision timer | none, or 10-120 s; no pick in time counts as unanswered | none |
| When the clip ends | replay the same clip until you pick, or freeze on its last frame | replay |
| F8 (decide early) | freezes the clip, or the clip keeps playing | freezes |

**Watch match (full replay)**

| Setting | Choices | Default |
|---|---|---|
| Start view | chase, eye, free cam | eye |
| Camera | stay on the human, or auto director | stay on the human |
| Start speed | 0.25x to 4x | 1x |
| Hit markers | on / off | on |

Matches are about 3 minutes long. With "stop at the match end", a 30-minute showcase is cut to its match. With "go on in another match", it carries on in your other matches, each time with a bot of the same kind (shown as PART k/K). The default 18 × 90 s is about 30 minutes including the picks.

Bots come from your matches, so they are the archetypes you played against: HumanLike, LLM, or Dumb. TOKEY FIT bots only exist in bench logs with no human in them. Pairing them with you needs two matches on screen at once, which is a later step.

## Can a log recreate a match?

Almost. `Ticks_*.csv` has one row per soldier per frame (~150 Hz): you and every bot. Each row holds:
- position, velocity, yaw and pitch;
- stance, sprint, ADS, lean, slide and reload;
- weapon, ammo, health and armour.

`Events_*.csv` adds shots, hits, kills, respawns, reloads, ADS changes and grenade throws for everyone.

The replayer drives real soldiers from these logs.

**Fixed 12-11:**
- Crouch and prone are toggle inputs. The replayer used to send the logged state every frame, so a crouched soldier flickered between stances. It now toggles once on a change.
- Slide, lean and weapon switches (for example to the pistol) are now replayed.

**Logged from build 12.11.26.5 on:**
- where each shot ended (`SHOT` extra `end=x;y;z`);
- blast damage as `HIT` rows with weapon `FragGrenade` and extra `blast` (before this they carried the thrower's gun name);
- a `GRENADE_EXPLODE` event;
- the throw velocity vector.

**Still not logged:**
- the map seed and spawn table;
- pickups;
- per-soldier attachments beyond weapon and optic.

None of these change what a viewer sees in a match.
