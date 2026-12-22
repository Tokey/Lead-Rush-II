# Bench rounds of the fitted bot (HLI v3.2)

Written by `Tools/hli3/rounds.py`. A round plays several profiles in turns, so that a slow or a fast hour of the PC touches all of them alike. Every bench is four maps of 120 s. The score is [HLI v3.2](HLI_V3_METHOD.md#hli-v32-12-22): the newest matches of the player count double, the target is 90, and the detector would read 0.509 for the player. The p value is an exact Mann-Whitney test against the first profile of the round. A profile replaces the shipped one only after 8 benches per profile, p under 0.05, and a second set of runs that says the same.

## round6 (2026-12-22 17:22)

Do the player's habits, set with knobs that exist already, lower the detector? All of t0 to t3 also carry four repairs of the night before.

| Profile | What it is | Benches | HLI v3.2 | SD | Single benches | HLI v3.1 | Segments | Detector AUC | p |
|---|---|---|---|---|---|---|---|---|---|
| b0h | shipped profile, heard is not seen | 2 | **86.15** | 1.21 | 87.0, 85.29 | 83.72 | 96.3 | 0.775 |  |
| t0 | b0h with the repairs of the night | 1 | **83.82** |  | 83.82 | 80.49 | 95.8 | 0.807 | 0.6667 |
| t1 | t0 with look settings | 1 | **84.6** |  | 84.6 | 83.43 | 96.3 | 0.8 | 0.6667 |
| t2 | t0 with gun and key settings | 1 | **83.64** |  | 83.64 | 80.28 | 96.0 | 0.812 | 0.6667 |
| t3 | t0 with both | 1 | **84.51** |  | 84.51 | 81.25 | 96.5 | 0.804 | 0.6667 |

Cut short after one turn: no arm beat b0h, and the four repairs of the night seem to cost points. One bench per arm decides nothing; the next round leaves them out and adds drifting habits.

## round5 (2026-12-22 17:16)

Is it the loud guns that made the bots worse? The shipped profile and a set of repairs of the night before, each with and without the rule that a shot which is only heard does not count as an enemy who is seen.

| Profile | What it is | Benches | HLI v3.2 | SD | Single benches | HLI v3.1 | Segments | Detector AUC | p |
|---|---|---|---|---|---|---|---|---|---|
| b0 | shipped profile | 3 | **78.11** | 0.43 | 77.83, 78.6, 77.9 | 75.7 | 96.5 | 0.884 |  |
| b0h | shipped profile, heard is not seen | 1 | **87.0** |  | 87.0 | 84.27 | 96.5 | 0.762 | 0.5 |
| al | repairs of the night (trigger tail, sprint length, recoil, reload by fill) | 1 | **79.9** |  | 79.9 | 76.9 | 95.8 | 0.86 | 0.5 |
| alh | repairs of the night, heard is not seen | 1 | **84.18** |  | 84.18 | 81.15 | 95.7 | 0.8 | 0.5 |
