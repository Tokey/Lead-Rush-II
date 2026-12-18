// B320: the game side of a network match. NetSession carries bytes and the lobby; this file and its partials turn a
// running match into messages and back: who exists, where they are, what they shot, who was hit, the score, the clock.
// The server decides everything that matters; a client predicts its own soldier and shows everyone else a little late.
using System;
using System.Collections.Generic;
using LR2.AI;
using LR2.Characters;
using LR2.Combat;
using LR2.Core;
using LR2.Game;
using LR2.Weapons;
using UnityEngine;

namespace LR2.Net
{
    [DefaultExecutionOrder(-150)]
    public sealed partial class NetGame : MonoBehaviour
    {
        public static NetGame Instance { get; private set; }

        /// <summary>One soldier of the match on this PC.</summary>
        public sealed class Ent
        {
            public int id;
            public NetPlayer player;
            public Combatant c;
            public SoldierController sc;
            public SoldierMovement mv;
            public Health hp;
            public CharacterController cc;
            public bool local;        // this PC's own soldier (camera and controls)
            public bool remoteHuman;  // server: moved by commands from another PC
            public bool ready;        // guns and drive mode are set (the soldier has initialised)
            public int shotNo;        // shots shown so far (server counts, clients follow)

            // ---- server, remote player
            public CommandQueue queue;
            public DelayLine<NetCommand> intake;
            public DelayLine<ShotReport> shotIntake;
            public NetCommandInput cmdInput;
            public List<NetCommand> steps;
            public float idle;
            public AdaptiveDelayController atd;
            public float incomingDelayMs, outgoingDelayMs;
            public DelayLine<byte[]> outLine;
            public uint shotSeqSeen;
            public bool shotCtx;
            public double shotViewTime;
            public bool shotExtrapolated;
            public int claimVictim = -1;
            public double lastCommandAt;
            public double lastOrderAt;   // B322: squad orders from this player (at most two a second)
            public bool interacting;
            public float atdWanted;
            public uint recvSeq;
            public bool recvAny;
            public bool starved;
            public double lastStepAt;     // when a command of this player was last spent
            public double idlePlaying;    // seconds stepped with no input while alive in a running match
            public float shotTokens = 3f; // rate gate for reported shots
            public double shotTokensAt;
            public int pelletBudget;      // further pellets of the last accepted shot

            // ---- client, someone else's soldier
            public TimedRing<RepState> ring;
            public NetReplicaInput repInput;
            public Vector3 shownPos;
            public bool shownValid;
            public bool extrapolating;
            public ushort lastFlags;
            public bool fxInit;           // the shot counter was taken from the first snapshot
            public double lastHitTime;    // server time of the newest Hit message for this soldier

            // ---- both
            public NetDelayedInput delayed;
            public float lagMs;       // the lag the techniques use for this player
            public double spawnedAt;
        }

        /// <summary>What a snapshot says about one soldier.</summary>
        public struct RepState
        {
            public Vector3 pos, vel;
            public float yaw, pitch;
            public Vector2 move;
            public ushort flags;
            public float health, armor;
        }

        public struct ShotReport
        {
            public uint seq;
            public double viewTime;
            public byte flags; // 1 view was extrapolated, 2 suppressed, 4 aiming
            public Vector3 origin, direction;
            public int victim;  // what the shooter's own PC hit (-1 nothing)
            public byte zone;
            public byte pellet, pellets, slot;
        }

        // snapshot flag bits
        public const ushort FAlive = 1, FAiming = 2, FSprint = 4, FReloading = 8, FThrowing = 16, FProtected = 32;
        private const int StateShift = 6, StanceShift = 9, SlotShift = 11; // 3 bits, 2 bits, 2 bits

        private NetSession _s;
        private MatchManager _mm;
        private bool _server;
        private readonly Dictionary<int, Ent> _byId = new Dictionary<int, Ent>();
        private readonly Dictionary<Combatant, Ent> _byCombatant = new Dictionary<Combatant, Ent>();
        private readonly List<Ent> _ents = new List<Ent>();
        private double _startedAt;
        private bool _matchRunning;

