using System;
using System.Collections.Generic;
using System.Text;
using LR2.AI.LLM;

namespace LR2.UI.Chat
{
    public enum ChatCause { Bullet, Blast, Knife, Barrel, Other }

    /// <summary>One line that was sent, with the times behind it (for the checks).</summary>
    public struct ChatOut
    {
        public int from, to;            // place in the lobby; to = -1: nobody in particular
        public string text;
        public bool team, cut;
        public ChatKind kind;
        public ChatSit sit;
        public double noticed, start, sent;
        public float speed;
    }

    /// <summary>What a session remembers from match to match, so that it does not tell the same things again.</summary>
    public sealed class ChatMemory
    {
        public int match;
        public string lastMap = "", lastWinner = "";
        public readonly HashSet<string> lastTags = new HashSet<string>(StringComparer.Ordinal);
        public readonly Dictionary<int, int> lineIn = new Dictionary<int, int>();
    }

    public sealed class ChatRules
    {
        public ChatTone tone = ChatTone.Lobby;
        public bool teams;
        /// <summary>The score is the number of kills (deathmatch, free for all); otherwise nothing is said about the score.</summary>
        public bool killScore = true;
        public int scoreLimit;
        public float timeLimit, respawnSeconds = 3f, countdown = 5f;
        public string map = "";
    }

    /// <summary>
    /// Who writes what and when in the text chat. No Unity in here, no global random numbers, and time comes from outside, so the test in
    /// Tools/chattest runs the same code over the event lists of recorded matches.
    /// <para>An event gives the people it concerns a reason to write. Most let it pass. Whoever takes it needs a moment to notice, needs his
    /// hands (dead, nobody around for some seconds, before the start, after the end) and then the time for every letter; a respawn or a hit
    /// cuts the line short. How many lines a lobby writes a minute is fixed by its size, whatever the number of kills: <see cref="Want"/>.</para>
    /// </summary>
    public sealed class ChatEngine
    {
        private sealed class Player
        {
            public int id, team;
            public string tag, gun = "";
            public string[] nicks;
            public bool human, alive = true, saidLag, saidCheat, saidEz;
            public ChatPerson p;
            public MindRandom r;
            public double spawnedAt, respawnAt, busyAt = -99, shotAt = -99, sentAt = -99, bigAt = -99, tiltAt;
            public int kills, deaths, streak, inARow;
            public int lastKiller = -1;
            public float tilt;
            public int[] by, hits;          // killed by whom how often; hits on whom in this life
            public float[] grudge;
            public readonly double[] spotAt = new double[3];
            public readonly float[] spotX = new float[3], spotZ = new float[3];
            public int spots;
            public bool camper;
            public double camperAt = -99;
            // what he wants to write
            public ChatSit sit;
            public int about, depth;
            public double from, until;
            public float weight, metres;
            public int number, hitCount, livedFor;
            public ChatFact facts;
            public string gunThen = "";
            // what he is writing
            public string text;
            public ChatLine line;
            public double start, done, noticed;
            public bool toTeam;
            public ChatSit writes;
            public string call;                                                       // a plan in two words, waiting for free hands
        }

        private enum Phase { Before, Running, Over }

        private readonly ChatRules _rules;
        private readonly ChatMemory _memory;
        private readonly MindRandom _r;
        private readonly List<Player> _all = new List<Player>(16);
        private readonly HashSet<string> _said = new HashSet<string>(StringComparer.Ordinal);
        private readonly HashSet<int> _used = new HashSet<int>();
        private readonly StringBuilder _b = new StringBuilder(96), _b2 = new StringBuilder(96);
        private readonly List<ChatLine> _fits = new List<ChatLine>(64);
        private Phase _phase = Phase.Before;
        private double _now, _startsAt, _began, _ended, _lastSent = -30, _nextCall, _heatAt, _wishAt, _nextScoreTalk;
        private float _heat, _wish;
        private int _blood, _writers, _walls, _ggs;
        private string _fell = "";
        private bool _wallsTold, _named, _rain, _night;
        public Action<ChatOut> Sent;

        public ChatEngine(int seed, ChatRules rules, ChatMemory memory)
        {
            _r = new MindRandom(seed);
            _rules = rules;
            _memory = memory ?? new ChatMemory();
            _memory.match++;
            ChatLines.Read();
        }

        // ------------------------------------------------------------------ the lobby
        /// <summary>One player; a person gets no chat person, nothing is ever written in his name. Returns his place.</summary>
        public int Add(string gamertag, int team, bool human)
        {
            var own = new MindRandom(MindRandom.Combine((int)(_r.Next() * 1e7f), _all.Count + 1));
            var p = new Player { id = _all.Count, tag = gamertag ?? "", team = team, human = human, r = own, p = ChatPerson.Draw(own), nicks = Array.Empty<string>(), about = -1 };
            _all.Add(p);
            if (!human) _writers++;
            _named = false;
            foreach (var q in _all)
            {
                Array.Resize(ref q.by, _all.Count);
                Array.Resize(ref q.hits, _all.Count);
                Array.Resize(ref q.grudge, _all.Count);
            }
            return p.id;
        }

        /// <summary>He left the match: nothing more is written in his name.</summary>
        public void Leave(int id)
        {
            var p = _all[id];
            if (p.human) return;
            p.human = true;
            p.text = null;
            p.sit = ChatSit.None;
            _writers--;
        }

        public ChatPerson PersonOf(int id) => _all[id].human ? null : _all[id].p;
        public int Count => _all.Count;

        private void Name()
        {
            if (_named) return;
            _named = true;
            var tags = new string[_all.Count];
            for (int i = 0; i < tags.Length; i++) tags[i] = _all[i].tag;
            var nicks = ChatNames.ForLobby(tags);
            for (int i = 0; i < nicks.Length; i++) _all[i].nicks = nicks[i];
        }

        // ------------------------------------------------------------------ what happens in the match
        /// <summary>The countdown begins.</summary>
        public void Lobby(double t)
        {
            Tick(t);
            Name();
            _startsAt = t + _rules.countdown;
            foreach (var p in _all)
            {
                if (p.human || !p.r.Chance(Math.Min(0.6f, 0.13f * p.p.talk + 0.02f))) continue;
                bool again = _memory.match > 1 && p.r.Chance(0.35f);
                Wish(p, again ? ChatSit.LobbyAgain : ChatSit.Lobby, Other(p, true), 1f, t + p.r.Range(0.4f, Math.Max(0.5f, _rules.countdown - 1.5f)), _startsAt);
            }
        }

