using System.Collections.Generic;
using LR2.Core;
using LR2.FX;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.Experimental.Rendering;
using UnityEngine.Rendering;

namespace LR2.World
{
    public static partial class LR2WarLights
    {
        private sealed partial class Runner
        {
            private const int Around = 72;
            private readonly bool[] _wall = new bool[Around];
            private readonly Vector3[] _face = new Vector3[Around];      // the inner face of the outer wall, at 1 m
            private readonly float[] _top = new float[Around];
            private static readonly RaycastHit[] s_hits = new RaycastHit[64];
            private const int Steel = 0, Rust = 1, Black = 2, Spoil = 3;

            /// <summary>For pictures: where each thing was put.</summary>
            private static void Note(string what, Vector3 at) { if (LR2RunFlags.HasFlag("-lr2WarLightsLog")) Debug.Log($"[LR2] War thing {what} {at.x:F1} {at.y:F1} {at.z:F1}"); }

            // ------------------------------------------------------------------ the outer walls, as the map has them
            private static bool Boundary(Transform t)
            {
                for (; t != null; t = t.parent) if (t.name == "Boundary") return true;
                return false;
            }

            private void FindWalls()
            {
                int found = 0;
                for (int i = 0; i < Around; i++)
                {
                    Vector3 dir = Way(i * 360f / Around);
                    float near = 1e9f;      // the face the players see: the wall is often two or three pieces deep
                    for (int h = 0; h < 2; h++)
                    {
                        int n = Physics.RaycastNonAlloc(new Vector3(0f, 0.6f + h * 0.9f, 0f), dir, s_hits, 70f, LR2Layers.EnvironmentMask, QueryTriggerInteraction.Ignore);
                        for (int k = 0; k < n; k++)
                            if (s_hits[k].distance < near && Boundary(s_hits[k].transform)) near = s_hits[k].distance;
                    }
                    if (near < 12f || near > 70f) continue;
                    _wall[i] = true; found++;
                    _face[i] = new Vector3(dir.x * near, 1f, dir.z * near);
                    _top[i] = Physics.Raycast(_face[i] + dir * 0.15f + Vector3.up * 20f, Vector3.down, out var hit, 24f, LR2Layers.EnvironmentMask, QueryTriggerInteraction.Ignore)
                        && hit.point.y > 1f && hit.point.y < 9f ? hit.point.y : 3.2f;
                }
                if (found == 0) Debug.LogWarning("[LR2] War lights: no outer wall found on " + _map);
            }

            private static Vector3 Way(float bearing) => new Vector3(Mathf.Sin(bearing * Mathf.Deg2Rad), 0f, Mathf.Cos(bearing * Mathf.Deg2Rad));

            /// <summary>The wall at that bearing (0 = +z, 90 = +x), or the nearest one to it: the inner face on the floor's level, the way
            /// out of the map and the height of the top.</summary>
            private bool Wall(float bearing, out Vector3 face, out Vector3 outward, out float top)
            {
                int want = Mathf.RoundToInt(Mathf.Repeat(bearing, 360f) / (360f / Around));
                for (int d = 0; d < Around / 4; d++)
                    for (int s = -1; s <= 1; s += 2)
                    {
                        int i = ((want + s * d) % Around + Around) % Around;
                        if (!_wall[i]) continue;
                        face = new Vector3(_face[i].x, 0f, _face[i].z);
                        outward = Way(i * 360f / Around);
                        top = _top[i];
                        return true;
                    }
                face = outward = Vector3.zero; top = 0f;
                return false;
            }

            private static bool Floor(Vector3 at, float from, out Vector3 floor)
            {
                if (Physics.Raycast(new Vector3(at.x, from, at.z), Vector3.down, out var hit, from + 6f, LR2Layers.EnvironmentMask, QueryTriggerInteraction.Ignore)) { floor = hit.point; return true; }
                floor = default;
                return false;
            }

