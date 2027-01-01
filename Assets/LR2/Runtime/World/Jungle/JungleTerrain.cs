using LR2.Core;
using Unity.AI.Navigation;
using UnityEngine;

namespace LR2.World.Jungle
{
    /// <summary>
    /// The land of the map (ground, marks, river, hills; see the JungleLand files) and the perimeter PlayerClip.
    /// Ground uses the exact same analytical <see cref="JunglePlan.GroundY"/> heightfield for visuals and physics.
    /// </summary>
    public static class JungleTerrain
    {
        /// <summary>Starts the land's pictures on worker threads; call it first, they are painted while the ruins are built.</summary>
        public static void Paint(JungleContext c)
        {
            // the pictures are kept for the next match; only an editor bake wants them new
            if (c.Editor) JungleLandMaterials.Forget();
            if (!JungleLandMaterials.Painted) { JungleLandMaterials.Prepaint(); JungleLandMarks.Prepaint(); }
            JungleLandCanvas.Ahead();
            JungleLandHorizon.Begin();
        }

        /// <summary>The painted pictures go into the textures of the land's materials; after everything that gives the painters time.</summary>
        public static void Pictures()
        {
            JungleLandCanvas.FillIn();
            LR2LatePictures.Fill();
            Debug.Log($"[LR2] JUNGLE land pictures: waited for the painters {JungleLandCanvas.WaitMs} ms, made textures {JungleLandCanvas.MakeMs} ms");
        }

        public static void Build(JungleContext c)
        {
            var ground = JungleContext.Child(c.Structures, "Ground");
            var clock = System.Diagnostics.Stopwatch.StartNew();
            JungleLandGround.Build(c, ground);
            long a = clock.ElapsedMilliseconds;
            JungleLandMarks.Build(c, ground);
            long b = clock.ElapsedMilliseconds;
            JungleLandRiver.Build(c, ground);
            long d = clock.ElapsedMilliseconds;
            JungleLandHorizon.Build(c, JungleContext.Child(c.Background, "Land"));
            BuildPlayerClip(c);
            long tris = 0;
            int renderers = 0;
            foreach (var root in new[] { ground, c.Background })
                foreach (var f in root.GetComponentsInChildren<MeshFilter>(true))
                {
                    if (f.sharedMesh == null) continue;
                    renderers++;
                    long own = 0;
                    for (int i = 0; i < f.sharedMesh.subMeshCount; i++) own += f.sharedMesh.GetIndexCount(i) / 3;
                    tris += own;
                    if (LR2.Core.LR2RunFlags.HasFlag("-lr2JungleCheck")) Debug.Log($"[LR2] JUNGLE land part {f.name} {own} tris");
                }
            Debug.Log($"[LR2] JUNGLE land: ground {a} ms, marks {b - a} ms, river {d - b} ms, hills {clock.ElapsedMilliseconds - d} ms; {renderers} renderers, {tris} tris");
        }

        private static void BuildPlayerClip(JungleContext c)
        {
            const float High = 16f, Low = -4f;
            var home = JungleContext.Child(c.Structures, "PlayerClip");
            void Wall(Vector3 at, Vector3 size, bool noNav)
            {
                var go = new GameObject("Clip");
                go.transform.SetParent(home, false);
                go.transform.localPosition = at;
                go.layer = LR2Layers.PlayerClip;
                go.AddComponent<BoxCollider>().size = size;
                if (noNav) go.AddComponent<NavMeshModifier>().ignoreFromBuild = true;
            }
            float x = JunglePlan.HalfX, z = JunglePlan.HalfZ, h = High - Low, y = (High + Low) * 0.5f;
            Wall(new Vector3(-x - 0.2f, y, 0f), new Vector3(0.4f, h, z * 2f + 2f), false);
            Wall(new Vector3(x + 0.2f, y, 0f), new Vector3(0.4f, h, z * 2f + 2f), false);
            Wall(new Vector3(0f, y, -z - 0.2f), new Vector3(x * 2f + 2f, h, 0.4f), false);
            Wall(new Vector3(0f, y, z + 0.2f), new Vector3(x * 2f + 2f, h, 0.4f), false);
            Wall(new Vector3(0f, High + 0.2f, 0f), new Vector3(x * 2f + 2f, 0.4f, z * 2f + 2f), true);
        }
    }
}
