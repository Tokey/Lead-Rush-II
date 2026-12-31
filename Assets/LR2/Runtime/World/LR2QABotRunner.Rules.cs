using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using LR2.Characters;
using LR2.Combat;
using LR2.Core;
using LR2.Weapons;
using UnityEngine;

namespace LR2.World
{
    public partial class LR2QABotRunner
    {
        private static void Rule(string line) => Debug.Log("[LR2] RULES " + line);
        private static string N(float v) => v.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture);

        /// <summary><c>-lr2RulesCheck x,y,z,yaw</c>: jumps, falls, falling things, bullet drop, grenades: numbers in the log that two
        /// builds or two worlds are compared by. Nothing here names the world rules; what does is in the part below.</summary>
        private IEnumerator AuditRules(SoldierController player, string outDir)
        {
            _suitOut = outDir;
            var inv = System.Globalization.CultureInfo.InvariantCulture;
            var spot = LR2RunFlags.Text("-lr2RulesAt", "2,0.3,-24.5,90").Split(',');
            var at = new Vector3(float.Parse(spot[0], inv), float.Parse(spot[1], inv), float.Parse(spot[2], inv));
            float yaw = float.Parse(spot[3], inv);
            foreach (var c in FindObjectsByType<Combatant>()) if (!c.IsLocalPlayer) c.gameObject.SetActive(false);
            foreach (var d in FindObjectsByType<LR2.Game.OrbDrone>()) d.gameObject.SetActive(false);
            player.Health.MaxHealth = 1000f; player.Health.Heal(1000f);
            var move = player.Movement;
            Rule($"scene {UnityEngine.SceneManagement.SceneManager.GetActiveScene().name} gravity {N(Physics.gravity.y)}");

            IEnumerator Settle(Vector3 where)
            {
                _cmd = new SoldierInput { absoluteLook = true, aimYaw = yaw };
                player.Teleport(where, yaw);
                yield return new WaitForSeconds(1.2f);
            }

            Time.captureFramerate = 60;     // the same steps in every build and on every run
            // standing jump, running jump, running jump let go (the air control eats the speed)
            foreach (var (name, forward, sprint, hold) in new[] { ("stand", false, false, false), ("run", true, false, true), ("sprint", true, true, true), ("letgo", true, true, false), ("steer", false, false, true) })
            {
                yield return Settle(at);
                _cmd.move = forward ? Vector2.up : Vector2.zero; _cmd.sprint = sprint;
                yield return new WaitForSeconds(forward ? 0.8f : 0.1f);
                Vector3 from = player.transform.position;
                _cmd.jump = true;
                float began = Time.time, peak = from.y;
                yield return null;
                _cmd.move = hold ? Vector2.up : Vector2.zero; _cmd.sprint = sprint && hold;
                while (Time.time - began < 8f && (Time.time - began < 0.15f || !move.IsGrounded))
                {
                    peak = Mathf.Max(peak, player.transform.position.y);
                    if (name == "stand" && Time.time - began > 0.25f && Time.time - began < 0.29f) yield return Snap("jump_stand");
                    yield return null;
                }
                float air = Time.time - began;
                Vector3 d = player.transform.position - from; d.y = 0f;
                _cmd.move = Vector2.zero; _cmd.sprint = false;
                yield return null;
                Rule($"at {from.ToString("F1")} -> {player.transform.position.ToString("F1")}, state {move.State}");
                Rule($"jump {name}: peak {N(peak - from.y)} m, air {N(air)} s, along {N(d.magnitude)} m, grade {move.LandGrade}, gun busy {move.GunBusy}");
            }

            // falls
            foreach (float high in new[] { 3f, 6f, 12f })
            {
                yield return Settle(at);
                float health = player.Health.Current;
                player.Teleport(at + Vector3.up * high, yaw);
                float began = Time.time;
                yield return null;
                while (Time.time - began < 10f && (Time.time - began < 0.2f || !move.IsGrounded)) yield return null;
                float air = Time.time - began;
                yield return new WaitForSeconds(0.1f);
                Rule($"fall {high:0} m: {N(air)} s, grade {move.LandGrade}, gun busy {move.GunBusy}, health lost {N(health - player.Health.Current)}");
                yield return new WaitForSeconds(2f);
                player.Health.Heal(1000f);
            }

            Time.captureFramerate = 0;
            // a loose thing (cases, magazines and debris fall by Physics.gravity)
            var thing = GameObject.CreatePrimitive(PrimitiveType.Cube);
            thing.transform.localScale = Vector3.one * 0.1f;
            thing.transform.position = at + Vector3.up * 3f + Vector3.right * 2f;
            var body = thing.AddComponent<Rigidbody>();
            float t0 = Time.time;
            while (Time.time - t0 < 0.2f || (body.linearVelocity.sqrMagnitude > 0.05f && Time.time - t0 < 8f)) { if (thing.transform.position.y < at.y + 0.2f) break; yield return new WaitForFixedUpdate(); }
            Rule($"loose thing from 3 m: {N(Time.time - t0)} s");
            Destroy(thing);

            foreach (var def in Resources.FindObjectsOfTypeAll<WeaponDefinition>())
            {
                if (def.muzzleVelocity < 50f) continue;
                var path = BulletPath.For(def, false);
                Rule($"bullet {def.name} {def.muzzleVelocity:0} m/s zero {def.zeroDistance:0}: rise at 25/100/200 m = {N(path.Rise(25f) * 100f)} / {N(path.Rise(100f) * 100f)} / {N(path.Rise(200f) * 100f)} cm (drop on {BulletPath.Enabled})");
                break;
            }

            // a grenade thrown level and one thrown up
            foreach (float pitch in new[] { 0f, -25f })
            {
                yield return Settle(at);
                _cmd.aimPitch = pitch;
                yield return new WaitForSeconds(0.3f);
                player.SetGrenadesLeft(2);
                _cmd.grenade = true;
                LR2Grenade g = null;
                float began = Time.time;
                while (g == null && Time.time - began < 3f) { g = FindAnyObjectByType<LR2Grenade>(); yield return null; }
                if (g == null) { Rule($"grenade {pitch:0}: not thrown"); continue; }
                float out_ = Time.time, peak = g.transform.position.y, far = 0f;
                Vector3 from = player.transform.position, last = g.transform.position;
                bool shot = false;
                while (g != null && Time.time - out_ < 6f)
                {
                    last = g.transform.position;
                    peak = Mathf.Max(peak, last.y);
                    Vector3 d = last - from; d.y = 0f; far = Mathf.Max(far, d.magnitude);
                    if (!shot && Time.time - out_ > 2.95f) shot = true;
                    yield return null;
                }
                Rule($"grenade pitch {pitch:0}: flew {N(Time.time - out_)} s, peak {N(peak - from.y)} m, reach {N(far)} m");
                yield return new WaitForSeconds(0.25f);
                yield return Snap(pitch == 0f ? "blast_a" : "blast_b");
                yield return new WaitForSeconds(1.2f);
                foreach (var ps in FindObjectsByType<ParticleSystem>())
                    if (ps.particleCount > 0) Rule($"particles 1.5 s after the blast: {ps.name} {ps.particleCount} under {(ps.transform.parent != null ? ps.transform.parent.name : "-")}");
                yield return Snap(pitch == 0f ? "blast_a2" : "blast_b2");
                player.Health.Heal(1000f);
            }

            // the bots' throw: what pitch they pick and where such a throw comes down under this gravity
            var aim = typeof(AI.BotController).GetMethod("ThrowPitch", BindingFlags.NonPublic | BindingFlags.Static);
            if (aim != null)
                foreach (float dist in new[] { 12f, 20f, 30f, 40f })
                {
                    var args = aim.GetParameters().Length == 2 ? new object[] { dist, 0f } : new object[] { dist };
                    float pitch = (float)aim.Invoke(null, args);
                    Vector3 v = (Quaternion.Euler(pitch, 0f, 0f) * Vector3.forward + Vector3.up * 0.12f).normalized * 18.5f, p = new Vector3(0f, 1.6f, 0f);
                    float time = 0f;
                    while (p.y > 0f && time < 12f) { v += Physics.gravity * 0.01f; p += v * 0.01f; time += 0.01f; }
                    Rule($"bot throw at {dist:0} m: pitch {N(pitch)}, first touch {N(p.z)} m after {N(time)} s");
                }

            // shots into the ground and into the air for dust, smoke, flash and cases
            yield return Settle(at);
            _cmd.aimPitch = 12f; _cmd.aim = false;
            yield return new WaitForSeconds(0.4f);
            float fired = Time.time;
            while (Time.time - fired < 0.7f) { _cmd.fire = true; yield return null; }
            yield return Snap("shots");
            _cmd.fire = false;
            yield return new WaitForSeconds(0.35f);
            yield return Snap("shots_after");

            RulesWorld(player, at);
            yield return RulesSuit(player, at);
            yield return RulesBots(player);
        }

