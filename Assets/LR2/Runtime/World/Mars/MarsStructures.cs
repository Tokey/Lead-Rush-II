using LR2.Combat;
using LR2.Core;
using Unity.AI.Navigation;
using UnityEngine;

namespace LR2.World.Mars
{
    /// <summary>
    /// The buildings of Redrock Pit: the glass grow house, the pipe bridge, the drill rig and pit (MarsDrill), the crashed
    /// lander (MarsLander), the assay laboratory (MarsLab), the two canopy camps, the air volumes and the play clip.
    /// </summary>
    public static partial class MarsStructures
    {
        public static Transform DrillHead { get; private set; }

        public static void Build(MarsContext c)
        {
            DrillHead = null;
            var home = MarsContext.Child(c.Structures, "Buildings");
            Part(c, home, BuildGreenhouse);
            Part(c, home, BuildDrillRig);
            Part(c, home, BuildPit);
            Part(c, home, BuildCrashedLander);
            Part(c, home, BuildSlurryBridge);
            Part(c, home, BuildAssayLab);
            Part(c, home, BuildTarpCanopies);
            BuildAirVolumes(c);
            BuildPlayerClip(c);
        }

        private static void Part(MarsContext c, Transform home, System.Action<MarsContext, Transform, MarsShape> build)
        {
            var shape = new MarsShape();
            build(c, home, shape);
            shape.FlushTo(c, 0);
        }

