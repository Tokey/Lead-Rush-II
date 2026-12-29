using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using LR2.Characters;
using LR2.Combat;
using LR2.Core;
using LR2.Game;
using UnityEngine;

namespace LR2.Net
{
    /// <summary>
    /// B421 check: <c>-lr2NetAnimBlocks stand,crouch,prone,death,sprint</c> with <c>-lr2NetAnim folder</c>: the same two players, longer scripts
    /// with a change of guns, a near miss from the watcher, hits and deaths from the server, and rows taken after the drawn body is posed (end of
    /// frame): hips, chest, head, hands and gun of each soldier, and his stress values.
    /// </summary>
    internal static partial class NetAnimTest
    {
        private static float BlockLength(string b) => b == "death" ? 24f : b == "sprint" ? 16f : 26f;

        /// <summary>The performer's keys by block; the watcher only looks, and in the near miss fires past the performer.</summary>
        private sealed class Plays : ISoldierInputSource
        {
            public bool performing;
            public string block;
            public float t;              // seconds into the block
            public Combatant other;
            private float _last = -1f, _yaw;
            private string _lastBlock;

            private bool Passed(float at) => _last < at && t >= at;
            private bool Pulse(float from, float to, float every, float held) => t >= from && t < to && Mathf.Repeat(t - from, every) < held;

            public void GetInput(SoldierController soldier, ref SoldierInput input)
            {
                input = SoldierInput.Empty;
                input.absoluteLook = true;
                if (block != _lastBlock) { _lastBlock = block; _last = -1f; }
                float toOther = _yaw;
                if (other != null)
                {
                    Vector3 to = other.Position - soldier.transform.position;
                    if (to.sqrMagnitude > 0.5f) toOther = Mathf.Atan2(to.x, to.z) * Mathf.Rad2Deg;
                }
                bool stance = block == "stand" || block == "crouch" || block == "prone";
                if (!performing)
                {
                    _yaw = toOther;
                    input.aimYaw = toOther;
                    // the near miss: a few rounds past the performer's head, on the side
                    if (stance && other != null && t >= 19.4f && t < 21.2f)
                    {
                        Vector3 head = other.HeadPosition, from = soldier.AimOrigin;
                        Vector3 side = Vector3.Cross(Vector3.up, (head - from).normalized);
                        Vector3 way = (head + side * 0.65f - from).normalized;
                        input.aimYaw = Mathf.Atan2(way.x, way.z) * Mathf.Rad2Deg;
                        input.aimPitch = Mathf.Asin(Mathf.Clamp(way.y, -1f, 1f)) * Mathf.Rad2Deg;
                        input.aim = true;
                        input.fire = Pulse(20f, 20.9f, 0.3f, 0.06f);
                    }
                    _last = t;
                    return;
                }
                if (t < 0.15f) _yaw = toOther + 90f;
                input.aimYaw = _yaw;

                if (stance)
                {
                    if (Passed(0.3f)) { if (block == "crouch") input.crouch = true; else if (block == "prone") input.prone = true; }
                    input.fire = t >= 2f && t < 2.5f || Pulse(12.2f, 13.4f, 0.4f, 0.08f);
                    if (Passed(3.2f) || Passed(13.8f)) input.reload = true;
                    if (Passed(7f)) input.melee = true;
                    if (Passed(9f)) input.grenade = true;
                    if (t >= 9f && t < 10f) input.aimYaw = toOther + 180f;
                    if (Passed(10.7f)) input.weaponSlot = 1;
                    if (Passed(16.3f)) input.weaponSlot = 0;
                    if (t >= 17.6f && t < 18.5f) input.lean = -1f;
                    if (t >= 18.5f && t < 19.3f) input.lean = 1f;
                    if (Passed(24.3f)) { if (block == "crouch") input.crouch = true; else if (block == "prone") input.prone = true; }
                }
                else if (block == "death")
                {
                    // crouched, a reload in his hands: the server kills him at 2.0; prone: at 13.0
                    if (Passed(0.3f)) input.crouch = true;
                    if (Passed(1.3f)) input.reload = true;
                    if (Passed(11.0f)) input.prone = true;
                    input.fire = t >= 0.7f && t < 1.0f || t >= 11.8f && t < 12.2f || t >= 20.5f && t < 21f;
                    if (Passed(21.8f)) input.reload = true;
                }
                else if (block == "sprint")
                {
                    if (t >= 1f && t < 5.5f)
                    {
                        input.move = new Vector2(0f, 1f); input.sprint = true;
                        input.aimYaw = Mathf.Repeat(t - 1f, 3f) < 1.5f ? _yaw : _yaw + 180f;
                    }
                    input.fire = Pulse(7f, 10f, 0.3f, 0.1f);
                    if (Passed(11f)) input.reload = true;
                }
                _last = t;
            }
        }

