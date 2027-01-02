using System.Collections.Generic;
using LR2.Combat;
using LR2.Core;
using UnityEngine;

namespace LR2.World
{
    /// <summary>
    /// B306 (user 12-18: "clothing and gun too... make them look they are getting wet with droplets and stuff. make the wetness set
    /// when indoors and make them look fresh when out under the rain."): every soldier and the gun in their hands get wet where the
    /// rain reaches them, and stay damp under a roof.
    /// <para>Every 0.4 s a ray goes up from the head (80 m, the level's geometry, as the map's own wet test). Two values:
    /// <b>soak</b> grows under the open sky in rain (full in about 30 s of heavy rain) and dries over about five minutes, under a roof
    /// or after the rain; <b>fresh</b> follows the rain on the soldier within 1.5 s and leaves within about 6 s under a roof. Soak
    /// darkens fabric (to 80 %) and gives it a damp sheen; fresh adds the shine of running water. A gun's metal darkens a little and
    /// shines more. Set with property blocks per material, so no material is copied; the map's own wet pass leaves soldiers and
    /// guns to this.</para>
    /// Live play only (WeatherSystem's new look); off: <c>-lr2NoSoldierWet</c>.
    /// </summary>
    public static class LR2SoldierWet
    {
        public const string OffFlag = "-lr2NoSoldierWet";
        public static bool Enabled => s_enabled ??= !LR2RunFlags.HasFlag(OffFlag);
        private static bool? s_enabled;
        // 12-26, realism: a gun in heavy rain carries a water film: clearly darker, with sharp highlights. -lr2NoGunWet: as before.
        private static readonly bool s_gunAsBefore = LR2RunFlags.HasFlag("-lr2NoGunWet");

        private const float RayEvery = 0.4f, SoakIn = 30f, SoakOut = 300f, FreshIn = 1.5f, FreshOut = 6f, MinRain = 0.05f;
        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor"), SmoothId = Shader.PropertyToID("_Smoothness"),
            RemapMinId = Shader.PropertyToID("_SmoothnessRemapMin"), RemapMaxId = Shader.PropertyToID("_SmoothnessRemapMax");

        private struct Slot
        {
            public Renderer r; public int index; public bool gun;
            public bool hasColor, hasSmooth, hasMin, hasMax;
            public Color color; public float smooth, min, max;
        }

        private sealed class State
        {
            public float soak, fresh, nextRay, shownSoak = -1f, shownFresh = -1f;
            public bool open;
            public Object gunSeen;
            public LR2.Characters.SoldierController sc;
            public readonly List<Slot> slots = new List<Slot>(24);
        }