        /// <summary>The fight begins.</summary>
        public void Begin(double t)
        {
            Tick(t);
            Name();
            if (_phase != Phase.Before) return;
            _phase = Phase.Running;
            _began = t;
            _nextScoreTalk = t + 60;
            // a lobby in which nobody at all writes is rare: 5.8 of 10 do (CONDA)
            Player loud = null;
            foreach (var p in _all)
            {
                p.spawnedAt = t;
                Interrupt(p, t, 0.6f);
                p.sit = ChatSit.None;
                if (!p.human && (loud == null || p.p.talk > loud.p.talk)) loud = p;
            }
            if (loud != null && loud.p.talk < 1.2f) loud.p.talk = loud.r.Range(1.2f, 2.2f);
        }

        public void Weather(bool rain, bool night) { _rain = rain; _night = night; }

        /// <summary>He fights right now: he shoots, is shot at, or sees somebody.</summary>
        public void Busy(double t, int id, bool shoots = false)
        {
            var p = _all[id];
            p.busyAt = t;
            if (shoots) p.shotAt = t;
            if (p.text != null && p.alive && _phase == Phase.Running) Interrupt(p, t, 0f);
        }

        public void Hit(double t, int attacker, int victim)
        {
            if (attacker < 0 || victim < 0 || attacker == victim) return;
            _all[attacker].hits[victim]++;
            Busy(t, attacker);
            Busy(t, victim);
        }

        public void Respawn(double t, int id)
        {
            var p = _all[id];
            if (p.alive) return;
            Tick(t);
            p.alive = true;
            p.spawnedAt = t;
            Array.Clear(p.hits, 0, p.hits.Length);
            Interrupt(p, t, 1.2f);
        }

        public void Kill(double t, int killer, int victim, string gun, bool head, bool wall, ChatCause cause, float metres, float x, float z)
        {
            Tick(t);
            if (_phase == Phase.Over || victim < 0) return;
            Name();
            var v = _all[victim];
            var k = killer >= 0 ? _all[killer] : null;
            float lived = (float)(t - v.spawnedAt);
            int hadStreak = v.streak;
            v.alive = false;
            v.respawnAt = t + _rules.respawnSeconds;
            v.deaths++;
            v.streak = 0;
            v.spots = 0;
            v.camper = false;
            if (v.sit != ChatSit.None && v.sit < ChatSit.ReInsult) v.sit = ChatSit.None;      // what he wanted to say about his last kill is old now
            var facts = Around();
            if (head) facts |= ChatFact.Head;
            if (wall) facts |= ChatFact.Wall;
            if (cause == ChatCause.Blast) facts |= ChatFact.Nade;
            if (cause == ChatCause.Knife) facts |= ChatFact.Knife;
            if (cause == ChatCause.Bullet && metres > 35f) facts |= ChatFact.Far;
            if (cause == ChatCause.Bullet && metres < 4f) facts |= ChatFact.Close;
            bool fresh = lived < 3f && t - _began > 5;
            if (fresh) facts |= ChatFact.Spawn;

            if (k == null || k == v)
            {
                if (cause == ChatCause.Blast || cause == ChatCause.Barrel) Offer(v, cause == ChatCause.Barrel ? ChatSit.KilledDrum : ChatSit.OwnFault, -1, 1.2f, t, 5f, facts, metres, 0, lived);
                return;
            }
            bool mate = _rules.teams && k.team == v.team;
            if (!mate) { k.kills++; k.streak++; }
            if (cause == ChatCause.Bullet && !string.IsNullOrEmpty(gun)) k.gun = gun;
            v.by[killer]++;
            v.inARow = v.lastKiller == killer ? v.inARow + 1 : 1;
            bool even = k.lastKiller == victim;
            v.lastKiller = killer;
            Spot(k, t, x, z);

            // the anger of the loser and the relief of the winner
            Cool(v, t);
            Cool(k, t);
            v.tilt = Math.Min(1f, v.tilt + (0.05f + 0.06f * Math.Min(4, v.inARow - 1) + (fresh ? 0.12f : 0f) + (cause == ChatCause.Blast ? 0.03f : 0f) + (wall ? 0.04f : 0f)) * (0.5f + v.p.temper));
            k.tilt *= 0.72f;
            v.grudge[killer] = Math.Min(1f, v.grudge[killer] + 0.12f + (fresh ? 0.1f : 0f));

            // the loser
            var sit = ChatSit.Killed;
            float w = 0.8f;
            if (mate) { sit = ChatSit.TeamBlame; w = 2f; }
            else if (fresh && v.r.Chance(0.55f)) { sit = ChatSit.KilledSpawn; w = 1.5f; }
            else if (cause == ChatCause.Knife && v.r.Chance(0.8f)) { sit = ChatSit.KilledKnife; w = 1.4f; }
            else if (cause == ChatCause.Blast && v.r.Chance(0.6f)) { sit = ChatSit.KilledNade; w = 1.2f; }
            else if (hadStreak >= 4 && v.r.Chance(0.5f)) { sit = ChatSit.StreakLost; w = 1.3f; }
            else if (k.camper && t - k.camperAt < 20 && v.r.Chance(0.55f)) { sit = ChatSit.Camp; w = 1.6f; }
            else if (v.tilt > 0.4f && (head || wall || k.streak >= 5 || v.inARow >= 3) && v.r.Chance(0.12f + 0.2f * v.tilt)) { sit = ChatSit.Cheat; w = 1.5f; }
            else if (wall && v.r.Chance(0.6f)) { sit = ChatSit.KilledWall; w = 1.2f; }
            else if (v.inARow >= 2 && v.by[killer] >= 3 && v.r.Chance(0.4f)) { sit = ChatSit.KilledAgain; w = 1.4f; }
            else if (metres > 35f && cause == ChatCause.Bullet && v.r.Chance(0.4f)) sit = ChatSit.KilledFar;
            else if (metres < 4f && cause == ChatCause.Bullet && v.r.Chance(0.25f)) sit = ChatSit.KilledClose;
            else if (head && v.r.Chance(0.3f)) { sit = ChatSit.KilledHead; w = 1f; }
            else if (_rules.teams && v.tilt > 0.35f && v.r.Chance(0.3f)) { sit = ChatSit.TeamBlame; w = 1.2f; }
            else if (_rules.teams && v.r.Chance(0.1f)) sit = ChatSit.TeamCall;
            else if (v.r.Chance(0.06f)) sit = ChatSit.Idle;
            int number = sit == ChatSit.StreakLost ? hadStreak : k.streak;
            Offer(v, sit, killer, w * (0.45f + 1.5f * v.tilt), t, 5f, facts, metres, number, lived);

            // the winner
            _blood++;
            if (!mate)
            {
                sit = ChatSit.Kill;
                w = 0.35f + 0.5f * k.p.brag;
                if (_blood == 1) { sit = ChatSit.FirstBlood; w = 1.6f; }
                else if (even && k.by[victim] >= 2 && k.r.Chance(0.55f)) { sit = ChatSit.Revenge; w = 1f + k.grudge[victim]; }
                else if (hadStreak >= 5 && k.r.Chance(0.6f)) { sit = ChatSit.StoppedStreak; w = 1.1f; }
                else if (k.streak >= 5 && k.r.Chance(0.4f)) { sit = ChatSit.Streak; w = 1.1f; }
                else if (cause == ChatCause.Knife) { sit = ChatSit.KillKnife; w = 1.3f; }
                else if (cause == ChatCause.Blast && k.r.Chance(0.6f)) { sit = ChatSit.KillNade; w = 0.9f; }
                else if (wall && k.r.Chance(0.6f)) { sit = ChatSit.KillWall; w = 0.9f; }
                else if (v.by[killer] >= 3 && v.inARow >= 2 && k.r.Chance(0.4f)) { sit = ChatSit.KillAgain; w = 0.9f; }
                else if (head && k.r.Chance(0.35f)) sit = ChatSit.KillHead;
                Offer(k, sit, victim, w + 0.4f * k.grudge[victim], t, 8f, facts, metres, k.streak, lived);
            }

            // somebody who watches: only a few, and only people who sit there dead themselves
            foreach (var o in _all)
                if (o != k && o != v && !o.human && !o.alive && (v.inARow >= 3 || k.streak >= 6) && o.r.Chance(0.25f))
                    Offer(o, ChatSit.Watch, k.streak >= 6 ? killer : victim, 0.3f, t, 3f, facts, 0f, k.streak, 0f);
            ScoreTalk(t, v);
        }

