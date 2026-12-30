using System.Collections;
using System.Collections.Generic;
using LR2.Core;
using LR2.World.City;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace LR2.World
{
    public static partial class LR2Places
    {
        /// <summary>B426: the marks of the war on the floors and walls of Manhattan, with the tools of the other maps. The walls come from the plan, not
        /// from a search by name. The map is built after <see cref="OnMapLoaded"/>, so its dressing calls this. <c>-lr2NoWar</c>, <c>-lr2NoWarGround</c>
        /// and <c>-lr2NoWarWalls</c> work here too.</summary>
        internal static void CityGround(Scene scene)
        {
            if (!Enabled || SystemInfo.graphicsDeviceType == UnityEngine.Rendering.GraphicsDeviceType.Null || !Part("-lr2NoWar")) return;
            WarArt.City = true;
            var go = new GameObject("[LR2 Places]");
            SceneManager.MoveGameObjectToScene(go, scene);
            var run = go.AddComponent<Runner>();       // owns what is made; its own list of steps is for the other maps
            run.enabled = false;
            go.AddComponent<CityMarks>().run = run;
        }

        /// <summary>Floor that gets no marks: the way down to the station, and the piece of road an event takes away. Null on every other map.</summary>
        private static System.Func<Vector3, bool> s_shun;

        private sealed class CityMarks : MonoBehaviour
        {
            private void OnDestroy() { s_shun = null; WarArt.City = false; }
            internal Runner run;

            private IEnumerator Start()
            {
                for (int i = 0; i < 4; i++) yield return null;
                var clock = System.Diagnostics.Stopwatch.StartNew();
                double busy = 0, longest = 0;
                var map = new Scene_(gameObject.scene, run);
                s_faces = Faces();
                s_facesOf = map.home;
                s_shun = p => !CityDressing.Open(p.x, p.z);
                var war = WarFor(map);
                if (war == null) yield break;
                // a street fought over: concrete dust, soot, glass, paper, water in the ruts
                war.mix = new WarMix { craters = 1.1f, stars = 1.2f, mud = 0.5f, oil = 1.2f, tyres = 1.6f, ash = 1.4f, water = 1.5f, glass = 1.8f, paper = 1.6f, salt = 0f, sand = 0f, rust = 0.4f, black = 1.8f,
                    dust = 1.6f, brick = 1.4f, lime = 0.9f, weeds = 0.2f, green = 0.1f, blue = 0.1f, damp = 1.2f };
                if (Part("-lr2NoWarGround")) map.later.Add(new WarFloor(map, war, new System.Random(WallBreach.StableHash("LR2_Manhattan war ground"))).Survey);
                if (Part("-lr2NoWarWalls")) map.later.Add(new WarWaller(map, war, new System.Random(WallBreach.StableHash("LR2_Manhattan war walls"))).Work);
                for (int i = 0; i < map.later.Count; i++)
                {
                    clock.Restart();
                    try { map.later[i](); }
                    catch (System.Exception e) { Debug.LogWarning("[LR2] Places of the city failed: " + e); }
                    busy += clock.Elapsed.TotalMilliseconds;
                    longest = System.Math.Max(longest, clock.Elapsed.TotalMilliseconds);
                    yield return null;
                }
                map.later.Clear();
                map.bake.Run(map);
                Debug.Log($"[LR2] Places (LR2_Manhattan): {s_faces?.Count ?? 0} faces, {busy:F0} ms in all, longest frame {longest:F0} ms");
            }

            private static List<WarFace> Faces()
            {
                var faces = new List<WarFace>(2048);
                foreach (var b in CityPlan.Solids)
                {
                    if (b.kind != CityPlan.Kind.Wall && b.kind != CityPlan.Kind.Edge && b.kind != CityPlan.Kind.Pier || CityDressing.Owns(b.name) || CityArchitecture.Draws(b.name)) continue;
                    Vector3 s = b.Size, c = b.Centre;
                    if (s.y < 0.8f || Mathf.Max(s.x, s.z) < 0.7f || b.min.y > 6f) continue;
                    for (int side = 0; side < 4; side++)
                    {
                        Vector3 n = side == 0 ? Vector3.forward : side == 1 ? Vector3.back : side == 2 ? Vector3.right : Vector3.left;
                        float wide = side < 2 ? s.x : s.z;
                        if (wide < 0.7f) continue;
                        var f = new WarFace { normal = n, right = Vector3.Cross(Vector3.up, -n), wide = wide, bottom = b.min.y, top = b.max.y, mid = c + n * ((side < 2 ? s.z : s.x) * 0.5f) };
                        if (Mathf.Abs(f.mid.x) > CityPlan.HalfX - 0.1f || Mathf.Abs(f.mid.z) > CityPlan.HalfZ - 0.1f) continue;
                        var probe = new Vector3(f.mid.x, f.bottom + 0.5f, f.mid.z) + n * 0.25f;
                        f.floor = Physics.Raycast(probe, Vector3.down, out var hit, 4.5f, LR2Layers.GroundMask, QueryTriggerInteraction.Ignore) ? hit.point.y : f.bottom;
                        f.lintel = f.bottom - f.floor > 1.4f;
                        f.floor = f.lintel ? f.floor : Mathf.Max(f.floor, f.bottom);
                        if (f.top - f.floor >= 0.6f) faces.Add(f);
                    }
                }
                return faces;
            }
        }
    }
}
