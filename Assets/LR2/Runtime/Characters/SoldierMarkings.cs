using System.Collections.Generic;
using LR2.Combat;
using UnityEngine;
using UnityEngine.Rendering;

namespace LR2.Characters
{
    /// <summary>
    /// B334 (user 12-19: "Improve soldier visibility. Add various stuff (ornaments, tac lights or faction color, or something else to make
    /// them more visible but without ruining realism"). The marks real units wear, fixed to the bones so they follow every pose and the
    /// ragdoll: a team-colour armband with two pale stripes on each upper arm, a pale ID patch on the chest, a larger one on the back, a
    /// pale patch on top of the helmet, and a small helmet strobe that blinks for teammates only (enemies never show one, so it gives
    /// nobody away). The pale parts carry brightness, not only colour, so a soldier stands out in rain and in shadow, where the old tint
    /// sank into the background. Built at runtime from the soldier's own bones and body mesh (no prefab rebuild): the sizes come from the
    /// mesh around each bone. No colliders, no shadows, shared materials. Off unless <c>-lr2Marks</c> is given (12-19: AAA shooters carry no such marks).
    /// SoldierVisuals creates it and tells it the team.
    /// </summary>
    public sealed class SoldierMarkings : MonoBehaviour
    {
        // 12-19 (user: "Look at other AAA games and do what they do with skins this looks horrible"): no AAA realistic shooter puts
        // team-coloured patches, LEDs or chemlights on its soldiers (research workflow wf_e2151120-5f2: CoD, Battlefield 6/2042,
        // Siege, Sandstorm, Squad, Arma, CS2); the factions' uniforms and the HUD marker over teammates carry friend or foe. The
        // marks stay for a look on request only: -lr2Marks.
        public static readonly bool Enabled = System.Array.IndexOf(System.Environment.GetCommandLineArgs(), "-lr2Marks") >= 0;

        private enum Kind { Band, Stripe, Patch, Strobe, StrobeOff, Led, Chem, Cord }

        // Emissive: nits x (1 - exposure weight) is what stays on the screen whatever the exposure, in paper-white units (the lamps hold
        // 150 x 0.017 = 2.5). The pale parts hold about 0.15-0.18 (a faint lift that shows in shade and rain, not a glow), the strobe 3.
        private const float BandNits = 3f, PatchNits = 10f, StrobeNits = 300f;
        private const float BandExposure = 0.99f, PatchExposure = 0.985f, StrobeExposure = 0.99f;
        private const float StrobeHz = 0.83f, StrobeOnSec = 0.09f, StrobeRange = 60f;      // MS-2000 class: about 50 flashes a minute
        // 12-19 (user: "maybe have tiny leds, or hanging tactical glowstick from hip ... color of the team"): two 1 cm marker LEDs on
        // the plate carrier's shoulder straps and a 4 in chemlight on a short cord at the left hip, swinging with the body. Enemies
        // carry them too (that is what the marks are for) but at 0.7 of the brightness, so they do not give a long-range aim point.
        private const float LedNits = 500f, ChemNits = 500f, EnemyLight = 0.7f;
        private const float ChemCord = 0.07f, ChemLen = 0.10f, ChemDia = 0.013f;

        private readonly List<Renderer> _band = new List<Renderer>(), _stripe = new List<Renderer>(), _patch = new List<Renderer>();
        private readonly List<Renderer> _headParts = new List<Renderer>();   // hidden when this soldier's own eye camera is in use
        private readonly List<Renderer> _led = new List<Renderer>(), _chem = new List<Renderer>(), _cord = new List<Renderer>();
        private Transform _pivot;                                   // the chemlight's cord hangs from here; turned each frame
        private Vector2 _th, _thV;                                  // pendulum tilt (x, z as offset over length) and its rate
        private Vector3 _pPrev, _vPrev, _aF;
        private float _acc;
        private bool _pInit, _friendly = true;
        private Renderer _strobe;
        private SoldierController _soldier;
        private Combatant _combatant;
        private TeamId _team = (TeamId)(-1);
        private float _phase;
        private bool _built, _headHidden, _strobeOn;
        private float _armR;
        private List<(Vector3 p, Transform bone)> _body;   // while building: the drawn body's vertices and their bones
        private readonly List<Vector3> _normals = new List<Vector3>();   // the same vertices' normals, in the same order
        private readonly List<(SkinnedMeshRenderer smr, int v)> _src = new();   // and where each comes from (no renderer: rigid gear)
        private readonly List<Mesh> _owned = new();   // the skinned marks' own meshes
        private int _layer = -1;   // the body mesh's layer: bones sit on Hitbox (9), which no camera draws
        private readonly Dictionary<Transform, Transform> _drawn = new();   // animated bone -> the drawn rig's bone of the same part

        private static Material s_source;
        private static readonly Dictionary<(TeamId, Kind, bool), Material> s_mats = new Dictionary<(TeamId, Kind, bool), Material>();
        private static readonly Dictionary<Mesh, float[]> s_sizes = new Dictionary<Mesh, float[]>();
        private static Mesh s_cylinder, s_cube, s_sphere;
        private static int s_logged;

        /// <summary>The Lit material the marks copy (a robot body material: valid keywords in the player build).</summary>
        public static void SetSource(Material m) { if (s_source == null && m != null) s_source = m; }

        private void Awake()
        {
            _soldier = GetComponent<SoldierController>();
            _combatant = GetComponent<Combatant>();
            _phase = Mathf.Repeat((GetEntityId().GetHashCode() & 0xffff) * 0.618034f, 1f) / StrobeHz;   // cosmetic: peers may differ
        }

        /// <summary>Colours every mark for this soldier's team as the viewer sees it (TeamUtil.ColorTeam).</summary>
        public void Apply(TeamId team)
        {
            if (!Enabled || s_source == null) return;
            if (!_built) Build();
            var local = Combatant.FindLocalPlayer();
            bool friendly = local == null || _combatant == null || local == _combatant || !TeamUtil.AreHostile(local, _combatant);
            if (!_built || (team == _team && friendly == _friendly)) return;
            _team = team;
            _friendly = friendly;
            foreach (var r in _band) if (r != null) r.sharedMaterial = Mat(team, Kind.Band);
            foreach (var r in _stripe) if (r != null) r.sharedMaterial = Mat(team, Kind.Stripe);
            foreach (var r in _patch) if (r != null) r.sharedMaterial = Mat(team, Kind.Patch);
            foreach (var r in _led) if (r != null) r.sharedMaterial = Mat(team, Kind.Led, friendly);
            foreach (var r in _chem) if (r != null) r.sharedMaterial = Mat(team, Kind.Chem, friendly);
            foreach (var r in _cord) if (r != null) r.sharedMaterial = Mat(team, Kind.Cord);
            _strobeOn = false;
            if (_strobe != null) _strobe.sharedMaterial = Mat(team, Kind.StrobeOff);
        }

        /// <summary>Per frame from SoldierVisuals: the strobe blinks while <paramref name="friendlyInView"/> (alive teammate of the local
        /// player within range), and the head parts hide while this soldier's own eye camera is used.</summary>
        public void Tick(bool friendlyInView, float distance)
        {
            if (!_built) return;
            bool hide = _soldier != null && _soldier.IsHeadHidden;
            if (hide != _headHidden)
            {
                _headHidden = hide;
                foreach (var r in _headParts) if (r != null) r.enabled = !hide;
            }
            SwingChemlight(Time.deltaTime, distance);
            if (_strobe == null) return;
            bool on = friendlyInView && !hide && distance <= StrobeRange
                      && Mathf.Repeat(Time.time + _phase, 1f / StrobeHz) < StrobeOnSec;
            if (on == _strobeOn) return;
            _strobeOn = on;
            _strobe.sharedMaterial = Mat(_team, on ? Kind.Strobe : Kind.StrobeOff);
        }

