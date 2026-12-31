using System.Collections;
using System.Collections.Generic;
using System.IO;
using LR2.Characters;
using LR2.Game;
using UnityEngine;
using UnityEngine.Rendering.HighDefinition;

namespace LR2.World
{
    /// <summary>
    /// B238/B244 pictures: with <c>-lr2LookShots</c> the QA bot (<c>-lr2QaBot -lr2Look</c>) only takes these instead of its checks.
    /// Every view twice from the same spot, without and with the look of <see cref="LR2LookDirector"/>, and after that the flag
    /// zone idle and being captured. PNGs go to &lt;-lr2OutDir&gt;/lookshots.
    /// </summary>
    public static class LR2LookShots
    {
        public static bool Requested => LR2.Core.LR2RunFlags.HasFlag("-lr2LookShots");

        public static IEnumerator Run(SoldierController player, string outDir, string scene)
        {
            string dir = Path.Combine(outDir, "lookshots");
            Directory.CreateDirectory(dir);
            if (LR2.Core.LR2RunFlags.HasFlag("-lr2SheetLight"))      // B424
            {
                yield return LR2SheetCheck.Light(player, dir, scene);
                yield break;
            }
            var camGo = new GameObject("LookShotCam");
            var cam = camGo.AddComponent<Camera>();
            camGo.AddComponent<HDAdditionalCameraData>();
            var rt = new RenderTexture(1280, 720, 24, RenderTextureFormat.ARGB32);
            rt.Create();
            cam.targetTexture = rt;
            cam.fieldOfView = 70f;
            cam.nearClipPlane = 0.05f;
            cam.farClipPlane = 4000f;
            if (LR2.Core.LR2RunFlags.HasFlag("-lr2LookViews"))
            {
                yield return ListShots(player, cam, rt, dir);
                cam.targetTexture = null;
                Object.Destroy(camGo);
                rt.Release();
                Object.Destroy(rt);
                yield break;
            }
            if (LR2BreakShots.Requested)
            {
                yield return LR2BreakShots.Run(player, cam, rt, dir, scene);
                cam.targetTexture = null;
                Object.Destroy(camGo);
                rt.Release();
                Object.Destroy(rt);
                yield break;
            }
            if (LR2.Core.LR2RunFlags.HasFlag("-lr2HoleShots"))
            {
                yield return HoleShots(player, cam, rt, dir, scene);
                cam.targetTexture = null;
                Object.Destroy(camGo);
                rt.Release();
                Object.Destroy(rt);
                yield break;
            }

            if (LR2.Core.LR2RunFlags.HasFlag("-lr2RainShots"))
            {
                yield return RainShots(player, cam, rt, dir, scene);
                cam.targetTexture = null;
                Object.Destroy(camGo);
                rt.Release();
                Object.Destroy(rt);
                yield break;
            }

            if (LR2.Core.LR2RunFlags.HasFlag("-lr2WallShots"))
            {
                yield return WallShots(player, cam, rt, dir, scene);
                cam.targetTexture = null;
                Object.Destroy(camGo);
                rt.Release();
                Object.Destroy(rt);
                yield break;
            }

            var spots = new List<Vector3> { player.transform.position };
            foreach (var a in FlagAnchor.All)
            {
                if (a == null || spots.Count >= 3) continue;
                if (Vector3.Distance(a.transform.position, spots[spots.Count - 1]) > 8f) spots.Add(a.transform.position);
            }
            for (int s = 0; s < spots.Count; s++)
            {
                Vector3 eye = spots[s] + Vector3.up * 1.65f;
                camGo.transform.SetPositionAndRotation(eye, Quaternion.Euler(2f, MostOpenYaw(eye), 0f));
                for (int on = 0; on <= 1; on++)
                {
                    LR2LookDirector.ShotStrength = on;
                    yield return new WaitForSecondsRealtime(3.2f);   // the look blends in 1.4 s and the exposure follows
                    yield return Save(rt, Path.Combine(dir, $"{scene}_{s}_{(on == 1 ? "new" : "old")}.png"));
                }
            }
            LR2LookDirector.ShotStrength = -1f;

            var zone = FlagZoneController.Instance;
            if (zone == null) zone = new GameObject("[LR2 FlagZone]").AddComponent<FlagZoneController>();
            yield return new WaitForSecondsRealtime(1.5f);
            Vector3 flag = zone.ActiveFlagPosition;
            float yaw = MostOpenYaw(flag + Vector3.up * 1.65f);
            Vector3 side = Quaternion.Euler(0f, yaw, 0f) * Vector3.forward;
            float back = zone.ActiveRadius * 0.95f;
            if (Physics.Raycast(flag + Vector3.up * 2.4f, side, out var wall, back + 0.5f, LR2.Core.LR2Layers.EnvironmentMask, QueryTriggerInteraction.Ignore))
                back = Mathf.Max(2f, wall.distance - 0.5f);
            camGo.transform.position = flag + side * back + Vector3.up * 2.4f;
            camGo.transform.rotation = Quaternion.LookRotation(flag + Vector3.up * 1.2f - camGo.transform.position);
            yield return new WaitForSecondsRealtime(2f);
            yield return Save(rt, Path.Combine(dir, $"{scene}_flag_idle.png"));
            // the tower from near, in every state
            float near = Mathf.Min(back, 5.2f);
            camGo.transform.position = flag + side * near + Vector3.up * 1.65f;
            camGo.transform.rotation = Quaternion.LookRotation(flag + Vector3.up * 2.5f - camGo.transform.position);
            var states = new (string name, FlagZoneController.ZoneState state, float prog, float wait)[]
            {
                ("idle", FlagZoneController.ZoneState.Idle, 0f, 1.5f), ("own40", FlagZoneController.ZoneState.Capturing, 0.42f, 0.9f),
                ("own80", FlagZoneController.ZoneState.Capturing, 0.82f, 0.9f), ("enemy60", FlagZoneController.ZoneState.Losing, -0.6f, 0.9f),
                ("contestA", FlagZoneController.ZoneState.Contested, 0.5f, 0.95f), ("contestB", FlagZoneController.ZoneState.Contested, 0.5f, 0.35f),
            };
            FlagZoneController.ShowForced = true;
            foreach (var st in states)
            {
                FlagZoneController.ForcedState = st.state;
                FlagZoneController.ForcedProgress = st.prog;
                yield return new WaitForSecondsRealtime(st.wait);
                yield return Save(rt, Path.Combine(dir, $"{scene}_tower_{st.name}.png"));
            }
            FlagZoneController.ShowForced = false;
            // a real capture: the player stands at it, it flashes and sinks, the next one rises
            player.Teleport(flag + Quaternion.Euler(0f, 70f, 0f) * side * 1.6f, yaw);
            float giveUp = Time.realtimeSinceStartup + 9f;
            while (Time.realtimeSinceStartup < giveUp && (zone.ActiveFlagPosition - flag).sqrMagnitude < 1f) yield return null;
            Debug.Log($"[LR2] LOOKSHOTS {scene} tower moved: {(zone.ActiveFlagPosition - flag).sqrMagnitude > 1f}, now {zone.ActiveSectorName}");
            yield return Save(rt, Path.Combine(dir, $"{scene}_tower_taken0.png"));
            yield return new WaitForSecondsRealtime(0.75f);
            yield return Save(rt, Path.Combine(dir, $"{scene}_tower_taken1.png"));
            // the next move, seen from the new place
            flag = zone.ActiveFlagPosition;
            yaw = MostOpenYaw(flag + Vector3.up * 1.65f);
            side = Quaternion.Euler(0f, yaw, 0f) * Vector3.forward;
            back = 6f;
            if (Physics.Raycast(flag + Vector3.up * 1.65f, side, out wall, back + 0.5f, LR2.Core.LR2Layers.EnvironmentMask, QueryTriggerInteraction.Ignore))
                back = Mathf.Max(2f, wall.distance - 0.5f);
            camGo.transform.position = flag + side * back + Vector3.up * 1.65f;
            camGo.transform.rotation = Quaternion.LookRotation(flag + Vector3.up * 2.1f - camGo.transform.position);
            for (int i = 0; i < 4; i++)
            {
                yield return Save(rt, Path.Combine(dir, $"{scene}_tower_rise{i}.png"));
                yield return new WaitForSecondsRealtime(0.22f);
            }
            // from the far side of the zone, at eye height
            yield return new WaitForSecondsRealtime(1.2f);
            camGo.transform.position = flag + side * Mathf.Min(16f, MostOpen(flag + Vector3.up * 1.65f, side) - 0.6f) + Vector3.up * 1.65f;
            camGo.transform.rotation = Quaternion.LookRotation(flag + Vector3.up * 1.9f - camGo.transform.position);
            yield return new WaitForSecondsRealtime(1f);
            yield return Save(rt, Path.Combine(dir, $"{scene}_tower_far.png"));
            cam.targetTexture = null;
            Object.Destroy(camGo);
            rt.Release();
            Object.Destroy(rt);
        }

