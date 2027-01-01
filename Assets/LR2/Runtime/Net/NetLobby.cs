using System;
using System.Collections.Generic;

namespace LR2.Net
{
    public enum NetPlayerKind : byte { Human, ServerBot, ClientBot }

    /// <summary>B320: wire message numbers. Below 32 travel reliable and in order; from 32 up travel unreliable.</summary>
    public static class NetMsg
    {
        public const byte Welcome = 1, LobbyState = 2, LobbyRequest = 3, LoadMatch = 4, Loaded = 5, Spawn = 6, Hit = 7, Respawn = 8,
                          MatchState = 9, Score = 10, Award = 11, ReturnToLobby = 12, Chat = 13, Blast = 14, Despawn = 15,
                          LobbyEdit = 16, Notice = 17, Rating = 18, Study = 19, Feed = 20, LobbyAction = 21, Order = 22,
                          World = 23, WorldAsk = 24, GrenadeBlast = 25,
                          PickupState = 26, PickupTake = 27, SpecialProj = 28;
        // Ping and Pong go both ways: a client times the server for its clock, and the server times each client for the rules
        public const byte Commands = 32, Snapshot = 33, Ping = 34, Pong = 35, Status = 36, Flight = 37;

        /// <summary>3: the server measures the pings itself, commands carry the state of the gun, a hit names its shot.
        /// 4: the lobby names the log of the match, and the state of the match says when play began.
        /// 5: the start of a match says whether the map has its blast site (LR2SiteGate); an older build does not know that part.
        /// 6: the server breaks the walls, the things and the large thing of the map (World); Loaded names its match; grenades have numbers, and
        /// the server says where they are and where they go off (Flight, GrenadeBlast).
        /// 7: the large roofs come down, and the server says which panels are gone (World, RoofGone).
        /// 8: the quick knife (F) is a button of the command, and a soldier's state says that he stabs.
        /// 9: the host's movement rules are four more match settings (smooth slide, blocked speed, stair hold, fire block).
        /// 10: a soldier's state says that he leans, left or right.
        /// 11: map 5 is Manhattan (B426); an older build reads that number as the Aim Lab.
        /// 12: special weapons (B429): the lobby's setting and the messages for cases and launched shells.
        /// 13: crossplay: a player says which maps his game has and whether it is a phone.
        /// 14: 12 and 13 in one (neither of the two sends the other's bytes, so both older builds are turned away), six more guns in the
        /// list of primaries (LR2RosterGuns), and the special weapons' numbers moved up.</summary>
        public const int Protocol = 14;
        public const int DefaultPort = 27500;
        public const int PortTries = 8;
        public const string DiscoveryMagic = "LR2NET?";
        public const string DiscoveryAnswer = "LR2NET!";
    }

    /// <summary>B320: one participant of a lobby: a person, a bot that the server runs, or a bot that plays through its
    /// own client like a person.</summary>
    public sealed class NetPlayer
    {
        public int id;
        public NetPlayerKind kind;
        public string name = "Operator";
        /// <summary>0 lets the server place the player (free-for-all, or the smaller team); 1 Alpha; 2 Bravo.</summary>
        public byte team;
        public bool ready;
        public bool isHost;
        public bool loaded;
        /// <summary>-1 takes the game's default.</summary>
        public int weapon = -1, scope = -1;
        public int difficulty = 2;
        public byte archetype, subtype;
        /// <summary>A person's slot that the AI plays on that person's own PC (a client bot, or a bot round of the Turing test).</summary>
        public bool pilot;
        /// <summary>May change the lobby without being the server (a server without a player of its own names one).</summary>
        public bool admin;
        /// <summary>The Turing test: 0 a player, 1 the playtester, 2 the proctor (see NetRoles).</summary>
        public byte role;
        public NetCondition condition = new NetCondition();
        /// <summary>The round trip as the server measured it, in ms.</summary>
        public int pingMs;
        /// <summary>As the player's own PC counted it: shown, never used by a rule.</summary>
        public float lossPercent;

        /// <summary>Host only: the transport's number for this player's connection, or -1.</summary>
        [NonSerialized] public int peer = -1;
        /// <summary>Plays on a phone. The player's own game says so: shown, never used by a rule.</summary>
        public bool phone;
        /// <summary>One bit for each map his game can load (a bot: all of them).</summary>
        public int maps = -1;

