using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using LR2.UI.Chat;

/// <summary>A recorded match, read from its Events file (read only), and the chat the engine writes to it.</summary>
public sealed class RecordedMatch
{
    public sealed class Row { public double t; public string type, gun, zone, extra; public int a, b; public float x, z, dist; }

    public readonly List<Row> rows = new List<Row>();
    public readonly List<string> names = new List<string>();        // by participant id - 1
    public readonly List<int> teams = new List<int>();
    public readonly List<bool> human = new List<bool>();
    public double end;
    public bool teamMode;
    public string map = "", file;
    public float respawn = 2f, timeLimit;
    public int scoreLimit;

    public sealed class Said { public ChatOut o; public bool alive; public double respawnedAt; }
    public readonly List<ChatOut> chat = new List<ChatOut>();
    public ChatEngine engine;

    private static float F(string s) => float.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out float v) ? v : 0f;

    public static RecordedMatch Read(string events)
    {
        var m = new RecordedMatch { file = events };
        string dir = Path.GetDirectoryName(events);
        string sum = Directory.GetFiles(dir, "Summary*.csv").FirstOrDefault();
        if (sum == null) return null;
        string[] head = null;
        var teamIds = new List<string>();
        foreach (string line in File.ReadLines(sum))
        {
            var c = line.TrimStart('\uFEFF').Split(',');
            if (head == null) { head = c; continue; }
            int id = int.Parse(c[Array.IndexOf(head, "participant_id")]);
            while (m.names.Count < id) { m.names.Add("?"); m.teams.Add(0); m.human.Add(false); }
            m.names[id - 1] = c[Array.IndexOf(head, "display_name")];
            m.human[id - 1] = c[Array.IndexOf(head, "is_human")] == "1";
            string team = c[Array.IndexOf(head, "team")];
            if (team != "None" && !teamIds.Contains(team)) teamIds.Add(team);
            m.teams[id - 1] = team == "None" ? 0 : teamIds.IndexOf(team) + 1;
        }
        m.teamMode = teamIds.Count > 1;
        string meta = Directory.GetFiles(dir, "Meta*.json").FirstOrDefault();
        if (meta != null)
        {
            string j = File.ReadAllText(meta);
            string Get(string key) { var g = System.Text.RegularExpressions.Regex.Match(j, "\"" + key + "\"\\s*:\\s*\"?([^,\"}]+)"); return g.Success ? g.Groups[1].Value.Trim() : ""; }
            m.map = Get("scene");
            m.scoreLimit = (int)F(Get("scoreLimit"));
            m.timeLimit = F(Get("timeLimitSeconds"));
            if (F(Get("respawnDelay")) > 0f) m.respawn = F(Get("respawnDelay"));
        }
        head = null;
        int T = 0, Y = 0, A = 0, B = 0, X = 0, Z = 0, D = 0, G = 0, E = 0, O = 0;
        foreach (string line in File.ReadLines(events))
        {
            var c = line.TrimStart('\uFEFF').Split(',');
            if (head == null)
            {
                head = c;
                int At(string n) => Array.IndexOf(head, n);
                T = At("match_time"); Y = At("event_type"); A = At("actor_id"); B = At("target_id"); X = At("pos_x"); Z = At("pos_z"); D = At("dist_m"); G = At("weapon"); E = At("extra"); O = At("zone");
                continue;
            }
            if (c.Length <= E) continue;
            m.rows.Add(new Row { t = F(c[T]), type = c[Y], a = (int)F(c[A]) - 1, b = (int)F(c[B]) - 1, x = F(c[X]), z = F(c[Z]), dist = F(c[D]), gun = c[G], extra = c[E], zone = c[O] });
        }
        if (m.rows.Count == 0) return null;
        m.end = m.rows[^1].t;
        return m;
    }

    public void Play(int seed, ChatMemory memory, ChatTone tone = ChatTone.Lobby)
    {
        chat.Clear();
        engine = new ChatEngine(seed, new ChatRules { tone = tone, teams = teamMode, scoreLimit = scoreLimit, timeLimit = timeLimit, respawnSeconds = respawn, countdown = 5f, map = map }, memory);
        engine.Sent = o => chat.Add(o);
        for (int i = 0; i < names.Count; i++) engine.Add(names[i], teams[i], human[i]);
        const double zero = 100;                        // the clock of the game does not begin with the match
        double clock = zero - 5;
        void Until(double t) { while (clock + 0.1 < t) { clock += 0.1; engine.Tick(clock); } }
        engine.Lobby(clock);
        Until(zero);
        engine.Begin(zero);
        var kills = new int[names.Count];
        var at = new (float x, float z)[names.Count];
        bool rain = false, night = false;
        foreach (var r in rows)
        {
            double t = zero + r.t;
            Until(t);
            bool a = r.a >= 0 && r.a < names.Count, b = r.b >= 0 && r.b < names.Count;
            switch (r.type)
            {
                case "SCORE": if (a) at[r.a] = (r.x, r.z); break;
                case "KILL":
                    if (!b) break;
                    var cause = r.extra.Contains("type=Explosion") ? (r.gun == "Frag" ? ChatCause.Blast : ChatCause.Barrel) : r.extra.Contains("type=Melee") ? ChatCause.Knife : r.extra.Contains("type=Bullet") ? ChatCause.Bullet : ChatCause.Other;
                    if (a && r.a != r.b) kills[r.a]++;
                    engine.Kill(t, a ? r.a : -1, r.b, r.gun, r.zone == "Head", r.extra.Contains("wb=1"), cause, r.dist, a ? at[r.a].x : 0f, a ? at[r.a].z : 0f);
                    break;
                case "RESPAWN": if (a) engine.Respawn(t, r.a); break;
                case "SHOT": if (a) engine.Busy(t, r.a, true); break;
                case "HIT": if (a && b) engine.Hit(t, r.a, r.b); break;
                case "NEAR_MISS": case "TARGET_ACQUIRED": case "GRENADE_THROW": if (a) engine.Busy(t, r.a); break;
                case "WALL_COLLAPSE": engine.WallFell(); break;
                case "BIG_FALL": engine.BigFall(t); break;
                case "WEATHER": rain = r.gun.Contains("Rain") || r.gun.Contains("Storm") || r.gun.Contains("Drizzle"); night = r.gun.Contains("Night"); engine.Weather(rain, night); break;
            }
        }
        double over = zero + end;
        Until(over);
        int winner = -1, team = -1;
        bool draw;
        if (teamMode)
        {
            var sums = new Dictionary<int, int>();
            for (int i = 0; i < kills.Length; i++) { sums.TryGetValue(teams[i], out int s); sums[teams[i]] = s + kills[i]; }
            var top = sums.OrderByDescending(k => k.Value).ToList();
            team = top[0].Key;
            draw = top.Count > 1 && top[1].Value == top[0].Value;
        }
        else
        {
            winner = Array.IndexOf(kills, kills.Max());
            draw = kills.Count(k => k == kills.Max()) > 1;
        }
        engine.End(over, winner, team, draw);
        Until(over + 35);
        for (int i = 0; i < chat.Count; i++) { var o = chat[i]; o.sent -= zero; o.start -= zero; o.noticed -= zero; chat[i] = o; }
        chat.Sort((p, q) => p.sent.CompareTo(q.sent));
    }

    /// <summary>The chat with the kills around it.</summary>
    public void Print(TextWriter w, bool allKills)
    {
        w.WriteLine($"## {Path.GetFileName(Path.GetDirectoryName(file))} ({map}, {(teamMode ? "teams" : "free for all")}, {names.Count} players, {end:0} s, {rows.Count(r => r.type == "KILL")} kills)");
        w.WriteLine();
        w.WriteLine("```");
        var lines = new List<(double t, int o, string s)>();
        var last = new Dictionary<int, double>();
        foreach (var r in rows)
        {
            if (r.type != "KILL" || r.b < 0) continue;
            bool near = allKills || chat.Any(c => c.sent > r.t && c.sent - r.t < 5 && (c.from == r.a || c.from == r.b) && (c.to == r.a || c.to == r.b || c.to < 0));
            if (!near) continue;
            string more = (r.zone == "Head" ? " headshot" : "") + (r.extra.Contains("wb=1") ? " through a wall" : "") + $" {r.dist:0} m";
            lines.Add((r.t, 0, $"{Time(r.t)}      {(r.a >= 0 ? names[r.a] : "-")} > {names[r.b]} [{r.gun}{more}]"));
        }
        foreach (var c in chat) lines.Add((c.sent, 1, $"{Time(c.sent)}  {names[c.from]}{(c.team ? " [TEAM]" : "")}: {c.text}{(c.cut ? "   (cut short)" : "")}"));
        foreach (var l in lines.OrderBy(l => l.t).ThenBy(l => l.o)) w.WriteLine(l.s);
        w.WriteLine("```");
        w.WriteLine();
    }

    /// <summary>One line with what set it off: the line it answers, or the last death or kill of the writer.</summary>
    public string Why(int i)
    {
        var o = chat[i];
        string cause = o.sit.ToString();
        if (o.sit >= ChatSit.ReInsult && o.to >= 0)
        {
            int q = i - 1;
            while (q >= 0 && chat[q].from != o.to) q--;
            cause = q >= 0 ? $"answers {names[o.to]}: \"{chat[q].text}\"" : cause + " (to a line that is not there)";
        }
        else if (o.sent >= 0 && o.sent <= end + 1)
        {
            var k = rows.LastOrDefault(r => r.type == "KILL" && r.t <= o.noticed && (r.a == o.from || r.b == o.from));
            if (k != null) cause += $": {(k.a >= 0 ? names[k.a] : "-")} > {names[k.b]} [{k.gun}{(k.zone == "Head" ? " headshot" : "")}{(k.extra.Contains("wb=1") ? " wall" : "")} {k.dist:0} m]";
        }
        return $"{names[o.from]}: {o.text}{(o.cut ? " (cut)" : "")}   <- {cause}";
    }

    private static string Time(double t) => (t < 0 ? "-" : " ") + $"{(int)Math.Abs(t) / 60}:{Math.Abs(t) % 60:00.0}";
}
