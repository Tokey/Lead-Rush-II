# Plan for the next sitting of the player, written before its first log existed

Written 2026-12-23 23:59 (local time, 2026-12-24 04:59 UTC), by claude-sonnet-5-6, checked by claude-opus-5-6

No match log of this sitting existed at that time.

## The sitting

- One queue of 12 matches in a fixed order. Free for all, 360 s each, score limit 100.
- MK18, holographic sight, bare muzzle. Plain world (no big event, no dust simulation, no ray tracing).
- 4 opponents: 2 RESEARCH and 2 TOKEY FIT, difficulty VETERAN.
- Maps: Saltworks, Deadsector, Foundry, TestRange, Deadsector, Foundry, TestRange, Saltworks, Foundry, TestRange, Saltworks, Deadsector.
- A warm-up of 180 s can come first. It never counts.
- The player may stop after match 8. Then every map has two matches.

## Which matches count

- Only matches of an EXPERIMENTS session, free for all, with a clock of 360 s, started from 2026-12-24 05:00 UTC to before 2026-12-31.
- Skirmishes and other matches in between do not count. The scripts name each one they leave out.
- `Tools/hli3/accept_match.py --plan1224` decides, by cause and before any score is seen.
- A refused match does not count in the order.
- A match with only warnings counts, unless a person writes it under "refused" in the list file, with the cause.
- The list file is `Docs/Research/HLI_v3/sitting_2026-12-24.json`.

## Which matches are held out

- On every map, the second accepted match of this sitting, in the order of recording.
- On a map with one accepted match, none.
- With all 12 accepted: matches 5, 6, 7 and 8 are held out. With only the first 8: the same four.
- Held out matches go into no reference, no control, no detector, no piece library and no setting.
- They are used once, at the end, in the exam.

## The score: HLI v3.4

- v3.3 with this sitting in the reference. The new matches have weight 2. The evening of 12-22 goes back to weight 1.
- The weight counts per segment of 120 s. A match of 360 s has three, of 300 s two, of 180 s one (added 12-24; no rule changes).
- On every map, half of the weight of the player's side in the detector is the new sitting.
- The control (one sitting of the player against the others) has the new sitting in it.
- v3.3 goes on being printed beside v3.4.

## Order of the steps

All commands are `py -3 -X utf8 Tools/hli3/v34.py <step>`.

1. `readiness` at any time. It counts accepted matches per map and computes no score. The least is 8 (2 a map). The good amount is 12 (3 a map).
2. `take`. It writes the list of matches. Read every warning.
3. `session` and `bots`. What the player and the bots of the sitting look like on v3.3, before anything changes.
4. `make`, once. This is the calibration of v3.4.
5. `bench v12g1_1 ... v12g1_8`. The old benches of g1 on v3.3 and v3.4. This shows what the new reference alone does to the number.
6. 8 new benches of g1 on the present build, with no change to the bot. This is the baseline on v3.4. The bench flags changed on 12-24, so the old benches cannot be the baseline. The bench needs a fresh copy of the build.
7. Add the fragments of the new matches that are not held out to the piece library. Change nothing else. Write the new library to a new file and keep the old one.
8. At least 8 benches with the new library, same build, same flags.
9. `arms old=<8 baseline tags> new=<8 new tags>`.
10. Before the exam: write the exam script for this sitting, in the way of `held_exam.py`. Test it with used matches only. Fix its rule before it reads a held out match.
11. The exam, once.

## What is compared with what

| Question | Compare |
|---|---|
| What does the new reference do to the old bot? | v12g1 benches: v3.3 against v3.4 |
| Do the new pieces help? | baseline g1 against g1 with the new library, both new benches, on v3.4 |
| Does it hold on matches that nothing has seen? | the same two sets of benches against the held out matches only |

- The new library is taken only if its mean v3.4 is higher than the baseline by more than two standard errors of the difference.
- Exam rule: the detector AUC against the held out matches is lower with the new library than with the old, in a two-sided permutation test over benches with p below 0.05. The result against the used matches is printed beside it. It has no vote, because the new library holds pieces of them.
- If the exam fails, the new library does not go into the game.
- Nothing is tuned after the exam.

## What this sitting cannot show

- It is the same person. It says nothing about whether the score knows other people as human.
- Held out matches of the same day can show a break. They are not an independent last test.
- The queue differs from the older sittings in several ways at once (mixed opponents, plain world, 360 s). A change in how the player plays cannot be put down to one of them.
- No person rates the bots here. A higher number is not proof that they feel more human.

## What to expect

From a study of amounts made before the sitting (its notes are in `_Local/`, which git does not keep):

- More minutes of the player as reference hardly moved the detector. From about 43 windows to 291, the AUC of g1 went .737, .718, .702, .718, .717.
- More minutes in the piece library also did little in the offline test. 2.8 times the data gave .016 lower AUC. Adding the evening of 12-22 (81 to 95 minutes) showed nothing clear. That test used an old program and is only good for comparing.
- What did differ: against one sitting at a time, g1 gets an AUC of .489 to .627 on the two sittings of 12-22 and about .80 on the three older ones. The two sittings are those of the present game.

So the hope is that the library holds the newest sitting, not that it holds more minutes.

The newest sitting has half of the weight. If it differs from the older play, the score of the old bot can also fall.

No number is promised.
