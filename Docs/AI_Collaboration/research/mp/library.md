<!-- Research report by a claude-sonnet-5-5 subagent, 2026-12-18 07:26 to 07:31, for B320 (multiplayer). Not edited. -->

# Netcode foundation for a research-instrument FPS in Unity (peer-hosted now, dedicated later)

## Bottom line
Recommendation: **Architecture B**. Write a custom tick-based snapshot netcode (own serialisation, prediction, interpolation, rewind) on top of **LiteNetLib**.

This is mostly my judgement. The facts it rests on are marked "verified" below.

This session ran a limited number of web lookups. Several items are NOT verified. They are listed in section 6, and each needs a check before you commit.

## 1. Facts verified from sources

**LiteNetLib**
- Source: https://github.com/RevenantX/LiteNetLib (README and releases page).
- Delivery modes: reliable ordered and unordered, reliable sequenced, ordered unreliable, and plain UDP.
- Overhead: 1 byte for unreliable packets and 4 bytes for reliable ones.
- Other features: multiple channels, packet merging, fragmentation, MTU detection, optional CRC32C, UDP NAT hole punching, NTP time requests, multicast discovery, and IPv6.
- Built-in packet loss and latency simulation.
- Licence: MIT.
- Unity: minimum Unity 2021.2. The README recommends using the source or the OpenUPM package, not precompiled DLLs.
- Latest release seen: 2.1.5, with notes covering AOT compatibility and macOS native sockets. Earlier 2.1.x releases came in March, April and May. The page omits the year, so it is probably 2025, but I did not confirm that.
- Maintenance: active but irregular. The 2.0 and 2.1 lines saw frequent fixes.

**Unity Netcode for GameObjects (NGO) 2.x**
- Source: https://docs.unity3d.com/Packages/com.unity.netcode.gameobjects@2.7/manual/latency-performance.html
- Source: https://docs.unity3d.com/Packages/com.unity.netcode.gameobjects@2.6/api/Unity.Netcode.Components.AnticipatedNetworkTransform.html
- Source: https://mp-docs.dl.it.unity3d.com/netcode/2.2.0/advanced-topics/client-anticipation
- NGO 2.x has no full prediction with reconciliation and replay. It offers "client anticipation" instead: `AnticipatedNetworkTransform` and `AnticipatedNetworkVariable<T>`.
- Anticipation works only in client-server topologies.
- I found no lag compensation in NGO 2.x.

**GhostObjects (the newer Unity Netcode path)**
- Source: https://discussions.unity.com/t/prediction-in-gameobject-netcode-ghostobjects-released/1741239/1.md
- GhostObjects gives GameObjects the rollback prediction that Netcode for Entities has. `GhostBehaviour.PredictionUpdate()` runs the prediction.
- Requirements: Unity 6000.7 or later, Unity Netcode 7.2.0 (the renamed Netcode for Entities, package `com.unity.netcode`), and NGO 3.2.0 for hybrid use.
- Not yet available at that release: pooling, prediction error smoothing, relevancy, and prespawned scene objects.
- The post does not confirm whether server rewind is included for GameObjects.
- Your project is on "Unity 7 beta" and HDRP, so this path is plausible. It is still brand new and ties you to Unity's own tick and prediction loop.

**Unity Transport (UTP)**
- Source: https://docs.unity3d.com/Packages/com.unity.transport@2.6/manual
- Source: https://docs.unity3d.com/Packages/com.unity.transport@6.5/changelog/CHANGELOG.html
- Source: https://packages.unity.com/com.unity.transport
- Version 2.x requires Unity 2022.3 or later. The 2.6 release is for Unity 6, and the registry lists 2.7.x.
- It offers UDP and WebSocket connections, with optional pipeline stages for reliability, ordering and fragmentation.
- The 6.5 changelog says it becomes a built-in package shipped with the editor, which can complicate package pinning.
- The manual page I fetched did not mention a simulator stage. I believe a `SimulatorPipelineStage` exists (my recollection, unverified), but that page did not mention it.
- Relay is a separate Unity service, not part of the package. There is no LAN discovery and no NAT punch built in.

