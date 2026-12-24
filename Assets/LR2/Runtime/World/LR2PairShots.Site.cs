using System.Collections;
using System.Linq;
using LR2.Core;
using LR2.FX;
using UnityEngine;

namespace LR2.World
{
    internal sealed partial class LR2PairShots
    {
        /// <summary>
        /// 12-23, <c>-lr2PairParts site</c> (with <c>-lr2BlastSite -lr2Look</c>): the burning rubble of this map, by day and in the dark, from 3, 8 and
        /// 20 m, then close by: the tall flame, a row of low ones, embers in the cracks, the parts of the missile, the smoke against the sky; a
        /// film of 16 pictures of the tall flame (one each 1/12 s); then a barrel; last, what one sees who stands in it. A map without a site gets one
        /// on the open ground ahead (flat, floorDrop 0). Logs triangles per level, fires and how long the site took to appear.
        /// <para>12-24: then the rain on the fires (<see cref="SiteRain"/>).</para>
        /// </summary>
        private IEnumerator SiteFilm(Vector3 outside, float outsideYaw)
        {
            Alone(null);
            At(outside, outsideYaw);
            var site = LR2BlastSite.All.FirstOrDefault(s => s != null);
            GameObject own = null;
            float asked = Time.realtimeSinceStartup;
            if (site == null)
            {
                Vector3 ahead = Quaternion.Euler(0f, outsideYaw, 0f) * Vector3.forward, at = outside + ahead * 11f;
                if (Physics.Raycast(at + Vector3.up * 3f, Vector3.down, out var floor, 8f, LR2Layers.EnvironmentMask, QueryTriggerInteraction.Ignore)) at = floor.point;
                own = new GameObject("Picture site");
                own.SetActive(false);
                own.transform.position = at;
                site = own.AddComponent<LR2BlastSite>();
                site.floorDrop = 0f;
                own.SetActive(true);
            }
            float give = Time.realtimeSinceStartup + 12f;
            while (!site.Ready && Time.realtimeSinceStartup < give) yield return null;
            var shape = site.Shape;
            Vector3 mid = site.transform.position;
            Debug.Log(System.FormattableString.Invariant($"[LR2] PAIR SHOTS site: ready {site.Ready} after {Time.realtimeSinceStartup - asked:0.00} s, {shape.Pieces.Count} pieces, {shape.Fires.Count} fires, at {mid}{(own != null ? ", made for the pictures" : "")}"));
            if (!site.Ready) yield break;

            // the ways are the lines of sight: from a way one looks between the heaps to the middle
            Vector3 way = (shape.Lanes[0].b - shape.Lanes[0].a).normalized;
            Vector3 best = way;
            float free = -1f;
            foreach (Vector3 d in new[] { way, -way, (shape.Lanes[1].b - shape.Lanes[1].a).normalized, -(shape.Lanes[1].b - shape.Lanes[1].a).normalized })
            {
                float f = Physics.Raycast(mid + Vector3.up * 2.2f, d, out var stop, 24f, LR2Layers.EnvironmentMask, QueryTriggerInteraction.Ignore) ? stop.distance : 24f;
                if (f > free) { free = f; best = d; }
            }
            var tall = shape.Fires.OrderByDescending(f => f.height).First();
            var row = shape.Fires.Where(f => f.kind == LR2BlastSiteShape.FireKind.Edge).OrderByDescending(f => f.width).First();
            var tail = shape.Pieces.FirstOrDefault(p => p.kind == LR2BlastKind.MissileTail);
            var weather = WeatherSystem.Instance;
            Vector3 Side(Vector3 p) { Vector3 o = -p; o.y = 0f; return o.sqrMagnitude > 0.01f ? o.normalized : best; }
            foreach (string when in new[] { "day", "dark" })
            {
                if (when == "dark")
                {
                    if (weather == null) break;
                    if (!LR2RunFlags.HasFlag("-lr2DarkAt")) WeatherSystem.s_darkAt = 0.5f;
                    weather.ForceWeatherNow(WeatherKind.Thunderstorm);
                    yield return Frames(540);
                    weather.StormFx?.Quiet(900f);
                }
                LR2FireKit.Hold = when == "day" ? Vector3.zero : null;      // not what the weather before this one has left
                foreach (float far in new[] { 20f, 8f, 3f })
                {
                    float d = Mathf.Min(shape.Reach * 0.55f + far, free - 0.6f);
                    Vector3 eye = mid + best * d + Vector3.up * 1.65f, look = mid + Vector3.up * (far > 10f ? 2.2f : 0.7f);
                    At(mid + best * d, Mathf.Atan2(-best.x, -best.z) * Mathf.Rad2Deg);
                    _drawer.pose = Toward(eye, look);
                    yield return Shot($"site_{when}_{Mathf.RoundToInt(far):00}m", far > 10f ? 2.5f : 1f);
                }
                Vector3 foot = mid + tall.position, from = Side(tall.position);
                _drawer.pose = Toward(foot + from * 2.6f + Vector3.up * 1.5f, foot + Vector3.up * (0.45f * tall.height));
                yield return Shot($"site_{when}_flame", 1f);
                if (LR2RunFlags.HasFlag("-lr2SiteProbe")) yield return Lit(site, when);
                if (when == "day") for (int i = 0; i < 16; i++) yield return Shot($"site_film_{i:00}", 1f / 60f);
                Vector3 edge = mid + row.position;
                _drawer.pose = Toward(edge + Side(row.position) * 1.3f + Vector3.up * 0.9f, edge + Vector3.up * 0.12f);
                yield return Shot($"site_{when}_low", 0.5f);
                _drawer.pose = Toward(foot + from * 1.35f + Vector3.up * 0.75f, foot + Vector3.up * 0.05f);
                yield return Shot($"site_{when}_embers", 0.5f);
                if (tail.size.sqrMagnitude > 0.01f)
                {
                    Vector3 t = mid + tail.position;
                    _drawer.pose = Toward(t + Side(tail.position) * 2.2f + Vector3.Cross(Vector3.up, Side(tail.position)) * 0.8f + Vector3.up * 0.9f, t);
                    yield return Shot($"site_{when}_missile", 0.5f);
                }
                _drawer.pose = Toward(mid + best * Mathf.Min(16f, free - 0.6f) + Vector3.up * 1.6f, foot + Vector3.up * 9f);
                yield return Shot($"site_{when}_smoke", 0.5f);
                // rounds through the smoke over the tallest fire: along their way, then from the side
                Vector3 smoke = foot + Vector3.up * (tall.height + 0.9f), gun = foot + from * 5f + Vector3.up * 1.5f, line = (smoke - gun).normalized;
                foreach (bool aside in new[] { false, true })
                {
                    _drawer.pose = aside ? Toward(foot + Vector3.Cross(Vector3.up, from) * 5f + Vector3.up * 1.7f, smoke) : Toward(gun - line * 0.35f + Vector3.up * 0.13f, smoke);
                    yield return Frames(150);
                    for (int i = 0; i < 5; i++)
                    {
                        LR2DustSim.Shot(gun, gun + line * 25f + Vector3.up * (0.5f * (i % 3 - 1)), false);
                        yield return Frames(5);
                    }
                    yield return HoleShot($"site_{when}_rounds{(aside ? "_side" : "")}", 0f);
                }
                var barrel = Object.FindObjectsByType<FireHazard>().OrderBy(f => (f.transform.position - mid).sqrMagnitude).FirstOrDefault();
                if (barrel != null)
                {
                    _drawer.pose = Beside(barrel.transform.position - Vector3.up * 0.4f, best, 2.6f, 5f);
                    yield return Shot($"site_{when}_barrel", 0.5f);
                }

                // the burnt one: his own view, looking along a way at the fire, then a little down at sleeves and gloves
                _drawer.pose = null;
                At(mid + best * (shape.Reach * 0.8f), Mathf.Atan2(-best.x, -best.z) * Mathf.Rad2Deg);
                LR2BurnFx.Forced = 1f;
                yield return Shot($"site_{when}_burn", 1.2f);
                yield return Shot($"site_{when}_burn_b", 0.4f);
                At(mid + best * (shape.Reach * 0.8f), Mathf.Atan2(-best.x, -best.z) * Mathf.Rad2Deg, 25f);
                yield return Shot($"site_{when}_burn_down", 0.6f);
                // he has just stepped out: no flames in the picture, sleeves still smoulder
                LR2BurnFx.ForcedOut = true;
                LR2BurnFx.Forced = 0.7f;
                yield return Shot($"site_{when}_burn_after", 0.9f);
                LR2BurnFx.ForcedOut = false;
                LR2BurnFx.Forced = -1f;
            }
            yield return SiteRain(site, mid + best * Mathf.Min(shape.Reach * 0.55f + 8f, free - 0.6f), mid, best);
            _drawer.pose = null;
            if (own != null) Object.Destroy(own);
            At(outside, outsideYaw);
        }