        public NetSettings S => _s.Lobby.settings;
        public NetSession Session => _s;
        public bool IsServer => _server;
        public IReadOnlyList<Ent> Ents => _ents;
        /// <summary>This frame's time on the server's clock (on a client: the estimate of it).</summary>
        public double FrameTime { get; private set; }
        public float MeasuredLossPercent { get; private set; }
        public Ent LocalEnt { get; private set; }

        public Ent Find(int id) => _byId.TryGetValue(id, out var e) ? e : null;
        public Ent Find(Combatant c) => c != null && _byCombatant.TryGetValue(c, out var e) ? e : null;

        // ================================================================ start and stop
        /// <summary>Called before the map loads. Sets the rules the match scene reads when it starts.</summary>
        public static void Prepare(NetSession s)
        {
            Shutdown();
            var go = new GameObject("[LR2 NetGame]");
            DontDestroyOnLoad(go);
            var g = go.AddComponent<NetGame>();
            go.AddComponent<NetGameLate>();
            g._s = s;
            g._server = s.Role == NetRole.Host;
            Instance = g;
            NetConsole.Ensure();
            NetHud.Ensure();
            NetStudyPanel.Ensure();

            var L = s.Lobby;
            var ms = ScriptableObject.CreateInstance<MatchSettings>();
            ms.mode = L.mode == 0 ? GameModeType.Duel : L.mode == 1 ? GameModeType.FreeForAll : GameModeType.TeamDeathmatch;
            ms.displayName = L.mode == 0 ? "1V1 DUEL" : L.mode == 1 ? "FREE FOR ALL" : "TEAM DEATHMATCH";
            ms.description = "Network match on " + L.serverName + ".";
            // a round of the Turing test always runs its full time: no score ends it early
            ms.scoreLimit = L.turing ? 9999 : Mathf.Max(1, L.scoreLimit);
            ms.timeLimitSeconds = L.turing ? Mathf.Max(10f, L.roundSeconds) : Mathf.Max(30f, L.timeLimitSeconds);
            ms.countdownSeconds = Mathf.Max(0f, L.countdownSeconds);
            ms.respawnDelay = Mathf.Max(0f, L.respawnDelay);
            ms.spawnOrbs = false;
            ms.friendlyBots = 0;
            ms.enemyBots = 0;
            LR2Session.PendingSettings = ms;
            SkirmishSetup.Active = false;
            SkirmishSetup.PlayerSpectates = false;

            MatchManager.NetRole = g._server ? MatchManager.NetMatchRole.Server : MatchManager.NetMatchRole.Client;
            MatchManager.NetTeamMode = L.IsTeamMode;
            MatchManager.NetNoSuddenDeath = L.turing;
            MatchManager.NetSpawnAll = g.OnMatchStart;
            MatchManager.NetQuit = g.Quit;
            MatchManager.NetRestart = g.Restart;
            Health.NetClient = !g._server;
            SoldierController.NetGrenadesFromServer = !g._server;
            if (g._server)
            {
                Health.NetDamageApplied = g.ServerDamage;
                Health.NetShieldBlocked = g.ServerShield;
                Health.NetDamageScale = g.ServerDamageScale;
                Ballistics.NetBeforeTrace = g.BeforeTrace;
                Ballistics.NetAfterTrace = g.AfterTrace;
                MatchManager.NetRespawned = g.ServerRespawned;
                MatchManager.NetAwarded = g.ServerAwarded;
                MatchManager.NetMedalled = g.ServerMedalled;
                MatchManager.NetStateChanged = g.ServerStateChanged;
                MatchManager.NetHoldCountdown = g.ServerHoldCountdown;
                LR2Melee.NetBeforeStrike = g.BeforeStrike;
                LR2.AI.SquadOrders.NetBroadcast = g.ServerOrderBroadcast;
                LR2Melee.NetAfterStrike = g.AfterStrike;
                GameEvents.ShotFired += g.ServerShotFired;
                GameEvents.GrenadeThrown += g.ServerGrenade;
                GameEvents.Killed += g.ServerKilled;
            }
            else
            {
                Health.NetPredictedHit = g.ClientPredictedHit;
                Ballistics.NetBeforeTrace = g.ClientBeforeTrace;
                Ballistics.NetHoldBlood = g.ClientHoldBlood;
                LR2.AI.SquadOrders.NetSend = g.ClientSendOrder;
                LR2Firearm.NetShotFired = g.ClientShotFired;
            }
            g.OnSettingsChanged();
        }