        private static IEnumerator RunBlocks(string folder, string[] blocks)
        {
            Directory.CreateDirectory(folder);
            var acts = new Plays();
            var rows = new StringBuilder(1 << 22);
            rows.AppendLine("phase\tblock\tt\tframe\tid\twho\tdead\thp\titem\tmag\tshots\treloading\trprog\tswitching\tstab\tquick\tthrowing\taim\tlean\tstate\tstance\tkc\tstress\twinded\tduck\tfiring\thipX\thipY\thipZ\tchestX\tchestY\tchestZ\theadX\theadY\theadZ\trhX\trhY\trhZ\tlhX\tlhY\tlhZ\tgunX\tgunY\tgunZ\tgunPitch\tgunYaw\theadHitY\tyaw\tmt\tx\ty\tz\tloop");
            float t0 = -1f, nextShot = 0f, phaseLength = 0f;
            foreach (string b in blocks) phaseLength += BlockLength(b);
            var done = new HashSet<string>();
            int shot = 0, phases = (int)LR2RunFlags.Number("-lr2NetAnimPhases", 2f), firstPhase = (int)LR2RunFlags.Number("-lr2NetAnimPhase", 0f);
            bool server = false;
            string path = null;
            var endOfFrame = new WaitForEndOfFrame();
            while (NetGame.Instance != null)
            {
                var g = NetGame.Instance;
                var mm = MatchManager.Instance;
                server = g.IsServer;
                if (path == null) path = Path.Combine(folder, server ? "anim_server.tsv" : "anim_client.tsv");
                NetGame.Ent me = g.LocalEnt, him = null;
                foreach (var e in g.Ents) if (!e.local) him = e;
                if (t0 < 0f && mm != null && mm.State == MatchState.Playing && me != null && me.ready && him != null && him.ready) t0 = Time.realtimeSinceStartup;
                int phase = -1; float t = 0f; string block = null;
                if (t0 >= 0f && me != null && me.sc != null && him != null && him.sc != null)
                {
                    float all = Time.realtimeSinceStartup - t0 - Start;
                    if (all >= 0f)
                    {
                        phase = firstPhase + (int)(all / phaseLength);
                        if (phase >= phases) break;
                        t = all % phaseLength;
                        foreach (string b in blocks) { if (t < BlockLength(b)) { block = b; break; } t -= BlockLength(b); }
                    }
                    bool mine = phase >= 0 && (phase % 2 == 0) != server;
                    acts.performing = mine; acts.t = t; acts.block = block; acts.other = him.c;
                    if (e_source(me) != acts) me.sc.InputSource = acts;

                    if (server && block != null)
                    {
                        NetGame.Ent actor = phase % 2 == 0 ? him : me, watcher = phase % 2 == 0 ? me : him;
                        string key = phase + block;
                        if (actor.c.IsAlive && done.Add(key + "place")) { Place(actor, watcher, 4f); Say($"phase {phase} {block}: soldier {actor.id} acts"); }
                        watcher.c.Health.SetInvulnerable(2f);
                        bool stance = block == "stand" || block == "crouch" || block == "prone";
                        // his own grenade off a wall behind him would end the block early (and the copy of him with it)
                        if (stance && t >= 8.5f && t < 14f) actor.c.Health.SetInvulnerable(2f);
                        if (stance && t >= 22.3f && done.Add(key + "hit")) Harm(actor, watcher, 20f);
                        if (stance && t >= 23.2f && done.Add(key + "hit2")) Harm(actor, watcher, 20f);
                        if (block == "death")
                        {
                            if (t >= 2f && done.Add(key + "kill")) Harm(actor, watcher, 999f);
                            if (t >= 13f && done.Add(key + "kill2")) Harm(actor, watcher, 999f);
                            // back in front of the watcher once he lives again
                            if (t >= 9f && actor.c.IsAlive && done.Add(key + "again")) Place(actor, watcher, 4f);
                            if (t >= 19f && actor.c.IsAlive && done.Add(key + "again2")) Place(actor, watcher, 4f);
                        }
                        if (actor.c.IsAlive && block != "death" && t < 0.5f) actor.c.Health.Heal(100f);
                    }
                }
                yield return endOfFrame;
                if (block != null && g == NetGame.Instance)
                {
                    foreach (var e in g.Ents) if (e.sc != null) DrawnRow(rows, phase, block, t, e);
                    bool watching = !acts.performing, ownDeath = acts.performing && LR2.World.KillcamDirector.IsPlaying;
                    if ((watching || ownDeath) && Time.realtimeSinceStartup >= nextShot)
                    {
                        nextShot = Time.realtimeSinceStartup + (ownDeath ? 0.3f : 0.25f);
                        ScreenCapture.CaptureScreenshot(Path.Combine(folder, string.Format(CultureInfo.InvariantCulture, "{0}{1}_{2}_{3:00.00}.png", ownDeath ? "kc" : "p", phase, block, t)));
                        shot++;
                    }
                }
                yield return null;
                if (rows.Length > 1 << 20 && path != null) { File.AppendAllText(path, rows.ToString()); rows.Length = 0; }
            }
            if (path != null) File.AppendAllText(path, rows.ToString());
            Say("done, " + shot + " pictures");
            Application.Quit();
        }

