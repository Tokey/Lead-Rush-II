using System.Collections.Generic;
using LR2.Combat;
using LR2.Core;
using LR2.FX;
using UnityEngine;

namespace LR2.World.City
{
    /// <summary>D: the two display walls of the curfew agency, on the avenue side of both corner blocks. Their upper brackets tear, they swing out on the
    /// lower ones, break off and lie across the pavement as a sloping roof: cover, and both long lines of the avenue are shorter.</summary>
    internal sealed class CityScreens : CityEvent
    {
        public override string Name => "display walls";
        public override float Warn => 8f;
        public override float Over => 12f;
        public override string Says => "Display walls over the avenue are coming down. Clear the pavement.";
        public override Vector3 Place => new Vector3(0f, 0f, 0f);

        private const float Wide = 12.4f, High = 7.6f, Deep = 0.42f, FootY = 13.6f, LandsAt = 9.95f;
        private readonly Transform[] _wall = new Transform[2];
        private readonly MeshRenderer[] _face = new MeshRenderer[2];
        private readonly List<GameObject>[] _solid = { new List<GameObject>(), new List<GameObject>() };
        private readonly Light[] _light = new Light[2];
        private MaterialPropertyBlock _block;
        private Color _glow;
        private bool _picture;
        private static readonly int EmissiveId = Shader.PropertyToID("_EmissiveColor"), UnlitId = Shader.PropertyToID("_UnlitColor");

        // 5 x 7 dots, a row a number
        private static readonly Dictionary<char, int[]> s_dots = new Dictionary<char, int[]>
        {
            { 'A', new[] { 14, 17, 17, 31, 17, 17, 17 } }, { 'C', new[] { 14, 17, 16, 16, 16, 17, 14 } }, { 'E', new[] { 31, 16, 16, 30, 16, 16, 31 } }, { 'F', new[] { 31, 16, 16, 30, 16, 16, 16 } },
            { 'H', new[] { 17, 17, 17, 31, 17, 17, 17 } }, { 'I', new[] { 14, 4, 4, 4, 4, 4, 14 } }, { 'L', new[] { 16, 16, 16, 16, 16, 16, 31 } }, { 'N', new[] { 17, 25, 21, 19, 17, 17, 17 } },
            { 'O', new[] { 14, 17, 17, 17, 17, 17, 14 } }, { 'R', new[] { 30, 17, 17, 30, 20, 18, 17 } }, { 'S', new[] { 15, 16, 16, 14, 1, 1, 30 } }, { 'T', new[] { 31, 4, 4, 4, 4, 4, 4 } },
            { 'U', new[] { 17, 17, 17, 17, 17, 17, 14 } }, { 'V', new[] { 17, 17, 17, 17, 17, 10, 4 } }, { 'W', new[] { 17, 17, 17, 21, 21, 27, 17 } }, { 'Y', new[] { 17, 17, 10, 4, 4, 4, 4 } }, { 'Q', new[] { 14, 17, 17, 17, 21, 18, 13 } },
            { 'D', new[] { 30, 17, 17, 17, 17, 17, 30 } }, { ' ', new int[7] }
        };

        /// <summary>The frame of a wall: x along the front, y up, z out of the front (to the avenue); the origin at the middle of its lower edge.</summary>
        private static CityShape Shape(int which, System.Random r, out CityShape lamps)
        {
            var s = new CityShape();
            var dots = lamps = new CityShape();
            float F(float a, float b) => a + (b - a) * (float)r.NextDouble();
            const int Nx = 8, Ny = 5;
            float cw = Wide / Nx, ch = High / Ny;
            for (int x = 0; x < Nx; x++)
                for (int y = 0; y < Ny; y++)
                {
                    // cabinets: some torn out, some hang
                    if (r.NextDouble() < 0.07) continue;
                    var turn = r.NextDouble() < 0.08 ? Quaternion.Euler(F(-7f, 7f), F(-9f, 3f), F(-4f, 4f)) : Quaternion.identity;
                    s.Box(CityMat.MetalDark, new Vector3(-Wide * 0.5f + (x + 0.5f) * cw, (y + 0.5f) * ch, -0.08f), new Vector3(cw - 0.03f, ch - 0.03f, 0.22f), turn);
                }
            // the frame behind it
            for (int x = 0; x <= Nx; x += 2) s.Beam(CityMat.MetalRust, new Vector3(-Wide * 0.5f + x * cw, 0f, -0.36f), new Vector3(-Wide * 0.5f + x * cw, High, -0.36f), 0.16f, 0.2f);
            for (int y = 0; y <= Ny; y++) s.Beam(CityMat.MetalRust, new Vector3(-Wide * 0.5f, y * ch, -0.26f), new Vector3(Wide * 0.5f, y * ch, -0.26f), 0.1f, 0.14f);
            for (int i = 0; i < 9; i++) s.Bent(CityMat.MetalDark, new Vector3(F(-Wide, Wide) * 0.48f, F(0.5f, High), -0.42f), new Vector3(F(-1f, 1f), -1f, F(-0.6f, 0f)).normalized, F(1f, 3.4f), 0.035f, 120f, r, 6);
            // the text: rows of lamps, as large boards have them; whole patches are dead
            void Text(string t, float y0, float dot)
            {
                float x0 = t.Length * 6f * dot * 0.5f;
                for (int k = 0; k < t.Length; k++)
                    for (int row = 0; row < 7; row++)
                        for (int col = 0; col < 5; col++)
                        {
                            if ((s_dots[t[k]][row] >> (4 - col) & 1) == 0) continue;
                            // seen from the avenue x runs to the left
                            float x = x0 - (k * 6f + col + 0.5f) * dot, y = y0 + (6 - row) * dot;
                            if (Mathf.PerlinNoise(x * 0.55f + 9f * which, y * 0.6f + 3f) > 0.70f || r.NextDouble() < 0.05) continue;
                            float h = dot * 0.40f;
                            dots.Plate(CityMat.Screen, new Vector3(x - h, y - h, 0.045f), new Vector3(x + h, y - h, 0.045f), new Vector3(x + h, y + h, 0.045f), new Vector3(x - h, y + h, 0.045f), Vector3.forward);
                        }
            }
            Text(which == 0 ? "CURFEW" : "HOLD THE", 4.6f, 0.265f - (which == 0 ? -0.03f : 0.03f));
            Text(which == 0 ? "IS CARE" : "LINE", 1.9f, which == 0 ? 0.27f : 0.33f);
            Text("CIVIC CONTINUITY", 0.55f, 0.105f);
            for (int i = 0; i < 90; i++) { float y = F(4.2f, 4.3f), x = -Wide * 0.46f + i * Wide * 0.92f / 90f; if (Mathf.PerlinNoise(i * 0.2f, which) < 0.62f) dots.Plate(CityMat.Screen, new Vector3(x, 4.2f, 0.045f), new Vector3(x + 0.08f, 4.2f, 0.045f), new Vector3(x + 0.08f, 4.28f, 0.045f), new Vector3(x, 4.28f, 0.045f), Vector3.forward); }
            return s;
        }