        // ------------------------------------------------------------------ build

        private void Build()
        {
            _built = true;      // once, even when a bone is missing
            var anim = GetComponentInParent<Animator>();
            if (anim == null) anim = GetComponentInChildren<Animator>();
            if (anim == null) return;
            // the soldier is drawn by a second, retargeted rig (mixamorig:*, 1.05 scale) over the hidden animated one, and the two are not
            // lined up when the marks are built: every mark is placed and parented on the drawn rig's bone of the same body part
            _drawn.Clear();
            foreach (var t in anim.GetComponentsInChildren<Transform>(true))
            {
                int colon = t.name.IndexOf(':');
                if (colon >= 0 && s_mixamo.TryGetValue(t.name.Substring(colon + 1), out var hb) && LR2Bones.Get(anim, hb) is Transform animated && !_drawn.ContainsKey(animated))
                    _drawn[animated] = t;
            }
            Transform B(HumanBodyBones b) { var t = LR2Bones.Get(anim, b); return t != null && _drawn.TryGetValue(t, out var d) && d != null ? d : t; }
            var head = B(HumanBodyBones.Head);
            var chest = B(HumanBodyBones.UpperChest) ?? B(HumanBodyBones.Chest) ?? B(HumanBodyBones.Spine);
            if (head == null || chest == null) return;
            // a copied soldier (menu, killcam) carries the marks of the original: they go, this soldier builds its own
            foreach (var t in anim.GetComponentsInChildren<Transform>(true))
                if (t != null && t.name.StartsWith("Mark ", System.StringComparison.Ordinal)) Destroy(t.gameObject);

            // 12-19 (user: "the blue shoulder bands look odd"): every mark is sized from the vertices its own bone carries. Sized
            // from all vertices near it, the band took in the chest beside the hanging arm (radius 0.119 m, a 26 cm blue disc) and the
            // chest and helmet patches took in the arms and the gun hands (0.35 m out).
            foreach (var smr in anim.GetComponentsInChildren<SkinnedMeshRenderer>(true))
                if (smr != null && !IsMark(smr) && smr.GetComponentInParent<LR2.Weapons.LR2Item>(true) == null && (_layer < 0 || Drawn(smr))) { _layer = smr.gameObject.layer; if (Drawn(smr)) break; }
            var body = BodyPoints(anim);
            _body = body;
            Vector3 fwd = Flat(transform.forward), up = Vector3.up, right = Vector3.Cross(up, fwd);
            var lArm = B(HumanBodyBones.LeftUpperArm); var rArm = B(HumanBodyBones.RightUpperArm);
            var neck = B(HumanBodyBones.Neck) ?? head;
            var spine = B(HumanBodyBones.Spine) ?? chest;
            // the torso and the hips face their own way: in the aim pose the shoulders turn about 40 degrees off the feet and the
            // chest leans forward about 30, so the torso's frame is up the spine, across the shoulders, and out of the chest (a plate
            // stood upright on a leaning back touched it at one edge and stood off 8 cm at the other: the 12-19 flag on the back)
            Vector3 Facing(Transform l, Transform r, Vector3 along)
            {
                if (l == null || r == null) return Flat(fwd);
                Vector3 across = Vector3.ProjectOnPlane(r.position - l.position, along);
                if (across.sqrMagnitude < 1e-4f) return fwd;
                Vector3 f = Vector3.Cross(across, along).normalized;
                return Vector3.Dot(f, fwd) >= 0f ? f : -f;
            }
            Vector3 spineUp = neck.position - spine.position;
            spineUp = spineUp.sqrMagnitude > 1e-4f && Vector3.Dot(spineUp.normalized, up) > 0.3f ? spineUp.normalized : up;
            Vector3 torsoFwd = Facing(lArm, rArm, spineUp), torsoRight = Vector3.Cross(spineUp, torsoFwd);
            // 12-19 (q121): the shoulder line is no torso frame in the aim pose: the collarbones carry the shoulders about 40 degrees
            // round, the back patch's guess fell on the vest's corner and the patch stood there edge-on. The drawn mesh's bind pose
            // knows the way: there the arms lie straight across and the spine straight up, so forward is known in each bone's own
            // space, and the bone carries it to whatever pose the soldier is in.
            SkinnedMeshRenderer bodySmr = null;
            foreach (var smr in anim.GetComponentsInChildren<SkinnedMeshRenderer>(true))
                if (smr != null && !IsMark(smr) && smr.sharedMesh != null && System.Array.IndexOf(smr.bones, chest) >= 0 && (bodySmr == null || Drawn(smr)))
                {
                    bodySmr = smr;   // a drawn one first; the player's own body may be hidden for the eye camera when the marks are built
                    if (Drawn(smr)) break;
                }
            var bindBones = bodySmr != null ? bodySmr.bones : null;
            var bindPoses = bodySmr != null ? bodySmr.sharedMesh.bindposes : null;
            int BindIndex(Transform t) { int i = t == null || bindBones == null ? -1 : System.Array.IndexOf(bindBones, t); return i >= 0 && i < bindPoses.Length ? i : -1; }
            bool BindPos(Transform t, out Vector3 p) { int i = BindIndex(t); p = i >= 0 ? (Vector3)bindPoses[i].inverse.GetColumn(3) : default; return i >= 0; }
            // a direction of the bind pose's mesh space as <paramref name="bone"/> carries it now (zero when the bone is not skinned)
            Vector3 Carried(Transform bone, Vector3 bindDir)
            {
                int i = BindIndex(bone);
                if (i < 0) return Vector3.zero;
                Vector3 w = (bone.localToWorldMatrix * bindPoses[i]).MultiplyVector(bindDir);
                return w.sqrMagnitude > 1e-10f ? w.normalized : Vector3.zero;
            }
            Vector3 bindUp = Vector3.zero, bindFwd = Vector3.zero;
            if (BindPos(lArm, out var bl) && BindPos(rArm, out var br) && BindPos(spine, out var bs) && BindPos(neck, out var bn))
            {
                bindUp = (bn - bs).normalized;
                bindFwd = Vector3.Cross(Vector3.ProjectOnPlane(br - bl, bindUp), bindUp).normalized;
                Vector3 f = Carried(chest, bindFwd) + Carried(B(HumanBodyBones.Chest) ?? chest, bindFwd);   // the upper and the lower chest
                f = Vector3.ProjectOnPlane(f, spineUp);
                if (f.sqrMagnitude > 1e-6f)
                {
                    f.Normalize();
                    if (Vector3.Dot(f, fwd) < 0f) { f = -f; bindFwd = -bindFwd; }
                    if (s_logged < 2) Debug.Log(System.FormattableString.Invariant($"[LR2] Marks: chest faces {Vector3.SignedAngle(fwd, f, up):0} deg off the feet by the bind pose (shoulder line {Vector3.SignedAngle(fwd, torsoFwd, up):0})"));
                    torsoFwd = f; torsoRight = Vector3.Cross(spineUp, torsoFwd);
                }
            }
            Vector3 hipFwd = Facing(B(HumanBodyBones.LeftUpperLeg), B(HumanBodyBones.RightUpperLeg), up), hipRight = Vector3.Cross(up, hipFwd);

            // team patches: a flat velcro patch on the outside of each upper arm, sized from the arm's own vertices (no ring)
            foreach (var (upper, lower, side) in new[] { (HumanBodyBones.LeftUpperArm, HumanBodyBones.LeftLowerArm, -1f),
                                                         (HumanBodyBones.RightUpperArm, HumanBodyBones.RightLowerArm, 1f) })
            {
                var a = B(upper); var e = B(lower);
                if (a == null || e == null) continue;
                Vector3 axis = e.position - a.position;
                float len = axis.magnitude;
                if (len < 0.08f) continue;
                axis /= len;
                Vector3 c = a.position + axis * (len * 0.42f);
                var armPts = Of(body, bone => bone == a || (bone.IsChildOf(a) && !bone.IsChildOf(e)));
                float r = Radius(armPts, c, axis, 0.045f, 0.085f);
                _armR = r;
                Vector3 n = Vector3.ProjectOnPlane(torsoRight * side, axis);
                n = n.sqrMagnitude > 1e-4f ? n.normalized : torsoRight * side;
                // the outside of the upper arm by the bind pose (the face that looks up off an arm held straight out), carried by the
                // arm bone: in the aim pose the arms are raised and turned, and the torso's side put the patch on the arm's front
                if (bindUp != Vector3.zero && BindPos(a, out var ba) && BindPos(e, out var be))
                {
                    Vector3 outside = Carried(a, Vector3.ProjectOnPlane(bindUp, (be - ba).normalized));
                    outside = Vector3.ProjectOnPlane(outside, axis);
                    if (outside.sqrMagnitude > 1e-4f) n = outside.normalized;
                }
                // on the outermost cloth there (the sleeve is baggier than the arm's typical radius)
                // (a box of 7 x 9 cm: the sleeve's vertices are 3-4 cm apart, a smaller one often held none and fell back to the radius)
                float sleeve = Mathf.Min(Surface(armPts, c, n, axis, 0.035f, 0.045f, r * 0.8f), 0.12f);
                Vector3 at = c + n * (sleeve + 0.003f);
                if (Seat(at, n, 0.003f, 0.05f, out var sat, out var sn)) { at = sat; n = sn; }
                var armPatch = Part("Mark ArmPatch", s_cube ??= MeshOf(PrimitiveType.Cube), a, at,
                                    Quaternion.LookRotation(Vector3.ProjectOnPlane(axis, n).sqrMagnitude > 1e-4f ? Vector3.ProjectOnPlane(axis, n) : axis, n),
                                    new Vector3(0.05f, 0.004f, 0.035f));
                _band.Add(armPatch); _headParts.Add(armPatch);
            }

            // chest and back ID patches a little below the chest bone, on the surface of the mesh, upright along the spine
            Vector3 chestMid = chest.position - spineUp * 0.04f;
            var torso = Of(body, bone => bone.IsChildOf(spine) && !bone.IsChildOf(neck)
                                         && (lArm == null || !bone.IsChildOf(lArm)) && (rArm == null || !bone.IsChildOf(rArm)));
            // centred on the torso as drawn, not on the chest bone: the retargeted rig's bone sits off the mesh's middle, and the back
            // patch came out on the upper corner of the back plate (12-19, q117)
            {
                Vector3 sum = Vector3.zero; int cnt = 0;
                foreach (var tp in torso) if (Mathf.Abs(Vector3.Dot(tp - chestMid, spineUp)) < 0.05f) { sum += tp; cnt++; }
                // side to side only: the pouches on the front pull the mean forward (centred in depth too, the back patch stood 9 cm off)
                if (cnt >= 20) chestMid += torsoRight * Vector3.Dot(sum / cnt - chestMid, torsoRight);
            }
            float front = Mathf.Min(Surface(torso, chestMid + spineUp * 0.03f, torsoFwd, torsoRight, 0.035f, 0.035f, 0.06f), 0.22f);
            float back = Mathf.Min(Surface(torso, chestMid + spineUp * 0.02f, -torsoFwd, torsoRight, 0.04f, 0.04f, 0.08f), 0.22f);
            // each patch then sits on the surface right under it, turned to that surface's own normal (12-19)
            Quaternion OnSurface(Vector3 guess, Vector3 normal, float lift, float reach, out Vector3 at)
            {
                at = guess;
                Vector3 n0 = normal;
                if (Plate(guess, normal, lift, reach + 0.04f, out var pat, out var pn, out int pc)) { at = pat; normal = pn; }
                else if (Seat(guess, normal, lift, reach, out var sat, out var sn)) { at = sat; normal = sn; }
                if (s_logged < 1) Debug.Log(System.FormattableString.Invariant($"[LR2] Marks: plate for a patch {Vector3.Angle(n0, normal):0} deg off the torso's way, {pc} vertices, moved {(at - guess).magnitude * 100f:0.0} cm"));
                Vector3 upOn = Vector3.ProjectOnPlane(spineUp, normal);
                return Quaternion.LookRotation(normal, upOn.sqrMagnitude > 1e-4f ? upOn : spineUp);
            }
            // 12-19 (q124): each vest patch is centred on the plate under it and no wider than that plate: the back patch (24 cm,
            // the plate's own width) sat 15 cm toward the left side and hung past the vest's edge
            void Fit(ref Vector3 at, Quaternion rot, ref Vector3 size, string what)
            {
                Vector3 across = rot * Vector3.right, upOn = rot * Vector3.up, n = rot * Vector3.forward;
                float lo = float.MaxValue, hi = float.MinValue; int cnt = 0;
                for (int i = 0; i < _body.Count && i < _normals.Count; i++)
                {
                    var (p, b) = _body[i];
                    if (b == null || Vector3.Dot(_normals[i], n) < 0.906f || !b.IsChildOf(spine) || b.IsChildOf(neck)
                        || (lArm != null && b.IsChildOf(lArm)) || (rArm != null && b.IsChildOf(rArm))) continue;
                    Vector3 d = p - at;
                    if (Mathf.Abs(Vector3.Dot(d, upOn)) > size.y * 0.5f || Mathf.Abs(Vector3.Dot(d, n)) > 0.04f || Mathf.Abs(Vector3.Dot(d, across)) > 0.22f) continue;
                    float x = Vector3.Dot(d, across);
                    lo = Mathf.Min(lo, x); hi = Mathf.Max(hi, x); cnt++;
                }
                if (cnt < 8 || hi - lo < 0.04f) return;
                float w = Mathf.Clamp(hi - lo - 0.02f, 0.05f, size.x);
                at += across * ((lo + hi) * 0.5f);
                if (s_logged < 1) Debug.Log(System.FormattableString.Invariant($"[LR2] Marks: {what} plate {lo * 100f:0}..{hi * 100f:0} cm across, patch {w * 100f:0} cm wide, moved {(lo + hi) * 50f:0.0} cm"));
                size.y *= w / size.x;   // the same shape
                size.x = w;
            }
            var rotF = OnSurface(chestMid + torsoFwd * front + spineUp * 0.03f, torsoFwd, 0.005f, 0.07f, out var atF);
            var sizeF = new Vector3(0.13f, 0.085f, 0.008f);
            Fit(ref atF, rotF, ref sizeF, "chest");
            var chestPatch = SkinnedPart("Mark Patch", s_cube ??= MeshOf(PrimitiveType.Cube), chest, atF, rotF, sizeF);
            _patch.Add(chestPatch); _headParts.Add(chestPatch);
            // 12-19 (user: "The red on the back looks aweful"): no colour block and no stripe on the back. A team chemlight is zip-tied
            // upright to the back plate's webbing, above the middle and off toward the left shoulder, the way units mark their men
            // for the man behind; skinned like the plate, so it stays on it when the chest twists
            var rotB = OnSurface(chestMid - torsoFwd * back + spineUp * 0.02f, -torsoFwd, 0.005f, 0.09f, out var atB);
            var sizeB = new Vector3(0.12f, 0.12f, 0.008f);
            Fit(ref atB, rotB, ref sizeB, "back");   // the plate's middle
            {
                Vector3 acrossB = rotB * Vector3.right, upB = rotB * Vector3.up, nB = rotB * Vector3.forward;   // across: toward the left
                Vector3 stickAt = atB + acrossB * (sizeB.x * 0.3f) + upB * 0.035f;
                Vector3 stickN = nB;
                if (Plate(stickAt, nB, ChemDia * 0.5f + 0.002f, 0.06f, out var sat, out var sn, out _)) { stickAt = sat; stickN = sn; }
                else stickAt += nB * (ChemDia * 0.5f + 0.002f);
                Vector3 along = Vector3.ProjectOnPlane(upB, stickN);
                var stickRot = Quaternion.LookRotation(stickN, along.sqrMagnitude > 1e-4f ? along : upB);   // the cylinder's length is its y
                var backStick = SkinnedPart("Mark Chemlight", s_cylinder ??= MeshOf(PrimitiveType.Cylinder), chest, stickAt, stickRot,
                                            new Vector3(ChemDia, ChemLen * 0.5f, ChemDia));
                _chem.Add(backStick);
            }

            // the chemlight: a cord from the left hip with the stick at its end; the pivot turns, so the pair swings as one
            var hips = B(HumanBodyBones.Hips);
            if (hips != null)
            {
                // tied to the front-left of the belt, clear of the knife sheath on the side of the left thigh
                var hipPts = Of(body, bone => bone == hips || (bone.IsChildOf(hips) && !bone.IsChildOf(spine)));
                Vector3 hc = hips.position + up * 0.02f - hipRight * 0.09f;
                Vector3 outDir = (hipFwd * 0.85f - hipRight * 0.5f).normalized;
                float out_ = Mathf.Clamp(Surface(hipPts, hc, outDir, Vector3.Cross(up, outDir), 0.03f, 0.04f, 0.14f), 0.06f, 0.24f);
                Vector3 pp = hc + outDir * (out_ + 0.008f);
                _pivot = new GameObject("Mark ChemPivot").transform;
                _pivot.SetPositionAndRotation(pp, Quaternion.identity);
                _pivot.SetParent(_drawn.TryGetValue(hips, out var dh) && dh != null ? dh : hips, true);
                var cylinder = s_cylinder ??= MeshOf(PrimitiveType.Cylinder);   // height 2: the y size is half the length
                var cord = Part("Mark Cord", cylinder, hips, pp + Vector3.down * (ChemCord * 0.5f), Quaternion.identity, new Vector3(0.003f, ChemCord * 0.5f, 0.003f));
                var stick = Part("Mark Chemlight", cylinder, hips, pp + Vector3.down * (ChemCord + ChemLen * 0.5f), Quaternion.identity, new Vector3(ChemDia, ChemLen * 0.5f, ChemDia));
                cord.transform.SetParent(_pivot, true);
                stick.transform.SetParent(_pivot, true);
                _cord.Add(cord); _chem.Add(stick);
                _headParts.Add(cord); _headParts.Add(stick);
                _pInit = false;
            }

            // helmet top patch and the strobe behind it, on the highest point of the head. The helmet and the face are a second mesh
            // on a rig of its own (mixamorig:Head, 0.29 m tall above the body's Head bone): its head bone carries them, not the body's
            Transform headAlt = null;
            foreach (var t in anim.GetComponentsInChildren<Transform>(true))
                if (t != head && t.name.EndsWith(":Head", System.StringComparison.Ordinal)) { headAlt = t; break; }
            var headPts = Of(body, bone => bone.IsChildOf(head) || (headAlt != null && bone.IsChildOf(headAlt)));
            Transform helmetBone = headAlt != null ? headAlt : head;
            // the helmet's crown and the back of it, found on the mesh (the head leans in the aim pose the marks are built in)
            Vector3 headTop = head.position + up * 0.12f, strobeAt = headTop - fwd * 0.075f;
            headTop = Extreme(headPts, _ => true, up, headTop);
            strobeAt = Extreme(headPts, hp => { Vector3 v = hp - headTop; float f = Vector3.Dot(v, fwd); return f < -0.06f && f > -0.10f && Mathf.Abs(Vector3.Dot(v, right)) < 0.03f; }, up, strobeAt);
            float top = Vector3.Dot(headTop - head.position, up);
            var helmet = Part("Mark Patch", s_cube, helmetBone, headTop + up * 0.002f - fwd * 0.01f, Quaternion.LookRotation(fwd, up) * Quaternion.Euler(90f, 0f, 0f), new Vector3(0.075f, 0.055f, 0.006f));
            _patch.Add(helmet); _headParts.Add(helmet);
            // marker LEDs on the helmet rails, one each side above the ear: the arms and the gun hide the chest when aiming
            // the outermost helmet vertex each side, in a band above the ears (found on the mesh itself: the head leans in the aim pose)
            Vector3 hc0 = Vector3.zero;   // no head mesh drawn (the player's own body in first person): around the head bone
            foreach (var hp in headPts) hc0 += hp;
            hc0 = headPts.Count > 0 ? hc0 / headPts.Count : head.position + up * 0.06f;
            foreach (float sd in new[] { -1f, 1f })
            {
                Vector3 edge = Extreme(headPts, hp => { Vector3 v = hp - hc0; float h = Vector3.Dot(v, up), f = Vector3.Dot(v, fwd); return h > 0.02f && h < 0.07f && f < 0.02f && f > -0.06f; },
                                       right * sd, hc0 + right * (sd * 0.09f));
                if (s_logged < 2) Debug.Log($"[LR2] Marks: helmet side {sd:+0;-0} {Vector3.Dot(edge - hc0, right * sd):0.000}, crown {Vector3.Dot(headTop - head.position, up):0.000} from {headPts.Count} head points");
                var led = Part("Mark LED", s_sphere ??= MeshOf(PrimitiveType.Sphere), helmetBone, edge + right * (sd * 0.005f), Quaternion.identity, Vector3.one * 0.013f);
                _led.Add(led); _headParts.Add(led);
            }
            if (s_logged++ < 2)
            {
                string leds = "";
                foreach (var l in _led) if (l != null) leds += $" {transform.InverseTransformPoint(l.transform.position)}";
                string chem = _chem.Count > 0 && _chem[0] != null ? $"{transform.InverseTransformPoint(_chem[0].bounds.center)} size {_chem[0].bounds.size}" : "none";
                Debug.Log($"[LR2] Marks: {name} {body.Count} body points, arm radius {_armR:0.000}, chest front {front:0.000}, back {back:0.000}, head top {top:0.000}, bone scale {chest.lossyScale.x:0.00}; LEDs (soldier space: right, up, forward){leds}; chemlight {chem}");
            }
            _strobe = Part("Mark Strobe", s_sphere ??= MeshOf(PrimitiveType.Sphere), helmetBone, strobeAt + up * 0.004f, Quaternion.identity, Vector3.one * 0.03f);
            _headParts.Add(_strobe);
            _body = null;
            // the vertex lists are for building only (about half a megabyte a soldier held for life; review 12-19)
            _normals.Clear(); _normals.TrimExcess();
            _src.Clear(); _src.TrimExcess();
        }