        public static void Shutdown()
        {
            var g = Instance;
            Instance = null;
            MatchManager.NetRole = MatchManager.NetMatchRole.Off;
            MatchManager.NetSpawnAll = null;
            MatchManager.NetQuit = null;
            MatchManager.NetRestart = null;
            MatchManager.NetRespawned = null;
            MatchManager.NetAwarded = null;
            MatchManager.NetMedalled = null;
            MatchManager.NetStateChanged = null;
            MatchManager.NetHoldCountdown = null;
            MatchManager.NetNoSuddenDeath = false;
            LR2.World.KillcamDirector.NetDisabled = false;
            Health.NetClient = false;
            Health.NetFriendlyFire = null;
            Health.NetDamageApplied = null;
            Health.NetShieldBlocked = null;
            Health.NetDamageScale = null;
            Health.NetPredictedHit = null;
            Ballistics.NetBeforeTrace = null;
            Ballistics.NetAfterTrace = null;
            Ballistics.NetHoldBlood = null;
            LR2Melee.NetBeforeStrike = null;
            LR2Melee.NetAfterStrike = null;
            LR2Melee.NetStrikeMask = 0;
            LR2.AI.SquadOrders.NetSend = null;
            LR2.AI.SquadOrders.NetBroadcast = null;
            Ballistics.TraceMask = LR2Layers.BulletMask;
            LR2Firearm.NetShotFired = null;
            LR2Firearm.NetConcealEffects = false;
            SoldierController.NetGrenadesFromServer = false;
            if (g == null) return;
            GameEvents.ShotFired -= g.ServerShotFired;
            GameEvents.GrenadeThrown -= g.ServerGrenade;
            GameEvents.Killed -= g.ServerKilled;
            g._rewind.Clear();
            g.CloseLog();
            if (g._frameCapSet) Application.targetFrameRate = g._frameCapBefore;
            Destroy(g.gameObject);
        }

        private void Quit()
        {
            if (_s == null) return;
            if (_server) _s.ReturnToLobby();
            else _s.Leave();
        }

        private void Restart()
        {
            if (_server && _s != null && !_s.Lobby.turing) _s.StartMatch(); // the test starts its own rounds
        }

        private bool _frameCapSet;
        private int _frameCapBefore;

        /// <summary>The lobby's settings changed (also in the middle of a match): everything that depends on them follows.</summary>
        public void OnSettingsChanged()
        {
            if (_s == null) return;
            var st = S;
            Health.NetFriendlyFire = st.friendlyFire;
            LR2Firearm.NetConcealEffects = st.concealGunEffects;
            LR2.World.KillcamDirector.NetDisabled = !st.killcam;
            if (!LR2RunFlags.IsAutomatedRun || st.frameRateCap > 0)
            {
                if (st.frameRateCap > 0)
                {
                    if (!_frameCapSet) { _frameCapSet = true; _frameCapBefore = Application.targetFrameRate; }
                    Application.targetFrameRate = st.frameRateCap;
                }
                else if (_frameCapSet) { _frameCapSet = false; Application.targetFrameRate = _frameCapBefore; }
            }
            foreach (var e in _ents)
            {
                // a client gets new player records with every lobby update: follow the new one
                var p = _s.Lobby.Find(e.id);
                if (p != null) e.player = p;
                if (e.ready) Configure(e);
            }
        }

        // ================================================================ the match scene started
        private void OnMatchStart(MatchManager mm)
        {
            _mm = mm;
            _byId.Clear(); _byCombatant.Clear(); _ents.Clear();
            LocalEnt = null;
            _rewind.Clear();
            _startedAt = NetTime.Now;
            _matchRunning = true;
            ResetClient();
            ResetServer();
            _s.AttachGame(OnMessage);
            if (_server)
            {
                foreach (var p in _s.Lobby.players) ServerSpawn(p);
                OpenLog();
            }
            else
            {
                var w = _s.Begin(NetMsg.Loaded);
                _s.SendToServer(w, true);
            }
            Debug.Log("[LR2] B320 net: match scene started as " + (_server ? "server" : "client") + ", " + _ents.Count + " soldiers.");
        }

