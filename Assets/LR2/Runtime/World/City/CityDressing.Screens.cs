using System.Collections.Generic;
using LR2.Core;
using LR2.FX;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.HighDefinition;

namespace LR2.World.City
{
    public static partial class CityDressing
    {
        private static Rect PictureOf(int i) => i == 0 ? DressSheet.Screen.Quiet : i == 1 ? DressSheet.Screen.Care : i == 2 ? DressSheet.Screen.Warn : i == 3 ? DressSheet.Screen.Tall : DressSheet.Screen.Dead;

        /// <summary>A display wall round the place of the kit, looking along z: cabinets side by side, some dead or out, a frame, catwalks, struts to the
        /// house <paramref name="gap"/> metres behind it.</summary>
        private static void Display(DressKit k, float wide, float high, int picture, float gap, float broken)
        {
            var cell = PictureOf(picture); float size = wide > 6f ? 1.28f : 0.7f; int nx = Mathf.Max(2, Mathf.RoundToInt(wide / size)), ny = Mathf.Max(2, Mathf.RoundToInt(high / size)); float w = wide / nx, h = high / ny; int seed = k.I(9999);
            for (int i = 0; i < nx; i++)
                for (int j = 0; j < ny; j++)
                {
                    var c = new Vector3((i + 0.5f) * w - wide * 0.5f, (j + 0.5f) * h - high * 0.5f, 0f); float n = DressCars.Noise(new Vector3(i * 0.37f, j * 0.41f, 0f), seed) * 0.5f + 0.5f;
                    if (n < broken * 0.55f) { k.Mat(DressMat.Rubber); k.Box(c + Vector3.back * 0.18f, new Vector3(w * 0.96f, h * 0.96f, 0.05f)); if (k.Chance(0.4f)) { k.Mat(DressMat.Rubber); k.Tube(0.012f, 4, c, c + new Vector3(0.1f, -h * 0.5f, 0.1f), c + new Vector3(0.05f, -h * 0.9f, 0.16f)); } continue; }
                    k.Mat(DressMat.Rubber); k.Box(c + Vector3.back * 0.075f, new Vector3(w - 0.012f, h - 0.012f, 0.14f), 0.004f);
                    bool dead = n < broken || k.Chance(0.03f);
                    // u runs to the reader's right, who looks against z
                    var part = dead ? new Rect(DressSheet.Screen.Dead.x + DressSheet.Screen.Dead.width * (i % 3) / 3f, DressSheet.Screen.Dead.y + DressSheet.Screen.Dead.height * (j % 5) / 5f, DressSheet.Screen.Dead.width / 3f, DressSheet.Screen.Dead.height / 5f)
                        : new Rect(cell.x + cell.width * (nx - 1 - i) / nx, cell.y + cell.height * j / ny, cell.width / nx, cell.height / ny);
                    k.Picture(c + Vector3.forward * 0.002f, new Vector2(w - 0.014f, h - 0.014f), Quaternion.identity, part, DressMat.Screen);
                }
            k.Mat(CityMat.MetalDark);
            foreach (float s in new[] { -1f, 1f }) { k.Box(new Vector3(s * (wide * 0.5f + 0.06f), 0f, -0.08f), new Vector3(0.12f, high + 0.24f, 0.24f)); k.Box(new Vector3(0f, s * (high * 0.5f + 0.06f), -0.08f), new Vector3(wide + 0.24f, 0.12f, 0.24f)); }
            if (gap <= 0f) return;
            int posts = Mathf.Max(2, Mathf.RoundToInt(wide / 3f));
            for (int i = 0; i <= posts; i++)
            {
                float x = -wide * 0.5f + wide * i / posts; k.Beam(new Vector3(x, -high * 0.5f, -0.28f), new Vector3(x, high * 0.5f, -0.28f), 0.1f, 0.1f);
                foreach (float y in new[] { -0.42f, 0f, 0.42f }) k.Beam(new Vector3(x, y * high, -0.28f), new Vector3(x, y * high - 0.25f, -gap), 0.07f, 0.07f);
            }
            // the catwalk below it
            k.Box(new Vector3(0f, -high * 0.5f - 0.3f, -gap * 0.5f + 0.1f), new Vector3(wide, 0.05f, gap * 0.9f)); k.Beam(new Vector3(-wide * 0.5f, -high * 0.5f + 0.0f, 0.22f), new Vector3(wide * 0.5f, -high * 0.5f + 0.0f, 0.22f), 0.03f, 0.03f);
        }