            // ------------------------------------------------------------------ what each map has along its walls
            private void BuildWallThings()
            {
                switch (_map)
                {
                    case "LR2_Deadsector":
                        WorkLamp(18f, Mercury); WorkLamp(152f, Tungsten); WorkLamp(236f, Sodium); WorkLamp(312f, Mercury);
                        Bulbs(52f, 80f); Bulbs(252f, 278f); Bulbs(165f, 188f);
                        Flood(65f, Tungsten); Beacon(200f, Red); Beacon(335f, Amber);
                        break;
                    case "LR2_Foundry":
                        WorkLamp(10f, Tungsten); WorkLamp(68f, Mercury); WorkLamp(122f, Sodium); WorkLamp(250f, Tungsten); WorkLamp(320f, Mercury);
                        Bulbs(160f, 195f); Bulbs(282f, 305f);
                        Flood(215f, Sodium); Beacon(42f, Amber); Beacon(232f, Red);
                        break;
                    case "LR2_Saltworks":
                        WorkLamp(62f, Sodium); WorkLamp(105f, Tungsten); WorkLamp(205f, Mercury); WorkLamp(318f, Sodium); WorkLamp(358f, Tungsten); WorkLamp(184f, Sodium); WorkLamp(250f, Tungsten);
                        Bulbs(232f, 258f); Bulbs(130f, 150f); Bulbs(20f, 40f);
                        Flood(288f, Mercury); Beacon(170f, Amber); Beacon(80f, Red);
                        break;
                    default:
                        WorkLamp(35f, Tungsten); WorkLamp(105f, Mercury); WorkLamp(165f, Sodium); WorkLamp(255f, Tungsten); WorkLamp(338f, Sodium);
                        Bulbs(58f, 82f); Bulbs(188f, 215f);
                        Flood(300f, Mercury); Flood(128f, Tungsten); Beacon(15f, Red); Beacon(195f, Amber);
                        break;
                }
            }

            /// <summary>A work lamp clamped to a scaffold tube that stands outside the wall and looks in over its top.</summary>
            private void WorkLamp(float bearing, Color colour)
            {
                if (!Wall(bearing, out Vector3 face, out Vector3 n, out float top)) return;
                Vector3 side = Vector3.Cross(Vector3.up, n);
                Vector3 head = face + Vector3.up * (top + 0.85f) + n * 0.05f;
                Note("work", head);
                Vector3 foot = face + n * 0.9f;
                _metal.Bar(Steel, 0.03f, foot, foot + Vector3.up * (top + 1.15f), head + Vector3.up * 0.3f);
                _metal.Bar(Steel, 0.022f, foot + side * 0.7f, foot + Vector3.up * (top - 0.2f));
                _metal.Bar(Steel, 0.022f, foot - side * 0.7f, foot + Vector3.up * (top - 0.2f));
                _metal.Bar(Rust, 0.012f, head + Vector3.up * 0.3f, head + Vector3.up * 0.14f);
                Head(head, (-n * 0.8f + Vector3.down * 0.75f).normalized, colour, 1f, out Vector3 lens, out Vector3 look);
                var lamp = AddSpot(lens + look * 0.1f, look, colour, 34000f, 14f, 112f, LR2LampCookies.Kind.Cage);
                lamp.volume = 0f;
                _things.Add(new Fixture { at = lens, look = look, colour = colour, lamp = lamp, size = 0.15f, seed = _rng.Next(), fault = _rng.Next(4) == 0 });
            }

            /// <summary>A boxed lamp head; where its glass is and where it looks.</summary>
            private void Head(Vector3 at, Vector3 look, Color colour, float size, out Vector3 lens, out Vector3 way)
            {
                var q = Quaternion.LookRotation(look, Vector3.up);
                _metal.Box(Black, at, new Vector3(0.40f, 0.28f, 0.14f) * size, q);
                _metal.Box(Steel, at + q * new Vector3(0f, 0.15f, 0.06f) * size, new Vector3(0.44f, 0.025f, 0.18f) * size, q);      // the hood
                lens = at + q * new Vector3(0f, 0f, 0.078f) * size;
                way = look;
            }