        /// <summary>B254 (<c>-lr2HoleShots</c>): bullet damage on every kind of surface, from the front, flat along the wall and from
        /// further away, then a wall that is hit many times and the moment of the hit. A surface the map does not have is shown on
        /// another wall.</summary>
        private static IEnumerator HoleShots(SoldierController player, Camera cam, RenderTexture rt, string dir, string scene)
        {
            cam.fieldOfView = 52f;
            LR2LookDirector.ShotStrength = 1f;
            var found = new Dictionary<LR2.Combat.SurfaceType, List<RaycastHit>>();
            var any = new List<RaycastHit>();
            var eyes = new List<Vector3> { player.transform.position };
            foreach (var a in FlagAnchor.All) if (a != null && eyes.Count < 8) eyes.Add(a.transform.position);
            foreach (var e in eyes)
                for (int i = 0; i < 72; i++)
                    foreach (float h in new[] { 1.45f, 1.05f, 0.6f })
                    {
                        Vector3 d = Quaternion.Euler(0f, i * 5f, 0f) * Vector3.forward;
                        if (!Physics.Raycast(e + Vector3.up * h, d, out var hit, 45f, LR2.Core.LR2Layers.EnvironmentMask, QueryTriggerInteraction.Ignore)) continue;
                        if (Mathf.Abs(hit.normal.y) > 0.1f || Vector3.Dot(hit.normal, -d) < 0.5f || !Flat(hit, 0.28f) || MostOpen(hit.point + hit.normal * 0.05f, hit.normal) < 4.5f) continue;
                        var type = LR2.Combat.SurfaceDetector.Detect(hit.collider);
                        if (!found.TryGetValue(type, out var list)) found[type] = list = new List<RaycastHit>();
                        bool near = false;
                        foreach (var o in any) near |= (o.point - hit.point).sqrMagnitude < 4f;
                        if (near) continue;
                        list.Add(hit);
                        any.Add(hit);
                    }
            Debug.Log($"[LR2] LOOKSHOTS {scene} walls for holes: {any.Count}");
            if (any.Count == 0) yield break;
            int spare = 0;
            var types = new[] { LR2.Combat.SurfaceType.Concrete, LR2.Combat.SurfaceType.Metal, LR2.Combat.SurfaceType.Wood, LR2.Combat.SurfaceType.Plastic, LR2.Combat.SurfaceType.Glass, LR2.Combat.SurfaceType.Dirt };
            foreach (var type in types)
            {
                bool own = found.TryGetValue(type, out var walls) && walls.Count > 0;
                var at = own ? walls[0] : any[(spare++ * 3 + 1) % any.Count];
                Vector3 p = at.point, n = at.normal, side = Vector3.Cross(Vector3.up, n).normalized;
                if (type == LR2.Combat.SurfaceType.Dirt)
                {
                    foreach (var e in eyes)
                        for (int i = 0; i < 40 && Vector3.Dot(n, Vector3.up) < 0.9f; i++)
                        {
                            Vector3 q = e + Quaternion.Euler(0f, i * 47f, 0f) * Vector3.forward * (2f + i * 0.4f) + Vector3.up * 2f;
                            if (Physics.Raycast(q, Vector3.down, out var g, 6f, LR2.Core.LR2Layers.EnvironmentMask, QueryTriggerInteraction.Ignore) && g.normal.y > 0.95f
                                && LR2.Combat.SurfaceDetector.Detect(g.collider) == LR2.Combat.SurfaceType.Dirt) { p = g.point; n = g.normal; side = Vector3.right; own = true; }
                        }
                }
                Vector3 up = Vector3.Cross(n, side).normalized;
                Vector3[] spots = { p, p + side * 0.21f + up * 0.10f, p - side * 0.19f - up * 0.13f };
                foreach (var s in spots)
                    if (Physics.Raycast(s + n * 0.3f, -n, out var w, 0.6f, LR2.Core.LR2Layers.EnvironmentMask, QueryTriggerInteraction.Ignore))
                        LR2.FX.ImpactSystem.SpawnBulletImpact(w.point, w.normal, -n, type, false, w.transform);
                yield return new WaitForSecondsRealtime(2.6f);
                string name = $"{scene}_hole_{type}{(own ? "" : "_otherwall")}";
                yield return View(cam, rt, p + n * 0.95f + side * 0.15f + up * 0.06f, p, Path.Combine(dir, name + "_near.png"));
                yield return View(cam, rt, p + n * 0.42f + side * 0.85f + up * 0.10f, p, Path.Combine(dir, name + "_flat.png"));
                yield return View(cam, rt, p + n * 3.4f - side * 0.8f + up * 0.2f, p, Path.Combine(dir, name + "_3m.png"));
            }
            // a burst into one place, then a long one, then walking fire along the wall
            if (!found.TryGetValue(LR2.Combat.SurfaceType.Concrete, out var concrete) || concrete.Count == 0) concrete = any;
            var target = concrete[concrete.Count - 1];
            Vector3 tp = target.point, tn = target.normal, ts = Vector3.Cross(Vector3.up, tn).normalized;
            var prefs = Random.state;
            Random.InitState(254);
            foreach (int shots in new[] { 5, 25 })
            {
                for (int i = 0; i < shots; i++)
                {
                    Vector2 r = Random.insideUnitCircle * (shots == 5 ? 0.07f : 0.30f);
                    if (Physics.Raycast(tp + ts * r.x + Vector3.up * r.y + tn * 0.3f, -tn, out var w, 0.6f, LR2.Core.LR2Layers.EnvironmentMask, QueryTriggerInteraction.Ignore))
                        LR2.FX.ImpactSystem.SpawnBulletImpact(w.point, w.normal, -tn, LR2.Combat.SurfaceType.Concrete, false, w.transform);
                    yield return new WaitForSecondsRealtime(0.07f);
                }
                yield return new WaitForSecondsRealtime(2.4f);
                yield return View(cam, rt, tp + tn * 1.5f + ts * 0.3f, tp, Path.Combine(dir, $"{scene}_hole_burst{shots}_near.png"));
                yield return View(cam, rt, tp + tn * 0.6f - ts * 1.1f, tp, Path.Combine(dir, $"{scene}_hole_burst{shots}_flat.png"));
                yield return View(cam, rt, tp + tn * 4.2f + ts * 0.8f, tp, Path.Combine(dir, $"{scene}_hole_burst{shots}_4m.png"));
            }
            Random.state = prefs;
            // the moment of the hit
            foreach (var type in new[] { LR2.Combat.SurfaceType.Concrete, LR2.Combat.SurfaceType.Metal, LR2.Combat.SurfaceType.Wood, LR2.Combat.SurfaceType.Dirt })
            {
                cam.transform.position = tp + tn * 1.9f + ts * 1.1f + Vector3.up * 0.2f;
                cam.transform.rotation = Quaternion.LookRotation(tp + Vector3.up * 0.1f - cam.transform.position);
                yield return new WaitForSecondsRealtime(1.6f);
                LR2.FX.ImpactSystem.SpawnBulletImpact(tp, tn, -tn, type, false, target.transform, false);
                yield return new WaitForSeconds(0.05f);
                yield return Save(rt, Path.Combine(dir, $"{scene}_hit_{type}_a.png"));
                yield return new WaitForSeconds(0.10f);
                yield return Save(rt, Path.Combine(dir, $"{scene}_hit_{type}_b.png"));
            }
            LR2LookDirector.ShotStrength = -1f;
        }

