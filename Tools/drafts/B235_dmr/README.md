# B235 Draft: SVD DMR Plumbing (Points 1-9)

Integrates the Dragunov **SVD** (`Assets/Demo/Items/SVD/SVD.fbx`) as an extra semi-automatic DMR primary (`PrimaryWeaponNames[4] = "SVD"`, `weaponPrefabs[7] = LR2_SVD`).

Scope: points 1 to 9 of `Docs/AI_Collaboration/specs/B235.md` plus `LR2Firearm.ResolveWeaponAnimator`. Point 10 (`Docs/Hub/src/tabs/01-game.html` and `01-game.js`) is left for later. All first-guess pose, grip, hold-offset, and sight-alignment values are stored in named constants copied from `AK74N` / `FAL` for Claude's pose pass.

---

## Method-Level Guide for Shared / Active Files

Claude is actively editing `LR2Firearm.cs`, `LR2ContentBuilder.cs`, and `LR2ScopeBuilder.cs`. Every edit in those three files is listed by method/block and purpose below:

### `Assets/LR2/Editor/LR2ContentBuilder.cs`
1. **SVD constants (field block after `DemoReloadAssetPath`)**:
   - `SvdFbxPath`, `SvdReloadClipPath`, `SvdWeaponControllerOut`, `BaseWeaponControllerPath`, `BaseWeaponReloadClipPath`, `SvdModelYawDeg` (`180f`), and first-guess pose/grip/hold constants copied from `AK74N`: `SvdRightGripOffset`, `SvdLeftGripOffset`, `SvdHoldOffset`.
2. **`WeaponSpec` class & `Guns[]` array**:
   - Adds `public float audibleRadius = 70f;` (default unchanged for existing guns).
   - Appends the `"SVD"` `WeaponSpec` entry (`AK74N_Scriptable.prefab` donor, `audio = "FAL"`, `akMaterials = true`, `WeaponClass.Sniper`, semi-auto `280 rpm`, `10/40/70` ammo, `78/75/62` damage, `65 m` range, `1.6x` head, `0.24 s` ADS, `0.26 s` sprint-to-fire, `0.58` ADS FOV, `95 m` audible radius).
3. **`BuildWeapon(WeaponSpec spec)`**:
   - Writes `def.audibleRadius = spec.audibleRadius;`.
   - Calls `if (spec.id == "SVD") SynthesizeSvdBody(go);` right before `ApplyWeaponMaterials(go)`.
   - Extends the weapon `Animator` search (`chosenAnim`) with `cand.transform.Find("Dragunov_SVD") != null`.
4. **`SynthesizeSvdBody(GameObject go)` & `BuildSvdWeaponAnimatorOverride()` (new private helpers before `BakeReloadRestPose`)**:
   - Strips the donor `AKS-74N` mesh (`AK12Rig`), `DefaultAimPoint`, and demo `ScopeAttachment`s; instantiates `Assets/Demo/Items/SVD/SVD.fbx` under a child `"SVD"` rotated `180 deg` around Y (the FBX faces `-Z` in `Assets/Demo/Prefabs/Generic/SVD.prefab`); attaches/configures an `Animator` using a generated `AnimatorOverrideController` at `Assets/LR2/Data/Weapons/SVD_WeaponAnimator.overrideController` (based on `WeaponAnimator.controller`, overriding `W_Reload` with unstretched `W_SVD_ReloadEmpty.anim`).
5. **`BuildSoldiers()` (`order[]`)**:
   - Includes `LR2_Knife.prefab` `[5]`, `LR2_Torch.prefab` `[6]`, and appends `LR2_SVD.prefab` `[7]` to match `LR2ContentBuilder.Robot.cs` and `SoldierController.rifleSlotMap`.