            /// <summary>Four heads on a mast outside the wall: the big light of a side of the map.</summary>
            private void Flood(float bearing, Color colour)
            {
                if (!Wall(bearing, out Vector3 face, out Vector3 n, out float top)) return;
                Vector3 side = Vector3.Cross(Vector3.up, n);
                Vector3 foot = face + n * 1.4f, head = foot + Vector3.up * (top + 2.6f);
                Note("flood", head);
                _metal.Bar(Rust, 0.07f, foot, head);
                for (int i = -1; i <= 1; i += 2)
                {
                    _metal.Bar(Steel, 0.025f, foot + side * (0.9f * i) + n * 0.5f, foot + Vector3.up * (top + 0.4f));
                    _metal.Bar(Steel, 0.02f, foot + side * (0.25f * i), head + side * (-0.25f * i) + Vector3.down * 1.2f);
                }
                _metal.Bar(Steel, 0.035f, head - side * 1.0f, head + side * 1.0f);
                _metal.Bar(Steel, 0.035f, head - side * 1.0f + Vector3.down * 0.45f, head + side * 1.0f + Vector3.down * 0.45f);
                Vector3 aim = face - n * 11f, dir = (aim - head).normalized;
                for (int i = 0; i < 4; i++)
                {
                    Vector3 at = head + side * (-0.75f + 0.5f * i) + Vector3.down * 0.22f - n * 0.08f;
                    Head(at, dir, colour, 1f, out Vector3 lens, out _);
                    bool dead = i == 2;      // one of them was shot out
                    if (!dead) _things.Add(new Fixture { at = lens, look = dir, colour = colour, size = 0.12f, seed = i });
                }
                var lamp = AddSpot(head + dir * 0.4f + Vector3.down * 0.25f, dir, colour, 170000f, 30f, 78f, LR2LampCookies.Kind.Wall);
                lamp.shadow = true; lamp.volume = 1f; lamp.radius = 0.3f;
            }

            /// <summary>Bare bulbs on a sagging flex, pinned along the inside of a wall above head height.</summary>
            private void Bulbs(float from, float to)
            {
                var pins = new List<Vector3>();
                for (float b = from; b <= to + 0.1f; b += 5f)
                {
                    if (!Wall(b, out Vector3 face, out Vector3 n, out float top) || top < 2.7f) continue;
                    Vector3 p = face - n * 0.07f + Vector3.up * Mathf.Min(top - 0.12f, 3.0f);
                    if (pins.Count > 0 && Vector3.Distance(pins[pins.Count - 1], p) is float d && (d < 0.6f || d > 6f)) continue;
                    pins.Add(p);
                }
                if (pins.Count < 2) return;
                Note("bulbs", pins[pins.Count / 2]);
                var bulbs = new List<Vector3>();
                for (int i = 0; i + 1 < pins.Count; i++)
                {
                    Vector3 a = pins[i], b = pins[i + 1];
                    int parts = Mathf.Max(2, Mathf.RoundToInt(Vector3.Distance(a, b) / 0.8f));
                    var line = new Vector3[parts * 2 + 1];
                    for (int k = 0; k <= parts * 2; k++)
                    {
                        float u = k / (parts * 2f);
                        line[k] = Vector3.Lerp(a, b, u) + Vector3.down * (0.22f * 4f * u * (1f - u));
                    }
                    _metal.Bar(Black, 0.008f, line);
                    for (int k = 1; k < parts * 2; k += 2)
                    {
                        _metal.Bar(Black, 0.018f, line[k], line[k] + Vector3.down * 0.07f);
                        bulbs.Add(line[k] + Vector3.down * 0.11f);
                    }
                }
                for (int i = 0; i < 2; i++)
                {
                    Vector3 p = bulbs[Mathf.Clamp((2 * i + 1) * bulbs.Count / 4, 0, bulbs.Count - 1)];
                    Vector3 inward = -new Vector3(p.x, 0f, p.z).normalized;
                    var m = AddLamp(p + inward * 0.25f, Tungsten, 2200f, 8f);
                    m.volume = 0f;
                }
                _things.Add(new BulbString { bulbs = bulbs.ToArray(), dead = _rng.Next(bulbs.Count), bad = _rng.Next(bulbs.Count) });
            }

            private void Beacon(float bearing, Color colour)
            {
                if (!Wall(bearing, out Vector3 face, out Vector3 n, out float top)) return;
                Vector3 at = face + n * 0.12f + Vector3.up * (top + 0.42f);
                Note("beacon", at);
                _metal.Bar(Steel, 0.025f, at + Vector3.down * 0.55f, at + Vector3.down * 0.12f);
                _metal.Bar(Black, 0.11f, at + Vector3.down * 0.14f, at + Vector3.down * 0.07f);
                var lamp = AddSpot(at - n * 0.15f, -n + Vector3.down * 0.3f, colour, 20000f, 13f, 62f, LR2LampCookies.Kind.Beacon);
                lamp.volume = 1f;
                _things.Add(new Turning { at = at, colour = colour, lamp = lamp, phase = R(0f, 6.28f), speed = R(3.2f, 4.2f) });
            }

