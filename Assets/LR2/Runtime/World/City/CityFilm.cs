using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using LR2.Core;
using UnityEngine;
using UnityEngine.Rendering.HighDefinition;

namespace LR2.World.City
{
    /// <summary>Lane D: film strips of the events. <c>-lr2CityFilm A</c> (or D, C, B, or several: <c>D,C</c>): a picture every 0.25 s from three fixed places into
    /// <c>&lt;-lr2OutDir&gt;/film/&lt;event&gt;_&lt;place&gt;_&lt;hundredths of a second&gt;.jpg</c>. The game's clock goes in even steps while it films, so that the pictures cost no
    /// moment of the event. <c>-lr2CityFilmFrom s</c>, <c>-lr2CityFilmTo s</c>, <c>-lr2CityFilmEvery s</c>, <c>-lr2CityFilmCam x,y,z,yaw,pitch,fov,name;...</c>.</summary>
    internal sealed class CityFilm : MonoBehaviour
    {
        private struct Eye { public string name; public Vector3 at; public float yaw, pitch, fov; public bool follows; }

        private static Eye[] Eyes(char e)
        {
            Eye V(string n, float x, float y, float z, float yaw, float pitch, float fov, bool follows = false) => new Eye { name = n, at = new Vector3(x, y, z), yaw = yaw, pitch = pitch, fov = fov, follows = follows };
            switch (e)
            {
                case 'A': return new[] { V("crossing", 12.6f, 1.7f, -7f, -52f, -40f, 78f, true), V("avenue", 5.5f, 1.7f, -41f, -14f, -24f, 72f), V("deck", 40f, 6.7f, 0.5f, -72f, -20f, 78f) };
                case 'C': return new[] { V("crossing", 9.6f, 2.4f, -3.4f, -138f, 21f, 72f), V("station", 7.5f, -3.4f, -20f, -14f, -8f, 78f), V("window", -1.2f, 2.1f, -16.4f, 40f, 16f, 72f) };
                case 'B': return new[] { V("street", 27f, 1.7f, -6f, -130f, -22f, 78f), V("deck", 32f, 6.7f, 0.5f, -118f, -12f, 78f), V("avenue", 3f, 1.7f, 2f, 128f, -20f, 70f) };
                default: return new[] { V("avenue", 2.5f, 1.7f, -31f, -28f, -16f, 72f), V("crossing", 1.5f, 1.7f, -6.5f, -125f, -10f, 78f), V("high", 13f, 9.5f, -28f, -62f, 14f, 65f) };
            }
        }

