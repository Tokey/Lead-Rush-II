using System.Collections;
using System.Globalization;
using System.IO;
using System.Text;
using LR2.Characters;
using LR2.Combat;
using LR2.Core;
using LR2.Game;
using LR2.Weapons;
using UnityEngine;

namespace LR2.Net
{
    /// <summary>
    /// B421: <c>-lr2NetAnim folder</c> on both PCs of a scripted match of two players. First the joining player and then the host acts a fixed script
    /// (lean, knife, grenade, reload, slide, crouch, prone, fire, roll) 4 m in front of the other. Each PC writes one row per soldier and frame to
    /// <c>anim_server.tsv</c> / <c>anim_client.tsv</c> and the watcher saves pictures, so that a soldier and his copy can be laid side by side.
    /// </summary>
    internal static partial class NetAnimTest
    {
        private const float Start = 3f, Length = 54f;

        /// <summary>Plays one soldier: the performer by the script, the watcher stands and looks at him.</summary>
        private sealed class Acts : ISoldierInputSource
        {
            public bool performing;
            public float t;              // seconds into the phase
            public Combatant other;
            private float _last = -1f, _yaw, _roll = -1f;
            private bool _yawSet, _fell, _rolled;

            private bool Passed(float at) => _last < at && t >= at;

            public void GetInput(SoldierController soldier, ref SoldierInput input)
            {
                input = SoldierInput.Empty;
                input.absoluteLook = true;
                float toOther = _yaw;
                if (other != null)
                {
                    Vector3 to = other.Position - soldier.transform.position;
                    if (to.sqrMagnitude > 0.5f) toOther = Mathf.Atan2(to.x, to.z) * Mathf.Rad2Deg;
                }
                if (!performing || t < 5.5f) { _yaw = toOther; _yawSet = false; _fell = _rolled = false; _roll = -1f; }
                else if (!_yawSet) { _yawSet = true; _yaw = toOther + 90f; }
                input.aimYaw = performing && t >= 8.6f && t < 10f ? toOther + 180f : _yaw;   // the grenade goes away from the watcher
                if (!performing) { _last = t; return; }

                if (t >= 1f && t < 2.5f) input.lean = -1f;
                if (t >= 3.5f && t < 5f || t >= 35.6f && t < 36.8f) input.lean = 1f;
                if (Passed(6f)) input.melee = true;
                if (Passed(9f)) input.grenade = true;
                input.fire = t >= 12f && t < 12.4f || t >= 17f && t < 21f || t >= 26f && t < 26.3f || t >= 30f && t < 30.3f || t >= 40f && t < 40.4f || t >= 47.5f && t < 47.8f;
                if (Passed(13.5f) || Passed(21.5f) || Passed(26.5f) || Passed(30.5f) || Passed(48.8f)) input.reload = true;
                if (Passed(27.3f)) input.melee = true;                     // the knife breaks off the reload
                if (t >= 31.2f && t < 32.6f) { input.move = new Vector2(0f, 1f); input.sprint = true; }   // and so does a sprint
                if (Passed(32.2f)) input.slide = true;
                if (Passed(34.5f) || Passed(37.2f)) input.crouch = true;
                if (Passed(38.5f) || Passed(41.5f)) input.prone = true;
                if (t >= 43f && t < 46.5f)
                {
                    // the server lifts him at 43.8: a crouch as he comes down with speed is a roll
                    input.move = new Vector2(0f, 1f); input.sprint = true;
                    bool air = soldier.Movement.State == SoldierMoveState.InAir;
                    if (air) _fell = true;
                    else if (_fell && !_rolled) { _rolled = true; input.crouch = true; }
                }
                _last = t;   // at 48.4 the server lifts him again: the heavy landing breaks the reload off
            }
        }

        public static IEnumerator Run(string folder)
        {
            string blocks = LR2RunFlags.Text("-lr2NetAnimBlocks", null);
            return blocks != null ? RunBlocks(folder, blocks.Split(',')) : RunScript(folder);
        }