        /// <summary>B236 (<c>-lr2RainShots</c>): full rain from an open place in four directions and from a room. The rain follows the
        /// player's own camera, so the player stands there too.</summary>
        private static IEnumerator RainShots(SoldierController player, Camera cam, RenderTexture rt, string dir, string scene)
        {
            var ws = WeatherSystem.Instance;
            if (ws == null) { Debug.Log($"[LR2] LOOKSHOTS {scene}: no weather on this map"); yield break; }
            LR2LookDirector.ShotStrength = 1f;
            var places = new List<Vector3> { player.transform.position };
            foreach (var sp in Object.FindObjectsByType<SpawnPoint>(FindObjectsInactive.Exclude)) places.Add(sp.transform.position);
            foreach (var cp in Object.FindObjectsByType<LR2.AI.CoverPoint>(FindObjectsInactive.Exclude)) places.Add(cp.transform.position);
            Vector3 open = places[0], room = Vector3.zero;
            float most = -1f, roomView = -1f;
            foreach (var p in places)
            {
                Vector3 eye = p + Vector3.up * 1.65f;
                bool inside = LR2.Audio.LR2Audio.IsIndoors(eye);
                float sum = 0f;
                for (int k = 0; k < 4; k++) sum += Mathf.Min(25f, MostOpen(eye, Quaternion.Euler(0f, k * 90f, 0f) * Vector3.forward));
                if (!inside && sum > most) { most = sum; open = p; }
                if (inside && sum > roomView) { roomView = sum; room = p; }
            }
            ws.TriggerThunderRain(1f, 60f);
            for (int k = 0; k < (roomView > 0f ? 5 : 4); k++)
            {
                Vector3 at = k < 4 ? open : room;
                float yaw = k < 4 ? k * 90f : MostOpenYaw(room + Vector3.up * 1.65f);
                player.Teleport(at + Vector3.up * 0.05f, yaw);
                cam.transform.SetPositionAndRotation(at + Vector3.up * 1.65f + Quaternion.Euler(0f, yaw, 0f) * Vector3.forward * 0.8f, Quaternion.Euler(0f, yaw, 0f));
                yield return new WaitForSecondsRealtime(3.5f);
                int leaks = ws.CountRainLeaks(out int drops);
                Debug.Log($"[LR2] LOOKSHOTS {scene} rain {(k < 4 ? "open, yaw " + yaw : "from a room")}: {ws.rain.particleCount} drops, {leaks} of {drops} went through something");
                yield return Save(rt, Path.Combine(dir, $"{scene}_rain_{(k < 4 ? k.ToString() : "room")}.png"));
            }
            LR2LookDirector.ShotStrength = -1f;
        }