        public void Write(NetWriter w, bool hidePilot = false)
        {
            w.I32(id); w.Byte((byte)kind); w.String(name); w.Byte(team);
            w.Byte((byte)((ready ? 1 : 0) | (isHost ? 2 : 0) | (loaded ? 4 : 0) | (pilot && !hidePilot ? 8 : 0) | (admin ? 16 : 0) | ((role & 3) << 5) | (phone ? 128 : 0)));
            w.I32(maps);
            w.SByte((sbyte)weapon); w.SByte((sbyte)scope); w.Byte((byte)difficulty); w.Byte(archetype); w.Byte(subtype);
            condition.Write(w);
            w.U16((ushort)Math.Max(0, Math.Min(65535, pingMs))); w.F32(lossPercent);
        }

        public static NetPlayer Read(ref NetReader r)
        {
            var p = new NetPlayer();
            p.id = r.I32(); p.kind = (NetPlayerKind)r.Byte(); p.name = r.String(); p.team = r.Byte();
            byte f = r.Byte();
            p.ready = (f & 1) != 0; p.isHost = (f & 2) != 0; p.loaded = (f & 4) != 0; p.pilot = (f & 8) != 0;
            p.admin = (f & 16) != 0; p.role = (byte)((f >> 5) & 3); p.phone = (f & 128) != 0;
            p.maps = r.I32();
            p.weapon = r.SByte(); p.scope = r.SByte(); p.difficulty = r.Byte(); p.archetype = r.Byte(); p.subtype = r.Byte();
            p.condition.Read(ref r);
            p.pingMs = r.U16(); p.lossPercent = r.F32();
            return p;
        }
    }

    /// <summary>B320: everything the host has set up: the map, the rules, who plays, each player's network condition and
    /// every network setting. The host owns it and sends the whole of it after each change.</summary>
    public sealed class NetLobby
    {
        public string serverName = "Lead Rush II";
        /// <summary>The name of the logs of all matches until this server closes, the same on every PC (NetLog), and the number of the
        /// match in it, from 1. The server sets both.</summary>
        public string logSession = "";
        public int matchNo;
        public int mapIndex;
        /// <summary>The maps of the server's own build, one bit each.</summary>
        public int hostMaps = -1;
        /// <summary>0 duel, 1 free-for-all, 2 team deathmatch (the values of GameModeType).</summary>
        public byte mode = 2;
        public int scoreLimit = 30;
        public float timeLimitSeconds = 600f;
        public float respawnDelay = 3f;
        public float countdownSeconds = 5f;
        public int maxHumans = 12;
        public bool inMatch;
        /// <summary>B329: walls, props, drums, dumpsters and lamps break in this match, and the server alone says what does
        /// (LR2.World.NetWorld). The server sets it when it starts a match.</summary>
        public bool walls;
        /// <summary>The map of this match has its large thing that comes down once (LR2.World.LR2Levolution); only with walls.</summary>
        public bool bigThings;
        /// <summary>B429: 0 Off, 1 Pickups, 2 Loadout, 3 Both (LR2.Game.SpecialWeaponMode).</summary>
        public byte specialWeapons = (byte)LR2.Game.SpecialWeaponMode.Pickups;
        /// <summary>What the match really plays with: a Turing test compares people and bots with the standard guns only.</summary>
        public int SpecialMode => turing ? 0 : specialWeapons;
        public string preset = "Modern shooter";
        public NetSettings settings = new NetSettings();
        public readonly List<NetPlayer> players = new List<NetPlayer>();
        /// <summary>Hides who is a bot, the pings and the conditions from everyone but the host.</summary>
        public bool blind;
        /// <summary>The Turing test for two PCs is running: rounds follow the host's schedule.</summary>
        public bool turing;
        public int round, rounds = 6;
        /// <summary>The Turing test: every round lasts this long.</summary>
        public float roundSeconds = 120f;
        /// <summary>The order of person and bot rounds (NetStudyOrder), and the text of a custom order ("PBBP").</summary>
        public byte order;
        public string orderText = "PBBPBP";
        /// <summary>The pause after the answers, or the proctor starts each round by hand.</summary>
        public float breakSeconds = 8f;
        public bool manualNext;
        public bool askConfidence = true;
        /// <summary>The playtester is told the truth after each answer.</summary>
        public bool reveal;
        /// <summary>How long the playtester may take to answer; 0 waits for the answer.</summary>
        public float answerSeconds;
        /// <summary>NetStudyPhase, seconds left of a pause, and the truth of the round just played when it is revealed
        /// (0 not told, 1 a person, 2 a bot).</summary>
        public byte phase, phaseLeft, lastTruth;
        public string notice = "";
        public int version;
        /// <summary>The phone that hosts is in the background: shown on the others' match screen.</summary>
        public bool hostPaused;
        /// <summary>Host only: the line about a map that was changed for somebody, and the change it speaks of.</summary>
        [NonSerialized] public string fitNotice;
        [NonSerialized] public int fitFrom, fitTo;