        private static TeamId TeamOf(NetPlayer p, bool teamMode) => !teamMode ? TeamId.None : p.team == 2 ? TeamId.Bravo : TeamId.Alpha;

        /// <summary>Makes the soldier for a lobby player on this PC.</summary>
        private Ent MakeEnt(NetPlayer p, Vector3 pos, float yaw)
        {
            if (_mm == null || p == null || _byId.ContainsKey(p.id)) return null;
            bool human = p.kind != NetPlayerKind.ServerBot;
            bool local = p.id == _s.LocalId && !_s.Dedicated;
            bool aiHere = _server && p.kind == NetPlayerKind.ServerBot;
            var team = TeamOf(p, _s.Lobby.IsTeamMode);
            var c = _mm.SpawnNetParticipant(p.id, p.name, team, local, aiHere, human, pos, yaw,
                Mathf.Clamp(p.difficulty, 0, 5), (BotArchetype)Mathf.Clamp(p.archetype, 0, 3), (HumanBotSubtype)Mathf.Clamp(p.subtype, 0, 2));
            if (c == null) return null;
            var e = new Ent
            {
                id = p.id, player = p, c = c, local = local, spawnedAt = NetTime.Now,
                sc = c.GetComponent<SoldierController>(), mv = c.GetComponent<SoldierMovement>(), hp = c.GetComponent<Health>(),
                cc = c.GetComponent<CharacterController>()
            };
            if (e.sc != null)
            {
                if (p.weapon >= 0) e.sc.PrimaryWeaponOverride = p.weapon;
                if (p.scope >= 0) e.sc.PrimaryScopeOverride = p.scope;
            }
            if (_server)
            {
                e.remoteHuman = human && !local;
                if (e.remoteHuman)
                {
                    e.queue = new CommandQueue();
                    e.intake = new DelayLine<NetCommand>();
                    e.shotIntake = new DelayLine<ShotReport>();
                    e.cmdInput = new NetCommandInput();
                    e.steps = new List<NetCommand>(8);
                    e.atd = new AdaptiveDelayController();
                    e.outLine = new DelayLine<byte[]>();
                    if (e.sc != null) e.sc.InputSource = e.cmdInput; // before the soldier's Start picks the (disabled) bot AI
                }
                _rewind.Add(c);
            }
            else if (!local)
            {
                e.ring = new TimedRing<RepState>(64);
                e.repInput = new NetReplicaInput { yaw = yaw };
                if (e.sc != null) e.sc.InputSource = e.repInput;
            }
            if (local)
            {
                LocalEnt = e;
                var fallback = GameObject.Find("FallbackCamera");
                if (fallback != null) Destroy(fallback);
            }
            _byId[p.id] = e;
            _byCombatant[c] = e;
            _ents.Add(e);
            return e;
        }

        private void RemoveEnt(int id)
        {
            if (!_byId.TryGetValue(id, out var e)) return;
            _byId.Remove(id);
            if (e.c != null) _byCombatant.Remove(e.c);
            _ents.Remove(e);
            if (e.local && e.sc != null) e.sc.InputConsumed -= OnLocalInput;
            if (LocalEnt == e) LocalEnt = null;
            _rewind.Remove(e.c);
            if (_mm != null && e.c != null) _mm.NetRemoveParticipant(e.c);
        }

