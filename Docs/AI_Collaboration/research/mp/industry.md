<!-- Research report by a claude-sonnet-5-5 subagent, 2026-12-18 07:26 to 07:31, for B320 (multiplayer). Not edited. -->

# Netcode and latency compensation in competitive FPS games (2015–2026): research report for implementation

**Sourcing note.** I wrote this from established, well-known primary sources and did not fetch the pages in this run. The URLs are canonical locations I know of, but I have not re-checked them live. Values marked "(typ.)" are typical or engine defaults. Treat exact numbers for closed-source games (Apex, CoD, Valorant internals) as approximate, because those studios have published little.

---

## 1. Core building blocks

### 1.1 Tick rate, send rate, snapshot rate
- **Tick rate** is the simulation step on the server (Hz). **Send rate** is how often snapshots go out. **Update rate** is how often the client sends input packets.
- Source and CS:GO: `sv_maxupdaterate` 64, `cl_updaterate` 64 (matchmaking servers ran 64 tick and the community ran 128). `cl_cmdrate` is the client input rate. CS2 moved to sub-tick: the server stays at 64 Hz, but the input carries a sub-tick timestamp fraction, and the server applies shots and movement at the exact fractional time.
- Overwatch: 63 Hz server tick, with client input sent every tick. Valorant: 128 Hz on all servers. Apex: 20 Hz at launch, 60 Hz later. Fortnite: 30 Hz. Call of Duty: 20 Hz on older titles and 60 Hz or more on recent ones.
- Rule: keep the simulation tick fixed (accumulator loop). Send rate is a divisor of tick rate. Expose both separately.
- Sources:
  - https://developer.valvesoftware.com/wiki/Source_Multiplayer_Networking
  - https://developer.valvesoftware.com/wiki/Lag_compensation
  - https://www.youtube.com/watch?v=W3aieHjyNvw (Overwatch GDC 2017, "Overwatch Gameplay Architecture and Netcode")

### 1.2 Client-side prediction and server reconciliation
- **Algorithm** (Gambetta, Fiedler, Overwatch):
  1. The client samples input each tick and tags it with a monotonically increasing **sequence number**.
  2. The client applies the input locally at once and stores it in a ring buffer, together with the predicted result.
  3. The client sends the last N inputs in each packet (redundancy, typically 3 to 5, to survive loss).
  4. The server processes inputs in order and replies with the authoritative state plus the **last processed sequence number**.
  5. On receiving a snapshot, the client discards inputs with sequence <= ack. It then rewinds to the server state and **replays** the remaining unacked inputs. If the replayed result differs from the previous prediction by more than an epsilon, a misprediction occurred.
- **Smoothing corrections.** Do not snap. Keep a "visual offset" (the difference between old and new predicted position) and decay it exponentially (half-life about 50–100 ms). Snap only above a threshold (typ. 1–2 m for FPS). Rendering uses the physics position plus the decaying offset. Unreal's CharacterMovement uses a similar smoothing path.
- **Pitfalls:**
  - Non-deterministic movement code (floating point, variable dt) causes constant mispredictions. Use a fixed dt for movement.
  - Predicting things you cannot roll back (spawned projectiles, ammo) creates duplicates. Use predicted IDs or cosmetic-only prediction.
  - Replay cost grows with RTT. Cap the unacked window (typ. 1 second).
  - Moving platforms and other players' pushes need the same rewind treatment.
- Sources:
  - https://www.gabrielgambetta.com/client-side-prediction-server-reconciliation.html
  - https://gafferongames.com/post/what_every_programmer_needs_to_know_about_game_networking/

### 1.3 Entity interpolation and adaptive interpolation delay
- **What it does.** Remote entities are rendered in the past, between two received snapshots, so motion is smooth despite 20–60 Hz updates.
- **Source engine:** `cl_interp_ratio` 2 means the interpolation delay is ratio / updaterate. The default 2 / 64 = 31.25 ms means one lost packet can be absorbed. The effective value is `max(cl_interp, cl_interp_ratio / cl_updaterate)`. `cl_interp` default is 0.0156 s (CS:GO).
- **Overwatch (GDC 2017):** the interpolation delay is adaptive. It is set from measured jitter and loss so the buffer stays just deep enough, and the client keeps a **snapshot jitter buffer** sized in ticks (typ. 2–3 ticks).
- **Adaptive algorithm (implementable):**
  1. Track the arrival intervals of snapshots and compute the EWMA of the mean and deviation.
  2. Target delay = `base_interval * k + z * jitter_stddev` (k = 1–2, z about 2–3), clamped between a min (typ. 2 ticks) and a max (typ. 100–200 ms).
  3. Change the delay slowly by playing time slightly faster or slower (1–5 percent), never by jumping.
  4. If the buffer underruns, extrapolate for a limited time (see 1.4) and raise the target.