        /// <summary>The one large thing of each map that can come down (LR2Levolution), in the words of a player; "" where none is known, and
        /// then the lines name nothing.</summary>
        public static string LargeThingOn(string map)
        {
            if (map == null) return "";
            if (map.Contains("Foundry")) return "chimney";
            if (map.Contains("Manhattan")) return "tower";
            if (map.Contains("Jungle")) return "bridge";
            if (map.Contains("Desert")) return "water tower";
            if (map.Contains("Deadsector") || map.Contains("Saltworks")) return "crane";
            return map.Contains("TestRange") ? "water tower" : "";
        }

        /// <summary>A plan of the LLM commander of this team. One bot of the team calls it in two or three words when he has free hands, at most
        /// once a minute and never in the same words again. <paramref name="speaker"/>: a bot that plans for himself, or -1.</summary>
        public void Call(double t, int team, int speaker, string plan, ChatCall.Order order)
        {
            if (_phase != Phase.Running || _rules.tone == ChatTone.Off || !_rules.teams || t < _nextCall) return;
            string say = null;
            foreach (string w in ChatCall.From(plan, order, speaker >= 0))
                if (!_said.Contains(Key(w))) { say = w; break; }
            if (say == null) return;
            Player best = null;
            float most = 0f;
            foreach (var p in _all)
            {
                if (p.human || p.team != team || speaker >= 0 && p.id != speaker || p.text != null) continue;
                float w = (0.3f + p.p.talk) * (Hands(p, t) >= 0.5f ? 4f : 1f) * p.r.Range(0.5f, 1f);
                if (w > most) { most = w; best = p; }
            }
            if (best == null || !Wish(best, ChatSit.Plan, -1, 4f, t + best.r.Range(0.4f, 1.2f), t + 8)) return;
            best.call = say;
            _nextCall = t + 8;                          // the minute begins when it is really written
        }

        /// <summary>Something large came down (the chimney). Everybody saw or heard it.</summary>
        public void BigFall(double t)
        {
            Tick(t);
            _fell = LargeThingOn(_rules.map);
            foreach (var p in _all)
                if (!p.human && p.r.Chance(Math.Min(0.75f, 0.12f + 0.3f * p.p.talk)))
                    Wish(p, ChatSit.Fall, -1, 5f, t + p.r.Range(0.8f, 2.5f), t + 9);
        }

        /// <summary>A piece of a wall fell.</summary>
        public void WallFell() => _walls++;

        private void ScoreTalk(double t, Player v)
        {
            if (!_rules.killScore || t < _nextScoreTalk || v.human) return;
            float left = _rules.timeLimit > 0f ? (float)(_rules.timeLimit - (t - _began)) : 999f;
            int top = 0, second = 0, own = Score(v);
            foreach (int s in Scores()) { if (s > top) { second = top; top = s; } else if (s > second) second = s; }
            float done = Math.Max(_rules.scoreLimit > 0 ? top / (float)_rules.scoreLimit : 0f, _rules.timeLimit > 0f ? 1f - left / _rules.timeLimit : 0f);
            ChatSit sit;
            if (left < 14f && left > 3f) sit = ChatSit.LastSeconds;
            else if (done > 0.8f && top - second <= 2 && own >= second) sit = ChatSit.Close;
            else if (done > 0.6f && top - own >= Math.Max(6, top / 3)) sit = ChatSit.Behind;
            else if (done > 0.6f && own == top && top - second >= Math.Max(5, top / 4)) sit = ChatSit.Ahead;
            else
            {
                if (!_wallsTold && _walls >= 25 && v.r.Chance(0.05f)) { _wallsTold = true; Offer(v, ChatSit.WallGone, -1, 1.2f, t, 6f, Around(), 0f, 0, 0f); }
                return;
            }
            if (!v.r.Chance(0.35f)) return;
            _nextScoreTalk = t + 45;
            Offer(v, sit, -1, 1.6f, t, 6f, Around(), 0f, 0, 0f);
        }

