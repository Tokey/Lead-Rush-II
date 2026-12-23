using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using LR2.AI;
using LR2.Characters;
using LR2.Combat;
using LR2.Core;
using LR2.Game;
using LR2.Net;
using LR2.Weapons;
using UnityEngine;

namespace LR2.World
{
    /// <summary>
    /// The match log in a network match. Each soldier is played on one PC and shown on the others. The PC with its hand, eyes and gun, or
    /// with its bot, writes every column of it; the others write the columns of its body as they have it: the server where it was, a
    /// client what its player saw. What a PC does not know stays empty, so the folders of two PCs fill each other's gaps.
    /// </summary>
    public partial class ExperimentTelemetryRecorder
    {
        /// <summary>Samples per second of a server that nobody looks at: its frames come as fast as the processor makes them.</summary>
        private const int NoScreenHz = 120;

        private NetLog _net;                    // null outside of network matches
        private bool _netClient, _noScreen;

        // ------------------------------------------------------------------ the way in and out
        /// <summary>A network match has a match log on this PC. A copy of the game that plays as a bot leaves that to the server, which runs
        /// on the same PC and has its soldier too.</summary>
        internal static bool WantedForNetMatch(bool botClient) => AskedOnCommandLine || (LR2Settings.RecordTelemetry && !botClient);

        internal static void EnsureForNetMatch()
        {
            if (Instance == null && NetLog.Current != null && NetLog.Current.full)
                new GameObject("[LR2 Experiment Telemetry]").AddComponent<ExperimentTelemetryRecorder>();
        }

        /// <summary>The network match of this PC is recorded, and its files are still to come.</summary>
        internal static bool HoldsNetMatch => Instance != null && Instance._net != null && Instance.Recording;

        /// <summary>A network match is over for this PC. What is not saved yet is saved now, while its soldiers still stand.</summary>
        internal static void NetMatchOver(string reason)
        {
            var r = Instance;
            if (r == null || r._net == null || r._saveStarted) return;
            r.SaveUnfinishedNow(reason);
            r._saveStarted = r._savedUnfinished = true;     // also when it was too short for files: nothing comes after it
        }

        private void JoinNetMatch()
        {
            if (MatchManager.NetRole == MatchManager.NetMatchRole.Off) return;
            _net = NetLog.Current;
            _netClient = MatchManager.NetRole == MatchManager.NetMatchRole.Client;
            _noScreen = _net != null && _net.playerId == 0;
        }

        // ------------------------------------------------------------------ who plays
        /// <summary>Who plays a soldier stands in the list of players, its body here does not tell it.</summary>
        private void ReadDriver(ActorTracker tr)
        {
            if (tr.bot != null) return;         // the bot runs here
            bool known = _net.DriverOf(tr.id, out bool ai, out tr.archetype, out tr.difficulty);
            tr.isHuman = !ai;
            tr.hidden = tr.remote && !known;
        }

        /// <summary>Players come and go while a network match runs, and on a client the own soldier can come after play has begun.</summary>
        private void FollowPlayers()
        {
            int known = _trackerList.Count;
            RefreshParticipants();
            if (_human == null && _trackerList.Count > known) HookInput();
            for (int i = 0; i < _trackerList.Count; i++)
            {
                var tr = _trackerList[i];
                if (tr.remote || tr.isHuman || tr.bot != null || tr.combatant == null) continue;
                // a bot that plays on a player's PC takes the soldier over a moment after it was made
                var bot = tr.combatant.GetComponent<BotController>();
                if (bot == null) continue;
                tr.bot = bot;
                tr.archetype = bot.Archetype;
                tr.difficulty = bot.TierIndex;
            }
        }

        // ------------------------------------------------------------------ rows
        /// <summary>A soldier that is played on another PC: its body in this frame.</summary>
        private void SampleBody(ActorTracker tr, double matchTime, double real, float dtMs)
        {
            var c = tr.combatant;
            var sc = tr.soldier;
            if (c == null || sc == null) return;
            if (tr.alive && !tr.prevAlive)
                AddEvent("RESPAWN", tr.id, 0, c.Position, sc.Yaw, sc.Pitch, 0f, 0f, 0f, HitZone.UpperTorso, "", "");
            tr.prevAlive = tr.alive;
            string weapon = tr.ItemName(sc.ActiveItem, _texts);
            if (weapon.Length > 0) tr.prevWeapon = weapon;      // the row of a hit names it
            if (tr.alive) CountStance(tr, sc);

            var move = sc.Movement;
            Vector3 vel = move != null ? move.Velocity : c.Velocity;
            var moveState = move != null ? move.State : SoldierMoveState.Idle;
            ref var s = ref _rows.ticks.Add();
            s.matchTime = matchTime;
            s.realTime = real;
            s.frame = Time.frameCount;
            s.frameDtMs = dtMs;
            s.actor = tr.index;
            s.alive = tr.alive;
            s.pos = c.Position;
            s.vel = vel;
            s.speed = new Vector2(vel.x, vel.z).magnitude;
            s.yaw = sc.Yaw;
            s.pitch = sc.Pitch;
            if (tr.alive) s.move = sc.LastMoveInput;
            s.sprinting = sc.IsSprinting;
            s.crouching = sc.IsCrouching;
            s.proning = sc.IsProning;
            s.aiming = sc.IsAiming;
            s.reloading = sc.IsReloading;
            s.weapon = tr.weaponText;
            s.hp = c.Health != null ? c.Health.Current : 0f;
            s.armor = c.Health != null ? c.Health.Armor : 0f;
            s.grounded = move == null || move.IsGrounded;
            s.sliding = moveState == SoldierMoveState.Sliding;
            s.moveState = (int)moveState;
            s.kills = c.stats.kills;
            s.deaths = c.stats.deaths;
        }

