using System.Collections.Generic;
using UnityEngine;

namespace LR2.World.Detail
{
    /// <summary>A CC0 model of Poly Haven as it was cut and reduced for this game. The numbers are those of the file in Props/CC0, in
    /// metres; the importer compares them with what Unity makes of it. Where the origin is: wall models in the middle of their back, +z
    /// out of the wall; shutters and the ladder at the foot of their back; hanging ones at the top; the rest in the middle of the foot.</summary>
    public sealed class DetailModel
    {
        public string Id, Source;
        public Vector3 Min, Max;
        /// <summary>At level 0.</summary>
        public int Triangles;
        /// <summary>Far levels that keep their shape; the file may hold more.</summary>
        public int Levels = 5;
        /// <summary>One closed body: Unity makes the levels (generateMeshLods). Else they come with the file, because Unity's reduction drops
        /// loose parts such as grilles, bolts and wires.</summary>
        public bool Whole;
        /// <summary>Largest side of the colour and normal pictures; the mask has half.</summary>
        public int Texture = 512;
        /// <summary>What the colour is multiplied with: new white paint turns grey, print turns pale.</summary>
        public Vector3 Tint = new Vector3(0.8f, 0.79f, 0.77f);
        /// <summary>Most smoothness that the mask may give.</summary>
        public float Smooth = 0.5f;
        /// <summary>Second material, for models that have two.</summary>
        public bool Two;
        public Vector3 Size => Max - Min;
        /// <summary>Distance at which level 1 begins; each further level at double.</summary>
        public float First { get { float r = Size.magnitude * 0.5f; return r > 2.5f ? 9f : r > 1f ? 7f : r > 0.4f ? 5f : 4f; } }