        private static IEnumerator RunScript(string folder)
        {
            Directory.CreateDirectory(folder);
            var acts = new Acts();
            var rows = new StringBuilder(1 << 22);
            rows.AppendLine("phase\tt\tframe\tid\twho\tlean\theadSide\theadUp\tchestSide\tstab\tquick\tslot\titem\tthrowing\treloading\trprog\tempty\tmag\tstate\tstance\trollAge\tshots\tmuzPitch\tmuzYaw\tmuzX\tmuzY\tmuzZ\tswitching\tgrenades");
            float t0 = -1f, nextShot = 0f;
            int placed = -1, lifted = -1, dropped = -1, shot = 0;
            bool server = false;
            string path = null;
            while (NetGame.Instance != null)
            {
                var g = NetGame.Instance;
                var mm = MatchManager.Instance;
                server = g.IsServer;
                if (path == null) path = Path.Combine(folder, server ? "anim_server.tsv" : "anim_client.tsv");
                NetGame.Ent me = g.LocalEnt, him = null;
                foreach (var e in g.Ents) if (!e.local) him = e;
                if (t0 < 0f && mm != null && mm.State == MatchState.Playing && me != null && me.ready && him != null && him.ready) t0 = Time.realtimeSinceStartup;
                if (t0 >= 0f && me != null && me.sc != null && him != null && him.sc != null)
                {
                    float all = Time.realtimeSinceStartup - t0 - Start;
                    int phase = all < 0f ? -1 : (int)(all / Length);
                    if (phase >= 2) break;
                    float t = all - Mathf.Max(0, phase) * Length;
                    bool mine = phase >= 0 && (phase == 0) != server;
                    acts.performing = mine; acts.t = t; acts.other = him.c;
                    if (e_source(me) != acts) me.sc.InputSource = acts;

                    if (server && phase >= 0)
                    {
                        NetGame.Ent actor = phase == 0 ? him : me, watcher = phase == 0 ? me : him;
                        if (placed != phase) { placed = phase; Place(actor, watcher, 4f); Say($"phase {phase}: soldier {actor.id} acts"); }
                        if (lifted != phase && t >= 43.8f)
                        {
                            lifted = phase;
                            Lift(actor.sc.Movement, 3.6f);
                        }
                        if (dropped != phase && t >= 48.4f)
                        {
                            dropped = phase;
                            Lift(actor.sc.Movement, 4.5f);
                        }
                    }

                    if (phase >= 0)
                    {
                        foreach (var e in g.Ents) if (e.sc != null) Row(rows, phase, t, e);
                        // the watcher's pictures of the other
                        if (!mine && Time.realtimeSinceStartup >= nextShot)
                        {
                            nextShot = Time.realtimeSinceStartup + 0.2f;
                            ScreenCapture.CaptureScreenshot(Path.Combine(folder, string.Format(CultureInfo.InvariantCulture, "p{0}_{1:00.00}.png", phase, t)));
                            shot++;
                        }
                    }
                }
                yield return null;
                if (rows.Length > 1 << 20 && path != null) { File.AppendAllText(path, rows.ToString()); rows.Length = 0; }
            }
            if (path != null) File.AppendAllText(path, rows.ToString());
            Say("done, " + shot + " pictures");
            Application.Quit();
        }

        private static ISoldierInputSource e_source(NetGame.Ent e) => e.sc.InputSource;

        /// <summary>Up, with the speed he has: he comes down running (a roll) or with a reload in his hands.</summary>
        private static void Lift(SoldierMovement mv, float up) => mv.PlaceKeepingState(mv.transform.position + Vector3.up * up, mv.SimVelocity);