            // ------------------------------------------------------------------ fires behind the walls and on roofs
            private void BuildFires()
            {
                switch (_map)
                {
                    case "LR2_Deadsector":
                        Outside(38f, 4.5f, 4.6f); Outside(128f, 3.5f, 3.6f); Outside(268f, 5f, 5.2f); Outside(345f, 6f, 4f);
                        Roof(11.8f, 12.0f, 1.0f); Roof(-23.0f, -22.0f, 0.8f);
                        break;
                    case "LR2_Foundry":
                        Outside(30f, 4f, 4.4f); Outside(105f, 3.5f, 3.8f); Outside(200f, 5f, 5f); Outside(292f, 4f, 4.2f);
                        Roof(-12.2f, 16.6f, 0.9f); Roof(12f, -24f, 1.1f);
                        break;
                    case "LR2_Saltworks":
                        Outside(48f, 4f, 4.2f); Outside(140f, 5f, 4.6f); Outside(275f, 4f, 4f);
                        Roof(13.2f, -12.4f, 1.1f);
                        break;
                    default:
                        Outside(58f, 5f, 5f); Outside(150f, 4f, 4.2f); Outside(232f, 6f, 5.6f); Outside(318f, 4f, 3.8f);
                        break;
                }
            }

            private void Outside(float bearing, float beyond, float height)
            {
                if (!Wall(bearing, out Vector3 face, out Vector3 n, out float top)) return;
                Vector3 foot = face + n * beyond;
                float h = Mathf.Max(height, top + 1.2f);
                Note("fire", foot);
                Burn(foot, h, h * 0.42f, 60000f, 13f, true);
            }

            private void Roof(float x, float z, float height)
            {
                if (!Floor(new Vector3(x, 0f, z), 14f, out Vector3 at) || at.y < 2.8f) return;
                if (NavMesh.SamplePosition(at, out _, 0.8f, NavMesh.AllAreas)) return;       // nobody walks into it
                Note("roof", at);
                Burn(at, height, height * 0.8f, 12000f, 10f, false);
            }

            private void Burn(Vector3 foot, float height, float width, float candela, float range, bool tall)
            {
                var light = AddLamp(foot + Vector3.up * (height * 0.75f), Fire, candela, range);
                light.radius = 0.6f; light.volume = 0.6f;
                _things.Add(new Blaze { at = foot, height = height, width = width, lamp = light, seed = _rng.Next(1000) });
                if (!LR2FireKit.Ready()) return;
                var go = new GameObject("War fire");
                go.transform.SetParent(transform, false);
                go.transform.position = foot;
                var show = new LR2FireShow(go.transform, _rng.Next());
                if (tall) show.Tall(Vector3.zero, height, width, 1f, _rng.Next(2) == 0, 1);
                show.Row(new Vector3(0f, tall ? 0f : 0.02f, 0f), tall ? height * 0.3f : height * 0.6f, width * (tall ? 1.6f : 1.2f), R(0f, 180f), 1f, 2);
                if (!tall) show.Gap(new Vector3(0.1f, 0f, 0.1f), height, width * 0.7f, 1f, 3);
                if (tall)
                {
                    float pick = R(0f, 1f);
                    // the black smoke: the simulated column out of the flames, or the old cards
                    if (LR2SmokeColumns.Enabled) LR2SmokeColumns.Add(transform, foot + Vector3.up * (height * 0.45f), 19f + 10f * pick, false, 0.93f, 1f, ColumnSeed(foot));
                    else show.Smoke.Stream(Vector3.up * (height * 0.75f), 11, 0.5f * width, 11f, 2.6f, 0.85f, pick, 0, 0, -0.45f * height);
                    show.Smoke.Stream(Vector3.up * (height * 0.3f), 3, 0.4f * width, 4f, 1.3f, 0.4f, R(0f, 1f), 2, 0, 0.1f);
                }
                else
                {
                    float pick = R(0f, 1f);
                    if (LR2SmokeColumns.Enabled) LR2SmokeColumns.Add(transform, foot + Vector3.up * (height * 0.5f), 8f + 4f * pick, false, 0.75f, 0.7f, ColumnSeed(foot));
                    else show.Smoke.Stream(Vector3.up * (height * 0.7f), 8, 0.25f * width, 6f, 1.6f, 0.5f, pick, 0, 0, -0.3f);
                }
                show.Build(new Bounds(Vector3.up * 3f, new Vector3(14f, 14f, 14f)), new Bounds(Vector3.up * 13f, new Vector3(50f, 34f, 50f)), 140f, false);
                foreach (var r in go.GetComponentsInChildren<Renderer>(true)) r.rayTracingMode = RayTracingMode.Off;     // cards behind a wall: nothing to trace
                _fires.Add(show);
            }

