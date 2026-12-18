<!-- Research report by a claude-sonnet-5-5 subagent, 2026-12-18 07:26 to 07:31, for B320 (multiplayer). Not edited. -->

# Latency compensation taxonomy (Liu, Xu, Claypool): research report

## 0. Sources and confidence

I opened and read the full text of these:
- Liu, Xu and Claypool, "A Survey and Taxonomy of Latency Compensation Techniques for Network Computer Games", ACM Computing Surveys 54(11s), Art. 243, 2022, DOI 10.1145/3519023. I read the WPI tech-report preprint WPI-CS-TR-21-06: https://ftp.cs.wpi.edu/pub/techreports/pdf/21-06.pdf
- The authors' interactive taxonomy: https://web.cs.wpi.edu/~claypool/papers/lag-taxonomy/ (the Time Warp page was readable: https://web.cs.wpi.edu/~claypool/papers/lag-taxonomy/TimeWarp.html)
- Liu and Claypool, "The Impact of Latency on Target Selection in First-Person Shooter Games", MMSys 2023: https://web.cs.wpi.edu/~claypool/papers/3d-selection-23/paper.pdf
- Sun and Claypool, "Evaluating Streaming and Latency Compensation in a Cloud-based Game" (Drizzle): https://web.cs.wpi.edu/~claypool/papers/drizzle/paper.pdf
- Tokey, Boudaoud, Spjut and Claypool, "Adaptive Time Delay for Improving Player Experience and Fairness in FPS Games with Network Latency", FDG 2026: https://web.cs.wpi.edu/~claypool/papers/adaptive-fdg-26/paper.pdf
- Tokey et al., "The Effects of Network Latency on the Peeker's Advantage in FPS Games", FDG 2024: https://web.cs.wpi.edu/~claypool/papers/peeker-fdg-24/paper.pdf. I read only the abstract and some parts of the body.

Two things I could not confirm:
- Search snippets only (not full text): Lee and Chang's "On Shot Around a Corner" (https://www.aminer.org/pub/59ae3c592bbe271c4c7212ab/on-shot-around-a-corner-in-first-person-shooter-games), the Unity Netcode "server rewind" docs (https://docs.unity3d.com/Packages/com.unity.netcode@1.8/manual/server-rewind.html), and a WPI student report on time warp in FPSci (https://digital.wpi.edu/downloads/tm70mz68b).
- The Valve "Source Multiplayer Networking" page returned HTTP 403. All Valve and engine numbers below (interp 100 ms and so on) are my own background knowledge. They are marked **[inferred]** and not verified in this session.

The paper is a survey. It defines each technique in prose and a figure and does not give algorithms or parameter tables. Sections 2 and 3 below combine the paper's definitions with **[inferred]** implementation detail.

## 1. The taxonomy as the paper gives it

The paper has four main groups and eleven base technique types. It reviews 82 peer-reviewed papers (Table 1) and about 20 developer blogs (Table 4).

The paper frames latency as hurting two things, and each technique trades between them (its Fig. 2):
- **Responsiveness**: the time from input to visible result.
- **Consistency**: how far a client's world differs from the server's and from other clients'.

Latency also hurts player performance and QoE (quality of experience).

