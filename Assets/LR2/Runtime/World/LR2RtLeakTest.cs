using System;
using System.Collections;
using System.Collections.Generic;
using LR2.Core;
using UnityEngine;
using UnityEngine.Experimental.Rendering;
using UnityEngine.Rendering;

namespace LR2.World
{
    /// <summary>
    /// B413, a check of the engine: does the memory of ray traced meshes come back when they are destroyed? <c>-lr2RtLeak all</c> (or a list of
    /// the ways below) makes and destroys 400 meshes eight times for each way, in a running match. Every step is in the log with the clock
    /// time; Logs/soak25/leaktest.py reads the graphics memory beside it.
    /// </summary>
    internal sealed class LR2RtLeakTest : MonoBehaviour
    {
        private static readonly string[] All = { "never", "plain", "off", "gofirst", "static", "short", "material", "hidden", "toggle", "big", "mixed", "parts", "clone", "respawn" };
        private const int Count = 400;
        private string[] _ways;

        public static void Begin()
        {
            if (!LR2Edition.Research) return;
            // -lr2MemStrip A+B: scripts of the map whose name has one of the words are taken off at every load (with -lr2MemCensus)
            string strip = LR2MemoryCensus.Wanted ? LR2RunFlags.Text("-lr2MemStrip", null) : null;
            if (strip != null) { s_way = strip[0] == '=' ? "mapgame:" + strip.Substring(1) : "mapgame:-" + strip; UnityEngine.SceneManagement.SceneManager.sceneLoaded += Strip; }
            string w = LR2RunFlags.Text("-lr2RtLeak", null);
            if (w == null || FindAnyObjectByType<LR2RtLeakTest>() != null) return;
            var go = new GameObject("[LR2 RtLeakTest]");
            DontDestroyOnLoad(go);
            go.AddComponent<LR2RtLeakTest>()._ways = w == "all" ? All : w.Split(',');
        }

        private static void Say(string s) => Debug.Log(FormattableString.Invariant($"[LR2] RTLEAK {DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()} {s}"));

        private static IEnumerator Frames(int n) { while (n-- > 0) yield return null; }

        private static Mesh Grid(int seed, int side = 32, int parts = 1)
        {
            int Side = side;
            var v = new Vector3[(Side + 1) * (Side + 1)];
            var n = new Vector3[v.Length];
            var t = new Vector4[v.Length];
            var uv = new Vector2[v.Length];
            for (int i = 0; i < v.Length; i++)
            {
                float x = i % (Side + 1) / (float)Side, y = i / (Side + 1) / (float)Side;
                v[i] = new Vector3(x, 0.02f * Mathf.Sin(seed + 9f * x) * Mathf.Cos(7f * y), y);
                n[i] = Vector3.up; t[i] = new Vector4(1f, 0f, 0f, 1f); uv[i] = new Vector2(x, y);
            }
            var tri = new int[Side * Side * 6];
            for (int y = 0, k = 0; y < Side; y++)
                for (int x = 0; x < Side; x++)
                {
                    int a = y * (Side + 1) + x, b = a + Side + 1;
                    tri[k++] = a; tri[k++] = b; tri[k++] = a + 1; tri[k++] = a + 1; tri[k++] = b; tri[k++] = b + 1;
                }
            var m = new Mesh { name = "LR2 leak test", vertices = v, normals = n, tangents = t, uv = uv, triangles = tri };
            if (parts > 1)
            {
                m.subMeshCount = parts;
                int each = tri.Length / 3 / parts * 3;
                for (int i = 0; i < parts; i++) { var part = new int[each]; Array.Copy(tri, i * each, part, 0, each); m.SetTriangles(part, i); }
            }
            m.UploadMeshData(true);
            return m;
        }

        // with the renderers of the map itself: out of ray tracing and in again; copies of their meshes; the same objects made again
        private static IEnumerator InPlace(string way, int round)
        {
            var on = new List<Renderer>();
            foreach (var r in FindObjectsByType<MeshRenderer>())
                if (r.enabled && r.rayTracingMode != RayTracingMode.Off && r.TryGetComponent<MeshFilter>(out var f) && f.sharedMesh != null) on.Add(r);
            if (way == "toggle")
            {
                foreach (var r in on) r.rayTracingMode = RayTracingMode.Off;
                yield return Frames(45);
                foreach (var r in on) if (r != null) r.rayTracingMode = RayTracingMode.DynamicTransform;
                yield return Frames(45);
                Say(way + " gone " + round);
                yield break;
            }
            var gos = new List<GameObject>(); var copies = new Dictionary<Mesh, Mesh>(); int failed = 0;
            foreach (var r in on)
            {
                var m = r.GetComponent<MeshFilter>().sharedMesh;
                if (way == "clone" && !copies.TryGetValue(m, out var c))
                {
                    c = m.isReadable ? Instantiate(m) : null;
                    if (c == null) failed++;
                    copies[m] = c;
                }
                var use = way == "clone" ? copies[m] : m;
                if (use == null) continue;
                var go = new GameObject("LR2 leak copy");
                go.transform.SetPositionAndRotation(r.transform.position + Vector3.up * 40f, r.transform.rotation);
                go.transform.localScale = r.transform.lossyScale;
                go.AddComponent<MeshFilter>().sharedMesh = use;
                go.AddComponent<MeshRenderer>().sharedMaterials = r.sharedMaterials;
                gos.Add(go);
            }
            if (round == 0) Debug.Log($"[LR2] RTLEAK-INFO {way}: {gos.Count} objects, {copies.Count} meshes, {failed} not readable");
            yield return Frames(45);
            foreach (var g in gos) Destroy(g);
            foreach (var c in copies.Values) if (c != null) Destroy(c);
            yield return Frames(45);
            Say(way + " gone " + round);
        }