        private static float Side(int i) => i == 0 ? -1f : 1f;
        private static CityPlan.Footprint Place_(int i) => CityPlan.Event(i == 0 ? "D1" : "D2");

        public override void Build()
        {
            for (int i = 0; i < 2; i++)
            {
                // the wall is the dressing's (an object of its own); only without it one is made here
                Transform theirs = null;
                foreach (var x in Host.transform.root.GetComponentsInChildren<Transform>(true)) if (x.name == "Screen_D" + (i + 1)) theirs = x;
                GameObject go;
                if (theirs == null)
                {
                    var s = Shape(i, new System.Random(4310 + i), out var dots);
                    go = s.Make("Display wall " + i, Host.Home, Host.Look);
                    _face[i] = dots.Make("Lamps", go.transform, Host.Look, false).GetComponent<MeshRenderer>();
                }
                else
                {
                    go = new GameObject("Display wall " + i);
                    go.transform.SetParent(Host.Home, false);
                    At(i, 0f, out Vector3 p0, out Quaternion q0);
                    go.transform.SetPositionAndRotation(p0, q0);
                    theirs.SetParent(go.transform, true);
                    foreach (var r in theirs.GetComponentsInChildren<MeshRenderer>(true)) if (r.name.EndsWith("_Screen")) _face[i] = r;
                    _picture = true;
                }
                _wall[i] = go.transform;
                var l = new GameObject("Wall light").AddComponent<Light>();
                l.transform.SetParent(go.transform, false);
                l.transform.localPosition = new Vector3(0f, High * 0.5f, 3.5f);
                l.type = LightType.Point;
                l.color = new Color(1f, 0.55f, 0.28f);
                l.range = 17f;
                l.shadows = LightShadows.None;
                l.gameObject.AddComponent<UnityEngine.Rendering.HighDefinition.HDAdditionalLightData>().affectsVolumetric = false;
                l.lightUnit = UnityEngine.Rendering.LightUnit.Lumen;
                l.intensity = 5200f;
                _light[i] = l;
                At(i, Over, out Vector3 p, out Quaternion q);
                _solid[i].Add(CityEventHost.Solid(Host.Home, p + q * new Vector3(0f, High * 0.5f, -0.16f), new Vector3(Wide, High, Deep), q, SurfaceType.Metal));
                var f = Place_(i);
                _solid[i].Add(CityEventHost.Block(Host.Home, new Vector3(Side(i) * 8.9f, 0.9f, f.Centre.z), new Vector3(7.4f, 1.9f, Wide)));
            }
            _glow = _picture ? _face[0] != null && _face[0].sharedMaterial.HasProperty(UnlitId) ? _face[0].sharedMaterial.GetColor(UnlitId) : Color.white
                : Host.Look(CityMat.Screen).HasProperty(EmissiveId) ? Host.Look(CityMat.Screen).GetColor(EmissiveId) : Color.black;
            Pose(0f);
            // the first signs, then the brackets, then the ground
            for (int k = 0; k < 7; k++)
            {
                int n = k;
                Line.At(0.2f + k * 1.15f, live =>
                {
                    if (!live) return;
                    for (int i = 0; i < 2; i++)
                    {
                        CityEventHost.Sparks(_wall[i].TransformPoint(new Vector3(R(n * 7 + i, -5f, 5f), High - 0.2f, 0f)), 2.6f);
                        LR2LevoSounds.Snap(_wall[i].position + Vector3.up * High, 1.25f + 0.05f * n);
                    }
                    if (n % 3 == 0) CityEventHost.Siren();
                    if (n >= 3) for (int i = 0; i < 2; i++) LR2LevoSounds.Groan(_wall[i].position, 1.25f - 0.04f * n);
                });
            }
            Line.At(Warn, live => { if (live) for (int i = 0; i < 2; i++) { LR2LevoSounds.Snap(_wall[i].position + Vector3.up * High, 0.7f); LR2LevoSounds.Groan(_wall[i].position, 0.8f); } });
            for (int i = 0; i < 2; i++)
            {
                int n = i;
                Line.At(LandsAt + 0.12f * i, live =>
                {
                    CityEventHost.Clear(Place_(n), 4f, Kills(live), null, 0.5f);
                    foreach (var go in _solid[n]) go.SetActive(true);
                    if (!live) return;
                    Vector3 at = new Vector3(Side(n) * 8.6f, 0.2f, Place_(n).Centre.z);
                    LR2LevoSounds.Crash(at, 1f, 0.85f);
                    LR2StackSounds.Crash(at, 0.7f, 1.1f);
                    for (int k = 0; k < 4; k++) CityEventHost.Sparks(at + new Vector3(0f, 0.6f, -4.5f + 3f * k), 3f, Vector3.up);
                    CityEventHost.Rumble(at, 0.55f, 60f);
                    Splash(n, 0f);
                    if (!Replay) GameEvents.RaiseNoise(null, at, 60f, NoiseType.Explosion, "collapse");
                });
            }
        }