### `Assets/LR2/Editor/LR2ScopeBuilder.cs`
1. **SVD mount constants & `WeaponSpecs[]` entry**:
   - Adds named first-guess constants copied from `AK74N` (`SvdFbxPath`, `SvdRailTopY`, `SvdScopeZRange`, `SvdMountZ`, `SvdIronAimPos`, `SvdIronRearZ`, `SvdRemoveHalfX`, `SvdFrontZMin/Max/YCut`, `SvdRearZMin/Max/YCut`, `SvdRailBridgeZMin/Max/Y`) and appends the `"SVD"` `WeaponOpticMountSpec` (`addTopRailBridge = true`).
   - Note for sight pass: `SVD.fbx` muzzle (`ShootPoint` in `Demo/Prefabs/Generic/SVD.prefab`) is at `z = +0.8384 m` and old `AimPoint` at `(0, 0.0355, -0.231)`, so Claude will likely want to measure `SVD.fbx` front/rear sight coordinates and adjust `SvdFrontZMin/Max/YCut`, `SvdRearZMin/Max/YCut`, and `SvdIronAimPos` in Unity.
2. **`BuildUnifiedWeaponScopes()`**:
   - Picks `defaultScopeIdx` (`LR2_Scope_Trijicon` = `ACOG 4X` when `spec.id == "SVD"`, otherwise index `0` = `HoloSight`) for the prefab's active optic and `entity.defaultAimPoint`, leaving all 6 sights (Iron + 5 scopes) selectable.
3. **`FindOriginalFbxMesh(string weaponId, Mesh fallback)`**:
   - Adds `"SVD" => SvdFbxPath`.

### `Assets/LR2/Runtime/Weapons/LR2Firearm.cs`
1. **`ResolveWeaponAnimator()`**:
   - Adds `cand.transform.Find("Dragunov_SVD") != null` so `LR2Firearm` binds the `"SVD"` child `Animator` (driving `Dragunov_SVD/Root/{Mag,Charge,Safety}`). Leaves `OnReload` untouched so Claude's reload-timing refactor does not conflict.

### Other Checklist Files (Points 2-8)
- `Assets/LR2/Editor/LR2ContentBuilder.Robot.cs`: appends `"SVD"` at `[7]` in `BuildRobotSoldiers()` `order[]` (`[5]` Knife, `[6]` Torch preserved).
- `Assets/LR2/Runtime/Characters/SoldierController.cs`: extends `rifleSlotMap = { 0, 2, 3, 4, 7 }`; bots stay on slot `0` (`MK18`), leaving HLI / `-lr2AimBench` unchanged.
- `Assets/LR2/Runtime/Game/MatchSettings.cs`: appends `"SVD"` at index `4` in `PrimaryWeaponNames` (append-only preserves saved `PlayerPrefs` and `ExperimentSession.playerWeapon` indices); adds `DefaultScopeForWeapon(int weaponIndex)` returning `3` (`ACOG 4X`) for SVD (`4`) when `LR2.SelectedPrimaryScope.v1` is unset.
- `Assets/LR2/Runtime/UI/MainMenuController.cs`: appends SVD entry to `WeaponBlurbs`.
- `Assets/LR2/Runtime/Game/TuringTestSession.cs`: maps `"SVD"` / `"DRAGUNOV"` -> `4` in `MapWeaponIndex`.
- `Assets/LR2/Runtime/Characters/FirstPersonPoseCheck.cs`: maps `-lr2Weapon svd` -> `SelectedPrimaryWeapon = 4` in `Boot()`.
- `Assets/LR2/Editor/LR2AimGripAudit.cs`: appends `"Assets/LR2/Prefabs/Weapons/LR2_SVD.prefab"` to `Prefabs[]`.

---

## Reload Clip & Skeleton Check