- **Pitfalls:** a delay that is too low means jerky motion on loss, and one that is too high is a gameplay disadvantage because enemies are rendered further in the past. The interpolation delay is also added to the lag-compensation rewind, so it affects hit registration.
- Sources:
  - https://gafferongames.com/post/snapshot_interpolation/
  - https://www.gabrielgambetta.com/entity-interpolation.html
  - https://developer.valvesoftware.com/wiki/Source_Multiplayer_Networking

### 1.4 Extrapolation (dead reckoning) with limits
- Predict a remote entity forward from its last velocity (optionally with acceleration) when there is no newer snapshot.
- **Limits** (typ.):
  - Cap at 100–250 ms. Source's `cl_extrapolate_amount` is 0.25 s.
  - Fade out the velocity to zero over the cap.
  - Never extrapolate through geometry. Use a collision check, or only extrapolate in free space.
  - Clamp the max speed.
- **Pitfalls:** overshoot on direction changes makes entities pop. Prefer interpolation, and use extrapolation as a fallback only.
- Source: https://developer.valvesoftware.com/wiki/Source_Multiplayer_Networking and https://www.gabrielgambetta.com/entity-interpolation.html

### 1.5 Server-side rewind (lag compensation) for hit validation
- **Algorithm** (Valve, Overwatch "favor the shooter"):
  1. The server keeps a ring buffer of **hitbox/transform history** per player per tick (typ. 1 s, or at least the max-unlag window plus the interpolation delay).
  2. A shot command arrives carrying the **client's view time**: the tick the shooter was rendering, i.e. `server_tick_client_saw - interp_ticks`. In Source: `targettick = cmd.tick_count - lerp_ticks`, where lerp is the client's interpolation amount.
  3. The server rewinds all other players to that time. Between two stored ticks it **interpolates** exactly as the client did (the reconstruction must match the client's interpolation).
  4. It performs the hit trace against the rewound hitboxes, applies damage, then restores the current positions.
- **Limits and anti-abuse (shipped values):**
  - Source: **max unlag 200 ms** (`sv_maxunlag` 0.2). If `latency + interp` exceeds it, the shot is compensated only up to that, so high-ping players must lead targets.
  - Source also validates the command tick: the difference between the server's computed time and the client's claimed tick must be under 200 ms, or it is clamped.
  - Overwatch caps compensation by ping and by a maximum lead.
  - Valorant uses 128 Hz history and caps rewind.
  - Validate that the client's claimed tick lies in [server_tick - max_rewind, server_tick].
  - Reject shots when the weapon cooldown has not elapsed (server-side fire-rate check).
- **Pitfalls:**
  - "Shot behind cover" (the victim dies after being safe for a moment): this is inherent to favor-the-shooter. Mitigate with the cap and a lower ping limit.
  - Rewind animation state too (hitboxes follow the pose), and rewind crouch state.
  - Do not rewind the shooter themselves, since they are predicted.
- Sources:
  - https://developer.valvesoftware.com/wiki/Lag_compensation
  - https://www.gabrielgambetta.com/lag-compensation.html
  - https://www.youtube.com/watch?v=W3aieHjyNvw

### 1.6 Hybrid: client-authoritative hits with server sanity checks
- **Battlefield** and some mobile or console titles let the client report a hit (victim ID, hit position, timestamp). The server validates:
  - Line of sight from the shooter's position (known to the server) to the claimed hit point against world geometry.
  - The claimed hit point lies within the victim's rewound hitbox plus a tolerance (typ. 0.3–1 m).
  - Distance and weapon range.
  - The timestamp is within the rewind window.
  - Fire rate, ammo, and a max hit-rate statistic.
- **Pros:** the shooter's screen matches the result exactly. **Cons:** it is easy to cheat if validation is loose, so use a tolerance cap and statistical detection.
- Source (Battlefield 4 netcode, DICE): https://www.gdcvault.com/play/1018030/ (and the DICE blog "Battlefield 4 netcode" in the Frostbite docs). I could not verify the exact DICE URL, so treat it as approximate.

### 1.7 Projectiles and grenades
- Options:
  1. **Server-authoritative, client-predicted cosmetic** projectile: the client spawns a visual immediately, the server spawns the real one, and the client swaps or reconciles on the replicated spawn (the Unreal pattern, matching by a predicted ID).
  2. **Fast-forward ("catch-up") on spawn:** the server spawns the projectile and advances it by the shooter's latency (capped, typ. <= 100–200 ms), so it appears where the shooter expects.
  3. Slow projectiles are not rewound against hitboxes. Fast-forwarding is used, with a cap.
  4. Hitscan uses rewind. Grenade explosions use current server positions, since the blast is area-based and world-driven.
- Pitfalls: rubber-banding of predicted projectiles, double explosions, and a fast-forward that tunnels through geometry (sweep the fast-forward path in sub-steps).
- Source: Unreal docs https://docs.unrealengine.com/ ("Networking and Multiplayer" and projectile prediction in Lyra/ShooterGame). Lyra uses a similar approach, though I could not pin down the exact page.

---

## 2. Game-by-game notes

| Game | Key techniques and values |
|---|---|
| **CS:GO / Source** | 64 or 128 tick, `cl_interp_ratio` 1–2, lag compensation with 200 ms cap, client input redundancy, `net_graph`. Wiki: https://developer.valvesoftware.com/wiki/Source_Multiplayer_Networking |
| **CS2** | Sub-tick: inputs timestamped within the tick, server applies at the fractional time. Valve's announcement and the later community analysis (Valve's "Counter-Strike 2" blog, 2023). Not a fix for interpolation delay. |
| **Overwatch** | GDC 2017: ECS, deterministic client prediction, command buffer on the server (inputs arrive early and are queued), **time dilation** of the client tick when the server buffer is too full or empty (the server tells the client to speed up or slow down by a few percent), favor-the-shooter, ping cap, adaptive interpolation, and an optional higher bandwidth mode. Video: https://www.youtube.com/watch?v=W3aieHjyNvw |
| **Valorant** | 128 tick, Riot Direct (private backbone), network buffering option (a small input buffer that trades latency for smoothness), and peeker's-advantage analysis in Riot's tech blog. https://technology.riotgames.com/news/peeking-valorants-netcode and https://technology.riotgames.com/news/valorant-128-tick-servers |
| **Apex Legends** | Source-derived, 20 Hz then 60 Hz; Respawn's Titanfall netcode talk covers prediction and rewind. Little official detail, so treat numbers as approximate. |
| **Call of Duty** | Peer-hosted historically, then dedicated servers. Lag compensation. The killcam is rebuilt from server-recorded history (the server replays the killer's view from stored snapshots). Public detail is limited. |
| **Halo Reach** | "I shot you first" is an issue with client-side hit detection and host advantage (Bungie's GDC talk "I Shot You First!", 2011): https://www.gdcvault.com/play/1014345/I-Shot-You-First-Networking |
| **Battlefield** | Client-side hit detection with server validation, a high-frequency bubble (more updates near the player), and a 60 Hz server in BF4 and later. |
| **Fortnite / Unreal** | Replication Graph, Iris (the new replication system in UE5), Network Prediction plugin (experimental), Mover and CharacterMovementComponent with client move buffering, lag compensation via Unreal's rewind in the Lyra and Valley of the Ancient samples. https://docs.unrealengine.com/5.0/en-US/replication-graph-in-unreal-engine/ and https://dev.epicgames.com/documentation/en-us/unreal-engine/introduction-to-iris-in-unreal-engine |
| **Rocket League** | Physics prediction with rollback and replay of server-side state (GDC 2018, Jared Cone, "It IS Rocket Science! The Physics of Rocket League Detailed"): https://www.gdcvault.com/play/1024972/ . Input buffer management keeps the server queue near a target depth. |
| **Tribes** | Tribes networking model: ghosting, priority-based update scheduling, and guaranteed or unguaranteed message classes (Frohnmayer and Gift, GDC 2000). Origin of priority-based replication. |
| **Quake 3** | Snapshot delta model: the server sends deltas relative to the last acked snapshot, with full-state fallback when the baseline is too old. |
| **GGPO / rollback** | Deterministic simulation, input delay plus rollback. Relevant to fighting games, not to large-state FPS, but the idea of resimulation after a late input maps onto prediction replay. http://ggpo.net |

---

## 3. Glenn Fiedler's series (core reference)
- Snapshot interpolation: https://gafferongames.com/post/snapshot_interpolation/
- Snapshot compression (quantisation, delta against the baseline, bit packing): https://gafferongames.com/post/snapshot_compression/
- State synchronization and priority accumulator: https://gafferongames.com/post/state_synchronization/
- Reliable ordered messages (sequence plus ack bitfield): https://gafferongames.com/post/reliable_ordered_messages/
- Packet fragmentation and reassembly: https://gafferongames.com/post/packet_fragmentation_and_reassembly/
- Reliability and flow control (ack bitfield, RTT): https://gafferongames.com/post/reliability_ordering_and_congestion_avoidance_over_udp/
- Jitter buffer concept: covered in the snapshot interpolation and networked physics posts.
- Key ideas to copy: keep MTU-safe packets (about 1200 bytes), a 32-bit ack bitfield, a priority accumulator for bandwidth-limited replication, and delta compression with a baseline acknowledged by the client.

---

## 4. Other required topics

### 4.1 Delta compression and bandwidth for 12 players
- Quantise positions (e.g., 1/64 m or 16-bit per axis within map bounds), rotations (smallest-three quaternion, or yaw/pitch at 10–12 bits each), and velocity (derive it, or send it coarsely).
- Delta against the last acked baseline, with a per-field dirty bit. If the baseline is too old, send a full snapshot.
- Rough budget: a player state of about 20–30 bytes quantised, times 12 players, about 300 bytes per snapshot. At 30 Hz that is about 9 KB/s (about 72 kbps) per client downstream. Typical targets are 20–100 kbps per client for 12 players. Upstream input at 60 Hz with 3x redundancy is roughly 10–20 kbps.
- Add a per-client bandwidth cap and a priority accumulator (nearby or visible entities first).

### 4.2 Clock synchronisation
- NTP-style: the client sends t0, the server replies with its server time ts, and the client receives at t1. `RTT = t1 - t0`, `offset = ts + RTT/2 - t1`. Take samples repeatedly, keep the min-RTT samples (or a median), and smooth the offset. Re-sync periodically (every 1–5 s).
- Align the client's tick so its inputs arrive at the server just before they are needed (Overwatch time dilation): the client targets `server_tick + RTT/2 + buffer`. The server reports the buffer depth and the client speeds up or slows down its tick by up to about 5 percent.

### 4.3 Input delay, buffering, time dilation
- The server keeps a small per-player command queue (typ. 1–3 ticks). Too empty means starvation (repeat the last input or drop it). Too full adds latency, so tell the client to slow down.
- Rocket League: the same principle, with the server targeting a queue depth.
- The Valorant "network buffering" setting: Minimum, Moderate, Maximum. A larger buffer smooths jitter at the cost of latency.

### 4.4 Peeker's advantage
- Roughly, the peeker (moving) sees the defender after their own latency `~ RTT_peeker/2 + interp + tick`, while the defender sees the peeker only after the full pipeline of both players' latencies. Riot's analysis: the advantage is about the sum of the peeker's one-way latency plus the defender's one-way latency plus interpolation delay and tick delays, so reducing tick time (128 Hz) and interpolation delay reduces it. Source: https://technology.riotgames.com/news/peeking-valorants-netcode
- Mitigations: higher tick rate, lower interpolation delay, a lag-compensation cap, ping limits, and a server-side shot-validation window.

### 4.5 Lag switch protection
- Detect with gaps in the command stream followed by bursts, or with the timestamp drift of client clocks against the server. Limit how many ticks of commands the server will accept in a burst (typ. cap about 100–200 ms worth). Beyond that, drop or clamp the commands, or kick. A speed hack check: the total movement time consumed by a client must not exceed the elapsed server time (a "time budget" or token bucket, with a small tolerance of a few ticks).

### 4.6 Host advantage in listen-server games and mitigation
- The host has zero latency and wins ties. Mitigations: add artificial delay to the host's inputs (Halo does so), run lag compensation for the host as well so remote players' hits count at their time, give the server player the same interpolation delay, dedicated servers, and ping-based matchmaking. Host-added input delay equal to the average client RTT/2 is a common option.

### 4.7 Host migration
- Needs the full authoritative state on all clients (or at least on candidates). The new host is chosen by lowest ping or the lowest ID, and it re-establishes the session with the others by reconnecting. It is complex. For a first version, end the match, or save state periodically on a backup candidate.

### 4.8 NAT traversal and LAN discovery
- Options: direct IP with port forwarding, UDP hole punching with a rendezvous (STUN-like) server, relay fallback (TURN-like), and platform services (Steam Datagram Relay, Epic Online Services). For a direct IP plus LAN design: LAN discovery by UDP broadcast on a well-known port (host answers a probe with name, player count, and version), or mDNS/multicast.
- Sources: https://datatracker.ietf.org/doc/html/rfc5389 (STUN), https://datatracker.ietf.org/doc/html/rfc8445 (ICE), https://partner.steamgames.com/doc/features/multiplayer/networking

### 4.9 Network condition simulation
Model each of the following as an independent setting, applied per direction (up and down):
- **Latency:** a fixed base plus a jitter distribution. Choices include uniform, normal (Gaussian), and Pareto-normal or Pareto for heavy tails. Clamp so packet order is preserved unless reordering is enabled.
- **Loss:** random (Bernoulli) loss, or **Gilbert-Elliott** burst loss. It is a two-state Markov chain (Good and Bad) with transition probabilities p (Good to Bad) and r (Bad to Good), and a loss probability in each state (e.g., 0 in Good, 0.5–1.0 in Bad). Mean burst length is 1/r.
- **Reordering:** with probability p, hold a packet back by an extra delay.
- **Duplication:** with probability p, deliver twice.
- **Bandwidth limit:** a token bucket with a queue (drop-tail or limited length), which adds queueing delay and bufferbloat.
- **Tick-rate or send-rate limit:** throttle how often snapshots are sent.
- Reference tools: Linux `tc netem` (delay, jitter, loss, duplicate, reorder, corrupt, rate): https://man7.org/linux/man-pages/man8/tc-netem.8.html ; Clumsy (Windows), Network Link Conditioner (macOS), Unity Transport's Simulator pipeline stage (packet delay, jitter, drop percent, fuzz factor): https://docs.unity3d.com/Packages/com.unity.transport@latest. Also Unreal's `Net PktLag`, `PktLoss`, `PktOrder`, and `PktDup` console commands, and Source's `net_fakelag`, `net_fakeloss`, `net_fakejitter`.
- In-process: put a delay queue (min-heap keyed on delivery time) on both send and receive paths. A bot client with its own simulated conditions is a simply a separate client instance whose transport goes through the shaper.

### 4.10 Debug overlays and telemetry
- Source `net_graph 1–4`: FPS, ping, loss, choke, in/out rate, update rate, lerp. Show: RTT (current, min, max, jitter), loss in and out, choke, snapshot rate, interpolation delay (actual vs target), jitter buffer depth, prediction error and number of corrections per second, replay length (inputs), rewind amount used on the server, bandwidth in and out, clock offset, server tick vs client tick, command queue depth, and extrapolation percentage. Provide graphs (a rolling 5–10 s) and a CSV or JSON log export for analysis.

### 4.11 Killcam and replay from server-recorded snapshots
- The server (or each client) keeps a rolling buffer of snapshots (positions, aim angles, weapon state, events) for the last N seconds (typ. 5–10 s). On death, the server sends the killer's data stream (the killer's view state over the last few seconds), or all clients already hold it because they received the snapshots. The killcam then plays back the recorded snapshots through the **same render path** as the live view (same interpolation, camera, FX, and sight rendering), which is the requirement for the killcam to look identical to the player view. Source's SourceTV and replay systems use the same snapshot stream. The CoD killcam is similar in concept, per public descriptions.
- For P2P without a server: every peer records the snapshots it receives, and the killer's peer sends a compact input and aim stream (aim angles, ADS state, weapon, shots) for the last seconds. Because the data is compact (quantised, about 30–60 Hz), it works without a dedicated server.
- Pitfall: if the killcam uses a different camera rig, post-processing, or sight rendering path than the live view, visual differences like sight glare appear. Reuse the live pipeline and feed it recorded state.

### 4.12 Bots in networked matches
- Options: server-side bots (simulated on the host and replicated like players, which is cheapest), or **bot as a separate client** that connects through the real network stack, so it goes through the same simulated latency, loss, prediction, and rewind code (needed for realistic testing). Mark bots in the lobby and tag them in the replicated state. Bot inputs should go through the same command path (so server validation, rewind, and fire-rate checks apply equally). Bots must not use hidden knowledge, to keep the fairness comparable to humans (relevant for a Turing-test style experiment). Keep bot fill count and difficulty configurable. Record per-bot network conditions for the experiment log.

---

## 5. Prioritised checklist of toggles and settings

**Priority 1: must have (core correctness)**
1. Server tick rate (e.g., 30/60/64/128 Hz), fixed timestep.
2. Snapshot send rate (divisor of tick), client command rate, input redundancy count (1–8).
3. Client-side prediction on/off (own player), with reconciliation on/off.
4. Misprediction smoothing: on/off, decay half-life (ms), snap threshold (m).
5. Entity interpolation on/off; interpolation delay mode (fixed ms, ratio in ticks like `cl_interp_ratio`, adaptive).
6. Adaptive interpolation: target jitter multiplier (z), min and max delay, adaptation speed (time-scale percent).
7. Extrapolation on/off, max extrapolation time (ms), velocity fade, collision-aware flag.
8. Server lag compensation (rewind) on/off, max rewind (ms, default 200), history length, rewind interpolation on/off, apply to hitscan and to projectiles separately.
9. Network simulation: base latency, jitter amount and distribution, loss percent, burst loss (Gilbert-Elliott p, r, loss-in-bad), reordering percent and delay, duplication percent, bandwidth cap (kbps), per-direction and per-client (including bots).
10. Net graph / debug overlay toggle with selectable metrics, and CSV logging.

**Priority 2: important (fairness and anti-abuse)**
11. Client hit-detection mode: server-authoritative with rewind, or client-authoritative with server validation (tolerance in m, LOS check on/off).
12. Ping cap for compensation (max RTT considered), and a kick or limit threshold.
13. Command queue (input buffer) target depth and time dilation on/off, max tick speed adjustment (percent).
14. Clock sync: sample count, resync interval, smoothing.
15. Speed-hack or time-budget check on/off and tolerance; lag-switch burst cap.
16. Host advantage mitigation: artificial host input delay (ms), lag compensation for the host.
17. Projectile and grenade mode: client-predicted cosmetic, fast-forward on spawn (cap ms), server-only.
18. Time warp (conditional): enable only when RTT exceeds a threshold, with rewind amount cap and a "favor the shooter" or "favor the defender" bias slider.

**Priority 3: efficiency and quality**
19. Delta compression on/off and baseline ack, quantisation precision for position, angles, and velocity, full-snapshot interval.
20. Per-client bandwidth budget and priority accumulator (relevance by distance and visibility), and "high-bandwidth mode".
21. Packet size or MTU limit and fragmentation on/off; reliable channel for events versus unreliable for state.
22. Jitter buffer size for inputs on the server and for snapshots on the client.
23. Network buffering preset (Minimum, Moderate, Maximum) like Valorant.

**Priority 4: session, lobby and experiment features**
24. Lobby: max humans (12), bot fill, per-bot skill, per-bot simulated network condition (bot as separate client), map, mode, round count, and friendly-fire and other rules.
25. Discovery: direct IP, LAN broadcast discovery port, and a version check.
26. Host migration on/off (or end-match fallback), reconnect window.
27. Killcam: on/off, length, source (server history or peer stream), identical render path as the live view, and also available in multiplayer.
28. Turing-test multiplayer options: proctor role (watching and acting as if playing while the bot plays), always-human tester in every round, per-round opponent type (human or bot), bot shown on the client's screen, and logging of conditions and results.
29. Deterministic seed and replay recording of the netcode run for reproducing a bug or an experiment, and a telemetry export (per-second RTT, jitter, loss, correction counts, rewind used).
30. Presets: "LAN", "Good broadband", "Mobile", "Bad Wi-Fi", "Satellite", with all of the above applied together, plus a per-setting override.

---

## 6. Key pitfalls summary
- The lag-compensation reconstruction must use the same interpolation as the client rendered, or hits miss by a visible margin.
- Never trust client-reported times beyond a clamp, and never trust client-reported hit positions beyond a tolerance and a LOS check.
- Keep prediction deterministic (fixed dt, same code path on client and server).
- Adaptive delays must change smoothly. A sudden change is visible as stutter.
- Loss is bursty in the real world, so test with Gilbert-Elliott and not only random loss.
- Test with the bot as a separate client under shaped conditions, so prediction, reconciliation, and rewind are exercised the same way as for a human.