        /// <summary>Unity takes level = slope * log2(1 / part of the screen height) + bias. This gives level 1 at First (PixelsPerRadian as in
        /// <see cref="DetailLod"/>).</summary>
        public static readonly DetailModel[] All =
        {
            new DetailModel { Id = "aircon", Source = "exterior_aircon_unit", Min = V(-0.400f, -0.464f, 0f), Max = V(0.400f, 0.464f, 0.374f), Triangles = 3600, Texture = 2048 },
            new DetailModel { Id = "powerbox", Source = "power_box_01", Min = V(-0.173f, -0.252f, 0f), Max = V(0.173f, 0.252f, 0.107f), Triangles = 1300, Tint = new Vector3(0.60f, 0.60f, 0.55f), Smooth = 0.42f },
            new DetailModel { Id = "crane", Source = "overhead_crane", Min = V(-6.113f, -5.132f, -1.076f), Max = V(6.113f, 0f, 1.067f), Triangles = 10000, Texture = 1024, Two = true },
            new DetailModel { Id = "shutwin", Source = "rollershutter_window_01", Min = V(-1.05f, 0f, 0f), Max = V(1.05f, 1.851f, 0.300f), Triangles = 552, Texture = 1024, Tint = new Vector3(0.40f, 0.43f, 0.42f), Smooth = 0.42f },
            new DetailModel { Id = "shutdoor", Source = "rollershutter_door", Min = V(-0.54f, 0f, 0f), Max = V(0.54f, 2.400f, 0.255f), Triangles = 552, Texture = 1024, Tint = new Vector3(0.45f, 0.44f, 0.40f), Smooth = 0.42f },
            new DetailModel { Id = "ladder", Source = "modular_fire_escape", Min = V(-0.388f, 0f, 0f), Max = V(0.388f, 3.998f, 0.053f), Triangles = 428, Levels = 2 },
            new DetailModel { Id = "valverun", Source = "modular_industrial_pipes_01", Min = V(-2.595f, -0.133f, 0f), Max = V(2.595f, 0.133f, 0.531f), Triangles = 3399, Levels = 4, Two = true },
            new DetailModel { Id = "flood", Source = "flood_lights", Min = V(-0.137f, -0.090f, 0f), Max = V(0.137f, 0.090f, 0.280f), Triangles = 1500 },
            new DetailModel { Id = "duct", Source = "modular_airduct_circular_01", Min = V(-3.626f, -1.323f, -0.269f), Max = V(3.626f, 0f, 0.269f), Triangles = 3800, Levels = 3, Texture = 1024, Tint = new Vector3(0.52f, 0.51f, 0.49f), Smooth = 0.45f },
            new DetailModel { Id = "seclight", Source = "security_light", Min = V(-0.161f, -0.266f, 0f), Max = V(0.161f, 0.266f, 0.416f), Triangles = 1799 },
            new DetailModel { Id = "walllamp", Source = "industrial_wall_lamp", Min = V(-0.137f, -0.215f, 0f), Max = V(0.137f, 0.215f, 0.140f), Triangles = 1500 },
            new DetailModel { Id = "camera", Source = "security_camera_01", Min = V(-0.085f, -0.143f, 0f), Max = V(0.085f, 0.143f, 0.554f), Triangles = 1998, Levels = 4, Tint = new Vector3(0.62f, 0.60f, 0.55f), Smooth = 0.42f },
            new DetailModel { Id = "halllamp", Source = "hanging_industrial_lamp", Min = V(-0.274f, -1.356f, -0.274f), Max = V(0.274f, 0f, 0.274f), Triangles = 2200 },
            new DetailModel { Id = "tube", Source = "mounted_fluorescent_lights", Min = V(-0.456f, -0.036f, -0.021f), Max = V(0.456f, 0f, 0.021f), Triangles = 700, Tint = new Vector3(0.6f, 0.59f, 0.55f), Smooth = 0.42f },
            new DetailModel { Id = "alarm", Source = "fire_alarm", Min = V(-0.050f, -0.072f, 0f), Max = V(0.050f, 0.072f, 0.027f), Triangles = 1000, Tint = new Vector3(0.62f, 0.58f, 0.55f), Smooth = 0.42f },
            new DetailModel { Id = "jerrycan", Source = "metal_jerrycan_green", Min = V(-0.181f, 0f, -0.086f), Max = V(0.181f, 0.500f, 0.086f), Triangles = 2399 },
            new DetailModel { Id = "gasbottle", Source = "propane_tank", Min = V(-0.169f, 0f, -0.169f), Max = V(0.169f, 0.554f, 0.169f), Triangles = 1975, Tint = new Vector3(0.62f, 0.55f, 0.52f) },
            new DetailModel { Id = "toolbox", Source = "metal_toolbox", Min = V(-0.200f, 0f, -0.136f), Max = V(0.200f, 0.305f, 0.136f), Triangles = 2999, Tint = new Vector3(0.62f, 0.54f, 0.52f) },
            new DetailModel { Id = "toolchest", Source = "metal_tool_chest", Min = V(-0.343f, 0f, -0.204f), Max = V(0.343f, 0.652f, 0.204f), Triangles = 3200, Texture = 1024, Tint = new Vector3(0.62f, 0.54f, 0.52f), Smooth = 0.45f },
            new DetailModel { Id = "ammobox", Source = "ammo_box", Min = V(-0.044f, 0f, -0.129f), Max = V(0.044f, 0.178f, 0.129f), Triangles = 1200 },
            new DetailModel { Id = "cement", Source = "cement_bag", Min = V(-0.232f, 0f, -0.350f), Max = V(0.232f, 0.180f, 0.350f), Triangles = 844, Whole = true, Tint = new Vector3(0.60f, 0.62f, 0.62f), Smooth = 0.3f },
            new DetailModel { Id = "tyre", Source = "old_tyre", Min = V(-0.300f, 0f, -0.300f), Max = V(0.300f, 0.165f, 0.300f), Triangles = 1200, Whole = true, Tint = new Vector3(1f, 1f, 1f), Smooth = 0.35f },
            new DetailModel { Id = "crowbar", Source = "crowbar_01", Min = V(-0.278f, 0f, -0.064f), Max = V(0.278f, 0.041f, 0.064f), Triangles = 600, Whole = true },
            new DetailModel { Id = "sledge", Source = "sledgehammer_01", Min = V(-0.104f, 0f, -0.503f), Max = V(0.104f, 0.091f, 0.503f), Triangles = 700, Whole = true, Tint = new Vector3(0.62f, 0.60f, 0.58f) },
            new DetailModel { Id = "vice", Source = "bench_vice_01", Min = V(-0.101f, -0.086f, -0.182f), Max = V(0.101f, 0.200f, 0.215f), Triangles = 1600 }
        };