        /// <summary>Where a wall is.</summary>
        private void At(int i, float t, out Vector3 at, out Quaternion turn)
        {
            float z = Place_(i).Centre.z, side = Side(i);
            var home = Quaternion.LookRotation(side < 0f ? Vector3.right : Vector3.left);
            Vector3 out_ = home * Vector3.forward, hang = new Vector3(side * 14.15f, FootY, z);
            float u = t - Warn;
            float shake = t > 0f && u < 0f ? 0.5f * Mathf.Clamp01(t / Warn) * Mathf.Sin(t * 31f) * Mathf.Exp(-3f * Mathf.Repeat(t, 1.15f)) : 0f;
            float sag = t > 0f ? 2.2f * Mathf.Floor(Mathf.Clamp01(t / Warn) * 4f) / 4f : 0f;
            if (u <= 0f) { at = hang; turn = home * Quaternion.Euler(sag + shake, 0f, shake * 0.4f); return; }
            // it swings out on its lower brackets for 0.85 s, then they go too
            const float Swing = 0.85f;
            float a = sag + 62f * Mathf.Pow(Mathf.Min(u, Swing) / Swing, 2.2f);
            if (u <= Swing) { at = hang; turn = home * Quaternion.Euler(a, 0f, 0f); return; }
            float lands = LandsAt - Warn + 0.12f * i - Swing, v = Mathf.Min(1f, (u - Swing) / lands), w = u - Swing;
            Vector3 rest = new Vector3(side * 12.35f, 2.45f, z);
            float y = v < 1f ? Mathf.Lerp(FootY, rest.y, v * v * 0.8f + v * 0.2f) : rest.y;
            at = new Vector3(Mathf.Lerp(hang.x, rest.x, v), y, z);
            // it lies with its face down; the far edge rests on what stands in the road there
            float lie = 97.6f + (i == 0 ? 0f : 0.8f);
            float hit = v >= 1f ? 2.5f * Mathf.Exp(-(w - lands) / 0.12f) * Mathf.Cos((w - lands) * 26f) : 0f;
            turn = home * Quaternion.Euler(Mathf.Lerp(a, lie, v) - hit, 0f, v < 1f ? 5f * side * v * (1f - v) * 4f + 2.2f * v : 2.2f);
        }

        protected override void Pose(float t)
        {
            for (int i = 0; i < 2; i++) { At(i, t, out Vector3 p, out Quaternion q); _wall[i].SetPositionAndRotation(p, q); }
            Shine(t);
        }

        protected override void Idle() { if (Time.frameCount % 3 == 0) Shine(0f); }

        private void Shine(float t)
        {
            _block ??= new MaterialPropertyBlock();
            for (int i = 0; i < 2; i++)
            {
                float now = Time.time * 1.7f + i * 31f, k;
                // old boards: a dip now and then; in the warning they stutter; on the ground a rest of them glows through the gaps
                k = 0.85f + 0.15f * Mathf.PerlinNoise(now, 3f);
                if (Mathf.PerlinNoise(now * 0.35f, 7f) > 0.74f) k *= 0.35f;
                if (t > 0f && t < LandsAt) k = Mathf.PerlinNoise(Time.time * 17f, i * 9f) > 0.38f + 0.03f * t ? 1.15f : 0.08f;
                if (t >= LandsAt) k = Mathf.PerlinNoise(Time.time * 9f, i * 5f) > 0.66f ? 0.5f : 0.05f;
                if (CityEventHost.PowerFails >= 0f && Time.time > CityEventHost.PowerFails + 0.8f) k = 0f;
                _block.SetColor(_picture ? UnlitId : EmissiveId, _glow * k);
                if (_face[i] != null) _face[i].SetPropertyBlock(_block);
                _light[i].intensity = 5200f * k * (t >= LandsAt ? 0.35f : 1f);
            }
        }

        protected override void Reset() { foreach (var l in _solid) foreach (var go in l) go.SetActive(false); }

        protected override void Danger(float until)
        {
            for (int i = 0; i < 2; i++)
            {
                var f = Place_(i);
                Vector3 a = new Vector3(f.Centre.x, 0f, f.z0), b = new Vector3(f.Centre.x, 0f, f.z1);
                if (i == 0) LR2LevoDanger.Set(a, b, 5.2f, until); else LR2LevoDanger.Also(a, b, 5.2f, until);
            }
        }

        protected override void Dust(float since) { for (int i = 0; i < 2; i++) if (since > LandsAt) Splash(i, since - LandsAt); }

        private void Splash(int n, float ago)
        {
            Vector3 at = new Vector3(Side(n) * 8.6f, 0.1f, Place_(n).Centre.z);
            LR2Fallout.Drop(new LR2Fallout.Blow { at = at, along = Vector3.forward * 5.5f, push = new Vector3(-Side(n), 0f, 0f), kind = LR2Fallout.Kind.Steel, power = 0.42f, wide = 3.4f, seed = Seed * 4 + n, ownDust = true }, ago, false, null);
            for (int i = 0; i < 16; i++)
            {
                int k = n * 100 + i;
                float a = R(k, 0f, 6.28f);
                LR2CityDust.Add(new LR2CityDust.Puff
                {
                    from = at + new Vector3(R(k + 20, -3f, 3f), 0.5f, R(k + 40, -6f, 6f)), speed = new Vector3(Mathf.Cos(a) * 9f, 0.8f, Mathf.Sin(a) * 7f), slows = 0.8f, born = Time.time - ago, life = 9f, small = 1.4f, big = R(k + 60, 3.5f, 6f), grows = 0.8f,
                    rise = R(k + 80, 0.2f, 1.4f), sinks = 0.05f, alpha = 0.6f, hold = 1.6f, thins = 2f, shade = R(k + 90, 0.85f, 1.05f), colour = LR2CityDust.Dirt, look = (uint)(k * 7919 + Seed)
                });
            }
            for (int i = 0; i < 70; i++)
            {
                int k = 900 + n * 200 + i;
                LR2CityDust.Add(new LR2CityDust.Shard { from = at + new Vector3(R(k, -3.5f, 3.5f), 0.6f, R(k + 90, -6f, 6f)), speed = new Vector3(R(k + 30, -7f, 7f), R(k + 50, 3f, 9f), R(k + 70, -6f, 6f)), born = Time.time - ago, size = R(k + 11, 0.03f, 0.09f), floor = 0.05f, turns = R(k + 13, 6f, 16f) });
            }
        }
    }

    /// <summary>C: the road over the station gives way. Steam out of its cracks, a sagging slab, then seven by seven metres of road are gone: one long slab
    /// hangs from the north edge as a ramp into the hall, the rest lies below, and the broken main floods the station to the ankles.</summary>
    internal sealed class CityBreach : CityEvent
    {
        public override string Name => "street breach";
        public override float Warn => 12f;
        public override float Over => 60f;
        public override string Says => "Ground failure at the crossing. Stay off the road south of it.";
        public override Vector3 Place => P.Centre;
        private static CityPlan.Footprint P => CityPlan.Event("C");