**FishNet**
- Source: https://fish-networking.gitbook.io/docs/readme/pro-projects-and-support
- Source: https://assetstore.unity.com/packages/tools/network/fishnet-pro-networking-evolved-287711
- Lag compensation (collider rollback) is a **Pro** feature.
- Pro is paid. The Asset Store listing shows $50 and a docs page mentions $60 via GitHub, so these conflict.
- The listing says it supports Unity 6.
- Prediction is in the core package. I did not verify details of "v2" or how it is licensed.

**Mirror**
- Source: https://github.com/MirrorNetworking/Mirror
- Source: https://mirror-networking.gitbook.io/docs/guides/snapshot-interpolation
- Licence: MIT. Lists Unity 6 support. Default transport is KCP (MIT).
- Snapshot interpolation is stable and is standalone C# with no Unity dependency.
- Lag compensation is labelled **beta**.

**Photon Fusion 2**
- Source: https://doc.photonengine.com/photon/current/pricing
- Source: https://crux.supercraft.host/blog/photon-fusion-pricing-2026/ (third-party)
- Tiers: free up to 100 CCU, then $125, $250 and $500 per month at 500, 1,000 and 2,000 CCU. Beyond that is a per-CCU rate. These figures come from a third-party guide and a blog, not Photon's pricing page.
- I could not verify the closed-source status or the self-hosting terms.

## 2. Not researched in this session (no source checked)
These were not researched at all: PurrNet, ENet-CSharp, Valve GameNetworkingSockets, Steamworks.NET, KCP transports other than Mirror's, and Quantum. Treat them as unevaluated.

The per-library control scores below are my judgement from general knowledge, not from sources.

| Option | Control over each compensation technique | Fighting required |
|---|---|---|
| NGO 2.x | Low | Own tick, NetworkTransform interpolation and anticipation are built in |
| GhostObjects / Netcode | Medium to high, Unity-defined | Unity's tick and prediction loop, a new API, and a Unity 6000.7+ requirement |
| FishNet | Medium, with Pro needed for lag compensation | Its tick and prediction model |
| Mirror | Medium | Its snapshot interpolation and beta lag compensation |
| Fusion 2 | Low, because it is closed and hosted | Closed code and CCU pricing |

## 3. Architecture A (adopt a framework) versus B (custom on a thin transport)

**A: adopt a framework**
- Benefits: replication, spawn, ownership and RPCs come ready-made.
- The core problem: your research needs each technique to be individually switchable, tunable at runtime, and fully logged. Frameworks hard-wire tick rate, interpolation and prediction in their own loops, so you would bypass or patch them anyway.
- Your game uses a CharacterController (not a Rigidbody) and custom ballistics. Rollback frameworks assume deterministic, resimulatable state, so you would have to restructure the controller for them.
- If you still wanted a framework, NGO would give the least help. Mirror is the closest to a good fit: MIT, with source access and standalone snapshot interpolation.

**B: custom deterministic-tick snapshot netcode on a thin transport**
- You own the whole stack:
  - A fixed-tick simulation.
  - Input commands sent per tick.
  - Server snapshots with delta compression.
  - Client prediction and reconciliation.
  - Interpolation with an adaptive delay.
  - Extrapolation.
  - Server rewind with conditions.
  - Local lag.
- Every technique is a runtime flag. Every decision is logged at tick resolution. This is exactly what a research instrument needs.
- The listen-server and dedicated-server setups share the same server code, so the later move to dedicated is easy.
- Cost: more engineering. Replication, spawning and serialisation have to be written. At 12 players plus bots with a small state set, this is manageable.
- Risk: bugs in reconciliation and rewind. Mitigate with a headless deterministic test harness driven by the network simulator.