            private static int ColumnSeed(Vector3 at) => Mathf.RoundToInt(at.x * 13f) * 7919 ^ Mathf.RoundToInt(at.z * 13f) * 104729;

            // ------------------------------------------------------------------ what only one map has
            private void BuildSpecial()
            {
                Headlights();
                RoofLamps();
                HandFlare(_map == "LR2_Deadsector" ? 100f : _map == "LR2_Foundry" ? 340f : _map == "LR2_Saltworks" ? 185f : 75f, Red, 0f);
                HandFlare(_map == "LR2_Deadsector" ? 290f : _map == "LR2_Foundry" ? 140f : _map == "LR2_Saltworks" ? 300f : 260f, new Color(1f, 0.86f, 0.72f), 19f);
                if (_map == "LR2_Foundry") for (float b = 25f; b < 360f; b += 45f) Slag(b);
                if (_map == "LR2_Deadsector") Sign("HOTEL", new Vector3(-17.5f, 3.25f, -7f), Vector3.back, Amber);
                if (_map == "LR2_Saltworks") { Mast(new Vector3(-24f, 0f, 36f), 15f); Mast(new Vector3(22f, 0f, 38f), 17f); Mast(new Vector3(44f, 0f, 6f), 13f); }
                if (_map == "LR2_TestRange") { Markers(20f, 160f); Markers(200f, 340f); Searchlight(new Vector3(62f, 0f, 48f)); Searchlight(new Vector3(-70f, 0f, -40f)); }
            }

            /// <summary>A car left outside the widest gap in the wall (or behind its lowest part), its headlights still on, pointing in.</summary>
            private void Headlights()
            {
                int best = -1;
                float low = 1e9f;
                for (int i = 0; i < Around; i++)
                {
                    // a gap: no wall at this bearing, or one low enough to shine over
                    float h = _wall[i] ? _top[i] : 0f;
                    if (h < low) { low = h; best = i; }
                }
                if (best < 0 || low > 2.4f) return;
                float bearing = best * 360f / Around;
                Vector3 n = Way(bearing);
                float dist = 0f;
                for (int d = 0; d < Around && dist <= 0f; d++)
                {
                    int i = (best + d) % Around;
                    if (_wall[i]) dist = new Vector2(_face[i].x, _face[i].z).magnitude;
                }
                if (dist <= 0f) return;
                Vector3 at = n * (dist + 4f), side = Vector3.Cross(Vector3.up, n);
                // behind a low wall it stands on a heap of spoil, so that the lamps shine over the top into the map
                at.y = Mathf.Max(0f, low - 0.35f);
                if (at.y > 0.1f && LR2Places.Mends)
                {
                    // earth and broken stuff: many dull lumps. Nine big glossy black blocks read as sheets of glass close to.
                    for (int i = 0; i < 9; i++) _metal.Chunk(Spoil, at + new Vector3(R(-1.1f, 1.1f), -0.6f * at.y - 0.15f, R(-1.6f, 1.6f)), new Vector3(1.4f, at.y, 1.4f), Quaternion.Euler(R(-12f, 12f), R(0f, 90f), R(-12f, 12f)), 0.45f);
                    for (int i = 0; i < 260; i++)
                    {
                        float x = R(-1f, 1f), z = R(-1f, 1f), size = R(0.07f, 0.3f);
                        float up = -at.y + (at.y - 0.05f) * Mathf.Clamp01(1.5f - 1.4f * Mathf.Max(Mathf.Abs(x), Mathf.Abs(z)) - R(0f, 0.3f));
                        _metal.Chunk(Spoil, at + new Vector3(x * 2f, up, z * 2.6f), new Vector3(size * 1.3f, size * 0.8f, size), Quaternion.Euler(R(-30f, 30f), R(0f, 360f), R(-30f, 30f)), 0.45f);
                    }
                }
                else if (at.y > 0.1f)
                    for (int i = 0; i < 9; i++) _metal.Chunk(Black, at + new Vector3(R(-1.3f, 1.3f), -0.5f * at.y - 0.1f, R(-1.8f, 1.8f)), new Vector3(1.7f, at.y + 0.2f, 1.7f), Quaternion.Euler(R(-9f, 9f), R(0f, 90f), R(-9f, 9f)), 0.35f);
                Note("car", at);
                var q = Quaternion.LookRotation(-n, Vector3.up) * Quaternion.Euler(0f, 9f, 2.5f);
                Vector3 P(float x, float y, float z) => at + q * new Vector3(x, y, z);
                _metal.Box(Rust, P(0f, 0.68f, 0f), new Vector3(1.75f, 0.52f, 4.1f), q, 0.05f);
                _metal.Box(Rust, P(0f, 1.18f, -0.45f), new Vector3(1.55f, 0.55f, 1.9f), q, 0.08f);
                _metal.Box(Black, P(0f, 1.22f, -0.45f), new Vector3(1.58f, 0.32f, 1.6f), q, 0.04f);
                for (int i = 0; i < 4; i++)
                {
                    float x = (i & 1) == 0 ? -0.86f : 0.86f, z = i < 2 ? -1.35f : 1.35f;
                    for (int k = 0; k < 4; k++) _metal.Box(Black, P(x, 0.34f, z), new Vector3(0.22f, 0.62f, 0.26f), q * Quaternion.Euler(k * 45f, 0f, 0f));
                }
                Vector3 look = (q * Vector3.forward + Vector3.down * 0.06f).normalized;
                for (int i = -1; i <= 1; i += 2)
                {
                    Vector3 lens = P(0.62f * i, 0.72f, 2.09f);
                    _things.Add(new Fixture { at = lens, look = look, colour = new Color(1f, 0.82f, 0.55f), size = 0.13f, seed = i + 5, fault = i < 0, beam = 0.55f, reach = 11f });
                }
                var lamp = AddSpot(P(0f, 0.8f, 2.35f), look, new Color(1f, 0.80f, 0.52f), 80000f, 30f, 46f, LR2LampCookies.Kind.Torch);
                lamp.shadow = true; lamp.volume = 1f;
                Debug.Log($"[LR2] War lights: car at bearing {bearing:F0}, wall {low:F1} m");
            }