        /// <summary>QA (pair shots): each mark's distance from the nearest vertex of the body as drawn right now, in cm. A flat patch
        /// or an LED more than about 2 cm off floats; the chemlight hangs, so a few cm is right for it.</summary>
        public string GapReport()
        {
            if (!_built) return "not built";
            var anim = GetComponentInParent<Animator>();
            if (anim == null) anim = GetComponentInChildren<Animator>();
            if (anim == null) return "no animator";
            var pts = BodyPoints(anim);
            var sb = new System.Text.StringBuilder();
            // a mark's middle and the way its face looks now: a skinned mark is baked (its bounds are the whole body's)
            var bake = new Mesh();
            void Geom(Renderer r, out Vector3 c, out Vector3 face)
            {
                c = r.bounds.center;
                face = r.name == "Mark ArmPatch" ? r.transform.up : r.transform.forward;
                if (r is not SkinnedMeshRenderer sk) return;
                sk.BakeMesh(bake, false);
                var mt = Matrix4x4.TRS(sk.transform.position, sk.transform.rotation, Vector3.one);
                var bv = bake.vertices; var bn = bake.normals; var cn = s_cube.normals;
                Vector3 sum = Vector3.zero, f = Vector3.zero;
                for (int i = 0; i < bv.Length; i++)
                {
                    sum += mt.MultiplyPoint3x4(bv[i]);
                    if (i < cn.Length && i < bn.Length && cn[i].z > 0.9f) f += mt.MultiplyVector(bn[i]);   // the box's front face
                }
                if (bv.Length > 0) c = sum / bv.Length;
                if (f.sqrMagnitude > 1e-8f) face = f.normalized;
            }
            void Add(Renderer r)
            {
                if (r == null) return;
                Geom(r, out var c, out _);
                float best = float.MaxValue;
                foreach (var (p, _) in pts) { float d = (p - c).sqrMagnitude; if (d < best) best = d; }
                sb.Append(System.FormattableString.Invariant($" {r.name.Substring(5)} {Mathf.Sqrt(best) * 100f:0.0}"));
            }
            foreach (var list in new[] { _band, _patch, _stripe, _led, _chem }) foreach (var r in list) Add(r);
            Add(_strobe);
            // flat marks: the angle between the mark's face and the surface under it now (the 30 nearest vertices' normals), and the bone
            // it rides, as built and now (12-19: the back patch was placed on the vest and later stood edge-on at its side)
            var near = new List<(float d, int i)>(64);
            foreach (var list in new[] { _band, _patch, _stripe })
                foreach (var r in list)
                {
                    if (r == null) continue;
                    Geom(r, out var c, out var face);
                    near.Clear();
                    for (int i = 0; i < pts.Count; i++) near.Add(((pts[i].p - c).sqrMagnitude, i));
                    near.Sort((x, y) => x.d.CompareTo(y.d));
                    Vector3 sn = Vector3.zero;
                    for (int k = 0; k < Mathf.Min(30, near.Count); k++) if (near[k].i < _normals.Count) sn += _normals[near[k].i];
                    float ang = sn.sqrMagnitude > 1e-6f ? Vector3.Angle(face, sn) : -1f;
                    _body = pts;
                    float plate = Plate(c, face, 0f, 0.10f, out _, out var pn, out _) ? Vector3.Angle(face, pn) : -1f;
                    _body = null;
                    var bone = r.transform.parent;
                    sb.Append(System.FormattableString.Invariant($" | {r.name.Substring(5)}{(r is SkinnedMeshRenderer ? " (skinned)" : "")} on {(bone != null ? bone.name : "none")} (bone of the nearest vertex now {(near.Count > 0 ? (pts[near[0].i].bone != null ? pts[near[0].i].bone.name : "none") : "-")}), face to surface {ang:0} deg, to the plate {plate:0} deg, face to feet {Vector3.Angle(face, transform.forward):0} deg"));
                }
            Destroy(bake);
            return sb.ToString();
        }