        private readonly Dictionary<int, int> _teamKills = new Dictionary<int, int>();

        private IEnumerable<int> Scores()
        {
            if (!_rules.teams) { foreach (var p in _all) yield return p.kills; yield break; }
            _teamKills.Clear();
            foreach (var p in _all) { _teamKills.TryGetValue(p.team, out int s); _teamKills[p.team] = s + p.kills; }
            foreach (var s in _teamKills.Values) yield return s;
        }

        private int Score(Player p)
        {
            if (!_rules.teams) return p.kills;
            int s = 0;
            foreach (var q in _all) if (q.team == p.team) s += q.kills;
            return s;
        }

        /// <summary>The match is over. <paramref name="winner"/>: place of the winner in a free for all, or -1.</summary>
        public void End(double t, int winner, int winnerTeam, bool draw)
        {
            Tick(t);
            if (_phase == Phase.Over) return;
            _phase = Phase.Over;
            _ended = t;
            int best = -1, second = -1, bestId = -1;
            foreach (var p in _all) if (p.kills > best) { best = p.kills; bestId = p.id; }
            foreach (var p in _all) if (p.id != bestId && p.kills > second) second = p.kills;
            int star = winner >= 0 ? winner : bestId;
            foreach (var p in _all)
            {
                p.alive = true;
                p.sit = ChatSit.None;
                if (p.human) continue;
                bool won = !draw && (_rules.teams ? p.team == winnerTeam : p.id == winner);
                if (!p.r.Chance(Math.Min(0.85f, 0.16f + 0.34f * p.p.talk))) continue;
                var sit = _rules.teams ? (won ? ChatSit.EndTeamWin : ChatSit.EndTeamLose) : won ? ChatSit.EndWin : ChatSit.EndLose;
                if (!won && best - second <= 2 && !_rules.teams && p.kills == second && p.r.Chance(0.7f)) sit = ChatSit.EndTight;
                else if (!won && !_rules.teams && Last(p) && p.r.Chance(0.4f)) sit = ChatSit.EndLast;
                int about = star != p.id && !Mates(p, star) ? star : -1;
                Wish(p, sit, about, 3f, t + 0.7 + p.r.LogNormal(2.2f, 0.7f, 0.3f, 12f), t + 25);
            }
            foreach (var p in _all)
                if (!p.human && p.r.Chance(Math.Min(0.6f, 0.03f + 0.16f * p.p.talk)))
                    p.bigAt = t + p.r.Range(9f, 22f);          // and later: one more?
            _memory.lastMap = _rules.map;
            _memory.lastTags.Clear();
            foreach (var p in _all) if (!p.human) _memory.lastTags.Add(p.tag);
            _memory.lastWinner = !_rules.teams && winner >= 0 ? _all[winner].tag : "";
        }

        private bool Mates(Player p, int other) => _rules.teams && other >= 0 && _all[other].team == p.team;
        private bool Last(Player p) { foreach (var q in _all) if (q != p && q.kills <= p.kills) return false; return _all.Count > 2; }
        private bool First(Player p) { foreach (var q in _all) if (q != p && q.kills >= p.kills) return false; return p.kills > 0; }

        // ------------------------------------------------------------------ a person writes
        /// <summary>A person wrote something. Whoever has time may answer.</summary>
        public void PersonSaid(double t, int id, string text, bool team)
        {
            Tick(t);
            if (string.IsNullOrWhiteSpace(text)) return;
            Name();
            string low = " " + text.ToLowerInvariant().Trim() + " ";
            var kind = Understand(low);
            int to = -1;
            foreach (var p in _all)
                foreach (string n in p.nicks)
                    if (p.id != id && low.Contains(" " + n)) to = p.id;
            var me = _all[id];
            if (to < 0 && (kind == ChatKind.Insult || kind == ChatKind.Cheat || kind == ChatKind.Camp || kind == ChatKind.Challenge || kind == ChatKind.Praise)) to = me.lastKiller;
            if (to < 0 && (kind == ChatKind.Brag || kind == ChatKind.Ez))
                foreach (var p in _all) if (p.lastKiller == id && (to < 0 || p.respawnAt > _all[to].respawnAt)) to = p.id;
            if (kind == ChatKind.Lag) me.saidLag = true;
            if (kind == ChatKind.Cheat) me.saidCheat = true;
            if (kind == ChatKind.Ez) me.saidEz = true;
            _lastSent = t;
            Answers(t, id, to, kind, text.Length, team, 0, true);
        }

        private static readonly (ChatKind, string)[] Words =
        {
            (ChatKind.GG, " gg| ggs| good game| wp "), (ChatKind.Ez, " ez| easy | 2ez"),
            (ChatKind.Challenge, "1v1| 1 v 1"), (ChatKind.Camp, "camp| tent "), (ChatKind.Cheat, "cheat|hack|aimbot|wallh| walls |report| sus |aimlock"),
            (ChatKind.Lag, " lag| ping |desync|server"), (ChatKind.Help, " help|cover me|need backup|backup |assist me"),
            (ChatKind.Sorry, " sorry| sry | my bad | mb "), (ChatKind.Praise, "nice |good shot| ns | gj |well played|good one|cracked"),
            (ChatKind.Insult, "trash|noob| bot |garbage|you suck|u suck|loser|clown| bad |skill issue|f*ck|fuck|sh*t |shit|stfu|shut up| cry |get good|git gud| l "),
            (ChatKind.Greet, " hi | hey| hello| yo | sup | gl | glhf| whats up"), (ChatKind.Laugh, " lol| lmao| haha| xd | lmfao"),
            (ChatKind.After, "one more|rematch"), (ChatKind.Bye, " gn | bye | gtg | cya "), (ChatKind.Brag, " sit | sit down| owned|destroyed| get rekt| clapped"),
            (ChatKind.Question, "?| why | how | what | who | where ")
        };

