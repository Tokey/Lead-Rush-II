#if UNITY_EDITOR
using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.HighDefinition;

namespace LR2.EditorTools
{
    /// <summary>
    /// B264: pictures of a gun for judging its surface: both sides, the view from behind the gun, and close-ups, in the
    /// light of a map. Arguments: -lr2Gun AK12,Mk18  -lr2ShotScene LR2_TestRange  -lr2ShotOut folder  -lr2ShotEv 13 (fixed exposure).
    /// </summary>
    public static class LR2GunSurfaceShots
    {
        private const int W = 1920, H = 1080;

        public static void ShotsBatch()
        {
            int code = 0;
            try { Run(); Debug.Log("[LR2] Batch: gun shots done"); }
            catch (Exception e) { Debug.LogError("[LR2] Batch: gun shots FAILED: " + e); code = 1; }
            EditorApplication.Exit(code);
        }

        private static string Arg(string name, string fallback)
        {
            var a = Environment.GetCommandLineArgs();
            int i = Array.IndexOf(a, name);
            return i >= 0 && i + 1 < a.Length ? a[i + 1] : fallback;
        }

        internal static void Run()
        {
            string outDir = Arg("-lr2ShotOut", Path.Combine(Directory.GetCurrentDirectory(), "Logs", "GunShots"));
            Directory.CreateDirectory(outDir);
            EditorSceneManager.OpenScene($"Assets/LR2/Scenes/{Arg("-lr2ShotScene", "LR2_TestRange")}.unity", OpenSceneMode.Single);
            Physics.SyncTransforms();
            Vector3 at = new Vector3(0f, 1.5f, 0f);
            Vector3 want = Vector3.zero;
            string spot = Arg("-lr2ShotAt", "");
            if (spot.Length > 0) { var s = spot.Split(',').Select(v => float.Parse(v, System.Globalization.CultureInfo.InvariantCulture)).ToArray(); want = new Vector3(s[0], 0f, s[1]); }
            if (Physics.Raycast(want + Vector3.up * 200f, Vector3.down, out RaycastHit hit, 400f, ~0, QueryTriggerInteraction.Ignore)) at = hit.point + Vector3.up * 1.5f;
            Light sun = UnityEngine.Object.FindObjectsByType<Light>(FindObjectsSortMode.None).Where(l => l.type == LightType.Directional && l.enabled).OrderByDescending(l => l.intensity).FirstOrDefault();
            // the sun rakes over the gun's right side from the front
            float yaw = 0f;
            if (sun != null)
            {
                Vector3 toSun = -sun.transform.forward; toSun.y = 0f;
                if (toSun.sqrMagnitude > 1e-4f) yaw = Quaternion.LookRotation(toSun.normalized).eulerAngles.y - 55f;
            }
            float ev = float.TryParse(Arg("-lr2ShotEv", ""), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float fixedEv) ? fixedEv : float.NaN;

            foreach (string id in Arg("-lr2Gun", "AK12").Split(','))
            {
                var pf = AssetDatabase.LoadAssetAtPath<GameObject>($"Assets/LR2/Prefabs/Weapons/LR2_{id}.prefab");
                if (pf == null) continue;
                var go = (GameObject)PrefabUtility.InstantiatePrefab(pf);
                go.transform.SetPositionAndRotation(at, Quaternion.Euler(0f, yaw, 0f));
                foreach (var ps in go.GetComponentsInChildren<ParticleSystem>(true)) ps.gameObject.SetActive(false);
                foreach (var l in go.GetComponentsInChildren<Light>(true)) l.enabled = false;
                foreach (var c in go.GetComponentsInChildren<Camera>(true)) c.enabled = false;
                Bounds b = new Bounds(at, Vector3.zero); bool any = false;
                foreach (var r in go.GetComponentsInChildren<SkinnedMeshRenderer>(false))
                {
                    r.updateWhenOffscreen = true;
                    var m = new Mesh(); r.BakeMesh(m, true);
                    foreach (var v in m.vertices) { Vector3 w = r.transform.TransformPoint(v); if (!any) { b = new Bounds(w, Vector3.zero); any = true; } else b.Encapsulate(w); }
                    UnityEngine.Object.DestroyImmediate(m);
                }
                Transform g = go.transform;
                Vector3 lc = g.InverseTransformPoint(b.center);
                float len = Mathf.Max(0.2f, Vector3.Dot(b.size, new Vector3(Mathf.Abs(g.forward.x), Mathf.Abs(g.forward.y), Mathf.Abs(g.forward.z))));
                Vector3 P(float x, float y, float z) => g.TransformPoint(lc + new Vector3(x, y, z));
                float side = len * 0.5f / Mathf.Tan(14f * Mathf.Deg2Rad) / 1.6f;
                float up = 0.05f;   // the middle of the bounds lies under the receiver: grip and magazine pull it down
                var views = new (string name, Vector3 eye, Vector3 look, float fov)[]
                {
                    ("right", P(side, 0.05f, 0f), P(0f, 0f, 0f), 30f),
                    ("left", P(-side, 0.05f, 0f), P(0f, 0f, 0f), 30f),
                    ("hip", P(-0.09f, up + 0.13f, -len * 0.30f), P(0.03f, up - 0.02f, len * 0.5f), 68f),
                    ("aim", P(0f, up + 0.075f, -len * 0.42f), P(0f, up + 0.05f, len * 0.5f), 45f),
                    ("receiver", P(0.30f, up + 0.07f, -len * 0.10f), P(0f, up, -len * 0.06f), 30f),
                    ("receiver_left", P(-0.30f, up + 0.08f, -len * 0.02f), P(0f, up, -len * 0.08f), 30f),
                    ("front", P(0.18f, up + 0.07f, len * 0.5f + 0.12f), P(0f, up, len * 0.28f), 30f),
                    ("mag", P(0.24f, -0.10f, len * 0.06f), P(0f, -0.07f, -len * 0.02f), 30f),
                    ("macro", P(0.10f, up + 0.045f, -len * 0.09f), P(0f, up + 0.005f, -len * 0.07f), 26f),
                    ("top", P(0.04f, up + 0.30f, -len * 0.15f), P(0f, up, 0f), 40f),
                };
                foreach (var v in views)
                {
                    float used = Render(v.eye, v.look, v.fov, Path.Combine(outDir, $"{id}_{v.name}.png"), ev);
                    if (float.IsNaN(ev)) ev = used; GC.Collect();   // each picture holds 100 MB of pixels
                }
                Debug.Log($"[LR2] gun shots {id}: {views.Length} pictures at exposure {ev:0.0} in {outDir}");
                UnityEngine.Object.DestroyImmediate(go); EditorUtility.UnloadUnusedAssetsImmediate();
            }
        }