        /// <summary>B255 (<c>-lr2WallShots</c>): the walls themselves at eye height: the largest damage from 4.5 m, spread over the map,
        /// and the outer walls from further inside.</summary>
        private static IEnumerator WallShots(SoldierController player, Camera cam, RenderTexture rt, string dir, string scene)
        {
            cam.fieldOfView = 68f;
            LR2LookDirector.ShotStrength = 1f;
            int mask = LR2.Core.LR2Layers.EnvironmentMask;
            // -lr2ViewsAt "x,y,z,tx,ty,tz;...": only these views, to stand in the same spot before and after a change
            string[] args = System.Environment.GetCommandLineArgs();
            int said = System.Array.IndexOf(args, "-lr2ViewsAt");
            if (said >= 0 && said + 1 < args.Length)
            {
                // walls, marks and things are still being made over the first seconds: two runs would differ by what was done
                yield return new WaitForSecondsRealtime(25f);
                int n = 0;
                foreach (var one in args[said + 1].Split(';'))
                {
                    var v = System.Array.ConvertAll(one.Split(','), t => float.Parse(t, System.Globalization.CultureInfo.InvariantCulture));
                    yield return View(cam, rt, new Vector3(v[0], v[1], v[2]), new Vector3(v[3], v[4], v[5]), Path.Combine(dir, $"{scene}_at_{n++}.png"));
                }
                LR2LookDirector.ShotStrength = -1f;
                yield break;
            }
            string Said(Vector3 a, Vector3 b) => System.FormattableString.Invariant($"{a.x:F2},{a.y:F2},{a.z:F2},{b.x:F2},{b.y:F2},{b.z:F2}");
            var views = new List<(Vector3 from, Vector3 to, float weight)>();
            bool Stand(Vector3 p, out Vector3 eye)
            {
                eye = p;
                if (!Physics.Raycast(p, Vector3.down, out var g, 8f, mask, QueryTriggerInteraction.Ignore) || g.normal.y < 0.7f) return false;
                eye = g.point + Vector3.up * 1.65f;
                return !Physics.CheckSphere(eye, 0.4f, mask, QueryTriggerInteraction.Ignore);
            }
            foreach (var d in Object.FindObjectsByType<DecalProjector>(FindObjectsInactive.Exclude))
            {
                if (d.name != "WallDamage" || d.size.x < 1.5f) continue;
                Vector3 n = -d.transform.forward, side = Vector3.Cross(Vector3.up, n), at = d.transform.position + n * 0.06f;
                foreach (float o in new[] { 1.9f, -1.9f })
                {
                    Vector3 p = at + n * 4.3f + side * o;
                    p.y = at.y + 0.3f;
                    if (Physics.Linecast(at, p, mask, QueryTriggerInteraction.Ignore) || !Stand(p, out var eye) || Physics.Linecast(at, eye, mask, QueryTriggerInteraction.Ignore)) continue;
                    views.Add((eye, new Vector3(at.x, Mathf.Lerp(at.y, eye.y - 0.75f, 0.6f), at.z), 1f));
                    break;
                }
            }
            int near = views.Count;
            foreach (var f in Object.FindObjectsByType<MeshFilter>(FindObjectsInactive.Exclude))
            {
                if (f.sharedMesh == null || f.transform.parent == null || f.transform.parent.name != "Boundary" || !f.name.Contains("Wall")) continue;   // the mesh name is lost in static batches
                var b = f.GetComponent<Renderer>().bounds;
                Vector3 c = b.center, inward = b.size.x > b.size.z ? Vector3.forward * -Mathf.Sign(c.z) : Vector3.right * -Mathf.Sign(c.x), run = Vector3.Cross(Vector3.up, inward);
                foreach (float o in new[] { 8f, -12f, 0f, 16f })
                {
                    Vector3 p = c + inward * 8.5f + run * o;
                    p.y = c.y + 1f;
                    Vector3 at = c + run * (o * 0.35f);
                    if (!Stand(p, out var eye) || Physics.Raycast(eye, (at - eye).normalized, 6.5f, mask, QueryTriggerInteraction.Ignore)) continue;
                    views.Add((eye, at - Vector3.up * 0.5f, 0f));
                    break;
                }
            }
            Debug.Log($"[LR2] LOOKSHOTS {scene} walls: {near} damages and {views.Count - near} outer walls in view");
            var took = new List<Vector3>();
            for (int i = 0; i < 9 && near > 0; i++)                                // the next one is the furthest from all before
            {
                int best = 0;
                float far = -1f;
                for (int k = 0; k < near; k++)
                {
                    float d = took.Count == 0 ? 100f - (views[k].to - player.transform.position).magnitude : 1e9f;
                    foreach (var t in took) d = Mathf.Min(d, (views[k].to - t).magnitude);
                    if (d > far) { far = d; best = k; }
                }
                took.Add(views[best].to);
                Debug.Log($"[LR2] LOOKSHOTS wall_{i} at {Said(views[best].from, views[best].to)}");
                yield return View(cam, rt, views[best].from, views[best].to, Path.Combine(dir, $"{scene}_wall_{i}.png"));
            }
            for (int k = near; k < views.Count && k < near + (System.Array.IndexOf(System.Environment.GetCommandLineArgs(), "-lr2AllOuter") >= 0 ? 99 : 5); k++)
                {
                Debug.Log($"[LR2] LOOKSHOTS outer_{k - near} at {Said(views[k].from, views[k].to)}");
                yield return View(cam, rt, views[k].from, views[k].to, Path.Combine(dir, $"{scene}_outer_{k - near}.png"));
            }
            LR2LookDirector.ShotStrength = -1f;
        }