        public static ChatKind Understand(string low)
        {
            foreach (var (kind, words) in Words)
                foreach (string w in words.Split('|'))
                    if (low.Contains(w)) return kind;
            return ChatKind.Talk;
        }

        // ------------------------------------------------------------------ reasons to write
        /// <summary>Lines a minute that this lobby starts by itself in the fight, answers not counted.</summary>
        private float Want
        {
            get
            {
                float w = 1.05f + 0.013f * _writers;
                double sinceHeat = _now - _heatAt;
                float heat = (float)(_heat * Math.Exp(-sinceHeat / 35.0));
                return w * (1f + 0.7f * Math.Min(1f, heat));
            }
        }

        /// <summary>An event in the fight gives him a reason. How likely he takes it depends on all the other reasons of the last minute, so a
        /// lobby with many kills does not write more than a quiet one.</summary>
        private void Offer(Player p, ChatSit sit, int about, float w, double t, float keep, ChatFact facts, float metres, int number, float lived)
        {
            if (p.human || _phase != Phase.Running || _rules.tone == ChatTone.Off) return;
            w *= p.p.talk;
            _wish = (float)(_wish * Math.Exp(-(t - _wishAt) / 60.0)) + w;
            _wishAt = t;
            float rest = (float)Math.Min(1.0, (t - p.sentAt) / 25.0);
            float chance = w * rest * Want / Math.Max(_wish, _writers * 1.3f) * 1.75f;
            if (!p.r.Chance(Math.Min(0.8f, chance))) return;
            double from = t + p.r.LogNormal(0.55f, 0.35f, 0.3f, 1.6f);
            if (!Wish(p, sit, about, w, from, t + keep)) return;
            p.facts = facts;
            p.metres = metres;
            p.number = number;
            p.hitCount = about >= 0 ? p.hits[about] : 0;
            p.livedFor = Math.Max(1, (int)Math.Round(lived));
            p.gunThen = about >= 0 ? _all[about].gun : "";
            if (p.hitCount >= 3) p.facts |= ChatFact.Hits;
            if (t - p.shotAt < 3) p.facts |= ChatFact.Shot | (p.hitCount == 0 ? ChatFact.Missed : 0);
            else if (!p.alive) p.facts |= ChatFact.Unaware;
        }

        private bool Wish(Player p, ChatSit sit, int about, float weight, double from, double until)
        {
            if (p.human || p.text != null || _rules.tone == ChatTone.Off) return false;
            if (p.sit != ChatSit.None && p.weight > weight && p.until > _now) return false;
            p.sit = sit;
            p.about = about;
            p.weight = weight;
            p.from = from;
            p.until = until;
            p.depth = 0;
            p.facts = Around();
            p.metres = 0f;
            p.number = p.hitCount = 0;
            p.livedFor = 1;
            p.gunThen = about >= 0 ? _all[about].gun : "";
            return true;
        }

        private ChatFact Around() =>
            (_rules.teams ? ChatFact.Team : ChatFact.Ffa) | (_rain ? ChatFact.Rain : 0) | (_night ? ChatFact.Night : 0);

        private static void Cool(Player p, double t)
        {
            p.tilt *= (float)Math.Exp(-(t - p.tiltAt) / 80.0);
            p.tiltAt = t;
        }

        private static void Spot(Player k, double t, float x, float z)
        {
            int n = k.spotAt.Length;
            for (int i = n - 1; i > 0; i--) { k.spotAt[i] = k.spotAt[i - 1]; k.spotX[i] = k.spotX[i - 1]; k.spotZ[i] = k.spotZ[i - 1]; }
            k.spotAt[0] = t; k.spotX[0] = x; k.spotZ[0] = z;
            k.spots = Math.Min(n, k.spots + 1);
            bool same = k.spots == n && t - k.spotAt[n - 1] >= 8 && t - k.spotAt[n - 1] <= 60;
            for (int i = 1; i < n && same; i++) same = (k.spotX[i] - x) * (k.spotX[i] - x) + (k.spotZ[i] - z) * (k.spotZ[i] - z) < 49f;
            k.camper = same;
            if (same) k.camperAt = t;
        }

        private int Other(Player p, bool known)
        {
            if (!known || _memory.lastTags.Count == 0) return -1;
            int at = p.r.Index(_all.Count);
            for (int i = 0; i < _all.Count; i++)
            {
                var q = _all[(at + i) % _all.Count];
                if (q != p && (q.tag == _memory.lastWinner || _memory.lastTags.Contains(q.tag))) return q.id;
            }
            return -1;
        }

        // ------------------------------------------------------------------ time
        /// <summary>Seconds he can keep his hands on the keys from now on; 0 = not now.</summary>
        private float Hands(Player p, double t)
        {
            if (_phase == Phase.Over) return p.r.Range(2.5f, 9f);
            if (_phase == Phase.Before) return (float)(_startsAt - t);
            if (!p.alive) return (float)(p.respawnAt - t) + 1f;
            if (t - p.busyAt < 3.0 || t - p.spawnedAt < 3.0) return 0f;
            return Math.Min(2.4f, 1.0f + 0.12f * (float)(t - p.busyAt));
        }

        /// <summary>Call this a few times a second.</summary>
        public void Tick(double t)
        {
            if (t < _now) return;
            _now = t;
            if (_rules.tone == ChatTone.Off) return;
            for (int i = 0; i < _all.Count; i++)
            {
                var p = _all[i];
                if (p.human) continue;
                if (p.text != null)
                {
                    if (t >= p.done) Send(p, p.text, p.done, false);
                    continue;
                }
                if (_phase == Phase.Over && p.bigAt > _ended && t >= p.bigAt && p.sit == ChatSit.None)
                {
                    p.bigAt = -99;
                    Wish(p, ChatSit.After, -1, 1f, t, t + 10);
                }
                if (p.sit == ChatSit.None) continue;
                if (t > p.until) { p.sit = ChatSit.None; continue; }
                if (t < p.from) continue;
                float hands = Hands(p, t);
                if (hands < 0.5f) continue;
                StartTyping(p, t, hands);
            }
        }