        private static void ScreenWalls(CityContext c, DressKit k)
        {
            foreach (var s in Screens) { k.Place(s.at, s.yaw); Display(k, s.wide, s.high, s.picture, s.wide > 6f ? 1f : 0f, s.wide > 6f ? 0.13f : 0f); }
        }

        /// <summary>What an event or the run time moves: the two display walls, the jib of the crane, the drones. Objects of their own.</summary>
        private static void Movable(CityContext c, DressKit k, Transform home)
        {
            k.Rnd = c.Rng("dress loose");
            for (int i = 0; i < DropScreens.Length; i++)
            {
                var turn = Quaternion.Euler(0f, i == 0 ? 90f : -90f, 0f); k.Place(DropScreens[i], i == 0 ? 90f : -90f);
                Display(k, 12f, 7.7f, i, 0.95f, 0.1f); k.Loose(home, "Screen_D" + (i + 1), DropScreens[i], turn);
            }
            // the jib is the event's (CityCrane): two halves that hang from the peak drawn in Crane()
            for (int i = 0; i < Patrols.Length; i++) { var p = DroneAt(i, 0f, out var q); k.At = Matrix4x4.TRS(p, q, Vector3.one); Drone(k, false); k.Loose(home, "Drone_" + i, p, q); }
            // one that came down: on the roof of the shot bus and in the road beside it
            k.At = Matrix4x4.TRS(new Vector3(5.6f, 0.2f, 27.6f), Quaternion.Euler(24f, 40f, 12f), Vector3.one); Drone(k, true); k.Loose(home, "Drone_wreck", new Vector3(5.6f, 0.2f, 27.6f), Quaternion.identity);
        }

        /// <summary>1.9 m across: four rings, a flat body, a lamp below, a bar of light.</summary>
        private static void Drone(DressKit k, bool dead)
        {
            k.Mat(DressMat.Dark); k.Box(Vector3.zero, new Vector3(0.52f, 0.17f, 0.80f), 0.06f); k.Box(new Vector3(0f, 0.10f, -0.08f), new Vector3(0.34f, 0.08f, 0.46f), 0.03f);
            for (int i = 0; i < 4; i++)
            {
                if (dead && i == 2) continue; float x = i % 2 == 0 ? -0.62f : 0.62f, z = i < 2 ? -0.58f : 0.58f; Vector3 c = new Vector3(x, 0.05f, z);
                k.Mat(DressMat.Rubber); k.Beam(new Vector3(x * 0.3f, 0f, z * 0.4f), c, 0.07f, 0.05f, 0.01f);
                k.Mat(DressMat.Dark); k.Lathe(c, Vector3.up, new[] { new Vector2(0.36f, -0.07f), new Vector2(0.395f, -0.06f), new Vector2(0.40f, 0.05f), new Vector2(0.375f, 0.08f), new Vector2(0.35f, 0.05f), new Vector2(0.35f, -0.07f), new Vector2(0.36f, -0.07f) }, 20);
                k.Mat(DressMat.Rubber); k.Drum(c - Vector3.up * 0.05f, Vector3.up, 0.05f, 0.11f, 9, 0.01f); for (int b = 0; b < 3; b++) { var q = Quaternion.Euler(0f, b * 120f + i * 17f, 0f); k.Box(c + q * new Vector3(0f, 0.02f, 0.18f), new Vector3(0.045f, 0.006f, 0.32f), q * Quaternion.Euler(0f, 0f, 12f)); }
            }
            k.Drum(new Vector3(0f, -0.20f, 0.18f), Vector3.up, 0.10f, 0.12f, 12, 0.02f);
            if (dead) { k.Mat(DressMat.Pane); k.Drum(new Vector3(0f, -0.215f, 0.18f), Vector3.up, 0.08f, 0.02f, 12); return; }
            k.Mat(DressMat.Lamp); k.Drum(new Vector3(0f, -0.215f, 0.18f), Vector3.up, 0.08f, 0.02f, 12); k.Mat(DressMat.LampRed); k.Box(new Vector3(0f, 0.03f, -0.41f), new Vector3(0.30f, 0.03f, 0.02f)); k.Box(new Vector3(0f, 0.03f, 0.41f), new Vector3(0.30f, 0.03f, 0.02f));
        }