        /// <summary><c>-lr2LookViews "name:x,y,z,yaw,pitch;..."</c>: clean pictures (no gun, no HUD) from given standing places
        /// (x, y, z of the feet; pitch is positive downwards), so that two builds compare.</summary>
        private static IEnumerator ListShots(SoldierController player, Camera cam, RenderTexture rt, string dir)
        {
            var inv = System.Globalization.CultureInfo.InvariantCulture;
            cam.fieldOfView = 68f;
            LR2LookDirector.ShotStrength = 1f;
            // the dressing of the map is made over many frames, and its surfaces are painted for a few seconds more
            float giveUp = Time.realtimeSinceStartup + 120f;
            while (LR2Places.Enabled && !LR2Places.Made && Time.realtimeSinceStartup < giveUp) yield return null;
            yield return new WaitForSecondsRealtime(8f);
            foreach (var one in LR2.Core.LR2RunFlags.Text("-lr2LookViews", "").Split(new[] { ';' }, System.StringSplitOptions.RemoveEmptyEntries))
            {
                var parts = one.Split(':');
                var n = System.Array.ConvertAll(parts[1].Split(','), v => float.Parse(v, inv));
                // the player stands there too (trees and small things follow the player), the camera just ahead of its arms
                player.Teleport(new Vector3(n[0], n[1] + 0.05f, n[2]), n[3]);
                Vector3 eye = new Vector3(n[0], n[1] + 1.65f, n[2]) + Quaternion.Euler(0f, n[3], 0f) * Vector3.forward * 0.8f;
                yield return new WaitForSecondsRealtime(1.5f);
                yield return View(cam, rt, eye, eye + Quaternion.Euler(n[4], n[3], 0f) * Vector3.forward, Path.Combine(dir, parts[0] + ".png"));
            }
            LR2LookDirector.ShotStrength = -1f;
        }

