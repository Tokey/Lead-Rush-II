using System;
using System.Collections;
using System.IO;
using LR2.Core;
using UnityEngine;
using UnityEngine.Rendering.HighDefinition;
using UnityEngine.SceneManagement;

namespace LR2.World
{
    /// <summary>
    /// B213 check: with <c>-lr2LightShots</c> (usually with -lr2AimBench -lr2BenchScene X), once a map is playing this captures
    /// the same views with the physical sky and with the HDRI sky: one toward the directional light (the HDRI's sun glow must sit
    /// where the physical sky draws the sun disc) and four level compass views. PNGs go to &lt;-lr2OutDir&gt;/lightshots.
    /// </summary>
    public class LightingShots : MonoBehaviour
    {
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Boot()
        {
            if (!LR2Edition.Research || !LR2GraphicsCli.LightShots || FindAnyObjectByType<LightingShots>() != null) return;
            var go = new GameObject("[LR2 LightingShots]");
            DontDestroyOnLoad(go);
            go.AddComponent<LightingShots>();
        }

        private string _out;

        private IEnumerator Start()
        {
            var args = Environment.GetCommandLineArgs();
            string outDir = "Logs/LR2_Media";
            for (int i = 0; i < args.Length - 1; i++) if (args[i] == "-lr2OutDir") outDir = args[i + 1];
            _out = Path.Combine(outDir, "lightshots");
            Directory.CreateDirectory(_out);

            // wait for a map (not the menu) with a sun, then let the match settle
            float give = Time.realtimeSinceStartup + 90f;
            while (Time.realtimeSinceStartup < give)
            {
                var mm = LR2.Game.MatchManager.Instance;
                if (mm != null && mm.State == MatchState.Playing && !SceneManager.GetActiveScene().name.Contains("Menu")) break;
                yield return null;
            }
            yield return new WaitForSecondsRealtime(3f);

            string scene = SceneManager.GetActiveScene().name;
            Light sun = RenderSettings.sun;
            if (sun == null)
                foreach (var l in FindObjectsByType<Light>())
                    if (l.type == LightType.Directional && (sun == null || l.intensity > sun.intensity)) sun = l;
            Vector3 eye = Camera.main != null ? Camera.main.transform.position : new Vector3(0f, 1.7f, 0f);
            // the sky views need open sky: under a roof, stand on top of it
            if (Physics.Raycast(eye, Vector3.up, 80f, ~0, QueryTriggerInteraction.Ignore)
                && Physics.Raycast(eye + Vector3.up * 80f, Vector3.down, out var top, 80f, ~0, QueryTriggerInteraction.Ignore))
                eye = top.point + Vector3.up * 1.7f;
            var weather = WeatherSystem.Instance;
            if (weather != null && weather.ForceWeatherNow(WeatherKind.DuskClear))
            {
                weather.EndThunderRain();   // MatchManager opens every match with a 38 s thunder shower
                yield return new WaitForSecondsRealtime(10f);   // the cloud deck eases out over ~7 s
            }

            var camGo = new GameObject("LightShotCam");
            var cam = camGo.AddComponent<Camera>();
            camGo.AddComponent<HDAdditionalCameraData>();
            // rendered into its own texture: the spectator camera and HUD canvases would otherwise draw over a screen capture
            var rt = new RenderTexture(1280, 720, 24, RenderTextureFormat.ARGB32);
            rt.Create();
            cam.targetTexture = rt;
            _rt = rt;
            cam.fieldOfView = 60f;
            cam.nearClipPlane = 0.05f;
            cam.farClipPlane = 4000f;
            camGo.transform.position = eye;

            int restore = LR2GraphicsCli.SkyOverride;
            for (int mode = 0; mode <= 1; mode++)
            {
                LR2GraphicsCli.SkyOverride = mode;
                LR2RayTracingController.ApplyAll();
                yield return new WaitForSecondsRealtime(2.5f);   // sky, ambient probe and reflection probe update
                string tag = mode == 0 ? "physical" : "hdri";
                Note($"{scene} {tag}: {LR2RayTracingController.LastState}");
                yield return GameShot($"{scene}_{tag}_game");   // what the player sees, HUD included
                if (sun != null)
                {
                    Vector3 toSun = -sun.transform.forward;
                    camGo.transform.rotation = Quaternion.LookRotation(toSun, Vector3.up);
                    yield return Shot($"{scene}_{tag}_sun");
                    // level view under the sun, where the horizon and the light direction meet
                    var flat = new Vector3(toSun.x, 0.08f, toSun.z);
                    camGo.transform.rotation = Quaternion.LookRotation(flat, Vector3.up);
                    yield return Shot($"{scene}_{tag}_undersun");
                }
                string[] dirs = { "N", "E", "S", "W" };
                for (int d = 0; d < 4; d++)
                {
                    camGo.transform.rotation = Quaternion.Euler(-4f, d * 90f, 0f);
                    yield return Shot($"{scene}_{tag}_{dirs[d]}");
                }
            }
            // the same skies in a thunderstorm: the HDRI sky must close over and darken as the physical one does
            if (weather != null && weather.ForceWeatherNow(WeatherKind.Thunderstorm))
            {
                yield return new WaitForSecondsRealtime(10f);
                for (int mode = 0; mode <= 1; mode++)
                {
                    LR2GraphicsCli.SkyOverride = mode;
                    LR2RayTracingController.ApplyAll();
                    yield return new WaitForSecondsRealtime(2.5f);
                    string tag = (mode == 0 ? "physical" : "hdri") + "_storm";
                    Note($"{scene} {tag}: {LR2RayTracingController.LastState}");
                    if (sun != null)
                    {
                        Vector3 toSun = -sun.transform.forward;
                        camGo.transform.rotation = Quaternion.LookRotation(new Vector3(toSun.x, 0.08f, toSun.z), Vector3.up);
                        yield return Shot($"{scene}_{tag}_undersun");
                    }
                    camGo.transform.rotation = Quaternion.Euler(-4f, 0f, 0f);
                    yield return Shot($"{scene}_{tag}_N");
                }
            }
            LR2GraphicsCli.SkyOverride = restore;
            LR2RayTracingController.ApplyAll();
            cam.targetTexture = null;
            Destroy(camGo);
            rt.Release();
            Destroy(rt);
            Note("lightshots done");
        }

        private RenderTexture _rt;

        private IEnumerator Shot(string name)
        {
            yield return new WaitForSecondsRealtime(1.2f);   // auto exposure adapts to the new view
            yield return new WaitForEndOfFrame();
            var prev = RenderTexture.active;
            RenderTexture.active = _rt;
            var tex = new Texture2D(_rt.width, _rt.height, TextureFormat.RGB24, false);
            tex.ReadPixels(new Rect(0, 0, _rt.width, _rt.height), 0, 0);
            tex.Apply();
            RenderTexture.active = prev;
            File.WriteAllBytes(Path.Combine(_out, name + ".png"), tex.EncodeToPNG());
            Destroy(tex);
        }

        private IEnumerator GameShot(string name)
        {
            yield return new WaitForEndOfFrame();
            var tex = ScreenCapture.CaptureScreenshotAsTexture();
            File.WriteAllBytes(Path.Combine(_out, name + ".png"), tex.EncodeToPNG());
            Destroy(tex);
        }

        private void Note(string s)
        {
            Debug.Log("[LR2] LIGHTSHOTS " + s);
            File.AppendAllText(Path.Combine(_out, "lightshots_log.txt"), $"{DateTime.Now:HH:mm:ss} {s}\n");
        }
    }
}
