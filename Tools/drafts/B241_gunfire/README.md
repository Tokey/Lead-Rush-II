# B241 Draft: Realistic Gunfire Layers, Space Tails, HDR Mixing & Environment Audio

Implements plan items 1 to 5 of `Docs/AI_Collaboration/specs/B241.md` on top of `B240`, keeping all edits to `LR2Firearm.cs` minimal and leaving `WeaponAudioProfile.cs` untouched to avoid merge conflicts with concurrent weapon-animation work.

## Files in this draft

- `new/Assets/LR2/Runtime/Audio/LR2GunAudio.cs` (`LR2.Audio.LR2GunAudio`)
  Core gunfire layering, private audio PRNG (`System.Random`, never `UnityEngine.Random`), procedural clips (transient crack, distant supersonic crack, distant muzzle thump, low-ammo metallic follower ping, 3.45 kHz post-blast ear ring, surface-specific casing bounce), space-aware tail routing, and shell-casing surface bounce logic.
- `edits.json`:
  - `Assets/LR2/Runtime/Audio/LR2Audio.cs`: HDR loudness accumulator & dynamic culling, hard `MaxVoices = 40` pool cap, cached `ListenerIndoors` (<= 4 Hz) & `ListenerIndoorBlend` crossfade, paired indoor/outdoor tail crossfade & continuous LPF/reverb updates, `LR2AudioStats.GetAudibleTailSeconds` tail slot lifetime, `-12 dB` close-blast muffle & LPF sweep, `LR2MasterLimiter.EnsureAttached`, and `LR2AudioCapture.LogEvent` instrumentation.
  - `Assets/LR2/Runtime/Weapons/LR2Firearm.cs`: short delegation calls in `Shoot`, `PlayShotAudio`, `PlayWeaponShotAudio`, and `PlayEchoes`.
  - `Assets/LR2/Runtime/Weapons/Ballistics.cs`: `Fire` optional `suppressed` parameter and `ProcessNearMisses` supersonic `bulletCrack` gating (`!suppressed` and `<= 60 m` from shooter; keeps `bulletWhizz` and `GameEvents.RaiseNearMiss` intact).
  - `Assets/LR2/Runtime/Weapons/LR2Grenade.cs`: triggers `LR2GunAudio.OnExplosionNearListener` in `Explode()` when the active listener is within `12 m`.
  - `Assets/LR2/Runtime/FX/ShellCasing.cs`: delegates `OnCollisionEnter` to `LR2GunAudio.PlayShellCasingBounce` (up to 2 bounces, private-PRNG pitch variation, `SurfaceDetector`-driven bounce sound).

Note: `LR2.Runtime.csproj` is outside `Tools/apply_draft.py` allowed paths. After applying this draft, regenerate project files in Unity (or add `Assets\LR2\Runtime\Audio\LR2GunAudio.cs` to `LR2.Runtime.csproj`) before running `dotnet build`.

## Method-level guide for `LR2Firearm.cs` and `WeaponAudioProfile.cs`

- `WeaponAudioProfile.cs`: **no edits** (all existing `SoundSet` fields and `TailFor`/`NpcShotForDistance` helpers are reused as-is).
- `LR2Firearm.Shoot()`: passes `IsSuppressed` as the optional 9th argument (`suppressed`) to `Ballistics.Fire(...)` so near-miss checks know when a suppressor attachment is fitted.
- `LR2Firearm.PlayShotAudio()`: caches `_indoors` at most 4 times per second via `LR2GunAudio.GetShooterIndoors(GetInstanceID(), pos)`, then calls `LR2GunAudio.PlayWeaponShotAudio(..., AmmoInMagazine, MagazineSize)` (which also triggers `PlayEchoes` once per tail beat).
- `LR2Firearm.PlayWeaponShotAudio(...)`: keeps its exact 10-parameter signature (used by killcam replay `PlayReplayShotEffects`) and forwards to `LR2GunAudio.PlayWeaponShotAudio(...)`.
- `LR2Firearm.PlayEchoes(Vector3 origin, SoundSet tail)`: forwards to `LR2GunAudio.PlayEchoes(origin, tail, _indoors, _shotCounter)`.