            /// <summary>Lamps left on the roofs, on small stands at the edge, looking down into the yard: the pools of light in the
            /// middle of a map.</summary>
            private void RoofLamps()
            {
                switch (_map)
                {
                    case "LR2_Deadsector":
                        RoofLamp(11.2f, 12.5f, -1f, -0.4f, Tungsten); RoofLamp(-11.2f, -12.5f, 1f, 0.4f, Sodium);
                        RoofLamp(-13f, 11.2f, 0.5f, -1f, Mercury); RoofLamp(12.5f, -11.2f, -0.4f, 1f, Sodium);
                        break;
                    case "LR2_Foundry":
                        RoofLamp(-8f, 16f, 0.2f, -1f, Sodium); RoofLamp(9f, -16f, -0.2f, 1f, Tungsten);
                        break;
                    case "LR2_Saltworks":
                        RoofLamp(8f, -11.9f, 0.1f, 1f, Sodium); RoofLamp(0f, 5.4f, -0.2f, 1f, Tungsten); RoofLamp(17.3f, 5f, -1f, -0.1f, Mercury);
                        break;
                }
            }

            private void RoofLamp(float x, float z, float dx, float dz, Color colour)
            {
                if (!Floor(new Vector3(x, 0f, z), 14f, out Vector3 roof) || roof.y < 2.8f) return;
                Vector3 to = new Vector3(dx, 0f, dz).normalized, side = Vector3.Cross(Vector3.up, to), head = roof + Vector3.up * 0.75f;
                Note("rooflamp", head);
                _metal.Bar(Steel, 0.022f, roof + side * 0.3f - to * 0.2f, head - Vector3.up * 0.12f);
                _metal.Bar(Steel, 0.022f, roof - side * 0.3f - to * 0.2f, head - Vector3.up * 0.12f);
                _metal.Bar(Steel, 0.022f, roof + to * 0.25f, head - Vector3.up * 0.12f);
                Vector3 look = (to + Vector3.down * 0.95f).normalized;
                Head(head, look, colour, 1f, out Vector3 lens, out _);
                var lamp = AddSpot(lens + look * 0.15f, look, colour, 30000f, 14f, 105f, LR2LampCookies.Kind.Cage);
                lamp.volume = 0f;
                _things.Add(new Fixture { at = lens, look = look, colour = colour, lamp = lamp, size = 0.15f, seed = _rng.Next(), fault = _rng.Next(4) == 0 });
            }

