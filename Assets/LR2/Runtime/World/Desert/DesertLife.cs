using System.Collections.Generic;
using System.Diagnostics;
using LR2.Combat;
using LR2.Core;
using UnityEngine;
using Debug = UnityEngine.Debug;
using Random = System.Random;

namespace LR2.World.Desert
{
    /// <summary>
    /// Plants, stones, litter and the small things of the whole field and of a ring outside it. Runs after the big things stand:
    /// every place is asked for with the physics scene, so it fits whatever was built there. All draws come from seeded generators.
    /// </summary>
    public sealed partial class DesertLife
    {
        private const float HalfX = DesertPlan.HalfX, HalfZ = DesertPlan.HalfZ;
        private readonly DesertContext _c;
        private readonly Transform _home, _cols;
        private readonly LifeBins _bins = new LifeBins();
        private readonly DesertLifeRun _run;
        private readonly int _mask = LR2Layers.ToMask(LR2Layers.Default, LR2Layers.Obstacle);
        private readonly List<Vector2> _keep = new List<Vector2>();
        private Random _r;
        private int _palms, _rocks, _crates, _plants;

        private DesertLife(DesertContext c)
        {
            _c = c;
            _home = DesertContext.Child(c.Props, "DesertLife");
            _cols = DesertContext.Child(_home, "LifeColliders");
            if (!c.Editor) _run = _home.gameObject.AddComponent<DesertLifeRun>();
            foreach (var set in new[] { DesertPlan.TeamA, DesertPlan.BackA, DesertPlan.TeamB, DesertPlan.BackB, DesertPlan.Duel, DesertPlan.Ffa, DesertPlan.Flags, DesertPlan.Crates, DesertPlan.GrenadeStations, DesertPlan.Drops })
                foreach (var p in set) _keep.Add(new Vector2(p.x, p.z));
            foreach (var l in DesertPlan.Lamps) _keep.Add(new Vector2(l.at.x, l.at.z));
        }

        public static void Build(DesertContext c)
        {
            // for measuring: a picture run with a view called "nolife" builds the map without any of this
            if (LR2RunFlags.Text("-lr2QaViews", "").Contains("nolife")) return;
            var clock = Stopwatch.StartNew();
            DesertLifeMaterials.Forget();
            DesertLifeGround.Forget();
            Physics.SyncTransforms();
            var life = new DesertLife(c);
            life.Run();
            life.Step("finish", () => life._bins.Finish(c, life._home, life._run));
            Debug.Log($"[LR2] DESERT life: {life._rocks} stones, {life._palms} palms, {life._plants} plants, {life._crates} crates; triangles litter {life._bins.Triangles[0]}, field {life._bins.Triangles[1]}, outside {life._bins.Triangles[2]}; {life._bins.Renderers} renderers; {clock.ElapsedMilliseconds} ms;{life._steps}");
            var by = new System.Text.StringBuilder("[LR2] DESERT life by layer and surface, ktris:");
            foreach (var kv in life._bins.ByMat) by.Append(' ').Append(kv.Key.Item1).Append('/').Append(kv.Key.Item2).Append(' ').Append(kv.Value / 1000);
            Debug.Log(by.ToString());
        }

        private void Run()
        {
            Step("shapes", Prototypes);
            Step("boulders", Boulders);
            Step("crates", Crates);
            Step("palms", Palms);
            Step("rocks", RockGroups);
            Step("pieces", SetPieces);
            Step("fence", Fence);
            Step("walls", WallFeet);
            Step("open", OpenGround);
            Step("bed", Riverbed);
            Step("gravel", Gravel);
            Step("litter", Litter);
            Step("marks", Marks);
            Step("cables", Cables);
            Step("weeds", Weeds);
            Step("outside", Outside);
        }

        private readonly System.Text.StringBuilder _steps = new System.Text.StringBuilder();

        /// <summary>One part of the work, with what it cost, for the log of a check run.</summary>
        private void Step(string name, System.Action part)
        {
            var clock = Stopwatch.StartNew();
            long before = _bins.Triangles[0] + _bins.Triangles[1] + _bins.Triangles[2];
            part();
            _steps.Append(' ').Append(name).Append(' ').Append(clock.ElapsedMilliseconds).Append("ms/").Append((_bins.Triangles[0] + _bins.Triangles[1] + _bins.Triangles[2] - before) / 1000).Append('k');
        }

        // ------------------------------------------------------------------------------------------------ places

