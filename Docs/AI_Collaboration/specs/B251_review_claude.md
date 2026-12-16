# Review of the recoil code (`B251`)

Reviewer: Claude (claude-opus-5-5), 12-15 18:45. This job was planned for Gemini (G5), so that the author does not review its own code. Gemini is off since 18:28 and the user asked Claude to do its tasks. This review therefore comes from the same model that wrote the code, which is weaker than a review by another model.

Read: `LR2RecoilKick.cs`, the recoil part of `LR2Firearm.cs`, `SightPivotLayer.cs`, `WeaponDefinition.cs`, `LR2ContentBuilder.cs` (the values).

## Found and fixed

**The kick was shown late and weak at normal frame rates.** A shot added its push at the start of a frame, and the same frame then let the gun swing for its full length before it was drawn. At 60 frames per second one frame is 16.7 ms, but the kick peaks after about 6 ms, so the highest point lay between two pictures. Computed for a single round of the Mk18, as a share of the real peak that is seen in at least one picture:

| Frames per second | Before | After |
|---|---|---|
| 30 | 19 % | 95 to 100 % |
| 60 | 72 % | 95 to 100 % |
| 144 | not computed | 95 to 100 % |
| 240 | not computed | 95 to 100 % |

Pushes now wait until the step of the frame is done and start 9 ms into the swing (`Lead`, before 6 ms). The motion after the peak is the same. The film runs for `B251` ran at 62 to 65 frames per second (median of the frame times in `recoil_trace.csv` and `clip_trace.csv`), so the kick in the game is now somewhat stronger than in the tables of `B251.md` above "After the fix".

## Checked, no fault found

| Question | Answer |
|---|---|
| Can a value become infinite or not a number? | No. The settle time is held at 20 ms or more, and the step has no division by the frame time |
| Does the result depend on the frame rate? | No. The step is the exact solution of the damped oscillation for any length of frame |
| Is memory allocated per frame? | No |
| Is the state cleared? | Yes, on cancel, on death, when the gun is put away and when the soldier is not the one on screen |
| Do the bot bench and the scripted runs change? | No. The new recoil is off there unless `-lr2RecoilV2` is given |

## Left as they are

- The Mk23 has `climb` 1.10 and `first` 1.2, but both are read only with a recoil pattern, and the pistol has none. Its climb comes from the punch. The numbers do no harm.
- When a player looks straight up, the view cannot go higher, and the punch can come back further than it went up. The difference is at most the punch of one burst (below 1 degree).
- `SoldierController.cs:771` calls `Mathf.SmoothStep(0.12f, 0.92f, AimBlend)` as if it were the shader function of the same name. In Unity it means something else: the result runs from 0.12 to 0.92. Bots and the bench use this line, so it was not changed here.
