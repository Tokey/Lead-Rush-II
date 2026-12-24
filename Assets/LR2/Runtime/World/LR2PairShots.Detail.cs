using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using LR2.Core;
using LR2.Game;
using LR2.World.Detail;
using UnityEngine;

namespace LR2.World
{
    internal sealed partial class LR2PairShots
    {
        /// <summary>
        /// 12-23, <c>-lr2PairParts detail</c> (with <c>-lr2Detail</c>): for every family and every kind of thing it draws on: one picture from 2 m, one
        /// from 8 and one from 25, each with the detail and without it from the same place at the same moment
        /// (<c>detail_containers_Container_near</c>, <c>..._near_old</c>); four wide views (<c>detail_wide_0</c>); then a test that the levels
        /// really change with the distance. <c>-lr2PairKind a,b</c>: only names that hold one of these words. <c>-lr2PairEyes x:y:z:yaw:pitch,...</c>:
        /// views from places of your own (<c>detail_eye_0</c>; pitch above 0 looks up). <c>-lr2PairAsk x:y:z:yaw:pitch,...</c>: the log
        /// names what is drawn along that line of sight, nearest first ("what is this thing in the sky?").
        /// </summary>
        private IEnumerator DetailFilm(Vector3 outside, float outsideYaw)
        {
            for (int f = 0; f < 3600 && !LR2Detail.Ready; f++) yield return null;
            var detail = LR2Detail.Instance;
            if (detail == null || LR2Detail.InForce == 0) { Debug.Log("[LR2] PAIR SHOTS detail: off (needs -lr2Detail)"); yield break; }
            Debug.Log("[LR2] PAIR SHOTS detail: " + LR2Detail.Last);
            Alone(null);
            At(outside, outsideYaw);
            string only = LR2PresenterProbe.Arg("-lr2PairKind");
            var words = only != null ? only.Split(',') : null;
            var groups = detail.Spots.GroupBy(s => "detail_" + s.family + "_" + s.host.Kind).OrderBy(g => g.Key, StringComparer.Ordinal).ToList();
            var missing = new StringBuilder();
            foreach (var g in groups)
            {
                if (words != null && !words.Any(w => g.Key.IndexOf(w, StringComparison.OrdinalIgnoreCase) >= 0)) continue;
                var some = g.Take(200).ToList();
                foreach (var (name, far, least) in new[] { ("near", 2f, 1.2f), ("middle", 8f, 5f), ("far", 25f, 13f) })
                {
                    if (!Look(some, far, least, out Pose eye, out string on)) { missing.Append(' ').Append(g.Key).Append('_').Append(name); continue; }
                    _drawer.pose = eye;
                    yield return OnOff(g.Key + "_" + name);
                    Debug.Log($"[LR2] PAIR SHOTS detail: {g.Key}_{name} is {on}");
                }
            }
            if (missing.Length > 0) Debug.Log("[LR2] PAIR SHOTS detail: no free view for" + missing);
            _drawer.pose = null;

            string eyes = LR2PresenterProbe.Arg("-lr2PairEyes");
            if (eyes != null)
            {
                int n = 0;
                foreach (string e in eyes.Split(','))
                {
                    if (!EyeOf(e, out Pose eye)) continue;
                    _drawer.pose = eye;
                    yield return OnOff("detail_eye_" + n++);
                }
                _drawer.pose = null;
            }
            string ask = LR2PresenterProbe.Arg("-lr2PairAsk");
            if (ask != null)
                foreach (string e in ask.Split(','))
                {
                    if (!EyeOf(e, out Pose eye)) continue;
                    var ray = new Ray(eye.position, eye.rotation * Vector3.forward);
                    var met = new List<(float at, Renderer r)>();
                    foreach (var r in UnityEngine.Object.FindObjectsByType<Renderer>())
                        if (r.isVisible && !(r is ParticleSystemRenderer) && r.bounds.IntersectRay(ray, out float at) && at > 0f) met.Add((at, r));
                    Debug.Log($"[LR2] PAIR SHOTS ask {e}: " + string.Join(" | ", met.OrderBy(m => m.at).Take(14).Select(m => System.FormattableString.Invariant($"{m.at:0.0} m {WallBreach.PathOf(m.r.transform, true)} {m.r.bounds.size}"))));
                }

            if (words == null || Array.IndexOf(words, "wide") >= 0)
            {
                var spawns = UnityEngine.Object.FindObjectsByType<SpawnPoint>().Select(s => s.transform.position).OrderBy(p => p.x).ThenBy(p => p.z).ToList();
                Vector3 mid = Vector3.zero;
                foreach (var s in spawns) mid += s / Mathf.Max(1, spawns.Count);
                for (int k = 0; k < 4 && spawns.Count > 0; k++)
                {
                    Vector3 from = spawns[k * (spawns.Count - 1) / 3] + Vector3.up * 1.65f, to = mid + Vector3.up * 1.2f - from;
                    to.y = Mathf.Clamp(to.y, -2f, 2f);
                    _drawer.pose = new Pose(from, Quaternion.LookRotation(to));
                    yield return OnOff("detail_wide_" + k);
                }
                _drawer.pose = null;
            }
            if (words == null || Array.IndexOf(words, "levels") >= 0) yield return DetailLevels(detail, outside);
            At(outside, outsideYaw);
        }

