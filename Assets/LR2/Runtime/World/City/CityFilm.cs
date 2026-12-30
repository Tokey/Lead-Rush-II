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
                case 'A': return new[] { V("crossing", 9.2f, 1.7f, -4.6f, -45f, -40f, 78f, true), V("avenue", 5.5f, 1.7f, -41f, -14f, -24f, 72f), V("deck", 40f, 6.7f, 0.5f, -72f, -20f, 78f) };
                case 'C': return new[] { V("crossing", 10.5f, 1.7f, -2.5f, -150f, 12f, 72f), V("station", 7.5f, -3.4f, -20f, -14f, -8f, 78f), V("window", -14.2f, 6.6f, -13f, 78f, 18f, 65f) };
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
                    go.AddComponent<HDAdditionalCameraData>();
                    c.targetTexture = new RenderTexture(w, h, 24, RenderTextureFormat.ARGB32);
                    c.nearClipPlane = 0.05f; c.farClipPlane = 4000f;
                    c.fieldOfView = eye.fov;
                    c.transform.SetPositionAndRotation(eye.at, Quaternion.Euler(eye.pitch, eye.yaw, 0f));
                    cams.Add(c);
                }
                float Seconds() => e == 'A' ? host.Tower.Stands ? -1f : host.Tower.Seconds : host.Of("DCB".IndexOf(e)).Seconds;
                float from = LR2RunFlags.Number("-lr2CityFilmFrom", e == 'A' ? 0f : 6f), to = LR2RunFlags.Number("-lr2CityFilmTo", e == 'A' ? 45f : e == 'C' ? 26f : 17f), every = LR2RunFlags.Number("-lr2CityFilmEvery", 0.25f);
                while (Seconds() < Mathf.Max(0f, from - 0.5f)) yield return null;
                Time.captureDeltaTime = 1f / 32f;
                float next = from;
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
                    if (t < next) continue;
                    // the calm parts need fewer pictures
                    next += e == 'A' && (t < 11.5f || t > 31f) ? every * 6f : every;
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
                Destroy(tex);
                foreach (var c in cams) { var rt = c.targetTexture; c.targetTexture = null; rt.Release(); Destroy(c.gameObject); }
                Debug.Log($"[LR2] CITY FILM {e} done, {LR2CityDust.Describe()}");
            }
            if (LR2RunFlags.HasFlag("-lr2CityQuit")) { yield return new WaitForSecondsRealtime(0.5f); Application.Quit(0); }
        }
    }
}