        private static float Render(Vector3 pos, Vector3 look, float fov, string path, float ev)
        {
            var camGo = new GameObject("[LR2_GunShotCamera]") { hideFlags = HideFlags.HideAndDontSave };
            camGo.transform.position = pos;
            camGo.transform.LookAt(look, Vector3.up);
            var cam = camGo.AddComponent<Camera>();
            cam.fieldOfView = fov; cam.nearClipPlane = 0.02f; cam.farClipPlane = 900f;
            var hd = camGo.AddComponent<HDAdditionalCameraData>();
            hd.clearColorMode = HDAdditionalCameraData.ClearColorMode.Sky;
            hd.volumeLayerMask = ~0;
            hd.antialiasing = HDAdditionalCameraData.AntialiasingMode.SubpixelMorphologicalAntiAliasing;
            var rt = new RenderTexture(W * 2, H * 2, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
            rt.Create();
            cam.targetTexture = rt;
            var tex = new Texture2D(W * 2, H * 2, TextureFormat.RGB24, false, false);
            var volGo = new GameObject("[LR2_GunShotExposure]") { hideFlags = HideFlags.HideAndDontSave };
            var vol = volGo.AddComponent<Volume>();
            vol.isGlobal = true; vol.priority = 5000f;
            var profile = ScriptableObject.CreateInstance<VolumeProfile>();
            var exp = profile.Add<Exposure>(true);
            exp.mode.Override(ExposureMode.Fixed);
            var dof = profile.Add<DepthOfField>(true); dof.focusMode.Override(DepthOfFieldMode.Off);
            var blur = profile.Add<MotionBlur>(true); blur.intensity.Override(0f);
            vol.sharedProfile = profile;
            try
            {
                bool search = float.IsNaN(ev);
                if (search) ev = 12f;
                for (int pass = 0; pass < 6; pass++)
                {
                    exp.fixedExposure.Override(ev);
                    for (int i = 0; i < 3; i++) cam.Render();
                    RenderTexture.active = rt;
                    tex.ReadPixels(new Rect(0, 0, W * 2, H * 2), 0, 0, false);
                    tex.Apply(false, false);
                    if (!search) break;
                    var px = tex.GetPixels32(); double sum = 0; int n = 0;
                    for (int i = 0; i < px.Length; i += 997) { sum += (0.2126 * px[i].r + 0.7152 * px[i].g + 0.0722 * px[i].b) / 255.0; n++; }
                    float lum = (float)(sum / n);
                    if (lum > 0.30f && lum < 0.46f) break;
                    ev += Mathf.Clamp(Mathf.Log(Mathf.Pow(Mathf.Max(lum, 0.01f), 2.2f) / Mathf.Pow(0.38f, 2.2f), 2f), -4f, 4f);
                }
                // half size: four samples per pixel
                var small = new Texture2D(W, H, TextureFormat.RGB24, false, false);
                var src = tex.GetPixels32(); var dst = new Color32[W * H];
                for (int y = 0; y < H; y++)
                    for (int x = 0; x < W; x++)
                    {
                        int i = (y * 2) * (W * 2) + x * 2;
                        Color32 a = src[i], b = src[i + 1], c = src[i + W * 2], d = src[i + W * 2 + 1];
                        dst[y * W + x] = new Color32((byte)((a.r + b.r + c.r + d.r + 2) / 4), (byte)((a.g + b.g + c.g + d.g + 2) / 4), (byte)((a.b + b.b + c.b + d.b + 2) / 4), 255);
                    }
                small.SetPixels32(dst);
                File.WriteAllBytes(path, small.EncodeToPNG());
                UnityEngine.Object.DestroyImmediate(small);
            }
            finally
            {
                RenderTexture.active = null;
                cam.targetTexture = null;
                rt.Release();
                UnityEngine.Object.DestroyImmediate(rt);
                UnityEngine.Object.DestroyImmediate(tex);
                UnityEngine.Object.DestroyImmediate(camGo);
                UnityEngine.Object.DestroyImmediate(profile);
                UnityEngine.Object.DestroyImmediate(volGo);
            }
            return ev;
        }
    }
}
#endif