        private const float RampX = 2.85f, RampWide = 3.1f, Fall = 0.95f;
        private static readonly Vector3 Head = new Vector3(RampX, 0f, -5.95f), FootAt = new Vector3(RampX, -5f, -13.2f);
        private sealed class Slab { public Transform at; public Vector3 home, rest; public Quaternion lies; public float from, takes; }
        private readonly List<Slab> _slabs = new List<Slab>();
        private Transform _ramp, _water, _rim, _cracks, _pipe;
        private readonly List<GameObject> _solid = new List<GameObject>();
        private float _nextJet;
        private float _rampDown;

        public override void Build()
        {
            var r = new System.Random(4330);
            float F(float a, float b) => a + (b - a) * (float)r.NextDouble();
            Transform H = Host.Home;
            // cracks in the road, a little above it: dark gaps with lifted edges, from the first second on
            var cracks = new CityShape();
            for (int i = 0; i < 26; i++)
            {
                Vector3 a = new Vector3(F(P.x0 + 0.4f, P.x1 - 0.4f), 0.012f, F(P.z0 + 0.4f, P.z1 - 0.4f));
                float yaw = F(0f, 360f);
                for (int k = 0; k < 5; k++)
                {
                    yaw += F(-50f, 50f);
                    Vector3 b = a + Quaternion.Euler(0f, yaw, 0f) * Vector3.forward * F(0.35f, 0.9f);
                    b.x = Mathf.Clamp(b.x, P.x0, P.x1); b.z = Mathf.Clamp(b.z, P.z0, P.z1);
                    cracks.Bar(CityMat.MetalDark, a, b, F(0.02f, 0.07f), 0.008f);
                    if (r.NextDouble() < 0.4) cracks.Lump(CityMat.Asphalt, a + Vector3.up * 0.02f, new Vector3(F(0.2f, 0.6f), 0.09f, F(0.2f, 0.5f)), Quaternion.Euler(F(-9f, 9f), F(0f, 360f), F(-9f, 9f)), r, 0.4f);
                    a = b;
                }
            }
            _cracks = cracks.Make("Cracks", H, Host.Look).transform;
            _cracks.gameObject.SetActive(false);

            // the ramp: three layers of road and the broken concrete below, hung at the north edge
            var ramp = new CityShape();
            float length = Vector3.Distance(Head, FootAt);
            Vector3 mid = new Vector3(0f, 0f, length * 0.5f);
            ramp.Lump(CityMat.Asphalt, mid + Vector3.down * 0.06f, new Vector3(RampWide + 0.25f, 0.12f, length), Quaternion.identity, r, 0.05f);
            ramp.Lump(CityMat.Concrete, mid + Vector3.down * 0.27f, new Vector3(RampWide + 0.4f, 0.3f, length), Quaternion.identity, r, 0.07f);
            for (int i = 0; i < 44; i++)
                ramp.Bent(CityMat.MetalRust, new Vector3((RampWide + 0.35f) * 0.5f * (i % 2 == 0 ? 1 : -1), -0.25f, F(0.2f, length)), new Vector3(i % 2 == 0 ? 1 : -1, F(-0.6f, 0.2f), F(-0.4f, 0.4f)).normalized, F(0.25f, 1.1f), 0.024f, 90f, r);
            for (int i = 0; i < 50; i++) ramp.Lump(i % 3 == 0 ? CityMat.Asphalt : CityMat.Rubble, new Vector3(F(-0.5f, 0.5f) * RampWide, 0.03f, length * Mathf.Sqrt((float)r.NextDouble())), Vector3.one * F(0.06f, 0.24f), Quaternion.Euler(F(0f, 360f), F(0f, 360f), 0f), r, 0.4f);
            _ramp = ramp.Make("Road ramp", H, Host.Look).transform;

            // the rest of the road
            float x0 = RampX + RampWide * 0.5f + 0.1f;
            for (int ix = 0; ix < 2; ix++)
                for (int iz = 0; iz < 3; iz++)
                {
                    float w = (P.x1 - x0) / 2f, d = 7f / 3f;
                    var s = new CityShape();
                    s.Lump(CityMat.Asphalt, Vector3.down * 0.06f, new Vector3(w, 0.12f, d), Quaternion.identity, r, 0.14f);
                    s.Lump(CityMat.Concrete, Vector3.down * 0.30f, new Vector3(w, 0.36f, d), Quaternion.identity, r, 0.2f);
                    for (int i = 0; i < 9; i++) s.Bent(CityMat.MetalRust, new Vector3(F(-0.5f, 0.5f) * w, -0.28f, (i % 2 == 0 ? 0.48f : -0.48f) * d), new Vector3(F(-0.4f, 0.4f), F(-0.5f, 0.3f), i % 2 == 0 ? 1f : -1f).normalized, F(0.2f, 0.9f), 0.024f, 90f, r);
                    Vector3 home = new Vector3(x0 + (ix + 0.5f) * w, 0f, P.z0 + (iz + 0.5f) * d);
                    // they come to rest in the south east corner, out of the way from the ramp to the hall
                    _slabs.Add(new Slab
                    {
                        at = s.Make("Road slab", H, Host.Look).transform, home = home, rest = new Vector3(Mathf.Lerp(home.x, 6.6f, 0.35f) + F(-0.2f, 0.2f), -4.72f + 0.28f * ix + 0.22f * (iz % 2), Mathf.Lerp(home.z, -9.8f, 0.35f)),
                        lies = Quaternion.Euler(F(-17f, 17f), F(-35f, 35f), F(-17f, 17f)), from = F(0f, 0.35f), takes = Mathf.Sqrt(2f * 4.6f / 9.81f)
                    });
                }
            // the torn edge, the pipe that fed the flood, small rubble below
            var rim = new CityShape();
            for (int i = 0; i < 90; i++)
            {
                float u = F(0f, 28f);
                Vector3 p = u < 7f ? new Vector3(P.x0 + u, 0f, P.z0) : u < 14f ? new Vector3(P.x0 + u - 7f, 0f, P.z1) : u < 21f ? new Vector3(P.x0, 0f, P.z0 + u - 14f) : new Vector3(P.x1, 0f, P.z0 + u - 21f);
                Vector3 in_ = (P.Centre - p).normalized;
                if (i % 2 == 0) rim.Lump(i % 4 == 0 ? CityMat.Asphalt : CityMat.Concrete, p + in_ * F(-0.1f, 0.1f) + Vector3.down * F(0.06f, 0.75f), new Vector3(F(0.3f, 0.9f), F(0.1f, 0.35f), F(0.3f, 0.8f)), Quaternion.Euler(F(-12f, 12f), F(0f, 360f), F(-12f, 12f)), r, 0.5f);
                else rim.Bent(CityMat.MetalRust, p + Vector3.down * F(0.15f, 0.8f), (in_ + Vector3.down * F(0f, 0.8f)).normalized, F(0.3f, 1.3f), 0.024f, 80f, r);
            }
            for (int i = 0; i < 110; i++)
            {
                float size = F(0.05f, 0.34f);
                rim.Lump(i % 4 == 0 ? CityMat.Asphalt : CityMat.Rubble, new Vector3(F(P.x0 + 0.2f, P.x1 - 0.1f), -5f + size * 0.2f, F(P.z0 - 1.2f, P.z1)), new Vector3(size, size * 0.6f, size), Quaternion.Euler(F(0f, 360f), F(0f, 360f), 0f), r, 0.45f);
            }
            for (int i = 0; i < 12; i++) { float a0 = i / 12f * Mathf.PI * 2f, a1 = (i + 1) / 12f * Mathf.PI * 2f; rim.Bar(CityMat.MetalRust, new Vector3(P.x1 + 0.2f, -0.55f + 0.24f * Mathf.Sin((a0 + a1) * 0.5f), -9f + 0.24f * Mathf.Cos((a0 + a1) * 0.5f)), new Vector3(P.x1 - 0.9f, -0.55f + 0.24f * Mathf.Sin((a0 + a1) * 0.5f), -9f + 0.24f * Mathf.Cos((a0 + a1) * 0.5f)), 0.13f, 0.03f); }
            _rim = rim.Make("Torn edge", H, Host.Look).transform;
            _rim.gameObject.SetActive(false);

            var water = new CityShape();
            float X = 13.4f, Z = 29.9f;
            water.Plate(CityMat.Flood, new Vector3(-X, 0f, -Z), new Vector3(X, 0f, -Z), new Vector3(X, 0f, Z), new Vector3(-X, 0f, Z), Vector3.up);
            _water = water.Make("Flood", H, Host.Look, false).transform;
            _water.gameObject.SetActive(false);

            var q = Quaternion.LookRotation(FootAt - Head, Vector3.up);
            _solid.Add(CityEventHost.Solid(H, (Head + FootAt) * 0.5f - q * Vector3.up * 0.2f, new Vector3(RampWide, 0.4f, length + 0.1f), q, SurfaceType.Concrete));
            _solid.Add(CityEventHost.Solid(H, new Vector3(6.55f, -4.6f, -9.7f), new Vector3(2.4f, 0.95f, 4.6f), Quaternion.Euler(0f, 8f, 0f), SurfaceType.Concrete));
            _solid.Add(CityEventHost.Block(H, new Vector3(P.Centre.x, 0.1f, P.Centre.z), new Vector3(7f, 0.9f, 7f)));
            _solid.Add(CityEventHost.Block(H, new Vector3(6.55f, -4.4f, -9.7f), new Vector3(2.5f, 1.2f, 4.7f), 8f));
            _solid.Add(CityEventHost.Block(H, new Vector3(RampX, -4f, -11.2f), new Vector3(RampWide + 0.4f, 1.9f, 3.6f)));
            _solid.Add(CityEventHost.Link(H, Head + new Vector3(0f, 0.02f, 0.75f), FootAt + new Vector3(0f, 0.02f, -0.75f), 1.6f));
            Whole_(true);

            for (int k = 0; k < 6; k++)
            {
                int n = k;
                Line.At(0.3f + 2f * k, live =>
                {
                    if (!live) return;
                    LR2StackSounds.Creak(P.Centre + Vector3.up * 0.5f);
                    if (n % 2 == 1) LR2StackSounds.Groan(P.Centre);
                    if (n % 3 == 0) CityEventHost.Siren();
                    CityEventHost.Rumble(P.Centre, 0.10f + 0.03f * n, 45f);
                });
            }
            Line.At(0.1f, live => _cracks.gameObject.SetActive(true));
            Line.At(Warn, live =>
            {
                CityEventHost.Clear(P, -1.5f, Kills(live), null, 0.4f, -5.5f);         // whoever stands under it; on it one falls, and lives
                CityEventHost.Clear(P, 1f, false, null, 0.4f);
                Whole_(false);
                if (!live) return;
                LR2StackSounds.Crash(P.Centre, 1f, 0.8f);
                LR2LevoSounds.Snap(P.Centre, 0.6f);
                CityEventHost.Rumble(P.Centre, 0.6f, 55f);
                Splash(0f);
            });
            Line.At(Warn + 0.35f, live => { foreach (var go in _solid) go.SetActive(true); });
            Line.At(Warn + 1.05f, live =>
            {
                if (!live) return;
                LR2StackSounds.Crash(new Vector3(5f, -4f, -9.5f), 1f, 0.66f);
                LR2LevoSounds.Splash(new Vector3(6f, -3.5f, -9f));
                CityEventHost.Rumble(P.Centre, 0.5f, 45f);
                LR2Fallout.Drop(new LR2Fallout.Blow { at = new Vector3(5f, -4.95f, -9.5f), along = Vector3.forward * 2.4f, push = Vector3.left, kind = LR2Fallout.Kind.Concrete, power = 0.5f, wide = 1.5f, seed = Seed * 4, ownDust = true }, 0f, false, null);
                if (!Replay) GameEvents.RaiseNoise(null, P.Centre, 50f, NoiseType.Explosion, "collapse");
            });
            for (int k = 0; k < 5; k++) Line.At(Warn + 4f + 5f * k, live => { if (live) LR2LevoSounds.Splash(new Vector3(6.5f, -4f, -9f)); });
        }

