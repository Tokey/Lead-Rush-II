using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using LR2.Characters;
using LR2.Combat;
using LR2.Core;
using LR2.FX;
using UnityEngine;
using UnityEngine.AI;

namespace LR2.World
{
    /// <summary>
    /// <c>-lr2PairParts bloodsee</c>: how well the blood of a hit is seen. Real rounds of the player's rifle hit a man at 3, 12 and 40 m in the
    /// light asked for (<c>-lr2BloodLights</c>, as bloodcolour); 0.05, 0.25 and 0.6 s later time stands still and the same moment is taken with
    /// the blood in the air (_on), once more (_on2: what differs without any change) and without it (_off). <c>-lr2BloodExtra</c>: count (30
    /// rounds, the particles of each), limb (an arm shot off), cost (two seconds of automatic fire, with and without the blood drawn).
    /// </summary>
    internal sealed partial class LR2PairShots
    {
        private static IEnumerable<ParticleSystemRenderer> BloodDrawn()
        {
            foreach (var r in UnityEngine.Object.FindObjectsByType<ParticleSystemRenderer>(FindObjectsInactive.Exclude))
                if (r.sharedMaterial != null && r.sharedMaterial.name.StartsWith("LR2 Blood", StringComparison.Ordinal)) yield return r;
        }

        private IEnumerator BloodPicture(string name)
        {
            _drawer.path = Path.Combine(_folder, name + ".png");
            yield return null;
            while (_drawer.path != null) yield return null;
        }

        /// <summary>This moment with the blood, with it again, and without it.</summary>
        private IEnumerator BloodPair(string name)
        {
            float scale = Time.timeScale;
            Time.timeScale = 0f;
            yield return Frames(8);
            yield return BloodPicture(name + "_on");
            yield return Frames(8);
            yield return BloodPicture(name + "_on2");
            var off = BloodDrawn().ToList();
            foreach (var r in off) r.forceRenderingOff = true;
            yield return Frames(16);
            yield return BloodPicture(name + "_off");
            foreach (var r in off) if (r != null) r.forceRenderingOff = false;
            Time.timeScale = scale;
        }

        /// <summary>The bursts of a hit as they are set and what came out of them.</summary>
        private static string BloodBursts(Vector3 at)
        {
            var line = new List<string>();
            foreach (var r in BloodDrawn())
            {
                var ps = r.GetComponent<ParticleSystem>();
                if (ps.name == "[LR2 blood jets]" || (ps.transform.position - at).sqrMagnitude > 9f) continue;
                string set = "by hand";
                if (ps.emission.enabled && ps.emission.burstCount > 0)
                {
                    var b = ps.emission.GetBurst(0);
                    set = FormattableString.Invariant($"burst {b.minCount}-{b.maxCount} {b.count.mode}");
                }
                line.Add($"{ps.name} {ps.particleCount} ({set}, most {ps.main.maxParticles}, {(ps.isPaused ? "paused" : "runs")}, t {ps.time:0.00})");
            }
            return string.Join("; ", line);
        }