        /// <summary>The trigger was pulled on another PC, or here and the server fires for it (weapon prediction off).</summary>
        private bool FiredElsewhere(ActorTracker tr)
        {
            if (tr.remote) return true;
            var gun = _netClient ? tr.soldier.ActiveFirearm : null;
            return gun != null && gun.NetMode == LR2Firearm.NetGunMode.Suppressed;
        }

        /// <summary>Where a round came from and where it ended. What it was aimed at and how the gun kicked belong to the moment of the
        /// trigger, which has passed or was on another PC.</summary>
        private void LogShotOnly(ActorTracker tr, in ShotEvent e)
        {
            tr.shots++;
            var extra = Scratch();
            extra.Append(e.suppressed ? "supp" : "loud");
            if (e.hasEndPoint)
                extra.Append(";end=").Append(Num(e.endPoint.x, "0.00")).Append(';').Append(Num(e.endPoint.y, "0.00")).Append(';').Append(Num(e.endPoint.z, "0.00"));
            if (tr.hitFrame == Time.frameCount) extra.Append(";hit=").Append(tr.hitTargetId);
            AddEvent("SHOT", tr.id, 0, e.origin, tr.soldier.Yaw, tr.soldier.Pitch, e.hasEndPoint ? Vector3.Distance(e.origin, e.endPoint) : float.NaN, float.NaN, 0f,
                HitZone.UpperTorso, e.weaponName, extra.ToString());
            tr.hitFrame = -1;
        }

        /// <summary>Client: the server's word on a hit, and the health it leaves the victim. It comes a round trip after the round.</summary>
        internal static void NetHit(in HitEvent e, float left)
        {
            if (Instance != null && Instance._netClient) Instance.LogHit(e, left);
        }

        /// <summary>12-23: a fire took a little health (LR2Burning, once a second and soldier). The same DAMAGE_TAKEN row as fire always made: no
        /// attacker, zone LowerTorso, type Environment, gun Fire. It is not a hit and is not in the sums of Summary.</summary>
        internal static void Burnt(Combatant victim, float amount, float left)
        {
            if (Instance != null && !Instance._netClient)
                Instance.LogHit(new HitEvent { victim = victim, damage = amount, zone = HitZone.LowerTorso, type = DamageType.Environment, weaponName = "Fire", point = victim.Position, direction = Vector3.up }, left);
        }

        /// <summary>Client: the server threw a grenade for somebody. No event of the game tells it here.</summary>
        internal static void NetGrenade(in GrenadeThrownEvent e)
        {
            if (Instance != null && Instance._netClient) Instance.OnGrenadeThrown(e);
        }

        // ------------------------------------------------------------------ files
        /// <summary>The soldiers for Meta.</summary>
        private string ActorsJson()
        {
            if (_net == null) return TelemetryMeta.ActorsJson(ActorList());
            var list = new List<string>();
            foreach (var tr in _trackerList)
            {
                if (!tr.remote)
                {
                    string one = TelemetryMeta.ActorsJson(new[] { (tr.id, tr.combatant) }).Trim();
                    if (one.Length > 2 && one[0] == '[') list.Add(one.Substring(1, one.Length - 2));
                    continue;
                }
                bool bot = !tr.hidden && !tr.isHuman;
                list.Add(new NetLog.Json().Whole("id", tr.id).Text("name", tr.displayName).Raw("isHuman", tr.hidden ? null : tr.isHuman ? "true" : "false")
                    .Text("team", tr.team.ToString()).Text("archetype", bot ? tr.archetype.ToString() : null)
                    .Raw("tier", bot ? tr.difficulty.ToString(CultureInfo.InvariantCulture) : null).Flag("remote", true).ToString());
            }
            return "[" + string.Join(", ", list) + "]";
        }