## What each part does & how to switch it off

Every feature uses a public static toggle in `LR2GunAudio` (all `true` by default, reset on subsystem registration):

| Part | Behaviour | Switch off |
|---|---|---|
| **a. Per-shot variation & layering** | 1P shots layer a procedural transient crack (`LR2_ShotCrack` / `LR2_ShotCrackSup`), first-shot RMS compensation via `LR2AudioStats`, the core body, a `0..3 ms` offset mechanical bolt layer, `>= +-5 %` pitch jitter via private `System.Random`, and early wall echoes (`<= 40 m`). Far 3P unsuppressed guns (`20..130 m`) split a supersonic `LR2_FarCrack` (`dist / 780 s`) ahead of the `LR2_FarThump` + body (`dist / 343 s`), and `Ballistics` disables `bulletCrack` for suppressed rounds and `> 60 m` shots. | `LR2GunAudio.EnableLayerVariation = false;` |
| **b. Space-aware tails** | Probes `ListenerIndoors` and per-gun `GetShooterIndoors` at most every `0.25 s` (`4 Hz`), smooths `ListenerIndoorBlend`, crossfades exterior & interior tails under one `WeaponSoundTailRouter` slot when shooter and listener spaces differ or transition, and continuously updates `AudioLowPassFilter` occlusion and `AudioReverbFilter` room mix on active tails. | `LR2GunAudio.EnableSpaceAwareTails = false;` |
| **c. HDR mixing & 40-voice ceiling** | Accumulates listener-perceived loudness (`volume * distanceGain * categoryWeight`) into `LR2Audio.HdrLoudness`, dynamically raises `HdrCullThreshold` under heavy fire to skip low-priority distant sounds (`priority >= 100`), drives `DuckFactor` smoothly, and enforces `MaxVoices = 40` (stealing quietest/oldest lower-priority voices; never exceeds 40 voices). Preserves the rest `-15.9 dB` `Footsteps`/`Weapons` ratio for `Footstep.AudioMixUnderGuns`. | `LR2GunAudio.EnableHdrMixing = false;` |
| **d. Close-explosion ear ring & muffle** | Explosions within `12 m` of the active listener apply a `2.6 s` `-12 dB` world duck (`MuffleWorldGain`), sweep a global low-pass cutoff from `880 Hz` back to `22 kHz` on non-UI/Music voices, and play a quiet cached `3.45 kHz` procedural sine fade (`LR2_EarRing`, non-stacking). Single ring-level setting constant: `LR2GunAudio.ExplosionRingVolume` (`0.045f` default). | `LR2GunAudio.EnableExplosionEarRing = false;` (or `LR2GunAudio.ExplosionRingVolume = 0f;`) |
| **e. Last-20% magazine cue** | In the last `20 %` of the magazine (`< round(MagazineSize * 0.20)`, e.g. last 6 of 30 rounds), shifts the 1P mechanical bolt pitch upward (`1.03x..1.13x`) and layers a subtle rising procedural metallic ping (`LR2_LowAmmoMech`). | `LR2GunAudio.EnableLowAmmoCue = false;` |
| **f. Surface-aware shell casings** | Allows up to 2 casing bounces with private-PRNG pitch variation and `SurfaceDetector`-based gain/pitch/overtone (`Metal`, `Glass`, `Wood`, `Concrete`, `Dirt`, `Fabric`, `Plastic`, `Water`). | `LR2GunAudio.EnableSurfaceCasings = false;` |

Simulation & bench invariants preserved:
- Zero `UnityEngine.Random` calls in gunfire, echoes, bullet flyby, or casing audio.
- Zero per-shot managed heap allocations in steady state (clips, dictionaries, scratch lists, and clip-name tail caches are pre-allocated/cached).
- `GameEvents.RaiseShotFired`, `GameEvents.RaiseNoise`, and `GameEvents.RaiseNearMiss` radii and events are unchanged.
- `-lr2Mute`, `-lr2AimBench`, `MenuQuiet`, and `LR2Audio.CategoryVolume` continue to govern all loudness.