        private static bool Flat(RaycastHit hit, float r)
        {
            Vector3 side = Vector3.Cross(Vector3.up, hit.normal).normalized;
            foreach (var o in new[] { side * r, -side * r, Vector3.up * r, Vector3.down * r })
                if (!Physics.Raycast(hit.point + o + hit.normal * 0.3f, -hit.normal, out var w, 0.5f, LR2.Core.LR2Layers.EnvironmentMask, QueryTriggerInteraction.Ignore)
                    || Vector3.Dot(w.normal, hit.normal) < 0.98f || Mathf.Abs(w.distance - 0.3f) > 0.03f) return false;
            return true;
        }

        private static IEnumerator View(Camera cam, RenderTexture rt, Vector3 from, Vector3 to, string path)
        {
            cam.transform.position = from;
            cam.transform.rotation = Quaternion.LookRotation(to - from);
            // where each view stands, so another run or a fixed view of the QA bot can stand there again
            var e = cam.transform.eulerAngles;
            Debug.Log($"[LR2] LOOKSHOTS view {Path.GetFileNameWithoutExtension(path)} eye {from.ToString("F2")} yaw {e.y:F1} pitch {Mathf.DeltaAngle(0f, e.x):F1}");
            yield return new WaitForSecondsRealtime(1.3f);               // exposure and anti-aliasing settle
            yield return Save(rt, path);
        }

