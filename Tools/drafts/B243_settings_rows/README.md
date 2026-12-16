# B243 / B238 / B244 / B242 Draft: Settings Rows for HUD Motion, Look Strength, Flag Visuals, and Weapon Effects

Adds the four player setting controls requested in `AGENT_COORDINATION.md` item 8 (Queue A item 6) across `SettingsPanel.cs` and `LR2UIBuilder.cs` in the same layout pattern as existing slider and toggle rows.

## Files in this draft

- `edits.json` -> `Assets/LR2/Runtime/UI/SettingsPanel.cs`:
  - Adds `hudMotion` + `hudMotionValue` (`0` to `100 %`, bound to `LR2Settings.HudMotion`).
  - Adds `lookStrength` + `lookStrengthValue` (`0` to `100 %`, bound to `LR2Settings.LookStrength`).
  - Adds `flagVisuals` (`LR2Settings.FlagVisuals`).
  - Adds `weaponEffects` (reads saved `PlayerPrefs` key `LR2_WeaponFxV2` on `Load()`, writes via `LR2WeaponFxSettings.SetEnabled(v)` + `LR2Settings.Save()`, and restores `true` in `ResetDefaults()`).
- `edits.json` -> `Assets/LR2/Editor/LR2UIBuilder.cs`:
  - `GAMEPLAY` tab (`playTab`, left column below `AI DEBUG HUD [F3]`): adds `HUD MOTION` slider (`y = -572`) and `FLAG VISUALS` toggle (`y = -627`).
  - `GRAPHICS` tab (`gfxTab`, right column below `RAY TRACING (DXR)`): adds `LOOK STRENGTH` slider (`y = -652`) and `WEAPON EFFECTS` toggle (`y = -710`), placing `UpscalerStatusNote` at `y = -752` inside the right column card (`-775` bottom).

## Checks for Claude after applying

1. Apply and compile both assemblies (`dotnet build`), keeping `Assets/` clean until `UNITY:` is ready:
   - `py -3 Tools/apply_draft.py Tools/drafts/B243_settings_rows --apply`
2. Rebuild UI assets via `LR2BuildPipeline` or `LR2.EditorTools.LR2UIBuilder` so the serialized main-menu and pause-menu settings panels include the four new controls.
3. Open Settings in the game at `1080p` and `1440p`:
   - Confirm `HUD MOTION` and `FLAG VISUALS` on `GAMEPLAY` and `LOOK STRENGTH` and `WEAPON EFFECTS` on `GRAPHICS` sit inside their cards with no text or widget overlap.
   - Confirm `RESET DEFAULTS` restores `100 %` on both sliders and turns both toggles on.