        /// <summary>What hard rain does to the fires: the site, a barrel and (if the map has one) a fire under a roof, the same views at 0, 4, 10, 25
        /// and 60 s of rain and 10, 30 and 60 s after it. The state of the fires is set for each moment (no waiting); the log has its numbers.</summary>
        private IEnumerator SiteRain(LR2BlastSite site, Vector3 from, Vector3 mid, Vector3 best)
        {
            var weather = WeatherSystem.Instance;
            if (weather == null || !LR2FireKit.Ready()) yield break;
            var barrels = Object.FindObjectsByType<FireHazard>().OrderBy(f => (f.transform.position - mid).sqrMagnitude).ToArray();
            var barrel = barrels.FirstOrDefault(f => f.Show == null || f.Show.Cover < 0.5f);
            var roofed = barrels.FirstOrDefault(f => f.Show != null && f.Show.Cover > 0.5f);
            Debug.Log($"[LR2] SITE RAIN: barrel {(barrel != null ? barrel.name : "none")}, fire under a roof {(roofed != null ? roofed.name : "none on this map")}");
            float? dark = WeatherSystem.s_darkAt;
            WeatherSystem.s_darkAt = 0f;
            weather.ForceWeatherNow(WeatherKind.DuskClear);
            weather.EndThunderRain();
            WeatherSystem.s_rainAt = 0f;
            yield return Frames(540);
            Vector3 wetFull = LR2FireKit.After(Vector3.zero, 1f, 60f);
            foreach (var (name, seconds, after) in new[] { ("rain_00", 0f, false), ("rain_04", 4f, false), ("rain_10", 10f, false), ("rain_25", 25f, false), ("rain_60", 60f, false), ("after_10", 10f, true), ("after_30", 30f, true), ("after_60", 60f, true) })
            {
                WeatherSystem.s_rainAt = after || seconds <= 0f ? 0f : 1f;
                LR2FireKit.Hold = after ? LR2FireKit.After(wetFull, 0f, seconds) : LR2FireKit.After(Vector3.zero, 1f, seconds);
                yield return Frames(150);
                At(from, Mathf.Atan2(-best.x, -best.z) * Mathf.Rad2Deg);
                _drawer.pose = Toward(from + Vector3.up * 1.65f, mid + Vector3.up * 0.9f);
                yield return Shot($"site_{name}", 0.5f);
                if (barrel != null)
                {
                    _drawer.pose = Beside(barrel.transform.position - Vector3.up * 0.4f, best, 2.6f, 5f);
                    yield return Shot($"site_{name}_barrel", 0.5f);
                }
                if (roofed != null)
                {
                    _drawer.pose = Beside(roofed.transform.position - Vector3.up * 0.4f, best, 2.6f, 5f);
                    yield return Shot($"site_{name}_roofed", 0.5f);
                }
                Vector3 soak = LR2FireKit.Soak;
                Debug.Log(System.FormattableString.Invariant($"[LR2] SITE RAIN {name}: state flames {soak.x:0.00} embers {soak.y:0.00} steam {soak.z:0.00}; site: {(site.Show != null ? site.Show.RainReport() : "no fire shown")}{(barrel != null && barrel.Show != null ? "; barrel: " + barrel.Show.RainReport() : "")}{(roofed != null ? "; roofed: " + roofed.Show.RainReport() : "")}"));
            }
            LR2FireKit.Hold = null;
            WeatherSystem.s_rainAt = null;
            WeatherSystem.s_darkAt = dark;
        }