        /// <summary>Where a drone of the patrol is: from the clock alone, the same for everybody.</summary>
        internal static Vector3 DroneAt(int i, float t, out Quaternion turn)
        {
            var o = Patrols[i]; float high = i == 0 ? 17.5f : i == 1 ? 14.5f : 27f, round = i == 0 ? 74f : i == 1 ? 82f : 110f, dir = i == 1 ? -1f : 1f;
            Vector3 At(float s) { float a = s / round * 2f * Mathf.PI * dir + i * 2f; return new Vector3(o.x + o.z * Mathf.Cos(a), high + 0.7f * Mathf.Sin(s * 0.31f + i) + 0.12f * Mathf.Sin(s * 1.7f), o.y + o.w * Mathf.Sin(a)); }
            Vector3 p = At(t), v = At(t + 0.5f) - At(t - 0.5f); float bank = Mathf.Clamp(v.magnitude * 1.6f, 0f, 9f); v.y = 0f;
            turn = Quaternion.LookRotation(v.normalized) * Quaternion.Euler(bank, 0f, 3f * Mathf.Sin(t * 0.7f + i)); return p;
        }
    }

    /// <summary>What of the dressing lives at run time, in the trial and in the baked scene alike: starts the lights and fires of the war, the steam, the
    /// floor marks, and flies the drones.</summary>
    internal sealed class CityDressingLife : MonoBehaviour
    {
        private readonly List<Transform> _drones = new List<Transform>();
        private readonly List<Light> _beams = new List<Light>();

        private void Start()
        {
            if (!Application.isPlaying) return;
            var loose = transform.Find("Loose");
            for (int i = 0; loose != null && i < CityDressing.Patrols.Length; i++) { var d = loose.Find("Drone_" + i); if (d != null) _drones.Add(d); }
            if (SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null) return;
            if (LR2RunFlags.IsAutomatedRun && !LR2RunFlags.HasFlag("-lr2Look") && !LR2RunFlags.HasFlag("-lr2WarLights")) return;
            LR2WarLights.City(gameObject.scene);
            LR2Places.CityGround(gameObject.scene);
            var lib = LR2FxLibrary.Instance; int n = 0;
            foreach (var j in CityDressing.Jets())
            {
                n++;
                // steam that only rises drifts and rolls (a pressure jet out of a stack was a string of white dots at dusk); a cut pipe blows
                if (j.way.y > 0.9f && LR2SmokeColumns.Enabled) LR2SmokeColumns.Add(transform, j.at - Vector3.up * 0.12f, (j.strength > 0.9f ? 3.4f : 2.2f) + 1.4f * LR2FireKit.Rnd(4260, n), false, j.strength > 0.9f ? 0.5f : 0.36f, 0f, 4260 + n).Pale = true;
                else if (lib != null) LR2SteamLeak.Create(lib, transform, j.at, j.way, 4260 + n, LR2SteamLeak.FullReach * j.strength);
            }
            // the lamps the trial hung into the station until these were there
            foreach (var l in FindObjectsByType<Light>())
            {
                if (l.name == "TrialLamp") l.gameObject.SetActive(false);
                else if (l.name == "StreetLight") _street.Add(l);
                else if (l.name == "StationLight") _station.Add(l);
                else if (l.name == "RoomLight") _room.Add((l, l.intensity));
            }
            StartCoroutine(Darkness());
            if (LR2RunFlags.HasFlag("-lr2CityDressCost")) StartCoroutine(Cost());
            foreach (var d in _drones)
            {
                var go = new GameObject("Beam"); go.SetActive(false); go.transform.SetParent(d, false); go.transform.localPosition = new Vector3(0f, -0.24f, 0.18f); go.transform.localRotation = Quaternion.Euler(62f, 0f, 0f);
                var l = go.AddComponent<Light>(); l.type = LightType.Spot; l.color = new Color(0.86f, 0.93f, 1f); l.spotAngle = 24f; l.innerSpotAngle = 10f; l.range = 46f; l.shadows = LightShadows.None;
                var hd = go.AddComponent<HDAdditionalLightData>(); hd.affectsVolumetric = true; hd.volumetricDimmer = 0.06f; l.lightUnit = LightUnit.Candela; l.intensity = 700000f; go.SetActive(true); _beams.Add(l);
            }
        }

        private readonly List<Light> _street = new List<Light>(), _station = new List<Light>();
        private readonly List<(Light lamp, float day)> _room = new List<(Light, float)>();