**Transport choice**

| Transport | Verdict |
|---|---|
| LiteNetLib | **Recommended.** Pure C#, MIT, covers all your current needs including LAN discovery and NAT punch, plus built-in latency and loss simulation. Not tied to any Unity version beyond 2021.2. |
| Unity Transport | Fine technically, but it is tied to Unity package versions, is moving to a built-in package, and has no LAN discovery or NAT punch. A good choice only if you want Unity Relay later. |
| Raw sockets | You would rewrite reliability, fragmentation and discovery for no gain. |

**LiteNetLib simulation caveat:** its built-in simulation covers latency and loss. It may not cover reordering, duplication, bandwidth caps or per-client settings. It is also not documented in the pages I read. Plan to put your own impairment layer between the game and the transport. That layer holds a delay queue, a jitter model, a loss model, reorder and duplication, and a token-bucket bandwidth cap, all per client, and it is driven by the UI. This is my judgement. It also lets you apply the same conditions to bots, which the "bot as a separate client under network conditions" requirement needs.

**Relay later:** when you need NAT traversal, use a small relay of your own, or Steam or UTP Relay, behind a transport interface. Define one `ITransport` with two implementations so you can swap later.

## 4. What to install (no editor UI)

**Option 1: drop in the source (recommended).**
- Download the source for the 2.1.x release tag from https://github.com/RevenantX/LiteNetLib.
- Put `LiteNetLib/` into `Assets/ThirdParty/LiteNetLib/`.
- Add an assembly definition. This is optional but keeps compile times down.
- This avoids precompiled DLLs, which the README advises against.

**Option 2: OpenUPM package.**
- The README mentions OpenUPM, but I did not fetch the exact package ID or scoped-registry details. Confirm them on https://openupm.com before editing `manifest.json`.
- Typical form (unverified for this package): add a `scopedRegistries` entry for `https://package.openupm.com` with the package ID's scope, then add the dependency.

**Option 3: git URL in `manifest.json`.**
- Form: `"com.revenantx.litenetlib": "https://github.com/RevenantX/LiteNetLib.git#<tag>"`.
- I did not verify whether the repo ships a `package.json` at its root for this to work. Check first.

**Unity-side items from the repo:**
- Check the Mono and IL2CPP stripping settings. LiteNetLib 2.1.5 mentions AOT compatibility fixes, so test an IL2CPP build early.

## 5. Risks of the recommendation
- Custom netcode is a lot of work and its bugs are subtle. Build the simulator and the log first.
- Mono and IL2CPP differences in socket behaviour. Test an IL2CPP build early.
- LiteNetLib's release cadence is irregular. The MIT licence lets you vendor and patch it, so the risk is low.
- Your CharacterController needs separating into a deterministic `Simulate(state, input)` step that can be resimulated for reconciliation. Plan for that refactor.
- HDRP does not matter to the netcode, but it does affect headless server builds. Use a dedicated build that skips rendering.

## 6. What is verified and what is judgement

**Verified from a source:** the LiteNetLib features, licence, Unity minimum and release notes. NGO 2.x lacking full prediction and having anticipation only. GhostObjects and its requirements. UTP version compatibility and its pipeline stages. FishNet's lag compensation being Pro. Mirror's MIT licence, stable snapshot interpolation and beta lag compensation. Photon's free 100 CCU tier and the other tier prices (third-party figures).

**Not verified, and needs checking:**
- UTP simulator stage and its details.
- LiteNetLib's reordering, duplication and bandwidth simulation.
- The OpenUPM package ID and whether the git URL works.
- Whether GhostObjects includes server rewind.
- Fusion's closed-source and self-hosting terms.
- FishNet prediction v2.
- Everything about PurrNet, ENet-CSharp, GameNetworkingSockets, Steamworks.NET and Quantum.

**Judgement:** the framework-versus-custom recommendation, the control ratings, the impairment-layer design and the risk list.
