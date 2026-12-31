using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using LR2.Characters;
using LR2.Combat;
using UnityEngine;

namespace LR2.World
{
    /// <summary>
    /// B439/B440 pictures: with <c>-lr2QaBot -lr2Look -lr2LookShots -lr2BreakShots</c> the QA bot shoots one object of every kind,
    /// sets off a blast at a second one, and then the great tank. The camera stands beside it. "breakshots.csv" holds the median and
    /// the longest frame of each step.
    /// </summary>
    public static class LR2BreakShots
    {
        public static bool Requested => LR2.Core.LR2RunFlags.HasFlag("-lr2BreakShots");

        public static IEnumerator Run(SoldierController player, Camera cam, RenderTexture rt, string dir, string scene)
        {
            // cards of fire and smoke turn to the eyes of the player: this camera is the eyes now, and the only one that draws
            var eyes = Camera.main;
            if (eyes != null && eyes != cam) { eyes.enabled = false; eyes.tag = "Untagged"; }
            cam.tag = "MainCamera";
            var csv = new List<string> { "step,frames,median_ms,longest_ms" };
            var by = player.GetComponent<Combatant>();
            var kinds = new Dictionary<string, List<DestructibleProp>>();
            foreach (var p in Object.FindObjectsByType<DestructibleProp>())
            {
                var k = LR2PropParts.Classify(p);
                if (k == LR2PropParts.PropKind.None || !p.isActiveAndEnabled) continue;
                // "-lr2BreakOnly locker,extinguisher": only objects with these words in their names, each word a kind of its own
                string key = k.ToString(), only = LR2.Core.LR2RunFlags.Text("-lr2BreakOnly", "");
                if (only.Length > 0) { key = null; foreach (var w in only.Split(',')) if (p.name.IndexOf(w, System.StringComparison.OrdinalIgnoreCase) >= 0) key = w; if (key == null) continue; }
                if (!kinds.TryGetValue(key, out var l)) kinds[key] = l = new List<DestructibleProp>();
                l.Add(p);
            }
            if (LR2.Core.LR2RunFlags.HasFlag("-lr2BreakTankOnly")) kinds.Clear();
            foreach (var kv in kinds)
            {
                int done = 0;
                foreach (var p in kv.Value)
                {
                    if (done >= 2) break;
                    if (p == null) continue;
                    var rs = p.GetComponentsInChildren<Renderer>();
                    if (rs.Length == 0) continue;
                    var b = rs[0].bounds; foreach (var r in rs) b.Encapsulate(r.bounds);
                    float back = 1.5f + b.extents.magnitude * 1.3f;
                    if (!Side(p, b, back, out var from)) continue;
                    done++;
                    cam.transform.position = from;
                    cam.transform.rotation = Quaternion.LookRotation(b.center - from);
                    string n = $"{scene}_{kv.Key}_{done}";
                    yield return new WaitForSecondsRealtime(1.2f);
                    yield return LR2LookShots.Save(rt, Path.Combine(dir, n + "_0.png"));
                    if (done == 2) { Hurt(p.gameObject, by, b.center - Vector3.up * b.extents.y * 0.6f, b.center - from, 110f, DamageType.Explosion); yield return Times(csv, n + "_blast", 0.35f); }
                    else
                    {
                        for (int i = 0; i < 3 && p != null; i++) { Round(p, by, from, b, i); yield return Times(csv, n + "_hit" + i, 0.12f); }
                        yield return LR2LookShots.Save(rt, Path.Combine(dir, n + "_1.png"));
                        for (int i = 3; i < 12 && p != null; i++) { Round(p, by, from, b, i); yield return Times(csv, n + "_hit" + i, 0.1f); }
                    }
                    yield return LR2LookShots.Save(rt, Path.Combine(dir, n + "_2.png"));
                    yield return new WaitForSecondsRealtime(2.2f);
                    yield return LR2LookShots.Save(rt, Path.Combine(dir, n + "_3.png"));
                }
                Debug.Log($"[LR2 BreakShots] {kv.Key}: {kv.Value.Count} in the map, {done} shown");
            }

            var tank = LR2GreatTank.Active;
            Debug.Log($"[LR2 BreakShots] great tank: {(tank == null ? "none" : tank.name + " at " + tank.transform.position)}");
            if (tank != null && LR2.Core.LR2RunFlags.Text("-lr2BreakOnly", "").Length == 0)
            {
                Vector3 c = tank.transform.position + Vector3.up * 3f, best = c + new Vector3(0f, 6f, -45f);
                float far = 0f;
                for (int a = 0; a < 24; a++)
                {
                    Vector3 d = Quaternion.Euler(0f, a * 15f, 0f) * Vector3.forward;
                    float reach = 48f;
                    if (Physics.SphereCast(c + Vector3.up * 5f + d * 5f, 0.4f, d, out var hit, 43f, LR2.Core.LR2Layers.EnvironmentMask, QueryTriggerInteraction.Ignore)) reach = 4f + hit.distance;
                    if (reach > far) { far = reach; best = c + d * reach + Vector3.up * 5f; }
                }
                cam.transform.position = best;
                cam.transform.rotation = Quaternion.LookRotation(c + Vector3.up * 7f - best);
                yield return new WaitForSecondsRealtime(1.5f);
                yield return LR2LookShots.Save(rt, Path.Combine(dir, scene + "_tank_00.png"));
                Hurt(tank.gameObject, by, c, best - c, 2000f, DamageType.Explosion);
                yield return Times(csv, "tank_burning", 2.5f);
                yield return LR2LookShots.Save(rt, Path.Combine(dir, scene + "_tank_01_burning.png"));
                // how many frames of the fire come out black (a number that is none in one pixel makes the whole picture black)
                int black = 0, seen = 0;
                var small = new Texture2D(1, 1, TextureFormat.RGB24, false);
                for (float t1 = Time.time; Time.time - t1 < 2.5f; seen++)
                {
                    yield return new WaitForEndOfFrame();
                    var was = RenderTexture.active; RenderTexture.active = rt; int sum = 0;
                    for (int q = 0; q < 6; q++) { small.ReadPixels(new Rect(rt.width * (q + 1) / 7, rt.height * (q % 2 + 1) / 3, 1, 1), 0, 0); var c1 = small.GetPixel(0, 0); sum += (int)((c1.r + c1.g + c1.b) * 255f); }
                    RenderTexture.active = was;
                    if (sum == 0) black++;
                }
                Debug.Log($"[LR2 BreakShots] great tank burning: {black} of {seen} frames black");
                float t0 = Time.time;
                while (tank != null && tank.CurrentPhase != LR2GreatTank.Phase.Exploded && Time.time - t0 < 15f) yield return null;
                t0 = Time.time; int s = 2;
                foreach (float at in new[] { 0.05f, 0.15f, 0.3f, 0.5f, 0.8f, 1.3f, 2f, 4f, 8f, 16f, 30f })
                {
                    string txt = at.ToString("00.00", CultureInfo.InvariantCulture);
                    float left = at - (Time.time - t0);
                    if (left > 0f) yield return Times(csv, "tank_to_" + txt, left);
                    yield return LR2LookShots.Save(rt, Path.Combine(dir, $"{scene}_tank_{s++:00}_{txt}.png"));
                }
            }
            File.WriteAllLines(Path.Combine(dir, scene + "_breakshots.csv"), csv);
        }