        /// <summary>The picture of the storm is made dark by its exposure, so a lamp of one strength is a hint at dusk and nothing in the storm:
        /// the lamps grow with the darkness.</summary>
        private System.Collections.IEnumerator Darkness()
        {
            var wait = new WaitForSeconds(0.2f);
            // the lit windows of the town as well: seen by day as a yellow pane, in the storm as light
            var panes = new Dictionary<Material, Color>(); var walls = new HashSet<Material>();
            foreach (var r in transform.root.GetComponentsInChildren<MeshRenderer>(true))
                foreach (var m in r.sharedMaterials)
                    if (m != null && !panes.ContainsKey(m) && m.name.StartsWith("M_City_", System.StringComparison.Ordinal) && m.HasProperty("_EmissiveColorMap") && m.GetTexture("_EmissiveColorMap") != null) panes[m] = m.GetColor("_EmissiveColor");
                    else if (m != null && m.HasProperty("_UnlitColor") && m.name.StartsWith("M_City_Dress_Screen", System.StringComparison.Ordinal)) walls.Add(m);
            float shown = -1f, beam = LR2RunFlags.Number("-lr2CityBeamNight", 5000000f), screen = LR2RunFlags.Number("-lr2CityScreenNight", 3.4f);
            while (true)
            {
                float night = WeatherSystem.Night;
                foreach (var l in _street) if (l != null) l.intensity = Mathf.Lerp(CityDressing.StreetCandela, LR2RunFlags.Number("-lr2CityLampNight", 11000000f), night);
                foreach (var l in _station) if (l != null) l.intensity = Mathf.Lerp(CityDressing.StationCandela, 260000f, night);
                foreach (var l in _room) if (l.lamp != null) l.lamp.intensity = l.day * Mathf.Lerp(1f, 7f, night);
                foreach (var l in _beams) if (l != null) l.intensity = Mathf.Lerp(700000f, beam, night);
                if (Mathf.Abs(night - shown) > 0.02f) { shown = night; foreach (var m in walls) if (m != null) m.SetColor("_UnlitColor", Color.white * Mathf.Lerp(1.5f, screen, night)); foreach (var p in panes) if (p.Key != null) p.Key.SetColor("_EmissiveColor", p.Value * Mathf.Lerp(1f, 20f, night)); }
                yield return wait;
            }
        }

        private void OnDestroy() { if (gameObject.scene.name != CityPlan.SceneName) DressSkins.Forget(); }

        /// <summary>For the check (<c>-lr2CityDressCost</c>): everything drawn of the dressing on and off in turns, both frame times in the log.</summary>
        private System.Collections.IEnumerator Cost()
        {
            yield return new WaitForSeconds(12f);
            var clock = System.Diagnostics.Stopwatch.StartNew(); var order = new System.Random(5); var times = new[] { new List<float>(), new List<float>() };
            var mine = new List<Renderer>(GetComponentsInChildren<Renderer>(true)); var lights = new List<Light>(GetComponentsInChildren<Light>(true));
            for (int turn = 1; ; turn++)
            {
                int on = order.Next(2); foreach (var r in mine) if (r != null) r.forceRenderingOff = on == 0; foreach (var l in lights) if (l != null) l.enabled = on == 1;
                for (int i = 0; i < 24; i++) { clock.Restart(); yield return null; if (i >= 12) times[on].Add((float)clock.Elapsed.TotalMilliseconds); }
                if (turn % 20 != 0) continue;
                var a = times[0].ToArray(); var b = times[1].ToArray(); System.Array.Sort(a); System.Array.Sort(b);
                if (a.Length > 0 && b.Length > 0) Debug.Log($"[LR2] CITY dressing cost: off median {a[a.Length / 2]:F2} quarter {a[a.Length / 4]:F2} ({a.Length}), on median {b[b.Length / 2]:F2} quarter {b[b.Length / 4]:F2} ({b.Length}) ms");
            }
        }

        private void Update()
        {
            float t = Time.time;
            for (int i = 0; i < _drones.Count; i++)
            {
                if (_drones[i] == null) continue; var p = CityDressing.DroneAt(i, t, out var q); _drones[i].SetPositionAndRotation(p, q);
                if (i < _beams.Count) _beams[i].transform.localRotation = Quaternion.Euler(62f + 16f * Mathf.Sin(t * 0.37f + i), 24f * Mathf.Sin(t * 0.23f + i * 2f), 0f);
            }
        }
    }
}