        // 45 s of an unwatched fight: do the bots still move, jump, throw and kill under this gravity
        private IEnumerator RulesBots(SoldierController player)
        {
            var bots = new System.Collections.Generic.List<SoldierController>();
            foreach (var s in FindObjectsByType<SoldierController>(FindObjectsInactive.Include))
                if (!s.IsLocalPlayer) { s.gameObject.SetActive(true); bots.Add(s); if (s.TryGetComponent<AI.BotController>(out var b)) b.enabled = true; }
            player.Health.MaxHealth = 1e7f; player.Health.Heal(1e7f);
            var air = new float[bots.Count]; var far = new float[bots.Count]; var high = new float[bots.Count];
            var last = new Vector3[bots.Count]; var was = new bool[bots.Count]; var dead = new bool[bots.Count];
            int jumps = 0, deaths = 0, grenades = 0, fell = 0;
            var seen = new System.Collections.Generic.HashSet<int>();
            float began = Time.time, nextSlow = 0f;
            for (int i = 0; i < bots.Count; i++) last[i] = bots[i].transform.position;
            while (Time.time - began < 45f)
            {
                for (int i = 0; i < bots.Count; i++)
                {
                    var s = bots[i];
                    if (s.IsDead) { if (!dead[i]) deaths++; dead[i] = true; last[i] = s.transform.position; continue; }
                    bool flying = s.Movement.State == SoldierMoveState.InAir;
                    if (flying && !was[i]) jumps++;
                    if (flying) air[i] += Time.deltaTime;
                    was[i] = flying;
                    Vector3 step = s.transform.position - last[i]; step.y = 0f;
                    if (!dead[i] && step.magnitude < 3f) far[i] += step.magnitude;
                    dead[i] = false;
                    last[i] = s.transform.position;
                    if (s.transform.position.y < -20f) fell++;
                    high[i] = Mathf.Max(high[i], s.transform.position.y);
                }
                if (Time.time >= nextSlow)
                {
                    nextSlow = Time.time + 0.2f;
                    foreach (var g in FindObjectsByType<Weapons.LR2Grenade>()) if (seen.Add(g.GetEntityId().GetHashCode())) grenades++;
                }
                yield return null;
            }
            float a = 0f, m = 0f, h = 0f;
            for (int i = 0; i < bots.Count; i++) { a += air[i]; m += far[i]; h = Mathf.Max(h, high[i]); }
            int n = Mathf.Max(1, bots.Count);
            Rule($"bots 45 s: {bots.Count} bots, take-offs {jumps}, in the air {a / n:0.0} s each, ran {m / n:0} m each, deaths {deaths}, grenades {grenades}, highest feet {h:0.0} m, fell out {fell}");
        }

        // the parts that need the world rules: absent in a build without them
        partial void RulesWorld(SoldierController player, Vector3 at);
    }
}