        /// <summary>The chemlight hangs from its cord as a damped pendulum (about 1.4 Hz, damping ratio 0.3), pushed by the hip's own
        /// sideways acceleration, so it swings when the soldier starts, stops, turns or falls. Fixed 120 Hz steps: the same at 30 and
        /// 240 fps. A jump of the hip (respawn, teleport) or a long frame starts it hanging still.</summary>
        private void SwingChemlight(float dt, float distance)
        {
            if (_pivot == null || distance > 80f) return;
            Vector3 p = _pivot.position;
            if (!_pInit || dt <= 0f || dt > 0.1f || (p - _pPrev).sqrMagnitude > 0.5625f)
            {
                _th = _thV = Vector2.zero; _vPrev = _aF = Vector3.zero; _acc = 0f; _pPrev = p; _pInit = true;
                _pivot.rotation = Quaternion.identity;
                return;
            }
            Vector3 v = (p - _pPrev) / dt;
            Vector3 a = (v - _vPrev) / dt;
            a.y = 0f;
            a = Vector3.ClampMagnitude(a, 25f);
            _aF = Vector3.Lerp(_aF, a, 1f - Mathf.Exp(-dt * 30f));
            _pPrev = p; _vPrev = v;
            const float L = ChemCord + ChemLen * 0.5f, C = 5.4f, H = 1f / 120f, MaxTilt = 1.43f;   // 55 deg at most
            float G = LR2.Core.LR2World.Gravity;
            _acc = Mathf.Min(_acc + dt, 12f * H);
            var ah = new Vector2(_aF.x, _aF.z);
            while (_acc >= H)
            {
                _acc -= H;
                Vector2 acc = -(G / L) * _th - C * _thV - ah / L;
                _thV += acc * H;
                _th += _thV * H;
                float m = _th.magnitude;
                if (m > MaxTilt)
                {
                    Vector2 d = _th / m;
                    _th = d * MaxTilt;
                    float outward = Vector2.Dot(_thV, d);
                    if (outward > 0f) _thV -= d * outward;
                }
            }
            _pivot.rotation = Quaternion.FromToRotation(Vector3.down, new Vector3(_th.x, -1f, _th.y).normalized);
        }