        private void Whole_(bool whole)
        {
            CityAtmosphere.DrawProbes();
            if (Host.lid != null)
            {
                Host.lid.enabled = whole;
                if (Host.lid.TryGetComponent(out MeshRenderer r)) r.enabled = whole;
            }
            _ramp.gameObject.SetActive(!whole);
            _rim.gameObject.SetActive(!whole);
            _water.gameObject.SetActive(!whole);
            foreach (var s in _slabs) s.at.gameObject.SetActive(!whole);
            if (!whole) _cracks.gameObject.SetActive(false);
        }

        protected override void Reset()
        {
            Whole_(true);
            _cracks.gameObject.SetActive(false);
            foreach (var go in _solid) go.SetActive(false);
        }

        protected override void Pose(float t)
        {
            float u = t - Warn;
            if (u < 0f)
            {
                if (t > 0f && Begun) Jets(t);
                return;
            }
            // it hinges on the north edge
            float k = Mathf.Clamp01(u / Fall), a = 34.6f * k * k;
            if (u > Fall) a += 1.6f * Mathf.Exp(-(u - Fall) / 0.10f) * Mathf.Sin((u - Fall) * 40f);
            _ramp.SetPositionAndRotation(Head, Quaternion.Euler(a, 180f, 0f));
            foreach (var s in _slabs)
            {
                float v = Mathf.Clamp01((u - s.from) / s.takes), w = v * v;
                s.at.SetPositionAndRotation(new Vector3(Mathf.Lerp(s.home.x, s.rest.x, v), Mathf.Lerp(s.home.y, s.rest.y, w), Mathf.Lerp(s.home.z, s.rest.z, v)), Quaternion.Slerp(Quaternion.identity, s.lies, w));
            }
            _water.position = new Vector3(0f, -5f + 0.40f * Mathf.SmoothStep(0f, 1f, (u - 1f) / 34f), 0f);
            if (u < 45f && Time.time > _nextJet)
            {
                // the main empties itself through the broken pipe
                _nextJet = Time.time + 0.06f;
                int i = (int)(t * 16f);
                float much = Mathf.Clamp01((46f - u) / 20f);
                LR2CityDust.Add(new LR2CityDust.Puff
                {
                    from = new Vector3(P.x1 - 0.95f, -0.6f, -9f + R(i, -0.12f, 0.12f)), speed = new Vector3(-R(i + 50, 2f, 3.6f) * much, -0.2f, R(i + 70, -0.4f, 0.4f)), slows = 2f, born = Time.time, life = 1.0f, small = 0.45f, big = 1.35f, grows = 0.6f, sinks = 4.1f, alpha = 0.55f * much + 0.1f,
                    hold = 0.8f, thins = 0.4f, shade = R(i + 90, 0.7f, 0.95f), colour = LR2CityDust.Steam, look = (uint)(i * 7919 + 3)
                });
            }
        }

