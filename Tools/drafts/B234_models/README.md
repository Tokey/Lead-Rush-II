# B234 + B249 Draft: Laser Device & Cartridge Cases

- **Part A (`LR2LaserModuleModel.cs`)**: Rifle PEQ-style box (~2,166 verts) and compact pistol light/laser (~960 verts), saved to `Assets/LR2/Data/Weapons/Meshes/Mesh_LaserDevice_{Rifle,Pistol}.asset`.
  - Rifle: 1.5 mm long-edge bevels, 3 mm lower front-third top step, 0.6 mm inset +x panel with 4 slotted corner screws, 6 mm laser bezel at (0,0) + 10 mm illuminator bezel below, 12-flute windage/elevation turrets, 16-knurl rear battery cap with coin slot, 1 mm proud oval rubber fire button, rotary selector with pointer rib, -x slanted-jaw rail clamp + hex bolt, yellow/black warning triangle.
  - Pistol: beveled housing, 6 mm laser at (0,0), wide light lens below (+x), two rear paddle levers, -x rail clamp.
- **Part B (`LR2BrassCaseModel.cs`)**: 16-side lathe cases at scale 1 with 6 mm open mouth, dark inner bottom, extractor groove, rim, primer pocket + dent.
  - `556`, `545`, `762`: 386 verts each; `45`: 322 verts. Materials: `M_Case_Brass`, `M_Case_Steel545` (545), `M_Case_Inner`.
  - `ShellCasing.cs` and `ShellEjector.cs` do not read `localScale`, so no runtime edits are needed.
- **Entry points**:
  - `LR2.EditorTools.LR2ContentBuilder.RefreshLaserDevices()`
  - `LR2.EditorTools.LR2BrassCaseModel.BuildPrefabs()`
- **What to check in screenshots**:
  1. Laser beam exits the centre 6 mm aperture cleanly on all 5 guns (no clipping with illuminator/housing).
  2. Rifle top step, fluted turrets, rear battery cap, selector rib, and rail clamp jaws sit flush against the handguard.
  3. Ejected cases on Mk18 (brass), AK12/AK74N (dark lacquer 5.45), FAL (7.62), Mk23 (.45) have realistic size, open mouth, and primer dent.