        /// <summary>The drawn surface near <paramref name="guess"/>: the vertices within <paramref name="reach"/> that face about the way
        /// of <paramref name="normal"/> give the surface's own normal (their mean), and the outermost of them along it the height; the
        /// mark goes <paramref name="lift"/> above that. False when too few vertices are there (the guess is kept).</summary>
        /// <summary>The flat plate of the drawn mesh near <paramref name="guess"/> that faces most nearly the way of
        /// <paramref name="normal"/>: its normal is found by mean shift over the vertex normals (each step the mean of the normals
        /// within 25 degrees of the last), so a corner where the back plate meets the side panel picks the plate and not a mix of
        /// the two. The mark goes over the middle of that plate's vertices near the guess, <paramref name="lift"/> above the outermost.
        /// 12-19 (q123): the mean of every normal within 70 degrees put the back patch 19 to 39 degrees off the plate.</summary>
        private bool Plate(Vector3 guess, Vector3 normal, float lift, float reach, out Vector3 at, out Vector3 n, out int count)
        {
            at = guess; n = normal; count = 0;
            if (_body == null || _normals.Count != _body.Count) return false;
            const float Cone = 0.906f;   // cos 25 deg
            float r2 = reach * reach;
            Vector3 dir = normal.normalized;
            for (int step = 0; step < 8; step++)
            {
                Vector3 sum = Vector3.zero; int cnt = 0;
                for (int i = 0; i < _body.Count; i++)
                {
                    if ((_body[i].p - guess).sqrMagnitude > r2) continue;
                    Vector3 nv = _normals[i];
                    if (Vector3.Dot(nv, dir) < Cone) continue;
                    sum += nv; cnt++;
                }
                if (cnt < 8 || sum.sqrMagnitude < 1e-6f) return false;
                Vector3 next = sum.normalized;
                bool still = Vector3.Dot(next, dir) > 0.9999f;
                dir = next;
                if (still) break;
            }
            if (Vector3.Dot(dir, normal) < 0.5f) return false;   // wandered off to another face
            Vector3 sumP = Vector3.zero; int c = 0;
            for (int i = 0; i < _body.Count; i++)
            {
                if ((_body[i].p - guess).sqrMagnitude > r2 || Vector3.Dot(_normals[i], dir) < Cone) continue;
                sumP += _body[i].p; c++;
            }
            if (c < 8) return false;
            Vector3 mid = sumP / c;
            float top = float.MinValue;
            for (int i = 0; i < _body.Count; i++)
            {
                if ((_body[i].p - guess).sqrMagnitude > r2 || Vector3.Dot(_normals[i], dir) < Cone) continue;
                top = Mathf.Max(top, Vector3.Dot(_body[i].p - mid, dir));
            }
            Vector3 side = guess - mid; side -= dir * Vector3.Dot(side, dir);
            at = mid + side * 0.3f + dir * (top + lift);
            n = dir; count = c;
            return true;
        }