        private void Jets(float t)
        {
            if (Time.time < _nextJet) return;
            _nextJet = Time.time + 0.055f;
            int i = (int)(t * 18f);
            // steam that is pressed out of the cracks, more and more places
            int places = 2 + (int)(t / 2.2f), w = i % places;
            Vector3 at = new Vector3(R(w * 5 + 1, P.x0 + 0.5f, P.x1 - 0.5f), 0.05f, R(w * 5 + 2, P.z0 + 0.5f, P.z1 - 0.5f));
            LR2CityDust.Add(new LR2CityDust.Puff
            {
                from = at, speed = new Vector3(R(w * 5 + 3, -0.8f, 0.8f), R(w * 5 + 4, 4f, 8.5f), R(w * 5 + 5, -0.8f, 0.8f)), slows = 0.55f, born = Time.time, life = 2.6f, small = 0.3f, big = R(i + 9, 2.2f, 3.8f), grows = 0.9f, rise = 0.8f, alpha = 0.6f, hold = 0.4f, thins = 0.8f,
                shade = 1f, colour = LR2CityDust.Steam, look = (uint)(i * 6151 + 11)
            });
        }

        protected override void Danger(float until) => LR2LevoDanger.Set(new Vector3(P.Centre.x, -2.5f, P.z0 + 1f), new Vector3(P.Centre.x, -2.5f, P.z1 - 1f), 4.2f, until);
        protected override void Dust(float since) { if (since > Warn) Splash(since - Warn); }

        private void Splash(float ago)
        {
            for (int i = 0; i < 40; i++)
            {
                int k = 100 + i;
                bool up = i < 26;
                float a = R(k, 0f, 6.28f);
                LR2CityDust.Add(new LR2CityDust.Puff
                {
                    from = new Vector3(R(k + 30, P.x0 + 1f, P.x1 - 1f), up ? -0.5f : -4f, R(k + 60, P.z0 + 1f, P.z1 - 1f)), speed = up ? new Vector3(Mathf.Cos(a) * 5f, R(k + 90, 1f, 8f), Mathf.Sin(a) * 5f) : new Vector3(Mathf.Cos(a) * 9f, 0.4f, Mathf.Sin(a) * 9f), slows = 0.9f,
                    born = Time.time - ago + (up ? R(k + 200, 0.15f, 1.2f) : 0.75f), life = 16f, small = 1.6f, big = R(k + 120, 4f, 8f), grows = 1.1f, rise = up ? 1.5f : 0.3f, sinks = 0.05f, alpha = 0.72f, hold = 2.4f, thins = 3f, shade = R(k + 150, 0.82f, 1.05f), colour = LR2CityDust.Dirt, look = (uint)(k * 7919 + Seed)
                });
            }
        }
    }

    /// <summary>B: the jib of the tower crane behind the diner. Its root pin shears, it falls across the roof of the diner, breaks over the edge, and its outer
    /// half rests on the east deck: the first way up to that roof. The mast stands.</summary>
    internal sealed partial class CityCrane : CityEvent
    {
        public override string Name => "crane jib";
        public override float Warn => 10f;
        public override float Over => 20f;
        public override string Says => "Crane failure east of the crossing. Keep clear of the deck and the diner.";
        public override Vector3 Place => new Vector3(16.2f, 6.8f, -8f);
        private static CityPlan.Footprint P => CityPlan.Event("B");

        private const float MastTop = 26.25f, Outer = 10.75f, Inner = 13.6f, LandsRoof = 12.45f, LandsDeck = 12.85f, Wide = 1.6f;
        private static readonly Vector3 Mast = new Vector3(33f, 0f, -25f), Deck = new Vector3(16.2f, 5.24f, -2.75f), Edge = new Vector3(16.2f, 8.84f, -13.05f), Root = new Vector3(19.6f, 9.0f, -26.2f);
        private Transform _outer, _inner, _rope;
        private readonly List<GameObject> _solid = new List<GameObject>();

