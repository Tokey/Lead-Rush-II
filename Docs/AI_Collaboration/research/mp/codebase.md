<!-- Research report by a claude-sonnet-5-5 subagent, 2026-12-18 07:26 to 07:31, for B320 (multiplayer). Not edited. -->

# LR2 netcode hook map (read-only study)

All paths are relative to `Assets/LR2/Runtime` unless they start with `ProjectSettings` or `Packages`. Line numbers come from the working tree as it is now, which is uncommitted and ahead of HEAD. I changed no files and ran no Unity or build. Two values are marked "inferred" because I did not confirm them in an editor: the physics step and the API level.

## 11 and 12. Platform, assemblies, physics timing

- **Unity version:** `ProjectSettings/ProjectVersion.txt` says 7000.0.0b1 (Unity 7 beta). Render pipeline is HDRP 17.7.0.
- **Packages (`Packages/manifest.json`):** `com.unity.inputsystem` 7.0.0, `com.unity.ai.navigation` 2.0.17, `com.unity.multiplayer.center` 3.0.0, `com.unity.ugui` 7.0.0, `com.unity.timeline`.
  - There is no Netcode for GameObjects, Transport, Mirror or LiteNetLib. No project code uses sockets. The multiplayer-center package is only the editor advisor.
  - `com.unity.modules.unitywebrequest*` is present and the LLM client uses it.
  - `System.Net.Sockets` (UDP) is available from the .NET profile, so a self-written transport is possible without a new package.
- **Assemblies:**
  - `LR2/Runtime/LR2.Runtime.asmdef` is one runtime assembly, namespace `LR2`, `autoReferenced: true`, `allowUnsafeCode: false`.
  - It references `FPSAnimationFramework.Runtime`, `KAnimationCore.Runtime`, `RecoilAnimation.Runtime`, `KinemationDemo.Runtime`, `Unity.InputSystem`, `Unity.TextMeshPro`, `UnityEngine.UI`, `Unity.AI.Navigation`, and the HDRP Core and HDRP Runtime assemblies.
  - `Kinemation/LR2.FpsFramework.asmref` also adds code to the Kinemation assembly.
  - Editor code is in `LR2/Editor/LR2.Editor.asmdef`. Every asmdef has `allowUnsafeCode: false`, and `ProjectSettings.asset:949` has `allowUnsafeCode: 0`.
  - A netcode assembly would need its own asmdef that references `LR2.Runtime`, or sit inside it. `LR2.Runtime` must not reference the new assembly back, so hooks have to be events or interfaces on the `LR2.Runtime` side. Enabling unsafe means editing the asmdef or `ProjectSettings.asset:949`.
- **Scripting backend:** `ProjectSettings.asset:926` only lists `Android: 1`, so Standalone uses the Mono default. I found no IL2CPP setting in `Editor/LR2BuildPipeline.cs`. API compatibility is `apiCompatibilityLevel: 6` (line 1034), which I infer is .NET Standard 2.1.
- **Physics:**
  - `ProjectSettings/TimeManager.asset` stores the fixed timestep as a rational (numerator 141120000, count 2822399). I infer that is about 0.02 s (50 Hz), but did not confirm it. `Maximum Allowed Timestep` is 0.3333.
  - `DynamicsManager.asset:21` has `m_SimulationMode: 0`, the automatic FixedUpdate simulation. `m_AutoSyncTransforms: 0`.
  - Gameplay does not run in FixedUpdate. The only FixedUpdate users are the grenade rigidbody (`Weapons/LR2Grenade.cs:330`) and ragdolls.
  - `Ballistics.Fire` calls `Physics.SyncTransforms()` at `Weapons/Ballistics.cs:43` before it raycasts.
- **Layers (`Core/LR2Layers.cs`):**

| Layer | Index | Notes |
|---|---|---|
| Default | 0 | |
| Obstacle | 3 | |
| Water | 4 | |
| Character | 8 | CharacterController capsules, never hit by bullets |
| Hitbox | 9 | per-bone damage colliders, raycast only |
| Ragdoll | 10 | |
| PlayerClip | 11 | |
| Debris | 12 | |

  - `BulletMask` = Default | Obstacle | Water | Hitbox | Ragdoll.
  - Hitbox ignores collision with every layer (`LR2Layers.cs:56`, applied at BeforeSceneLoad).
- **Running two copies on one PC:** `ProjectSettings.asset:106` has `runInBackground: 0`, so the unfocused instance pauses. `Core/LR2RunFlags.cs:36-40` sets `runInBackground = true` only for automated runs. A host plus a client on one machine needs the same treatment, for example with a new run flag.
- **Frame rate:** `LR2Settings.Apply` (`Core/LR2Settings.cs:189-203`) sets vsync and `targetFrameRate` from user settings. Frame generation, frame warp and an upscaler (`LR2FramePresenter`, `UpscalerBackend`) also run. The simulation is therefore variable-rate and frame-rate dependent.

## 1. Player: `Characters/SoldierController.cs` (1909 lines) and `SoldierMovement.cs` (902)

- **Input system:**
  - Unity Input System, with actions built in code in `PlayerInputSource.OnEnable` (`Characters/PlayerInputSource.cs:46-100`). Keys are remapped from `LR2Bindings` (`:101-140`).
  - There is no `.inputactions` asset in use.
  - `PlayerInputSource` is polled by `SoldierController.Update`.
  - It reads the devices directly: `_move.ReadValue`, `_look.ReadValue` (mouse delta), `IsPressed` and `WasPressedThisFrame`.
  - It also reads `Cursor.lockState == Locked`, `Time.timeScale > 0` (`PlayerInputSource.cs:185-186`) and `LR2FramePresenter.TestLook` / `LR2PresenterProbe.Steer`.
  - Toggles come from `LR2Settings`. The laser key mutates `LR2Settings.LaserEnabled` inside input polling (`:226-234`).
- **The input seam (`Characters/SoldierInput.cs`):**
  - **`struct SoldierInput`:** `move` (Vector2), `look` (Vector2 delta in degrees), `absoluteLook`, `aimYaw`, `aimPitch`, `fire`, `aim`, `sprint`, `reload`, `jump`, `crouch`, `prone`, `crouchHold`, `slide`, `lean`, `weaponSlot`, `nextWeapon`, `interact`, `grenade`, `cycleScope`, `fireMode`, `inspect`, `attachmentSlot`.
  - **Methods and contract:** `Empty`, `ResetOneShots()` and `ClearAll()` exist. `interface ISoldierInputSource { void GetInput(SoldierController, ref SoldierInput) }`.
  - **Who implements it:** `PlayerInputSource`, `AI/BotController` (`:17`, `GetInput` at `:995`), `World/LR2QABotRunner` (`:35`), and probably `PlaytestRobot` and others.
  - **Wiring:** `SoldierController.InputSource` is a public settable property (`:110`). `SoldierController.Start` falls back to `GetComponent<ISoldierInputSource>()` (`:311`).
  - **Conclusion:** this is the cleanest seam. A `NetworkInputSource : ISoldierInputSource` replaying a recorded `SoldierInput` per tick drives a soldier exactly as a bot or the player does.
  - **Gaps for serialization:**
    - `look` is a per-frame degree delta. `absoluteLook` plus `aimYaw` and `aimPitch` (bot mode) is clamped by `maxBotTurnSpeed` = 720 deg/s (`:30`, `:758-762`). For a networked player, send absolute yaw and pitch each tick.
    - The recoil and flinch that `UpdateLook` adds are applied on top (`:767-796`).
    - `weaponSlot`, `attachmentSlot` and `interact` use -1 or false as "none". `ResetOneShots` is called at the end of `Update` (`:631`).