The tree (the paper's own names):
1. **Feedback**: audible or visual information based on latency, without changing game state.
   - 1.1 Latency Concealment
   - 1.2 Latency Exposure
2. **Prediction**: estimate game state at a client without the server's official state.
   - 2.1 Self-Prediction
   - 2.2 Other-Prediction, which has two children:
     - 2.2a Interpolation
     - 2.2b Extrapolation (dead reckoning is the specific form)
   - 2.3 Speculative Execution
3. **Time Manipulation**: alters the virtual time used to compute state or resolve actions.
   - 3.1 Time Delay, which has three children:
     - 3.1a Time Warp
     - 3.1b Incoming Delay
     - 3.1c Outgoing Delay
4. **World Adjustment**: modify game state to be easier, as if latency were lower.
   - 4.1 Control Assistance
   - 4.2 Attribute Scaling

The paper's Fig. 3 also marks techniques as Client, Server or Either. Techniques marked Client cannot run in thin-client cloud gaming. I could not read which techniques carry which label, because it is a figure.

### 1.1 Latency Concealment (Feedback; client)
- **Definition**: visually masks client-to-server latency so input feels responsive. Examples are muzzle flash and recoil on trigger pull before the server confirms a hit, and a vehicle revving and kicking up dust before the server approves the move.
- **Variants**:
  - Echo or immediate animation played while waiting for confirmation. The paper cites "padding" and Chen et al. [23].
  - Image warping, from simple camera re-projection to temporal updating of animated content. In VR this is "late warp". The paper explicitly files image-warp "time warp" here, not under Time Warp.
- **Costs**: none to game state. The risk is a visible effect that the server then contradicts.

### 1.2 Latency Exposure (Feedback; client UI)
- **Definition**: shows the player how large their latency is.
- **Forms in the literature**:
  - Numeric "ping", or signal-style bars.
  - A gauge.
  - An area of uncertainty that grows with latency (Vaghi et al.).
  - A wireframe volume around an object that grows with latency (Fraser et al.).
  - A "shadow" or ghost showing the estimated server position (Wikstrand et al.).
  - Visual emphasis on event timing.
  - "Magnitude decorators": numbers, translucency, colour, pulsing or oscillation (Gutwin et al.).
- **Commercial games**: Halo (2011) and Valorant (2020). Table 4 counts 2 blogs.

### 1.3 Self-Prediction (Prediction; client)
- **Also called**: client-side prediction.
- **Definition**: predict the local player's own state (movement, aim) from input before server confirmation. The server may accept the prediction or reject it and force a correction.
- **Literature**:
  - The "optimism" design pattern (Burgess, Shelly and Katchabaw).
  - "Echo" (Chen et al.).
  - Look-ahead pose prediction for head-mounted displays.
  - Neural-network or high-frequency mouse prediction of touch or cursor positions (Le et al., Antoine et al.).
  - Savery's smooth versus abrupt correction study.
- **Commercial games**: QuakeWorld 1996 (up to 200 ms), Call of Duty: Black Ops III, Overwatch, Half-Life, GGPO, Valorant. 4 blogs.
- **Cost**: a visible snap or jolt on misprediction.

### 1.4 Interpolation (Prediction, Other-prediction; client)
- **Definition**: predicts past states of other players' objects between two known snapshots. Rendering is deliberately behind real time, so the client always has a "future" snapshot to blend towards.
- **Purpose**: smooths display when the render rate exceeds the update rate.
- **Variants**:
  - Local perception filters (Sharkey; Smed). Remote objects are held closer to true state near the local player so the local view stays smooth.
  - Smooth corrections toward the true state (Savery's toolkit).
- **Evaluated in**: Counter-Strike: Global Offensive (Lee and Chang), where it improved accuracy.
- **Commercial games**: Half-Life, Black Ops III, Overwatch, Watch Dogs 2, Unity FPS Sample. 5 blogs.

### 1.5 Extrapolation (Prediction, Other-prediction; client)
- **Definition**: predicts future states of other players' objects assuming current behaviour continues.
- **Complexity axis (their Fig. 9)**, from simple to complex:
  - last position plus velocity (dead reckoning);
  - then acceleration and orientation;
  - then forces and mass;
  - then environment, routes and intent;
  - then past behaviour, machine learning or AI control.
- **Dead reckoning variants named in the paper**:
  - Orientation threshold in addition to the position threshold (Yu and Choy; Zang and Georganas).
  - Taylor-expansion refinement (Hanawa).
  - Adaptive thresholds by area of interest or interest management (Cai; Jaya).
  - Motion-pattern or personal-habit models (Kharitonov; Li et al.).
  - Content-based dead reckoning (Schirra).
  - Physics and interest models of the avatar (Yahyavi).
  - Behaviour profiles (Gao).
  - Terrain and human-behaviour factors (Chen and Liu).
  - Attraction and repulsion between objects (Li and Chen).
  - Synchronised clocks with timestamps (Aggarwal), plus fairness by equalising extrapolation error.
  - Precomputed updates sent before the threshold is breached (Duncan and Gracanin).
  - Convergence algorithms to smooth error correction (Palant).
  - Threshold accumulated over time instead of an instantaneous distance (Roberts).
  - ML that decides whether dead reckoning will be accurate (Duarte).
  - Extrapolation combined with incoming delay (Zhang; Ishibashi).
- **Known artifact**: dead players still shooting (Mauve). Time warp is the proposed fix.
- **Cheat risk**: prediction may be incompatible with cheat detection (Cronin).
- **Research volume**: the most-published technique, 41 of 82 papers.
- **Commercial games**: Age of Empires, Half-Life, Halo, GGPO, Overwatch (up to 1000 ms), MechWarrior Online, Watch Dogs 2, Rocket League (up to 600 ms), Modern Warfare. 10 blogs, the most of any technique.

### 1.6 Speculative Execution (Prediction; client with server help)
- **Definition**: precompute possible future game states for several possible inputs and adopt the one matching the actual input. This removes a round trip. Unused states are discarded.
- **Literature**: only one peer-reviewed example, Outatime (Lee et al.). It predicts input, renders parallel states for input that is hard to predict, repairs with "corrective rendering", and uses time warp with state checkpointing to bound error propagation. An id Software patent (Kopietz) associates each input with a motion vector applied to the rendered frame.
- **Commercial games**: none documented in Table 4.

### 1.7 Time Delay (Time Manipulation; parent)
- **Definition**: buffer updates so latency is uniform across clients. Delay for client i is D − l_i, where D = max(l_i). Equal latency means fairer play and more consistent state, at the cost of responsiveness for the low-latency players.
- **Research volume**: the most-published group in time manipulation.

### 1.7a Time Warp (also called lag compensation, latency compensation or rollback; server)
- **Definition**: the server rolls back game state to when the player acted on the client, applies the action, then rolls forward to the present.
- **Artifact**: "shot around the corner". The defender has already reached cover on the server and is rolled back into the line of fire. The paper's Fig. 12 shows this.
- **History**: Jefferson 1985 (virtual time), then Mauve 2000 (formalised for games).
- **Rewind limit**: commercial FPS games cap how far back the server rolls. Lee and Chang [85] propose an "advanced time warp" in which a client that sees it is currently safe on its local clock can block the rollback. This is the paper's only mention of conditional time warp.
- **Commercial games**: Half-Life (Bernier 2001 and later), GGPO (fighting games), Overwatch, MechWarrior Online, Injustice 2 and Mortal Kombat, Unity FPS Sample, Valorant (two Riot posts), various fighting games. 9 blogs.

### 1.7b Incoming Delay (a.k.a. local lag; client or server)
- **Definition**: buffer player actions before applying them so actions are applied everywhere at the same time. Client A delays its own action by its latency to the server plus the server's latency to B.
- **Variants**:
  - Local lag (send input immediately, apply it late) and remote lag (buffer incoming state like streaming media). Both are from Savery.
  - Bucket synchronisation (Diot).
  - Sync-in and sync-out (Lin).
  - Server-side delay scaled by the number of nearby clients (Paik).
  - Tuning the amount per action type (Brun).
  - Self-prediction plus incoming delay (Chen).
  - Incoming delay plus extrapolation outside the buffer (Zhang; Ishibashi).
  - Holding packets from low-delay clients on the server (Le and Liu).
  - Incoming delay plus interpolation (Xu and Wah).
- **Research volume**: 19 papers, second to extrapolation.
- **Commercial games**: Halo, Overwatch, Modern Warfare, Injustice 2, Mortal Kombat, fighting games, Valorant. 7 blogs.

### 1.7c Outgoing Delay (server or client)
- **Definition**: buffer or delay outbound messages so they arrive simultaneously at different clients. Delay = latency of the slowest client minus this client's latency.
- **Variants**:
  - Server-side outgoing delay with a game-type-specific cap (Zander).
  - Input buffering in peer-to-peer (Wikstrand).
  - Concatenating updates into one larger packet over a delay window (Kaiser).
  - Cloud-game delay inversely proportional to each client's latency, with a maximum threshold (Li et al.).
- **Commercial games**: none listed.

### 1.8 Control Assistance (World Adjustment; client)
- **Definition**: adjusts the outcome of input to cover inaccuracy caused by latency. The amount can be proportional to latency.
- **Forms**:
  - Target or bullet magnetism (bends a shot toward the target).
  - Sticky targets (reduced cursor gain near a target).
  - Aim dragging.
  - Area cursor, target gravity and auto lock-on (Vicencio-Moreira et al.).
- **Evidence**: most studies were not about network latency. Ivkovic (local latency) and Sabet (cloud) are exceptions. The paper says most control-assistance techniques have not been assessed against latency.

### 1.9 Attribute Scaling (World Adjustment; either side)
- **Definition**: change numeric attributes or world parameters so actions are easier at higher latency.
- **Examples**:
  - Smaller obstacles.
  - Faster avatar.
  - More health or armour.
  - Longer hit window in fighting games (Xu and Wah).
  - A ball that slows near the player (Shen and Zhou).
  - Longer action deadlines.
  - Lower required precision.
  - Less randomness.
  - Fewer required actions per minute.
  - Softer consequences of mistakes (Sabet et al.).
  - Wider pipe gaps in Flappy Bird (Lee et al.; Salay and Claypool, who also let the player adjust manually).
  - Slower interaction pace (Vaghi).
- **Commercial games**: none documented. The paper calls the space "as broad and deep as games themselves".

Table 2 publication counts, as far as the extracted table lets me read them: extrapolation 41, incoming delay 19, with the other techniques fewer.

## 2. First-person-shooter implementation checklist

**All of this section is [inferred]**, from the paper's definitions plus general industry practice. Defaults are my suggestions and are not taken from the papers, except where stated.

The base assumption is an authoritative server. In peer-to-peer play the host acts as the server.

| Technique | Data kept | Per-tick algorithm | Parameters and defaults |
|---|---|---|---|
| Concealment | Pending-action queue | Play muzzle flash, recoil, sound and tracer on fire. Reconcile hit markers when the server confirms. Optionally fade or retract effects that contradict the server. | Toggle. Predicted hit-marker on/off. |
| Exposure | Smoothed RTT, jitter, loss | Draw ping and loss text, bars and an optional ghost or shadow at the server-side position, with uncertainty growing with RTT. | Style (text, bars, ghost). Colour thresholds, for example green below 50 ms, yellow 50 to 100, red above 100. |
| Self-prediction | Input history with sequence numbers, ring buffer of predicted states | Apply input locally at once. On each server state: drop acknowledged inputs, rewind to the server state, replay the unacknowledged inputs, and smooth the visual error. | Toggle. Max predicted inputs (about 30 to 60 ticks). Correction mode: snap above a threshold (for example 0.5 m), otherwise smooth over 100 to 200 ms. |
| Interpolation | Per-remote-entity snapshot buffer | Render at now minus interp_delay. Find the two surrounding snapshots and lerp position and slerp rotation. | interp_delay about 2 snapshot intervals (about 100 ms at 20 Hz). Valve ships 100 ms [inferred]. Range 0 to 250 ms. Toggle. Adaptive on/off. |
| Extrapolation | Last state per entity | If no snapshot is newer than the render time, advance position by velocity times dt (optionally with acceleration). Fade out and hold after a limit. | Max extrapolation about 100 to 250 ms. Valve uses 250 ms [inferred]. Model: velocity-only, velocity plus acceleration, or none. |
| Dead reckoning (sender side) | Last sent state | Send an update when the actual state differs from the receiver's prediction by more than the threshold (position, orientation, time-accumulated error). | Position threshold about 0.1 to 0.5 m. Orientation threshold 5 to 10 degrees. Heartbeat of at least 1 to 2 Hz. |
| Speculative execution | Fork of local state per candidate input | Hard in an FPS. A practical subset is predicting fire or jump a frame ahead and rolling back on mismatch. | Optional, off by default. It is the one technique with almost no prior art. |
| Time warp | Server ring buffer of past world states (positions and hitboxes) per tick | On a fire command with client timestamp or tick: compute the rewind target (client view time, which includes interpolation delay), cap it, rewind targets only, ray-cast, restore. | Max rewind, defaults 200 to 250 ms. Quake-style engines allow 1 s [inferred]. Evidence for about 250 ms at 4 m/s: Lee and Chang abstract (snippet). Toggle. Hitscan or projectile. |
| Conditional / limited time warp | Same, plus target state | Apply rules before accepting a rewound hit (see section 3). | Rewind cap. Optional defender-in-cover veto. |
| Incoming delay (local lag) | Queue of timestamped actions | Delay local effect of input by a fixed amount, send immediately, execute at time + D on all peers. | D 0 to 250 ms. Mauve used 250 ms in a teleoperation application. Per-action D. |
| Outgoing delay | Per-client send queue | Hold messages to nearer clients by (max RTT − own RTT). | Cap, for example 100 to 150 ms. Per-game-type target. |
| Adaptive time delay | Per-pair interaction state | Detect possible interaction (line of sight or proximity). Ramp the delay of the lower-latency player up to the other's latency, and back down on disengagement. | See section 3. |
| Control assistance | Target list in view cone | Bend or slow the aim toward the nearest target within an angle, scaled by latency. | Strength about 0 to 1, scaled by RTT. Types: magnetism, sticky, gravity. |
| Attribute scaling | Per-client latency estimate | Scale hitbox size, damage, reload deadline and so on as a function of latency. | Per-attribute curves, clamped, applied to the high-latency player. |

## 3. Variants named in the literature

- **Conditional or limited time warp**
  - **Rewind cap**: commercial FPS games bound how far back the server rolls. Lee and Chang report a 250 ms limit is reasonable at 4 m/s movement (search-result snippet only). The Unity Netcode docs advise 250 to 500 ms of history (snippet).
  - **Client-local safety check**: the Lee and Chang "advanced lag compensation" [85] lets a client prevent rollback when it is already safe. This is the paper's only conditional rule.
  - **Advantage to the defender**: I found no published rule in the Claypool-group papers. A sensible rule is to reject a rewound hit if the target was behind cover in the current tick and had been for more than N ms. This is my suggestion.
  - **Evidence for the need**: the peeker's-advantage study found a moving peeker beats a stationary defender, and the advantage depends mostly on the defender's latency. A demo-paper summary says it is about 30% at a 60 ms defender latency, but this is a search snippet.
  - **Student report** (https://digital.wpi.edu/downloads/tm70mz68b): time warp increases shots around the corner as shooter-to-server latency rises, and QoE improves when players know the network conditions.
- **Time delay equalised across players**: the formula is D − l_i, in the paper, in Zander, and in Tokey et al.
- **Adaptive time delay** (Tokey, Boudaoud, Spjut and Claypool, FDG 2026)
  - **What it does**: adds delay to the lower-latency player only while players may be interacting.
  - **How the studies detected interaction**: ray from the chest, ray from the head, or proximity plus line of sight.
  - **Adaptation strategies compared**:
    - Instant: the next frame.
    - Abrupt: 50 to 100 ms, or over 3 to 6 frames.
    - Smooth: 1 to 2 s, or "a few seconds" in one study.
    - Keep on/off: once on, stay on at the target level.
  - **Delay levels tested**: 50, 100 and 150 ms in two studies, and 100 and 200 ms in another.
  - **Design implications the authors state**: smooth ramps over about 1 to 2 seconds; instant switching can be worse than fixed delay; benefits show above 100 ms; multi-player chain effects are unsolved; latency changes over time are not yet handled; and a smoothing window is suggested for that.
- **Interpolation delay and extrapolation limits**: see rows in section 2. The paper's guidance is conceptual only.
- **Latency exposure**: see 1.2.
- **Aim assistance and target scaling**: see 1.8 and 1.9.

## 4. What user studies found

- **Latency effects (paper section 2.2, cited studies)**
  - Quake III tolerance threshold about 150 to 180 ms (Armitage).
  - Players say about 120 ms is the maximum tolerable, and accept 150 ms in Counter-Strike and Unreal Tournament 2003 (Dick).
  - Latency and jitter as low as 100 ms degrade performance and QoE in Unreal Tournament 2003 (Quax).
  - Skilled and competitive players are more sensitive (Amin; Liu).
  - In Counter-Strike: Global Offensive, going from 125 ms to 25 ms improves accuracy about 2%, score about 15% and QoE about 20% (Liu).
  - Higher-skill players are more affected by latency.
  - Precision and deadline classify how sensitive an action is (Claypool and Claypool).
  - Studies using commercial games are confounded by the engine's built-in compensation.
- **Self-prediction and time warp** (Liu and Claypool, MMSys 2023, 39 participants)
  - **Method**: custom FPS shooter. Network latency 0, 50, 100 and 150 ms added with `tc netem`. Local latency 25 or 100 ms. Conditions: none, time warp, self-prediction, both.
  - **Slope without compensation**: each additional 100 ms of latency adds about 2 s to the first hit and 1.5 s to the second (linear fit, R² about 0.96).
  - **Each technique alone**: self-prediction and time warp are comparable, and each reduces the latency slope.
  - **Both together**: nearly flat, so network latency had no statistically significant effect on elapsed time (R² 0.03, p = 0.82), accuracy or QoE.
  - **Which helps QoE more**: self-prediction a bit more than time warp.
  - **Local latency**: compensation cannot fix it. With 100 ms local latency, performance is still worse than at 25 ms even with both techniques on.
  - **Target motion**: still targets took about half the elapsed time and gave twice the accuracy. Jumping did not significantly hurt the shooter.
- **Time warp and visual glitches** (Sun and Claypool, Drizzle, 30 participants)
  - **Setup**: a 2D arcade shooter with projectile weapons. Added latency 0, 100, 200, 400 and 800 ms. Time warp on versus off, blind to the participant. The server rewound the world by the added latency each 30 Hz loop.
  - **Performance**: without time warp, score fell as an exponential decay. With time warp the decline was smaller.
  - **Responsiveness rating**: about the same with and without time warp.
  - **Consistency rating**: clearly lower with time warp (more visual "glitches").
  - **CPU cost**: time warp and state copying were among the heaviest server loads.
  - **Future work named**: hitscan weapons, aim assist and time delay.
- **Peeker's advantage** (Tokey et al., FDG 2024, 24 users, casual and tournament sessions)
  - **Method**: moving peeker against a stationary defender at a corner.
  - **Finding**: the advantage is driven mostly by the defender's latency, is greatest when the peeker is farthest from the corner, and is smaller in tournament play.
  - **Magnitude** (from the FDG 2026 related-work text and the demo-paper summary): defenders at 120 ms had about a 30% disadvantage.
- **Time delay versus adaptive time delay** (Tokey et al., FDG 2026, 35 + 23 + 38 users)
  - **Studies**: Zombiefield (single player), Last Stand and Color Clash (two player).
  - **QoE**: adaptive beats fixed time delay at high latency. At 200 ms in Last Stand, mean QoE was 50% higher. At 150 ms in Color Clash it was 25% higher. For 100 ms or more, adaptive was better in all three studies. In Zombiefield the benefit was smaller because delay stayed on for more of each round.
  - **Fairness**: adaptive is comparable to fixed time delay, and both are fairer than no delay. With one player at 0 ms and one at 200 ms, the high-latency player scored significantly lower with no delay.
  - **Strategy**: smooth ramping gave the best QoE. Instant adaptation was worse than fixed delay on average.
- **Other cited findings**
  - Small continuous jitter had no significant effect on accuracy or experience (Schmid et al.).
  - Lee and Chang evaluated interpolation in Counter-Strike: Global Offensive and found it improves accuracy.
  - Smooth correction beats abrupt correction when fixing inconsistent state, per Savery's study [117] (the paper does not give numbers).

## 5. Commercial games that use each technique (the paper's Table 4)

| Game and year | Techniques named |
|---|---|
| QuakeWorld 1996 | Self-prediction (up to 200 ms) |
| Age of Empires 2001 | Extrapolation |
| Half-Life 2001, 2017 | Extrapolation, interpolation, time warp, self-prediction |
| Halo 2011 | Extrapolation, incoming delay, latency exposure (up to 300 ms) |
| GGPO 2012 | Self-prediction, extrapolation, time warp |
| Call of Duty: Black Ops III 2016 | Interpolation, self-prediction |
| Overwatch 2016, 2019 | Extrapolation, incoming delay, interpolation, self-prediction, time warp (up to 1000 ms) |
| MechWarrior Online 2016 | Extrapolation, time warp |
| Watch Dogs 2 2017 | Extrapolation, interpolation |
| Rocket League 2018 | Extrapolation (up to 600 ms) |
| Injustice 2 and Mortal Kombat 2018 | Incoming delay, time warp (up to 300 ms) |
| Unity FPS Sample 2018 | Interpolation, time warp |
| Call of Duty: Modern Warfare 2019 | Extrapolation, incoming delay |
| Fighting games 2019 | Incoming delay, time warp |
| Valorant 2020 | Time warp (two posts); incoming delay, latency exposure and self-prediction (20 to 50 ms) |

Totals across the 20 blogs: extrapolation 10, time warp 9, incoming delay 7, interpolation 5, self-prediction 4, exposure 2. Twelve of the 20 are FPS games. The paper says most AAA network games probably use some compensation, so the table is a lower bound.

## 6. Suggested toggle list for the checklist

1. Latency concealment: muzzle effects, predicted hit marker, reconcile mode.
2. Latency exposure: ping text, bars, server-position ghost.
3. Self-prediction: with correction mode (snap or smooth) and threshold.
4. Interpolation: delay in ms, adaptive on/off.
5. Extrapolation: max ms, model, fade-out.
6. Dead-reckoning send thresholds: position, orientation, accumulated error, heartbeat.
7. Speculative execution: off by default.
8. Time warp: max rewind, hitscan or projectile, and conditional rules (client-safe veto, defender-in-cover veto).
9. Incoming delay (local lag): ms, per-action.
10. Outgoing delay: cap, equalise target.
11. Adaptive time delay: interaction detector (line of sight, proximity, both), ramp time, ramp curve, on/off hysteresis.
12. Control assistance: magnetism, sticky, gravity, scaling by RTT.
13. Attribute scaling: per-attribute curves.

For any bot-as-separate-client network simulation, the natural test matrix is the paper's grid: latency 0, 50, 100 and 150 ms (plus 200 ms for adaptive time delay) crossed with each toggle. Local latency should be kept separate, since compensation cannot fix it.
