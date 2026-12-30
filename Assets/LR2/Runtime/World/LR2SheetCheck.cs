using System.Collections;
using System.Collections.Generic;
using System.IO;
using LR2.Core;
using LR2.Game;
using LR2.Weapons;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.Rendering.HighDefinition;
using UnityEngine.SceneManagement;

namespace LR2.World
{
    /// <summary>
    /// B424 check (changes nothing in play): <c>-lr2SheetCheck dir</c> loads the maps of <c>-lr2SheetMaps Foundry,...</c>, fires test
    /// rounds, takes pictures from an own camera, logs <c>[LR2] SHEET</c> lines and quits. <c>-lr2SheetMode pics</c> (default),
    /// <c>safety</c> (lines into spawns, colliders) or <c>clip</c> (frames for a video, 60 a second).
    /// </summary>
    internal sealed partial class LR2SheetCheck : MonoBehaviour
    {
        private static bool s_started;
        private string _dir;
        private Camera _cam;

        internal static void Ensure()
        {
            if (s_started || !LR2RunFlags.HasFlag("-lr2SheetCheck")) return;
            s_started = true;
            var go = new GameObject("[LR2 Sheet Check]");
            DontDestroyOnLoad(go);
            go.AddComponent<LR2SheetCheck>();
        }

        private IEnumerator Start()
        {
            if (!LR2RunFlags.HasFlag("-lr2SheetCheck")) yield break;      // made by LookShots for -lr2SheetLight
            _dir = LR2RunFlags.Text("-lr2SheetCheck", ".");
            Directory.CreateDirectory(_dir);
            string mode = LR2RunFlags.Text("-lr2SheetMode", "pics");
            yield return new WaitForSecondsRealtime(2f);
            foreach (var map in LR2RunFlags.Text("-lr2SheetMaps", "Foundry").Split(','))
            {
                SceneManager.LoadScene("LR2_" + map);
                yield return new WaitForSecondsRealtime(11f);
                Debug.Log($"[LR2] SHEET check {map}: {LR2SheetWalls.Last}");
                Colliders(map);
                if (mode == "safety") Safety(map);
                else if (mode == "perf") yield return Perf(map);
                else
                {
                    var go = new GameObject("sheet camera");
                    _cam = go.AddComponent<Camera>();
                    go.AddComponent<HDAdditionalCameraData>();
                    _rt = new RenderTexture(1920, 1080, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
                    _read = new Texture2D(1920, 1080, TextureFormat.RGB24, false);
                    _cam.targetTexture = _rt;
                    _cam.depth = 100f; _cam.fieldOfView = 62f; _cam.nearClipPlane = 0.05f;
                    var main = Camera.main;
                    if (main != null && main != _cam && main.TryGetComponent(out HDAdditionalCameraData theirs))
                    {
                        _cam.CopyFrom(main);
                        theirs.CopyTo(go.GetComponent<HDAdditionalCameraData>());
                        _cam.targetTexture = _rt;
                        _cam.depth = 100f; _cam.fieldOfView = 62f; _cam.nearClipPlane = 0.05f;
                        Debug.Log($"[LR2] SHEET camera as {main.name}");
                    }
                    var data = go.GetComponent<HDAdditionalCameraData>();
                    data.customRenderingSettings = true;
                    foreach (var f in new[] { FrameSettingsField.DepthOfField, FrameSettingsField.MotionBlur })
                    {
                        data.renderingPathCustomFrameSettingsOverrideMask.mask[(uint)f] = true;
                        data.renderingPathCustomFrameSettings.SetEnabled(f, false);
                    }
                    foreach (var c in FindObjectsByType<Canvas>()) c.enabled = false;
                    foreach (var c in FindObjectsByType<Camera>()) if (c != _cam && c.targetTexture == null) c.enabled = false;
                    var picks = new List<LR2SheetWalls.Panel>();
                    Pick(false, picks);
                    Pick(true, picks);
                    foreach (var p in picks) yield return mode == "clip" ? Clip(map, p) : Pictures(map, p);
                    Debug.Log($"[LR2] SHEET check {map}: holes {LR2SheetWalls.HoleCount}, rebuilds {LR2SheetHost.Rebuilds}, mean {LR2SheetHost.TotalMs / Mathf.Max(1, LR2SheetHost.Rebuilds):F2} ms, worst {LR2SheetHost.WorstMs:F2} ms, beams {LR2HoleLight.Drawn}");
                    Debug.Log($"[LR2] SHEET check {map}: squares {LR2SheetWalls.MakeMs:F0} ms, joining and upload {LR2SheetWalls.PutMs:F0} ms in all (load included)");
                    Destroy(go);
                }
            }
            Debug.Log("[LR2] SHEET check done");
            Application.Quit();
        }

        private static void Colliders(string map)
        {
            int n = 0; double sum = 0;
            foreach (var c in FindObjectsByType<Collider>())
            {
                if (!c.enabled || c.isTrigger || (LR2Layers.EnvironmentMask & (1 << c.gameObject.layer)) == 0) continue;
                n++;
                var b = c.bounds;
                sum += Mathf.Round(b.center.x * 100f) + Mathf.Round(b.center.y * 100f) * 3 + Mathf.Round(b.center.z * 100f) * 7 + Mathf.Round((b.size.x + b.size.y + b.size.z) * 100f) * 11;
            }
            Debug.Log($"[LR2] SHEET colliders {map}: {n}, sum {sum:F0}");
        }

        private static float Floor(Vector3 at, float otherwise)
            => Physics.Raycast(at + Vector3.up * 2f, Vector3.down, out var h, 8f, LR2Layers.EnvironmentMask, QueryTriggerInteraction.Ignore) ? h.point.y : otherwise;

        private static float Clear(LR2SheetWalls.Panel p, float u, int side, float most)
        {
            Vector3 from = p.At(u, p.v0 + Mathf.Min(1.4f, (p.v1 - p.v0) * 0.6f), side * (p.thick * 0.5f + 0.05f));
            return Physics.SphereCast(from, 0.04f, p.normal * side, out var h, most, LR2Layers.EnvironmentMask, QueryTriggerInteraction.Ignore) ? h.distance : most;
        }

        /// <summary>The panel of a material with the most room before both faces and the sun most across it.</summary>
        private static void Pick(bool wood, List<LR2SheetWalls.Panel> into)
        {
            Light sun = null;
            foreach (var l in FindObjectsByType<Light>()) if (l.type == LightType.Directional && l.enabled && (sun == null || l.intensity > sun.intensity)) sun = l;
            LR2SheetWalls.Panel best = null; float most = -1f;
            foreach (var p in LR2SheetWalls.Panels)
            {
                if (p.wood != wood || p.u1 - p.u0 < 1.1f || p.v1 - p.v0 < 0.8f) continue;
                float u = (p.u0 + p.u1) * 0.5f;
                float room = Mathf.Min(Clear(p, u, 1, 8f), 4f) + Mathf.Min(Clear(p, u, -1, 8f), 4f);
                float across = sun != null ? Vector3.Dot(sun.transform.forward, p.normal) : 0f;
                // the sun comes through it: the face towards the sun must be in the open
                float open = 0f;
                if (sun != null)
                {
                    int lit = across > 0f ? -1 : 1;
                    if (!Physics.Raycast(p.At(u, p.v0 + 1.3f, lit * (p.thick * 0.5f + 0.06f)), -sun.transform.forward, 120f, LR2Layers.EnvironmentMask)) open = 1f;
                }
                float score = Mathf.Min(p.v1 - p.v0, 2f) * 5f + room + Mathf.Abs(across) * 3f + open * 6f + Mathf.Min(p.u1 - p.u0, 4f);
                if (score > most) { most = score; best = p; }
            }
            if (best != null) into.Add(best);
        }

        private void Look(LR2SheetWalls.Panel p, int side, float dist, float aside, float high, Vector3 at)
        {
            float u = (p.u0 + p.u1) * 0.5f;
            float d = Mathf.Min(dist, Mathf.Max(0.35f, Clear(p, u, side, dist + 0.3f) - 0.2f));
            Vector3 eye = p.At(u + aside * d, 0f, side * (p.thick * 0.5f + d));
            eye.y = Floor(eye, p.origin.y + p.v0) + high;
            _cam.transform.SetPositionAndRotation(eye, Quaternion.LookRotation(at - eye));
        }

        private IEnumerator Shot(string name, float settle = 0.6f)
        {
            yield return new WaitForSecondsRealtime(settle);
            yield return new WaitForEndOfFrame();
            Save(Path.Combine(_dir, name + ".png"));
        }

        /// <summary>What is drawn on the faces of a panel (to find what lies over a sheet).</summary>
        private static void Around(LR2SheetWalls.Panel p, string tag)
        {
            foreach (var r in FindObjectsByType<MeshRenderer>())
            {
                if (!r.enabled || r.forceRenderingOff) continue;
                var b = r.bounds;
                Vector3 d = b.center - p.origin, e = b.extents;
                float u = Vector3.Dot(d, p.along), off = Vector3.Dot(d, p.normal);
                float wide = Mathf.Abs(e.x * p.along.x) + Mathf.Abs(e.z * p.along.z), deep = Mathf.Abs(e.x * p.normal.x) + Mathf.Abs(e.z * p.normal.z);
                if (u + wide < p.u0 + 0.2f || u - wide > p.u1 - 0.2f || Mathf.Abs(off) - deep > p.thick * 0.5f + 0.1f || d.y - e.y > p.v1 || d.y + e.y < p.v0 + 0.2f) continue;
                var mf = r.GetComponent<MeshFilter>();
                Debug.Log($"[LR2] SHEET near {tag}: {r.name} < {(r.transform.parent != null ? r.transform.parent.name : "-")} size {b.size} u {u:F2} v {d.y:F2} off {off:F2} subs {(mf != null && mf.sharedMesh != null ? mf.sharedMesh.subMeshCount : 0)} mats {string.Join(",", System.Array.ConvertAll(r.sharedMaterials, m => m != null ? m.name : "null"))}");
            }
            foreach (var dp in FindObjectsByType<DecalProjector>())
            {
                if (!dp.enabled) continue;
                Vector3 d = dp.transform.position - p.origin;
                float u = Vector3.Dot(d, p.along), off = Vector3.Dot(d, p.normal);
                if (u < p.u0 - 1.5f || u > p.u1 + 1.5f || Mathf.Abs(off) > p.thick * 0.5f + 0.7f || d.y < p.v0 - 1f || d.y > p.v1 + 1f) continue;
                Debug.Log($"[LR2] SHEET decal {tag}: {dp.name} < {(dp.transform.parent != null ? dp.transform.parent.name : "-")} size {dp.size} u {u:F2} v {d.y:F2} off {off:F2} {(dp.material != null ? dp.material.name : "-")}");
            }
        }

        /// <summary>No pictures: a round every third frame into the panels and two grenades; what a hit costs; then the hole list once
        /// through the network's bytes and once through the match log's rows.</summary>
        private IEnumerator Perf(string map)
        {
            var rows = new List<(string extra, float size)>();
            System.Action<WorldLogEvent> note = e => { if (e.type == "SHEET_HOLE") rows.Add((e.extra, e.size)); };
            GameEvents.WorldLogged += note;
            var picks = new List<LR2SheetWalls.Panel>();
            Pick(false, picks);
            Pick(true, picks);
            LR2SheetWalls.MakeMs = LR2SheetWalls.PutMs = 0; LR2SheetHost.Rebuilds = 0; LR2SheetHost.TotalMs = LR2SheetHost.WorstMs = 0f;
            var rnd = new System.Random(3);
            double pierce = 0, pierceWorst = 0, light = 0; int shots = 0, frames = 0;
            foreach (var p in picks)
            {
                int side = SunSide(p);
                float w = Mathf.Min(p.u1 - p.u0 - 0.3f, 3f), mid = (p.u0 + p.u1) * 0.5f, high = p.v0 + (p.v1 - p.v0) * 0.55f;
                for (int i = 0; i < 100; i++)
                {
                    float u = mid + (Mathf.Repeat(i * 0.618034f, 1f) - 0.5f) * w, v = high + (Mathf.Repeat(i * 0.5247f, 1f) - 0.5f) * Mathf.Min(1.1f, p.v1 - p.v0 - 0.2f);
                    while (KillcamDirector.IsPlaying) yield return null;
                    long a = System.Diagnostics.Stopwatch.GetTimestamp();
                    Round(p, side, u, v, 0.02f, rnd);
                    double ms = NetWorld.Ms(a);
                    pierce += ms; pierceWorst = System.Math.Max(pierceWorst, ms); shots++;
                    for (int k = 0; k < 3; k++) { yield return null; light += LR2HoleLight.LastMs; frames++; }
                }
                Debug.Log($"[LR2] SHEET perf {map} {(p.wood ? "wood" : "tin")}: holes {p.holes.Count}, triangles {p.Triangles}");
            }
            Debug.Log($"[LR2] SHEET perf {map}: {shots} rounds, a shot {pierce / shots:F2} ms mean {pierceWorst:F1} worst; rebuild frames {LR2SheetHost.Rebuilds}, mean {LR2SheetHost.TotalMs / Mathf.Max(1, LR2SheetHost.Rebuilds):F2} ms, worst {LR2SheetHost.WorstMs:F2} ms (squares {LR2SheetWalls.MakeMs:F0} ms, joining {LR2SheetWalls.PutMs:F0} ms); light {light / frames:F3} ms a frame");
            int before = LR2SheetWalls.HoleCount;
            foreach (var p in picks) LR2SheetWalls.Blast(p.At((p.u0 + p.u1) * 0.5f, p.v0 + 0.6f, SunSide(p) * (p.thick * 0.5f + 1.5f)), null);
            Debug.Log($"[LR2] SHEET perf {map}: two grenades, {LR2SheetWalls.HoleCount - before} fragment holes and dents");
            yield return new WaitForSecondsRealtime(1f);
            GameEvents.WorldLogged -= note;
            // the same holes again from the bytes of a message and from the rows of the log
            var all = new List<LR2SheetWalls.Hole>();
            foreach (var p in LR2SheetWalls.Panels) all.AddRange(p.holes);
            var net = new LR2.Net.NetWriter(1 << 16);
            foreach (var h in all) LR2SheetWalls.Write(net, h);
            var had = Keys();
            LR2SheetWalls.Clear();
            var r = new LR2.Net.NetReader(net.Data, 0, net.Length);
            for (int i = 0; i < all.Count; i++) LR2SheetWalls.NetRead(ref r);
            Debug.Log($"[LR2] SHEET net {map}: {all.Count} holes, {net.Length} bytes, {Same(had, Keys())} the same after reading");
            LR2SheetWalls.Clear();
            foreach (var row in rows) LR2SheetWalls.ReplayAdd(row.extra, row.size);
            Debug.Log($"[LR2] SHEET replay {map}: {rows.Count} SHEET_HOLE rows, {Same(had, Keys())} of {had.Count} holes the same after replaying");
        }

        private static List<string> Keys()
        {
            var list = new List<string>();
            foreach (var p in LR2SheetWalls.Panels)
                foreach (var h in p.holes) list.Add(System.FormattableString.Invariant($"{h.panel},{h.u:F3},{h.v:F3},{h.du:F3},{h.dv:F3},{h.face},{h.kind},{h.r:F4},{h.seed}"));
            return list;
        }

        private static int Same(List<string> a, List<string> b)
        {
            var set = new HashSet<string>(b);
            int n = 0;
            foreach (var x in a) if (set.Contains(x)) n++;
            return n;
        }

        private RenderTexture _rt;
        private Texture2D _read;

        /// <summary>The own camera draws into a texture: a screen capture fails while the screen is locked.</summary>
        private void Save(string file)
        {
            var was = RenderTexture.active;
            RenderTexture.active = _rt;
            _read.ReadPixels(new Rect(0, 0, _rt.width, _rt.height), 0, 0);
            _read.Apply(false);
            RenderTexture.active = was;
            File.WriteAllBytes(file, ImageConversion.EncodeToPNG(_read));
        }

        private static void Round(LR2SheetWalls.Panel p, int from, float u, float v, float slant, System.Random rnd)
        {
            Vector3 target = p.At(u, v, from * p.thick * 0.5f);
            Vector3 dir = (-p.normal * from + p.along * slant + Vector3.up * -0.06f).normalized;
            Vector3 start = target - dir * 1.1f;
            Ballistics.Fire(null, null, start, dir, start, false, null);
        }

        /// <summary>Holes up to <paramref name="upTo"/>: bursts that walk across the panel.</summary>
        private IEnumerator Fire(LR2SheetWalls.Panel p, int from, int upTo, System.Random rnd)
        {
            // spread over the panel, so that no larger piece is torn out; the first in the middle
            float w = Mathf.Min(p.u1 - p.u0 - 0.3f, 2.4f), mid = (p.u0 + p.u1) * 0.5f, high = p.v0 + Mathf.Min(1.35f, (p.v1 - p.v0) * 0.65f);
            int missed = 0;
            float free = p.Between(mid, high);
            for (int guard = 0; p.holes.Count < upTo && guard < upTo * 3; guard++)
            {
                int i = p.holes.Count + guard * 7;
                float u = mid + (Mathf.Repeat(i * 0.618034f, 1f) - 0.5f) * w + ((float)rnd.NextDouble() - 0.5f) * 0.05f;
                float v = high + (Mathf.Repeat(i * 0.381966f * 1.37f, 1f) - 0.5f) * 0.9f + ((float)rnd.NextDouble() - 0.5f) * 0.05f;
                if (p.holes.Count == 0) { u = free; v = high; }
                else if (p.holes.Count < 5) { u = free + (p.holes.Count - 2.5f) * 0.045f; v = high + 0.05f + (float)rnd.NextDouble() * 0.04f; }
                u = Mathf.Clamp(u, p.u0 + 0.08f, p.u1 - 0.08f); v = Mathf.Clamp(v, p.v0 + 0.1f, p.v1 - 0.08f);
                while (KillcamDirector.IsPlaying) yield return null;
                int before = LR2SheetWalls.HoleCount;
                Round(p, from, u, v, 0.02f, rnd);
                if (LR2SheetWalls.HoleCount == before && missed++ < 6)
                {
                    Vector3 target = p.At(u, v, from * p.thick * 0.5f), dir = (-p.normal * from + p.along * 0.02f + Vector3.up * -0.06f).normalized;
                    bool any = Physics.Raycast(target - dir * 1.1f, dir, out var hit, 3f);
                    Debug.Log($"[LR2] SHEET no hole at u {u:F2} v {v:F2}: {(any ? hit.collider.name + " d " + hit.distance.ToString("F2") + " n " + Vector3.Dot(hit.normal, p.normal).ToString("F2") + (LR2SheetWalls.PanelAt(hit.collider, hit.point) != null ? " on the panel" : " no panel") : "nothing hit")}");
                }
                if (guard % 3 == 2) yield return null;
            }
            yield return null;
        }

        private static int SunSide(LR2SheetWalls.Panel p)
        {
            Light sun = null;
            foreach (var l in FindObjectsByType<Light>()) if (l.type == LightType.Directional && l.enabled && (sun == null || l.intensity > sun.intensity)) sun = l;
            return sun != null && Vector3.Dot(sun.transform.forward, p.normal) > 0f ? -1 : 1;
        }

        private IEnumerator Pictures(string map, LR2SheetWalls.Panel p)
        {
            string tag = map + (p.wood ? "_wood" : "_tin");
            int lit = SunSide(p), dark = -lit;
            float mid = (p.u0 + p.u1) * 0.5f, high = p.v0 + Mathf.Min(1.35f, (p.v1 - p.v0) * 0.65f);
            Vector3 aim = p.At(mid, high, 0f);
            var rnd = new System.Random(5);
            Debug.Log($"[LR2] SHEET pictures {tag}: {p.path} rect {p.u0:F1}..{p.u1:F1} x {p.v0:F1}..{p.v1:F1} thick {p.thick:F2} sun side {lit} at {p.Centre}");
            Look(p, dark, 3f, 0.25f, 1.6f, aim);
            yield return Shot(tag + "_00_none", 2f);
            Around(p, tag);
            foreach (int n in new[] { 1, 10, 60 })
            {
                yield return Fire(p, lit, n, rnd);
                Look(p, dark, 2.2f, 0.3f, 1.6f, aim);
                if (n == 60) yield return Shot(tag + "_" + n + "_dark_2m_dust", 0.35f);
                yield return new WaitForSecondsRealtime(n == 60 ? 6f : 1f);
                if (n != 60 && p.holes.Count > 0)
                {
                    // the first hole from close by, straight and from 60 degrees aside, both faces
                    var h = p.holes[0];
                    foreach (int side in new[] { dark, lit })
                    {
                        float u = side == h.face ? h.u : h.u + h.du, v = side == h.face ? h.v : h.v + h.dv;
                        Vector3 hole = p.At(u, v, p.mid);
                        foreach (var (tag2, d, turn) in new[] { ("025m", 0.25f, 0f), ("04m", 0.4f, 0f), ("04m60", 0.4f, 60f), ("1m", 1f, 0f) })
                        {
                            Vector3 away = Quaternion.AngleAxis(turn, Vector3.up) * (p.normal * side);
                            _cam.transform.SetPositionAndRotation(hole + away * d, Quaternion.LookRotation(-away));
                            yield return Shot($"{tag}_{n:00}_{(side == dark ? "exit" : "entry")}_{tag2}", 0.5f);
                        }
                    }
                }
                Look(p, dark, 0.5f, 0.25f, high - p.v0 + 0.1f, p.At(mid, high, 0f));
                yield return Shot($"{tag}_{n:00}_dark_05m");
                Look(p, dark, 2.2f, 0.3f, 1.6f, aim);
                yield return Shot($"{tag}_{n:00}_dark_2m");
                Look(p, dark, 8f, 0.2f, 1.7f, aim);
                yield return Shot($"{tag}_{n:00}_dark_8m");
                Look(p, lit, 0.5f, 0.25f, high - p.v0 + 0.1f, p.At(mid, high, 0f));
                yield return Shot($"{tag}_{n:00}_lit_05m");
                Look(p, lit, 2.2f, 0.3f, 1.6f, aim);
                yield return Shot($"{tag}_{n:00}_lit_2m");
                if (n == 60) { Look(p, lit, 8f, 0.2f, 1.7f, aim); yield return Shot($"{tag}_{n:00}_lit_8m"); }
            }
            if (LR2RunFlags.HasFlag("-lr2SheetNade"))
            {
                LR2SheetWalls.Clear();
                LR2SheetWalls.Blast(p.At(mid + 0.3f, p.v0 + 0.5f, lit * (p.thick * 0.5f + 1.6f)), null);
                yield return new WaitForSecondsRealtime(1f);
                Look(p, lit, 1.6f, 0.2f, 1.4f, p.At(mid, p.v0 + 0.9f, 0f));
                yield return Shot(tag + "_nade_entry");
                Look(p, dark, 1.6f, 0.2f, 1.4f, p.At(mid, p.v0 + 0.9f, 0f));
                yield return Shot(tag + "_nade_exit");
            }
            Around(p, tag + " after 60");
            // along the wall, the fan of threads against dark, with smoke
            for (int i = 0; i < 5; i++) LR2HoleLight.Smoke(p.At(mid + (i - 2) * 0.45f, high - 0.3f + (i & 1) * 0.3f, dark * (p.thick * 0.5f + 0.7f)), 0.8f, 0.55f, 12f);
            Look(p, dark, 2.4f, 0.9f, 1.7f, p.At(mid, high - 0.3f, dark * 0.7f));
            yield return Shot(tag + "_60_smoke_side", 1f);
            Look(p, dark, 2.2f, 0.3f, 1.6f, aim);
            yield return Shot(tag + "_60_smoke_2m");
            Debug.Log($"[LR2] SHEET {tag}: holes {p.holes.Count}, sheet triangles {p.Triangles}, light {LR2HoleLight.LastMs:F2} ms, beams {LR2HoleLight.Drawn}");
        }

        private IEnumerator Clip(string map, LR2SheetWalls.Panel p)
        {
            string tag = map + (p.wood ? "_wood" : "_tin");
            int lit = SunSide(p), dark = -lit;
            float mid = (p.u0 + p.u1) * 0.5f, high = p.v0 + Mathf.Min(1.35f, (p.v1 - p.v0) * 0.65f);
            var rnd = new System.Random(9);
            Vector3 aim = p.At(mid, high - 0.15f, 0f);
            string frames = Path.Combine(_dir, "frames_" + tag);
            Directory.CreateDirectory(frames);
            int f = 0;
            Time.captureFramerate = 60;
            for (int part = 0; part < 2; part++)
            {
                int side = part == 0 ? dark : lit;
                Look(p, side, 2.6f, 0.35f, 1.6f, aim);
                for (int k = 0; k < 40; k++) yield return null;
                int shot = 0;
                for (int i = 0; i < 270; i++, f++)
                {
                    // two bursts of eight, 750 a minute
                    if ((i >= 30 && i < 70 || i >= 130 && i < 170) && i % 5 == 0)
                    {
                        int burst = i < 100 ? 0 : 1;
                        float u = mid + (burst == 0 ? -0.45f : 0.4f) + (shot % 8 - 3.5f) * 0.08f + ((float)rnd.NextDouble() - 0.5f) * 0.06f + (part == 1 ? 0.12f : 0f);
                        float v = high + (burst == 0 ? -0.15f : 0.2f) + (shot % 8 - 3.5f) * 0.04f + ((float)rnd.NextDouble() - 0.5f) * 0.1f - (part == 1 ? 0.3f : 0f);
                        Round(p, lit, Mathf.Clamp(u, p.u0 + 0.08f, p.u1 - 0.08f), Mathf.Clamp(v, p.v0 + 0.1f, p.v1 - 0.08f), 0.02f, rnd);
                        shot++;
                    }
                    while (KillcamDirector.IsPlaying) yield return null;
                    // the smoke of the shooter's side drifts across
                    if (i % 40 == 20) LR2HoleLight.Smoke(p.At(mid + ((float)rnd.NextDouble() - 0.5f), high - 0.3f, dark * (p.thick * 0.5f + 0.6f)), 0.7f, 0.35f, 5f);
                    yield return new WaitForEndOfFrame();
                    Save(Path.Combine(frames, $"f{f:0000}.png"));
                    yield return null;
                }
            }
            Time.captureFramerate = 0;
        }

        /// <summary>No new panel opens a line from the standing places within 30 m into a spawn.</summary>
        private static void Safety(string map)
        {
            var tri = NavMesh.CalculateTriangulation();
            var stand = new List<Vector3>();
            var taken = new HashSet<(int, int, int)>();
            for (int i = 0; i + 2 < tri.indices.Length; i += 3)
            {
                Vector3 a = tri.vertices[tri.indices[i]], b = tri.vertices[tri.indices[i + 1]], c = tri.vertices[tri.indices[i + 2]];
                int n = Mathf.Clamp(Mathf.CeilToInt(Mathf.Max((b - a).magnitude, (c - a).magnitude) / 1.6f), 1, 40);
                for (int x = 0; x <= n; x++)
                    for (int y = 0; y <= n - x; y++)
                    {
                        Vector3 q = a + (b - a) * (x / (float)n) + (c - a) * (y / (float)n);
                        if (taken.Add((Mathf.RoundToInt(q.x / 1.5f), Mathf.RoundToInt(q.y), Mathf.RoundToInt(q.z / 1.5f)))) stand.Add(q);
                    }
            }
            var fresh = new Dictionary<string, int>();
            var hits = new RaycastHit[64];
            var at = new Dictionary<string, HashSet<string>>();
            int lines = 0, open = 0;
            foreach (var s in SpawnPoint.All)
                foreach (float h in new[] { 0.6f, 1.2f, 1.65f })
                {
                    Vector3 target = s.transform.position + Vector3.up * h;
                    foreach (var q in stand)
                    {
                        Vector3 eye = q + Vector3.up * 1.6f, d = target - eye;
                        float len = d.magnitude;
                        if (len > 30f || len < 1f) continue;
                        lines++;
                        int n = Physics.RaycastNonAlloc(eye, d / len, hits, len, LR2Layers.EnvironmentMask, QueryTriggerInteraction.Ignore);
                        if (n == 0 || n > 3) continue;
                        bool all = true; LR2SheetWalls.Panel through = null; Vector3 where = default;
                        for (int k = 0; k < n && all; k++)
                        {
                            var p = LR2SheetWalls.PanelAt(hits[k].collider, hits[k].point);
                            all = p != null;
                            // wood and thin metal passed rounds before
                            if (all && p.thick * (LR2.Combat.SurfaceDetector.Detect(p.box) == LR2.Combat.SurfaceType.Wood ? 1f : LR2.Combat.SurfaceDetector.Detect(p.box) == LR2.Combat.SurfaceType.Metal ? 2.5f : 99f) > 0.25f) { through = p; where = hits[k].point; }
                        }
                        if (!all || through == null) continue;
                        open++;
                        Vector3 w = where - through.origin;
                        if (!at.TryGetValue(through.path, out var set)) at[through.path] = set = new HashSet<string>();
                        set.Add(System.FormattableString.Invariant($"{Vector3.Dot(w, through.along):F2},{w.y:F2}"));
                        fresh.TryGetValue(through.path, out int c);
                        fresh[through.path] = c + 1;
                    }
                }
            Debug.Log($"[LR2] SHEET safety {map}: {SpawnPoint.All.Count} spawns, {stand.Count} standing places, {lines} lines, {open} new lines into spawns");
            foreach (var kv in fresh) Debug.Log($"[LR2] SHEET safety {map}: {kv.Value} through {kv.Key}");
            foreach (var kv in at) Debug.Log($"[LR2] SHEET open {map}|{kv.Key}|{string.Join(";", kv.Value)}");
        }
    }
}