            private void HandFlare(float bearing, Color colour, float offset)
            {
                if (!Wall(bearing, out Vector3 face, out Vector3 n, out _)) return;
                if (!Floor(face - n * 2.6f, 2.2f, out Vector3 at) || at.y > 1.2f) return;
                Note("flare", at);
                var lamp = AddLamp(at + Vector3.up * 0.35f, colour, 7000f, 11f);
                lamp.volume = 0f; lamp.level = 0f;
                _metal.Bar(Black, 0.018f, at + new Vector3(-0.11f, 0.02f, 0f), at + new Vector3(0.09f, 0.035f, 0.03f));
                _things.Add(new Flare { at = at + new Vector3(0.11f, 0.05f, 0.03f), colour = colour, lamp = lamp, offset = offset });
            }

            /// <summary>Cooling slag run out along the foot of the outer wall: a glowing crust a few centimetres high.</summary>
            private void Slag(float bearing)
            {
                if (!Wall(bearing, out Vector3 face, out Vector3 n, out _)) return;
                if (!Floor(face - n * 0.35f, 2.2f, out Vector3 at) || at.y > 0.2f) return;       // on flat floor only
                Note("slag", at);
                Vector3 side = Vector3.Cross(Vector3.up, n);
                var lamp = AddLamp(at + Vector3.up * 0.35f - n * 0.2f, new Color(1f, 0.30f, 0.05f), 1800f, 6f);
                lamp.volume = 0f;
                _things.Add(new Molten { at = at + Vector3.up * 0.035f, along = side, across = n, lamp = lamp, seed = _rng.Next(100) });
            }

            /// <summary>A sign of glowing tubes on a house front, one letter dead, one that will not stay lit.</summary>
            private void Sign(string text, Vector3 from, Vector3 toward, Color colour)
            {
                if (!Physics.Raycast(from, toward, out var hit, 14f, LR2Layers.EnvironmentMask, QueryTriggerInteraction.Ignore)) return;
                Vector3 n = hit.normal; n.y = 0f; n.Normalize();
                Vector3 right = Vector3.Cross(n, Vector3.up), at = hit.point + n * 0.07f;
                float wide = text.Length * 0.5f;
                Note("sign", at);
                _metal.Box(Black, at - n * 0.03f, new Vector3(wide + 0.3f, 0.75f, 0.04f), Quaternion.LookRotation(n, Vector3.up), 0.03f);
                var lamp = AddSpot(at + n * 0.5f, -n * 0.25f + Vector3.down, colour, 3500f, 8f, 120f, (LR2LampCookies.Kind)(-1));
                _things.Add(new Neon { at = at + n * 0.02f, right = right, text = text, colour = colour, lamp = lamp, dead = 3, bad = 1 });
            }

            private void Mast(Vector3 foot, float height)
            {
                Vector3 head = foot + Vector3.up * height, side = Vector3.Cross(Vector3.up, -foot.normalized);
                _metal.Bar(Rust, 0.16f, foot, head);
                _metal.Bar(Steel, 0.06f, head - side * 1.3f, head + side * 1.3f);
                for (int i = -1; i <= 1; i++)
                {
                    Vector3 at = head + side * (i * 1.1f) + Vector3.down * 0.3f;
                    Head(at, (-foot.normalized + Vector3.down * 0.8f).normalized, Sodium, 1.3f, out Vector3 lens, out Vector3 look);
                    _things.Add(new Fixture { at = lens, look = look, colour = i == 0 ? Mercury : Sodium, size = 0.3f, seed = i + 9, beam = 0.12f, reach = 14f });
                }
                _things.Add(new Winker { at = head + Vector3.up * 0.4f, colour = Red, period = 2.2f, offset = height });
            }