        private static bool Side(DestructibleProp p, Bounds b, float back, out Vector3 from)
        {
            for (int a = 0; a < 16; a++)
            {
                from = b.center + Quaternion.Euler(0f, a * 22.5f + 11f, 0f) * Vector3.forward * back + Vector3.up * 0.7f;
                if (Physics.CheckSphere(from, 0.3f, LR2.Core.LR2Layers.EnvironmentMask, QueryTriggerInteraction.Ignore)) continue;
                if (Physics.Raycast(from, b.center - from, out var hit, back + 1f, ~0, QueryTriggerInteraction.Ignore) && hit.collider.GetComponentInParent<DestructibleProp>() == p) return true;
            }
            from = default; return false;
        }

        // the rounds walk over the object
        private static void Round(DestructibleProp p, Combatant by, Vector3 from, Bounds b, int i)
        {
            Vector3 side = Vector3.Cross(Vector3.up, (b.center - from).normalized);
            float w = Mathf.Min(b.extents.x + b.extents.z, 1.2f) * 0.5f;
            Vector3 at = b.center + side * (((i * 5) % 7) / 3f - 1f) * w + Vector3.up * (((i * 3) % 5) / 2f - 1f) * b.extents.y * 0.75f;
            if (Physics.Raycast(from, at - from, out var hit, 20f, ~0, QueryTriggerInteraction.Ignore) && hit.collider.GetComponentInParent<DestructibleProp>() == p) at = hit.point;
            Hurt(p.gameObject, by, at, at - from, 34f, DamageType.Bullet);
        }

        private static void Hurt(GameObject go, Combatant by, Vector3 at, Vector3 dir, float amount, DamageType type)
        {
            var d = go.GetComponentInParent<IDamageable>() ?? go.GetComponentInChildren<IDamageable>();
            if (d == null) { Debug.LogError("[LR2 BreakShots] cannot be hurt: " + go.name); return; }
            var info = new DamageInfo { amount = amount, type = type, attacker = by, weaponName = "MK18", point = at, direction = dir.normalized, normal = -dir.normalized, distance = dir.magnitude, force = 4f };
            d.ApplyDamage(ref info);
        }

        private static IEnumerator Times(List<string> csv, string name, float seconds)
        {
            var ms = new List<float>(); float t0 = Time.realtimeSinceStartup;
            do { yield return null; ms.Add(Time.unscaledDeltaTime * 1000f); } while (Time.realtimeSinceStartup - t0 < seconds);
            ms.Sort();
            csv.Add(string.Format(CultureInfo.InvariantCulture, "{0},{1},{2:0.0},{3:0.0}", name, ms.Count, ms[ms.Count / 2], ms[ms.Count - 1]));
        }
    }
}