        /// <summary><c>-lr2SiteProbe</c>: the same still moment with one thing about the lamps of the site changed at a time (no shadow map, eight times the
        /// light, no soot), to find out what keeps their light off the ground. Logs the exposure and every lamp within 25 m.</summary>
        private IEnumerator Lit(LR2BlastSite site, string when)
        {
            var log = new System.Text.StringBuilder();
            log.Append(System.FormattableString.Invariant($"[LR2] SITE PROBE {when}: exposure EV {LR2AimExposure.Read:0.00}, night {WeatherSystem.Night:0.00}, wind {LR2FireKit.WindNow.magnitude:0.0} m/s"));
            foreach (var l in Object.FindObjectsByType<Light>())
                if (l.isActiveAndEnabled && l.type != LightType.Directional && (l.transform.position - site.transform.position).magnitude < 25f)
                    log.Append(System.FormattableString.Invariant($"\n  {l.name} under {(l.transform.parent != null ? l.transform.parent.name : "-")} {(l.transform.position - site.transform.position).magnitude:0.0} m, {l.type} {l.lightUnit} {l.intensity:0}, range {l.range:0}, linear {l.color.linear}, {l.shadows}"));
            Debug.Log(log.ToString());
            var lamps = site.GetComponentsInChildren<Light>();
            var soot = site.GetComponentsInChildren<UnityEngine.Rendering.HighDefinition.DecalProjector>();
            float scale = Time.timeScale;
            Time.timeScale = 0f;
            foreach (var (name, gain, shadow, marks) in new[] { ("as_it_is", 1f, true, true), ("no_lamps", 0f, true, true), ("no_shadow", 1f, false, true), ("x8", 8f, true, true), ("x8_no_shadow", 8f, false, true), ("x8_no_shadow_no_soot", 8f, false, false) })
            {
                LR2FireShow.Gain = gain;
                foreach (var l in lamps) if (l.name == "Fire light") l.shadows = shadow && l == lamps[0] ? LightShadows.Soft : LightShadows.None;
                foreach (var d in soot) d.enabled = marks;
                yield return Frames(4);
                _drawer.path = System.IO.Path.Combine(_folder, $"probe_{when}_{name}.png");
                yield return null;
                while (_drawer.path != null) yield return null;
                Debug.Log(System.FormattableString.Invariant($"[LR2] SITE PROBE {when} {name}: picture {_drawer.light:0.0000}, EV {LR2AimExposure.Read:0.00}"));
            }
            LR2FireShow.Gain = 1f;
            // what the site costs here: 100 pairs of 20 frames without it and 20 with it, the first 6 of each not counted
            foreach (var d in soot) d.enabled = true;
            var card = new System.Collections.Generic.List<double>[] { new(), new() };
            var one = new RenderTexture(1, 1, 0) { hideFlags = HideFlags.HideAndDontSave };
            one.Create();
            void Done() => UnityEngine.Rendering.AsyncGPUReadback.Request(one).WaitForCompletion();      // the graphics card has done all that was asked for
            for (int turn = 0; turn < 200; turn++)
            {
                LR2BlastSite.Hidden = (turn & 1) == 0;
                yield return Frames(6);
                Done();
                double from = Time.realtimeSinceStartupAsDouble;
                yield return Frames(14);
                Done();
                card[turn & 1].Add((Time.realtimeSinceStartupAsDouble - from) * 1000.0 / 14.0);
            }
            one.Release();
            LR2BlastSite.Hidden = false;
            yield return Frames(4);
            var more = new System.Collections.Generic.List<double>();
            for (int i = 0; i < card[0].Count && i < card[1].Count; i++) more.Add(card[1][i] - card[0][i]);
            more.Sort();
            foreach (var c in card) c.Sort();
            if (card[0].Count > 0 && card[1].Count > 0) Debug.Log(System.FormattableString.Invariant($"[LR2] SITE PROBE {when} cost: a frame takes {card[0][card[0].Count / 2]:0.000} ms without, {card[1][card[1].Count / 2]:0.000} ms with the site (medians); pair by pair {more[more.Count / 2]:+0.000;-0.000} ms, middle half {more[more.Count / 4]:+0.000;-0.000} to {more[more.Count * 3 / 4]:+0.000;-0.000}, {more.Count} pairs"));
            foreach (var l in lamps) if (l.name == "Fire light") l.shadows = l == lamps[0] ? LightShadows.Soft : LightShadows.None;
            Time.timeScale = scale;
        }
    }
}