        private void Seed(string part) => _r = _c.Rng("desert life " + part);
        private float R(float a, float b) => a + (b - a) * (float)_r.NextDouble();
        private bool Chance(float p) => _r.NextDouble() < p;
        private T Pick<T>(T[] a) => a[_r.Next(a.Length)];
        private static bool Inside(float x, float z) => Mathf.Abs(x) <= HalfX && Mathf.Abs(z) <= HalfZ;

        /// <summary>The bare ground at a point, or false when something stands there or the top there is no ground (roof, deck).</summary>
        private bool Ground(float x, float z, out Vector3 p, out Vector3 up)
        {
            float g = DesertPlan.GroundY(x, z);
            p = new Vector3(x, g, z); up = Vector3.up;
            if (!Inside(x, z)) return !Physics.CheckSphere(p + Vector3.up * 1.2f, 0.7f, _mask);
            if (!Physics.Raycast(new Vector3(x, g + 1.7f, z), Vector3.down, out var hit, 3.2f, _mask)) return false;
            if (Mathf.Abs(hit.point.y - g) > 0.3f) return false;
            p = hit.point; up = hit.normal;
            return true;
        }

        private bool Free(Vector3 p, float radius) => !Physics.CheckSphere(p + Vector3.up * (radius + 0.14f), radius, _mask);

        /// <summary>Away from spawns, flags, crates and drops: they stay free and reachable.</summary>
        private bool Clear(Vector3 p, float radius)
        {
            float d = radius + 1.5f;
            foreach (var k in _keep) if ((k.x - p.x) * (k.x - p.x) + (k.y - p.z) * (k.y - p.z) < d * d) return false;
            return true;
        }

        /// <summary>Free ground at the place or near it, for a thing with a footprint of this radius.</summary>
        private bool Spot(float x, float z, float radius, bool solid, out Vector3 p, out Vector3 up)
        {
            for (int i = 0; i < 14; i++)
            {
                float a = i * 2.4f, k = i == 0 ? 0f : 0.35f + i * 0.17f;
                if (Ground(x + Mathf.Cos(a) * k, z + Mathf.Sin(a) * k, out p, out up) && Free(p, radius) && (!solid || Clear(p, radius) && !Passage(p))) return true;
            }
            p = default; up = Vector3.up;
            return false;
        }

        /// <summary>Walls close on two opposite sides: a doorway or a passage, where nothing solid may stand.</summary>
        private bool Passage(Vector3 p)
        {
            Vector3 at = p + Vector3.up * 0.9f;
            for (int i = 0; i < 4; i++)
            {
                var d = new Vector3(Mathf.Sin(i * Mathf.PI / 4f), 0f, Mathf.Cos(i * Mathf.PI / 4f));
                if (Physics.Raycast(at, d, 1.2f, _mask) && Physics.Raycast(at, -d, 1.2f, _mask)) return true;
            }
            return false;
        }

        /// <summary>The foot of the nearest upright face within reach.</summary>
        private bool Wall(Vector3 p, float reach, out Vector3 foot, out Vector3 normal)
        {
            float best = reach;
            foot = p; normal = Vector3.forward;
            bool found = false;
            for (int i = 0; i < 8; i++)
            {
                var d = new Vector3(Mathf.Sin(i * Mathf.PI / 4f), 0f, Mathf.Cos(i * Mathf.PI / 4f));
                if (!Physics.Raycast(p + Vector3.up * 0.28f, d, out var hit, best, _mask) || Mathf.Abs(hit.normal.y) > 0.4f) continue;
                best = hit.distance; found = true;
                normal = new Vector3(hit.normal.x, 0f, hit.normal.z).normalized;
                foot = new Vector3(hit.point.x, p.y, hit.point.z);
            }
            if (!found) return false;
            foot.y = DesertPlan.GroundY(foot.x + normal.x * 0.2f, foot.z + normal.z * 0.2f);
            return true;
        }

        private static Quaternion Lie(Vector3 up, float yaw) => Quaternion.FromToRotation(Vector3.up, up) * Quaternion.Euler(0f, yaw, 0f);

        private void Put(int layer, LifeMat m, LifeShape s, Vector3 at, Vector3 up, float yaw, float scale = 1f) =>
            _bins.Add(layer, m, s, at, Lie(up, yaw), Vector3.one * scale);

        private void Box(string name, Vector3 centre, Vector3 size, Quaternion turn, SurfaceType s) =>
            _c.Solid(_cols, name, centre, size, turn, s, null);
    }
}