        /// <summary>A piece of jib along +z from the origin: a triangle of tubes, a grating to walk on at its foot.</summary>
        private static CityShape Jib(float length, System.Random r, bool tip)
        {
            var s = new CityShape();
            int n = Mathf.RoundToInt(length / 1.3f);
            float step = length / n, w = Wide * 0.5f, up = 1.35f;
            for (int k = 0; k < n; k++)
            {
                float a = k * step, b = a + step;
                foreach (float x in new[] { -w, w })
                {
                    s.Bar(CityMat.PaintYellow, new Vector3(x, 0f, a), new Vector3(x, 0f, b), 0.12f);
                    // the frame over the grating was torn flat by the fall on one side
                    s.Bar(CityMat.PaintYellow, new Vector3(x, 0f, a), new Vector3(x * 1.25f, -up * 0.75f, a + step * 0.5f), 0.06f);
                    s.Bar(CityMat.PaintYellow, new Vector3(x * 1.25f, -up * 0.75f, a + step * 0.5f), new Vector3(x, 0f, b), 0.06f);
                }
                s.Bar(CityMat.PaintYellow, new Vector3(-w, 0f, a), new Vector3(w, 0f, a), 0.07f);
                s.Bar(CityMat.PaintYellow, new Vector3(-w, -0.02f, a), new Vector3(w, -0.02f, b), 0.05f);
                if (r.NextDouble() > 0.06) s.Box(CityMat.MetalRust, new Vector3(0f, 0.045f, a + step * 0.5f), new Vector3(Wide - 0.16f, 0.03f, step - 0.04f));
            }
            foreach (float x in new[] { -w, w }) s.Bar(CityMat.PaintYellow, new Vector3(x * 1.25f, -up * 0.75f, step * 0.5f), new Vector3(x * 1.25f, -up * 0.75f, length - step * 0.5f), 0.10f);
            if (tip) s.Box(CityMat.MetalDark, new Vector3(0f, -0.2f, length - 0.2f), new Vector3(Wide, 0.5f, 0.35f));
            return s;
        }

        public override void Build()
        {
            var r = new System.Random(4350);
            Transform H = Host.Home;
            // mast, cab, peak and counter jib stand already: the dressing draws them (CityDressing.Crane). The two ropes that hold the jib:
            BuildTears();
            _inner = Jib(Inner, r, false).Make("Jib, inner half", H, Host.Look).transform;
            _outer = Jib(Outer, r, true).Make("Jib, outer half", H, Host.Look).transform;
            var rope = new CityShape();
            rope.Bar(CityMat.MetalDark, Vector3.zero, Vector3.down * 9f, 0.05f);
            rope.Box(CityMat.MetalDark, Vector3.down * 9.3f, new Vector3(0.4f, 0.7f, 0.4f));
            rope.Box(CityMat.MetalRust, Vector3.down * 10.6f, new Vector3(3f, 1.1f, 1.2f), Quaternion.Euler(0f, 20f, 0f));
            _rope = rope.Make("Hook", H, Host.Look).transform;

            // from the edge of the roof to the deck, and lying on the roof
            var q = Quaternion.LookRotation(Deck - Edge, Vector3.up);
            _solid.Add(CityEventHost.Solid(H, (Deck + Edge) * 0.5f + q * new Vector3(0f, -0.09f, 0f), new Vector3(Wide, 0.3f, Vector3.Distance(Deck, Edge) + 0.2f), q, SurfaceType.Metal));
            _solid.Add(CityEventHost.Link(H, new Vector3(16.2f, 5f, -2.1f), new Vector3(16.2f, 8.6f, -13.75f), 0.8f));
            var o = Quaternion.LookRotation(Edge - Root, Vector3.up);
            _solid.Add(CityEventHost.Solid(H, (Root + Edge) * 0.5f + o * new Vector3(0f, -0.2f, -0.8f), new Vector3(Wide + 0.3f, 0.5f, Inner - 1.8f), o, SurfaceType.Metal));

            for (int k = 0; k < 6; k++)
            {
                int n = k;
                Line.At(0.2f + 1.7f * k, live =>
                {
                    if (!live) return;
                    LR2LevoSounds.Groan(new Vector3(27f, 14f, -18f), 0.85f + 0.06f * n);
                    CityEventHost.Sparks(new Vector3(Mast.x - 1.2f, MastTop + 0.8f, Mast.z + 1.2f), 2.5f + 0.5f * n);
                    if (n % 2 == 0) CityEventHost.Siren();
                });
            }
            Line.At(Warn, live =>
            {
                if (!live) return;
                LR2LevoSounds.Snap(new Vector3(26f, 14f, -17f), 0.6f);
                LR2LevoSounds.Groan(new Vector3(24f, 14f, -14f), 0.6f);
                CityEventHost.Sparks(new Vector3(Mast.x - 1.2f, MastTop + 0.8f, Mast.z + 1.2f), 6f);
            });
            foreach (var (at, pitch) in new[] { (Warn - 3.4f, 1.0f), (Warn - 1.5f, 0.8f), (Warn - 0.1f, 0.7f) })
                Line.At(at, live => { if (live) { LR2LevoSounds.Snap(new Vector3(29f, 18f, -20f), pitch); LR2LevoSounds.Groan(new Vector3(27f, 15f, -18f), pitch * 1.7f); CityEventHost.Sparks(new Vector3(Mast.x, MastTop + 5.6f, Mast.z), 3f); } });
            // steel on steel, then steel on stone
            foreach (var (at, pitch) in new[] { (Warn + 0.35f, 1.9f), (Warn + 1.15f, 1.5f), (LandsRoof + 0.12f, 2.1f), (LandsDeck + 0.35f, 1.7f), (LandsDeck + 1.6f, 1.15f) })
                Line.At(at, live => { if (live) { LR2LevoSounds.Groan(Vector3.Lerp(new Vector3(24f, 16f, -16f), Edge, (at - Warn) / 2.5f), pitch); if (at > LandsRoof) CityEventHost.Sparks(Edge, 3.5f, Vector3.forward); } });
            Line.At(LandsRoof + 0.3f, live => { if (live) LR2BreakSounds.Crumble(Edge, 3f, SurfaceType.Concrete); });
            Line.At(LandsRoof, live =>
            {
                CityEventHost.Clear(new CityPlan.Footprint("B roof", 15.2f, -26.6f, 20.8f, -13f), 13f, Kills(live), null, 0f, 8f);
                if (!live) return;
                LR2LevoSounds.Crash(new Vector3(17.5f, 9f, -18f), 1f, 0.8f);
                LR2StackSounds.Crash(new Vector3(17.5f, 9f, -18f), 0.8f, 0.9f);
                CityEventHost.Sparks(Edge, 5f, Vector3.up);
                CityEventHost.Rumble(new Vector3(17f, 5f, -12f), 0.5f, 55f);
                Splash(0, 0f);
            });
            Line.At(LandsDeck, live =>
            {
                CityEventHost.Clear(P, 10f, Kills(live), null, 0f, 4f);
                foreach (var go in _solid) go.SetActive(true);
                if (!live) return;
                LR2LevoSounds.Crash(Deck, 1f, 0.95f);
                CityEventHost.Sparks(Deck, 4f, Vector3.up);
                CityEventHost.Rumble(Deck, 0.6f, 50f);
                Splash(1, 0f);
                if (!Replay) GameEvents.RaiseNoise(null, Deck, 60f, NoiseType.Explosion, "collapse");
            });
            Pose(0f);
        }