        private static Vector3 V(float x, float y, float z) => new Vector3(x, y, z);
        public static DetailModel Of(string id) { foreach (var m in All) if (m.Id == id) return m; return null; }
    }

    /// <summary>
    /// Models from CC0 sources on walls, under roofs and on racks (<see cref="DetailModelPlan"/> says where, LR2DetailModels puts them there).
    /// The family itself draws only what holds them: the runway of the crane, brackets of the pipe run and the ladder.
    /// </summary>
    internal sealed partial class DetailModels : DetailFamily
    {
        public override string Id => "models";
        public override int Budget => 50000;
        // once for a map: its first building draws all brackets, each is held by its own wall
        public override bool Takes(DetailHost h, DetailMap map) => h == Drawer(map);

        /// <summary>A map without buildings has models on its ruins all the same: then the first of those walls draws.</summary>
        private static DetailHost Drawer(DetailMap map)
        {
            if (map.Buildings.Count > 0) return map.Buildings[0].First;
            foreach (var w in map.Hosts) if (w.Kind == HostKind.OuterWall) return w;
            return null;
        }

        public override void Draw(DetailHost h, DetailMap map, DetailSink s)
        {
            foreach (var p in DetailModelPlan.Of(map))
            {
                if (p.Side == null) continue;
                if (p.Model.Id == "halllamp") { LampRod(s, p); continue; }
                // x along the wall, y up from the origin of the model, z out of the wall face
                s.AtWorld(p.Side.Space(p.At.x, p.At.y, 0f));
                if (p.Model.Id == "crane") Runway(s, map, p);
                else if (p.Model.Id == "ladder") Ladder(s, p);
                else if (p.Model.Id == "valverun") Holders(s, p);
                else if (p.Model.Id == "shutwin" || p.Model.Id == "shutdoor") Shutter(s, p);
                else if (p.Model.Id == "duct") Duct(s, p);
                else
                {
                    if (p.Model.Id == "aircon") Aircon(s, p);
                    else if (p.Model.Id == "tube") Batten(s, p);
                    Feed(s, p);
                }
                if (p.Model.Id == "crane") Pendant(s, p);
            }
        }

        private static Vector3 V(float x, float y, float z) => new Vector3(x, y, z);

        /// <summary>I-beam on brackets along both long walls. The wheels of the crane run above and below its flange plate.</summary>
        private static void Runway(DetailSink s, DetailMap map, DetailPlace p)
        {
            foreach (var side in new[] { p.Side, p.Other })
            {
                float rail = p.At.y - DetailModelPlan.CraneRail * p.Scale, y = rail - 0.09f, z = p.Reach + 0.012f, a = 0.35f, b = side.Length - 0.35f;
                // x from the middle, the way the side is seen from the hall; the areas of Fix count along the wall line
                float half = side.Length * 0.5f;
                s.AtWorld(side.Space(half, 0f, 0f));
                a -= half; b -= half;
                int n = Mathf.Max(2, Mathf.CeilToInt((b - a) / 3.6f));
                for (int i = 0; i < n; i++)
                {
                    float x0 = Mathf.Lerp(a, b, i / (float)n), x1 = Mathf.Lerp(a, b, (i + 1f) / n);
                    s.Begin(DetailMat.Rust, false, 0f, true);
                    float l0 = half + x0 * side.Way, l1 = half + x1 * side.Way;
                    side.Fix(s, Rect.MinMaxRect(Mathf.Min(l0, l1), y - 0.7f, Mathf.Max(l0, l1), y + 0.2f));
                    DetailKit.Bar(s, DetailSection.I(0.24f, 0.12f, 0.0065f, 0.0098f), V(x0, y, z - 0.085f), V(x1, y, z - 0.085f), V(0f, 1f, 0f), i == 0 || i == n - 1);
                    // the plate that the wheels hold between them
                    DetailKit.Box(s, V((x0 + x1) * 0.5f, rail, z + 0.055f), V(x1 - x0, 0.05f, 0.22f), 0.004f, (i > 0 ? DetailKit.Faces.Left : 0) | (i < n - 1 ? DetailKit.Faces.Right : 0));
                    if (i == 0 || i == n - 1)
                    {
                        float e = i == 0 ? x0 + 0.06f : x1 - 0.06f;
                        DetailKit.Box(s, V(e, rail + 0.09f, z + 0.06f), V(0.1f, 0.14f, 0.16f), 0.006f);
                        // rubber buffer towards the crane
                        s.Mat(DetailMat.Rubber);
                        DetailKit.Box(s, V(e + (i == 0 ? 0.08f : -0.08f), rail + 0.09f, z + 0.06f), V(0.06f, 0.08f, 0.08f), 0.016f);
                        s.Mat(DetailMat.Rust);
                    }
                    for (int k = 0; k < 2; k++)
                    {
                        if (k == 1 && i < n - 1) continue;
                        float x = k == 0 ? x0 + (i == 0 ? 0.12f : 0f) : x1 - 0.12f, foot = y - 0.125f;
                        DetailKit.Bar(s, DetailSection.U(0.12f, 0.055f, 0.007f, 0.009f), V(x, foot - 0.061f, 0f), V(x, foot - 0.061f, z + 0.02f), V(0f, 1f, 0f));
                        DetailKit.Bar(s, DetailSection.L(0.06f, 0.06f, 0.006f), V(x, foot - 0.45f, 0.004f), V(x, foot - 0.13f, z - 0.06f), V(0f, 1f, 0f));
                        DetailKit.Box(s, V(x, foot - 0.26f, 0.006f), V(0.2f, 0.62f, 0.012f), 0.002f, DetailKit.Faces.Back);
                        for (int j = -1; j <= 1; j += 2) DetailKit.Bolt(s, V(x + j * 0.07f, foot - 0.26f + j * 0.26f, 0.012f), V(0f, 0f, 1f), 0.018f, false, 0f, j * 0.7f);
                    }
                    s.End();
                    if (side == p.Side) Conductors(s, side, x0, x1, rail, z, l0, l1);
                }
            }
        }