            /// <summary>A row of lamps set into the ground along the foot of the wall, as round a range or a landing strip.</summary>
            private void Markers(float from, float to)
            {
                var at = new List<Vector3>();
                for (float b = from; b <= to; b += 10f)
                {
                    if (!Wall(b, out Vector3 face, out Vector3 n, out _) || !Floor(face - n * 0.3f, 1.4f, out Vector3 p) || p.y > 0.6f) continue;
                    _metal.Box(Steel, p + Vector3.up * 0.02f, new Vector3(0.14f, 0.04f, 0.14f), Quaternion.Euler(0f, b, 0f));
                    at.Add(p + Vector3.up * 0.06f);
                }
                if (at.Count > 0) _things.Add(new Runway { at = at.ToArray() });
            }

            private void Searchlight(Vector3 at)
            {
                _metal.Box(Black, at + Vector3.up * 1f, new Vector3(1.4f, 2f, 1.4f), Quaternion.identity);
                _things.Add(new Sweep { at = at + Vector3.up * 2.4f, phase = at.x * 0.13f });
            }

            /// <summary>Lit windows in the dead towers round the map: warm cards a little behind the front, seen only through its holes.</summary>
            private void BuildWindows()
            {
                if (_map != "LR2_Deadsector") return;
                var rooms = new List<Room>();
                foreach (var root in gameObject.scene.GetRootGameObjects())
                {
                    var back = root.transform.Find("Environment/Background");
                    if (back == null) continue;
                    foreach (Transform t in back)
                    {
                        if (!t.name.StartsWith("SkyTower", System.StringComparison.Ordinal)) continue;
                        Bounds b = default; bool any = false;
                        foreach (var part in t.GetComponentsInChildren<Renderer>(false)) { if (!any) { b = part.bounds; any = true; } else b.Encapsulate(part.bounds); }
                        if (!any) continue;
                        Vector3 c = b.center;
                        bool onX = Mathf.Abs(c.x) > Mathf.Abs(c.z);
                        Vector3 n = onX ? new Vector3(-Mathf.Sign(c.x), 0f, 0f) : new Vector3(0f, 0f, -Mathf.Sign(c.z));
                        Vector3 side = Vector3.Cross(Vector3.up, n);
                        float depth = onX ? b.extents.x : b.extents.z, half = onX ? b.extents.z : b.extents.x;
                        for (int i = 0; i < 6; i++)
                        {
                            Vector3 at = new Vector3(c.x, 0f, c.z) + n * (depth - 1.1f) + side * R(-0.75f, 0.75f) * half + Vector3.up * R(2.5f, Mathf.Max(3f, b.max.y * 0.6f));
                            rooms.Add(new Room { at = at, side = side, fire = _rng.Next(4) == 0, cold = _rng.Next(5) == 0, seed = _rng.Next(1000) });
                        }
                    }
                }
                if (rooms.Count > 0) _things.Add(new Windows { rooms = rooms.ToArray() });
            }

            private void BuildFixtures()
            {
                if (_metal.Verts == 0) return;
                var lit = Shader.Find("HDRP/Lit");
                if (lit == null) return;
                Material Paint(string name, Color c, float metal, float smooth)
                {
                    var m = new Material(lit) { name = name, hideFlags = HideFlags.DontSave };
                    m.SetColor("_BaseColor", c);
                    m.SetFloat("_Metallic", metal);
                    m.SetFloat("_Smoothness", smooth);
                    _owned.Add(m);
                    return m;
                }
                // kept readable where there are posts: theirs go when their wall goes
                var mesh = _metal.Make("LR2 war fixtures", _posts.Count > 0);
                _owned.Add(mesh);
                if (_posts.Count > 0) { _fixtures = mesh; _fixtureWhole = mesh.vertices; _fixtureNow = mesh.vertices; }
                var go = new GameObject("War fixtures") { layer = LR2Layers.Debris };
                go.transform.SetParent(transform, false);
                go.AddComponent<MeshFilter>().sharedMesh = mesh;
                var r = go.AddComponent<MeshRenderer>();
                r.sharedMaterials = new[] { Paint("LR2 war steel", new Color(0.09f, 0.09f, 0.095f), 0.6f, 0.45f), Paint("LR2 war rust", new Color(0.16f, 0.075f, 0.035f), 0.3f, 0.3f),
                    Paint("LR2 war black", new Color(0.015f, 0.015f, 0.017f), 0f, 0.55f), Paint("LR2 war spoil", new Color(0.075f, 0.055f, 0.04f), 0f, 0.08f) };
                r.shadowCastingMode = ShadowCastingMode.Off;
                r.rayTracingMode = RayTracingMode.Off;
            }
        }
    }
}