1. **`C_SVD_ReloadEmpty.asset` target**: `Assets/Demo/Items/SVD/C_SVD_ReloadEmpty.asset` references `clip` GUID `ba0c14a4ebc186548b843193194449fd` -> `Assets/Demo/Items/AK12/C_AK12_ReloadEmpty.anim` (`m_StopTime = 4.4666667 s`).
2. **Skeleton path comparison vs `AA_AK12_Reload_Empty.asset`** (`clip` GUID `aeb008d734e314d4ca85df4440ccbf57` -> `Assets/KinemationDemo/Animations/Weapons/AK12/C_AK12_ReloadEmpty.anim`, `4.4666667 s`):
   - Both clips contain `150` `path:` entries (`75` unique transform paths). `149` of `150` match identically (`Skeleton/Hips/...`, `Skeleton/IK_Elbow_Left/Right`, `Skeleton/IK_Hand_Left/Right`, `Skeleton/ik_hand_gun`, etc.).
   - **1 path differs:** Demo `C_AK12_ReloadEmpty.anim` animates `rootBone/WeaponBone`, whereas v4 `C_AK12_ReloadEmpty.anim` and the live robot (`Assets/KinemationDemo/Settings/Rig_UnityCharacter.asset:269`) use `Skeleton/WeaponBone` (depth 1 under `Skeleton`).
   - Because of that path mismatch (and old-framework `AnimSequence` incompatibility), SVD uses the v4 AK arm clip (`AA_AK12_Reload_Empty.asset`, inherited from `AK74N_Scriptable.prefab`) paired with unstretched `W_SVD_ReloadEmpty.anim` (`1.0x`, no `1.126x` stretch).
3. **Curve key times (`W_SVD_ReloadEmpty.anim` vs `W_AK12_ReloadEmpty.anim`)**:
   Both clips are authored on the **exact same `30 fps` timeline**; `W_SVD_ReloadEmpty.anim` simply ends at `3.9667 s` without trailing idle padding:

| Event (from `Mag` & `Charge` curves) | `W_SVD_ReloadEmpty.anim` (`3.9667 s`) | `W_AK12_ReloadEmpty.anim` (`4.5000 s`) |
|---|---|---|
| Last idle key before mag moves | `0.5000 s` | `0.5000 s` |
| Mag unlock / tilt begins (`Mag.m_LocalRotation.x`, `m_LocalPosition.y`) | `0.5333 s` | `0.5333 s` |
| Mag out (leaves magwell peak `m_LocalPosition.y`) | `0.7000 s` | `0.7000 s` |
| Mag lowest reach (`m_LocalPosition.y`/`z`) | `1.1333 s` | `1.1333 s` |
| Mag inserted / seated (`m_LocalPosition.y` returns) | `1.4333–1.6000 s` | `1.4333–1.6000 s` |
| Mag locked flush at rest (`-0.707107`) | `2.0000–2.0333 s` | `2.0000–2.0333 s` |
| Charging handle pull back (`Charge.m_LocalPosition.y`) | `2.9000 -> 3.0000 s` | `2.9000 -> 3.0000 s` |
| Charging handle held back | `3.0000–3.1000 s` | `3.0000–3.1000 s` |
| Charging handle forward (`->` rest) | `3.1333 -> 3.2000 s` | `3.1333 -> 3.2000 s` |

Note: keep `LR2Firearm.OnReload` playing `W_SVD_ReloadEmpty.anim` at `1.0x` relative to `AA_AK12_Reload_Empty` (do not scale by `clip.length / reloadClip.clip.length`). With `audio = "FAL"`, `WA_FAL` cues (`0.120 / 0.439 / 0.711` of `4.467 s` = `0.536 / 1.961 / 3.176 s`) also align closely with these events.

---

## Balance & Time-to-Kill Comparison (with LR2 Armour)

In LR2 (`Assets/LR2/Runtime/Combat/Health.cs`, `LR2ContentBuilder.Robot.cs:660-661`), soldiers spawn with **`100 HP + 50 armour = 150` effective health** (armour absorbs damage 1:1 first, overflow carries into HP). Zone multipliers are `upperTorso = 1.1x`, `lowerTorso = 1.0x`, `limb = 0.9x`, and `head = 1.5x` (`1.6x` on SVD). `TTK = (hits - 1) * 60 / rpm`.

- **Why `78 / 75 / 62` instead of `B235.md`'s `62 / 56 / 50`:** `62 / 56 / 50` yields 2 body shots only against unarmoured `100 HP`, requiring **3 body shots (`429 ms` at `280 rpm`)** against LR2's `150` effective HP (slower than both FAL and AK-12). Setting `near = 78` (`<= 40.3 m`), `mid = 75` (`<= 81.25 m`), `far = 62` (`> 81.25 m`) makes SVD a reliable **2-body-shot kill (`214 ms`)** for both upper (`1.1x`) and lower (`1.0x`) torso hits at close and middle distance against armoured soldiers, dropping to 3 body shots (`429 ms`) past `81.25 m`.
- **Handling trade-offs vs FAL:** semi-automatic (`280 rpm` vs `500 rpm` auto), `10`-round mag (vs `20`), slower ADS (`0.24 s` vs `0.18 s`) and sprint-to-fire (`0.26 s` vs `0.20 s`), louder (`95 m` vs `70 m`).