        private bool Seat(Vector3 guess, Vector3 normal, float lift, float reach, out Vector3 at, out Vector3 n)
        {
            at = guess; n = normal;
            if (_body == null || _normals.Count != _body.Count) return false;
            Vector3 sumN = Vector3.zero, sumP = Vector3.zero; int cnt = 0;
            float r2 = reach * reach;
            for (int i = 0; i < _body.Count; i++)
            {
                Vector3 p = _body[i].p;
                if ((p - guess).sqrMagnitude > r2 || Vector3.Dot(_normals[i], normal) < 0.35f) continue;
                sumN += _normals[i]; sumP += p; cnt++;
            }
            if (cnt < 4 || sumN.sqrMagnitude < 1e-6f) return false;
            Vector3 nn = sumN.normalized, mean = sumP / cnt;
            float top = float.MinValue;
            for (int i = 0; i < _body.Count; i++)
            {
                Vector3 p = _body[i].p;
                if ((p - guess).sqrMagnitude > r2 || Vector3.Dot(_normals[i], normal) < 0.35f) continue;
                top = Mathf.Max(top, Vector3.Dot(p - mean, nn));
            }
            // the mark's middle over the middle of that patch of surface, not over the guess (which may sit beside the body's middle)
            Vector3 side = guess - mean; side -= nn * Vector3.Dot(side, nn);
            at = mean + side * 0.5f + nn * (top + lift);
            n = nn;
            return true;
        }

        private static bool IsMark(Component c) => c.name.StartsWith("Mark ", System.StringComparison.Ordinal);

        private void OnDestroy()
        {
            foreach (var m in _owned) if (m != null) Destroy(m);
            _owned.Clear();
        }

        /// <summary>A flat mark on the vest, skinned like the vest under it: each corner takes the bone weights of the drawn vertex
        /// nearest it, so the mark bends and turns with the plate. 12-19 (q122): in the aim pose the upper chest twists against the
        /// lower one and the plate follows a blend of the two; a rigid patch on one bone stood 19 degrees off the back plate, its far
        /// edge 4 cm out. A rigid part when no skinned vertex is near.</summary>
        private Renderer SkinnedPart(string name, Mesh mesh, Transform bone, Vector3 worldPos, Quaternion worldRot, Vector3 worldSize)
        {
            if (_body == null || _src.Count != _body.Count) return Part(name, mesh, bone, worldPos, worldRot, worldSize);
            SkinnedMeshRenderer skin = null;
            float best = 0.10f * 0.10f;
            for (int i = 0; i < _body.Count; i++)
            {
                if (_src[i].smr == null) continue;
                float d = (_body[i].p - worldPos).sqrMagnitude;
                if (d < best) { best = d; skin = _src[i].smr; }
            }
            var bones = skin != null ? skin.bones : null;
            var binds = skin != null ? skin.sharedMesh.bindposes : null;
            var weights = skin != null ? skin.sharedMesh.boneWeights : null;
            if (skin == null || bones == null || binds == null || weights == null || weights.Length == 0 || binds.Length != bones.Length)
                return Part(name, mesh, bone, worldPos, worldRot, worldSize);
            // one weight set for the whole mark, the vertex's under its middle: a weight set per corner sheared the box where a
            // corner overhung the plate and took a far vertex's weights (q123: a hole through the back patch)
            int under = -1; float ud = float.MaxValue;
            for (int i = 0; i < _body.Count; i++)
            {
                if (_src[i].smr != skin) continue;
                float d = (_body[i].p - worldPos).sqrMagnitude;
                if (d < ud) { ud = d; under = _src[i].v; }
            }
            if (under < 0 || under >= weights.Length) return Part(name, mesh, bone, worldPos, worldRot, worldSize);
            var bw = weights[under];
            var sm = new Matrix4x4();
            void AddBone(int bi, float wt) { if (wt <= 0f || bi < 0 || bi >= bones.Length || bones[bi] == null) return; var b = bones[bi].localToWorldMatrix * binds[bi]; for (int e = 0; e < 16; e++) sm[e] += b[e] * wt; }
            AddBone(bw.boneIndex0, bw.weight0); AddBone(bw.boneIndex1, bw.weight1); AddBone(bw.boneIndex2, bw.weight2); AddBone(bw.boneIndex3, bw.weight3);
            if (Mathf.Abs(sm.determinant) < 1e-9f) return Part(name, mesh, bone, worldPos, worldRot, worldSize);
            var inv = sm.inverse;
            var mv = mesh.vertices; var mn = mesh.normals; var mt = mesh.tangents;
            var v = new Vector3[mv.Length]; var n = new Vector3[mv.Length]; var t = new Vector4[mt.Length == mv.Length ? mv.Length : 0];
            var w = new BoneWeight[mv.Length];
            for (int k = 0; k < mv.Length; k++)
            {
                Vector3 p = worldPos + worldRot * Vector3.Scale(mv[k], worldSize);
                // the skinning matrix under the mark now (its bones' weighted sum), undone: the mark's corner in the bind pose
                v[k] = inv.MultiplyPoint3x4(p);
                n[k] = inv.MultiplyVector(worldRot * mn[k]).normalized;
                if (t.Length > 0) { Vector3 tt = inv.MultiplyVector(worldRot * (Vector3)mt[k]).normalized; t[k] = new Vector4(tt.x, tt.y, tt.z, mt[k].w); }
                w[k] = bw;
            }
            var m = new Mesh { name = name };
            m.vertices = v; m.normals = n; if (t.Length > 0) m.tangents = t;
            m.uv = mesh.uv; m.triangles = mesh.triangles;
            m.boneWeights = w; m.bindposes = binds;
            m.RecalculateBounds();
            _owned.Add(m);
            if (bone != null && _drawn.TryGetValue(bone, out var drawnBone) && drawnBone != null) bone = drawnBone;
            var go = new GameObject(name);
            go.layer = _layer >= 0 ? _layer : skin.gameObject.layer;
            go.transform.SetParent(bone != null ? bone : skin.transform, false);   // under the bone as the rigid marks are: copies find them by name
            var r = go.AddComponent<SkinnedMeshRenderer>();
            r.sharedMesh = m;
            r.bones = bones;
            r.rootBone = skin.rootBone;
            r.localBounds = skin.localBounds;
            r.updateWhenOffscreen = false;
            r.quality = SkinQuality.Bone4;
            r.shadowCastingMode = ShadowCastingMode.Off;
            r.receiveShadows = true;
            r.lightProbeUsage = LightProbeUsage.BlendProbes;
            r.skinnedMotionVectors = true;
            return r;
        }