        private static void BuildSlurryBridge(MarsContext c, Transform home, MarsShape s)
        {
            float y = MarsPlan.SlurryBridgeY, z = -15f;
            var br = MarsContext.Child(home, "SlurryBridge");

            c.Solid(br, "Bridge_Deck", new Vector3(0f, y - 0.16f, z), new Vector3(34f, 0.32f, 2.6f), SurfaceType.Metal, null);
            for (float x = -16.9f; x < 17f; x += 0.3f)
                s.Bevel(MarsMat.RustMetal, new Vector3(x, y - 0.02f, z), new Vector3(0.22f, 0.05f, 2.5f), Quaternion.identity, 0.012f);
            for (int k = -1; k <= 1; k += 2)
            {
                s.Bevel(MarsMat.DarkSteel, new Vector3(0f, y - 0.16f, z + k * 1.28f), new Vector3(34f, 0.34f, 0.09f), Quaternion.identity, 0.02f);
                // hugging the deck (heads and jumps pass under), ending at the outer piers and turning down into the ground
                var pm = k < 0 ? MarsMat.PipeOrange : MarsMat.PaintRust;
                float pr = k < 0 ? 0.29f : 0.23f, pz = z + k * 0.8f, py = y - 0.56f;
                s.FlangedPipe(pm, MarsMat.DarkSteel, new Vector3(-14.6f, py, pz), new Vector3(14.6f, py, pz), pr, 14);
                c.Solid(br, "Bridge_Pipe", new Vector3(0f, py, pz), new Vector3(29.2f, pr * 2f, pr * 2f), SurfaceType.Metal, null);
                for (int e = -1; e <= 1; e += 2)
                {
                    float ex = e * 14.6f, g = MarsPlan.GroundY(ex, pz);
                    s.Tube(pm, pr, 14, new Vector3(ex, py, pz), new Vector3(ex + e * 0.3f, py - 0.12f, pz), new Vector3(ex + e * 0.42f, py - 0.45f, pz), new Vector3(ex + e * 0.42f, g - 0.4f, pz));
                    c.Solid(br, "Bridge_PipeDrop", new Vector3(ex + e * 0.42f, (g + py) * 0.5f, pz), new Vector3(pr * 2f, py - g, pr * 2f), SurfaceType.Metal, null);
                }
                for (float x = -16f; x <= 16f; x += 2f)
                {
                    s.Tube(MarsMat.DarkSteel, 0.035f, 6, new Vector3(x, y, z + k * 1.25f), new Vector3(x, y + 1.1f, z + k * 1.25f));
                    s.Tube(MarsMat.DarkSteel, 0.03f, 5, new Vector3(x, y - 0.3f, z - 1.2f), new Vector3(x + k, y - 0.3f, z + 1.2f));
                }
                s.Tube(MarsMat.SafetyYellow, 0.035f, 6, new Vector3(-16f, y + 1.1f, z + k * 1.25f), new Vector3(16f, y + 1.1f, z + k * 1.25f));
            }
            s.Cylinder(MarsMat.DarkSteel, new Vector3(3f, y - 0.56f, z - 0.8f), new Vector3(3.5f, y - 0.56f, z - 0.8f), 0.35f, 0.35f, 14, true);
            MarsMachines.Wheel(s, new Vector3(3.25f, y - 0.56f, z - 1.3f), Quaternion.Euler(-90f, 0f, 0f), 0.28f, MarsMat.SafetyYellow);

            foreach (float px in new[] { -14f, -6f, 6f, 14f })
            {
                float gy = MarsPlan.GroundY(px, z);
                c.Solid(br, "Bridge_Pier", new Vector3(px, (gy - 1f + y - 0.3f) * 0.5f, z), new Vector3(0.7f, y - gy + 0.7f, 2.1f), SurfaceType.Metal, null);
                for (int k = -1; k <= 1; k += 2)
                {
                    for (int m = -1; m <= 1; m += 2)
                        s.Bevel(MarsMat.DarkSteel, new Vector3(px + m * 0.26f, (gy + y) * 0.5f - 0.4f, z + k * 0.93f), new Vector3(0.18f, y - gy + 0.7f, 0.22f), Quaternion.identity, 0.03f);
                    for (float h = gy + 0.3f; h < y - 0.9f; h += 0.8f)
                        s.Tube(MarsMat.RustMetal, 0.04f, 6, new Vector3(px + k * 0.3f, h, z - 0.9f), new Vector3(px + k * 0.3f, h + 0.75f, z + 0.9f));
                }
                s.Bevel(MarsMat.PaintRust, new Vector3(px, (gy + y) * 0.5f - 0.3f, z), new Vector3(0.45f, y - gy - 0.2f, 1.6f), Quaternion.identity, 0.08f);
                s.Bevel(MarsMat.Concrete, new Vector3(px, gy - 0.25f, z), new Vector3(1.5f, 1.1f, 2.7f), Quaternion.identity, 0.12f);
                MarsScatter.Drift(s, new Vector3(px, gy, z), 1.6f, 2.2f, 0.22f, 0f);
            }

            foreach (var cover in new[] { new Vector3(0f, 1.18f, 14f), new Vector3(-8f, -1.18f, 8f), new Vector3(8f, -1.18f, 8f) })
            {
                var at = new Vector3(cover.x, y + 0.55f, z + cover.y);
                c.Solid(br, "Bridge_Cover", at, new Vector3(cover.z, 1.1f, 0.2f), SurfaceType.Metal, null);
                for (float x = -cover.z * 0.5f; x < cover.z * 0.5f - 0.1f; x += 1f)
                {
                    s.Bevel(MarsMat.PaintRust, at + new Vector3(x + 0.5f, 0f, 0f), new Vector3(0.96f, 1.06f, 0.1f), Quaternion.identity, 0.02f);
                    s.Bevel(MarsMat.DarkSteel, at + new Vector3(x + 0.5f, 0f, 0f), new Vector3(0.08f, 1.12f, 0.18f), Quaternion.identity, 0.02f);
                    MarsScatter.Pock(s, at + new Vector3(x + 0.3f + 0.4f * Mathf.Repeat(x * 0.37f, 1f), Mathf.Repeat(x * 0.71f, 0.8f) - 0.4f, cover.y > 0 ? 0.052f : -0.052f), Vector3.forward * Mathf.Sign(cover.y), 0.025f);
                }
            }

            BuildStair(c, br, s, new Vector3(-17.8f, MarsPlan.GroundY(-17.8f, z - 6.2f), z - 6.2f), new Vector3(-16.2f, y, z - 1.3f), 1.8f);
            BuildStair(c, br, s, new Vector3(17.8f, MarsPlan.GroundY(17.8f, z + 6.2f), z + 6.2f), new Vector3(16.2f, y, z + 1.3f), 1.8f);
        }