| Distance | Weapon | Base dmg | Upper torso (`1.1x`) hits / TTK | Lower torso (`1.0x`) hits / TTK |
|---|---|---|---|---|
| **10 m** | **AK-12** (`600 rpm`, auto) | `37.5` | `4` hits / `300 ms` (`41.25`) | `4` hits / `300 ms` (`37.5`) |
| **10 m** | **FAL** (`500 rpm`, auto) | `48.0` | `3` hits / `240 ms` (`52.80`) | `4` hits / `360 ms` (`48.0`) |
| **10 m** | **SVD** (`280 rpm`, semi) | `78.0` | **`2` hits / `214 ms`** (`85.80`) | **`2` hits / `214 ms`** (`78.0`) |
| **30 m** | **AK-12** (`600 rpm`, auto) | `30.0` | `5` hits / `400 ms` (`33.00`) | `5` hits / `400 ms` (`30.0`) |
| **30 m** | **FAL** (`500 rpm`, auto) | `42.0` | `4` hits / `360 ms` (`46.20`) | `4` hits / `360 ms` (`42.0`) |
| **30 m** | **SVD** (`280 rpm`, semi) | `78.0` | **`2` hits / `214 ms`** (`85.80`) | **`2` hits / `214 ms`** (`78.0`) |
| **60 m** | **AK-12** (`600 rpm`, auto) | `25.0` | `6` hits / `500 ms` (`27.50`) | `6` hits / `500 ms` (`25.0`) |
| **60 m** | **FAL** (`500 rpm`, auto) | `37.5` | `4` hits / `360 ms` (`41.25`) | `4` hits / `360 ms` (`37.5`) |
| **60 m** | **SVD** (`280 rpm`, semi) | `75.0` | **`2` hits / `214 ms`** (`82.50`) | **`2` hits / `214 ms`** (`75.0`) |

---

## How to Apply & Check

1. Dry-run and apply:
   - `python Tools/apply_draft.py Tools/drafts/B235_dmr`
   - `python Tools/apply_draft.py Tools/drafts/B235_dmr --apply`
2. Compile `LR2.Runtime.csproj` and `LR2.Editor.csproj` (`0 Error(s)`).
3. Run Unity builders to generate `WD_SVD.asset`, `SVD_WeaponAnimator.overrideController`, `LR2_SVD.prefab`, scope meshes, and updated `LR2_SoldierSettings.asset` (`LR2 > Build Everything` or `LR2ContentBuilder.BuildWeapons()` + `BuildRobotSoldiers()`).
4. Run Claude's pose/sight/grip pass:
   - `-lr2PoseCheck -lr2Weapon svd` (check `SVD` hold height, left-hand grip, `Dragunov_SVD` reload sync, iron/ACOG alignment, and front/rear `LR2MeshCut` box coordinates).
   - `LR2AimGripAudit` (all 6 sights on `LR2_SVD.prefab`, `>= 30 mm` near-clip clearance, `<= 4 px` pivot error).
   - `LR2QABotRunner` (`0` runtime errors) and verify `-lr2AimBench` stays unchanged.
5. **Follow-ups left open:**
   - Point 10 (`Docs/Hub/src/tabs/01-game.html` and `01-game.js`, adding `WD_SVD` and `'s6'` plot series).
   - If `Tools/drafts/B247_icons/` lands, re-run `LR2HudIconBuilder.BuildIcons` so `Icon_SVD.png` is baked (and check `HudIcons.NormalizeWeaponKey` for `"SVD"`).
   - Optional dedicated `WA_SVD` audio profile using `Assets/Audio/SVD [SINGLE SHOT] Sound Effect.wav` (currently uses `WA_FAL`).