        private static readonly Dictionary<Combatant, State> s_states = new Dictionary<Combatant, State>();
        private static readonly List<Combatant> s_gone = new List<Combatant>();
        private static readonly List<Renderer> s_renderers = new List<Renderer>(32);
        private static MaterialPropertyBlock s_block;
        /// <summary>Checks: soldiers tracked, the most soak and fresh among them.</summary>
        public static string Describe()
        {
            float soak = 0f, fresh = 0f; int open = 0;
            foreach (var kv in s_states) { soak = Mathf.Max(soak, kv.Value.soak); fresh = Mathf.Max(fresh, kv.Value.fresh); if (kv.Value.open) open++; }
            return $"soldier wet: {s_states.Count} tracked, {open} under the open sky, most soak {soak:F2}, most fresh {fresh:F2}";
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics() { s_enabled = null; s_states.Clear(); s_gone.Clear(); s_block = null; }

        /// <summary>Called by WeatherSystem every frame in live play with its rain (0..1).</summary>
        public static void Tick(float dt, float rain)
        {
            if (!Enabled || dt <= 0f) return;
            float now = Time.time;
            var all = Combatant.All;
            for (int i = 0; i < all.Count; i++)
            {
                var c = all[i];
                if (c == null || !c.isActiveAndEnabled) continue;
                if (!s_states.TryGetValue(c, out var st)) { st = new State { nextRay = now + (s_states.Count % 10) * 0.1f * RayEvery, sc = c.GetComponent<LR2.Characters.SoldierController>() }; s_states[c] = st; }
                if (now >= st.nextRay)
                {
                    st.nextRay = now + RayEvery;
                    st.open = !Physics.Raycast(c.HeadPosition + Vector3.up * 0.35f, Vector3.up, 80f, LR2Layers.EnvironmentMask, QueryTriggerInteraction.Ignore);
                }
                bool wetting = st.open && rain > MinRain;
                st.soak = wetting ? Mathf.Min(1f, st.soak + dt * rain / SoakIn) : Mathf.Max(0f, st.soak - dt / SoakOut);
                st.fresh = Mathf.MoveTowards(st.fresh, wetting ? rain : 0f, dt / (wetting ? FreshIn : FreshOut));
                Apply(c, st);
            }
            if (s_states.Count > all.Count)
            {
                s_gone.Clear();
                foreach (var kv in s_states) if (kv.Key == null) s_gone.Add(kv.Key);
                for (int i = 0; i < s_gone.Count; i++) s_states.Remove(s_gone[i]);
            }
        }

        /// <summary>The materials of a soldier are about to change their number: clear his blocks, they are set anew next frame.</summary>
        public static void Recollect(Renderer part)
        {
            var c = part != null ? part.GetComponentInParent<Combatant>() : null;
            if (c != null && s_states.TryGetValue(c, out var st)) Clear(st);
        }

        private static void Apply(Combatant c, State st)
        {
            Object gun = st.sc != null ? st.sc.ActiveFirearm : null;
            bool rebuilt = false;
            if (st.slots.Count == 0 || gun != st.gunSeen || st.slots[0].r == null)
            {
                Clear(st);
                Collect(c, st);
                st.gunSeen = gun;
                rebuilt = true;
            }
            if (!rebuilt && Mathf.Abs(st.soak - st.shownSoak) < 0.01f && Mathf.Abs(st.fresh - st.shownFresh) < 0.01f) return;
            st.shownSoak = st.soak; st.shownFresh = st.fresh;
            s_block ??= new MaterialPropertyBlock();
            bool dry = st.soak < 0.005f && st.fresh < 0.005f;
            for (int i = 0; i < st.slots.Count; i++)
            {
                var s = st.slots[i];
                if (s.r == null || !Has(s)) continue;
                s_block.Clear();
                if (!dry)
                {
                    float shade = !s.gun ? Mathf.Lerp(1f, 0.80f, st.soak) : s_gunAsBefore ? Mathf.Lerp(1f, 0.93f, st.soak)
                        : Mathf.Lerp(1f, 0.72f, Mathf.Max(st.soak, st.fresh));
                    float shine = s.gun ? Mathf.Max(st.soak * 0.6f, st.fresh) : st.soak * 0.55f + st.fresh * 0.45f;
                    float top = s.gun ? (s_gunAsBefore ? 0.80f : 0.84f) : 0.62f;
                    float floor = s.gun && !s_gunAsBefore ? 0.7f : 0.6f;
                    if (s.hasColor) s_block.SetColor(BaseColorId, new Color(s.color.r * shade, s.color.g * shade, s.color.b * shade, s.color.a));
                    if (s.hasSmooth) s_block.SetFloat(SmoothId, Mathf.Lerp(s.smooth, Mathf.Max(s.smooth, top), shine));
                    if (s.hasMin) s_block.SetFloat(RemapMinId, Mathf.Lerp(s.min, Mathf.Max(s.min, top * floor), shine));
                    if (s.hasMax) s_block.SetFloat(RemapMaxId, Mathf.Lerp(s.max, Mathf.Max(s.max, top), shine));
                }
                s.r.SetPropertyBlock(s_block, s.index);
            }
        }

        private static readonly List<Material> s_now = new List<Material>(8);

        /// <summary>A part of a gun may have fewer materials now than when it was looked through (another gun, a hidden sight).</summary>
        private static bool Has(in Slot s)
        {
            if (s.index == 0) return true;
            s.r.GetSharedMaterials(s_now);
            return s.index < s_now.Count;
        }

        private static void Clear(State st)
        {
            if (s_block == null) s_block = new MaterialPropertyBlock();
            s_block.Clear();
            for (int i = 0; i < st.slots.Count; i++) if (st.slots[i].r != null && Has(st.slots[i])) st.slots[i].r.SetPropertyBlock(s_block, st.slots[i].index);
            st.slots.Clear();
            st.shownSoak = st.shownFresh = -1f;
        }

        private static void Collect(Combatant c, State st)
        {
            s_renderers.Clear();
            c.GetComponentsInChildren(false, s_renderers);
            for (int i = 0; i < s_renderers.Count; i++)
            {
                var r = s_renderers[i];
                if (r == null || r is ParticleSystemRenderer || r is LineRenderer || r is TrailRenderer) continue;
                if (!(r is SkinnedMeshRenderer || r is MeshRenderer)) continue;
                if (r.TryGetComponent<LR2.Weapons.LR2GunWearPart>(out _)) continue;     // bare metal, and its materials change with the sight
                bool gun = r.GetComponentInParent<LR2.Weapons.LR2Item>() != null;
                var mats = r.sharedMaterials;
                for (int m = 0; m < mats.Length; m++)
                {
                    var mat = mats[m];
                    if (mat == null || mat.shader == null) continue;
                    string sn = mat.shader.name;
                    if (!sn.Contains("Lit") || sn.Contains("Unlit") || mat.renderQueue >= 2450) continue;   // glass, marks, effects stay
                    var s = new Slot { r = r, index = m, gun = gun };
                    if (mat.HasProperty(BaseColorId)) { s.hasColor = true; s.color = mat.GetColor(BaseColorId); }
                    if (mat.HasProperty(SmoothId)) { s.hasSmooth = true; s.smooth = mat.GetFloat(SmoothId); }
                    if (mat.HasProperty(RemapMinId)) { s.hasMin = true; s.min = mat.GetFloat(RemapMinId); }
                    if (mat.HasProperty(RemapMaxId)) { s.hasMax = true; s.max = mat.GetFloat(RemapMaxId); }
                    if (s.hasColor || s.hasSmooth || s.hasMax) st.slots.Add(s);
                }
            }
        }
    }
}
