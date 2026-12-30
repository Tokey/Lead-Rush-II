using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using LR2.Core;
using LR2.Game;
using UnityEngine;
using UnityEngine.Rendering.HighDefinition;

namespace LR2.World.City
{
    /// <summary>
    /// Pictures of the city, the same six places for every lane (<see cref="CityPlan.Cameras"/>), into <c>&lt;-lr2OutDir&gt;/city</c>:
    /// <list type="bullet">
    /// <item><c>-lr2CityShots [dusk|storm|both]</c>: the six, by dusk and in the storm.</item>
    /// <item><c>-lr2CityShot x,y,z,yaw,pitch[,name][;...]</c>: places of one's own, in the same weathers.</item>
    /// <item><c>-lr2CityOnly deck,station</c>: only these of the six.</item>
    /// <item><c>-lr2CityShotSize 1920x1080</c>, <c>-lr2CityShotWait s</c> (first picture, seconds after the match begins, 8), <c>-lr2CityQuit</c>.</item>
    /// </list>
    /// The camera is one of its own, without HUD; the match goes on. Use <c>-lr2Look</c> with it, or the lamps, the rain and the storm of
    /// live play stay away.
    /// </summary>
    public sealed class CityShots : MonoBehaviour
    {
        private Camera _cam;
        private RenderTexture _rt;

        private IEnumerator Start()
        {
            string own = LR2RunFlags.Text("-lr2CityShot", "");
            bool six = LR2RunFlags.HasFlag("-lr2CityShots");
            if (!six && own.Length == 0) yield break;
            string when = LR2RunFlags.Text("-lr2CityShots", "both");
            if (when.StartsWith("-")) when = "both";
            var inv = CultureInfo.InvariantCulture;
            var places = new List<CityPlan.Cam>();
            string only = LR2RunFlags.Text("-lr2CityOnly", "");
            if (six) foreach (var c in CityPlan.Cameras) if (only.Length == 0 || System.Array.IndexOf(only.Split(','), c.name) >= 0) places.Add(c);
            int k = 0;
            foreach (string s in own.Split(new[] { ';' }, System.StringSplitOptions.RemoveEmptyEntries))
            {
                var p = s.Split(',');
                if (p.Length < 5) { Debug.LogWarning("[LR2] CITY SHOT not understood: " + s); continue; }
                places.Add(new CityPlan.Cam(p.Length > 5 ? p[5] : "own" + k++, new Vector3(float.Parse(p[0], inv), float.Parse(p[1], inv), float.Parse(p[2], inv)),
                    float.Parse(p[3], inv), float.Parse(p[4], inv), 70f));
            }
            string dir = Path.Combine(LR2RunFlags.Text("-lr2OutDir", "Logs/LR2_City"), "city");
            Directory.CreateDirectory(dir);
            float give = Time.realtimeSinceStartup + 60f;
            while (Time.realtimeSinceStartup < give && (MatchManager.Instance == null || MatchManager.Instance.State != MatchState.Playing)) yield return null;
            yield return new WaitForSecondsRealtime(LR2RunFlags.Number("-lr2CityShotWait", 8f));

            var size = LR2RunFlags.Text("-lr2CityShotSize", "1920x1080").Split('x');
            _rt = new RenderTexture(int.Parse(size[0]), int.Parse(size[1]), 24, RenderTextureFormat.ARGB32);
            _rt.Create();
            var go = new GameObject("CityShotCam");
            _cam = go.AddComponent<Camera>();
            go.AddComponent<HDAdditionalCameraData>().antialiasing = HDAdditionalCameraData.AntialiasingMode.SubpixelMorphologicalAntiAliasing;
            _cam.targetTexture = _rt;
            WeatherSystem.s_shotCamera = _cam;
            _cam.nearClipPlane = 0.05f;
            _cam.farClipPlane = 4000f;

            foreach (string w in when == "both" ? new[] { "dusk", "storm" } : new[] { when })
            {
                // the place in the match the weather is drawn for: near the start, and the middle, where the storm of every map stands
                WeatherSystem.s_darkAt = w == "storm" ? 0.5f : 0.03f;
                yield return new WaitForSecondsRealtime(w == "storm" ? 14f : 3f);
                foreach (var p in places)
                {
                    _cam.transform.SetPositionAndRotation(p.at, Quaternion.Euler(p.pitch, p.yaw, 0f));
                    _cam.fieldOfView = p.fov;
                    yield return new WaitForSecondsRealtime(3f);      // the exposure follows
                    yield return new WaitForEndOfFrame();
                    string file = Path.Combine(dir, $"{p.name}_{w}.png");
                    var was = RenderTexture.active;
                    RenderTexture.active = _rt;
                    var tex = new Texture2D(_rt.width, _rt.height, TextureFormat.RGB24, false);
                    tex.ReadPixels(new Rect(0, 0, _rt.width, _rt.height), 0, 0);
                    tex.Apply();
                    RenderTexture.active = was;
                    File.WriteAllBytes(file, tex.EncodeToPNG());
                    Destroy(tex);
                    Debug.Log($"[LR2] CITY SHOT {file}");
                }
            }
            _cam.targetTexture = null;
            Destroy(go);
            Debug.Log("[LR2] CITY SHOTS done");
            if (LR2RunFlags.HasFlag("-lr2CityQuit")) { yield return new WaitForSecondsRealtime(0.5f); Application.Quit(0); }
        }

        private void OnDestroy() { if (_rt != null) _rt.Release(); }
    }
}
