using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using LR2.AI;
using LR2.Characters;
using LR2.Combat;
using LR2.Core;
using LR2.FX;
using UnityEngine;

namespace LR2.World
{
    /// <summary>
    /// <c>-lr2PairParts bloodmatch</c>: a running match, filmed in first person with sound: the bots play on with their own heads and the
    /// player's rifle shoots at whoever is near, in short bursts, half of them through the sight. hits.tsv has every hit (frame, place in
    /// the picture, metres, light), so each one can be cut out of the film and judged, also those that show nothing.
    /// <c>-lr2MatchSec 60</c>, <c>-lr2BloodLights storm</c>, <c>-lr2MatchSeed n</c>.
    /// </summary>
    internal sealed partial class LR2PairShots
    {
        private IEnumerator BloodMatch()
        {
            foreach (var c in _others) if (c != null) { c.gameObject.SetActive(true); if (c.TryGetComponent(out BotController brain)) brain.enabled = true; }
            string light = LR2PresenterProbe.Arg("-lr2BloodLights") ?? "sun";
            var weather = WeatherSystem.Instance;
            if (weather != null)
            {
                weather.ForceWeatherNow(light == "storm" ? WeatherKind.Thunderstorm : WeatherKind.DuskClear);
                if (light != "storm") weather.EndThunderRain(); else weather.StormFx?.Quiet(600f);
            }
            Time.captureDeltaTime = Step;
            yield return Frames(light == "storm" || light == "night" ? 900 : 240);
            var dice = new System.Random((int)LR2RunFlags.Number("-lr2MatchSeed", 1f));
            var myBefore = _player.InputSource;
            var mine = new Puppet();
            mine.now.absoluteLook = true;
            _player.InputSource = mine;
            var view = _drawer.view;
            _drawer.view = null;
            view.targetTexture = null;
            view.ResetAspect();
            var self = _player.Combatant;
            int frame = 0;
            bool scoped = false;
            var hits = new List<string> { "frame\tx\ty\tmetres\tsight\tdead\tsun\tsky\tlamps\tdim\topenlux\tzone\tshown\tset\tev" };
            var heard = new Dictionary<Health, Action<DamageInfo>>();
            void Listen()
            {
                foreach (var c in Combatant.All)
                {
                    if (c == null || c == self || c.Health == null || heard.ContainsKey(c.Health)) continue;
                    var h = c.Health;
                    Action<DamageInfo> on = info =>
                    {
                        if (info.attacker != self) return;
                        Vector3 v = view.WorldToViewportPoint(info.point);
                        var l = LR2HitFx.LastLight;
                        hits.Add(string.Format(CultureInfo.InvariantCulture, "{0}\t{1:0.000}\t{2:0.000}\t{3:0.0}\t{4}\t{5}\t{6:0.00}\t{7:0.00}\t{8:0.00}\t{9:0.00}\t{10:0}\t{11}\t{12:0.000}\t{13:0.000}\t{14:0.00}", frame, v.x, 1f - v.y,
                            Vector3.Distance(view.transform.position, info.point), scoped ? 1 : 0, h.Current <= 0f ? 1 : 0, l.sun, l.sky, l.lamps, l.dim, LR2ParticleLightSync.OpenLux, info.zone, LR2HitFx.LastShown.x, LR2HitFx.LastShown.y, LR2AimExposure.Read));
                    };
                    h.Damaged += on;
                    heard[h] = on;
                }
            }
            bool Free(Combatant c) => c != null && c.IsAlive && c != self && c.IsHostileTo(self) && c.gameObject.activeInHierarchy;
            Vector3 Chest(Combatant c)
            {
                var sc = c.GetComponent<SoldierController>();
                var mirror = c.GetComponent<GenericBoneMirror>();
                var b = mirror != null ? mirror.GetVisualBone(HumanBodyBones.Chest) : null;
                if (b == null && sc != null) b = LR2Bones.Get(sc.Animator, HumanBodyBones.Chest);
                return b != null ? b.position : c.transform.position + Vector3.up * 1.25f;
            }
            bool Sees(Combatant c) => !Physics.Linecast(view.transform.position, Chest(c), LR2Layers.EnvironmentMask, QueryTriggerInteraction.Ignore);

            Combatant on = null;
            float yaw = _player.Yaw, pitch = 0f, yv = 0f, pv = 0f;
            int blind = 99, burst = 0, wait = 0, still = 0;
            Time.captureDeltaTime = 1f / 30f;
            var cap = new LR2FilmCapture("BLOODMATCH");
            cap.Open(Path.Combine(_folder, "match"), "ffmpeg", "-c:v libx264 -preset veryfast -crf 15 -pix_fmt yuv420p", 30, true);
            Debug.Log("[LR2] BLOODMATCH film frame 0 is frame " + Time.frameCount);
            int last = Mathf.RoundToInt(LR2RunFlags.Number("-lr2MatchSec", 60f) * 30f);
            for (frame = 0; frame < last; frame++)
            {
                _player.Health.SetInvulnerable(60f);
                Listen();
                bool good = Free(on) && Sees(on) && Vector3.Distance(on.transform.position, view.transform.position) < 20f;
                blind = good ? 0 : blind + 1;
                if (!good && (on == null || !on.IsAlive ? ++still > 26 : blind > 12))
                {
                    // the next one: near and in sight, else go to where one is
                    Combatant best = null; float near = 17f;
                    foreach (var c in Combatant.All)
                    {
                        if (!Free(c)) continue;
                        float d = Vector3.Distance(c.transform.position, view.transform.position);
                        if (d < near && d > 3f && Sees(c)) { near = d; best = c; }
                    }
                    bool moved = false;
                    if (best == null)
                    {
                        var all = new List<Combatant>();
                        foreach (var c in Combatant.All) if (Free(c)) all.Add(c);
                        for (int k = 0; k < 12 && best == null && all.Count > 0; k++)
                        {
                            var c = all[dice.Next(all.Count)];
                            if (!BloodViewer(c.transform.position, 4.5f + 8f * (float)dice.NextDouble(), out var stand)) continue;
                            best = c;
                            Vector3 to = c.transform.position - stand;
                            yaw = Mathf.Atan2(to.x, to.z) * Mathf.Rad2Deg; pitch = 0f;
                            _player.Teleport(stand, yaw);
                            _player.SyncPositionImmediate(stand, yaw, 0f);
                            moved = true;
                        }
                    }
                    if (best != null) { on = best; still = 0; blind = 0; burst = 0; wait = moved ? 14 : 5; scoped = dice.NextDouble() < 0.5; }
                }
                bool fire = false;
                if (on != null)
                {
                    Vector3 to = Chest(on) + Vector3.up * 0.03f - view.transform.position;
                    float wy = Mathf.Atan2(to.x, to.z) * Mathf.Rad2Deg, wp = -Mathf.Atan2(to.y, new Vector2(to.x, to.z).magnitude) * Mathf.Rad2Deg;
                    yaw = Mathf.SmoothDampAngle(yaw, wy, ref yv, 0.06f, 500f, Time.deltaTime);
                    pitch = Mathf.SmoothDampAngle(pitch, wp, ref pv, 0.06f, 500f, Time.deltaTime);
                    bool onHim = Mathf.Abs(Mathf.DeltaAngle(yaw, wy)) < 2.5f && Mathf.Abs(pitch - wp) < 2.5f;
                    if (good && onHim && wait-- <= 0)
                    {
                        fire = true;
                        if (++burst >= 7) { burst = 0; wait = 16; }        // about three rounds
                    }
                }
                mine.now.absoluteLook = true;
                mine.now.aimYaw = yaw;
                mine.now.aimPitch = pitch;
                mine.now.aim = scoped;
                mine.now.fire = fire;
                var gun = _player.ActiveFirearm;
                if (!fire && gun != null && gun.AmmoInMagazine < 6) mine.now.reload = true;
                AudioListener.volume = 1f;
                LR2FilmCapture.HideCanvases(true);
                yield return new WaitForEndOfFrame();
                cap.Sound();
                cap.Picture();
                yield return null;
            }
            cap.Close();
            foreach (var k in heard) if (k.Key != null) k.Key.Damaged -= k.Value;
            LR2FilmCapture.HideCanvases(false);
            File.WriteAllLines(Path.Combine(_folder, "hits.tsv"), hits);
            Debug.Log($"[LR2] BLOODMATCH {hits.Count - 1} hits in {last} frames");
            Time.captureDeltaTime = Step;
            _player.InputSource = myBefore;
            _drawer.view = view;
            view.targetTexture = _rt;
            view.aspect = _rt.width / (float)_rt.height;
        }
    }
}