        /// <summary>Guns and drive mode for this soldier. Runs when the soldier has initialised, and again when settings change.</summary>
        private void Configure(Ent e)
        {
            if (e.sc == null || !e.sc.IsInitialized) return;
            var st = S;
            LR2Firearm.NetGunMode mode;
            bool aimOverride = false;
            if (_server && e.local) { mode = LR2Firearm.NetGunMode.Local; UpdatePilot(e); }
            else if (_server)
            {
                // a remote player's gun: with weapon prediction the owner's PC reports each shot; without it the server
                // pulls the trigger from the command
                mode = e.remoteHuman && st.predictWeapon ? LR2Firearm.NetGunMode.Puppet : LR2Firearm.NetGunMode.Local;
                aimOverride = e.remoteHuman && !st.predictWeapon;
                if (e.remoteHuman && e.mv != null)
                {
                    e.mv.SetDrive(SoldierMovement.Drive.Commands);
                    e.mv.CommandStepper = _ => StepCommands(e);
                }
            }
            else if (e.local)
            {
                mode = st.predictWeapon ? LR2Firearm.NetGunMode.Predicted : LR2Firearm.NetGunMode.Suppressed;
                if (!e.ready) e.sc.InputConsumed += OnLocalInput;
                UpdatePilot(e);
                if (e.mv != null)
                {
                    var want = st.predictMovement ? SoldierMovement.Drive.Frame : SoldierMovement.Drive.External;
                    if (e.mv.DriveMode != want) { e.mv.SetDrive(want); ResetPrediction(); }
                }
            }
            else
            {
                mode = LR2Firearm.NetGunMode.Puppet;
                if (e.mv != null && e.mv.DriveMode != SoldierMovement.Drive.External)
                {
                    e.mv.SetDrive(SoldierMovement.Drive.External);
                    if (e.cc != null) e.cc.enabled = true; // other players stay solid for this PC's own soldier
                }
            }
            foreach (var item in e.sc.Items)
                if (item is LR2Firearm gun)
                {
                    gun.NetMode = mode;
                    if (!aimOverride) gun.NetAimOverride = false;
                }
            e.ready = true;
        }

        /// <summary>A bot client, or a person's slot the host marked for the AI (a bot round of the two-PC Turing test):
        /// the bot AI plays this PC's own soldier, and the screen shows it playing.</summary>
        private void UpdatePilot(Ent e)
        {
            if (!e.local || e.c == null || _mm == null) return;
            bool want = _s.BotClient || e.player.pilot;
            if (want == e.c.IsAiPiloted) return;
            if (want)
                _mm.NetMakeAiPilot(e.c, Mathf.Clamp(e.player.difficulty, 0, 5), (BotArchetype)Mathf.Clamp(e.player.archetype, 0, 3),
                    (HumanBotSubtype)Mathf.Clamp(e.player.subtype, 0, 2));
            else _mm.NetEndAiPilot(e.c);
            e.delayed = null; // the input source changed; the delay wrapper is rebuilt around the new one
        }

        // ================================================================ per frame
        private void Update()
        {
            if (_s == null || !_matchRunning || _mm == null) return;
            double now = NetTime.Now;
            for (int i = 0; i < _ents.Count; i++)
            {
                var e = _ents[i];
                if (!e.ready && e.sc != null && e.sc.IsInitialized) Configure(e);
                e.lagMs = LagOf(e);
            }
            if (_server) ServerUpdate(now);
            else ClientUpdate(now);
        }

        /// <summary>After animation and movement (see <see cref="NetGameLate"/>).</summary>
        internal void LateTick()
        {
            if (_s == null || !_matchRunning || _mm == null) return;
            if (_server) ServerLate();
            else ClientLate();
        }

        /// <summary>The lag the techniques use for a player, by the lobby's measure (round trip or one way).</summary>
        // ================================================================ control assistance (server and the shooter's own PC)
        private static readonly RaycastHit[] AssistHits = new RaycastHit[32];
        /// <summary>Bullets that bullet magnetism bent onto a target.</summary>
        public int ShotsBent { get; private set; }

        /// <summary>Who gets control assistance against whom: everyone, or only the one with more lag than the target.</summary>
        private bool AssistAllowed(Ent shooter, Ent target) =>
            S.assistAppliesTo == NetAppliesTo.Everyone || shooter.lagMs > target.lagMs + 1f;

        /// <summary>The nearest hit box or wall on a line that is not the soldier's own body. False when the line is free.</summary>
        private static bool FirstOnLine(Ent who, Vector3 origin, Vector3 direction, float range, int mask, out Hitbox box)
        {
            box = null;
            int n = Physics.RaycastNonAlloc(origin, direction, AssistHits, range, mask, QueryTriggerInteraction.Ignore);
            float best = float.MaxValue; bool any = false;
            for (int i = 0; i < n; i++)
            {
                var col = AssistHits[i].collider;
                if (col == null || AssistHits[i].distance >= best) continue;
                var hb = col.GetComponent<Hitbox>();
                if (hb != null && hb.Combatant == who.c) continue;
                best = AssistHits[i].distance; box = hb; any = true;
            }
            return any;
        }

