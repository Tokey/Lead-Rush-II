using System.Collections.Generic;
using LR2.Core;
using LR2.World.City;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

namespace LR2.World
{
    public static partial class LR2WarLights
    {
        private const string CityMap = "LR2_Manhattan";

        /// <summary>B426: the lights of Manhattan. The map is built after <see cref="OnMapLoaded"/>, so its dressing calls this itself.</summary>
        internal static void City(Scene scene)
        {
            if (!Enabled || SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null) return;
            var go = new GameObject("[LR2 War Lights]");
            go.SetActive(false);
            SceneManager.MoveGameObjectToScene(go, scene);
            go.AddComponent<Runner>().InCity = true;
            go.SetActive(true);
        }

        private sealed partial class Runner
        {
            internal bool InCity;
            private Mirror _mirror;
            public Vector3 Eye => _view;
            public Vector3 Ahead => _forward;
            public float Dark => _night;

            private void BuildCity()
            {
                int n = 0;
                _mirror = new Mirror(); _things.Add(_mirror);
                void Lantern(Vector3 foot, Vector3 over, bool lit, bool fault, bool cold)
                {
                    n++;
                    if (!lit) return;
                    Vector3 lens = foot + Vector3.up * (CityDressing.LampHigh + 0.05f) + over * (CityDressing.LampReach + 0.32f);
                    _mirror.Add(lens, cold ? Mercury : Sodium, 0.5f, 0.3f);
                    _things.Add(new Fixture { at = lens + Vector3.down * 0.06f, look = Vector3.down, colour = cold ? Mercury : Sodium, size = 0.15f, seed = n * 7, fault = fault, beam = 0.10f, reach = 6f });
                }
                foreach (var p in CityDressing.Lanterns()) Lantern(p.at, p.over, p.lit, p.fault, p.cold);
                // lamps over the checkpoints, white and hard
                foreach (float s in new[] { -1f, 1f })
                    foreach (float x in new[] { -8.6f, -3.8f })
                    {
                        Vector3 at = new Vector3(s < 0f ? x : -x, 4.95f, s * 43.5f), way = new Vector3(s < 0f ? 0.15f : -0.15f, -0.75f, -s).normalized;
                        var lamp = AddSpot(at, way, Mercury, 1300000f, 20f, 82f, (LR2LampCookies.Kind)(-1)); lamp.shadow = x < -5f; lamp.volume = 0.15f; _mirror.Add(at, Mercury * 1.3f, 0.4f, 0.3f);
                        _things.Add(new Fixture { at = at, look = way, colour = Mercury, lamp = lamp, size = 0.13f, seed = 91 + n++, beam = 0.3f, reach = 9f, fault = x > -5f && s > 0f });
                    }
                // the signals over the crossing
                foreach (var p in CityDressing.Signals) foreach (float s in new[] { -1f, 1f }) _mirror.Add(new Vector3(s * p.x - s * Mathf.Sign(p.x) * CityDressing.SignalReach, CityDressing.SignalHigh - 0.4f, s * p.z), Red, 0.3f, 0.3f);
                // turning red lamps on the end walls, slow winking ones on the crane and the screens
                Beam4(new Vector3(-9.2f, 4.75f, -43.7f)); Beam4(new Vector3(9.2f, 4.75f, 43.7f)); Beam4(new Vector3(43.7f, 3.5f, -8.4f)); Beam4(new Vector3(-43.7f, 3.5f, 8.4f));
                _things.Add(new Winker { at = new Vector3(33f, CityDressing.CraneHigh + 6.6f, -25f), colour = Red, period = 2.4f });
                _things.Add(new Winker { at = new Vector3(-33f, 17.9f, 25f), colour = Red, period = 2.1f, offset = 0.7f });
                foreach (var w in CityDressing.Screens) if (w.wide > 6f) _things.Add(new Winker { at = w.at + new Vector3(0f, w.high * 0.5f + 0.5f, 0f), colour = Red, period = 1.9f + 0.17f * (n % 5), offset = 0.61f * n++ });
                // what a display wall throws on the street before it
                Glare(CityDressing.DropScreens[0], Vector3.right, 12f, new Color(0.62f, 0.80f, 0.92f), 0, "Screen_D1"); Glare(CityDressing.DropScreens[1], Vector3.left, 12f, new Color(1f, 0.62f, 0.34f), 1, "Screen_D2");
                foreach (var w in CityDressing.Screens) if (w.wide > 6f && Mathf.Abs(w.at.z) < 60f && Mathf.Abs(w.at.x) < 20f) Glare(w.at, Quaternion.Euler(0f, w.yaw, 0f) * Vector3.forward, w.wide, w.picture == 1 ? new Color(1f, 0.62f, 0.34f) : new Color(0.62f, 0.80f, 0.92f), n++, null);
                foreach (var e in CityDressing.CutEnds) { var l = AddLamp(e, new Color(0.65f, 0.82f, 1f), 150000f, 11f); l.volume = 0.2f; _things.Add(new Spitter { at = e, lamp = l, seed = n++ }); }
                // what falls burning out of the storeys
                var burning = gameObject.scene.GetRootGameObjects(); City.CityFires town = null;
                foreach (var g in burning) if (town == null) town = g.GetComponentInChildren<City.CityFires>(true);
                if (town != null) foreach (var s in town.storeys) if (s.top && s.windows.Count > 0) { _things.Add(new Scraps { from = s, seed = n++ }); _mirror.Add(s.At(s.wide * 0.5f, s.high * 0.6f, 0.9f), Fire * 1.4f, s.wide * 0.6f, s.high); }
                foreach (var at in new[] { new Vector3(-34f, 38f, -78f), new Vector3(58f, 30f, 70f), new Vector3(-90f, 22f, 60f) }) _things.Add(new Sweep { at = at, phase = at.x * 0.13f, strong = 0.4f });
            }