        private static System.Reflection.FieldInfo s_looping;
        /// <summary>Kinemation's recoil is running round and round (automatic fire that nobody stopped).</summary>
        private static bool Looping(SoldierController sc)
        {
            var r = sc.RecoilAnimation;
            if (r == null) return false;
            s_looping ??= r.GetType().GetField("_isLooping", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
            return s_looping != null && (bool)s_looping.GetValue(r);
        }

        /// <summary>The server takes health as if the watcher had hit him in the chest.</summary>
        private static void Harm(NetGame.Ent actor, NetGame.Ent watcher, float amount)
        {
            if (actor.c == null || !actor.c.IsAlive) return;
            Vector3 way = (actor.c.ChestPosition - watcher.c.ChestPosition).normalized;
            var info = new DamageInfo
            {
                amount = amount, type = DamageType.Bullet, zone = HitZone.UpperTorso, attacker = watcher.c, weaponName = "Test",
                point = actor.c.ChestPosition - way * 0.15f, normal = -way, direction = way, distance = 4f, force = 40f
            };
            actor.c.Health.SetInvulnerable(0f);
            Say($"harm {amount:0} on {actor.id}: {actor.c.Health.ApplyDamage(ref info):0} taken, alive {actor.c.IsAlive}");
        }

        private static void DrawnRow(StringBuilder b, int phase, string block, float t, NetGame.Ent e)
        {
            var sc = e.sc;
            var gun = sc.ActiveFirearm;
            var ci = CultureInfo.InvariantCulture;
            Vector3 root = sc.transform.position;
            Quaternion inv = Quaternion.Inverse(Quaternion.Euler(0f, sc.Yaw, 0f));
            var mirror = sc.GetComponent<GenericBoneMirror>();
            b.Append(phase).Append('\t').Append(block).Append('\t').Append(t.ToString("0.000", ci)).Append('\t').Append(Time.frameCount).Append('\t').Append(e.id).Append('\t').Append(e.local ? "own" : "copy");
            B(b, sc.IsDead); F(b, sc.Health != null ? sc.Health.Current : 0f);
            b.Append('\t').Append(sc.ActiveItem != null ? sc.ActiveItem.DisplayName : "-").Append('\t').Append(gun != null ? gun.AmmoInMagazine : -1).Append('\t').Append(gun != null ? gun.ShotCounter : 0);
            B(b, sc.IsReloading); F(b, gun != null ? gun.ReloadProgress : 0f); B(b, sc.IsSwitchingWeapon); B(b, sc.IsStabbing); B(b, sc.IsQuickMelee); B(b, sc.IsThrowingGrenade); B(b, sc.IsAiming);
            F(b, sc.LastLeanInput); b.Append('\t').Append(sc.Movement.State).Append('\t').Append(sc.Movement.Stance);
            B(b, LR2.World.KillcamDirector.IsPlaying);
            var st = sc.Stress;
            F(b, st != null ? st.Level : 0f); F(b, st != null ? st.Winded : 0f); F(b, st != null ? st.Duck : 0f); F(b, st != null ? st.Firing : 0f);
            void P(Transform x)
            {
                Vector3 p = x != null ? inv * (x.position - root) : Vector3.zero;
                F(b, p.x); F(b, p.y); F(b, p.z);
            }
            P(mirror != null ? mirror.VisualHips : null); P(mirror != null ? mirror.VisualChest : null);
            P(mirror != null ? mirror.GetVisualBone(HumanBodyBones.Head) : null);
            P(mirror != null ? mirror.VisualRightHand : null); P(mirror != null ? mirror.VisualLeftHand : null);
            P(gun != null ? gun.transform : sc.ActiveItem != null ? sc.ActiveItem.transform : null);
            Vector3 dir = gun != null ? inv * gun.Muzzle.forward : Vector3.forward;
            F(b, Mathf.Asin(Mathf.Clamp(dir.y, -1f, 1f)) * Mathf.Rad2Deg); F(b, Mathf.Atan2(dir.x, dir.z) * Mathf.Rad2Deg);
            F(b, e.c != null ? e.c.HeadPosition.y - root.y : 0f); F(b, sc.Yaw);
            var rec = LR2.World.ExperimentTelemetryRecorder.Instance;   // the match time of the logs, to lay a replay beside these rows
            b.Append('\t').Append(rec != null ? rec.MatchNow.ToString("0.000", ci) : "-1");
            F(b, root.x); F(b, root.y); F(b, root.z);
            B(b, Looping(sc));
            b.Append('\n');
        }
    }
}
