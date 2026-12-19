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
    /// mesh around each bone. No colliders, no shadows, shared materials. <c>-lr2NoMarks</c> leaves them off (A/B pictures).
    /// SoldierVisuals creates it and tells it the team.
    /// </summary>
    public sealed class SoldierMarkings : MonoBehaviour
    {
        public static readonly bool Enabled = System.Array.IndexOf(System.Environment.GetCommandLineArgs(), "-lr2NoMarks") < 0;

        private enum Kind { Band, Stripe, Patch, Strobe, StrobeOff }

        // Emissive: nits x (1 - exposure weight) is what stays on the screen whatever the exposure, in paper-white units (the lamps hold
        // 150 x 0.017 = 2.5). The pale parts hold about 0.15-0.18 (a faint lift that shows in shade and rain, not a glow), the strobe 3.
        private const float BandNits = 18f, PatchNits = 10f, StrobeNits = 300f;
        private const float BandExposure = 0.99f, PatchExposure = 0.985f, StrobeExposure = 0.99f;
        private const float StrobeHz = 0.83f, StrobeOnSec = 0.09f, StrobeRange = 60f;      // MS-2000 class: about 50 flashes a minute

        private readonly List<Renderer> _band = new List<Renderer>(), _stripe = new List<Renderer>(), _patch = new List<Renderer>();
        private readonly List<Renderer> _headParts = new List<Renderer>();   // hidden when this soldier's own eye camera is in use
        private Renderer _strobe;
        private SoldierController _soldier;
        private Combatant _combatant;
        private TeamId _team = (TeamId)(-1);
        private float _phase;
        private bool _built, _headHidden, _strobeOn;
        private float _armR;

        private static Material s_source;
        private static readonly Dictionary<(TeamId, Kind), Material> s_mats = new Dictionary<(TeamId, Kind), Material>();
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
            if (!_built || team == _team) return;
            _team = team;
            foreach (var r in _band) if (r != null) r.sharedMaterial = Mat(team, Kind.Band);
            foreach (var r in _stripe) if (r != null) r.sharedMaterial = Mat(team, Kind.Stripe);
            foreach (var r in _patch) if (r != null) r.sharedMaterial = Mat(team, Kind.Patch);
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
            Transform B(HumanBodyBones b) => LR2Bones.Get(anim, b);
            var head = B(HumanBodyBones.Head);
            var chest = B(HumanBodyBones.UpperChest) ?? B(HumanBodyBones.Chest) ?? B(HumanBodyBones.Spine);
            if (head == null || chest == null) return;
            // a copied soldier (menu, killcam) carries the marks of the original: they go, this soldier builds its own
            foreach (var t in anim.GetComponentsInChildren<Transform>(true))
                if (t != null && t.name.StartsWith("Mark ", System.StringComparison.Ordinal)) Destroy(t.gameObject);

            var body = BodyPoints(anim);
            Vector3 fwd = Flat(transform.forward), up = Vector3.up, right = Vector3.Cross(up, fwd);

            // armbands: the upper arm between shoulder and elbow, sized from the mesh around that bone
            foreach (var (upper, lower) in new[] { (HumanBodyBones.LeftUpperArm, HumanBodyBones.LeftLowerArm),
                                                   (HumanBodyBones.RightUpperArm, HumanBodyBones.RightLowerArm) })
            {
                var a = B(upper); var e = B(lower);
                if (a == null || e == null) continue;
                Vector3 axis = e.position - a.position;
                float len = axis.magnitude;
                if (len < 0.08f) continue;
                axis /= len;
                Vector3 c = a.position + axis * (len * 0.42f);
                float r = Radius(body, c, axis, 0.045f, 0.16f);
                _armR = r;
                var rot = Quaternion.FromToRotation(Vector3.up, axis);
                _band.Add(Part("Mark Band", s_cylinder ??= MeshOf(PrimitiveType.Cylinder), a, c, rot, new Vector3(r * 2f + 0.016f, 0.035f, r * 2f + 0.016f)));
                _stripe.Add(Part("Mark Stripe", s_cylinder, a, c + axis * 0.043f, rot, new Vector3(r * 2f + 0.012f, 0.008f, r * 2f + 0.012f)));
                _stripe.Add(Part("Mark Stripe", s_cylinder, a, c - axis * 0.043f, rot, new Vector3(r * 2f + 0.012f, 0.008f, r * 2f + 0.012f)));
            }

            // chest and back ID patches at the chest bone's height, on the surface of the mesh
            float chestY = chest.position.y - 0.04f;
            Vector3 chestMid = new Vector3(chest.position.x, chestY, chest.position.z);
            float front = Surface(body, chestMid, fwd, right, 0.07f, 0.12f, 0.06f);
            float back = Surface(body, chestMid, -fwd, right, 0.10f, 0.12f, 0.08f);
            var faceFwd = Quaternion.LookRotation(fwd, up);
            var chestPatch = Part("Mark Patch", s_cube ??= MeshOf(PrimitiveType.Cube), chest, chestMid + fwd * (front + 0.006f) + up * 0.03f, faceFwd, new Vector3(0.13f, 0.085f, 0.008f));
            _patch.Add(chestPatch); _headParts.Add(chestPatch);
            _patch.Add(Part("Mark Patch", s_cube, chest, chestMid - fwd * (back + 0.006f) + up * 0.02f, faceFwd, new Vector3(0.24f, 0.16f, 0.008f)));
            _stripe.Add(Part("Mark Stripe", s_cube, chest, chestMid - fwd * (back + 0.007f) - up * 0.085f, faceFwd, new Vector3(0.24f, 0.018f, 0.008f)));

            // helmet top patch and the strobe behind it, on the highest point of the head
            Vector3 headTop = head.position;
            float top = Surface(body, head.position, up, right, 0.05f, 0.05f, 0.10f);
            headTop.y += top;
            var helmet = Part("Mark Patch", s_cube, head, headTop + up * 0.002f - fwd * 0.01f, Quaternion.LookRotation(fwd, up) * Quaternion.Euler(90f, 0f, 0f), new Vector3(0.075f, 0.055f, 0.006f));
            _patch.Add(helmet); _headParts.Add(helmet);
            if (s_logged++ < 2)
                Debug.Log($"[LR2] Marks: {name} {body.Count} body points, arm radius {_armR:0.000}, chest front {front:0.000}, back {back:0.000}, head top {top:0.000}, bone scale {chest.lossyScale.x:0.00}");
            _strobe = Part("Mark Strobe", s_sphere ??= MeshOf(PrimitiveType.Sphere), head, headTop - fwd * 0.075f - up * 0.012f, Quaternion.identity, Vector3.one * 0.03f);
            _headParts.Add(_strobe);
        }

        private Renderer Part(string name, Mesh mesh, Transform bone, Vector3 worldPos, Quaternion worldRot, Vector3 worldSize)
        {
            var go = new GameObject(name);
            go.layer = bone.gameObject.layer;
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
            var m = go.GetComponent<MeshFilter>().sharedMesh;
            Object.Destroy(go);
            return m;
        }

        private static Vector3 Flat(Vector3 v) { v.y = 0f; return v.sqrMagnitude > 1e-6f ? v.normalized : Vector3.forward; }

        // ------------------------------------------------------------------ the body's shape around a bone

        /// <summary>World positions of the body's vertices right now (skinned, weapons and the strobe's own parts left out).</summary>
        private List<Vector3> BodyPoints(Animator anim)
        {
            var pts = new List<Vector3>(8192);
            var baked = new Mesh();
            var verts = new List<Vector3>();
            foreach (var smr in anim.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                if (smr == null || smr.sharedMesh == null || smr.GetComponentInParent<LR2.Weapons.LR2Item>(true) != null) continue;
                smr.BakeMesh(baked, false);     // unscaled: localToWorldMatrix below brings the scale (true scaled it twice)
                baked.GetVertices(verts);
                var m = smr.transform.localToWorldMatrix;
                for (int i = 0; i < verts.Count; i += 2) pts.Add(m.MultiplyPoint3x4(verts[i]));
            }
            Destroy(baked);
            return pts;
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

        private static Material Mat(TeamId team, Kind kind)
        {
            if (s_mats.TryGetValue((team, kind), out var m) && m != null) return m;
            Color tc = TeamUtil.TeamColor(team == (TeamId)(-1) ? TeamId.Bravo : team);
            m = new Material(s_source) { name = $"LR2 Mark {kind} {team}", hideFlags = HideFlags.DontSave };
            foreach (var tex in new[] { "_BaseColorMap", "_MaskMap", "_NormalMap", "_DetailMap", "_EmissiveColorMap" })
                if (m.HasProperty(tex)) m.SetTexture(tex, null);
            Color baseC, emit; float nits, weight, smooth = 0.22f;
            switch (kind)
            {
                case Kind.Band:   baseC = tc * 0.85f; emit = tc; nits = BandNits; weight = BandExposure; break;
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
            s_mats[(team, kind)] = m;
            return m;
        }
    }
}