        private static void BuildTarpCanopies(MarsContext c, Transform home, MarsShape s)
        {
            var tarps = MarsContext.Child(home, "TarpCanopies");
            var rng = c.Rng("canopy_stores");
            foreach (int side in new[] { -1, 1 })
            {
                Vector3 ctr = new Vector3(-26f, MarsPlan.GroundY(-26f, side * 21f), side * 21f);
                float h = 4.2f, hw = 4.6f, hl = 3.8f;
                Vector3 p00 = ctr + new Vector3(-hw, h, -hl), p10 = ctr + new Vector3(hw, h - 0.35f, -hl);
                Vector3 p11 = ctr + new Vector3(hw, h - 0.35f, hl), p01 = ctr + new Vector3(-hw, h, hl);
                s.CatenaryTarp(MarsMat.TarpWhite, p00, p10, p11, p01, 0.55f, 14, 12);
                foreach (var p in new[] { p00, p10, p11, p01 })
                {
                    float gy = MarsPlan.GroundY(p.x, p.z);
                    c.Solid(tarps, "TarpPost", new Vector3(p.x, (gy - 0.8f + p.y) * 0.5f, p.z), new Vector3(0.24f, p.y - gy + 0.8f, 0.24f), SurfaceType.Metal, null);
                    s.Tube(MarsMat.DarkSteel, 0.09f, 10, new Vector3(p.x, gy - 0.3f, p.z), p + Vector3.up * 0.15f);
                    var out_ = new Vector3(Mathf.Sign(p.x - ctr.x), 0f, Mathf.Sign(p.z - ctr.z)) * 1.3f;
                    s.Tube(MarsMat.DarkSteel, 0.012f, 4, p, new Vector3(p.x + out_.x, gy, p.z + out_.z));
                    s.Bevel(MarsMat.Concrete, new Vector3(p.x, gy + 0.05f, p.z), new Vector3(0.6f, 0.3f, 0.6f), Quaternion.identity, 0.06f);
                }
                foreach (var e in new[] { new[] { p00, p10 }, new[] { p01, p11 }, new[] { p00, p01 }, new[] { p10, p11 } })
                    s.Cable(MarsMat.DarkSteel, e[0], e[1], 0.4f, 0.03f);
                MarsMachines.Cases(c, tarps, s, new MarsSpot(ctr.x - 2f, ctr.z + side * 1.6f, 8f * side), rng);
                MarsMachines.Cases(c, tarps, s, new MarsSpot(ctr.x + 2.4f, ctr.z - side * 1.6f, 95f), rng);
                for (int i = 0; i < 4; i++)
                    MarsMachines.Drum(c, tarps, s, new MarsSpot(ctr.x + 3.5f + (i % 2) * 0.66f, ctr.z + side * (1.6f + (i / 2) * 0.66f), i * 40f), i == 1 ? MarsMat.PipeOrange : MarsMat.PaintWhite);
            }
        }

        private static void BuildStair(MarsContext c, Transform parent, MarsShape s, Vector3 foot, Vector3 head, float width)
        {
            const float Thick = 0.28f;
            Vector3 run = head - foot;
            float len = run.magnitude;
            var turn = Quaternion.LookRotation(run.normalized, Vector3.Cross(run, Vector3.Cross(Vector3.up, run)).normalized);
            Vector3 mid = (foot + head) * 0.5f - turn * Vector3.up * (Thick * 0.5f);
            c.Solid(parent, "StairRamp", mid, new Vector3(width, Thick, len), turn, SurfaceType.Metal, null, false);

            int steps = Mathf.Max(4, Mathf.RoundToInt(Mathf.Abs(run.y) / 0.20f));
            Vector3 flat = new Vector3(run.x, 0f, run.z);
            var level = Quaternion.LookRotation(flat.normalized);
            float going = flat.magnitude / steps, rise = run.y / steps;
            for (int i = 0; i < steps; i++)
            {
                Vector3 at = foot + flat.normalized * (going * (i + 0.5f)) + Vector3.up * (rise * (i + 0.5f));
                s.Bevel(MarsMat.RustMetal, at, new Vector3(width - 0.08f, 0.06f, going + 0.04f), level, 0.014f);
            }
            // Side stringers + handrail + PlayerClip guard rails
            Vector3 side = Vector3.Cross(Vector3.up, flat.normalized);
            foreach (float sg in new[] { -1f, 1f })
            {
                Vector3 off = side * (sg * (width * 0.5f));
                s.Strut(MarsMat.DarkSteel, foot + off, head + off, 0.10f, 0.24f);
                Vector3 top = Vector3.up * 0.98f;
                s.Tube(MarsMat.SafetyYellow, 0.03f, 8, foot + off, foot + off + top, head + off + top, head + off);
                s.Tube(MarsMat.DarkSteel, 0.018f, 6, foot + off + top * 0.52f, head + off + top * 0.52f);
                int posts = Mathf.Max(1, Mathf.CeilToInt(len / 1.2f));
                for (int i = 1; i < posts; i++)
                {
                    Vector3 p = Vector3.Lerp(foot, head, i / (float)posts) + off;
                    s.Tube(MarsMat.DarkSteel, 0.024f, 6, p, p + top);
                }
                var rail = new GameObject("Clip_StairRail");
                rail.transform.SetParent(parent, false);
                rail.transform.SetPositionAndRotation(mid + off + Vector3.up * 0.65f, turn);
                rail.layer = LR2Layers.PlayerClip;
                rail.AddComponent<BoxCollider>().size = new Vector3(0.08f, 1.3f, len);
            }
        }