        /// <summary>The names and the folder of a network match are the same on every PC but for its end, which says whose log it is.</summary>
        private void PlaceNetMatch(SaveJob j)
        {
            var net = _net.Take(j.completed) ?? throw new InvalidOperationException("the log of this network match was written before");
            j.net = net;
            j.client = _netClient;
            j.blind = _net.Blind;
            j.sessionId = 0;
            j.runId = net.session;
            j.matchIndex = net.matchNo;
            j.condTag = net.condition;
            j.label = "MULTIPLAYER";
            j.category = nameof(ExperimentLogCategory.Multiplayer);
            j.idTag = net.tag;
            j.outDir = net.dir;
            j.spareDir = net.spareDir;
            if (net.moved) j.errors.Add("the folder of the game cannot be written, saved in the user profile");
            try
            {
                _net.WriteSessionInfo(net.sessionDir);
                j.sessionLogPath = ExperimentPaths.EnsureSessionLogFile(net.sessionDir, net.session + "_" + _net.who);
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
            {
                j.sessionLogPath = "";
                Debug.LogWarning($"[LR2] No session log for the network match ({ex.GetType().Name})");
            }
            foreach (var tr in _trackerList) tr.hidden = tr.remote && (tr.hidden || _net.Hidden);
        }

        private static void WriteNet(SaveJob j)
        {
            WriteCsv(j, "NetShots", NetLog.ShotsHeader, j.net.WriteShots);
            WriteCsv(j, "NetFrames", NetLog.FramesHeader, j.net.WriteFrames);
        }

        /// <summary>A network match has another name for its Meta file: whoever looks for matches to learn from or to replay finds them by Meta_,
        /// and one PC's half of a network match is not such a match.</summary>
        private static string MetaName(SaveJob j) => (j.net != null ? "NetMeta_" : "Meta_") + j.tag + ".json";

        /// <summary>is_human, archetype and difficulty.</summary>
        private static CsvFile WriteDriver(CsvFile f, ActorTracker a, string archetype) =>
            a.hidden ? Gap(f, 3) : f.Flag(a.isHuman).Text(archetype).Whole(a.difficulty);

        private static CsvFile Gap(CsvFile f, int cells)
        {
            for (int i = 0; i < cells; i++) f.Empty();
            return f;
        }

        /// <summary>A row of Ticks for a soldier that is played on another PC.</summary>
        private static void WriteBody(CsvFile f, in TickSample r, ActorTracker a, string archetype, string team, string weapon, bool client)
        {
            f.Number(r.matchTime, 5).Whole(a.id).Text(a.displayName);
            WriteDriver(f, a, archetype).Text(team).Flag(r.alive);
            f.Number(r.pos.x, 3).Number(r.pos.y, 3).Number(r.pos.z, 3).Number(r.vel.x, 3).Number(r.vel.y, 3).Number(r.vel.z, 3).Number(r.speed, 3);
            f.Number(r.yaw, 4).Number(r.pitch, 4);
            Gap(f, 6);                              // raw_look, recoil, ang_vel
            f.Number(r.move.x, 3).Number(r.move.y, 3).Flag(r.sprinting).Flag(r.crouching).Flag(r.proning).Flag(r.aiming);
            Gap(f, 3);                              // aim_blend, lean, is_firing
            f.Flag(r.reloading).Text(weapon).Empty();   // ammo_mag
            f.Number(r.hp, 1).Number(r.armor, 1);
            Gap(f, 14);                             // has_visible_enemy to near_cover_dist, bot_goal to target_in_fov
            if (client) f.Empty(); else f.Flag(r.grounded);     // the server walks this soldier itself, a client only sets it down
            f.Flag(r.sliding).Number(r.move.x, 2).Number(r.move.y, 2);
            Gap(f, 7);                              // incoming_hit, optic to llm_last_rtt_s
            f.Whole(r.kills).Whole(r.deaths);
            Gap(f, 23);                             // crosshair_ray_dist, wall_clear, recoil_pat_dx to ui_overlay_mask
            f.Whole(r.frame).Number(r.realTime, 5).Number(r.frameDtMs, 3);
            Gap(f, 5);                              // eye, input_mask, gun_mask
            f.Whole(r.moveState);
            Gap(f, 20).EndRow();                    // ammo_reserve to bot_tier_cont
        }

        /// <summary>A row of Summary for a soldier that is played on another PC.</summary>
        private static void WriteSummaryOfBody(CsvFile f, ActorTracker a, SaveJob j)
        {
            float n = Mathf.Max(1, a.sampleCount);
            f.Whole(a.id).Text(a.displayName);
            WriteDriver(f, a, a.archetype.ToString()).Text(a.team.ToString());
            f.Whole(a.snapKills).Whole(a.snapDeaths).Whole(a.snapAssists).Whole(a.snapScore).Number((float)a.snapKills / Mathf.Max(1, a.snapDeaths), 2);
            // a client sees the others' shots without knowing that it sees all of them
            if (j.client) Gap(f, 5);
            else f.Whole(a.shots).Whole(a.hits).Number(a.shots > 0 ? 100f * a.hits / a.shots : 0f, 2).Whole(a.headshots).Number(a.hits > 0 ? 100f * a.headshots / a.hits : 0f, 2);
            Gap(f, 2);                              // avg_flick_s, avg_react_s
            f.Whole(a.strafeFlips).Number(a.crouchSamples / n, 3).Number(a.adsSamples / n, 3).Number(a.sprintSamples / n, 3);
            if (j.client) Gap(f, 2); else f.Number(a.damageDealt, 1).Number(a.damageTaken, 1);
            Gap(f, 2).Text(j.category).EndRow();    // reloads, llm_orders_received
        }
    }
}