            // the fires take the longest: a few in each step
            private void BuildCityFires0() => CityFires(0);
            private void BuildCityFires1() => CityFires(1);
            private void BuildCityFires2() => CityFires(2);
            private void BuildCityFires3() => CityFires(3);
            private void BuildCitySmoke()
            {
                foreach (var s in CityDressing.Smokes)
                    if (LR2.FX.LR2SmokeColumns.Enabled) LR2.FX.LR2SmokeColumns.Add(transform, s, R(30f, 46f), false, 0.92f, 1f, ColumnSeed(s));
            }
            private void CityFires(int part)
            {
                int i = 0;
                foreach (var f in CityDressing.Fires()) if (i++ % 4 == part) { Note("fire", f.at); _mirror?.Add(f.at + Vector3.up * (f.high * 0.6f), Fire * 1.3f, f.wide, f.high); Burn(f.at, f.high, f.wide, f.candela, f.range, f.tall); }
            }

            private void Beam4(Vector3 at)
            {
                _metal.Box(Black, at - Vector3.up * 0.09f, new Vector3(0.16f, 0.06f, 0.16f), Quaternion.identity);
                var lamp = AddSpot(at, Vector3.forward, Red, 1500000f, 24f, 46f, (LR2LampCookies.Kind)(-1)); lamp.volume = 0.3f;
                _things.Add(new Turning { at = at, colour = Red, lamp = lamp, phase = R(0f, 6.28f), speed = R(2.8f, 3.6f) });
            }

            private void Glare(Vector3 at, Vector3 way, float wide, Color colour, int seed, string follow)
            {
                var l = AddSpot(at + way * 0.4f, way + Vector3.down * 0.8f, colour, 2600000f, 38f, 130f, (LR2LampCookies.Kind)(-1)); l.volume = 0.03f; l.radius = 1.5f;
                Transform t = null;
                if (follow != null) foreach (var g in gameObject.scene.GetRootGameObjects()) foreach (var x in g.GetComponentsInChildren<Transform>(true)) if (x.name == follow) t = x;
                _mirror.Add(at, colour * 1.1f, wide * 0.8f, wide * 0.6f, l, t);
                _things.Add(new ScreenGlow { at = at, way = way, lamp = l, wide = wide, colour = colour, seed = seed, on = t, home = t != null ? t.position : default });
            }
        }

        /// <summary>The light of a display wall in the wet air before it: weak, uneasy, gone when the wall has moved.</summary>
        private sealed class ScreenGlow : Thing
        {
            public Vector3 at, way, home;
            public Lamp lamp;
            public float wide;
            public Color colour;
            public int seed;
            public Transform on;