        private static void BuildAirVolumes(MarsContext c)
        {
            var home = MarsContext.Child(c.Gameplay, "AirVolumes");
            foreach (var a in MarsPlan.AirVolumes)
            {
                // Inactive & WITHOUT BoxCollider so Awake initializes _fill cleanly without blocking players or bullets
                var go = new GameObject(a.name);
                go.SetActive(false);
                go.transform.SetParent(home, false);
                go.transform.position = a.center;
                var av = go.AddComponent<LR2AirVolume>();
                av.center = Vector3.zero;
                av.size = a.size;
                av.transitionMargin = a.margin;
                av.airDensity = 1f;
                av.soundFactor = 1f;
                av.breathable = true;
                av.pressureKpa = a.pressureKpa;
                av.temperatureC = a.tempC;
                av.pressurized = true;
                av.cycleSeconds = 2.0f;
                go.SetActive(true);
            }
        }

        private static void BuildPlayerClip(MarsContext c)
        {
            var home = MarsContext.Child(c.Structures, "PlayerClip");
            void Wall(Vector3 at, Vector3 size, bool noNav)
            {
                var go = new GameObject("Clip");
                go.transform.SetParent(home, false);
                go.transform.localPosition = at;
                go.layer = LR2Layers.PlayerClip;
                go.AddComponent<BoxCollider>().size = size;
                if (noNav) go.AddComponent<NavMeshModifier>().ignoreFromBuild = true;
            }
            float x = MarsPlan.HalfX, z = MarsPlan.HalfZ, h = MarsPlan.ClipHigh - MarsPlan.ClipLow, y = (MarsPlan.ClipHigh + MarsPlan.ClipLow) * 0.5f;
            Wall(new Vector3(-x - 0.25f, y, 0f), new Vector3(0.5f, h, z * 2f + 2f), false);
            Wall(new Vector3(x + 0.25f, y, 0f), new Vector3(0.5f, h, z * 2f + 2f), false);
            Wall(new Vector3(0f, y, -z - 0.25f), new Vector3(x * 2f + 2f, h, 0.5f), false);
            Wall(new Vector3(0f, y, z + 0.25f), new Vector3(x * 2f + 2f, h, 0.5f), false);
            Wall(new Vector3(0f, MarsPlan.ClipHigh + 0.25f, 0f), new Vector3(x * 2f + 2f, 0.5f, z * 2f + 2f), true);
            // the canyon is rounded in the corners (arcs about +-34.6, +-32.6): four slanted boxes each, faces 8.2 m out
            const float reach = 8.2f;
            for (int sx = -1; sx <= 1; sx += 2)
                for (int sz = -1; sz <= 1; sz += 2)
                    for (int i = 0; i < 4; i++)
                    {
                        float a = (i + 0.5f) * 22.5f * Mathf.Deg2Rad;
                        var d = new Vector3(Mathf.Cos(a) * sx, 0f, Mathf.Sin(a) * sz);
                        Wall(new Vector3(sx * 34.6f, y, sz * 32.6f) + d * (reach + 0.5f), new Vector3(3.5f, h, 1f), false);
                        home.GetChild(home.childCount - 1).localRotation = Quaternion.LookRotation(d);
                    }
        }
    }
}