        private void StartTyping(Player p, double t, float hands)
        {
            var sit = p.sit;
            p.sit = ChatSit.None;
            p.writes = sit;
            bool calm = _phase != Phase.Running;
            float room = p.p.speed * hands;
            if (!calm && p.r.Chance(0.12f)) room *= 1.6f;                     // some start more than they can finish
            if (sit == ChatSit.Plan)
            {
                if (p.call == null || _said.Contains(Key(p.call))) return;
                if (p.call.Length > room + 1) { p.sit = sit; return; }                  // not in the time he has now; perhaps in a moment
                string typed = p.p.Write(_b2, p.call, p.r, 0f, true);
                _said.Add(Key(p.call));
                _said.Add(Key(typed));
                _nextCall = t + 60;
                Type(p, typed, PlanLine, t);
                p.toTeam = true;
                return;
            }
            string text = Compose(p, sit, (int)Math.Min(calm ? 46f : 30f, room), calm, out var line);
            if (text == null) return;
            Type(p, text, line, t);
            p.toTeam = _rules.teams && (line.kind == ChatKind.Blame || line.kind == ChatKind.Help || line.kind == ChatKind.Sorry && p.r.Chance(0.5f));
            if (sit == ChatSit.ReBlame || sit == ChatSit.ReHelp) p.toTeam = _rules.teams;
        }

        private static readonly ChatLine PlanLine = new ChatLine { text = "", kind = ChatKind.Help };

        private static void Type(Player p, string text, ChatLine line, double t)
        {
            p.text = text;
            p.line = line;
            p.noticed = p.from;
            p.start = t;
            p.done = t + 0.12 + text.Length / p.p.speed;
        }

        /// <summary>His hands are needed elsewhere. What is nearly written still goes out within <paramref name="grace"/> seconds, the rest is
        /// sent as it stands or dropped.</summary>
        private void Interrupt(Player p, double t, float grace)
        {
            if (p.text == null || p.done - t <= grace) return;
            int typed = Math.Min(p.text.Length, (int)((t - p.start) * p.p.speed));
            string cut = Cut(p.text, typed);
            if (cut == null || !p.r.Chance(0.6f) || !_said.Add(Key(cut))) { p.text = null; return; }
            Send(p, cut, t, true);
        }

        private static string Cut(string s, int typed)
        {
            // only whole words, at least two, and not a line that stops at "the" or "my": that reads like a fault of the game
            string c = s.Substring(0, typed).TrimEnd();
            if (typed < s.Length && s[typed] != ' ') c = c.Substring(0, Math.Max(0, c.LastIndexOf(' ')));
            int last = c.LastIndexOf(' ');
            if (last < 0 || c.EndsWith("*", StringComparison.Ordinal) || ChatWords.HasBadStub(c)) return null;
            return Array.IndexOf(Joints, c.Substring(last + 1).ToLowerInvariant()) >= 0 ? null : c;
        }

        private static readonly string[] Joints =
        {
            "the", "a", "an", "to", "my", "your", "ur", "his", "is", "are", "r", "was", "were", "of", "and", "or", "so", "at", "in", "on", "this", "these", "those",
            "that", "how", "no", "i", "im", "you", "u", "by", "for", "with", "from", "not", "dont", "cant", "who", "what", "why", "where", "me", "we", "just", "still",
            "f*cking", "like", "too", "every", "all", "only", "its", "did", "do", "does", "didnt", "always", "be", "get", "one", "if", "then", "ok", "even", "been"
        };

        // ------------------------------------------------------------------ sending and answering
        private void Send(Player p, string text, double t, bool cut)
        {
            var line = p.line;
            int to = p.about;
            p.text = null;
            p.line = null;
            p.sentAt = _lastSent = t;
            var kind = line.kind;
            if (kind == ChatKind.Lag) p.saidLag = true;
            if (kind == ChatKind.Cheat) p.saidCheat = true;
            if (kind == ChatKind.Ez) p.saidEz = true;
            if (line.rude)
            {
                _heat = Math.Min(1f, (float)(_heat * Math.Exp(-(t - _heatAt) / 35.0)) + 0.35f);
                _heatAt = t;
                if (to >= 0 && !_all[to].human)
                {
                    var o = _all[to];
                    Cool(o, t);
                    o.tilt = Math.Min(1f, o.tilt + 0.07f);
                    o.grudge[p.id] = Math.Min(1f, o.grudge[p.id] + 0.2f);
                }
            }
            Sent?.Invoke(new ChatOut { from = p.id, to = to, text = text, team = p.toTeam, cut = cut, kind = kind, sit = p.writes, noticed = p.noticed, start = p.start, sent = t, speed = p.p.speed });
            Answers(t, p.id, to, kind, text.Length, p.toTeam, p.depth + 1, false);
        }

        private void Answers(double t, int from, int to, ChatKind kind, int length, bool team, int depth, bool person)
        {
            if (depth > 4) return;
            if (kind == ChatKind.Talk && !person) return;                    // "yeah" and "ok" to a remark is noise
            var (direct, side) = Answer(kind);
            float chance = person ? 0.75f : depth <= 1 ? 0.55f : depth == 2 ? 0.48f : 0.35f;
            if (kind == ChatKind.Laugh || kind == ChatKind.Talk || kind == ChatKind.Praise) chance *= person ? 0.75f : 0.45f;
            if (_phase == Phase.Over && !person) chance *= 0.7f;
            if (!_r.Chance(chance)) return;
            Player best = null;
            float most = 0f;
            foreach (var q in _all)
            {
                if (q.human || q.id == from || q.text != null) continue;
                if (team && !Mates(q, from)) continue;
                float hands = Hands(q, t + 0.8);
                if (hands < 0.6f && _phase == Phase.Running && q.id != to) continue;      // the one who is meant answers when he can
                float w = (0.25f + Math.Min(2f, q.p.talk)) * q.r.Range(0.3f, 1f);
                if (q.id == to) w *= hands < 0.6f ? 2f : 5f;
                else if (side == ChatSit.None && to >= 0) continue;
                w *= 1f + q.grudge[from];
                if (w > most) { most = w; best = q; }
            }
            if (best == null) return;
            bool hit = best.id == to || to < 0;
            var sit = hit ? direct : side;
            if (sit == ChatSit.None) return;
            // reading takes time as well
            double at = t + best.r.LogNormal(0.7f, 0.4f, 0.4f, 2.5f) + 0.025 * length;
            if (Wish(best, sit, from, 6f, at, t + (_phase == Phase.Running ? 8 : 12))) best.depth = depth;
        }