- **Update phase:**
  - `SoldierController` is `[DefaultExecutionOrder(-50)]` and everything runs in `Update` (`:557`), not FixedUpdate.
  - Order inside `Update`:
    1. `ResetItemBeforeKinemation` (`:539`)
    2. `InputSource.GetInput` (`:569`)
    3. `UpdateLook` (`:765`)
    4. `UpdateAim` (`:636`)
    5. `UpdateActions` (`:804`; fire, aim, reload, grenade, slot input handled here at `:866-900`)
    6. `UpdateWeaponSwitch` (`:1228`)
    7. `ActiveItem.Tick(Time.deltaTime)` (`:606`; the gun fires inside `Tick`)
  - `SoldierMovement.Update` (default order 0) then reads the intent that `SoldierController` pushed via `SetMoveInput`, `SetSprintRequested`, `RequestJump`, `RequestCrouchToggle`, `RequestProneToggle`, `SetCrouchHeld` and `RequestSlide`. The pushes happen at `SoldierController.cs:~808-830`.
  - Movement is a `CharacterController.Move(MoveVector * Time.deltaTime)` (`SoldierMovement.cs:873`). It is not a Rigidbody and not deterministic across machines.
  - `SoldierMovement.LateUpdate` (`:881-901`) decides grounded and in-air from `CharacterController.isGrounded` plus an `_airborneTime` timer of 0.12 s.
  - **Time step:** everything uses `Time.deltaTime` or `Time.time`, so it is frame-rate dependent.
    - Movement: `UpdateGrounded` (`:588-602`, an exponential smoothing lerp with `Time.deltaTime`), `UpdateInAir` (`:608`), `UpdateSliding` (`:585`), and `UpdateMantle` (`:667-672`, a time-based tween that overrides the controller).
    - Soldier: ADS blend (`:626`), the playables weight and the `AimOrigin` extrapolation by velocity times deltaTime (`:649`).
  - **Consequence:** a client-prediction replay cannot reuse this code unchanged. It needs a fixed-step wrapper. Calling `Update` manually with a faked `Time.deltaTime` is not possible, so the movement integrator would need an explicit `dt` parameter.
- **Movement state that defines a soldier (`SoldierMovement.cs:77-130`):**
  - `transform.position`, `_velocity` (Vector3), `State` (`SoldierMoveState`: Idle, Walking, Sprinting, InAir, Sliding, Mantling) and `Stance` (`SoldierStance`: Standing, Crouching, Prone).
  - `_inputDirection`, `_sprintRequested`, `CrouchHeld`, `_slideProgress`, `_slideVector`, `_gaitProgress`, `_desiredGait`, `_airborneTime`, `_lastSprintTime`, `_proneTransitionUntil`, mantle fields (`_mantleStart`, `_mantleEnd`, `_mantleT`), and the capsule height.
  - Soldier-level: `_pitch`, `_yawAccum`, `transform.rotation` (yaw only; `Yaw = transform.eulerAngles.y`), `_isAiming`, `AimBlend`, `_lastLean` (lean is applied through Kinemation `UserInput`, `:830-ish`), `_switching`, `_throwing`, `_sprintOutUntil`, `_grenadesLeft`, `_flinch` and `_kick`.
- **Randomness and time in the player path:**
  - `UnityEngine.Random` is used for cosmetic IK motion variation (`SoldierController.cs:1347-1353`), flinch (`:1448-1451`) and the ragdoll angular velocity (`:1675`).
  - Weapon spread uses `Random` (see section 3).
  - Movement itself has no Random. It depends on `CharacterController` collision order, `Time.deltaTime`, `NavMesh` (bots) and the animator.
- **Teleport and respawn APIs (useful for reconciliation):**
  - `Teleport(position, yaw)` at `:1802`.
  - `SyncPositionImmediate(pos, yaw, pitch)` at `:1811`. It toggles the CharacterController off and on and writes yaw, `_yawAccum` and pitch. The replay system already uses it.
  - `Respawn(position, yaw)` at `:1847`.
  - `ReplayPoseBypass` (`:113`) disables `UpdateLook` (`:766`) and some aim extrapolation (`:649`) so something else can pose the soldier.
  - `SoldierMovement.Teleport` (`:310`), `ResetState` (`:319`) and `ForceStand` (`:304`).

## 2. Bots (`AI/`)

- **Files:** `BotController.cs` (3855 lines), `BotPerception.cs`, `TacticalBotBrain.cs`, `BotDifficulty.cs`, `BotTypes.cs`, `HumanBehaviorProfile.cs`, `AdaptiveDifficultyTracker.cs`, `CoverPoint.cs`, `TacticalPoint.cs`, `MapPoints.cs`, and `AI/LLM/{GroqClient,LLMCommander}.cs`.
- **How a bot drives a soldier:** `BotController : MonoBehaviour, ISoldierInputSource`.
  - `GetInput` (`AI/BotController.cs:995`) calls `input.ClearAll()` and returns immediately when dead, when `!ControlsEnabled` or when `Perception == null`.
  - It then runs perception (`Perception.Tick`), a blackboard update, the brain `Think` (`:1033-1037`), and the aim and movement planners (`UpdateAim` at `:1491`, `UpdateAimDumb` at `:1407`, `UpdateStuck` at `:1366`). It writes `SoldierInput` with `absoluteLook`, `aimYaw`, `aimPitch`, `move`, `fire`, `aim`, `sprint`, `jump`, `crouch`, `slide`, `reload` and `grenade`.
  - The `NavMeshAgent` is used only for path planning (`Agent.updatePosition = false`, `updateRotation = false`, `:671-672`). The soldier moves itself.
- **Bot world access:**
  - `BotPerception` (`:168`) reads `Combatant.All` and raycasts with `LR2Layers.VisionMask`. The brain reads `Combatant`, `Health`, `AmmoCrate`, `FlagZoneController`, `CaptureTower` and `NavMesh` directly.
  - So a bot needs a full local world model of every soldier: real colliders, navmesh and flag objects. It does not work from a compact state.
  - **Running a bot on a separate process:** possible only if that process runs a full replica of the scene, with remote soldiers posed from snapshots and `NavMesh` baked in the scene. It would then send `SoldierInput` to the authority. Pure input-over-network is the clean part. The perception part needs replicated colliders (Hitbox bones included).
