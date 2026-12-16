# B247 Draft: HUD Weapon & Kill Feed Icons

Replaces the weapon name and `FRAG xN` text in the bottom-right HUD weapon block and the `[WEAPON]` tag in the top-right kill feed with crisp side-profile silhouettes baked from the game's own weapon prefabs (plus procedural silhouettes for environmental kill causes).

## Files in this draft

- `new/Assets/LR2/Editor/LR2HudIconBuilder.cs` (`LR2.EditorTools.LR2HudIconBuilder`):
  Editor tool (`LR2/UI/Build HUD icons`, batch method `LR2.EditorTools.LR2HudIconBuilder.BuildIcons`). Loads every prefab under `Assets/LR2/Prefabs/Weapons`, switches firearms to their iron-sight mesh/parts while disabling optional sights, effect renderers (`ParticleSystemRenderer`, `LineRenderer`, `TrailRenderer`, `MuzzleFlash`, `HeatHazeEmitter`, `ShellEjector`), shadow-only renderers, and glass/reticle materials, then rasterises triangles orthographically from the left side (barrel pointing left; profile XY for `LR2_Grenade` so the spoon is visible) using a 4x4 supersampled grid with thin-feature widening (< 1.5 px widened while guarding >= 0.75 px gaps). Writes white-on-transparent PNGs to `Assets/LR2/Resources/LR2/UI/Icons/Icon_<KEY>.png` (and `_S.png` when a suppressor attachment exists) imported as Sprite (Single), alpha is transparency, mipmaps on, Trilinear, Clamp, Uncompressed.
- `new/Assets/LR2/Runtime/UI/HudIcons.cs` (`LR2.UI.HudIcons`):
  Runtime helper that normalizes weapon/cause names (`AK12`, `AK74N`, `FAL`, `MK18`, `MK23`, `KNIFE`, `TORCH`, `FRAG`), loads and caches sprites from `Resources/LR2/UI/Icons/`, falls back to `HUDController`'s procedural grenade sprite if `Icon_FRAG` is missing, and generates 128x128 procedural SDF sprites for `Fall`, `Drone`, `Fire`, `EXPLOSIVE`/`Explosion`, and `DEBRIS` (returning `null` for unclear causes like `Suicide` so text remains).
- `edits.json` -> `Assets/LR2/Runtime/UI/HUDController.cs`:
  - `EnsureWeaponIcons()` creates child `WeaponIcon`, 3 pooled `GrenadeIcon_0..2` images, and `GrenadeCount` text under `weaponName.rectTransform` with the exact dim-white colour and `Shadow` of `weaponName` (so `HUD.BottomRightNoOverlap` and `HudLife`'s weapon-swap slide continue to work).
  - `UpdateAmmo()` caches the last weapon key, suppressor state, visibility, grenade count, ammo counts, fire mode, and reload state, touching images/text only on change and allocating 0 bytes per frame in steady state (`CachedNumber`, `CachedMultiplier`, `FireModeLabel`, `ReferenceEquals`). Falls back to the old text if no weapon icon sprite is found.
  - `OnKilled()` / `BuildKillFeedEntryWithIcon()` / `UpdateFeed()` render the weapon/cause icon inline at 20 units high tinted `#C8C8C8` with soft shadow, preserve the gold `HEADSHOT` tag, and fade the whole entry (names + icon) together via a `CanvasGroup` on the feed entry.

## Editor calls to run after applying

1. Compile `LR2.Runtime` and `LR2.Editor` (`dotnet build`).
2. Generate the icon PNGs in batch mode (no arguments):
   `Unity -batchmode -projectPath . -executeMethod LR2.EditorTools.LR2HudIconBuilder.BuildIcons -quit`
   (or via the Editor menu `LR2/UI/Build HUD icons`).
   Verify `Assets/LR2/Resources/LR2/UI/Icons/` contains `Icon_MK18.png`, `Icon_MK18_S.png` (and `_S` for every weapon with a suppressor attachment), `Icon_MK23.png`, `Icon_AK12.png`, `Icon_AK74N.png`, `Icon_FAL.png`, `Icon_KNIFE.png`, `Icon_TORCH.png`, `Icon_FRAG.png`.

## What to look at in the game / QA

1. **Bottom-right HUD (1080p):**
   - Equip each of the 5 guns (`MK18`, `MK23`, `AK-12`, `AK-74N`, `FAL`), `Knife`, and `Torch`: confirm the text is empty and each silhouette is crisp, distinct, right-aligned, and 40 units high (rifles) / <= 190 wide with no `FRAG xN` text.
   - Attach a suppressor (inspect `I` -> `1`): confirm the silhouette switches to `_S` showing the suppressor.
   - Throw grenades (`G`): confirm grenade icons sit 18 units left of the weapon silhouette (26 units high), drop from 2 to 1 to 0, and if `>= 4` grenades are configured, show 1 icon + `xN`.
   - Swap weapons (`1`/`2`/`3`/`4`): confirm `HudLife` slides the icons cleanly with `weaponName.rectTransform`.
2. **Kill feed (top-right):**
   - Confirm weapon kills, knife kills, frag kills, drone kills, fall deaths, fire/explosive/debris kills show the inline 20-unit `#C8C8C8` icon between killer and victim (or left of victim for self/env), keep gold `HEADSHOT`, and fade smoothly with the text.
3. **QA checks:**
   - Run `HUD.BottomRightNoOverlap` and confirm 0 runtime errors and 0 per-frame GC allocations from `UpdateAmmo` when nothing changes.