        private static (ChatSit, ChatSit) Answer(ChatKind k)
        {
            switch (k)
            {
                case ChatKind.Insult: return (ChatSit.ReInsult, ChatSit.ReInsultOther);
                case ChatKind.Brag: return (ChatSit.ReBrag, ChatSit.ReBragOther);
                case ChatKind.Complain: return (ChatSit.ReComplain, ChatSit.ReComplain);
                case ChatKind.Cheat: return (ChatSit.ReCheat, ChatSit.ReCheatOther);
                case ChatKind.Camp: return (ChatSit.ReCamp, ChatSit.ReCampOther);
                case ChatKind.Lag: return (ChatSit.ReLag, ChatSit.ReLag);
                case ChatKind.Laugh: return (ChatSit.ReLaugh, ChatSit.None);
                case ChatKind.Praise: return (ChatSit.RePraise, ChatSit.None);
                case ChatKind.Blame: return (ChatSit.ReBlame, ChatSit.ReBlame);
                case ChatKind.Greet: return (ChatSit.ReGreet, ChatSit.ReGreet);
                case ChatKind.GG: return (ChatSit.ReGG, ChatSit.ReGG);
                case ChatKind.Ez: return (ChatSit.ReEz, ChatSit.ReEz);
                case ChatKind.Question: return (ChatSit.ReQuestion, ChatSit.ReQuestion);
                case ChatKind.Challenge: return (ChatSit.ReChallenge, ChatSit.ReChallengeOther);
                case ChatKind.Idle: return (ChatSit.ReIdle, ChatSit.ReIdle);
                case ChatKind.After: return (ChatSit.ReAfter, ChatSit.ReAfter);
                case ChatKind.Bye: return (ChatSit.ReBye, ChatSit.ReBye);
                case ChatKind.Help: return (ChatSit.ReHelp, ChatSit.ReHelp);
                case ChatKind.Sorry: return (ChatSit.ReSorry, ChatSit.ReSorry);
                default: return (ChatSit.ReTalk, ChatSit.None);
            }
        }

        // ------------------------------------------------------------------ words
        private ChatFact FactsNow(Player p, int about)
        {
            var f = p.facts;
            if (First(p)) f |= ChatFact.SelfFirst;
            if (Last(p) && p.deaths >= 4) f |= ChatFact.SelfLast;
            if (_memory.match > 1 && _memory.lastMap == _rules.map && _rules.map.Length > 0) f |= ChatFact.SameMap;
            if (about < 0) return f;
            var o = _all[about];
            if (First(o) && o.kills >= 5) f |= ChatFact.OtherFirst;
            if (o.deaths - o.kills >= 3) f |= ChatFact.OtherNegative;
            if (o.by[p.id] - p.by[o.id] >= 3) f |= ChatFact.OnTop;
            if (o.streak >= 4) f |= ChatFact.Hot;
            if (o.camper) f |= ChatFact.Camper;
            if (o.saidLag) f |= ChatFact.SaidLag;
            if (o.saidCheat) f |= ChatFact.SaidCheat;
            if (o.saidEz) f |= ChatFact.SaidEz;
            if (p.by[about] >= 3) f |= ChatFact.Many;
            if (_memory.lastTags.Contains(o.tag)) f |= ChatFact.SeenBefore;
            if (o.tag == _memory.lastWinner) f |= ChatFact.WonLast;
            if (p.livedFor <= 1 && !p.alive) f |= ChatFact.Quick;
            if (o.gun.Length > 0)
            {
                bool own = true, known = false;
                foreach (var q in _all) if (q != o && q.gun.Length > 0) { known = true; if (q.gun == o.gun) own = false; }
                if (own && known) f |= ChatFact.OwnGun;
            }
            return f;
        }

        private string Compose(Player p, ChatSit sit, int room, bool calm, out ChatLine line)
        {
            line = null;
            int about = p.about;
            var facts = FactsNow(p, about);
            var list = ChatLines.Of(sit);
            bool mustName = sit == ChatSit.Watch || sit == ChatSit.LobbyAgain;
            bool name = about >= 0 && _all[about].nicks.Length > 0 && (mustName || p.r.Chance(0.18f));
            _fits.Clear();
            foreach (var l in list)
            {
                if ((l.need & facts) != l.need || _used.Contains(l.id)) continue;
                if (_rules.tone == ChatTone.Clean && (l.rude || l.swears)) continue;
                if (l.nick && !name) continue;
                if (l.need == ChatFact.None && l.text.IndexOf("{ref}", StringComparison.Ordinal) >= 0 && about < 0) continue;
                _fits.Add(l);
            }
            bool foul = _rules.tone == ChatTone.Lobby && p.r.Chance(p.p.mouth * (0.7f + 0.8f * p.tilt));
            bool harsh = _rules.tone == ChatTone.Lobby && p.r.Chance(0.12f + 0.42f * p.p.temper + 0.3f * p.tilt);
            bool call = name && p.r.Chance(0.6f);
            if (sit >= ChatSit.EndWin && sit <= ChatSit.EndLast && p.r.Chance(0.4f))       // after a match "gg" is what most people write
            {
                bool one = _fits.Exists(PlainGG);
                if (one) _fits.RemoveAll(l => !PlainGG(l));
            }
            for (int tries = 0; tries < 30 && _fits.Count > 0; tries++)
            {
                var l = _fits[p.r.Index(_fits.Count)];
                if (foul && tries < 16 && !l.swears) continue;
                if (harsh && tries < 10 && !l.rude) continue;
                if (call && tries < 10 && l.text.IndexOf("{nick}", StringComparison.Ordinal) < 0) continue;
                // people say the special thing when there is one, and nobody swears in every line
                if (l.need == ChatFact.None && tries < 6 && p.r.Chance(0.12f)) continue;
                if (l.swears && !foul && !p.r.Chance(0.3f)) continue;
                if (l.rude && !calm && !p.r.Chance(0.55f + 0.45f * p.p.temper)) continue;
                if (_memory.lineIn.TryGetValue(l.id, out int when) && _memory.match - when <= 3 && p.r.Chance(l.text.Length > 9 ? 0.92f : 0.35f)) continue;
                string plain = Fill(l.text, p, about, name);
                if (plain == null || plain.Length > room + 1 || plain.Length == 0) continue;
                if (p.r.Chance(1f - (float)Math.Exp(-Math.Max(0, plain.Length - 11) / (calm ? 45f : 24f)))) continue;     // short lines are the rule
                plain = Tail(plain, l, p, about, name, room);
                string key = Key(plain);
                bool gg = key == "gg" && _phase == Phase.Over && _ggs < 1 + _writers / 3;
                if (!gg && _said.Contains(key)) continue;
                string text = p.p.Write(_b2, plain, p.r, p.tilt, plain.Length < 5 || name);
                if (text.Length > room + 3 || ChatWords.HasBadStub(text)) continue;
                string written = Key(text);
                if (!gg && written != key && _said.Contains(written)) continue;
                _said.Add(key);
                _said.Add(written);
                if (key == "gg") _ggs++;
                else _used.Add(l.id);
                _memory.lineIn[l.id] = _memory.match;
                line = l;
                return text;
            }
            return null;
        }

