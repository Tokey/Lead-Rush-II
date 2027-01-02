using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using LR2.Combat;
using LR2.FX;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.HighDefinition;

namespace LR2.World.Desert
{
    /// <summary>What the parts of the oil field build with: colliders at once (main thread), geometry as jobs that run side by side.</summary>
    internal sealed class OilSite
    {
        public readonly DesertContext C;
        public readonly Transform Home;
        public readonly List<DesertOilPump.Jack> Jacks = new List<DesertOilPump.Jack>();
        public Vector3 SmokeAt;

        private readonly List<(string name, Action<OilPen, System.Random> draw)> _jobs = new List<(string, Action<OilPen, System.Random>)>();

        public OilSite(DesertContext c, Transform home) { C = c; Home = home; }

        public static float G(float x, float z) => DesertPlan.GroundY(x, z);
        public static Vector3 On(float x, float z, float up = 0f) => new Vector3(x, DesertPlan.GroundY(x, z) + up, z);
        public static float R(System.Random r, float a, float b) => a + (float)r.NextDouble() * (b - a);

        public void Draw(string name, Action<OilPen, System.Random> draw) => _jobs.Add((name, draw));

        public BoxCollider Block(string name, Vector3 centre, Vector3 size, SurfaceType s = SurfaceType.Metal) =>
            C.Solid(Home, name, centre, size, Quaternion.identity, s, null);

        public BoxCollider Block(string name, Vector3 centre, Vector3 size, Quaternion turn, SurfaceType s = SurfaceType.Metal) =>
            C.Solid(Home, name, centre, size, turn, s, null);

        /// <summary>A round thing as four crossed boxes, so nothing stops a round where there is only air.</summary>
        public void Round(string name, Vector3 foot, float r, float h, SurfaceType s = SurfaceType.Metal)
        {
            for (int i = 0; i < 4; i++)
                Block(name, foot + Vector3.up * (h * 0.5f), new Vector3(r * 1.848f, h, r * 0.765f), Quaternion.Euler(0f, i * 45f, 0f), s);
        }

        /// <summary>A collider round a straight bar from a to b.</summary>
        public void Beam(string name, Vector3 a, Vector3 b, float thick, SurfaceType s = SurfaceType.Metal) =>
            Block(name, (a + b) * 0.5f, new Vector3(thick, (b - a).magnitude, thick), Quaternion.FromToRotation(Vector3.up, (b - a).normalized), s);

        /// <summary>Sand blown against the foot of a wall from a to b, lying out towards <paramref name="outward"/>.</summary>
        public void Drift(Vector3 a, Vector3 b, Vector3 outward, float wide, float high, int seed)
        {
            var rng = new System.Random(seed);
            Vector3 d = b - a;
            float len = d.magnitude;
            d /= len;
            outward = Vector3.ProjectOnPlane(outward, Vector3.up).normalized;
            int n = Mathf.Max(3, Mathf.CeilToInt(len / 0.8f));
            var v = new List<Vector3>(); var uv = new List<Vector2>(); var nn = new List<Vector3>(); var t = new List<int>();
            for (int i = 0; i <= n; i++)
            {
                float f = i / (float)n, end = Mathf.Clamp01(Mathf.Min(f, 1f - f) * 4f);
                float h = high * end * R(rng, 0.55f, 1.25f), w = wide * (0.35f + 0.65f * end) * R(rng, 0.7f, 1.3f);
                Vector3 p = a + d * (len * f);
                for (int k = 0; k < 4; k++)
                {
                    float o = k == 0 ? -0.04f : k == 1 ? w * 0.3f : k == 2 ? w * 0.65f : w;
                    float up = k == 0 ? h : k == 1 ? h * 0.52f : k == 2 ? h * 0.18f : -0.04f;
                    Vector3 q = p + outward * o;
                    q.y = G(q.x, q.z) + up;
                    v.Add(q); uv.Add(new Vector2(q.x, q.z));
                    nn.Add((Vector3.up + outward * (high / Mathf.Max(0.1f, wide)) * 0.8f).normalized);
                }
            }
            bool flip = Vector3.Dot(Vector3.Cross(d, outward), Vector3.up) > 0f;
            for (int i = 0; i < n; i++)
                for (int k = 0; k < 3; k++)
                {
                    int i0 = i * 4 + k, i1 = i0 + 4, i2 = i0 + 1, i3 = i1 + 1;
                    if (flip) { t.Add(i0); t.Add(i1); t.Add(i2); t.Add(i2); t.Add(i1); t.Add(i3); }
                    else { t.Add(i0); t.Add(i2); t.Add(i1); t.Add(i2); t.Add(i3); t.Add(i1); }
                }
            C.DrawRaw(DesertMat.SandPacked, v, nn, uv, t);
        }

        /// <summary>Oil or soot on the ground.</summary>
        public void Stain(Vector3 at, float big, float turn)
        {
            var lib = LR2FxLibrary.Instance;
            if (lib == null || lib.fuelScorch == null) return;
            var go = DesertContext.Child(Home, "Stain").gameObject;
            go.SetActive(false);        // a decal that wakes without its material complains in the log
            go.transform.SetPositionAndRotation(at + Vector3.up * 0.15f, Quaternion.Euler(90f, turn, 0f));
            var dp = go.AddComponent<DecalProjector>();
            dp.material = lib.fuelScorch;
            dp.size = new Vector3(big, big, 0.6f);
            dp.drawDistance = 60f;
            go.SetActive(true);
        }

        public void Lamp(Vector3 at, float range, float candela)
        {
            var go = DesertContext.Child(Home, "OilLamp").gameObject;
            go.transform.position = at;
            var l = go.AddComponent<Light>();
            l.type = LightType.Point;
            l.color = new Color(1f, 0.72f, 0.36f);
            l.range = range;
            l.shadows = LightShadows.None;
            var hd = go.AddComponent<HDAdditionalLightData>();
            hd.fadeDistance = 40f;
            hd.volumetricDimmer = 0.05f;
            l.lightUnit = LightUnit.Candela;
            l.intensity = candela;
        }

        private System.Threading.Tasks.Task<OilPen[]> _drawing;

        /// <summary>The drawing is plain arithmetic: it runs beside the rest of the build; <see cref="Finish"/> makes the meshes.</summary>
        public void Draw()
        {
            _ = DesertPlan.Grid;
            _drawing = System.Threading.Tasks.Task.Run(() =>
            {
                var pens = new OilPen[_jobs.Count];
                Parallel.For(0, _jobs.Count, i =>
                {
                    var pen = new OilPen();
                    _jobs[i].draw(pen, C.Rng("oil " + _jobs[i].name));
                    pens[i] = pen;
                });
                return pens;
            });
        }

        public void Finish()
        {
            OilEmit.Field(C, Home, new List<OilPen>(_drawing.Result));
            var motion = Home.gameObject.AddComponent<DesertOilPump>();
            motion.jacks = Jacks.ToArray();
            motion.smokeAt = SmokeAt;
        }
    }
}