        private static float MostOpen(Vector3 eye, Vector3 d)
        {
            return Physics.Raycast(eye, d, out var hit, 60f, LR2.Core.LR2Layers.EnvironmentMask, QueryTriggerInteraction.Ignore) ? hit.distance : 45f;
        }

        private static float MostOpenYaw(Vector3 eye)
        {
            float best = -1f, yaw = 0f;
            for (int i = 0; i < 24; i++)
            {
                Vector3 d = Quaternion.Euler(0f, i * 15f, 0f) * Vector3.forward;
                float free = Physics.Raycast(eye, d, out var hit, 60f, LR2.Core.LR2Layers.EnvironmentMask, QueryTriggerInteraction.Ignore) ? hit.distance : 45f;
                if (free > best) { best = free; yaw = i * 15f; }
            }
            return yaw;
        }

        internal static IEnumerator Save(RenderTexture rt, string path)
        {
            yield return new WaitForEndOfFrame();
            var prev = RenderTexture.active;
            RenderTexture.active = rt;
            var tex = new Texture2D(rt.width, rt.height, TextureFormat.RGB24, false);
            tex.ReadPixels(new Rect(0, 0, rt.width, rt.height), 0, 0);
            tex.Apply();
            RenderTexture.active = prev;
            File.WriteAllBytes(path, tex.EncodeToPNG());
            Object.Destroy(tex);
        }
    }
}