        /// <summary>Puts the actor in front of the watcher where the line to him and both sides are free.</summary>
        private static void Place(NetGame.Ent actor, NetGame.Ent watcher, float far)
        {
            Vector3 from = watcher.sc.transform.position, up = Vector3.up * 1.0f, best = Vector3.forward;
            float most = -1f;
            for (int i = 0; i < 24; i++)
            {
                Vector3 way = Quaternion.Euler(0f, 15f * i, 0f) * Vector3.forward, side = Vector3.Cross(Vector3.up, way);
                float free = Free(from + up, way, 8f);
                if (free < far + 0.6f) continue;
                Vector3 at = from + up + way * far;
                float score = Mathf.Min(Free(at, side, 12f), 12f) + Mathf.Min(Free(at, -side, 12f), 6f) * 0.3f;
                if (score > most) { most = score; best = way; }
            }
            float yaw = Mathf.Atan2(-best.x, -best.z) * Mathf.Rad2Deg;
            actor.sc.Teleport(from + best * far, yaw);
            Say($"placed, free to the side {most:0.0} m");
        }

        private static float Free(Vector3 from, Vector3 way, float most) =>
            Physics.SphereCast(from, 0.35f, way, out var hit, most, LR2Layers.EnvironmentMask, QueryTriggerInteraction.Ignore) ? hit.distance : most;

        private static void Row(StringBuilder b, int phase, float t, NetGame.Ent e)
        {
            var sc = e.sc;
            var gun = sc.ActiveFirearm;
            var root = sc.transform;
            Quaternion inv = Quaternion.Inverse(Quaternion.Euler(0f, sc.Yaw, 0f));
            Vector3 head = e.c != null ? inv * (e.c.HeadPosition - root.position) : Vector3.zero;
            var mirror = sc.GetComponent<GenericBoneMirror>();
            float chest = mirror != null && mirror.VisualChest != null ? (inv * (mirror.VisualChest.position - root.position)).x : 0f;
            Vector3 dir = gun != null ? inv * gun.Muzzle.forward : Vector3.forward, at = gun != null ? inv * (gun.Muzzle.position - root.position) : Vector3.zero;
            var ci = CultureInfo.InvariantCulture;
            b.Append(phase).Append('\t').Append(t.ToString("0.000", ci)).Append('\t').Append(Time.frameCount).Append('\t').Append(e.id).Append('\t').Append(e.local ? "own" : "copy");
            F(b, sc.LastLeanInput); F(b, head.x); F(b, head.y); F(b, chest);
            B(b, sc.IsStabbing); B(b, sc.IsQuickMelee); b.Append('\t').Append(sc.ActiveSlot).Append('\t').Append(sc.ActiveItem != null ? sc.ActiveItem.DisplayName : "-");
            B(b, sc.IsThrowingGrenade); B(b, sc.IsReloading); F(b, gun != null ? gun.ReloadProgress : 0f); B(b, gun != null && gun.IsReloading && gun.ReloadBoltAt < 1.5f);
            b.Append('\t').Append(gun != null ? gun.AmmoInMagazine : -1).Append('\t').Append(sc.Movement.State).Append('\t').Append(sc.Movement.Stance);
            F(b, sc.Movement.RollAge); b.Append('\t').Append(gun != null ? gun.ShotCounter : 0);
            F(b, -Mathf.Asin(Mathf.Clamp(dir.y, -1f, 1f)) * -Mathf.Rad2Deg); F(b, Mathf.Atan2(dir.x, dir.z) * Mathf.Rad2Deg);
            F(b, at.x); F(b, at.y); F(b, at.z); B(b, sc.IsSwitchingWeapon); b.Append('\t').Append(sc.GrenadesLeft).Append('\n');
        }

        private static void F(StringBuilder b, float v) => b.Append('\t').Append(v.ToString("0.###", CultureInfo.InvariantCulture));
        private static void B(StringBuilder b, bool v) => b.Append('\t').Append(v ? '1' : '0');
        private static void Say(string what) => Debug.Log("[LR2] net anim test: " + what);
    }
}