        private IEnumerator BloodSeeFilm()
        {
            var other = _others.Concat(Combatant.All).FirstOrDefault(c => c != null && c.IsAlive && !c.IsLocalPlayer && c.GetComponent<SoldierController>() != null);
            if (other == null) { Debug.Log("[LR2] BLOODSEE: no live soldier"); yield break; }
            var man = other.GetComponent<SoldierController>();
            Alone(other);
            var him = new Puppet();
            var mine = new Puppet();
            var hisBefore = man.InputSource;
            var myBefore = _player.InputSource;
            man.InputSource = him;
            var hp = man.Health;
            string lights = LR2PresenterProbe.Arg("-lr2BloodLights") ?? "sun";
            string extra = LR2PresenterProbe.Arg("-lr2BloodExtra") ?? "";
            var floor = NavMesh.CalculateTriangulation();
            var weather = WeatherSystem.Instance;
            float[] ranges = { 3f, 12f, 40f };
            var view = _drawer.view;
            var mirror = man.GetComponent<GenericBoneMirror>();
            Transform Bone(HumanBodyBones h) => mirror != null && mirror.GetVisualBone(h) != null ? mirror.GetVisualBone(h) : LR2Bones.Get(man.Animator, h);

            {
                // the number Unity keeps as the least of a burst that is one number
                var one = new ParticleSystem.Burst(0f, (short)28);
                Debug.Log($"[LR2] BLOODSEE a burst of 28: minCount {one.minCount}, maxCount {one.maxCount}, mode {one.count.mode}; plumes {LR2HitFx.Plumes}");
            }

            float hitAt = -1f;
            Vector3 hitPoint = default;
            void OnHit(HitEvent e) { if (e.victim == other && !e.blockedBySpawnShield) { hitAt = Time.time; hitPoint = e.point; } }
            GameEvents.Hit += OnHit;

            Func<Vector3> target = null;
            void Aim()
            {
                if (target == null) return;
                Vector3 to = target() - view.transform.position;
                mine.now.aimYaw = Mathf.Atan2(to.x, to.z) * Mathf.Rad2Deg;
                mine.now.aimPitch = -Mathf.Atan2(to.y, new Vector2(to.x, to.z).magnitude) * Mathf.Rad2Deg;
            }
            IEnumerator Hold(int frames) { for (int i = 0; i < frames; i++) { Aim(); yield return null; } }
            IEnumerator Until(float time) { while (Time.time < time - Step * 0.5f) yield return null; }

            IEnumerator Stand(Vector3 home, Vector3 stand, float turn, bool sight)
            {
                Vector3 back = stand - home;
                float face = Quaternion.LookRotation(new Vector3(back.x, 0f, back.z)).eulerAngles.y;
                him.now = SoldierInput.Empty;
                him.now.absoluteLook = true;
                him.now.aimYaw = face + turn;
                if (man.IsDead) man.Respawn(home, face + turn); else hp.Revive();
                man.Teleport(home, face + turn);
                man.SyncPositionImmediate(home, face + turn, 0f);
                hp.MaxArmor = 0f;
                hp.Regenerate = false;
                LR2Dismember.ClearWounds(man);
                _player.Health.SetInvulnerable(600f);
                _player.Teleport(stand, face + 180f);
                _player.SyncPositionImmediate(stand, face + 180f, 0f);
                mine.now = SoldierInput.Empty;
                mine.now.absoluteLook = true;
                mine.now.aim = sight;
                _player.InputSource = mine;
                yield return Hold(150);
                hp.CancelSpawnProtection();
            }

            // one round that hits; gives up after six
            IEnumerator Round()
            {
                hitAt = -1f;
                for (int n = 0; n < 6 && hitAt < 0f; n++)
                {
                    mine.now.fire = true;
                    yield return Hold(2);
                    mine.now.fire = false;
                    for (int i = 0; i < 24 && hitAt < 0f; i++) yield return Hold(1);
                }
                mine.now.fire = false;
                if (hitAt < 0f) Debug.Log("[LR2] BLOODSEE: six rounds and no hit");
            }

            foreach (string light in lights.Split(','))
            {
                if (weather != null)
                {
                    weather.ForceWeatherNow(light == "storm" ? WeatherKind.Thunderstorm : WeatherKind.DuskClear);
                    if (light != "storm") weather.EndThunderRain();
                    else weather.StormFx?.Quiet(600f);
                }
                yield return Frames(light == "storm" || light == "night" ? 900 : 180);
                Vector3 sun = weather != null && weather.SunLight != null ? -weather.SunLight.transform.forward : Vector3.up;
                if (!BloodHome(light, ranges, floor, sun, out Vector3 home, out var stands, out var far)) { Debug.Log($"[LR2] BLOODSEE: no place for {light}"); continue; }
                Debug.Log(FormattableString.Invariant($"[LR2] BLOODSEE {light}: man at {home}, distances {far[0]:0.0} {far[1]:0.0} {far[2]:0.0} m, open lux {LR2ParticleLightSync.OpenLux:0}"));
                var chest = Bone(HumanBodyBones.Chest);

                for (int r = 0; r < 3 && !extra.Contains("nohits"); r++)
                {
                    target = () => chest.position + Vector3.up * 0.04f;
                    yield return Stand(home, stands[r], 35f, r > 0);
                    UnityEngine.Random.InitState(4211 + r);
                    yield return Round();
                    if (hitAt < 0f) continue;
                    float t0 = hitAt;
                    string name = $"see_{light}_{(int)ranges[r]}m";
                    yield return Until(t0 + 0.05f);
                    Debug.Log(FormattableString.Invariant($"[LR2] BLOODSEE {name}: hit {Vector3.Distance(hitPoint, view.transform.position):0.0} m away at screen {view.WorldToViewportPoint(hitPoint).x:0.000} {view.WorldToViewportPoint(hitPoint).y:0.000}, light {LR2HitFx.LastLight}, sky lux {LR2ParticleLightSync.SkyLux:0} | {BloodBursts(hitPoint)}"));
                    yield return BloodPair(name + "_a");
                    yield return Until(t0 + 0.25f);
                    yield return BloodPair(name + "_b");
                    yield return Until(t0 + 0.6f);
                    yield return BloodPair(name + "_c");
                    yield return Until(t0 + 1.5f);
                    Debug.Log($"[LR2] BLOODSEE {name} after 1.5 s: {BloodBursts(hitPoint)}");
                    yield return Hold(60);
                }

                if (extra.Contains("count"))
                {
                    target = () => chest.position + Vector3.up * 0.04f;
                    for (int n = 0; n < 30; n++)
                    {
                        // from all sides, near and farther
                        if (n % 10 == 0) yield return Stand(home, stands[n / 10 % 2], n * 12f, n >= 10);
                        hp.Revive();
                        hp.CancelSpawnProtection();
                        yield return Round();
                        if (hitAt < 0f) continue;
                        yield return Until(hitAt + 0.05f);
                        Debug.Log($"[LR2] BLOODCOUNT {n}: {BloodBursts(hitPoint)}");
                        yield return Hold(150);
                    }
                }

                if (extra.Contains("limb"))
                {
                    var forearm = Bone(HumanBodyBones.LeftLowerArm);
                    var hand = Bone(HumanBodyBones.LeftHand);
                    target = () => Vector3.Lerp(forearm.position, hand.position, 0.4f);
                    yield return Stand(home, stands[0], 90f, false);
                    int was = LR2Dismember.Dismembered;
                    for (int n = 0; n < 12 && !man.IsDead; n++) { yield return Round(); yield return Hold(12); if (LR2Dismember.Dismembered > was) break; }
                    Debug.Log($"[LR2] BLOODSEE limb {light}: dead {man.IsDead}, off {LR2Dismember.Dismembered - was}");
                    float t0 = hitAt;
                    // the gun stands right of the middle: the body a little left of it
                    Vector3 fixedAt = default;
                    Vector3 Body() => chest.position + Vector3.ProjectOnPlane(view.transform.right, Vector3.up).normalized * 0.55f + Vector3.up * 0.1f;
                    target = Body;
                    // the last round was 0.2 s ago
                    foreach (var (t, tag) in new[] { (0.25f, "b"), (0.6f, "c"), (1.1f, "d"), (1.55f, "e"), (2.45f, "f"), (3.4f, "g") })
                    {
                        // the man stands up again elsewhere after three seconds: from 1.5 s on the look stays
                        while (Time.time < t0 + t - Step * 0.5f) { yield return Hold(1); if (Time.time > t0 + 1.5f && target == Body) { fixedAt = Body(); target = () => fixedAt; } }
                        yield return BloodPair($"see_{light}_limb_{tag}");
                        Debug.Log($"[LR2] BLOODSEE limb {light} {t} s: light {LR2HitFx.LastLight}, open lux {LR2ParticleLightSync.OpenLux:0} | {BloodBursts(Bone(HumanBodyBones.Hips).position)} | {ImpactSystem.JetsState()}");
                    }
                    while (Time.time < t0 + 4.5f) yield return Hold(1);
                    yield return BloodPicture($"see_{light}_limb_floor4");
                    while (Time.time < t0 + 9f) yield return Hold(1);
                    yield return BloodPicture($"see_{light}_limb_floor9");
                }

                if (extra.Contains("cost"))
                {
                    target = () => chest.position + Vector3.up * 0.04f;
                    for (int pass = 0; pass < 6; pass++)
                    {
                        yield return Stand(home, stands[pass < 3 ? 0 : 1], 35f, pass >= 3);
                        ImpactSystem.BloodCalls = 0;
                        ImpactSystem.BloodMs = 0;
                        List<double> with = new List<double>(128), without = new List<double>(128);
                        var watch = System.Diagnostics.Stopwatch.StartNew();
                        mine.now.fire = true;
                        int live = 0;
                        // ten frames with the blood, ten without, in the same fire: other programs on the machine weigh on both alike
                        for (int i = 0; i < 120; i++)
                        {
                            hp.Revive();
                            hp.CancelSpawnProtection();
                            bool drawn = i / 10 % 2 == 0;
                            foreach (var r in BloodDrawn()) { r.forceRenderingOff = !drawn; if (i == 100) live += r.GetComponent<ParticleSystem>().particleCount; }
                            watch.Restart();
                            yield return Hold(1);
                            if (i >= 20 && i % 10 > 2) (drawn ? with : without).Add(watch.Elapsed.TotalMilliseconds);
                        }
                        mine.now.fire = false;
                        foreach (var r in BloodDrawn()) r.forceRenderingOff = false;
                        with.Sort();
                        without.Sort();
                        Debug.Log(FormattableString.Invariant($"[LR2] BLOODCOST {light} {(pass < 3 ? 3 : 12)} m: {ImpactSystem.BloodCalls} hits in 2 s, {ImpactSystem.BloodMs / Math.Max(1, ImpactSystem.BloodCalls):0.000} ms each, {live} particles, frame median {with[with.Count / 2]:0.00} ms with the blood, {without[without.Count / 2]:0.00} without"));
                        yield return Hold(180);
                    }
                }
            }
            GameEvents.Hit -= OnHit;
            man.InputSource = hisBefore;
            _player.InputSource = myBefore;
            Alone(null);
        }
    }
}