        /// <summary>A place and a line of sight as <c>x:y:z:yaw:pitch</c>. A wrong one is named in the log and left out.</summary>
        private static bool EyeOf(string text, out Pose eye)
        {
            var parts = text.Split(':');
            var v = new float[5];
            bool ok = parts.Length >= 5;
            for (int i = 0; ok && i < 5; i++) ok = float.TryParse(parts[i], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out v[i]);
            eye = ok ? new Pose(new Vector3(v[0], v[1], v[2]), Quaternion.Euler(-v[4], v[3], 0f)) : default;
            if (!ok) Debug.LogWarning($"[LR2] PAIR SHOTS detail: \"{text}\" is not x:y:z:yaw:pitch, left out");
            return ok;
        }

        /// <summary>The same moment with and without detail: time stands still in between.</summary>
        private IEnumerator OnOff(string name)
        {
            yield return Frames(30);          // textures of the new place come in
            float scale = Time.timeScale;
            Time.timeScale = 0f;
            yield return Shot(name, 0.3f);
            LR2Detail.Hidden = true;
            yield return Shot(name + "_old", 0.3f);
            LR2Detail.Hidden = false;
            Time.timeScale = scale;
            yield return Frames(2);
        }

        /// <summary>A place from which one of these is seen freely at this distance, or at least at <paramref name="least"/>.</summary>
        private static bool Look(List<LR2Detail.Spot> spots, float far, float least, out Pose eye, out string on)
        {
            float best = 0f;
            eye = default; on = null;
            foreach (var s in spots)
            {
                var h = s.host;
                var body = h.Source as Transform;
                if (body == null || !body.gameObject.activeInHierarchy) continue;
                Vector3 c = h.World((s.low + s.high) * 0.5f), size = s.high - s.low;
                float half = Mathf.Abs(h.WorldDir(Vector3.up).y) > 0.9f ? size.y * 0.5f : size.magnitude * 0.3f;
                Vector3 front = h.WorldDir(h.LengthOnZ ? Vector3.right : Vector3.forward);
                foreach (float up in new[] { 0f, 30f, -30f, 55f })
                    for (int k = 0; k < 12; k++)
                    {
                        // from the front first, a little aside
                        Vector3 way = Quaternion.Euler(0f, 25f + ((k & 1) == 0 ? 1f : -1f) * 30f * ((k + 1) / 2), 0f) * front;
                        way.y = 0f; way.Normalize();
                        float deep = Mathf.Min(3f, Mathf.Abs(Vector3.Dot(way, h.WorldDir(Vector3.right))) * size.x * 0.5f + Mathf.Abs(Vector3.Dot(way, h.WorldDir(Vector3.forward))) * size.z * 0.5f);
                        Vector3 dir = (way * Mathf.Cos(up * Mathf.Deg2Rad) + Vector3.up * Mathf.Sin(up * Mathf.Deg2Rad)).normalized, aim = c;
                        if (up == 0f)
                        {
                            // at the height of the eyes over the floor, looking at the nearest height of the thing
                            Vector3 foot = c + way * (far + deep);
                            if (!Physics.Raycast(new Vector3(foot.x, c.y + 0.5f, foot.z), Vector3.down, out var floor, 12f, LR2Layers.GroundMask, QueryTriggerInteraction.Ignore)) continue;
                            float y = floor.point.y + 1.6f;
                            aim.y = Mathf.Clamp(y, c.y - half + 0.15f, Mathf.Max(c.y - half + 0.15f, c.y + half - 0.15f));
                            dir = new Vector3(foot.x, y, foot.z) - aim;
                            if (Mathf.Abs(dir.y) > new Vector2(dir.x, dir.z).magnitude) continue;
                            dir.Normalize();
                        }
                        // out of the thing first, then to the eye
                        float free = far + deep;
                        if (Physics.Raycast(aim + dir * (deep + 0.12f), dir, out var stop, far, LR2Layers.EnvironmentMask, QueryTriggerInteraction.Ignore)) free = deep + 0.12f + stop.distance - 0.25f;
                        float seen = Mathf.Min(far, free - deep);
                        if (seen < least || seen <= best + 0.05f || Physics.CheckSphere(aim + dir * (deep + seen), 0.2f, LR2Layers.EnvironmentMask, QueryTriggerInteraction.Ignore)) continue;
                        best = seen;
                        eye = new Pose(aim + dir * (deep + seen), Quaternion.LookRotation(-dir));
                        on = $"{h.Path} (id {h.Id}) from {seen:0.0} m, {up:0} degrees above";
                        if (seen > far - 0.05f) return true;
                    }
            }
            return on != null;
        }