        private Renderer Part(string name, Mesh mesh, Transform bone, Vector3 worldPos, Quaternion worldRot, Vector3 worldSize)
        {
            if (bone != null && _drawn.TryGetValue(bone, out var drawnBone) && drawnBone != null) bone = drawnBone;   // ride the mesh that draws
            // and the bone that carries the mesh right under the mark: the vest's back follows the upper chest bone, which turns
            // against the lower one when the soldier aims, so a patch on the lower one stood off the vest (12-19, 5 cm)
            if (_body != null && name != "Mark Cord" && name != "Mark Chemlight")
            {
                float best = 0.10f * 0.10f; Transform under = null;
                foreach (var (p, b) in _body) { float d = (p - worldPos).sqrMagnitude; if (b != null && d < best) { best = d; under = b; } }
                if (under != null) bone = under;
            }
            var go = new GameObject(name);
            go.layer = _layer >= 0 ? _layer : bone.gameObject.layer;
            var t = go.transform;
            t.SetPositionAndRotation(worldPos, worldRot);
            t.SetParent(bone, true);
            var ls = bone.lossyScale;
            // the size in metres whatever the bone's own scale (sign kept, the robot's bones are mirrored on one side)
            t.localScale = new Vector3(worldSize.x / Mathf.Max(1e-4f, Mathf.Abs(ls.x)), worldSize.y / Mathf.Max(1e-4f, Mathf.Abs(ls.y)),
                                       worldSize.z / Mathf.Max(1e-4f, Mathf.Abs(ls.z)));
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var r = go.AddComponent<MeshRenderer>();
            r.shadowCastingMode = ShadowCastingMode.Off;
            r.receiveShadows = true;
            r.lightProbeUsage = LightProbeUsage.BlendProbes;
            r.motionVectorGenerationMode = MotionVectorGenerationMode.Object;
            return r;
        }

        private static Mesh MeshOf(PrimitiveType type)
        {
            var go = GameObject.CreatePrimitive(type);
            go.SetActive(false);   // never drawn, nothing hits it
            var m = go.GetComponent<MeshFilter>().sharedMesh;
            Object.Destroy(go);
            return m;
        }

        private static Vector3 Flat(Vector3 v) { v.y = 0f; return v.sqrMagnitude > 1e-6f ? v.normalized : Vector3.forward; }

        // ------------------------------------------------------------------ the body's shape around a bone

        /// <summary>World positions of the body's vertices right now, each with the bone that carries most of it (skinned, weapons
        /// left out; null when the mesh has no bone weights).</summary>
        private static string s_rigidNote;
        private static bool Drawn(SkinnedMeshRenderer r) => r.enabled && r.gameObject.activeSelf && !r.forceRenderingOff
                                                           && r.shadowCastingMode != UnityEngine.Rendering.ShadowCastingMode.ShadowsOnly;
        private static readonly Dictionary<string, HumanBodyBones> s_mixamo = new()
        {
            ["Hips"] = HumanBodyBones.Hips, ["Spine"] = HumanBodyBones.Spine, ["Spine1"] = HumanBodyBones.Chest, ["Spine2"] = HumanBodyBones.UpperChest,
            ["Neck"] = HumanBodyBones.Neck, ["Head"] = HumanBodyBones.Head,
            ["LeftShoulder"] = HumanBodyBones.LeftShoulder, ["LeftArm"] = HumanBodyBones.LeftUpperArm, ["LeftForeArm"] = HumanBodyBones.LeftLowerArm, ["LeftHand"] = HumanBodyBones.LeftHand,
            ["RightShoulder"] = HumanBodyBones.RightShoulder, ["RightArm"] = HumanBodyBones.RightUpperArm, ["RightForeArm"] = HumanBodyBones.RightLowerArm, ["RightHand"] = HumanBodyBones.RightHand,
            ["LeftUpLeg"] = HumanBodyBones.LeftUpperLeg, ["LeftLeg"] = HumanBodyBones.LeftLowerLeg, ["LeftFoot"] = HumanBodyBones.LeftFoot,
            ["RightUpLeg"] = HumanBodyBones.RightUpperLeg, ["RightLeg"] = HumanBodyBones.RightLowerLeg, ["RightFoot"] = HumanBodyBones.RightFoot,
        };
        private List<(Vector3 p, Transform bone)> BodyPoints(Animator anim)
        {
            var pts = new List<(Vector3, Transform)>(8192);
            _normals.Clear();
            _src.Clear();
            var baked = new Mesh();
            var verts = new List<Vector3>();
            var norms = new List<Vector3>();
            // the soldier is drawn by a second, retargeted rig (mixamorig:*, 1.05 scale) over the hidden animated one: only meshes that
            // draw count, and each mixamo bone stands for the animated bone of the same body part, so the bone tests below still work
            var smrs = new List<SkinnedMeshRenderer>();
            foreach (var smr in anim.GetComponentsInChildren<SkinnedMeshRenderer>(true))
                if (smr != null && !IsMark(smr) && smr.sharedMesh != null && smr.GetComponentInParent<LR2.Weapons.LR2Item>(true) == null) smrs.Add(smr);
            bool anyDrawn = smrs.Exists(Drawn);
            foreach (var smr in smrs)
            {
                if (anyDrawn && !Drawn(smr)) continue;
                smr.BakeMesh(baked, false);     // without the renderer's own scale, in its space: place by position and rotation only
                baked.GetVertices(verts);
                baked.GetNormals(norms);
                var weights = smr.sharedMesh.boneWeights;   // up to four per vertex, the largest first
                var bones = smr.bones;
                var m = Matrix4x4.TRS(smr.transform.position, smr.transform.rotation, Vector3.one);
                for (int i = 0; i < verts.Count; i++)
                {
                    Transform bone = null;
                    if (i < weights.Length && bones != null)
                    {
                        int bi = weights[i].boneIndex0;
                        if (bi >= 0 && bi < bones.Length) bone = bones[bi];
                    }
                    pts.Add((m.MultiplyPoint3x4(verts[i]), bone));
                    _normals.Add(i < norms.Count ? m.MultiplyVector(norms[i]).normalized : Vector3.zero);
                    _src.Add((smr, i));
                }
                if (s_logged < 1) Debug.Log($"[LR2] Marks: mesh {smr.name} ({verts.Count} vertices, scale {smr.transform.lossyScale.x:0.00}) fitted");
            }
            // rigid gear hung on bones (helmet, goggles, pouches): its own transform stands for the bone
            var mesh = new List<Vector3>();
            foreach (var mf in anim.GetComponentsInChildren<MeshFilter>(true))
            {
                if (mf == null || mf.sharedMesh == null || !mf.sharedMesh.isReadable || mf.name.StartsWith("Mark ", System.StringComparison.Ordinal)
                    || mf.GetComponent<MeshRenderer>() == null || mf.GetComponentInParent<LR2.Weapons.LR2Item>(true) != null) continue;
                mf.sharedMesh.GetVertices(mesh);
                mf.sharedMesh.GetNormals(norms);
                var m = mf.transform.localToWorldMatrix;
                for (int i = 0; i < mesh.Count; i += 2)
                {
                    pts.Add((m.MultiplyPoint3x4(mesh[i]), mf.transform));
                    _normals.Add(i < norms.Count ? m.MultiplyVector(norms[i]).normalized : Vector3.zero);
                    _src.Add((null, i));
                }
                s_rigidNote ??= "";
                if (s_rigidNote.Length < 400) s_rigidNote += $" {mf.name}({mesh.Count})";
            }
            Destroy(baked);
            return pts;
        }