- **Bot randomness:** `UnityEngine.Random` all over (about 60 call sites, for example `:387`, `:417-419`, `:815-830`, `:1036`, `:1422`, `:1453-1454`). There is no seed. Per-bot `_noiseSeed = Random.value * 100f` at `:676`. Bot behaviour is therefore not reproducible. This only matters if the bot is replicated by re-simulation, which you should not do.
- **Spawning (`Game/MatchManager.cs`):**
  - `Spawn(prefab, team, name, local, difficulty, archetype, subtype)` at `:654-691`.
  - It uses `playerPrefab` for the human and `botPrefab` for bots. `MatchManager.Spawn` instantiates and sets `Combatant.IsLocalPlayer`, `IsBot`, `Team` and `DisplayName`.
  - On the local human it sets `BotController.enabled = false` (`:674`) when one is found. **Correction (12-18, design review):** the player prefab carries `PlayerInputSource` and no `BotController`; only the bot prefab has one. B320 therefore puts remote people on the bot prefab with the AI off, and adds a `BotController` at run time when the AI has to play this PC's own soldier (`MatchManager.NetMakeAiPilot`).
  - Bot count comes from `MatchSettings.friendlyBots` and `enemyBots`, or in the lobby from `SkirmishSetup.Bots` (max `SkirmishSetup.MaxBots` = 20, `Game/SkirmishSetup.cs`). The mixed difficulty and archetype tags are built in `SpawnSkirmish` (`MatchManager.cs:357-402`).
  - Archetypes (`BotArchetype`): `HumanLike`, `HumanFitted`, `DumbRobotic`, `LlmEnhanced`. Human subtypes: Research, TokeyFit, Pro (`HumanBotSubtype`).
- **LLM bot parts:** `LLMCommanderHost` (`AI/LLM/LLMCommander.cs:100`) and `LLMCommander` (`:179`) are coroutine loops (`:309`) that produce `BotDirective` orders. They go through `BotController.IssueDirective`. `GroqClient` (`AI/LLM/GroqClient.cs:21`) posts with `UnityWebRequest` (`:152`).
  - They enumerate `Combatant.All` for bots by team (`:31-66`).
  - An LLM directive layer can run on the host only, since orders are small.
  - Chat orders also go through `UI/TacticalChatSystem.cs`.

## 3. Weapons and damage

- **Shot creation:** `LR2Firearm` (2889 lines, `Weapons/LR2Firearm.cs`).
  - `Tick(float)` at `:2129`. The trigger state is `_triggerHeld`. Fire is gated by `_fireMode` (Auto, Semi, Burst; `:274`, `:2143`). The next-shot time check is `Time.time >= _nextShotTime` (`:2145`). The gate is `CanFire` (`:228`: `!IsReloading && AmmoInMagazine > 0 && Time.time >= _equipReadyAt && Owner.CanShootNow`).
  - `Shoot()` at about `:2180-2310` decrements `AmmoInMagazine`, takes `Owner.AimOrigin` and `Owner.AimDirection`, and gets `CurrentSpread` (`:233`: hip spread plus bloom, ADS spread plus a movement addition).
  - Per pellet it calls `LR2Math.RandomInCone(aimDir, spread)` (`:2220`; `Core/LR2Math.cs:34-43` uses `UnityEngine.Random.value`). There is no seed or sync.
  - It then calls `Ballistics.Fire(...)` (`:2221`).
  - Finally it raises `GameEvents.RaiseShotFired(ShotEvent)` (`:2290`) and `RaiseNoise`. `combatant.stats.shotsFired++` is at `:2284`.
  - Ammo state: `AmmoInMagazine` and `ReserveAmmo` (`:155-156`, private set), `IsReloading`, `_reloadStart`, `_reloadDuration`, `_reloadEndAt`, `_reloadEmpty` and `_bloom`. Reload start is `OnReload()` at `:2606` and `UpdateReload` at `:2732`. Reload completion timing follows the Kinemation clip length.
  - There is a mutator `SetReplayAmmo(int)` (`:2310` area).
  - **Recoil:** Kinemation `RecoilPattern` and `RecoilAnimation` drive camera climb through `UpdateLook` (`SoldierController.cs:770-777`). `_sprayIndex` and `_lastShotAt` live in `:2070-2112`. The recoil pattern is local and deterministic given the same shot sequence, apart from `Random` calls in Kinemation (`:2101` mentions its Random.Range).
- **Hit detection:** `Weapons/Ballistics.cs` `Fire(...)` (`:32`) is **hitscan**, with a slight drop path (`BulletPath` straight pieces, `Weapons/BulletPath.cs`).
  - `Physics.RaycastNonAlloc` with `LR2Layers.BulletMask` (`:62`), results sorted by distance.
  - If a hit has a `Hitbox` (`Combat/Hitbox.cs`), it skips the shooter's own bone boxes (`:70`) and builds a `DamageInfo` with amount = `BaseDamage(def, travelled) * def.ZoneMultiplier(zone) * damageScale` (`:93`), zone from `Hitbox.Zone` (`HitZone`: Generic, Head, Neck, UpperTorso, LowerTorso, Arm, Leg), then calls `hitbox.ApplyDamage(ref info)` (`:103`). The hit then stops (`stopped = true`) at `:117`.
  - Other `IDamageable` (drones, destructible props) are handled below `:121`. Penetration of thin cover (wallbang) uses `penetrationDepth` and exit raycasts (`:183`).
  - It also raises near-misses (`ProcessNearMisses`, `:228`) and spawns blood, impact and tracer FX.
  - **Authority-relevant:** the hit test is against `Hitbox` colliders on animated bones. These colliders are kinematic children of the visual skeleton, moved by Kinemation and the bone mirror in `LateUpdate`. A server-side lag-compensation rewind therefore cannot just move a capsule. Either all bone colliders on the server are posed from a stored snapshot before the raycast, or a simplified zone-box set per soldier is stored and tested.
  - Visual FX calls inside `Ballistics.Fire` use `KillcamDirector.IsPlaying` to suppress blood.
- **Damage application:** `Combat/Health.cs`.
  - `ApplyDamage(ref DamageInfo)` at `:117`. It returns 0 immediately when `TelemetryMatchReplayer.IsPlaying`.
  - It checks spawn invulnerability, friendly fire (`allowFriendlyFire`) and self damage (`allowSelfDamage`). Armour soaks first, then health.
  - It raises `Damaged` and `ArmorBroken`, `GameEvents.RaiseHit(HitEvent)`, and calls `Die(info)` on a kill.
  - `Die` (`:211`) raises `Died` and `GameEvents.RaiseKilled(KillEvent)`.
  - Regen runs from `Update` with `Time.deltaTime` (`:98-104`). `Revive()` is at `:266`, `Kill()` at `:237` and `Heal` at `:242`.
  - `DamageInfo` and `DamageType` (Bullet, Melee, Explosion, Contact, Fall, Environment, Suicide) are in `Combat/Damage.cs`.
  - The hook for server authority: gate `Health.ApplyDamage` so only the authority applies damage. Remote copies only show events.