        // The map itself, loaded again and again with every script of the game taken off it before its first frame: map (one camera for all),
        // mapcam (a new camera each time), mapoff (not ray traced), mapbatch / mapsingle (only the static batches / only the others), mapgame
        // (the scripts stay)
        private static string s_way;
        private static bool s_listed;
        private static void Strip(UnityEngine.SceneManagement.Scene scene, UnityEngine.SceneManagement.LoadSceneMode mode)
        {
            if (!scene.name.Contains("Foundry")) return;           // never the menu: it starts the matches
            int gone = 0, traced = 0;
            foreach (var root in scene.GetRootGameObjects())
            {
                // mapgame:-A+B : the scripts stay but A and B;  mapgame:A+B : only those of the scene's scripts go whose name has none of the words
                int colon = s_way.IndexOf(':');
                if (colon > 0)
                {
                    bool without = s_way[colon + 1] == '-';
                    var words = s_way.Substring(colon + (without ? 2 : 1)).Split('+');
                    for (int pass = 0; pass < 3; pass++)
                        foreach (var b in root.GetComponentsInChildren<MonoBehaviour>(true))
                        {
                            if (b == null || !(b.GetType().Namespace ?? "").StartsWith("LR2")) continue;
                            bool named = Array.Exists(words, w => b.GetType().Name.Contains(w));
                            if (named == without) { DestroyImmediate(b); gone++; }
                        }
                }
                if (!s_way.StartsWith("mapgame"))
                    for (int pass = 0; pass < 3; pass++)            // a script that another needs goes in the next pass
                        foreach (var b in root.GetComponentsInChildren<MonoBehaviour>(true))
                            if (b != null && (b.GetType().Namespace ?? "").StartsWith("LR2")) { DestroyImmediate(b); gone++; }
                if (s_way != "mapown" && !s_way.StartsWith("mapgame")) foreach (var c in root.GetComponentsInChildren<Camera>(true)) c.enabled = false;
                foreach (var r in root.GetComponentsInChildren<Renderer>(true))
                {
                    bool keep = s_way == "mapbatch" ? r.isPartOfStaticBatch : s_way == "mapsingle" ? !r.isPartOfStaticBatch : !s_way.StartsWith("mapoff");
                    if (!keep) r.rayTracingMode = RayTracingMode.Off;
                    else if (r.enabled && r.gameObject.activeInHierarchy && r.rayTracingMode != RayTracingMode.Off) traced++;
                }
            }
            Debug.Log($"[LR2] RTLEAK-INFO {s_way}: {gone} scripts off, {traced} renderers traced");
            if (!s_listed)
            {
                s_listed = true;
                var all = new SortedDictionary<string, int>();
                foreach (var root in scene.GetRootGameObjects())
                    foreach (var b in root.GetComponentsInChildren<MonoBehaviour>(true))
                        if (b != null) { all.TryGetValue(b.GetType().FullName, out int n); all[b.GetType().FullName] = n + 1; }
                Debug.Log("[LR2] RTLEAK-SCRIPTS " + string.Join(", ", System.Linq.Enumerable.Select(all, k => k.Key + " x" + k.Value)));
            }
        }
        private static Camera View()
        {
            var go = new GameObject("LR2 leak view");
            DontDestroyOnLoad(go);
            go.transform.SetPositionAndRotation(new Vector3(0f, 2.2f, -18f), Quaternion.identity);
            var c = go.AddComponent<Camera>();
            go.AddComponent<UnityEngine.Rendering.HighDefinition.HDAdditionalCameraData>();
            c.farClipPlane = 400f; c.depth = 50f;
            return c;
        }
        private IEnumerator Maps()
        {
            yield return new WaitForSecondsRealtime(8f);
            Say("ready, ray tracing " + LR2RayTracingController.DxrActive);
            UnityEngine.SceneManagement.SceneManager.sceneLoaded += Strip;
            var cam = View();
            foreach (string way in _ways)
            {
                s_way = way;
                cam.enabled = !way.StartsWith("mapgame");
                Say(way + " start");
                for (int round = 0; round < 9; round++)
                {
                    // mapkeepdlss: one camera with DLSS for all loads; mapcamdlss: a new one each time; mapoffdlss: the same, nothing traced;
                    // mapstaydlss: a new camera each time but the map stays
                    bool dlss = way.EndsWith("dlss"), fresh = way == "mapcam" || (dlss && (way != "mapkeepdlss" || round == 0));
                    if (fresh) { Destroy(cam.gameObject); yield return null; cam = View(); }
                    if (dlss && fresh) UpscalerBackend.ApplyToCamera(cam, 0, (int)LR2UpscalerKind.DLSS);
                    if ((way != "mapstaydlss" && way != "mapoffstaydlss") || round == 0) UnityEngine.SceneManagement.SceneManager.LoadScene("LR2_Foundry");
                    yield return Frames(dlss ? 520 : 30);          // the pipeline frees DLSS 400 frames after its camera
                    yield return new WaitForSecondsRealtime(dlss ? 1f : 3f);
                    if (round < 2)
                    {
                        var eye = new System.Text.StringBuilder();
                        foreach (var c in Camera.allCameras) eye.Append($" {c.name} depth {c.depth} target {(c.targetTexture != null ? c.targetTexture.name : "screen")} {c.pixelWidth}x{c.pixelHeight};");
                        Debug.Log($"[LR2] RTLEAK-INFO {way} structure holds {LR2RenderProbes.RtasInstances()}, frame {Time.frameCount}, cameras:{eye} passes: {LR2RenderProbes.RayState()}");
                    }
                    if (round == 1) ScreenCapture.CaptureScreenshot(LR2RunFlags.Text("-lr2OutDir", ".") + "/leak_" + way + ".png");
                    Say(way + " gone " + round);
                    yield return new WaitForSecondsRealtime(1.2f);
                }
            }
            Say("end");
            yield return new WaitForSecondsRealtime(1f);
            Application.Quit();
        }

