# How players write in the text chat, and what the bots make of it

12-23, written by claude-opus-5-6. The code is in `Assets/LR2/Runtime/UI/Chat/` and `Assets/LR2/Runtime/UI/TacticalChatSystem.Bots.cs`, the checks in `Tools/chattest/`.

## What is known about real chats

| Question | Finding | Source |
| :-- | :-- | :-- |
| How long is a line? | Median 7 characters, 90 % of the lines at most 23. 45 % are one word, 88 % at most four words. | Own count of the CONDA data (Dota 2 all chat, 1,917 matches, 49,924 lines), [1] |
| How is it spelled? | 79 % all lower case, 8 % capitals only, 0.6 % end with a full stop. | Own count, [1] |
| Who writes? | 5.8 of 10 players write in a match. The loudest one writes 37 % of all lines. | Own count, [1] |
| When? | In bursts. The median gap between two lines is 9 seconds, a tenth of the gaps are longer than 5 minutes. | Own count, [1] |
| How many lines? | 24.5 per match of ten players in Counter-Strike 2 (5.5 million lines, 224,801 matches; own division). | [2] |
| Do players write the name of the other one? | Whole name in 0.18 % of the lines, a part of it in 0.47 %. | Own count, [1] |
| What sets off an insult? | 63 % of the abusive lines in World of Tanks come after the death of the writer, most of them shortly after. | [3] |
| Is it catching? | In voice chat of a Call of Duty team mode a toxic opponent raises the own toxicity by 13.8 points when losing and by 5.5 when winning. | [4] |
| Start and end? | Greetings come early, "gg" and smileys at the end. | [5] |
| How fast do people type? | 51.56 words a minute, which is 4.3 characters a second. 1.17 % of the characters stay wrong. | 168,000 people, [6] |
| How much is toxic? | 13 % of the utterances openly, 6 % between the lines. | [1] |

Not found: numbers for the text chat of Call of Duty, the share of silent players in shooters, and how players shorten names. The numbers above come from other games, most of them from Dota 2, where a match is longer and a dead player waits longer.

## Which number in the code comes from where

| In the code | Value | From |
| :-- | :-- | :-- |
| `ChatPerson.talk` | 38 % hardly write, a few write a lot | [1] |
| `ChatPerson.speed` | 3 to 7 characters a second, median 4.7 | [6]; the median is a little higher, because players type more than most people (estimate) |
| `ChatPerson.slips` | median 0.7 % of the characters | [6], lowered, because one word is often sent without a slip (estimate) |
| `ChatPerson.caps` | 74 % lower case, 2 % always capitals, 11 % when angry | [1] |
| `ChatEngine.Compose` | short lines are preferred | [1] |
| `ChatEngine.Kill`, `tilt`, weight of the loser | the loser writes more often the angrier he is | [3], [4]; the strength is an estimate |
| `ChatEngine.Want` | about 1.3 lines a minute with 5 players, about 2.8 with 12 | estimate, set to the wish of 1 to 3 lines a minute; [2] gives a similar rate for ten players in a match of ten minutes and a lower one in a longer match |
| Share of lines with a name | about 4 % | higher than [1], so that names are heard at all (estimate) |
| Chances of an answer | 35 to 55 %, 75 % to a person | estimate |
| `ChatNames` | rules for short names | estimate, tested on the names of the game |

## How a line comes about

1. Something happens: a death, a kill, a fall, the end, a line of somebody else. It gives the people it concerns a reason to write. Most let it pass.
2. Whoever takes the reason needs a moment to notice it (0.3 to 1.6 seconds) and then free hands: dead, nobody around for three seconds, before the start or after the end.
3. The line has to fit in the time that is left. A respawn takes 2 to 3 seconds, so a dead player has 6 to 12 characters.
4. The line appears when the last letter is typed. A respawn or an attack cuts it short: of what is typed only whole words are sent, at least two and not ending in a word like "the"; otherwise the line is dropped.
5. Others read it and may answer, up to four lines deep.

The large thing that can fall is named after the map: chimney, crane or water tower. A line says only what is true in the match (streak, distance, gun, hits, the third death by the same player). No line comes twice in a match, except "gg". A session remembers the lines of the last three matches and avoids them.

## Plans of the LLM commander

The chat does not show the plan of the model. A bot of the same team calls the order that most bots got in two or three words ("push left", "hold container", "regroup"), with a side or a place only when the plan names exactly one. It is typed like every other line, at most once a minute, only for team mates, and never in a blind match, a Turing test or the side by side view. The whole plan stays in the log of the commander.

## Limits of what is said

`Settings > Gameplay > CHAT TONE`: LOBBY (swear words with a star, insults about how somebody plays), CLEAN (neither), OFF (the bots write nothing). In no setting is there a line about origin, religion, sex, orientation, disability, looks or family, no threat outside the game and no wish of harm. The game and the test hold only check sums of the forbidden words and look for them after typing slips and in cut lines too. The readable list, with phrases, is a local file outside the repository (`_Local/chat_forbidden.txt`); the test uses it when it is there.

The bots do not write in a Turing test, in a blind network match, in a replay, in the side by side view, in the aim lab and in scripted runs (`-lr2Chat` turns them on there).

## Check

`dotnet run --project Tools/chattest -- <folder of logs>` plays the recorded matches and 200 made up ones and tests words, times, lengths, rate, names and doubled lines. `play <Events.csv>` prints a match with its chat, `made 2` prints made up ones.

Result of 12-23 for 426 plays of recorded matches (5 players) and 200 made up matches (12 players): 1.3 and 2.8 lines a minute, median length 7 characters, 73 to 80 % of the bots write at least once.

## Sources

1. Weld et al., CONDA: a contextual dual-annotated dataset for in-game toxicity understanding and detection, 2021, [arXiv 2106.06213](https://arxiv.org/abs/2106.06213), data on GitHub, usydnlp/CONDA.
2. Kotaku on the Counter-Strike 2 tracker, 2026, [article](https://kotaku.com/counter-strike-2-slur-tracker-reports-17-percent-of-matches-contain-racist-and-homophobic-language-2000730500).
3. Murnion et al., World of Tanks chat, [arXiv 1907.10855](https://arxiv.org/abs/1907.10855).
4. Study of voice chat in Call of Duty: Modern Warfare III, [PMC12157061](https://pmc.ncbi.nlm.nih.gov/articles/PMC12157061/).
5. Kwak and Blackburn, Linguistic analysis of toxic behavior in an online video game, 2014, [arXiv 1410.5185](https://arxiv.org/abs/1410.5185).
6. Dhakal et al., Observations on typing from 136 million keystrokes, CHI 2018.
