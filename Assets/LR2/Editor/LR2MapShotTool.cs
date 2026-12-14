using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using LR2.Game;
using LR2.World;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.HighDefinition;
using Object = UnityEngine.Object;

namespace LR2.EditorTools
{
    /// <summary>
    /// Edit-mode review shots of every map (B214, 12-13). For each scene it renders close-ups of the objects whose
    /// names start with a given prefix (default "RS_", the reskin pass), eye-height views from spawn points, and the
    /// scene's main camera if it has one. Nothing in the scene is changed or saved.
    ///
    /// Unity -batchmode -executeMethod LR2.EditorTools.LR2MapShotTool.ShotsBatch -lr2ShotLabel &lt;label&gt;
    ///   [-lr2ShotMatch RS_,SkyTower] [-lr2ShotPerKind 2] [-lr2ShotEyeViews 6] [-lr2ShotScenes LR2_Saltworks,LR2_Foundry]
    /// Output: Logs/LR2_MapShots/&lt;label&gt;/&lt;scene&gt;/&lt;nn&gt;_&lt;kind&gt;.png and Logs/LR2_MapShots/&lt;label&gt;/index.tsv
    /// Run it in its own Unity process: the all-maps build plus renders in one process hit the commit limit on 12-13.
    /// </summary>
    public static class LR2MapShotTool
    {
        private const int W = 1280, H = 720;

        public static void ShotsBatch()
        {
            int code = 0;
            try { RunAll(); }
            catch (Exception e) { Debug.LogError($"[LR2] Map shots FAILED: {e}"); code = 1; }
            if (Application.isBatchMode) EditorApplication.Exit(code);
        }

        private static string Arg(string name, string fallback)
        {
            var a = Environment.GetCommandLineArgs();
            int i = Array.IndexOf(a, name);
            return i >= 0 && i + 1 < a.Length ? a[i + 1] : fallback;
        }

        private static void RunAll()
        {
            string label = Arg("-lr2ShotLabel", "shots");
            string[] match = Arg("-lr2ShotMatch", "RS_").Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries);
            int perKind = Mathf.Clamp(int.TryParse(Arg("-lr2ShotPerKind", "2"), out int pk) ? pk : 2, 1, 20);
            int eyeViews = Mathf.Clamp(int.TryParse(Arg("-lr2ShotEyeViews", "6"), out int ev) ? ev : 6, 0, 40);
            var scenes = new List<string>(LR2Session.MapScenes) { "LR2_MainMenu" };
            string only = Arg("-lr2ShotScenes", "");
            if (only.Length > 0) scenes = only.Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries).ToList();

            string outRoot = Path.Combine(Directory.GetCurrentDirectory(), "Logs", "LR2_MapShots", label);
            Directory.CreateDirectory(outRoot);
            var index = new StringBuilder("scene\tfile\tkind\tobject\tcamera\tlook\tluminance\n");
            int total = 0;

