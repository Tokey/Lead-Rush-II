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
        public static void Build(JungleContext c)
        {
            var clock = Stopwatch.StartNew();
            var r = new Ruin(c);
            var home = JungleContext.Child(c.Structures, "Ruin");
            void Part(string name, System.Action build)
            {
                r.Home = JungleContext.Child(home, name);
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
            r.K.Finish(c, home);
            NoWalk(c, new Vector3(-30.5f, JunglePlan.TempleSanctumY + 4.9f, 14.2f), new Vector3(5.6f, 3.2f, 7.2f));
            NoWalk(c, new Vector3(39.5f, 5.9f, -16f), new Vector3(9.5f, 1.6f, 12.5f));
            if (LR2RunFlags.HasFlag("-lr2JungleCheck")) home.gameObject.AddComponent<JungleRuinCheck>();
            Debug.Log($"[LR2] JUNGLE ruin built: {r.K.Triangles} tris, {r.K.Renderers} merged renderers, {clock.ElapsedMilliseconds} ms");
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
