using System.Diagnostics;
using LR2.Combat;
using UnityEngine;
using Debug = UnityEngine.Debug;

namespace LR2.World.Desert
{
    /// <summary>
    /// The land lane of the desert: the riverbed with its rocks, fallen footbridge, wrecks, pipes and culvert, and everything that stands
    /// beyond the field (mesas, the old quarters, the refinery, pylons, the lost convoy, smoke).
    /// </summary>
    public static class DesertLand
    {
        public static int Solids, Renderers, Tris;

        /// <summary>The plain stand-ins of the draft that the land replaces: the box culvert.</summary>
        public static bool Owns(Transform parent, string name) =>
            parent != null && (parent.name == "CulvertBridge" || name.StartsWith("SandstoneRock_") || name == "BurntPickup_Culvert");

        /// <summary>... its ball rocks, its four sided derricks and the box wreck inside the culvert.</summary>
        public static bool Owns(DesertMat m, Mesh mesh, Matrix4x4 at)
        {
            if (mesh == null) return false;
            float x = at.m03, y = at.m13, z = at.m23;
            if (m == DesertMat.Sandstone && mesh.name == "desert rock" && mesh.bounds.extents.x > 1f) return true;
            if (m == DesertMat.SteelRust && mesh.name == "desert cyl" && Mathf.Abs(x) > 60f && mesh.bounds.extents.y > 8f) return true;
            return y < -0.3f && x > -5f && x < 1.2f && z > -2.2f && z < 4.2f && (m == DesertMat.BurntMetal || m == DesertMat.SteelRust || m == DesertMat.Rubber);
        }

        public static void Build(DesertContext c)
        {
            var clock = Stopwatch.StartNew();
            long waited = LR2Later.Finish("culvert") + LR2Later.Finish("bed") + LR2Later.Finish("war");
            if (LR2.Core.LR2RunFlags.HasFlag("-lr2DesertCheck")) { c.Cook.Flush(); CheckPlaces(); }
            Debug.Log($"[LR2] DESERT land bed and war {clock.ElapsedMilliseconds} ms (waited {waited}) {Tris} tris, {Renderers} renderers, {Solids} solids");
        }

        private static System.Threading.Tasks.Task<System.Action<DesertContext, Transform>[]> s_far;

        /// <summary>What is only seen beyond the field has no colliders: shaped beside the build, made in <see cref="Finish"/>.</summary>
        public static void Begin(DesertContext c)
        {
            Solids = Renderers = Tris = 0;
            _ = DesertPlan.Grid;
            Transform bed = DesertContext.Child(c.Structures, "LandBed"), culvert = DesertContext.Child(c.Structures, "LandCulvert"), war = DesertContext.Child(c.Structures, "WarFill");
            LR2Later.Start("culvert", () => DesertLandCulvert.Build(c, culvert));
            LR2Later.Start("bed", () => DesertLandBed.Build(c, bed));
            LR2Later.Start("war", () => DesertWarFill.Build(c, war));
            s_far = System.Threading.Tasks.Task.Run(() => new[] { DesertLandHorizon.Shape(c), DesertLandTown.Shape(c), DesertLandIndustry.Shape(c) });
        }

        public static void Abort() { s_far = null; LR2Later.Abort(); }

        public static void Finish(DesertContext c)
        {
            if (s_far == null) return;
            var clock = Stopwatch.StartNew();
            var made = s_far.Result;
            s_far = null;
            long waited = clock.ElapsedMilliseconds;
            var far = DesertContext.Child(c.Background, "LandFar");
            foreach (var make in made) make(c, far);
            Debug.Log($"[LR2] DESERT land far: waited {waited} ms, made {clock.ElapsedMilliseconds - waited} ms; land in all {Tris} tris, {Renderers} renderers");
        }

        /// <summary>-lr2DesertCheck: nothing of the land within 1.5 m of a spawn, flag, crate, station or drop.</summary>
        private static void CheckPlaces()
        {
            Physics.SyncTransforms();
            int bad = 0, seen = 0;
            foreach (var list in new[] { DesertPlan.TeamA, DesertPlan.BackA, DesertPlan.TeamB, DesertPlan.BackB, DesertPlan.Duel, DesertPlan.Ffa, DesertPlan.Flags, DesertPlan.Crates, DesertPlan.GrenadeStations, DesertPlan.Drops })
                foreach (var p in list)
                {
                    float y = p.y > 0.1f || p.y < -0.5f ? p.y : DesertPlan.GroundY(p.x, p.z);
                    seen++;
                    foreach (var col in Physics.OverlapBox(new Vector3(p.x, y + 1.1f, p.z), new Vector3(1.5f, 0.7f, 1.5f)))
                        if (col.name.StartsWith("Land")) { bad++; Debug.LogWarning($"[LR2] DESERT CHECK BAD land too near {p} at {col.bounds.center}"); break; }
                }
            if (bad == 0) Debug.Log($"[LR2] DESERT CHECK ok land keeps clear of {seen} places");
        }

        /// <summary>A concrete or steel box that is only felt: what is seen is built beside it.</summary>
        public static void Box(Transform home, Vector3 at, Vector3 size, Quaternion q, SurfaceType s) => LR2Later.Do(() => MakeBox(home, at, size, q, s));

        private static void MakeBox(Transform home, Vector3 at, Vector3 size, Quaternion q, SurfaceType s)
        {
            var go = new GameObject("LandBox");
            go.transform.SetParent(home, false);
            go.transform.SetPositionAndRotation(at, q);
            go.layer = LR2.Core.LR2Layers.Default;
            go.AddComponent<BoxCollider>().size = size;
            go.AddComponent<SurfaceIdentifier>().surface = s;
            Solids++;
        }
    }
}