        private static void Ladder(DetailSink s, DetailPlace p)
        {
            for (int i = 0; i < 3; i++)
            {
                float y = p.Scale * (0.35f + i * 1.45f), hx = 0.375f * p.Scale;
                s.Begin(DetailMat.Rust);
                p.Side.Fix(s, Rect.MinMaxRect(p.At.x - hx - 0.05f, p.At.y + y - 0.08f, p.At.x + hx + 0.05f, p.At.y + y + 0.08f));
                for (int e = -1; e <= 1; e += 2)
                {
                    DetailKit.Box(s, V(e * hx, y, p.Out * 0.5f + 0.01f), V(0.008f, 0.05f, p.Out + 0.02f), 0f, DetailKit.Faces.Back);
                    DetailKit.Box(s, V(e * (hx + 0.022f), y, 0.004f), V(0.05f, 0.09f, 0.008f), 0.001f, DetailKit.Faces.Back);
                    DetailKit.Bolt(s, V(e * (hx + 0.026f), y, 0.008f), V(0f, 0f, 1f), 0.012f);
                }
                s.End();
            }
        }

        /// <summary>Two angle brackets with a pipe clip under the run.</summary>
        private static void Holders(DetailSink s, DetailPlace p)
        {
            float z = 0.43f * p.Scale;
            for (int e = -1; e <= 1; e += 2)
            {
                float x = e * 1.15f * p.Scale;
                s.Begin(DetailMat.DarkMetal);
                float lx = p.At.x + x * p.Side.Way;
                p.Side.Fix(s, Rect.MinMaxRect(lx - 0.08f, p.At.y - 0.42f, lx + 0.08f, p.At.y));
                DetailKit.Bar(s, DetailSection.L(0.05f, 0.05f, 0.005f), V(x, -0.105f, 0f), V(x, -0.105f, z + 0.12f), V(0f, 1f, 0f));
                DetailKit.Bar(s, DetailSection.L(0.04f, 0.04f, 0.005f), V(x, -0.36f, 0.005f), V(x, -0.125f, z - 0.03f), V(0f, 1f, 0f));
                DetailKit.Box(s, V(x, -0.22f, 0.004f), V(0.12f, 0.36f, 0.008f), 0.001f, DetailKit.Faces.Back);
                for (int j = -1; j <= 1; j += 2) DetailKit.Bolt(s, V(x + 0.035f, -0.22f + j * 0.14f, 0.008f), V(0f, 0f, 1f), 0.014f);
                s.End();
            }
        }
    }
}
