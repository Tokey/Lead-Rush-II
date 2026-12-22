# Plan for the new sitting of the player, written before its first log existed

Written 2026-12-22 15:14 by `claude-opus-5-6`. At that time the game was running and no match log of this sitting had been written. The user: "I'M GOING TO COLLECT full data ... so use that to evaluate hli too".

Build: the Research build of 12-22 12:33 in the play folder, match log schema 7. It is not changed during the sitting.

## Which matches are held out

- On every map with three or more accepted matches, the **second** accepted match of this sitting, in the order of recording, is held out. The first can hold warm-up, the last can hold tiredness.
- On a map with two accepted matches, the second one. On a map with one, none.
- "Accepted" is the answer of `Tools/hli3/accept_match.py`, given before any score is seen. A match that is refused does not count in the order.
- The held out matches go into no reference, no tolerance, no control and no detector. They are scored once, at the end.

## What is done, in this order

1. Every match: `accept_match.py`. The first match also: frame rate, peak turn speed (389 to 590 degrees a second expected at 4 opponents), row counts, window shape, time from death to respawn.
2. All matches, unchanged, on the frozen reference of HLI v3 and v3.1. Expected on v3: a mean of about 95.7. A mean under 88 means that something else than the player changed.
3. The shift of each measure against the three old sittings, in tolerances. A measure that moved because the log is different is repaired before the matches join anything.
4. The detector, this sitting against the three old ones: expected 0.61 to 0.79 (built as in v3) or 0.49 to 0.67 (built as in v3.1).
5. The open measures that only this log can give: aim error against the line of the round and against the view, trigger release after the last round, gap or overlap of the strafe keys, the count grid of the mouse, the measures of schema 7.
6. Then a new version of the score with the not held out matches in the reference, under a new name. HLI v3 and v3.1 stay as they are and go on being reported.
7. A new baseline of 8 benches of the shipped bot profile on the present build. Every later change is compared with it.

## What this sitting cannot show

- It is the same person. It says nothing about whether the score knows other people as human.
- Held out matches of the same sitting can show a break. They are not an independent last test; that needs another day.

## Addition at 15:15, before the first log was written: other guns

The user: "i'll have diff weapons too." The rule for the held out matches stays as it is, whatever the gun.

- Moving, looking, reacting and aiming at a target are taken from all accepted matches, with the gun noted beside every shift.
- Tapping, recoil, reloading and trigger measures are compared gun by gun. The gunplay reference stays MK18 only (parts in which the MK18 is in the hands for 90 % of the time or more), because the bots carry nothing else.
- The other guns become a first table of the player by gun. They give no gunplay score, since there is no bot and no old match to compare them with.
- In the detector, a window with another gun than the MK18 is left out: otherwise it would find the gun and not the person. The result with all guns is printed beside it.
- Shift of a measure (step 3) first with MK18 matches only, then with all. A difference between the two is the gun, not the sitting.
