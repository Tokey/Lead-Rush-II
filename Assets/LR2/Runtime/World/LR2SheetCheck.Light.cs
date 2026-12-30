using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using LR2.Characters;
using LR2.Combat;
using LR2.Core;
using LR2.Weapons;
using UnityEngine;
using UnityEngine.Rendering.HighDefinition;

namespace LR2.World
{
    /// <summary>
    /// B424 pictures of the light through the holes, taken in a running match with the settings of the player's own camera, so that they
    /// have the game's grade: <c>-lr2QaBot -lr2Scene LR2_Foundry -lr2Look -lr2LookShots -lr2SheetLight -lr2Sheets</c>.
    /// <c>-lr2SheetMoods day,gold,fog,rain,storm</c>, <c>-lr2SheetParts stills,clip,gain,perf</c>.
    /// </summary>
    internal sealed partial class LR2SheetCheck
    {
        public static IEnumerator Light(SoldierController player, string dir, string scene)
        {
            var go = new GameObject("[LR2 Sheet Light]");
            var it = go.AddComponent<LR2SheetCheck>();
            yield return it.LightRun(player, dir, scene.StartsWith("LR2_") ? scene.Substring(4) : scene);
            UnityEngine.Object.Destroy(go);
        }

        private bool _still = true;

        private IEnumerator LightRun(SoldierController player, string dir, string map)
        {
            _dir = dir;
            Directory.CreateDirectory(_dir);
            var main = Camera.main;
            var go = new GameObject("sheet light camera");
            _cam = go.AddComponent<Camera>();
            var data = go.AddComponent<HDAdditionalCameraData>();
            if (main != null)
            {
                _cam.CopyFrom(main);
                if (main.TryGetComponent(out HDAdditionalCameraData theirs)) theirs.CopyTo(data);
                Debug.Log($"[LR2] SHEET camera as {main.name}");
            }
            _rt = new RenderTexture(1920, 1080, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
            _read = new Texture2D(1920, 1080, TextureFormat.RGB24, false);
            _cam.targetTexture = _rt;
            _cam.depth = 100f; _cam.fieldOfView = 62f; _cam.nearClipPlane = 0.05f; _cam.enabled = true;
            foreach (var c in FindObjectsByType<Camera>()) if (c != _cam && c.targetTexture == null) c.enabled = false;
            yield return new WaitForSecondsRealtime(3f);
            Debug.Log($"[LR2] SHEET light {map}: {LR2SheetWalls.Last}");
            var picks = new List<LR2SheetWalls.Panel>();
            Pick(false, picks);
            Pick(true, picks);
            if (picks.Count == 0) yield break;
            var parts = new HashSet<string>(LR2RunFlags.Text("-lr2SheetParts", "stills").Split(','));
            var moods = LR2RunFlags.Text("-lr2SheetMoods", "day,gold,fog,rain,storm").Split(',');
            Combatant other = null;
            foreach (var c in Combatant.All)
                if (c != null && c.IsAlive && !c.IsLocalPlayer && c.GetComponent<SoldierController>() != null) { other = c; break; }
            // nobody shoots or walks into the views
            foreach (var c in Combatant.All)
                if (c != null && c != other && !c.IsLocalPlayer && c.TryGetComponent(out AI.BotController bot)) bot.enabled = false;

            if (parts.Contains("strengths") || parts.Contains("perf"))
            {
                if (other != null && other.TryGetComponent(out AI.BotController last)) last.enabled = false;
                player.Health.SetInvulnerable(3600f);
            }
            if (parts.Contains("perf")) { yield return LightCost(map, picks[0]); yield break; }
            if (parts.Contains("strengths")) { yield return Strengths(map, moods); yield break; }
            if (parts.Contains("survey")) { yield return Survey(map); yield break; }

            var tin = picks[0];
            if (parts.Contains("stills"))
            {
                yield return Mood("day");
                LR2SheetWalls.Clear();
                foreach (var p in picks)
                {
                    yield return Burst(p, 45);
                }
                foreach (var mood in moods)
                {
                    yield return Mood(mood);
                    foreach (var p in picks)
                    {
                        if (p.wood && mood != "day" && mood != "fog") continue;
                        yield return Views(map + (p.wood ? "_wood_" : "_tin_") + mood, p);
                    }
                    if (mood == "day") yield return Extras(map, tin, other);
                    if (mood == "storm") yield return Flashing(map, tin);
                }
                yield return Lamped(map);
            }
            if (parts.Contains("close"))
            {
                yield return Mood("day");
                foreach (var p in picks) yield return Close(map + (p.wood ? "_wood" : "_tin"), p);
            }
            if (parts.Contains("breaks"))
            {
                yield return Mood("day");
                foreach (var p in picks) yield return Breaks(map + (p.wood ? "_wood" : "_tin"), p);
            }
            if (parts.Contains("nade"))
            {
                yield return Mood("day");
                yield return Torn(map, tin);
            }
            if (parts.Contains("gain"))
            {
                yield return Mood("fog");
                LR2SheetWalls.Clear();
                yield return Burst(tin, 45);
                yield return new WaitForSecondsRealtime(8f);
                Vector3 aim = Aim(tin);
                Look(tin, -SunSide(tin), 2.6f, 0.8f, 1.6f, aim);
                foreach (float g in new[] { 0f, 1f, 3f })
                {
                    LR2HoleLight.GainScale = g;
                    yield return Shot($"{map}_gain{g:0}", 0.6f);
                }
                LR2HoleLight.GainScale = 1f;
            }
            if (parts.Contains("clip"))
            {
                foreach (var mood in LR2RunFlags.Text("-lr2SheetClipMood", "day").Split(','))
                {
                    yield return Mood(mood);
                    LR2SheetWalls.Clear();
                    foreach (var p in picks) yield return Film(map + (p.wood ? "_wood_" : "_tin_") + mood, p);
                }
            }
        }

        /// <summary>On the dark side, looking a little into the light, where nothing stands between the eye and the wall.</summary>
        private void Against(LR2SheetWalls.Panel p, int dark, float dist, float high, float low = 0.8f)
        {
            Light sun = null;
            foreach (var l in FindObjectsByType<Light>()) if (l.type == LightType.Directional && l.enabled && (sun == null || l.intensity > sun.intensity)) sun = l;
            float sign = sun != null && Vector3.Dot(sun.transform.forward, p.along) < 0f ? -1f : 1f;
            Vector3 aim = p.At((p.u0 + p.u1) * 0.5f, p.v0 + Mathf.Min(low, (p.v1 - p.v0) * 0.5f), dark * 0.4f);
            foreach (float aside in new[] { 0.6f * sign, 0.3f * sign, -0.45f * sign, 0f })
            {
                Look(p, dark, dist, aside, high, aim);
                Vector3 eye = _cam.transform.position;
                if (!Physics.CheckSphere(eye, 0.3f, LR2Layers.EnvironmentMask, QueryTriggerInteraction.Ignore)
                    && !Physics.SphereCast(eye, 0.15f, (aim - eye).normalized, out _, (aim - eye).magnitude - 0.3f, LR2Layers.EnvironmentMask, QueryTriggerInteraction.Ignore)) break;
            }
        }

        /// <summary>The same view at half, once and twice the strength (<c>-lr2SheetPanels 12,4</c>): in each weather clear and with gun smoke, in the storm
        /// by a flash in the clouds.</summary>
        private IEnumerator Strengths(string map, string[] moods)
        {
            foreach (var mood in moods)
            {
                yield return Mood(mood);
                foreach (var id in LR2RunFlags.Text("-lr2SheetPanels", "0").Split(','))
                {
                    var p = LR2SheetWalls.Panels[int.Parse(id)];
                    LR2SheetWalls.Clear();
                    int lit = SunSide(p), dark = -lit;
                    yield return Burst(p, 30);
                    yield return new WaitForSecondsRealtime(9f);
                    string tag = $"st_{map}_{p.index:00}_{(p.wood ? "wood" : "tin")}_{mood}";
                    Against(p, dark, 2.5f, 1.5f);
                    yield return Shot(tag + "_clear", 1.2f);
                    Told(tag + "_clear", p);
                    float mid = (p.u0 + p.u1) * 0.5f;
                    for (int i = -1; i <= 1; i++) FX.LR2LingerSmoke.Gun(p.At(mid + i * 0.6f, p.v0 + 0.8f, dark * (p.thick * 0.5f + 0.6f)), 0.7f, 30f);
                    yield return new WaitForSecondsRealtime(4.5f);
                    foreach (var (name, k) in new[] { ("0none", 0f), ("1weak", 0.5f), ("2middle", 1f), ("3strong", 2f) })
                    {
                        LR2HoleLight.GainScale = k;
                        if (mood == "storm")
                        {
                            var ws = WeatherSystem.Instance;
                            ws.StormFx?.Hold(0.8f);
                            ws.StormFx?.CloudFlash(_cam, 1f, (p.normal * lit + Vector3.up * 0.95f + p.along * 0.25f).normalized, 900f);
                            yield return Shot(tag + "_" + name, 0.06f);
                        }
                        else yield return Shot(tag + "_" + name, 0.35f);
                        Told(tag + "_" + name, p);
                        if (mood == "storm") yield return new WaitForSecondsRealtime(1.5f);
                    }
                    LR2HoleLight.GainScale = 1f;
                    if (mood == "storm") yield return Shot(tag + "_nolightning", 0.3f);
                }
            }
        }

        /// <summary>Every panel the sun shines through, from its dark side: clear, and with smoke at one and three times the strength.</summary>
        private IEnumerator Survey(string map)
        {
            yield return Mood("day");
            foreach (var p in LR2SheetWalls.Panels)
            {
                if (p.u1 - p.u0 < 1f || p.v1 - p.v0 < 0.9f) continue;
                LR2SheetWalls.Clear();
                int dark = -SunSide(p);
                yield return Burst(p, 30);
                for (int i = 0; i < 20; i++) yield return null;
                int sun = 0, spots = 0;
                foreach (var h in p.holes) if (h.lit != null && h.lit.sun.on) { sun++; if (h.lit.sun.spot) spots++; }
                Debug.Log($"[LR2] SHEET survey {map} {p.index} {(p.wood ? "wood" : "tin")} {p.path}: holes {p.holes.Count}, sun through {sun}, spots {spots}, centre {p.Centre}, normal {p.normal}, dark side {dark}");
                if (sun < 6) continue;
                string tag = $"sv_{map}_{p.index:00}_{(p.wood ? "wood" : "tin")}";
                Vector3 aim = p.At((p.u0 + p.u1) * 0.5f, p.v0 + Mathf.Min(0.8f, (p.v1 - p.v0) * 0.5f), dark * 0.4f);
                Look(p, dark, 2.6f, 0.75f, 1.5f, aim);
                yield return Shot(tag + "_a", 0.8f);
                Haze(p, dark, 0.45f);
                yield return Shot(tag + "_b", 0.9f);
                LR2HoleLight.GainScale = 3f;
                yield return Shot(tag + "_c", 0.2f);
                LR2HoleLight.GainScale = 1f;
            }
        }

        /// <summary>One, five and thirty holes from close by and from the distances of a fight, on both faces.</summary>
        private IEnumerator Close(string tag, LR2SheetWalls.Panel p)
        {
            LR2SheetWalls.Clear();
            int lit = SunSide(p), dark = -lit;
            var rnd = new System.Random(5);
            foreach (int n in new[] { 1, 5, 30 })
            {
                yield return Fire(p, lit, n, rnd);
                yield return new WaitForSecondsRealtime(5f);
                if (p.holes.Count == 0) { Debug.Log($"[LR2] SHEET close {tag}: the wall took no hole"); yield break; }
                var h = p.holes[0];
                foreach (int side in new[] { lit, dark })
                {
                    string face = side == h.face ? "entry" : "exit";
                    Vector3 at = p.At(h.su, h.sv, p.mid);
                    foreach (var (name, d, turn) in new[] { ("04m", 0.4f, 0f), ("04m60", 0.4f, 60f), ("1m", 1f, 0f), ("1m60", 1f, 60f), ("3m", 3f, 0f), ("3m60", 3f, 60f), ("8m", 8f, 0f), ("8m45", 8f, 45f), ("5low", 5f, 20f) })
                    {
                        if (n == 1 && d > 1.5f || n == 30 && d < 0.9f) continue;
                        // to the side with more room
                        Vector3 best = default; float most = -1f;
                        foreach (float sign in new[] { 1f, -1f })
                        {
                            Vector3 away = Quaternion.AngleAxis(turn * sign, Vector3.up) * (p.normal * side);
                            if (name == "5low") away = (away + Vector3.down * 0.17f).normalized;     // from a crouch, against the sky
                            Vector3 from = at + away * ((p.thick + 0.05f) / Mathf.Max(0.3f, Mathf.Cos(turn * Mathf.Deg2Rad)));
                            float room = Physics.SphereCast(from, 0.12f, away, out var hit, d, LR2Layers.EnvironmentMask, QueryTriggerInteraction.Ignore) ? (from - at).magnitude + hit.distance : d;
                            if (room > most + 0.05f) { most = room; best = away; }
                        }
                        _cam.transform.SetPositionAndRotation(at + best * Mathf.Min(d, most), Quaternion.LookRotation(-best));
                        yield return Shot($"{tag}_{n:00}_{face}_{name}", 0.6f);
                    }
                }
            }
            Seen(tag, p);
            Standing(p);
            Told(tag + "_close", p);
        }

        /// <summary>Counts, on the drawn meshes themselves, how many holes one sees through from both sides straight on and from 30 and 60 degrees
        /// aside, up and down. Faces that look away do not count, as on the picture. The frame may stand in the way: counted for itself.</summary>
        private static void Seen(string tag, LR2SheetWalls.Panel p)
        {
            const int layer = 31;
            var made = new List<GameObject>();
            foreach (var m in p.Meshes)
                for (int sub = 0; sub < m.subMeshCount; sub++)
                {
                    if (sub == 2 || m.GetIndexCount(sub) == 0) continue;
                    var copy = new Mesh { indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 };
                    copy.vertices = m.vertices; copy.triangles = m.GetTriangles(sub);
                    var go = new GameObject("seen " + sub) { layer = layer };
                    var mc = go.AddComponent<MeshCollider>();
                    mc.cookingOptions = MeshColliderCookingOptions.None;
                    mc.sharedMesh = copy;
                    made.Add(go);
                }
            Physics.SyncTransforms();
            foreach (float turn in new[] { 0f, 30f, 60f })
            {
                int open = 0, frame = 0, closed = 0;
                foreach (var h in p.holes)
                    foreach (int side in new[] { 1, -1 })
                        for (int way = 0; way < (turn == 0f ? 1 : 4); way++)
                        {
                            if (h.kind == LR2SheetWalls.Dent) continue;
                            Vector3 away = Quaternion.AngleAxis(turn, way == 0 ? Vector3.up : way == 1 ? -Vector3.up : way == 2 ? p.along : -p.along) * (p.normal * side);
                            Vector3 at = p.Middle(h, side), eye = at + away * 0.6f, x = Vector3.Cross(away, Vector3.up).normalized, y = Vector3.Cross(x, away);
                            bool clear = false, timber = false;
                            for (int i = 0; i < 17 && !clear; i++)
                            {
                                Vector3 off = i == 0 ? Vector3.zero : (x * Mathf.Cos(i * 0.785f) + y * Mathf.Sin(i * 0.785f)) * h.r * (i < 9 ? 0.45f : 0.8f);
                                if (!Physics.Raycast(eye + off, -away, out var hit, 2.4f, 1 << layer)) clear = true;
                                else timber |= hit.collider.name == "seen 3" || hit.collider.name == "seen 5";
                            }
                            if (clear) open++; else if (timber) frame++; else closed++;
                        }
                Debug.Log($"[LR2] SHEET seen {tag}: {p.holes.Count} holes from {turn:0} degrees aside: {open} open, {frame} with a timber behind or before them, {closed} closed");
            }
            foreach (var go in made) { Destroy(go.GetComponent<MeshCollider>().sharedMesh); DestroyImmediate(go); }
        }

        /// <summary>Tall things that stand near a panel, with their names.</summary>
        private static void Standing(LR2SheetWalls.Panel p)
        {
            foreach (var r in FindObjectsByType<MeshRenderer>())
            {
                if (!r.enabled || r.forceRenderingOff || r.name.StartsWith("B424") || r.name.StartsWith("B324")) continue;
                var b = r.bounds;
                if (b.size.y < 1.2f || b.size.x > 14f || b.size.z > 14f || b.SqrDistance(p.Centre) > 4f) continue;
                Debug.Log($"[LR2] SHEET stands near {p.path}: {WallBreach.PathOf(r.transform, false)} size {b.size} at {b.center} mats {string.Join(",", Array.ConvertAll(r.sharedMaterials, m => m != null ? m.name : "null"))}");
            }
        }

        /// <summary>What holds and what gives: sixty rounds spread over the wall, then eight on one place, twice, then a grenade at its foot.</summary>
        private IEnumerator Breaks(string tag, LR2SheetWalls.Panel p)
        {
            float Gone()
            {
                if (p.cells == null) return 0f;
                int all = 0, gone = 0;
                for (float u = p.u0 + 0.05f; u < p.u1; u += 0.1f)
                    for (float v = p.v0 + 0.05f; v < p.v1; v += 0.1f) { all++; if (p.cells.GoneAt(u, v)) gone++; }
                return gone * 100f / Mathf.Max(1, all);
            }
            LR2SheetWalls.Clear();
            int lit = SunSide(p);
            var rnd = new System.Random(11);
            float mid = (p.u0 + p.u1) * 0.5f, high = p.v0 + Mathf.Min(1.35f, (p.v1 - p.v0) * 0.65f), was = Gone();
            yield return Fire(p, lit, 60, rnd);
            Debug.Log($"[LR2] SHEET breaks {tag}: gone {was:F1} percent before, {Gone():F1} after {p.holes.Count} spread rounds");
            yield return new WaitForSecondsRealtime(4f);
            Look(p, lit, 2.6f, 0.3f, 1.6f, Aim(p));
            yield return Shot(tag + "_60", 0.8f);
            Look(p, -lit, 2.6f, 0.3f, 1.6f, Aim(p));
            yield return Shot(tag + "_60_back", 0.8f);
            for (int k = 0; k < 3; k++)
            {
                float u = p.Between(mid + (k - 1) * 0.75f, high), v = high + (k - 1) * 0.22f;
                was = Gone();
                for (int i = 0; i < 9; i++)
                {
                    Round(p, lit, u + ((float)rnd.NextDouble() - 0.5f) * 0.09f, v + ((float)rnd.NextDouble() - 0.5f) * 0.14f, 0.02f, rnd);
                    yield return new WaitForSecondsRealtime(0.08f);
                    if (k == 1 && i == 7) { Look(p, lit, 1.8f, 0.2f, 1.6f, p.At(u, v, 0f)); }
                }
                Debug.Log($"[LR2] SHEET breaks {tag}: gone {was:F1} percent before, {Gone():F1} after nine rounds on 14 cm");
                if (k == 1) yield return Shot(tag + "_nine_now", 0.15f);
            }
            yield return new WaitForSecondsRealtime(6f);
            foreach (int side in new[] { lit, -lit })
            {
                Look(p, side, 2.3f, 0.2f, 1.6f, Aim(p));
                yield return Shot(tag + (side == lit ? "_nine" : "_nine_back"), 0.8f);
            }
            Look(p, lit, 0.9f, 0.2f, 1.5f, p.At(p.Between(mid, high), high, 0f));
            yield return Shot(tag + "_nine_near", 0.8f);
            yield return Torn(tag, p);
            Look(p, lit, 1.5f, 0.3f, 1.3f, p.At(mid, p.v0 + 0.9f, 0f));
            yield return Shot(tag + "_torn_near", 0.8f);
            if (LR2RunFlags.HasFlag("-lr2SheetWhite")) yield return White(tag, p, lit);
        }

        /// <summary>What stands or is projected in the room of a wall that fell: names, then pictures without them.</summary>
        private IEnumerator White(string tag, LR2SheetWalls.Panel p, int lit)
        {
            Look(p, lit, 3.4f, 0.5f, 1.7f, Aim(p));
            var room = new Bounds(p.Centre, Vector3.zero);
            for (int i = 0; i < 8; i++) room.Encapsulate(p.At((i & 1) == 0 ? p.u0 : p.u1, (i & 2) == 0 ? p.v0 : p.v1, ((i & 4) == 0 ? 0.5f : -0.5f) * p.thick));
            var decals = new List<UnityEngine.Rendering.HighDefinition.DecalProjector>();
            foreach (var d in FindObjectsByType<UnityEngine.Rendering.HighDefinition.DecalProjector>())
                if (d.enabled && room.Intersects(new Bounds(d.transform.position, Vector3.one * Mathf.Max(d.size.x, Mathf.Max(d.size.y, d.size.z)))))
                {
                    decals.Add(d);
                    Debug.Log($"[LR2] SHEET room decal {WallBreach.PathOf(d.transform, false)} size {d.size} mat {(d.material != null ? d.material.name : "none")}");
                }
            var things = new List<Renderer>();
            foreach (var r in FindObjectsByType<Renderer>())
                if (r.enabled && r.bounds.Intersects(room))
                {
                    if (things.Count < 80) Debug.Log($"[LR2] SHEET room {r.GetType().Name} {WallBreach.PathOf(r.transform, false)} size {r.bounds.size} mat {(r.sharedMaterial != null ? r.sharedMaterial.name + " / " + r.sharedMaterial.shader.name : "none")}");
                    things.Add(r);
                }
            foreach (var d in decals) d.enabled = false;
            yield return Shot(tag + "_white_nodecals", 1f);
            foreach (var r in things) if (r.bounds.size.magnitude > 60f) r.enabled = false;
            yield return Shot(tag + "_white_nobig", 1f);
        }

        /// <summary>A grenade at the wall: what tears and what falls.</summary>
        private IEnumerator Torn(string map, LR2SheetWalls.Panel p)
        {
            LR2SheetWalls.Clear();
            int lit = SunSide(p);
            float mid = (p.u0 + p.u1) * 0.5f;
            Look(p, lit, 3.4f, 0.5f, 1.7f, Aim(p));
            yield return Shot(map + "_torn_before", 1f);
            for (int i = 0; i < 2; i++)
            {
                var frag = LR2Grenade.Throw(null, null, p.At(mid - 0.3f + i * 0.6f, p.v0 + 0.5f, lit * (p.thick * 0.5f + 0.25f)), Vector3.zero);
                float give = Time.time + 12f;
                while (frag != null && !frag.IsExploded && Time.time < give) yield return null;
                yield return new WaitForSecondsRealtime(1.5f);
            }
            yield return new WaitForSecondsRealtime(14f);
            yield return Shot(map + "_torn_after", 0.2f);
            Look(p, -lit, 3.4f, 0.5f, 1.7f, Aim(p));
            yield return Shot(map + "_torn_after_back", 0.6f);
        }

        private IEnumerator Mood(string mood)
        {
            var ws = WeatherSystem.Instance;
            if (ws == null) yield break;
            WeatherSystem.s_darkAt = mood == "gold" ? 0.97f : mood == "storm" ? 0.5f : 0f;
            var kind = mood == "fog" ? WeatherKind.Fog : mood == "rain" ? WeatherKind.Drizzle : mood == "storm" ? WeatherKind.Thunderstorm : WeatherKind.DuskClear;
            bool there = ws.ForceWeatherNow(kind);
            ws.EndThunderRain();      // the shower of the match start
            yield return new WaitForSecondsRealtime(9f);
            Debug.Log($"[LR2] SHEET mood {mood}: preset {(there ? "set" : "MISSING")}, rain {ws.EffectiveRain:F2}, gold {ws.Gold:F2}");
        }

        private static Vector3 Aim(LR2SheetWalls.Panel p) => p.At((p.u0 + p.u1) * 0.5f, p.v0 + Mathf.Min(1.2f, (p.v1 - p.v0) * 0.6f), 0f);

        /// <summary>Rounds from the sunlit side, spread so that no piece is torn out.</summary>
        private IEnumerator Burst(LR2SheetWalls.Panel p, int holes)
        {
            yield return Fire(p, SunSide(p), holes, new System.Random(5));
        }

        private static void Haze(LR2SheetWalls.Panel p, int side, float strength)
        {
            float mid = (p.u0 + p.u1) * 0.5f, high = p.v0 + Mathf.Min(1.2f, (p.v1 - p.v0) * 0.6f);
            for (int i = 0; i < 6; i++)
                LR2HoleLight.Smoke(p.At(mid + (i - 2.5f) * 0.45f, high - 0.35f + (i % 3) * 0.3f, side * (p.thick * 0.5f + 0.5f + (i & 1) * 0.5f)), 0.8f, strength, 14f);
        }

        private void Told(string name, LR2SheetWalls.Panel p)
            => Debug.Log($"[LR2] SHEET light {name}: holes {p.holes.Count}, rays {LR2HoleLight.Drawn}, threads {LR2HoleLight.Threads}, spots {LR2HoleLight.Spots}, sun rays apart {LR2HoleLight.SunSpread:F2} deg, sun {LR2HoleLight.SunStrength:F2}, smoke puffs {LR2HoleLight.Puffs}, {LR2HoleLight.LastMs:F2} ms");

        private IEnumerator Views(string tag, LR2SheetWalls.Panel p)
        {
            int lit = SunSide(p), dark = -lit;
            Vector3 aim = Aim(p);
            Look(p, lit, 2.4f, 0.3f, 1.6f, aim);
            yield return Shot(tag + "_bright", 1.5f);
            Look(p, dark, 2.4f, 0.3f, 1.6f, aim);
            yield return Shot(tag + "_dark_clear", 1.2f);
            Told(tag + "_dark_clear", p);
            Look(p, dark, 2.6f, 0.85f, 1.5f, p.At((p.u0 + p.u1) * 0.5f, aim.y - p.origin.y - 0.3f, dark * 0.5f));
            yield return Shot(tag + "_dark_side_clear", 0.4f);
            Haze(p, dark, 0.45f);
            yield return Shot(tag + "_dark_side_smoke", 1f);
            Told(tag + "_dark_side_smoke", p);
            Look(p, dark, 2.4f, 0.3f, 1.6f, aim);
            yield return Shot(tag + "_dark_smoke", 0.5f);
            // low, looking up into the light
            Look(p, dark, 1.3f, 0.35f, 0.7f, p.At((p.u0 + p.u1) * 0.5f, aim.y - p.origin.y + 0.15f, 0f));
            yield return Shot(tag + "_into_smoke", 0.5f);
            yield return new WaitForSecondsRealtime(12f);
        }

        private IEnumerator Extras(string map, LR2SheetWalls.Panel p, Combatant other)
        {
            int dark = -SunSide(p);
            float mid = (p.u0 + p.u1) * 0.5f;
            Vector3 aim = Aim(p);
            if (other != null)
            {
                var man = other.GetComponent<SoldierController>();
                if (other.TryGetComponent(out AI.BotController bot)) bot.enabled = false;
                Vector3 at = p.At(mid + 0.25f, 0f, dark * (p.thick * 0.5f + 0.75f));
                at.y = Floor(at, p.origin.y + p.v0) + 0.05f;
                man.Teleport(at, Quaternion.LookRotation(p.normal * dark).eulerAngles.y);
                Look(p, dark, 2.9f, 0.8f, 1.6f, aim);
                Haze(p, dark, 0.5f);
                yield return Shot(map + "_soldier", 1.2f);
                Told(map + "_soldier", p);
                man.Teleport(at + Vector3.up * 40f, 0f);
                yield return Shot(map + "_soldier_gone", 0.4f);
                yield return new WaitForSecondsRealtime(12f);
            }
            // a grenade on the dark side: its smoke and dust stand in the light
            Look(p, dark, 3.4f, 0.9f, 1.6f, aim);
            Vector3 spot = p.At(mid - 0.9f, p.v0 + 0.4f, dark * (p.thick * 0.5f + 1.8f));
            var frag = LR2Grenade.Throw(null, null, spot, Vector3.zero);
            float give = Time.time + 12f;
            while (frag != null && !frag.IsExploded && Time.time < give) yield return null;
            float t0 = Time.time;
            foreach (float after in new[] { 0.1f, 1.2f, 3.5f, 7f })
            {
                while (Time.time - t0 < after) yield return null;
                yield return Shot($"{map}_nade_{after * 10f:00}", 0f);
                Told($"{map}_nade_{after * 10f:00}", p);
            }
            yield return new WaitForSecondsRealtime(20f);
        }

        /// <summary>A shot and a lightning flash on the far side of the wall.</summary>
        private IEnumerator Flashing(string map, LR2SheetWalls.Panel p)
        {
            int lit = SunSide(p), dark = -lit;
            float mid = (p.u0 + p.u1) * 0.5f;
            Vector3 aim = Aim(p);
            Look(p, dark, 2.4f, 0.5f, 1.6f, aim);
            foreach (bool smoke in new[] { false, true })
            {
                if (smoke) Haze(p, dark, 0.45f);
                yield return Shot(map + "_muzzle_" + (smoke ? "smoke_" : "") + "before", 0.8f);
                Round(p, lit, mid + 0.7f, aim.y - p.origin.y, 0.02f, new System.Random(1));
                yield return Shot(map + "_muzzle_" + (smoke ? "smoke_" : "") + "flash", 0f);
                Told(map + "_muzzle", p);
                yield return new WaitForSecondsRealtime(0.5f);
                LR2HoleLight.Flash(p.At(mid - 0.5f, p.v0 + 1.6f, lit * 4f), new Color(0.78f, 0.85f, 1f), 2.5f, 0.3f);
                yield return Shot(map + "_blast_" + (smoke ? "smoke_" : "") + "flash", 0f);
                Told(map + "_blast_flash", p);
            }
            yield return new WaitForSecondsRealtime(12f);
        }

        /// <summary>The panel nearest to a lamp or fire, at its darkest.</summary>
        private IEnumerator Lamped(string map)
        {
            yield return Mood("storm");
            var lamps = new List<LR2HoleLight.Source>();
            LR2WarLights.Lamps(lamps);
            if (LR2Lamp.Lamps != null)
                foreach (var lamp in LR2Lamp.Lamps)
                {
                    if (lamp == null || lamp.Broken) continue;
                    var l = lamp.GetComponentInChildren<Light>();
                    if (l != null && l.isActiveAndEnabled) lamps.Add(new LR2HoleLight.Source { at = l.transform.position, candela = l.intensity, range = l.range });
                }
            LR2SheetWalls.Panel best = null; float most = 25f; Vector3 from = default; int side = 1;
            foreach (var p in LR2SheetWalls.Panels)
            {
                if (p.wood || p.u1 - p.u0 < 1f) continue;
                Vector3 mid = Aim(p);
                foreach (var l in lamps)
                {
                    float d2 = (mid - l.at).sqrMagnitude, lux = l.candela / Mathf.Max(0.25f, d2);
                    float across = Vector3.Dot(mid - l.at, p.normal);
                    if (lux <= most || d2 > 80f || Mathf.Abs(across) < 0.3f) continue;
                    if (Physics.Raycast(l.at, (mid - l.at).normalized, Mathf.Max(0f, Mathf.Sqrt(d2) - 0.4f), LR2Layers.EnvironmentMask, QueryTriggerInteraction.Ignore)) continue;
                    most = lux; best = p; from = l.at; side = across > 0f ? -1 : 1;
                }
            }
            if (best == null) { Debug.Log($"[LR2] SHEET lamp {map}: no lamp or fire near a tin panel ({lamps.Count} sources)"); yield break; }
            LR2SheetWalls.Clear();
            yield return Fire(best, side, 40, new System.Random(8));
            yield return new WaitForSecondsRealtime(10f);
            Debug.Log($"[LR2] SHEET lamp {map}: {best.path}, {most:F0} lux at the wall from a lamp at {from}");
            Look(best, -side, 2.2f, -0.35f, 1.6f, Aim(best));
            yield return Shot(map + "_lamp_clear", 1f);
            Told(map + "_lamp_clear", best);
            Haze(best, -side, 0.5f);
            yield return Shot(map + "_lamp_smoke", 1.2f);
            Told(map + "_lamp_smoke", best);
        }

        /// <summary>Frames at 60 a second: two bursts through the wall seen from the dark side, gun smoke drifting there.</summary>
        private IEnumerator Film(string tag, LR2SheetWalls.Panel p)
        {
            int lit = SunSide(p), dark = -lit;
            float mid = (p.u0 + p.u1) * 0.5f, high = p.v0 + Mathf.Min(1.2f, (p.v1 - p.v0) * 0.6f);
            var rnd = new System.Random(9);
            string frames = Path.Combine(_dir, "frames_" + tag);
            Directory.CreateDirectory(frames);
            Look(p, dark, 2.1f, 0.55f, 1.0f, p.At(mid, high - 0.1f, 0f));      // low, a little into the light
            yield return new WaitForSecondsRealtime(2f);
            Time.captureFramerate = 60;
            Haze(p, dark, 0.3f);
            int shot = 0;
            for (int i = 0; i < 300; i++)
            {
                if ((i >= 30 && i < 75 || i >= 140 && i < 185) && i % 5 == 0)
                {
                    int burst = i < 110 ? 0 : 1;
                    float u = mid + (burst == 0 ? -0.4f : 0.35f) + (shot % 9 - 4f) * 0.08f + ((float)rnd.NextDouble() - 0.5f) * 0.07f;
                    float v = high + (burst == 0 ? -0.15f : 0.15f) + (shot % 9 - 4f) * 0.035f + ((float)rnd.NextDouble() - 0.5f) * 0.12f;
                    Round(p, lit, Mathf.Clamp(u, p.u0 + 0.08f, p.u1 - 0.08f), Mathf.Clamp(v, p.v0 + 0.1f, p.v1 - 0.08f), 0.02f, rnd);
                    shot++;
                }
                if (i == 100 || i == 200) Haze(p, dark, 0.35f);
                yield return new WaitForEndOfFrame();
                Save(Path.Combine(frames, $"f{i:0000}.png"));
                yield return null;
            }
            Time.captureFramerate = 0;
            Told(tag + "_film", p);
        }

        /// <summary>Frame time of one fixed view with 0, 20 and 100 holes, the light on and off, clear and with smoke in it.</summary>
        private IEnumerator LightCost(string map, LR2SheetWalls.Panel p)
        {
            QualitySettings.vSyncCount = 0;
            Application.targetFrameRate = -1;
            yield return Mood("day");
            LR2SheetWalls.Clear();
            int lit = SunSide(p), dark = -lit;
            Look(p, dark, 2.6f, 0.7f, 1.6f, Aim(p));
            yield return new WaitForSecondsRealtime(8f);
            var light = FindAnyObjectByType<LR2HoleLight>();
            var times = new List<float>(4096);
            foreach (int holes in new[] { 0, 20, 100 })
            {
                if (holes > 0)
                {
                    yield return Burst(p, holes);
                    Look(p, dark, 2.6f, 0.7f, 1.6f, Aim(p));
                    yield return new WaitForSecondsRealtime(14f);
                }
                foreach (bool smoke in new[] { false, true })
                    for (int round = 0; round < 2; round++)
                        foreach (bool on in new[] { true, false })
                        {
                            if (light != null)
                            {
                                light.enabled = on;
                                foreach (var r in light.GetComponentsInChildren<MeshRenderer>()) r.enabled = on;
                            }
                            if (smoke) Haze(p, dark, 0.45f);
                            yield return new WaitForSecondsRealtime(1f);
                            times.Clear();
                            double cpu = 0;
                            float until = Time.realtimeSinceStartup + 4f;
                            while (Time.realtimeSinceStartup < until) { yield return null; times.Add(Time.unscaledDeltaTime * 1000f); cpu += on ? LR2HoleLight.LastMs : 0f; }
                            times.Sort();
                            Debug.Log($"[LR2] SHEET cost {map}: holes {p.holes.Count}, {(smoke ? "smoke" : "clear")}, light {(on ? "on" : "off")}: frame median {times[times.Count / 2]:F2} ms of {times.Count}, light main thread {cpu / times.Count:F3} ms, threads {(on ? LR2HoleLight.Threads : 0)}, spots {(on ? LR2HoleLight.Spots : 0)}");
                        }
                if (light != null) light.enabled = true;
            }
        }
    }
}