        public const int MaxPlayers = 12;

        public NetPlayer Find(int id)
        {
            for (int i = 0; i < players.Count; i++) if (players[i].id == id) return players[i];
            return null;
        }

        public int Humans
        {
            get { int n = 0; foreach (var p in players) if (p.kind != NetPlayerKind.ServerBot) n++; return n; }
        }

        public bool IsTeamMode => mode == 2;

        public void Write(NetWriter w, bool scrubSecrets = false)
        {
            w.I32(version); w.String(serverName); w.String(logSession); w.U16((ushort)matchNo); w.Byte((byte)mapIndex); w.I32(hostMaps); w.Byte(mode); w.U16((ushort)scoreLimit);
            w.F32(timeLimitSeconds); w.F32(respawnDelay); w.F32(countdownSeconds); w.Byte((byte)maxHumans);
            w.Byte((byte)((inMatch ? 1 : 0) | (blind ? 2 : 0) | (turing ? 4 : 0) | (walls ? 8 : 0) | (bigThings ? 16 : 0) | ((specialWeapons & 3) << 5) | (hostPaused ? 128 : 0)));
            w.Byte((byte)round); w.Byte((byte)rounds);
            w.F32(roundSeconds);
            w.Byte(scrubSecrets ? (byte)2 : order);
            w.String(scrubSecrets ? "" : (orderText ?? ""));
            w.F32(breakSeconds);
            w.Byte((byte)((manualNext ? 1 : 0) | (askConfidence ? 2 : 0) | (reveal ? 4 : 0)));
            w.F32(answerSeconds); w.Byte(phase); w.Byte(phaseLeft); w.Byte(lastTruth);
            w.String(preset); w.String(settings.Serialize()); w.String(notice);
            w.Byte((byte)players.Count);
            foreach (var p in players) p.Write(w, hidePilot: scrubSecrets);
        }

        public void Read(ref NetReader r)
        {
            version = r.I32(); serverName = r.String(); logSession = r.String(); matchNo = r.U16(); mapIndex = r.Byte(); hostMaps = r.I32(); mode = r.Byte(); scoreLimit = r.U16();
            timeLimitSeconds = r.F32(); respawnDelay = r.F32(); countdownSeconds = r.F32(); maxHumans = r.Byte();
            byte f = r.Byte();
            inMatch = (f & 1) != 0; blind = (f & 2) != 0; turing = (f & 4) != 0 && LR2.Core.LR2Edition.Research; // the public build has no Turing test
            walls = (f & 8) != 0;
            bigThings = (f & 16) != 0;
            specialWeapons = (byte)((f >> 5) & 3);
            hostPaused = (f & 128) != 0;
            round = r.Byte(); rounds = r.Byte();
            roundSeconds = r.F32(); order = r.Byte(); orderText = r.String(); breakSeconds = r.F32();
            byte sf = r.Byte();
            manualNext = (sf & 1) != 0; askConfidence = (sf & 2) != 0; reveal = (sf & 4) != 0;
            answerSeconds = r.F32(); phase = r.Byte(); phaseLeft = r.Byte(); lastTruth = r.Byte();
            preset = r.String(); settings.Apply(r.String()); notice = r.String();
            int n = r.Byte();
            players.Clear();
            for (int i = 0; i < n && r.Ok; i++) players.Add(NetPlayer.Read(ref r));
        }
    }

    /// <summary>B320: a server found on the local network.</summary>
    public sealed class NetServerInfo
    {
        public string address;
        public int port;
        public string name, map, version;
        public int players, maxPlayers;
        public bool inMatch;
        public double lastSeen;
        /// <summary>Why this game cannot be joined, or null.</summary>
        public string problem;
    }
}