        protected override void Reset() { foreach (var go in _solid) go.SetActive(false); }

        /// <summary>The jib before it falls: from the head over the diner, swinging in the storm.</summary>
        private void Hang(float t, out Vector3 root, out Quaternion turn)
        {
            float sway = 3f * Mathf.Sin(Time.time * 0.31f) * (t > 0f ? 0f : 1f);
            float k = Mathf.Clamp01(t / Warn);
            // in the warning the wind takes it: it swings further each time, and its end sinks
            float swing = t > 0f ? 9f * k * Mathf.Sin(t * 1.7f) : sway;
            // each rope that parts lets it down by a jolt
            float J(float at, float by) { float v = t - at; return v < 0f ? 0f : by * (1f - Mathf.Exp(-v / 0.25f) * Mathf.Cos(v * 13f)); }
            turn = Quaternion.Euler(-2.5f + 3.5f * k * k + J(Warn - 3.4f, 1.8f) + J(Warn - 1.5f, 3.7f) + 0.4f * Mathf.Sin(t * 26f) * k, -33.5f + swing, 0f);
            root = new Vector3(Mast.x, MastTop + 1f, Mast.z) + turn * Vector3.forward * 1.3f;
        }

        protected override void Idle() => Pose(0f);

        protected override void Pose(float t)
        {
            Hang(Mathf.Min(t, Warn), out Vector3 root, out Quaternion turn);
            float u = t - Warn;
            PoseTears(t, root, turn);
            if (u <= 0f)
            {
                _inner.SetPositionAndRotation(root, turn);
                _outer.SetPositionAndRotation(root + turn * Vector3.forward * Inner, turn);
                _rope.SetPositionAndRotation(root + turn * new Vector3(0f, -1f, Inner + 5f), Quaternion.Euler(4f * Mathf.Sin(Time.time * 0.9f), 0f, 3f * Mathf.Sin(Time.time * 0.7f)));
                return;
            }
            // the pin shears: the end drops first, then all of it falls; over the edge of the roof it breaks
            float all = LandsRoof - Warn, s = Mathf.Clamp01(u / all), fall = s * s * (0.25f + 0.75f * s);
            Quaternion lies = Quaternion.LookRotation(Edge - Root, Vector3.up), slants = Quaternion.LookRotation(Deck - Edge, Vector3.up);
            var q = Quaternion.Slerp(turn * Quaternion.Euler(26f * Mathf.Sin(Mathf.PI * s), 0f, 14f * Mathf.Sin(Mathf.PI * s)), lies, s * s);
            Vector3 p = Vector3.Lerp(root, Root, Mathf.SmoothStep(0f, 1f, s));
            p.y = Mathf.Lerp(root.y, Root.y, fall);
            if (t > LandsRoof)
            {
                // it bites into the edge, springs up once and grinds on until it is caught
                float v = t - LandsRoof;
                q *= Quaternion.Euler(-3.2f * Mathf.Exp(-v / 0.28f) * Mathf.Abs(Mathf.Sin(v * 10f)), 0f, 1.6f * Mathf.Exp(-v / 0.4f) * Mathf.Sin(v * 19f));
                p -= q * Vector3.forward * (0.55f * Mathf.Exp(-v / 0.45f) * Mathf.Clamp01(1f - v));
            }
            _inner.SetPositionAndRotation(p, q);
            float b = Mathf.Clamp01((t - LandsRoof) / (LandsDeck - LandsRoof));
            var bent = Quaternion.Slerp(q, slants, b * b);
            if (t > LandsDeck) bent *= Quaternion.Euler(1.5f * Mathf.Exp(-(t - LandsDeck) / 0.15f) * Mathf.Sin((t - LandsDeck) * 34f), 0f, 0f);
            _outer.SetPositionAndRotation(p + q * Vector3.forward * Inner, bent);
            _rope.SetPositionAndRotation(Vector3.Lerp(root + turn * new Vector3(0f, -1f, Inner + 5f), new Vector3(14.2f, 10.7f, -9.5f), Mathf.Clamp01(s * 1.15f)) + Vector3.down * (s > 0.86f ? 100f : 0f), Quaternion.identity);
        }

        protected override void Danger(float until)
        {
            LR2LevoDanger.Set(new Vector3(P.Centre.x, 6.5f, P.z0), new Vector3(P.Centre.x, 6.5f, P.z1 + 1.5f), 1.9f, until);
        }

        protected override void Dust(float since) { if (since > LandsRoof) { Splash(0, since - LandsRoof); Splash(1, since - LandsDeck); } }

        private void Splash(int n, float ago)
        {
            Vector3 a = n == 0 ? Root : Deck, b = n == 0 ? Edge : Deck + Vector3.back;
            for (int i = 0; i < 30; i++)
            {
                int k = n * 60 + i;
                float w = R(k, 0f, 6.28f);
                LR2CityDust.Add(new LR2CityDust.Puff
                {
                    from = Vector3.Lerp(a, b, R(k + 11, 0f, 1f)), speed = new Vector3(Mathf.Cos(w) * 6f, 1.5f, Mathf.Sin(w) * 6f), slows = 0.8f, born = Time.time - ago, life = 12f, small = 1.2f, big = R(k + 23, 3.5f, 7f), grows = 0.9f, rise = 0.6f, sinks = 0.15f, alpha = 0.72f, hold = 1.8f, thins = 2.8f,
                    shade = R(k + 31, 0.85f, 1.05f), colour = LR2CityDust.Dirt, look = (uint)(k * 7919 + Seed)
                });
            }
        }
    }
}