        /// <summary>
        /// Does Unity change the level by itself? A thing with five bars at level 0 and one less at every next level hangs in the sky. At each
        /// distance one picture with the level left to Unity, then one with each level forced; the forced one that looks the same tells
        /// what Unity drew. The log gives it beside what the curve should give for this camera.
        /// </summary>
        private IEnumerator DetailLevels(LR2Detail detail, Vector3 outside)
        {
            var probe = detail.LevelProbe(out float[] steps, out float diameter);
            var cam = _drawer.view;
            Vector3 eye = outside + Vector3.up * 60f;
            _drawer.pose = new Pose(eye, Quaternion.identity);
            float perRadian = cam.pixelHeight / (2f * Mathf.Tan(cam.fieldOfView * 0.5f * Mathf.Deg2Rad)), stretch = perRadian / DetailLod.PixelsPerRadian;
            var small = new RenderTexture(480, 270, 0);
            var tex = new Texture2D(480, 270, TextureFormat.RGB24, false);
            Color32[] Read()
            {
                Graphics.Blit(_rt, small);
                var old = RenderTexture.active;
                RenderTexture.active = small;
                tex.ReadPixels(new Rect(0, 0, 480, 270), 0, 0);
                RenderTexture.active = old;
                return tex.GetPixels32();
            }
            var scale = Time.timeScale;
            Time.timeScale = 0f;
            int right = 0, asked = 0;
            for (int n = 0; n < steps.Length; n++)
            {
                float d = (n + 1 < steps.Length ? n == 0 ? steps[1] * 0.75f : (steps[n] + steps[n + 1]) * 0.5f : steps[n] * 1.2f) * stretch;
                probe.transform.position = eye + Vector3.forward * d;
                probe.forceMeshLod = -1;
                yield return Shot("detail_level_" + n, 0.4f);
                var auto = Read();
                var text = new StringBuilder();
                int seen = -1;
                double least = double.MaxValue;
                for (int l = 0; l < steps.Length; l++)
                {
                    probe.forceMeshLod = (short)l;
                    yield return Frames(24);
                    var one = Read();
                    double sum = 0;
                    for (int i = 0; i < one.Length; i++) sum += Math.Abs(one[i].r - auto[i].r) + Math.Abs(one[i].g - auto[i].g) + Math.Abs(one[i].b - auto[i].b);
                    sum /= one.Length;
                    text.Append(FormattableString.Invariant($" {sum:0.000}"));
                    if (sum < least) { least = sum; seen = l; }
                }
                asked++;
                if (seen == n) right++;
                Debug.Log(FormattableString.Invariant($"[LR2] PAIR SHOTS detail levels: {d:0.0} m, should be level {n}, looks like level {seen} (difference to each forced level:{text})"));
            }
            Debug.Log($"[LR2] PAIR SHOTS detail levels: {right} of {asked} distances right; camera {cam.pixelWidth} x {cam.pixelHeight}, {cam.fieldOfView:0.0} degrees, diameter {diameter:0.00} m");
            Time.timeScale = scale;
            UnityEngine.Object.Destroy(probe.gameObject);
            UnityEngine.Object.Destroy(tex);
            small.Release();
            UnityEngine.Object.Destroy(small);
            _drawer.pose = null;
        }
    }
}