        private static bool PlainGG(ChatLine l) => l.text == "gg" || l.text == "ggs" || l.text == "gg wp" || l.text == "ggwp" || l.text == "good game";

        /// <summary>A short line often gets one word more: a name, "bro", a laugh.</summary>
        private string Tail(string plain, ChatLine l, Player p, int about, bool name, int room)
        {
            if (l.text.IndexOf('{') >= 0 || plain.Length < 2 || plain.Length > 14 || !char.IsLetter(plain[plain.Length - 1])) return plain;
            bool at = l.kind == ChatKind.Insult || l.kind == ChatKind.Cheat || l.kind == ChatKind.Camp || l.kind == ChatKind.GG || l.kind == ChatKind.Praise || l.kind == ChatKind.Brag && l.rude || l.kind == ChatKind.Ez;
            string more = null;
            if (name && at) more = Nick(p, about);
            else if ((at || l.kind == ChatKind.Complain) && p.r.Chance(0.13f)) more = p.r.Chance(0.6f) ? p.p.bro : p.p.laugh;
            return more == null || plain.Length + 1 + more.Length > room + 1 ? plain : plain + " " + more;
        }

        private static string Key(string s)
        {
            int n = s.Length;
            while (n > 1 && (s[n - 1] == '?' || s[n - 1] == '!' || s[n - 1] == '.')) n--;
            return s.Substring(0, n).ToLowerInvariant();
        }

        private string Fill(string s, Player p, int about, bool name)
        {
            _b.Clear();
            for (int i = 0; i < s.Length; i++)
            {
                if (s[i] == '[')
                {
                    int end = s.IndexOf(']', i), n = 1;
                    for (int k = i + 1; k < end; k++) if (s[k] == '|') n++;
                    int pick = p.r.Index(n), from = i + 1;
                    for (int k = i + 1; k <= end; k++)
                    {
                        if (k < end && s[k] != '|') continue;
                        if (pick-- == 0)
                        {
                            string part = s.Substring(from, k - from);
                            if (!name && part.Contains("{nick}")) return null;
                            if (!Slots(part, p, about, name)) return null;
                        }
                        from = k + 1;
                    }
                    i = end;
                }
                else
                {
                    int end = s.IndexOf('[', i);
                    if (end < 0) end = s.Length;
                    if (!Slots(s.Substring(i, end - i), p, about, name)) return null;
                    i = end - 1;
                }
            }
            return _b.ToString();
        }

        private bool Slots(string s, Player p, int about, bool name)
        {
            for (int i = 0; i < s.Length; i++)
            {
                if (s[i] != '{') { _b.Append(s[i]); continue; }
                int end = s.IndexOf('}', i);
                string slot = s.Substring(i + 1, end - i - 1);
                i = end;
                switch (slot)
                {
                    case "lol": _b.Append(p.r.Chance(0.75f) ? p.p.laugh : "lol"); break;
                    case "bro": _b.Append(p.r.Chance(0.75f) ? p.p.bro : "bro"); break;
                    case "nick": if (about < 0 || _all[about].nicks.Length == 0) return false; _b.Append(Nick(p, about)); break;
                    case "ref": if (about < 0) return false; _b.Append(Ref(p, about, name)); break;
                    case "gun": if (p.gunThen.Length == 0) return false; _b.Append(p.gunThen.ToLowerInvariant()); break;
                    case "what": if (_fell.Length == 0) return false; _b.Append(_fell); break;
                    case "n": if (p.number < 2) return false; _b.Append(p.number); break;
                    case "d":
                        if (about < 0) return false;
                        int d = p.writes == ChatSit.KillAgain ? _all[about].by[p.id] : p.by[about];
                        if (d < 2) return false;
                        _b.Append(d);
                        break;
                    case "m": if (p.metres < 10f) return false; _b.Append((int)Math.Round(p.metres)); break;
                    case "hits": _b.Append(p.hitCount); break;
                    case "s": _b.Append(p.livedFor); break;
                    default: throw new FormatException("chat slot: " + slot);
                }
            }
            return true;
        }

        /// <summary>A writer calls the same player the same thing all match long.</summary>
        private string Nick(Player p, int about)
        {
            var n = _all[about].nicks;
            int own = (int)((uint)MindRandom.Combine(p.id * 31 + 7, about + 1) % (uint)n.Length);
            return n[own];
        }

        private string Ref(Player p, int about, bool name)
        {
            var o = _all[about];
            if (name && p.r.Chance(0.6f)) return Nick(p, about);
            if (o.camper && p.r.Chance(0.4f)) return "the camper";
            if ((FactsNow(p, about) & ChatFact.OwnGun) != 0 && p.r.Chance(0.6f)) return p.r.Chance(0.5f) ? "the " + o.gun.ToLowerInvariant() + " kid" : "the " + o.gun.ToLowerInvariant() + " guy";
            return p.r.Chance(0.7f) ? "this guy" : p.r.Chance(0.6f) ? "that guy" : "this kid";
        }
    }
}