- **Other damage sources:**
  - `Weapons/LR2Melee.cs` `Strike()` (around `:93-125`): `Physics.SphereCastAll`, applies damage through `Hitbox`. It fires from a delayed timer (`_hitAt`).
  - Grenades: `LR2Grenade` is a real rigidbody (`Weapons/LR2Grenade.cs:16`, `Throw` at about `:284-300`, spawned via the player's `TryThrowGrenade` at `SoldierController.cs:1101` and `UpdateGrenadeThrow` at `:1148`). The throw velocity is `(dir + up*0.12).normalized * grenadeThrowSpeed(18.5) + Movement.Velocity * 0.6` (`:1182`). It randomizes spin with `Random.insideUnitSphere` and the rotation with `Random.rotation` at spawn (`:284-295`).
  - The fuse timer is `Time.time + fuse` and `Explode()` (`:414`) runs `OverlapSphereNonAlloc` and applies `DamageType.Explosion` damage through `Health.ApplyDamage` (`:441-456`). It also pushes rigidbodies and plays local audio.
  - `GameEvents.RaiseGrenadeThrown(GrenadeThrownEvent)` is raised at `SoldierController.cs:1184`.
  - **Netcode:** grenades need the server to own the rigidbody. Clients get a visual copy, or you sync the throw (origin and velocity) and let all peers simulate, with only the server applying damage.
- **GameEvents (`Core/GameEvents.cs`, static event hub, cleared at SubsystemRegistration):**
  - Events: `Hit`, `Killed`, `ShotFired`, `Noise`, `ScoreAwarded`, `MedalAwarded`, `MatchStateChanged`, `NearMiss`, `GrenadeThrown`, `DroneSpawned`, `CombatantSpawned`, `CombatantDespawned`.
  - `HitEvent` has attacker, victim, damage, armor info, zone, type, killed, point and direction. `ShotEvent` has shooter, origin, direction, endPoint, suppressed, aiming, indoors, weaponName and audioProfile.
  - These events carry live `Combatant` references and non-serializable audio profile objects. Network messages must carry combatant ids and weapon ids instead, then rebuild the event on the receiving side.

## 4. Match flow

- **Scenes (`ProjectSettings/EditorBuildSettings.asset`):** LR2_MainMenu, LR2_Saltworks, LR2_Deadsector, LR2_Foundry, LR2_TestRange, LR2_AimLab, plus three legacy scenes. `LR2Session.MapScenes` (`Game/MatchSettings.cs:146`) lists five map scenes. `LR2Session.MenuScene = "LR2_MainMenu"`.
  - **New boot scene (uncommitted):** `LR2_Boot` (`UI/LR2Boot.cs`, `Editor/LR2BootScene.cs`) shows a splash with a progress bar and then loads the menu. Scripted runs skip it (`LR2Boot.cs:29-33`).
  - **Map selection:** the lobby sets `LR2Session.SelectedMapIndex` (`MatchSettings.cs:231`, backed by PlayerPrefs). `MainMenuController.Play`/`StartMatch` (`UI/MainMenuController.cs:~1220-1247`) calls `LR2Session.PrepareConfiguredMatch(settings)` and `LR2Settings.Save()`. It then shows the loading screen and calls `SceneManager.LoadSceneAsync(sceneName)` in `LoadMapRoutine` (`:1249-1255`).
- **MatchManager (`Game/MatchManager.cs`, 1169 lines):**
  - A MonoBehaviour in each map scene, with `Instance` set in `Awake` (`:19`, `:121-125`). `Start` (`:131-175`) reads `LR2Session.PendingSettings` or `ActiveSettings` or `defaultSettings`, calls `SpawnParticipants`, creates the flag zone controller if needed, and sets the countdown.
  - **Clock:** `Update` (`:176-250`) runs `MatchState` (`None, Warmup, Countdown, Playing, Ended`) from `Time.deltaTime`: `CountdownRemaining -= Time.deltaTime` and `TimeRemaining -= Time.deltaTime`. At zero it calls `SetControls(true)` and `SetState(Playing)`.
  - **Respawn and scoring:**
    - Respawn: `ProcessRespawns` uses `_respawnAt[victim] = Time.time + respawnDelay` plus `KillcamDirector.ExtraRespawnDelay` (`:835`). It picks a spawn with `PickSpawn(team, combatant)`, `ScoreSpawn` and `SpawnPoint.ClearPosition`, then calls `SoldierController.Respawn`. `PickSpawn` and `ScoreSpawn` use `Random.value` (about `:693-737`).
    - Scoring: `OnKilled` and `OnHit` are subscribed to `GameEvents` (`:121-125`, `:815-940`). `OnKilled` increments kills and streaks, awards assists from `_damageLog`, `_teamScore`, `CheckScoreLimit`, and `EndMatch` (`:1068-1131`).
    - Ending: `EndMatch` sets `LocalPlayerWon`, `WinnerTeam`, `WinnerCombatant`, `SetControls(false)`, `SetState(Ended)` and then unlocks the cursor. Restart is `SceneManager.LoadScene(active)` at `:1140-1144`. `QuitToMenu` loads the menu scene (`:1146-1167`).
  - `MatchManager.LocalPlayer` (`:56`) and `_participants` are assigned only in `SpawnParticipants`/`Spawn`.
- **Settings objects:** `MatchSettings : ScriptableObject` (`Game/MatchSettings.cs:91`) has `mode`, `scoreLimit`, `timeLimitSeconds`, `countdownSeconds`, `respawnDelay`, `friendlyBots`, `enemyBots`, orb settings, and `EffectiveBotTeamAlignment` (derived from `LR2Settings.BotTeamMode`). `GameModeType`: Duel, FreeForAll, TeamDeathmatch, CaptureTheFlag, FreeForAllCaptureTheFlag, AimLab.
  - `LR2Session` (`:141`) holds static session state: `SelectedPrimaryWeapon`, `SelectedPrimaryScope`, `SelectedMuzzle` and `SelectedMapIndex` (PlayerPrefs-backed), `PendingSettings`, `ActiveSettings`, and `PrepareConfiguredMatch` or `PrepareMatchWithTemporaryRules` (`:315-333`).
  - `SkirmishSetup` (`Game/SkirmishSetup.cs`): the static lobby state, serialized as JSON under PlayerPrefs `LR2.v2.Skirmish`. It has `Active`, `PlayerSpectates`, `BlindMode`, `PlayerTeam`, `Mode` and `Bots` (`SkirmishBot`: archetype, subtype, difficulty, team). Teams are `TeamId` None, Alpha, Bravo, Hostile (drones), Charlie, Delta (`Combat/Teams.cs`). `SkirmishSetup.PlayerTeam` is forced to Alpha.
  - **MP hook:** a networked lobby can fill `SkirmishSetup` on the host and set `LR2Session` fields on all peers before the scene load. The player prefab selection of weapon comes from `LR2Session.SelectedPrimaryWeapon` (`SoldierController.cs:484`) and `PrimaryWeaponOverride`, so each networked soldier needs a per-soldier weapon and scope override. The override mechanism already exists (`:112-113`, `:516-517`).
- **Game modes and objectives:** `FlagZoneController` (881 lines) and `CaptureTower` (1061) are objective logic in `Game/`. They read `Combatant.All` and `MatchManager.LocalPlayer` (`FlagZoneController.cs:270`, `:327`, `:385`) and award through `MatchManager.AwardFlagCapture`. Their state is time-based (`Time.time`), with local-only audio pulses (`:363`). `AmmoCrate` (`:54`, `:89`) uses `FindLocalPlayer`.
- **Spawn points:** `Game/SpawnPoint.cs` is a registry of components (team, allowFreeForAll) with `ClearPosition` using an overlap capsule and `NavMesh.SamplePosition`.
- **Settings persistence:** `Core/LR2Settings.cs` (267 lines). All settings are static properties over `PlayerPrefs` with a prefix (`"LR2."`), e.g. `GetF`, `SetF`, `GetI`, `SetI`, `GetB`, `SetB` (`:253-255`), and a `Changed` event. `Apply()` (`:189`) pushes quality, vsync and frame cap. `PlayerName` is at `:186`. `LR2Settings.Save()` is called before scene loads.

## 5. Existing recording and replay

- **`World/KillcamDirector.cs` (1962 lines):**
  - `Instance` and `IsPlaying` (`:29-30`). Created by `MatchManager.Start` (`:148`, if none exists). It records in `LateUpdate` (`:740-743`): `RecordTracks` and `RecordSnapshots`.
  - `RecordSnapshots` (`:367-420`) samples every `Combatant.All` soldier every 1/60 s into per-soldier `Snapshot` lists. Each `Snapshot` has time, bodyPos, bodyRot, eyePos, eyeRot, fov, pitch, yaw, aimBlend, localPlayer, hasDrivenCam and visEyePos. The list is capped at 330 samples (about 5.5 s).
  - `RecordPose` (`:555-640`) also stores a full-bone `PoseSample` ring per soldier: every visual bone's `localPosition` and `localRotation`, the weapon's pose, hand locks and the flinch rotation.
  - It also records `RecordedShot` (`:95`) from `GameEvents.ShotFired` and `RecordedHit` (`:111`) from `GameEvents.Hit` (`:309`, `:346`).
  - Playback builds puppet copies of the killer and victim and poses them from the buffers. It drives the victim's `ViewCamera` and calls `CameraShake.ReplayShot` / `ReplayHitTaken`. It is tied to the local player's death. It uses `Combatant.All` and `sc.IsLocalPlayer` in several places.
  - A killcam in MP therefore needs the client to record the same buffers from interpolated remote soldiers, and killer identity from the kill message.
- **`World/PoseRecorder.cs` and `LR2PoseFormat.cs`:** the `.lr2p` log (lossless, delta plus deflate). Samples at `LR2Settings.PoseHz` in `LateUpdate` (order 10040, `:22`). Per sample: the root pose, the eye camera pose and fov, flags, and **every transform** under each soldier as local pos and rot (7 floats per transform), plus active bits.
  - Playback is `PoseReplayDriver` (order 10050, `:186-248`), which writes the stored pose back after all animation.
  - The sample size (`LR2PoseFormat.WordsPerFrame`, `:46-47`) is on the order of hundreds of floats per soldier. That is too big to send per tick for 12 players.
- **`World/ExperimentTelemetryRecorder.cs` and `TelemetryMatchReplayer.cs`:** the CSV tick logs (20-60 Hz `ActorTracker` values; `_sampleHz` at `:300`). The replayer (`TelemetryMatchReplayer.cs`, 893 lines) re-poses soldiers from the CSV and sets `ReplayPoseBypass`. It also makes `Health.ApplyDamage` a no-op (`Health.cs:119`).
  - **Closest existing thing to a network snapshot:** the tick log (position, yaw, pitch, state) and `SoldierController.SyncPositionImmediate`. Use it as a format reference. Do not reuse the `.lr2p` format.
- **Could the same pose data serve as a network snapshot?** Not the bone data. Network snapshots should carry a small state per soldier (position, velocity, yaw, pitch, stance, state flags, ADS, lean, weapon, ammo, health, firing and reload flags). The remote soldier runs its own full animation from that. The per-bone data would be useful only for a spectator replay.

## 6. Animation (what a remote copy needs)

- **Pipeline:**
  - Each soldier has a hidden Kinemation "driver" rig (humanoid FPS rig, `FPSAnimator`, `FPSGenericPlayer`) that does all animation and carries the first-person camera on the head. A visible mesh follows it (`Characters/GenericBoneMirror.cs`, order 550, `LateUpdate` at `:155`, "robot stays the real, invisible character"; `RetargetProxy.cs`, order 250, is the legacy humanoid SWAT path).
  - Other `LateUpdate` stages: `BodycamRig` (120), `LR2BodyMotion` (130, recoil and hit body motion), `WeaponAntiClip` (200), `HitReactions` (500, spring flinch on the visible chest), `LR2GunParts` (350), `CameraShake` (10000), `PoseRecorder` (10040), `PoseReplayDriver` (10050), `LR2CollimatedMark` (10060).
  - Bots already show the complete animation stack on a remote-looking soldier (`SoldierController.ConfigureRole` at `:408-428` keeps `ViewCamera` active but disabled for non-local soldiers, with `BodycamRig` still driving).
- **Minimum data a remote copy needs, since `SoldierController` pulls it from its own state:**
  - Locomotion: position, yaw, velocity (animator move vector and gait smoothing in `SoldierMovement.UpdateAnimatorParams` at `:690-731` derive from `_inputDirection` and `Velocity`), `Stance`, `State`.
  - Aim: pitch, yaw, ADS (`_isAiming`, `AimBlend`), lean.
  - Weapon: slot or item id, `AmmoInMagazine`, `IsReloading`, fire mode, suppressor and sight choice, trigger held, sprint, grenade throw, switching, and dead flag with the killing impulse.
  - Health and armour only for display.
- **Cleanest way to pose a remote player:** instantiate the normal soldier prefab, disable local-only systems, and feed it a `SoldierInput` built from the network state through an `ISoldierInputSource`. Then it plays reloads, ADS and fire effects with no new animation code. The shot would come from the input `fire` flag. For remote copies, hitscan and damage should be disabled and only visual FX allowed. The soldier's `Shoot()` runs `Ballistics.Fire`, which applies damage, so a "visual-only shot" mode is required (see risks).
  - `SoldierController` has a `ReplayPoseBypass` flag and `SyncPositionImmediate` to place the body directly. Placing the body is simple. The animation still needs plausible input.
- **Death:** `Health.Died` leads to `SoldierRagdoll` (`Characters/SoldierRagdoll.cs`, hitboxes double as ragdoll bodies: kinematic + Hitbox layer alive, dynamic + Ragdoll layer dead) and `SoldierController.Died`/`UpdateDeathCam` (`:565`, local player only).

## 7. TuringTestSession and ExperimentSession

- **`Game/TuringTestSession.cs` (1260 lines), `TuringTestRunner` static class (`:283`):**
  - `TuringTestConfig` (`:121`): practice settings, `mainTrialSeconds`, trial counts for each source (`humanPlaybackTrials`, `humanBotTrials`, `llmBotTrials`, `dumbBotTrials`), bot subtype and difficulty, `llmMode`, `cameraLock`, `randomizeMainOrder`, `blindHideIdentity`, `botTrials` (Live or Recorded), `moments`, `loopUntilRated`, `showMoment`, and fallback map, mode and bot count.
  - `TuringTrialSpec` (`:195`): per-trial source (`TuringTrialSource`: HumanLogPlayback, HumanBot, LlmBot, DumbBot), blind label, map, mode, duration, bot settings, replay file paths, weapon and scope.
  - `TuringTrialRating` (`:235`): guessedHuman, humanLikeness, confidence, cue tags, notes, watched seconds, correct, plus the true source.
  - Flow: `StartSession` (`:638`) builds the queue (`BuildQueue`), creates a session dir under `ExperimentPaths`, and calls `LaunchCurrentTrial` (`:970`). That sets `LR2Session` map, weapon and scope, fills `SkirmishSetup.Bots`, sets `PlayerSpectates = true` and `BlindMode`, prepares temporary rules with `PrepareMatchWithTemporaryRules`, and loads the scene. `RecordRatingAndAdvance` (`:1061`) records the rating, advances, and exports a CSV and JSON at the end. `ComputeScorecard` is at `:1096`.
  - In the current design the rater is a **spectator** (`PlayerSpectates = true`) watching bots or a replayed recorded human. In the requested MP design the tested player plays all rounds, and a bot takes over only in the rounds where a "bot" is shown. A bot could drive the tested player's soldier through `InputSource`, with the same `ISoldierInputSource` seam, shown to the proctor on another PC. The in-scene HUD is `UI/TuringTestHUD.cs` and `UI/TuringTestTabView.cs`. Trial state is static (`TuringTestRunner.*`) and reloads a scene per trial, so the static session state survives scene loads because it is not scene-bound.
- **`Game/ExperimentSession.cs` (666 lines):** `ExperimentSessionRunner` with `ExperimentSessionConfig`, `ExperimentMatchSpec`, `ExperimentBotSlot` and `ExperimentRatingEntry`. It is a batch of AI-vs-AI or spectator matches with telemetry (`telemetryHz`) and ratings. It also loads scenes through the `_launchScene` callback.
- **Logging:** `Game/ExperimentPaths.cs` handles the session IDs and directories. Match logs come from `World/ExperimentTelemetryRecorder.cs` (CSV ticks, events and summary files, plus the `.lr2p` pose log through `PoseRecorder`). Turing results are exported to `SessionDirPath` as CSV and JSON (`ExportResults`).

## 8. UI

- **Main menu:** `UI/MainMenuController.cs` (1355 lines) works on scene-built objects. Buttons and panels are public fields on the component (`duelButton`, `ctfButton`, `settingsButton`, `quitButton`, `mainPanel`, `deployPanel`, `modeRulesPanel`, `settingsPanel`, `loadingPanel`, and so on, `:19-110`). These objects are created by the editor builder (`Editor/LR2ContentBuilder.cs`) when the scene is built. Some parts are built at runtime in code: `SkirmishLobby.Create(...)` (`UI/SkirmishLobby.cs`, 984 lines, procedural uGUI, a `Stepper` widget helper at `:841`, rows at `:568-680`), and `BuildTitleTiles` (`MainMenuController.cs:276`, which turns PLAY, SETTINGS and QUIT into tiles). `Start` (`:~177-205`) wires the listeners. `LR2.World.MenuCinematic` films the 3D menu background.
  - **Adding a "MULTIPLAYER" menu entry:** the title is a vertical column of three tiles: PLAY (`duelButton`), SETTINGS and QUIT, laid out in `BuildTitleTiles` through `Tile(button, icon, title, subtitle, height, top, ...)`. PLAY's click handler is replaced at `:233` to open the skirmish lobby. The simplest way is to clone `duelButton` at runtime (or add it in the editor builder) and add another `Tile(...)` call, then create a new `CanvasGroup` panel built in code in the style of `SkirmishLobby.Create` and use `SwitchLayer(group, dir)` to show it (`:~1180`, used at `:233` and `:252`). Back is handled through an `OnBack` action. The existing lobby already carries `OnStart*` callbacks for experiments, Turing and replay, so an MP lobby can follow that pattern.
  - Main-menu facts relevant to MP: the main menu `Start` sets `Time.timeScale = 1` and unlocks the cursor. `BuildSkirmishLobby` resets `SkirmishSetup.Active` unless a bench or session is active (`:209-214`), which would clear MP lobby state if the menu scene reloads.
- **Settings panel:** `UI/SettingsPanel.cs` (547 lines) binds a scene-built uGUI settings screen (tabs, `SelectTab`, `:376`). Widgets are public fields (`Slider`, `Toggle`, prev/next `Button` + `TMP_Text` for cycle choices), loaded in `Load()` (`:~170-215` with `Set(slider, min, max, value)`) and written back on change. Each new setting needs three things: a static property in `LR2Settings` (PlayerPrefs with prefix `"LR2."`), a widget field plus load/save code in `SettingsPanel`, and the widget created by the editor builder in the scene. Alternatively, a separate code-built network page avoids touching the scene. Per-setting storage: `GetF/SetF/GetI/SetI/GetB/SetB` at `Core/LR2Settings.cs:253-255`.
- **Pause and game menu:** `UI/GameMenuController.cs` (722 lines) is the Esc menu, the scoreboard (hold Tab, `:185`) and the end-of-match screen. **It sets `Time.timeScale = 0` on pause** (`:243`, restored at `:253`, `:113`, `:131`, `:198`). That must not happen in an online match. Resume locks the cursor (`:260`). `FillScoreboard` is at `:672` and `FillEnd` at `:282`. The scoreboard reads `MatchManager` and `Combatant.stats`.
- **HUD:** `UI/HUDController.cs` finds the player with `Combatant.FindLocalPlayer()` (`:393`), and `HitFeedbackHUD`, `CombatPostFX`, `HudLife` read `GameEvents` and the local player. Notifications go through `HUDController.Notify(string)` (used by `PlayerInputSource.cs:233`).

## 9. Globals and single-local-player assumptions

- **Registry:** `Combatant.All` and `Combatant.FindLocalPlayer()` (`Combat/Combatant.cs:23-24`, `:99-107`) is a static list that scans `isLocalPlayer`. `Combatant.IsLocalPlayer` is a serialized field, set by `MatchManager.Spawn` (`:668`).
  - **One flag drives two meanings:** "gets keyboard input and the first-person camera" and "is the one human the AI and HUD care about". With remote humans, set the remote players `IsBot` or a new flag so they do not become local, and keep exactly one `IsLocalPlayer`.
- **Where `IsLocalPlayer` changes behaviour (counts from grep):**
  - `SoldierController` (15 sites): role and camera setup (`:408-428`), weapon choice from `LR2Session` (`:484`), scope choice (`:517`), `UpdateAim` origin and sight-follow (`:646`, `:652`), death cam (`:565`), reload interrupt (`:820`), view kick and aim punch (`:1442`, `:469`).
  - `LR2Firearm` (8 sites), `KillcamDirector` (8), `Ballistics` (4), `AdaptiveDifficultyTracker` (6), `TacticalChatSystem` (6), `PainVoice` (4), `FlagZoneController` (3), `SoldierVisuals`, `SoldierFoley`, `HitReactions`, `BodycamRig`, `LR2MusicDirector`, `WeaponLaser`, `WeatherSystem`, `LR2PairShots`, `LR2GunFx`, `LR2LookDirector`, `HudLife`, `ExperimentTelemetryRecorder` and `Teams.cs`.
  - `FindLocalPlayer` / `MatchManager.LocalPlayer` users: `GameMenuController` (5), `FlagZoneController` (4), `KillcamDirector` (3), `SoldierVisuals` (3), `WeaponLaser`, `LR2Grenade` (357, 509), `AmmoCrate` (54, 89), `GunBloodFX`, `LR2MusicDirector`, `AdaptiveDifficultyTracker`, `WeatherSystem`, `HUDController`, `CombatPostFX`, `HitFeedbackHUD`, `CameraShake`, `LR2ShortCircuit`, and others.
- **Camera and audio:** the local soldier's own `ViewCamera` (child of the head bone) is the game camera (`SoldierController.cs:408-428`: `ViewCamera.enabled = local`, `AudioListener.enabled = local`, `MainCamera` tag removed for non-local). `Camera.main` is used in about 41 places. `CameraShake` is a singleton (`Characters/CameraShake.cs:22-24`, order 10000). `SpectatorCamera` (`Game/SpectatorCamera.cs`) exists for the spectate case (`SkirmishSetup.PlayerSpectates`, `SideBySideView`).
- **Static reset pattern:** `[RuntimeInitializeOnLoadMethod(SubsystemRegistration)]` `ResetStatics()` clears static state when entering Play Mode. This pattern is used throughout (`Combatant.cs:~120`, `SpawnPoint.cs`, `GameEvents.cs`, `BulletPath.cs:33`, `LR2Settings.cs:259`, `LR2RunFlags.cs:~28`). It does not run between scene loads in a player build, so statics like `SkirmishSetup`, `LR2Session.PendingSettings`, `TuringTestRunner.*` and `MatchManager.Instance` persist across scene loads. A new network session object should follow the DontDestroyOnLoad singleton pattern (as `MediaDirector` does, `World/MediaDirector.cs:34-53`) and add its own `ResetStatics`.
- **Audio statics:** `LR2Audio` (`Audio/LR2Audio.cs`) has static voice dictionaries and `MenuQuiet` (`:28`). This relates to the "muted at menu, gunfire at start" issue in the request context, so avoid touching its state from netcode.
- **Time:** `Time.timeScale` is touched in `GameMenuController`, `MenuCinematic`, `TuringTestHUD`, `SideBySideView`, `ReplayViewerHUD`, `MatchManager`, and the grenade audio (`LR2Grenade.cs:355`). The `PlayerInputSource` input gate requires `Time.timeScale > 0`.

## 10. Run flags and scripted runs

- **`Core/LR2RunFlags.cs`:** `AutomationFlags` (`:13-23`) lists the flags that count as automated runs (`-lr2AimBench`, `-lr2MenuMedia`, `-lr2KillcamMedia`, `-lr2FxMedia`, `-lr2QaBot`, `-lr2Robot`, `-lr2PoseCheck`, `-lr2ReplayCheck`, `-lr2Verify`, `-lr2PresentDrive`, and more). `IsAutomatedRun` is true for any of them or in batch mode. `HasFlag(string)` and `Number(flag, fallback)` parse `Environment.GetCommandLineArgs()`.
  - `IsAutomatedRun` changes behaviour in many places: the countdown inspect is skipped (`MatchManager.cs:111-113`), the boot scene is skipped (`LR2Boot.cs:29-33`), the default upscaler is Native (`LR2Settings.cs:~42`), `runInBackground` is forced on (`LR2RunFlags.cs:36-40`), and suppressor and `LR2Session` UI choices are not saved (`LR2Firearm.cs:1035`, `:1126`).
  - **Adding a flag such as `-lr2NetHost` / `-lr2NetJoin <ip>` to `AutomationFlags` would turn those side effects on.** Make a separate network flag and decide per effect which you want (you probably want `runInBackground`).
- **How scripted runs start a match:**
  - Bench (`World/MediaDirector.cs`, `-lr2AimBench`): `Boot` (`:34-53`, AfterSceneLoad) calls `ConfigureBenchSkirmish` (`:57-125`). It fills `SkirmishSetup` (Active, `PlayerSpectates = true`, mode from `-lr2BenchMode`, bots per team with `-lr2AlphaCount`/`-lr2BravoCount` and difficulty) and sets `LR2Session.PendingSettings` to a code-made `MatchSettings`. Then it loads a bench scene (`:365-372`, `SceneManager.LoadScene(benchScene)`). This is the template for automated two-instance tests: a flag, then fill `SkirmishSetup` or `LR2Session`, then load the scene.
  - `LR2QABotRunner` (`World/LR2QABotRunner.cs`, `-lr2QaBot`, optional `-lr2Scene <name>`): runs from AfterSceneLoad (`:48-55`), loads the requested scene (`:111-129`), and drives the real local soldier as an `ISoldierInputSource` (`_cmd`, `:35-40`). It has `-lr2OutDir`. `World/PlaytestRobot.cs` (`-lr2Robot`) takes over the player with the bot AI.
  - `LR2PresenterProbe` (`-lr2PresentDrive <scene>`, `World/LR2PresenterProbe.cs:38`, `:106`): loads the map and drives the player with made-up mouse movement (`Steer(ref input)`, called from `PlayerInputSource.cs:~236`, `MadeUpMouse`); `-lr2DriveRealMouse` turns the made-up mouse off. `LR2PairShots` (`-lr2PairShots`) is a screenshot companion.
  - **For two scripted instances:** the existing path is: a new flag parsed in an AfterSceneLoad hook, which sets the `LR2Session` map and `SkirmishSetup` or net-lobby state, then starts the host or client, then reuses `PlayerInputSource` replacement through `ISoldierInputSource` (for example a scripted mover like `LR2QABotRunner`). `LR2RunFlags.Number` and `HasFlag` give you flag parsing. Output goes to `Logs/` through `-lr2OutDir`.

## Riskiest points for networking

1. **Frame-rate dependent simulation.** All movement, aim blend, regen, recoil, reload and fire timers use `Time.deltaTime` or `Time.time` inside `Update`. There is no fixed tick. `CharacterController.Move` is called from `Update` with variable dt (`SoldierMovement.cs:873`). Smoothing uses `Mathf.Lerp(.., ExpDecayAlpha(.., Time.deltaTime))` (`:598`, `:616`). Mantle is time-driven (`:669`). Client prediction and server replay will not match unless you add a fixed-tick movement path (movement with an explicit `dt`) or accept reconciliation by correction only.
2. **Hitboxes ride the animated skeleton.** Hit tests run against kinematic bone colliders moved by Kinemation and the bone mirror in `LateUpdate`. The authority must run the full animation stack for every soldier to get the same hitboxes, and a server-side rewind has to re-pose bone colliders (or use a separate simplified zone-box set built from the snapshot). Headless dedicated server is hard with this: `FPSAnimator`, `GenericBoneMirror` and others are required for hitboxes.
3. **Randomness is unseeded.** `LR2Math.RandomInCone` (spread, `Core/LR2Math.cs:34`), Kinemation recoil `Random.Range`, bot AI (about 60 sites), spawn scoring (`MatchManager.cs:~737`), grenade spin, and IK motion variation. A predicted shot on the client will differ from the server shot. Treat the server as authoritative for damage, and send shot origin and direction (or a shot seed) so visuals agree. Add a seed parameter to `RandomInCone` if you want a deterministic spread.
4. **Input is read directly from devices** in `PlayerInputSource.GetInput` (Input System, `Cursor.lockState`, `Time.timeScale`, `LR2Settings` toggles, even a settings write for the laser at `:226-234`). Sampling must be turned into per-tick `SoldierInput` commands with sequence numbers. The accumulated look delta and one-shot flags (`jump`, `reload`, `grenade`, `weaponSlot`) need to be latched between ticks, because `ResetOneShots` runs each frame (`SoldierController.cs:631`).
5. **Look is an accumulated delta with recoil mixed in.** `UpdateLook` (`:752-796`) adds recoil and flinch and kick into yaw and pitch, and the visual recoil depends on Kinemation's `RecoilPattern`, which has local state. Send absolute yaw and pitch per command. Reconciling the view after a correction can fight with the recoil spring.
6. **Weapon, ammo and grenade state live in components.** `LR2Firearm` holds `AmmoInMagazine`, `_bloom`, `_sprayIndex`, `_reloadStart` and so on as private state, and reload finish depends on animation clip length (`:2645-2660`). Grenade count is `_grenadesLeft` on `SoldierController`. Make the server own ammo and reload, and send fire and reload as commands. `OnReload()` and `Shoot()` have side effects (audio, FX, camera shake, `Combatant.stats`, `GameEvents`) that a remote visual copy must not run twice. There is no "visual only" shot path today: `Ballistics.Fire` always applies damage. Add a flag or event hook, because every remote soldier's `LR2Firearm.Shoot` would otherwise damage real colliders on the client.
7. **Singletons and events assume one local player and one scene instance.** `MatchManager.Instance` and `LocalPlayer`, `Combatant.FindLocalPlayer`, `CameraShake.Instance`, `KillcamDirector.Instance`, `HUDController` (`:393`), music and weather following the local player, and `GameEvents` static events carrying live component references. The AI, flag zones and ammo crates query `FindLocalPlayer`. MP needs per-peer ownership: exactly one local `Combatant` per process, all others flagged non-local.
8. **Match logic is not server-gated.** `MatchManager` runs `SpawnParticipants`, respawns, scoring, `OnKilled`, `EndMatch`, flag capture and the clock locally from `Time.deltaTime`. It spawns from static lobby state and uses `Random` for spawns. Clients must not run `OnKilled`/`OnHit` scoring from local events. Either gate `MatchManager` behind an authority check or feed it only server-confirmed events. The `GameEvents.Hit`/`Killed` hooks will fire on clients for locally computed hits too.
9. **Pause sets `Time.timeScale = 0`** (`GameMenuController.cs:243`) and the input gate depends on `timeScale > 0` (`PlayerInputSource.cs:185`). It would freeze the whole online simulation. Change pause behaviour when online.
10. **Scene-load statics.** `SkirmishSetup`, `LR2Session.Pending/ActiveSettings`, the `TuringTestRunner` statics and `MatchManager.Instance` persist across loads and have only Play-Mode resets. The main menu resets `SkirmishSetup.Active` when it loads and nothing else is active (`MainMenuController.cs:209-214`). Net state needs its own DontDestroyOnLoad owner, and `BuildSkirmishLobby` must not clear it.
11. **Two instances on one PC:** `runInBackground: 0`, one shared PlayerPrefs registry (both instances write the same `LR2.*` keys, and `LR2Settings.Save` is called before scene loads), and one `Logs/` output path. Use a net run flag to turn on background running and a separate PlayerPrefs prefix or profile per instance.
12. **Grenades are real rigidbodies** simulated locally with non-deterministic spin and `Random.rotation`. The server must own them, with clients showing visual copies.
13. **Bots need the full world.** `BotPerception` raycasts against environment masks, reads `Combatant.All`, uses `NavMesh`, and bots tune themselves with `AdaptiveDifficultyTracker` (it reads `IsLocalPlayer`). A bot running as a separate client process needs a full scene replica with remote soldiers posed from snapshots (bone hitboxes are not needed for vision, but perception queries colliders). It would then send `SoldierInput` to the host. The input seam is clean, but latency reaction behaviours (reaction time in `BotController`) would add on top of the simulated network condition.

## Cleanest seams to use

1. **Drive soldiers through `ISoldierInputSource` / `SoldierController.InputSource`.** Build a `NetworkInputSource` per remote soldier that outputs the last received command, and a `PredictedInputSource` wrapper that wraps `PlayerInputSource` and records the commands it produced. This matches how bots and the QA runners already work.
2. **`SoldierController.SyncPositionImmediate` and `Teleport` plus `ReplayPoseBypass`** for snapshot placement and reconciliation corrections.
3. **`MatchManager.Spawn` (`:654`) and `Combatant` flags** for creating networked soldiers: a new variant that sets `IsLocalPlayer = false`, `IsBot = false` (for remote humans) and a per-soldier `PrimaryWeaponOverride` and `PrimaryScopeOverride` (`SoldierController.cs:112-113`).
4. **Gate damage at `Health.ApplyDamage` (`Combat/Health.cs:117`).** It already has a replay early-out (`TelemetryMatchReplayer.IsPlaying`), so an `IsAuthority` check next to it is a natural place. `Ballistics.Fire` (`Weapons/Ballistics.cs:32`) is the single hitscan entry point, so rewind (re-pose hitboxes, then raycast) and a visual-only mode both go there. `LR2Firearm.Shoot` (`:2196-2305`) is the one place where a shot starts.
5. **`GameEvents` as the replication source**, with the caveat that its payloads hold live references. Serialize with combatant ids and weapon names, then re-raise on the receiving peer. `GameEvents.ShotFired`, `Hit`, `Killed`, `GrenadeThrown`, `MatchStateChanged` and `ScoreAwarded` are already raised at every point you need.
6. **`LR2Settings` plus `SettingsPanel`** for the netcode toggles (static properties on PlayerPrefs, `Changed` event), and a code-built uGUI page in the style of `SkirmishLobby.Create` for the lobby and network simulation UI, so the scene builder does not need to be re-run.
7. **`SkirmishSetup` and `LR2Session.PendingSettings`** as the lobby result the host broadcasts. `MediaDirector.ConfigureBenchSkirmish` (`World/MediaDirector.cs:57-125`) is a working example of building a match from a flag. For lobby configuration, the lobby can be serialized as the existing `SkirmishSetup.Saved` JSON shape.
8. **Snapshot data:** model it on the telemetry tick log (position, yaw, pitch, state), not on `.lr2p` or the killcam bone buffers.
9. **Killcam in MP:** `KillcamDirector.RecordSnapshots` and `RecordPose` already work on every `Combatant.All` soldier, not only the local one. If remote soldiers are real `SoldierController` instances posed by snapshot input, the killcam can record them unchanged. The kill event (killer and victim) must come from the server's `KillEvent`.
10. **Dedicated server later:** keep `MatchManager`, `Health` and `Ballistics` free of `UnityEngine.Input` and camera dependencies. Today the soldier prefab cannot run without its Kinemation rig, `Animator` and camera (hitboxes need the bone poses), so a headless server is a later, separate task.