        /// <summary>
        /// Bullet magnetism: a shot that misses, but passes a hostile soldier's chest or head within the angle the shooter's
        /// lag allows, is turned onto that point. A shot that is on a target already stays as it is. With
        /// <paramref name="rewound"/> the points are those of the rewound bodies.
        /// </summary>
        private bool Magnetize(Ent shooter, Vector3 origin, ref Vector3 direction, float range, bool rewound)
        {
            var st = S;
            if (!st.magnetism || shooter == null || shooter.c == null) return false;
            float max = Mathf.Min(st.magnetismMaxDeg, TimeWarpRules.PerLag(st.magnetismDegPer100, shooter.lagMs, st.scalingFloorMs));
            if (max < 0.01f) return false;
            if (FirstOnLine(shooter, origin, direction, range, Ballistics.TraceMask, out var on) && on != null && on.Owner != null &&
                on.Owner.IsAlive && on.Combatant != null && TeamUtil.AreHostile(shooter.c, on.Combatant)) return false;
            float bestAngle = max; Vector3 bestDir = default; bool found = false;
            for (int i = 0; i < _ents.Count; i++)
            {
                var t = _ents[i];
                if (t == shooter || t.c == null || !t.c.IsAlive || !TeamUtil.AreHostile(shooter.c, t.c) || !AssistAllowed(shooter, t)) continue;
                Vector3 head = t.c.HeadPosition, chest = t.c.ChestPosition;
                if (rewound)
                {
                    var body = _rewind.Body(t.c);
                    if (body == null || !body.PosedPoint(HitZone.Head, out head) || !body.PosedPoint(HitZone.UpperTorso, out chest)) continue;
                }
                for (int k = 0; k < 2; k++)
                {
                    Vector3 to = (k == 0 ? chest : head) - origin;
                    float d = to.magnitude;
                    if (d < 0.5f || d > range) continue;
                    float angle = Vector3.Angle(direction, to);
                    if (angle > bestAngle) continue;
                    if (Physics.Linecast(origin, origin + to, LR2Layers.VisionMask, QueryTriggerInteraction.Ignore)) continue;
                    bestAngle = angle; bestDir = to / d; found = true;
                }
            }
            if (!found) return false;
            direction = bestDir;
            ShotsBent++;
            return true;
        }

        private float LagOf(Ent e)
        {
            if (e.player == null || e.player.kind == NetPlayerKind.ServerBot) return 0f;
            float ping = e.player.pingMs;
            if (e.player.isHost) ping = 0f;
            return S.lagMeasure == NetLagMeasure.OneWay ? ping * 0.5f : ping;
        }

        private static ushort FlagsOf(Ent e)
        {
            ushort f = 0;
            if (e.c != null && e.c.IsAlive) f |= FAlive;
            var sc = e.sc;
            if (sc != null)
            {
                if (sc.IsAiming) f |= FAiming;
                if (sc.IsSprinting) f |= FSprint;
                if (sc.IsReloading) f |= FReloading;
                if (sc.IsThrowingGrenade) f |= FThrowing;
                f |= (ushort)((sc.ActiveSlot & 3) << SlotShift);
            }
            if (e.hp != null && e.hp.IsInvulnerable) f |= FProtected;
            if (e.mv != null)
            {
                f |= (ushort)(((int)e.mv.State & 7) << StateShift);
                f |= (ushort)(((int)e.mv.Stance & 3) << StanceShift);
            }
            return f;
        }

        // ================================================================ messages
        private void OnMessage(NetPlayer from, byte msg, ref NetReader r)
        {
            if (!_matchRunning || _mm == null) return;
            if (_server) ServerMessage(from, msg, ref r);
            else ClientMessage(msg, ref r);
        }

        private void OnDestroy()
        {
            if (Instance == this) Instance = null;
        }
    }

    /// <summary>Runs the network code's late step after animation, movement and the camera rigs.</summary>
    [DefaultExecutionOrder(10045)]
    public sealed class NetGameLate : MonoBehaviour
    {
        private void LateUpdate()
        {
            if (NetGame.Instance != null) NetGame.Instance.LateTick();
        }
    }
}