        private IEnumerator Start()
        {
            string which = LR2RunFlags.Text("-lr2CityFilm", "");
            if (which.Length == 0) yield break;
            string dir = Path.Combine(LR2RunFlags.Text("-lr2OutDir", "Logs/LR2_City"), "film");
            Directory.CreateDirectory(dir);
            string when = LR2RunFlags.Text("-lr2CityFilmWhen", "storm");
            if (when.Length > 0) WeatherSystem.s_darkAt = when == "storm" ? 0.5f : 0.03f;
            float step = 1f / LR2RunFlags.Number("-lr2CityFilmRate", 24f);
            foreach (string one in which.Split(','))
            {
                char e = one[0];
                var host = CityEventHost.Instance;
                var eyes = new List<Eye>(Eyes(e));
                string own = LR2RunFlags.Text("-lr2CityFilmCam", "");
                if (own.Length > 0)
                {
                    eyes.Clear();
                    foreach (string s in own.Split(';'))
                    {
                        var p = s.Split(',');
                        float N(int i) => float.Parse(p[i], CultureInfo.InvariantCulture);
                        eyes.Add(new Eye { at = new Vector3(N(0), N(1), N(2)), yaw = N(3), pitch = N(4), fov = N(5), name = p[6] });
                    }
                }
                var sizeText = LR2RunFlags.Text("-lr2CityFilmSize", "960x540").Split('x');
                int w = int.Parse(sizeText[0]), h = int.Parse(sizeText[1]);
                var cams = new List<Camera>();
                foreach (var eye in eyes)
                {
                    var go = new GameObject("CityFilm " + eye.name);
                    var c = go.AddComponent<Camera>();
                    go.AddComponent<HDAdditionalCameraData>().antialiasing = HDAdditionalCameraData.AntialiasingMode.SubpixelMorphologicalAntiAliasing;
                    c.targetTexture = new RenderTexture(w, h, 24, RenderTextureFormat.ARGB32);
                    c.nearClipPlane = 0.05f; c.farClipPlane = 4000f;
                    c.fieldOfView = eye.fov;
                    c.transform.SetPositionAndRotation(eye.at, Quaternion.Euler(eye.pitch, eye.yaw, 0f));
                    cams.Add(c);
                }
                if (LR2.UI.AIBotDebugHUD.Instance != null) Destroy(LR2.UI.AIBotDebugHUD.Instance.gameObject);
                if (LR2.Game.FlagZoneController.Instance != null) foreach (var r in LR2.Game.FlagZoneController.Instance.GetComponentsInChildren<Renderer>(true)) r.forceRenderingOff = true;
                LR2CityDust.Eyes = System.Array.ConvertAll(cams.ToArray(), c => c.transform.position);
                float Seconds() => e == 'A' ? host.Tower.Stands ? -1f : host.Tower.Seconds : host.Of("DCB".IndexOf(e)).Seconds;
                float from = LR2RunFlags.Number("-lr2CityFilmFrom", e == 'A' ? 0f : 6f), to = LR2RunFlags.Number("-lr2CityFilmTo", e == 'A' ? 45f : e == 'C' ? 26f : 17f), every = LR2RunFlags.Number("-lr2CityFilmEvery", 0.25f);
                // with several events in one run the film starts them itself, one after the other
                if (LR2RunFlags.HasFlag("-lr2CityFilmGo"))
                {
                    while (LR2.Game.MatchManager.Instance == null || LR2.Game.MatchManager.Instance.State != MatchState.Playing) yield return null;
                    yield return new WaitForSeconds(one == which.Split(',')[0] ? 14f : 2f);
                    if (e == 'A') host.Tower.Begin(0, 4242, null, false, true); else host.Begin("DCB".IndexOf(e), 4200 + "DCB".IndexOf(e), 0f, false);
                }
                while (Seconds() < Mathf.Max(0f, from - 0.5f)) yield return null;
                Time.captureDeltaTime = step;
                float next = from, began = Time.realtimeSinceStartup;
                var tex = new Texture2D(w, h, TextureFormat.RGB24, false);
                while (next <= to)
                {
                    yield return new WaitForEndOfFrame();
                    float t = Seconds();
                    if (t < 0f) break;
                    for (int i = 0; i < cams.Count; i++)
                    {
                        if (!eyes[i].follows) continue;
                        // as somebody would look: at the top while it falls, then at the heap
                        LR2CityTower.Track.At(1, t, out Vector3 at, out _, out _);
                        var want = Quaternion.LookRotation(at - eyes[i].at);
                        cams[i].transform.rotation = Quaternion.Slerp(cams[i].transform.rotation, Quaternion.Euler(Mathf.Clamp(Mathf.DeltaAngle(0f, want.eulerAngles.x), -62f, -8f), want.eulerAngles.y, 0f), 0.10f);
                    }
                    // between far moments the cameras rest and the clock runs faster
                    bool rests = next - t > 0.8f;
                    foreach (var c in cams) c.enabled = !rests;
                    Time.captureDeltaTime = rests ? 1f / 12f : step;
                    if (t < next) continue;
                    // the calm parts need fewer pictures
                    next += e != 'A' ? every : t > 45f ? 100f : t > 31f ? every * 14f : t < 12.5f ? every * 12f : every;
                    if (e == 'A' && next > 42f && t < 70f) { next = 78f; to = Mathf.Max(to, 78f); }
                    for (int i = 0; i < cams.Count; i++)
                    {
                        var was = RenderTexture.active;
                        RenderTexture.active = cams[i].targetTexture;
                        tex.ReadPixels(new Rect(0, 0, w, h), 0, 0);
                        RenderTexture.active = was;
                        File.WriteAllBytes(Path.Combine(dir, $"{e}_{eyes[i].name}_{Mathf.RoundToInt(t * 100f):00000}.jpg"), tex.EncodeToJPG(88));
                    }
                }
                Time.captureDeltaTime = 0f;
                Debug.Log(System.FormattableString.Invariant($"[LR2] CITY FILM {e}: {Time.realtimeSinceStartup - began:0.0} s for it"));
                Destroy(tex);
                LR2CityDust.Eyes = null;
                foreach (var c in cams) { var rt = c.targetTexture; c.targetTexture = null; rt.Release(); Destroy(c.gameObject); }
                Debug.Log($"[LR2] CITY FILM {e} done, {LR2CityDust.Describe()}");
            }
            if (LR2RunFlags.HasFlag("-lr2CityQuit")) { yield return new WaitForSecondsRealtime(0.5f); Application.Quit(0); }
        }
    }
}