        private IEnumerator Start()
        {
            if (_ways[0].StartsWith("map")) { yield return Maps(); yield break; }
            while (Camera.main == null || Game.MatchManager.Instance == null || Game.MatchManager.Instance.State != MatchState.Playing) yield return null;
            yield return new WaitForSecondsRealtime(20f);
            var lit = Shader.Find("HDRP/Lit");
            Say("ready, shader " + (lit != null) + ", ray tracing " + LR2RayTracingController.DxrActive);
            var shared = new Material(lit);
            foreach (string way in _ways)
            {
                var keep = new List<Mesh>();
                if (way == "material") for (int i = 0; i < Count; i++) keep.Add(Grid(i));
                Say(way + " start");
                for (int round = 0; round < 8; round++)
                {
                    if (way == "toggle" || way == "clone" || way == "respawn") { yield return InPlace(way, round); continue; }
                    int side = way == "big" ? 200 : 32, many = way == "big" ? 12 : Count, parts = way == "parts" ? 4 : 1;
                    var cam = Camera.main != null ? Camera.main.transform.position : Vector3.zero;
                    var gos = new List<GameObject>(); var meshes = new List<Mesh>(); var mats = new List<Material>();
                    for (int i = 0; i < many; i++)
                    {
                        if (way == "mixed") side = 2 + (i * 7919 + round * 131) % 60;
                        var go = new GameObject("LR2 leak test");
                        go.transform.position = cam + new Vector3(i % 20 - 10f, 12f + i / 100, i / 20 - 10f);
                        var mesh = way == "material" ? keep[i] : Grid(i + round * Count, side, parts);
                        go.AddComponent<MeshFilter>().sharedMesh = mesh;
                        var r = go.AddComponent<MeshRenderer>();
                        var mat = shared;
                        if (way == "material") { mat = new Material(lit) { color = Color.HSVToRGB(i / (float)Count, 0.5f, 0.5f) }; mats.Add(mat); }
                        if (parts > 1) r.sharedMaterials = new[] { mat, mat, mat, mat }; else r.sharedMaterial = mat;
                        r.rayTracingMode = way == "never" ? RayTracingMode.Off : way == "static" ? RayTracingMode.Static : RayTracingMode.DynamicTransform;
                        gos.Add(go); if (way != "material") meshes.Add(mesh);
                    }
                    yield return Frames(way == "short" ? 3 : 45);
                    if (way == "off" || way == "hidden")
                    {
                        foreach (var g in gos) { var r = g.GetComponent<MeshRenderer>(); if (way == "off") r.rayTracingMode = RayTracingMode.Off; else r.enabled = false; }
                        yield return Frames(6);
                    }
                    foreach (var g in gos) Destroy(g);
                    if (way == "gofirst") yield return Frames(6);
                    foreach (var m in meshes) Destroy(m);
                    foreach (var m in mats) Destroy(m);
                    yield return Frames(45);
                    Say(way + " gone " + round);
                    yield return Frames(6);
                }
                foreach (var m in keep) Destroy(m);
                yield return Frames(20);
            }
            Say("end");
            yield return new WaitForSecondsRealtime(1f);
            Application.Quit();
        }
    }
}