            public override void Draw(Runner r, float t, float dt)
            {
                bool there = on == null || (on.gameObject.activeInHierarchy && (on.position - home).sqrMagnitude < 0.25f);
                float k = there && !LR2CityEvents.Blackout ? 0.8f + 0.2f * Noise(t * 1.3f, seed) - (Noise(t * 11f, seed + 5) > 0.78f ? 0.25f : 0f) : 0f;
                lamp.level = k;
                if (k > 0f) r.Haze(at + way * 0.8f, wide * 0.62f, colour * (0.11f * k));
            }
        }

        /// <summary>Burning scraps out of a window: each tumbles and drifts down the front, flares, and is out before or when it lands.</summary>
        private sealed class Scraps : Thing
        {
            public City.CityFires.Storey from;
            public int seed;
            private const int Many = 7;
            public override void Draw(Runner r, float t, float dt)
            {
                for (int i = 0; i < Many; i++)
                {
                    float period = 6f + 5f * Hash(i, seed), at = t / period + Hash(i, seed + 3); int turn = Mathf.FloorToInt(at); float age = (at - turn) * period;
                    int h = turn * 17 + i; if (Hash(h, seed + 5) > 0.55f + 0.35f * from.power) continue;
                    float life = 2.2f + 3.2f * Hash(h, seed + 7); if (age > life) continue;
                    var w = from.windows[Mathf.Min(from.windows.Count - 1, (int)(Hash(h, seed + 9) * from.windows.Count))];
                    float speed = 2.6f + 3.4f * Hash(h, seed + 11), phase = 6.28f * Hash(h, seed + 13), side = Hash(h, seed + 15) - 0.5f;
                    Vector3 Where(float a)
                    {
                        float fell = speed * (a - 0.45f * (1f - Mathf.Exp(-a / 0.45f)));      // light things: soon at an even speed
                        return from.At(Mathf.Lerp(w.x, w.z, Hash(h, seed + 17)) + side * 1.1f * a + 0.25f * Mathf.Sin(a * 3.1f + phase), w.y + 0.1f - fell, 0.35f + 0.55f * a + 0.2f * Mathf.Sin(a * 4.3f + phase));
                    }
                    var p = Where(age); if (p.y < 0.05f) continue;
                    float k = Mathf.Clamp01((life - age) / 0.9f) * (0.55f + 0.45f * Noise(t * 9f, h % 1000)), size = 0.02f + 0.035f * Hash(h, seed + 19);
                    r.Line(Where(Mathf.Max(0f, age - 0.035f)), p, size, new Color(1f, 0.42f, 0.11f) * (16f * k), Core);
                    r.Haze(p, size * 9f, new Color(1f, 0.38f, 0.10f) * (0.35f * k));
                }
            }
        }

        /// <summary>The end of a live cable: still for a while, then a burst of blue-white light and sparks that fall and bounce no more.</summary>
        private sealed class Spitter : Thing
        {
            public Vector3 at;
            public Lamp lamp;
            public int seed;

            public override void Draw(Runner r, float t, float dt)
            {
                const float Window = 2.6f;
                int w = Mathf.FloorToInt(t / Window); float u = t - w * Window, from = Hash(w, seed) * 1.2f, len = 0.25f + 0.5f * Hash(w, seed + 7);
                bool on = Hash(w, seed + 13) < 0.62f && u > from && u < from + len; float k = on ? (Noise(t * 31f, seed) > 0.42f ? 1f : 0.15f) : 0f;
                lamp.level = k;
                if (k > 0f) { r.Point(at, 0.05f, new Color(0.8f, 0.9f, 1f) * (60f * k)); r.Haze(at, 0.8f, new Color(0.55f, 0.75f, 1f) * (1.6f * k)); }
                if (Hash(w, seed + 13) >= 0.62f) return;
                for (int i = 0; i < 16; i++)
                {
                    float born = from + len * Hash(w * 31 + i, seed + 3), a = u - born, life = 0.55f + 0.5f * Hash(i, w + seed); if (a < 0f || a > life) continue;
                    float g = Hash(w * 7 + i, seed + 21) * 6.28f, out0 = 0.5f + 1.7f * Hash(w * 5 + i, seed + 9); var v = new Vector3(Mathf.Cos(g) * out0, 1.6f * Hash(w * 3 + i, seed + 11), Mathf.Sin(g) * out0);
                    Vector3 P(float s) => at + v * s + Vector3.down * (4.9f * s * s);
                    r.Line(P(Mathf.Max(0f, a - 0.03f)), P(a), 0.005f, new Color(1f, 0.62f, 0.26f) * (30f * (1f - a / life)), Core);
                }
            }
        }
    }
}
