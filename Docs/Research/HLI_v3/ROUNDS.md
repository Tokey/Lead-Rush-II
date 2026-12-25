# Bench rounds of the fitted bot (HLI v3.2)

Written by `Tools/hli3/rounds.py`. A round plays several profiles in turns, so that a slow or a fast hour of the PC touches all of them alike. Every bench is four maps of 120 s. The score is [HLI v3.2](HLI_V3_METHOD.md#hli-v32-12-22): the newest matches of the player count double, the target is 90, and the detector would read 0.509 for the player. The p value is an exact Mann-Whitney test against the first profile of the round. A profile replaces the shipped one only after 8 benches per profile, p under 0.05, and a second set of runs that says the same.

## round16 (2026-12-25 05:15)

Is the bot still as human-like after the movement of Alpha 1.10 (new steps, slide, roll, gun at a wall, no climbing onto other soldiers)? Six benches of the new build in the morning of 12-25 against the eight of the last set on the build before.

| Profile | What it is | Benches | HLI v3.2 | SD | Single benches | HLI v3.1 | Segments | Detector AUC | p |
|---|---|---|---|---|---|---|---|---|---|
| g1 | the bot in the game, on the build of 12-23 | 8 | **87.72** | 1.6 | 90.23, 85.74, 88.74, 86.8, 87.12, 89.57, 86.44, 87.13 | 83.98 | 96.3 | 0.746 |  |
| g1m | the same bot with the movement of Alpha 1.10 | 6 | **88.24** | 1.11 | 89.92, 87.94, 88.76, 88.61, 86.78, 87.41 | 84.23 | 96.3 | 0.736 | 0.4908 |

Yes. On HLI v3.3, the ruler that decides, the new build reads 88.7 (87.1 to 91.1, detector AUC 0.730) and the old one 89.1 (86.9 to 92.4, AUC 0.722), a difference inside the spread of single benches. The two sets were not played in turns, and small changes (under about 2 points) cannot be seen with this many benches. The bot stays as it is.

## round15 (2026-12-23 22:20)

Does the bot come nearer to 90 when it reloads by how full the magazine is, sixth by sixth as the player does, and lets go of the trigger later? Seven benches in the evening of 12-23 against the 21 of the bot in the game.

| Profile | What it is | Benches | HLI v3.2 | SD | Single benches | HLI v3.1 | Segments | Detector AUC | p |
|---|---|---|---|---|---|---|---|---|---|
| g1 | the bot in the game (recorded pieces of the player) | 21 | **87.98** | 1.44 | 89.32, 90.66, 89.17, 87.8, 87.05, 89.27, 88.52, 85.16, 88.47, 86.83, 87.96, 87.87, 87.67, 90.23, 85.74, 88.74, 86.8, 87.12, 89.57, 86.44, 87.13 | 84.07 | 96.3 | 0.74 |  |
| g3 | g1, reloads more often with a half empty magazine, longer sprays | 7 | **88.41** | 1.1 | 86.24, 88.14, 89.55, 88.31, 89.15, 88.28, 89.21 | 82.9 | 96.5 | 0.735 | 0.4991 |

No gain, so the bot stays as it is. On HLI v3.3 the seven benches read 89.4 +- 1.0 against 89.3 for the 21 of g1. The set was planned with eight benches and stopped after seven, because the machine was needed and nothing pointed to a gain. What is left between the bot and 90 lies within the spread of single benches; more recordings of the player are the next thing that can help.

## round14 (2026-12-23 17:05)

Does the second set say the same? Eight new benches each, in turns, on the new build with the merged code.

| Profile | What it is | Benches | HLI v3.2 | SD | Single benches | HLI v3.1 | Segments | Detector AUC | p |
|---|---|---|---|---|---|---|---|---|---|
| b0h | shipped profile, everything by rule | 8 | **84.23** | 1.23 | 84.09, 82.51, 85.57, 84.99, 83.19, 85.22, 85.41, 82.87 | 81.78 | 95.8 | 0.8 |  |
| g1 | pieces of the player's own play, with his reload habit and repaired keys | 8 | **87.72** | 1.6 | 90.23, 85.74, 88.74, 86.8, 87.12, 89.57, 86.44, 87.13 | 83.98 | 96.3 | 0.746 | 0.0002 |

Yes. On HLI v3.3 g1 reads 89.1 (86.9 to 92.4, detector AUC 0.722) and b0h 82.7 (80.4 to 84.7, AUC 0.825), p = 0.0001. Over both sets all 16 benches of g1 (mean 89.1) are above all 16 of b0h (82.3). The last exam used the held out matches of the player, which no piece and no reference had seen (held_exam.py, run once): detector AUC 0.64 for g1 and 0.86 for b0h, p = 0.0001; on the matches that were known 0.61 and 0.78. Passed. g1 is in the game since 12-23: in the research build and, by the decision of the player whose recordings it plays, in the public edition Alpha 1.9.

## round13 (2026-12-23 16:18)

Is g1 really better than the bot in the game, b0h? First set: eight benches each, in turns, on one build.

| Profile | What it is | Benches | HLI v3.2 | SD | Single benches | HLI v3.1 | Segments | Detector AUC | p |
|---|---|---|---|---|---|---|---|---|---|
| b0h | shipped profile, everything by rule | 8 | **83.32** | 1.3 | 81.77, 83.59, 85.24, 81.9, 82.12, 83.22, 84.61, 84.08 | 81.07 | 95.7 | 0.813 |  |
| g1 | pieces of the player's own play, with his reload habit and repaired keys | 8 | **87.72** | 1.26 | 89.27, 88.52, 85.16, 88.47, 86.83, 87.96, 87.87, 87.67 | 84.03 | 96.5 | 0.748 | 0.0003 |

Yes, for this set. On HLI v3.3, the ruler that decides, g1 reads 89.2 (85.2 to 91.7, detector AUC 0.721) and b0h 82.0 (79.4 to 84.2, AUC 0.834); every bench of g1 is above every bench of b0h (permutation test p = 0.0001). The rule asks for a second set of eight each that says the same before a profile comes into the game. That set runs on the new build, into which the code of g1 was merged.

## round12 (2026-12-23 15:38)

Do repairs of the recorded keys (at walls, at respawn, between two recorded pieces) help the version with the player's own play?

| Profile | What it is | Benches | HLI v3.2 | SD | Single benches | HLI v3.1 | Segments | Detector AUC | p |
|---|---|---|---|---|---|---|---|---|---|
| f10 | pieces of the player's own play, with his reload habit | 4 | **88.04** | 2.29 | 86.88, 86.27, 87.64, 91.38 | 83.81 | 97.0 | 0.748 |  |
| g1 | f10 with repaired keys: at walls, at respawn, between two pieces | 4 | **88.67** | 1.59 | 90.66, 89.17, 87.8, 87.05 | 84.41 | 96.3 | 0.726 | 0.4857 |
| g2 | g1 that keeps the trigger down for a moment when the enemy goes out of sight | 4 | **89.09** | 0.88 | 90.09, 89.56, 88.31, 88.39 | 83.94 | 96.7 | 0.726 | 0.3429 |

Probably, but it is not shown yet. On HLI v3.3, the ruler that decides, g1 reads 89.9 (92.1, 92.0, 87.7, 88.0), g2 89.4 and f10 87.6 in the same hours; with four benches each this can be chance (p 0.20 and 0.17). The held trigger of g2 brings nothing on top, so g1 goes on alone. It now plays eight benches in turns with the bot in the game, b0h. If it is really better, a second set of eight on the new build must say the same before it comes into the game.

## round11 (2026-12-23 08:45)

Does looking at the places where enemies usually appear help the version with the player's reload habit?

| Profile | What it is | Benches | HLI v3.2 | SD | Single benches | HLI v3.1 | Segments | Detector AUC | p |
|---|---|---|---|---|---|---|---|---|---|
| f10 | pieces of the player's own play, with his reload habit | 4 | **88.69** | 1.0 | 89.83, 88.41, 89.04, 87.47 | 85.46 | 96.6 | 0.731 |  |
| f13 | f10 that also looks at the places where enemies appear | 4 | **85.77** | 1.01 | 86.71, 84.6, 85.24, 86.51 | 83.09 | 96.9 | 0.789 | 0.0286 |

No. On the stricter score v3.3 the new look rule reaches 87.7 against 88.5 for f10 in the same hour, and on v3.2 it is lower in every bench. f10 stays the best version: 88.4 on v3.3 over seven benches, against 82.4 for the bot in the game. The next step is to find what the detector still sees in f10.

## round10 (2026-12-23 06:38)

Does a bot that replays short pieces of the player's own mouse and key recordings, chosen to fit its situation, beat the profile that makes them by rule?

| Profile | What it is | Benches | HLI v3.2 | SD | Single benches | HLI v3.1 | Segments | Detector AUC | p |
|---|---|---|---|---|---|---|---|---|---|
| b0h | shipped profile, everything by rule | 6 | **84.55** | 1.64 | 87.51, 82.75, 84.63, 84.8, 84.16, 83.47 | 82.25 | 96.1 | 0.797 |  |
| f8 | look and keys from the player's recordings, first working form (f7 and f8) | 4 | **84.53** | 2.44 | 87.3, 81.46, 84.12, 85.26 | 83.32 | 96.1 | 0.797 | 1.0 |
| f9 | f8 with three engine faults repaired and a price on calm seconds and wild flicks | 3 | **86.88** | 1.5 | 88.6, 86.21, 85.83 | 83.26 | 96.5 | 0.764 | 0.0952 |
| f10 | f9 with the player's habit of reloading half full magazines | 3 | **87.91** | 1.96 | 89.2, 88.88, 85.66 | 85.58 | 96.4 | 0.743 | 0.0476 |

Yes. On HLI v3.3, the ruler that decides, f9 scores 87.9 (88.3, 87.8, 87.7) and f10 88.3 (90.6, 88.0, 86.3) beside 82.9 for the shipped profile in the same hour (83.9, 82.7, 82.0). One bench of f10 is the first ever above 90, but the lead of f10 over f9 is well inside the noise. Neither goes into the game yet: that takes more benches and the exam on the matches of the player that were held out. The largest difference left is where the bots look when an enemy comes into view: 37 to 40 degrees away, the player 14 to 22 (measured on the form before f9). The next round works on that. A fault found on the way: one match of the first f10 bench had been saved in another folder because two games wrote the same file at the same moment; the bench was scored again with all four maps (90.6; 92.7 with three maps was not valid).

## round9 (2026-12-22 21:22)

Do new rules for the view, the keys and the gun, measured from the player's own matches, beat the profile without them?

| Profile | What it is | Benches | HLI v3.2 | SD | Single benches | HLI v3.1 | Segments | Detector AUC | p |
|---|---|---|---|---|---|---|---|---|---|
| b0h | shipped profile, heard is not seen | 2 | **82.88** | 0.21 | 83.03, 82.73 | 80.99 | 95.9 | 0.823 |  |
| c2k | b0h with the player's way of using the keys | 2 | **82.45** | 2.31 | 84.08, 80.82 | 80.51 | 96.6 | 0.834 | 1.0 |
| c2v | b0h with rules for the view (contact, after a string, reload, after a kill) | 1 | **75.91** |  | 75.91 | 75.32 | 94.0 | 0.889 | 0.6667 |
| c2 | view, look, keys and mood together | 1 | **72.86** |  | 72.86 | 72.05 | 94.5 | 0.918 | 0.6667 |
| cL | only the first look rules | 1 | **80.74** |  | 80.74 | 79.33 | 96.2 | 0.853 | 0.6667 |
| cK | only the first key rules | 1 | **77.48** |  | 77.48 | 76.01 | 95.7 | 0.885 | 0.6667 |
| cG | only the first gun rules | 1 | **78.61** |  | 78.61 | 73.9 | 94.8 | 0.867 | 0.6667 |
| c1a | all first rules together | 2 | **72.38** | 1.86 | 71.07, 73.7 | 69.77 | 94.1 | 0.919 | 0.3333 |

No. Every new rule made the bot easier to tell apart, although each of them brought its own numbers closer to the player: the rules draw their values one by one, so the look comes out too smooth and too regular. No bench may decide alone, but none of these profiles is near b0h, which stays. In the player's own twelve matches of the evening the same bot was rated 95 to 100 by the player. New ruler HLI v3.3 with these matches in it: b0h 82.1 (10 benches, SD 1.6, detector AUC 0.837), m1 83.9 (3 benches); the detector now reads 0.50 for the player. The next round plays pieces of the player's own mouse movements that fit the situation, instead of making them by rule.

## round8 (2026-12-22 18:22)

Do the look settings, with drifting habits (m1) or at a middle size without them (p1), beat the profile without them?

| Profile | What it is | Benches | HLI v3.2 | SD | Single benches | HLI v3.1 | Segments | Detector AUC | p |
|---|---|---|---|---|---|---|---|---|---|
| b0h | shipped profile, heard is not seen | 8 | **83.98** | 1.82 | 87.0, 85.29, 84.19, 82.72, 83.06, 85.43, 81.58, 82.6 | 81.38 | 96.2 | 0.808 |  |
| m1 | b0h with look settings and drifting habits | 6 | **84.8** | 1.79 | 85.66, 87.4, 83.25, 85.57, 82.46, 84.47 | 82.63 | 95.9 | 0.791 | 0.345 |
| p1 | b0h with look settings at a middle size | 4 | **82.71** | 1.25 | 84.39, 82.8, 81.45, 82.21 | 81.45 | 96.2 | 0.826 | 0.2828 |

No. 18 benches: m1 is 0.8 points above b0h (p 0.35), p1 1.3 below (p 0.28), both inside the noise of about 1.8 points per bench. Settings of the rules that exist are used up; b0h, about 6 points above the shipped profile, stays the base. The next round needs new rules in the bot: the view that stops dead when an enemy appears, the enemy watched too exactly during a reload, and the forward key let go too early at middle range. Two more benches of p1 ran too slowly and are left out; the Saltworks game of v5p1_4 had 69 samples per second.

## round7 (2026-12-22 17:54)

Do habits that drift during a match (mood) lower the detector, alone and with the look and gun settings?

| Profile | What it is | Benches | HLI v3.2 | SD | Single benches | HLI v3.1 | Segments | Detector AUC | p |
|---|---|---|---|---|---|---|---|---|---|
| b0h | shipped profile, heard is not seen | 4 | **84.8** | 1.81 | 87.0, 85.29, 84.19, 82.72 | 82.55 | 96.4 | 0.797 |  |
| m0 | b0h with drifting habits | 2 | **83.69** | 0.7 | 84.18, 83.19 | 81.47 | 96.0 | 0.81 | 0.5333 |
| m1 | m0 with look settings | 2 | **86.53** | 1.23 | 85.66, 87.4 | 83.49 | 96.2 | 0.768 | 0.2667 |
| m2 | m1 with gun settings | 1 | **84.64** |  | 84.64 | 81.09 | 95.6 | 0.792 | 1.0 |

Cut short after two turns. Drifting habits alone change nothing. With the look settings (m1) the mean is higher, but two benches decide nothing: m1 plays on in round 9. The second bench of m2 is left out, because it ran at 54 samples per second on Saltworks while other work used the PC; the second bench of m1 had 70 there, also under the wanted 75.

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
