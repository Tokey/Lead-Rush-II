using System.Diagnostics;
using LR2.Core;
using UnityEngine;
using Debug = UnityEngine.Debug;

namespace LR2.World.Jungle
{
    /// <summary>
    /// Everything on the map that people made: the temple ruin in the west, the broken bridge in the middle, the landing ground with
    /// the plane wreck, hut and mast, the camps. Built by <see cref="Ruin"/> (the JungleRuin*.cs files), merged by material.
    /// </summary>
    public static class JungleStructures
    {
        private static Ruin s_ruin;
        private static Transform s_home;

        /// <summary>The ruins are shaped on another thread while the ground is made; <see cref="Build"/> puts them up.</summary>
        public static void Begin(JungleContext c)
        {
            var home = s_home = JungleContext.Child(c.Structures, "Ruin");
            var homes = new System.Collections.Generic.Dictionary<string, Transform>();
            foreach (string part in new[] { "Temple", "Bridge", "Strip", "Plane", "Camps", "Stores", "Vehicles", "Blockers", "Screens" }) homes[part] = JungleContext.Child(home, part);
            var r = s_ruin = new Ruin(c);
            LR2Later.Start("ruin", () => Shape(r, homes));
        }

        private static void Shape(Ruin r, System.Collections.Generic.Dictionary<string, Transform> homes)
        {
            var clock = Stopwatch.StartNew();
            void Part(string name, System.Action build)
            {
                r.Home = homes[name];
                long t0 = clock.ElapsedMilliseconds;
                int before = r.K.Triangles;
                build();
                Debug.Log($"[LR2] JUNGLE ruin {name}: {r.K.Triangles - before} tris, {clock.ElapsedMilliseconds - t0} ms");
            }
            Part("Temple", () => { r.Temple(); r.PassageDress(); });
            Part("Bridge", () => { r.Bridge(); r.BridgeBreaks(); });
            Part("Strip", () => { r.Strip(); r.HutFill(); });
            Part("Plane", () => { r.Plane(); r.WreckMess(); });
            Part("Camps", () => { r.Camps(); r.CampGear(); });
            Part("Stores", r.Stores);
            Part("Vehicles", r.Vehicles);
            Part("Blockers", r.Blockers);
            Part("Screens", r.Screens);
        }

        public static void Build(JungleContext c)
        {
            var clock = Stopwatch.StartNew();
            long waited = LR2Later.Finish("ruin");
            var r = s_ruin;
            var home = s_home;
            s_ruin = null; s_home = null;
            r.K.Finish(c, home);
            NoWalk(c, new Vector3(-30.5f, JunglePlan.TempleSanctumY + 4.9f, 14.2f), new Vector3(5.6f, 3.2f, 7.2f));
            NoWalk(c, new Vector3(39.5f, 5.9f, -16f), new Vector3(9.5f, 1.6f, 12.5f));
            if (LR2RunFlags.HasFlag("-lr2JungleCheck")) home.gameObject.AddComponent<JungleRuinCheck>();
            Debug.Log($"[LR2] JUNGLE ruin built: {r.K.Triangles} tris, {r.K.Renderers} merged renderers, {clock.ElapsedMilliseconds} ms (waited {waited})");
        }

        // no walking on roofs that nothing leads to
        private static void NoWalk(JungleContext c, Vector3 at, Vector3 size)
        {
            var go = JungleContext.Child(c.Gameplay, "NoWalk").gameObject;
            go.transform.position = at;
            var v = go.AddComponent<Unity.AI.Navigation.NavMeshModifierVolume>();
            v.center = Vector3.zero;
            v.size = size;
            v.area = 1;
        }
    }
}