## How to verify with `LR2AudioCapture` and `LR2AudioStats`

1. **Apply & build:**
   - Preview/apply: `python Tools/apply_draft.py Tools/drafts/B241_gunfire` then `--apply`.
   - Ensure `LR2GunAudio.cs` is in `LR2.Runtime.csproj` and verify `dotnet build LR2.Runtime.csproj` & `LR2.Editor.csproj` report `0 Error(s)`.
2. **Capture run (`-lr2AudioCapture`):**
   - Launch a combat QA / skirmish run with `-lr2AudioCapture Logs/b241_capture` (do not pass `-lr2Mute` if inspecting output loudness; `-lr2AudioCapture` logs `audio_events.jsonl` even headless).
   - Inspect `Logs/b241_capture/audio_events.jsonl`:
     - **Variation (a):** across 30 consecutive player shots (`set` = `shot.body` / `shot.first` / `shot.mech`), confirm `>= 20` unique `(clip, pitch)` pairs, `shot.crack` present at `delay: 0`, and `shot.mech` staggered in `0..0.003 s`.
     - **Far split (a):** for `npc.far.crack` vs `npc.far.thump` at `dist >= 20`, confirm `crack` `delay` (`dist / 780`) is strictly smaller than `thump` `delay` (`dist / 343`).
     - **Voice budget & HDR culling (c):** confirm max concurrent non-dropped playing voices `<= 40` and `voiceDropped: true` appears on distant low-priority (`npc.far.*` / `shot.echo`) layers during heavy 12-bot firefights instead of dropping local player shots.
     - **Space tails (b):** confirm `shot.tail.ext` and `shot.tail.int` both appear when shooting across indoor/outdoor boundaries (`tailAccepted: true`).
     - **Low-ammo & casings (e, f):** confirm `shot.lowammo` events appear on the last 6 rounds of a 30-round mag with rising `pitch`, and `casing.hit` / `casing.surface` appear with varied pitches.
3. **`LR2AudioStats` check:**
   - Confirm `LR2AudioStats.Count >= 200` (`Audio.VoiceBudget` QA check) so `LR2AudioStats.GetAudibleTailSeconds` releases router slots at measured `-40 dB` tail duration (~`0.75..0.95 s`) and `ComputeFirstShotGainCompensation` equalizes quiet `fireFirstShot` clips.
4. **QA suite:**
   - Run `LR2QABotRunner` and verify `Audio.TailReservationRollback`, `Audio.IndoorOutdoorTailContrast`, `Audio.TailSustainedFire`, `Audio.MasterLimiterActive`, `Audio.VoiceBudget`, `Audio.BulletFlybySFX`, and `Footstep.AudioMixUnderGuns` (`-14.0` to `-18.5 dB`) all PASS with `0` runtime errors.

## What the user should listen for

- **Full-auto bursts (MK18 / AK-12):** each shot has an immediate crisp snap + distinct bolt tick (`0-3 ms` organic micro-jitter) instead of sounding like one looped machine-gun sample; the first shot hits as hard as follow-ups.
- **Last 6 rounds of a 30-round mag:** a subtle rising metallic ring/shift in the action signals the magazine is nearly empty before the final dry click.
- **Moving between indoors and outdoors (e.g. Saltworks warehouse doorway):** firing from inside toward outside (or standing inside listening to outside shots) smoothly blends room reverb and outdoor decay without abrupt tail cuts.
- **Distant firefights & suppressed guns:** far unsuppressed shots arrive as a sharp crack slightly before the low-end thump; suppressed fire nearby produces only a quiet bullet whizz with no supersonic snap.
- **Close grenade blast (`< 12 m`):** brief `2.6 s` muffled low-pass recovery (`-12 dB` world duck) with a very faint `3.45 kHz` ring that fades cleanly without harshness.
- **Shell casings:** spent brass rings brighter on metal/concrete and drops to a duller tap on dirt, wood, or grass, with a second quieter bounce.