        /// <summary>The mesh point farthest along <paramref name="dir"/> among those passing <paramref name="keep"/>, leaving out the
        /// farthest 3 % (stray vertices: the head mesh carries a few well above the helmet).</summary>
        private static Vector3 Extreme(List<Vector3> pts, System.Func<Vector3, bool> keep, Vector3 dir, Vector3 fallback)
        {
            var kept = new List<(float d, Vector3 p)>(512);
            foreach (var p in pts) if (keep(p)) kept.Add((Vector3.Dot(p, dir), p));
            if (kept.Count < 8) return fallback;
            kept.Sort((a, b) => a.d.CompareTo(b.d));
            return kept[Mathf.Clamp((int)(kept.Count * 0.97f), 0, kept.Count - 1)].p;
        }

        /// <summary>The points whose bone passes <paramref name="own"/>.</summary>
        private static List<Vector3> Of(List<(Vector3 p, Transform bone)> pts, System.Func<Transform, bool> own)
        {
            var r = new List<Vector3>(1024);
            foreach (var (p, bone) in pts) if (bone != null && own(bone)) r.Add(p);
            return r;
        }

        /// <summary>The limb's radius around <paramref name="axis"/> at <paramref name="c"/> (80th percentile of nearby vertices).</summary>
        private static float Radius(List<Vector3> pts, Vector3 c, Vector3 axis, float fallback, float maxR)
        {
            var d = new List<float>(256);
            foreach (var p in pts)
            {
                Vector3 v = p - c;
                float along = Vector3.Dot(v, axis);
                if (Mathf.Abs(along) > 0.03f) continue;
                float r = (v - axis * along).magnitude;
                if (r < maxR) d.Add(r);
            }
            if (d.Count < 6) return fallback;
            d.Sort();
            return Mathf.Clamp(d[(int)(d.Count * 0.8f)], 0.025f, maxR);
        }

        /// <summary>How far the body's surface lies from <paramref name="c"/> along <paramref name="dir"/>, within a box of half
        /// widths <paramref name="halfW"/> (across) and <paramref name="halfH"/> (up and down, or along dir for the top).</summary>
        private static float Surface(List<Vector3> pts, Vector3 c, Vector3 dir, Vector3 across, float halfW, float halfH, float fallback)
        {
            Vector3 side = Vector3.Cross(dir, across).sqrMagnitude > 1e-4f ? Vector3.Cross(dir, across).normalized : Vector3.up;
            float best = -1f;
            foreach (var p in pts)
            {
                Vector3 v = p - c;
                float a = Vector3.Dot(v, dir);
                if (a <= 0f || a > 0.35f) continue;
                if (Mathf.Abs(Vector3.Dot(v, across)) > halfW || Mathf.Abs(Vector3.Dot(v, side)) > halfH) continue;
                if (a > best) best = a;
            }
            return best > 0f ? best : fallback;
        }

        // ------------------------------------------------------------------ materials

        private static Material Mat(TeamId team, Kind kind, bool friendly = true)
        {
            if (kind != Kind.Led && kind != Kind.Chem) friendly = true;   // only the lights differ for enemies
            if (s_mats.TryGetValue((team, kind, friendly), out var m) && m != null) return m;
            float lightScale = friendly ? 1f : EnemyLight;
            Color tc = TeamUtil.TeamColor(team == (TeamId)(-1) ? TeamId.Bravo : team);
            m = new Material(s_source) { name = $"LR2 Mark {kind} {team}", hideFlags = HideFlags.DontSave };
            foreach (var tex in new[] { "_BaseColorMap", "_MaskMap", "_NormalMap", "_DetailMap", "_EmissiveColorMap" })
                if (m.HasProperty(tex)) m.SetTexture(tex, null);
            Color baseC, emit; float nits, weight, smooth = 0.22f;
            switch (kind)
            {
                case Kind.Band:   baseC = tc * 0.5f; emit = tc; nits = BandNits; weight = BandExposure; smooth = 0.12f; break;   // matt velcro patch
                case Kind.Led:    baseC = Color.Lerp(tc, Color.white, 0.15f) * 0.3f; emit = Color.Lerp(tc, Color.white, 0.15f); nits = LedNits * lightScale; weight = 0.99f; smooth = 0.8f; break;
                case Kind.Chem:   baseC = tc * 0.3f; emit = tc; nits = ChemNits * lightScale; weight = 0.99f; smooth = 0.6f; break;
                case Kind.Cord:   baseC = new Color(0.05f, 0.05f, 0.045f); emit = Color.black; nits = 0f; weight = 1f; smooth = 0.2f; break;
                case Kind.Stripe: baseC = new Color(0.78f, 0.78f, 0.74f); emit = Color.white; nits = PatchNits; weight = PatchExposure; break;
                case Kind.Patch:  baseC = Color.Lerp(tc, Color.white, 0.55f); emit = Color.Lerp(tc, Color.white, 0.4f); nits = PatchNits; weight = PatchExposure; break;
                case Kind.Strobe: baseC = Color.Lerp(tc, Color.white, 0.3f); emit = Color.Lerp(tc, Color.white, 0.35f); nits = StrobeNits; weight = StrobeExposure; smooth = 0.8f; break;
                default:          baseC = new Color(0.05f, 0.05f, 0.05f); emit = Color.black; nits = 0f; weight = 1f; smooth = 0.8f; break;
            }
            baseC.a = 1f;
            if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", baseC);
            if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", smooth);
            if (m.HasProperty("_Metallic")) m.SetFloat("_Metallic", 0f);
            if (m.HasProperty("_EmissiveColor")) m.SetColor("_EmissiveColor", emit.linear * nits);
            if (m.HasProperty("_EmissiveExposureWeight")) m.SetFloat("_EmissiveExposureWeight", weight);
            s_mats[(team, kind, friendly)] = m;
            return m;
        }
    }
}