            foreach (string sceneName in scenes)
            {
                string scenePath = $"Assets/LR2/Scenes/{sceneName}.unity";
                if (!File.Exists(scenePath)) { Debug.LogWarning($"[LR2] Map shots: no scene at {scenePath}"); continue; }
                EditorSceneManager.OpenScene(scenePath, OpenSceneMode.Single);
                Physics.SyncTransforms();
                string dir = Path.Combine(outRoot, sceneName);
                Directory.CreateDirectory(dir);
                Light sun = FindSun();
                int n = 0;

                // 1. Close-ups, grouped by kind so each kind of re-dressed object is seen at least once.
                var groups = new SortedDictionary<string, List<Transform>>(StringComparer.Ordinal);
                foreach (var t in Object.FindObjectsByType<Transform>())
                {
                    if (t == null || !match.Any(m => t.name.StartsWith(m, StringComparison.Ordinal))) continue;
                    string kind = KindOf(t);
                    if (!groups.TryGetValue(kind, out var list)) groups[kind] = list = new List<Transform>();
                    list.Add(t);
                }
                foreach (var kv in groups)
                {
                    var list = kv.Value.OrderBy(t => t.position.x).ThenBy(t => t.position.z).ThenBy(t => t.position.y).ToList();
                    int take = Mathf.Min(perKind, list.Count);
                    for (int k = 0; k < take; k++)
                    {
                        Transform t = list[(int)((long)k * list.Count / take)];
                        if (!TryBounds(t, out Bounds b)) continue;
                        PlaceCloseUp(b, t, sun, out Vector3 pos, out Vector3 look);
                        string file = $"{n:00}_{Safe(kv.Key)}.png";
                        float lum = Render(pos, look, 50f, Path.Combine(dir, file));
                        index.Append($"{sceneName}\t{file}\t{kv.Key} ({list.Count} in scene)\t{PathOf(t)}\t{V(pos)}\t{V(look)}\t{lum:0.00}\n");
                        n++;
                    }
                }

                // 2. What a player sees first: eye height at spawn points, looking toward the middle of the arena.
                var spawns = Object.FindObjectsByType<SpawnPoint>()
                    .OrderBy(s => s.transform.position.x).ThenBy(s => s.transform.position.z).ToList();
                if (spawns.Count > 0 && eyeViews > 0)
                {
                    Vector3 mid = Vector3.zero;
                    foreach (var s in spawns) mid += s.transform.position;
                    mid /= spawns.Count;
                    int take = Mathf.Min(eyeViews, spawns.Count);
                    for (int k = 0; k < take; k++)
                    {
                        Transform s = spawns[(int)((long)k * spawns.Count / take)].transform;
                        Vector3 pos = s.position + Vector3.up * 1.62f;
                        Vector3 flat = mid - s.position; flat.y = 0f;
                        Vector3 dir3 = flat.sqrMagnitude > 9f ? flat.normalized : s.forward;
                        string file = $"{n:00}_eye_{k}.png";
                        float lum = Render(pos, pos + dir3 * 10f, 58f, Path.Combine(dir, file));
                        index.Append($"{sceneName}\t{file}\teye view\t{PathOf(s)}\t{V(pos)}\t{V(pos + dir3 * 10f)}\t{lum:0.00}\n");
                        n++;
                    }
                }

                // 3. The scene's own camera (the menu backdrop is framed by it).
                Camera main = Object.FindObjectsByType<Camera>().FirstOrDefault(c => c != null && c.CompareTag("MainCamera"));
                if (main != null)
                {
                    string file = $"{n:00}_maincamera.png";
                    Vector3 pos = main.transform.position;
                    float lum = Render(pos, pos + main.transform.forward * 10f, main.fieldOfView, Path.Combine(dir, file));
                    index.Append($"{sceneName}\t{file}\tmain camera\t{PathOf(main.transform)}\t{V(pos)}\t{V(pos + main.transform.forward * 10f)}\t{lum:0.00}\n");
                    n++;
                }

                total += n;
                Debug.Log($"[LR2] Map shots {sceneName}: {n} images, {groups.Count} kinds matched");
                File.WriteAllText(Path.Combine(outRoot, "index.tsv"), index.ToString());
                EditorUtility.UnloadUnusedAssetsImmediate();
                GC.Collect();
            }
            Debug.Log($"[LR2] Map shots: {total} images in {outRoot}");
        }

        /// <summary>"RS_Visual" under "SM_Crate_01 (3)" is kind "SM_Crate_01"; "RS_Crane" under "SM_Crane_02" is "Crane@SM_Crane_02".</summary>
        private static string KindOf(Transform t)
        {
            string parent = t.parent != null ? Regex.Replace(t.parent.name, @"\s*\(\d+\)$", "") : "";
            if (!parent.StartsWith("SM_", StringComparison.Ordinal)) parent = Regex.Replace(parent, @"[_\s]?\d+$", "");
            if (t.name == "RS_Visual") return parent.Length > 0 ? parent : "Visual";
            string own = Regex.Replace(t.name, @"^[A-Za-z]{1,4}_", "");
            return parent.Length > 0 ? $"{own}@{parent}" : own;
        }

        private static bool TryBounds(Transform t, out Bounds b)
        {
            b = new Bounds(t.position, Vector3.zero);
            bool has = false;
            foreach (var r in t.GetComponentsInChildren<Renderer>(false))
            {
                if (r == null || !r.enabled) continue;
                if (!has) { b = r.bounds; has = true; } else b.Encapsulate(r.bounds);
            }
            return has;
        }

        private static void PlaceCloseUp(Bounds b, Transform target, Light sun, out Vector3 pos, out Vector3 look)
        {
            look = b.center;
            float radius = Mathf.Max(b.extents.magnitude, 0.35f);
            float dist = Mathf.Clamp(radius * 2.4f, 1.8f, 70f);
            Vector3 toSun = sun != null ? -sun.transform.forward : new Vector3(0.4f, 0.8f, 0.3f);
            Vector3 sunFlat = new Vector3(toSun.x, 0f, toSun.z);
            sunFlat = sunFlat.sqrMagnitude > 1e-4f ? sunFlat.normalized : Vector3.forward;
            Transform root = target.parent != null ? target.parent : target;
            float best = float.NegativeInfinity;
            pos = b.center + new Vector3(dist * 0.7f, dist * 0.35f, dist * 0.6f);
            for (int e = 0; e < 3; e++)
            {
                float elev = e == 0 ? 14f : e == 1 ? 28f : 45f;
                for (int a = 0; a < 16; a++)
                {
                    float az = a * 22.5f;
                    Vector3 d = Quaternion.Euler(-elev, az, 0f) * Vector3.forward; // from the object toward the camera
                    Vector3 p = b.center + d * dist;
                    float score = -3f * e;
                    if (Physics.CheckSphere(p, 0.25f, ~0, QueryTriggerInteraction.Ignore)) score -= 100f;
                    if (Physics.Linecast(p, b.center, out RaycastHit hit, ~0, QueryTriggerInteraction.Ignore) && !hit.transform.IsChildOf(root))
                        score -= 20f + 60f * (1f - hit.distance / dist);
                    score += 8f * Vector3.Dot(new Vector3(d.x, 0f, d.z).normalized, sunFlat); // camera on the lit side
                    float rel = Mathf.Repeat(az - root.eulerAngles.y, 90f);                   // three-quarter view, not dead-on
                    score += 4f * (1f - Mathf.Abs(rel - 40f) / 50f);
                    if (score > best) { best = score; pos = p; }
                }
            }
        }

        /// <summary>Renders one PNG and returns its average sRGB luminance. Edit-mode auto exposure often has not
        /// settled, so an out-of-range image is re-rendered with a fixed exposure stepped toward mid grey.</summary>
        private static float Render(Vector3 pos, Vector3 look, float fov, string path)
        {
            var camGo = new GameObject("[LR2_ShotCamera]") { hideFlags = HideFlags.HideAndDontSave };
            camGo.transform.position = pos;
            camGo.transform.LookAt(look, Vector3.up);
            var cam = camGo.AddComponent<Camera>();
            cam.fieldOfView = fov;
            cam.nearClipPlane = 0.1f;
            cam.farClipPlane = 900f;
            cam.clearFlags = CameraClearFlags.Skybox;
            var hd = camGo.AddComponent<HDAdditionalCameraData>();
            hd.clearColorMode = HDAdditionalCameraData.ClearColorMode.Sky;
            hd.volumeLayerMask = ~0;
            hd.antialiasing = HDAdditionalCameraData.AntialiasingMode.SubpixelMorphologicalAntiAliasing;

            var rt = new RenderTexture(W, H, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB) { antiAliasing = 1 };
            rt.Create();
            cam.targetTexture = rt;
            var tex = new Texture2D(W, H, TextureFormat.RGB24, false, false);
            GameObject volGo = null;
            VolumeProfile profile = null;
            float lum = 0f;
            try
            {
                for (int i = 0; i < 4; i++) cam.Render();
                lum = Read(rt, tex);
                float ev = 11f;
                Exposure exp = null;
                for (int pass = 0; pass < 4 && (lum < 0.2f || lum > 0.62f); pass++)
                {
                    if (exp == null)
                    {
                        volGo = new GameObject("[LR2_ShotExposure]") { hideFlags = HideFlags.HideAndDontSave };
                        var vol = volGo.AddComponent<Volume>();
                        vol.isGlobal = true;
                        vol.priority = 5000f;
                        profile = ScriptableObject.CreateInstance<VolumeProfile>();
                        profile.hideFlags = HideFlags.HideAndDontSave;
                        exp = profile.Add<Exposure>(true);
                        exp.mode.Override(ExposureMode.Fixed);
                        vol.sharedProfile = profile;
                    }
                    else
                    {
                        // Linear light is roughly the sRGB value to the power 2.2; one EV halves it.
                        float step = Mathf.Log(Mathf.Pow(Mathf.Max(lum, 0.01f), 2.2f) / Mathf.Pow(0.36f, 2.2f), 2f);
                        ev += Mathf.Clamp(step, -4f, 4f);
                    }
                    exp.fixedExposure.Override(ev);
                    cam.Render();
                    cam.Render();
                    lum = Read(rt, tex);
                }
                File.WriteAllBytes(path, tex.EncodeToPNG());
            }
            finally
            {
                RenderTexture.active = null;
                cam.targetTexture = null;
                rt.Release();
                Object.DestroyImmediate(rt);
                Object.DestroyImmediate(tex);
                Object.DestroyImmediate(camGo);
                if (profile != null) Object.DestroyImmediate(profile);
                if (volGo != null) Object.DestroyImmediate(volGo);
            }
            return lum;
        }

        private static float Read(RenderTexture rt, Texture2D tex)
        {
            RenderTexture.active = rt;
            tex.ReadPixels(new Rect(0, 0, W, H), 0, 0, false);
            tex.Apply(false, false);
            Color32[] px = tex.GetPixels32();
            int stride = Mathf.Max(1, px.Length / 2048);
            double sum = 0.0;
            int count = 0;
            for (int i = 0; i < px.Length; i += stride)
            {
                sum += (0.2126 * px[i].r + 0.7152 * px[i].g + 0.0722 * px[i].b) / 255.0;
                count++;
            }
            return count > 0 ? (float)(sum / count) : 0.5f;
        }

        private static Light FindSun()
        {
            Light best = null;
            foreach (var l in Object.FindObjectsByType<Light>())
                if (l != null && l.enabled && l.type == LightType.Directional && (best == null || l.intensity > best.intensity)) best = l;
            return best;
        }

        private static string Safe(string s) => Regex.Replace(s, @"[^A-Za-z0-9_@\-]", "_");

        private static string V(Vector3 v) => $"{v.x:0.0},{v.y:0.0},{v.z:0.0}";

        private static string PathOf(Transform t)
        {
            var parts = new List<string>();
            for (Transform p = t; p != null; p = p.parent) parts.Add(p.name);
            parts.Reverse();
            return string.Join("/", parts);
        }
    }
}
