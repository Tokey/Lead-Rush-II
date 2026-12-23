using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using LR2.UI.Chat;

/// <summary>dotnet run [folder with recorded matches]. Every check prints one line; the exit code is the number of failed ones.</summary>
public static class Tests
{
    // The words that must never come out of the chat are not in the repository. The game holds check sums of them (ChatWords), which this test
    // uses as well. A readable list with phrases and parts of words may lie in _Local/chat_forbidden.txt (ignored by git); without it
    // that part is skipped and said so.
    private static readonly List<string> _inside = new List<string>(), _mustFind = new List<string>();
    private static readonly HashSet<string> _whole = new HashSet<string>();
    private static Regex _phrases, _open;
    private static readonly HashSet<string> Masked = new HashSet<string> { "f*ck", "f*cking", "sh*t", "bullsh*t", "a*s", "b*tch", "d*mn", "h*ll" };

    private static bool ReadLocalList()
    {
        for (var d = new DirectoryInfo(Directory.GetCurrentDirectory()); d != null; d = d.Parent)
        {
            string f = Path.Combine(d.FullName, "_Local", "chat_forbidden.txt");
            if (!File.Exists(f)) continue;
            string part = "";
            foreach (string row in File.ReadLines(f).Select(x => x.Trim()).Where(x => x.Length > 0 && x[0] != '#'))
                if (row[0] == '[' && row.EndsWith("]", StringComparison.Ordinal)) part = row;
                else if (part == "[inside]") _inside.Add(row);
                else if (part == "[whole]") _whole.Add(row);
                else if (part == "[phrases]") _phrases = new Regex(row);
                else if (part == "[open]") _open = new Regex(row);
                else if (part == "[must find]") _mustFind.Add(row);
            return true;
        }
        return false;
    }

    /// <summary>What is wrong with a text, or null.</summary>
    public static string Wrong(string text)
    {
        string low = text.ToLowerInvariant();
        string leet = low.Replace('0', 'o').Replace('1', 'i').Replace('3', 'e').Replace('4', 'a').Replace('5', 's');
        foreach (string s in new[] { low, leet })
        {
            if (ChatWords.HasBadStub(s)) return "on the list of the game";
            string tight = Regex.Replace(s, "[^a-z ]", "");
            foreach (string w in _inside) if (tight.Contains(w)) return "forbidden";
            foreach (string w in Regex.Split(s, "[^a-z*']+")) if (_whole.Contains(w)) return "forbidden word " + w;
            if (_phrases != null && _phrases.IsMatch(s)) return "forbidden phrase";
            if (_open != null && _open.IsMatch(s)) return "swear word without *";
        }
        foreach (Match m in Regex.Matches(low, @"[a-z*]*\*[a-z*]*"))
            if (!Masked.Any(k => m.Value.StartsWith(k, StringComparison.Ordinal))) return "unknown masked word " + m.Value;
        return null;
    }

    private static int _failed;

    private static void Check(string what, bool ok, string more = "")
    {
        if (!ok) _failed++;
        Console.WriteLine((ok ? "ok    " : "FAIL  ") + what + (more.Length > 0 ? ": " + more : ""));
    }

    public static int Run(string[] args)
    {
        // the check itself: it has to find what it looks for
        if (ReadLocalList()) Check("the local list finds what it must find", _mustFind.Count > 0 && _mustFind.All(b => Wrong(b) != null), string.Join(" ", _mustFind.Select(b => Wrong(b) == null ? "missed" : "+")));
        else Console.WriteLine("SKIP  no _Local/chat_forbidden.txt: only the check sums of the game are tested, not phrases and parts of words");
        Check("and leaves normal chat alone", new[] { "f*cking lag", "sit down ash", "gg wp", "wtf", "class", "assist", "grass", "nice shot" }.All(b => Wrong(b) == null));

        Names();
        Lines();
        Calls();
        string root = args.FirstOrDefault(Directory.Exists);
        var real = new List<RecordedMatch>();
        if (root != null)
            foreach (string f in Directory.GetFiles(root, "Events*.csv", SearchOption.AllDirectories))
            {
                var m = RecordedMatch.Read(f);
                if (m != null && m.rows.Any(r => r.type == "RESPAWN") && m.rows.Count(r => r.type == "KILL") > 15 && m.end > 90) real.Add(m);
            }
        if (real.Count > 0) Many("recorded matches", real, 6);
        var made = new List<RecordedMatch>();
        for (int i = 0; i < 40; i++) made.Add(Synthetic.Make(12, i % 2 == 0, 480, i));
        Many("made up matches of 12 players", made, 5);
        Clean(made);
        Person();
        Speed(made[0]);
        Console.WriteLine(_failed == 0 ? "all good" : _failed + " failed");
        return _failed;
    }

    // ------------------------------------------------------------------ names
    private static void Names()
    {
        string src = null;
        for (var d = new DirectoryInfo(Directory.GetCurrentDirectory()); d != null && src == null; d = d.Parent)
        {
            string f = Path.Combine(d.FullName, "Assets/LR2/Runtime/Game/MatchManager.cs");
            if (File.Exists(f)) src = File.ReadAllText(f);
        }
        if (src == null) { Check("names of the game found", false); return; }
        var tags = new List<string>();
        foreach (string list in new[] { "botCallsigns", "FriendCallsigns", "FeaturedCallsigns" })
        {
            var m = Regex.Match(src, list + @"\s*=\s*\{([^}]*)\}", RegexOptions.Singleline);
            tags.AddRange(Regex.Matches(m.Groups[1].Value, "\"([^\"]+)\"").Select(x => x.Groups[1].Value));
        }
        tags = tags.Distinct().ToList();
        Check("names read from the game", tags.Count >= 38, tags.Count.ToString());
        var sb = new StringBuilder();
        foreach (string t in tags.Concat(new[] { "Tokey_99", "Operator", "[ABC]Marcus", "xXDarkSniperXx", "lucas", "Christopher", "J4ck_R1pp3r", "12345", "Aleksandra2009", "QuickScopeMcGee" })) sb.Append("\n        ").Append(t).Append(" = ").Append(string.Join(", ", ChatNames.Short(t)));
        Console.WriteLine("      short names:" + sb);
        var want = new Dictionary<string, string> { ["AshleshaNeverMisses"] = "ash ashlesha", ["Tokey_99"] = "tokey", ["xX_NoScopeGrandma_Xx"] = "noscope", ["ClaypoolPartyTime"] = "clay claypool", ["EnchantedP0tato"] = "enchanted potato", ["LagSpike_Larry"] = "larry lagspike", ["Subject_3"] = "", ["LootGoblin_77"] = "loot goblin", ["lucas"] = "lucas", ["KneeSlapperKing [HUMAN 2]"] = "knee slapper" };
        foreach (var w in want)
            Check("name " + w.Key, new HashSet<string>(ChatNames.Short(w.Key)).SetEquals(w.Value.Split(' ', StringSplitOptions.RemoveEmptyEntries)), string.Join(" ", ChatNames.Short(w.Key)));
        var all = tags.SelectMany(ChatNames.Short).ToList();
        Check("no short name is on the forbidden list, longer than 10 or a whole gamertag of 11 and more", all.All(n => Wrong(n) == null && n.Length <= 10 && n.Length >= 3));
        var lobby = ChatNames.ForLobby(new[] { "Tokey", "HolyTokeyMoley", "HipfireHero", "BudgetActionHero" });
        Check("a word that fits two players names neither", !lobby.Any(l => l.Contains("tokey")) && !lobby.Any(l => l.Contains("hero")), string.Join(" | ", lobby.Select(l => string.Join(" ", l))));
    }

    /// <summary>What the chat shows of a plan of the LLM commander.</summary>
    private static void Calls()
    {
        var wrong = new List<string>();
        var shown = new HashSet<string>();
        string[] plans = { "Two push the left side while Ash holds the container and watches the long lane", "Regroup behind the wall and wait for the respawn", "Flank right through the warehouse, keep pressure on mid", "", null, "Left team pins, right team wraps around the crane" };
        foreach (string plan in plans)
            foreach (ChatCall.Order o in Enum.GetValues(typeof(ChatCall.Order)))
                foreach (bool alone in new[] { false, true })
                    foreach (string c in ChatCall.From(plan, o, alone))
                    {
                        shown.Add(c);
                        if (c.Length > 25 || Wrong(c) != null) wrong.Add(c);
                    }
        // a call goes only to the own team, waits for free hands and never comes twice
        var e = new ChatEngine(5, new ChatRules { teams = true, countdown = 0f, respawnSeconds = 3f }, new ChatMemory());
        for (int i = 0; i < 6; i++) e.Add("Player" + (char)('A' + i), 1 + i % 2, i == 0);
        var got = new List<ChatOut>();
        e.Sent = x => { if (x.sit == ChatSit.Plan) got.Add(x); };
        e.Begin(0);
        for (double t = 0; t < 600; t += 0.2)
        {
            if (t % 9 < 0.2) e.Call(t, 1, -1, plans[0], ChatCall.Order.Push);
            if (t % 25 < 12) for (int i = 0; i < 6; i++) e.Busy(t, i);
            e.Tick(t);
        }
        foreach (var x in got) if (!x.team || x.from % 2 != 0 || x.from == 0 || x.sent - x.start < x.text.Length / x.speed - 0.02 && !x.cut) wrong.Add("sent: " + x.text);
        if (got.Select(x => x.text.ToLowerInvariant()).Distinct().Count() != got.Count) wrong.Add("a call twice");
        if (got.Count == 0 || got.Count > 11) wrong.Add(got.Count + " calls in ten minutes");
        Check("plans of the LLM commander become short calls", wrong.Count == 0, $"{got.Count} in ten minutes ({string.Join(", ", got.Select(x => x.text))}); all: " + string.Join(", ", shown.OrderBy(x => x)) + string.Concat(wrong.Select(w => "\n        " + w)));
        Check("the thing that falls has a name on every map", ChatEngine.LargeThingOn("LR2_Foundry") == "chimney" && ChatEngine.LargeThingOn("LR2_Deadsector") == "crane" && ChatEngine.LargeThingOn("LR2_Saltworks") == "crane" && ChatEngine.LargeThingOn("LR2_TestRange") == "water tower" && ChatEngine.LargeThingOn("x") == "");
    }

    private static void Lines()
    {
        int n = 0, rude = 0, swears = 0, longest = 0;
        var wrong = new List<string>();
        foreach (ChatSit s in Enum.GetValues(typeof(ChatSit)))
        {
            var l = ChatLines.Of(s);
            if (s != ChatSit.None && s != ChatSit.Plan && l.Count == 0) wrong.Add("empty: " + s);
            foreach (var x in l)
            {
                n++;
                if (x.rude) rude++;
                if (x.swears) swears++;
                longest = Math.Max(longest, x.text.Length);
                string w = Wrong(Regex.Replace(x.text, @"\{[a-z]+\}", "x"));
                if (w != null) wrong.Add(w + ": " + x.text);
            }
            if (s != ChatSit.None && s != ChatSit.Camp && s != ChatSit.Cheat && s < ChatSit.ReInsult && s != ChatSit.TeamBlame && !(s >= ChatSit.Kill && s <= ChatSit.StoppedStreak) && !l.Any(x => !x.rude && !x.swears)) wrong.Add("nothing for CLEAN: " + s);
        }
        Check("lines", wrong.Count == 0, $"{n} lines, {rude} rude, {swears} with a swear word, longest {longest}" + string.Concat(wrong.Select(w => "\n        " + w)));
    }

    // ------------------------------------------------------------------ many matches
    private static void Many(string what, List<RecordedMatch> matches, int seeds)
    {
        double minutes = 0, botMinutes = 0;
        int inFight = 0, before = 0, after = 0, games = 0, named = 0, whole = 0, cut = 0, swear = 0, caps = 0, chats = 0, one = 0, short20 = 0, doubles = 0, answers = 0;
        var wrong = new List<string>();
        var lengths = new List<int>();
        var speakers = new List<double>();
        var top = new List<double>();
        var perMinute = new List<double>();
        var gaps = new List<double>();
        var lines = new Dictionary<string, int>();
        var kinds = new Dictionary<ChatKind, int>();
        double worst = 0;
        for (int s = 0; s < seeds; s++)
        {
            var memory = new ChatMemory();
            foreach (var m in matches)
            {
                m.Play(s * 1000 + games, memory);
                games++;
                int bots = m.human.Count(h => !h);
                minutes += m.end / 60;
                botMinutes += bots * m.end / 60;
                var said = new Dictionary<string, int>();
                var per = new Dictionary<int, int>();
                int fight = 0;
                double lastT = -1;
                foreach (var o in m.chat)
                {
                    chats++;
                    string w = Wrong(o.text);
                    if (w != null) wrong.Add(w + ": " + o.text);
                    if (m.human[o.from]) wrong.Add("written in the name of a person");
                    double need = o.text.Length / o.speed;
                    if (o.sent - o.start < need - 0.02 && !(o.sent > m.end && o.start < m.end)) wrong.Add($"too fast: {o.text} in {o.sent - o.start:0.00} s");
                    if (o.start < o.noticed) wrong.Add("before noticing: " + o.text);
                    if (o.speed < 2.99f || o.speed > 7.01f) wrong.Add("speed " + o.speed);
                    string key = o.text.ToLowerInvariant().TrimEnd('?', '!', '.');
                    if (key.Length == 0) key = "?";
                    said.TryGetValue(key, out int k); said[key] = k + 1;
                    lines.TryGetValue(key, out k); lines[key] = k + 1;
                    per.TryGetValue(o.from, out k); per[o.from] = k + 1;
                    kinds.TryGetValue(o.kind, out k); kinds[o.kind] = k + 1;
                    if (o.cut) cut++;
                    if (o.sit >= ChatSit.ReInsult) answers++;
                    if (o.text.Contains('*') || key.Contains("wtf") || key.Contains("stfu")) swear++;
                    if (o.text.Length > 3 && o.text == o.text.ToUpperInvariant() && o.text.Any(char.IsLetter)) caps++;
                    if (m.names.Any(n => n.Length > 6 && o.text.Contains(n, StringComparison.OrdinalIgnoreCase))) whole++;
                    if (m.names.Any(n => ChatNames.Short(n).Any(x => Regex.IsMatch(o.text, @"\b" + Regex.Escape(x) + @"\b", RegexOptions.IgnoreCase)))) named++;
                    if (o.sent < 0) before++;
                    else if (o.sent > m.end) after++;
                    else
                    {
                        fight++;
                        lengths.Add(o.text.Length);
                        if (!o.text.Contains(' ')) one++;
                        if (o.text.Length <= 20) short20++;
                        if (lastT >= 0) gaps.Add(o.sent - lastT);
                        lastT = o.sent;
                    }
                }
                foreach (var kv in said) if (kv.Value > 1 && kv.Key != "gg") { doubles++; wrong.Add("twice in one match: " + kv.Key); }
                inFight += fight;
                perMinute.Add(fight / (m.end / 60));
                speakers.Add(per.Count / (double)bots);
                if (m.chat.Count >= 6) top.Add(per.Values.Max() / (double)m.chat.Count);
                worst = Math.Max(worst, fight / (m.end / 60));
            }
        }
        lengths.Sort(); perMinute.Sort(); gaps.Sort();
        string Q<T>(List<T> l, params double[] q) => l.Count == 0 ? "-" : string.Join("/", q.Select(x => $"{l[(int)(x * (l.Count - 1))]:0.#}"));
        double rate = inFight / minutes;
        Check(what + ": forbidden words, time to type, doubles, nobody speaks for a person", wrong.Count == 0, $"{games} matches, {chats} lines" + string.Concat(wrong.Distinct().Take(12).Select(w => "\n        " + w)));
        bool big = matches[0].names.Count >= 12;
        Check(what + ": lines a minute in the fight", big ? rate >= 1 && rate <= 3.4 : rate >= 0.6 && rate <= 2.2, $"{rate:0.00} ({matches.Average(m => m.names.Count):0.0} players; p10/50/90 {Q(perMinute, .1, .5, .9)}, most {worst:0.0}); before the start {before / (double)games:0.0}, after the end {after / (double)games:0.0} a match");
        Check(what + ": length in the fight", lengths[(int)(0.5 * lengths.Count)] <= 12 && short20 / (double)lengths.Count > 0.85, $"p10/25/50/75/90/99 {Q(lengths, .1, .25, .5, .75, .9, .99)}, one word {one * 100.0 / lengths.Count:0} %, up to 20 {short20 * 100.0 / lengths.Count:0} %");
        Check(what + ": names", whole == 0 || whole < chats * 0.01, $"short name in {named * 100.0 / chats:0.0} % of the lines, whole gamertag {whole * 100.0 / chats:0.00} %");
        Console.WriteLine($"      answers {answers * 100.0 / chats:0} %, cut short {cut * 100.0 / chats:0.0} %, swear word {swear * 100.0 / chats:0} %, CAPS {caps * 100.0 / chats:0} %, bots that write {speakers.Average() * 100:0} %, loudest writes {(top.Count > 0 ? top.Average() * 100 : 0):0} %, seconds between lines p25/50/75/90 {Q(gaps, .25, .5, .75, .9)}");
        Console.WriteLine("      kinds: " + string.Join(", ", kinds.OrderByDescending(k => k.Value).Select(k => $"{k.Key} {k.Value * 100.0 / chats:0}%")));
        Console.WriteLine($"      {lines.Count} different texts; most frequent: " + string.Join(", ", lines.OrderByDescending(l => l.Value).Take(25).Select(l => $"{l.Key} {l.Value * 100.0 / chats:0.0}%")));
    }

    private static void Clean(List<RecordedMatch> matches)
    {
        int n = 0;
        var wrong = new List<string>();
        var rude = new HashSet<string>();
        foreach (ChatSit s in Enum.GetValues(typeof(ChatSit))) foreach (var l in ChatLines.Of(s)) if (l.rude) rude.Add(l.text);
        foreach (ChatSit s in Enum.GetValues(typeof(ChatSit))) foreach (var l in ChatLines.Of(s)) if (!l.rude) rude.Remove(l.text);
        foreach (var m in matches)
        {
            m.Play(5, new ChatMemory(), ChatTone.Clean);
            foreach (var o in m.chat)
            {
                n++;
                if (o.text.Contains('*') || o.text.ToLowerInvariant().Contains("wtf") || !o.cut && rude.Contains(o.text.ToLowerInvariant())) wrong.Add(o.text);
            }
            m.Play(5, new ChatMemory(), ChatTone.Off);
            if (m.chat.Count > 0) wrong.Add("OFF writes");
        }
        Check("CLEAN has no insult and no swear word, OFF writes nothing", wrong.Count == 0 && n > 100, n + " lines" + string.Concat(wrong.Distinct().Take(8).Select(w => "\n        " + w)));
    }

    /// <summary>A person writes: the answers come in time, from bots, and fit.</summary>
    private static void Person()
    {
        var said = new[] { "hi all", "gg", "ez", "1v1 me", "camper", "you are all trash", "lag", "nice shot", "why is this map so big", "report this hacker", "i like turtles" };
        var sb = new StringBuilder();
        int answers = 0, asked = 0;
        foreach (string s in said)
        {
            var got = new List<string>();
            for (int i = 0; i < 40; i++)
            {
                var e = new ChatEngine(900 + i, new ChatRules { countdown = 0f }, new ChatMemory());
                var names = new[] { "Tokey", "AshleshaNeverMisses", "JackAttack", "LootGoblin_77", "HDMI_Unplugged", "Campfire_CEO" };
                for (int k = 0; k < names.Length; k++) e.Add(names[k], 0, k == 0);
                e.Begin(10);
                for (int k = 1; k < names.Length; k++) e.Kill(30 + k * 0.1, 0, k, "MK18", false, false, ChatCause.Bullet, 12, k * 20, 0);
                var heard = new List<ChatOut>();
                e.Sent = o => { if (o.sit >= ChatSit.ReInsult) heard.Add(o); };
                e.PersonSaid(30.8, 0, s, false);
                for (double t = 30.9; t < 38; t += 0.1) { e.Tick(t); if (t > 33.5 && t < 33.61) for (int k = 1; k < names.Length; k++) e.Respawn(t, k); }
                asked++;
                if (heard.Count > 0) { answers++; got.Add(heard[0].text); }
            }
            sb.Append($"\n        \"{s}\" ({ChatEngine.Understand(" " + s + " ")}, {got.Count} of 40): " + string.Join(" / ", got.Distinct().Take(9)));
        }
        Check("a person gets an answer now and then", answers > asked * 0.15 && answers < asked * 0.85, $"{answers * 100 / asked} %" + sb);
    }

    private static void Speed(RecordedMatch m)
    {
        var memory = new ChatMemory();
        for (int i = 0; i < 20; i++) m.Play(i, memory);
        long bytes = GC.GetAllocatedBytesForCurrentThread();
        var w = Stopwatch.StartNew();
        int lines = 0;
        for (int i = 0; i < 50; i++) { m.Play(i, memory); lines += m.chat.Count; }
        w.Stop();
        Console.WriteLine($"      cost of a whole match of {m.end:0} s: {w.Elapsed.TotalMilliseconds / 50:0.00} ms and {(GC.GetAllocatedBytesForCurrentThread() - bytes) / 50 / 1024} KB, {lines / 50} lines");
    }
}

/// <summary>A made up match: random kills in a lobby of a given size. There is no recording with 12 players yet.</summary>
public static class Synthetic
{
    public static RecordedMatch Make(int players, bool teams, float seconds, int seed)
    {
        string[] tags = { "Tokey", "AshleshaNeverMisses", "JackAttack", "EnchantedP0tato", "Xiaokun_ClutchKing", "ClaypoolPartyTime", "xX_NoScopeGrandma_Xx", "MyCatWalkedOnWASD", "LootGoblin_77", "CrouchSpammer99", "LagSpike_Larry", "HDMI_Unplugged", "WiFi_On_A_Potato", "TaxFormTerror" };
        string[] guns = { "MK18", "MK18", "MK18", "AK-12", "AK-74N", "FAL", "SVD" };
        var r = new Random(seed);
        var m = new RecordedMatch { file = "made/match_" + seed + "/x", map = seed % 3 == 0 ? "LR2_Foundry" : "LR2_Saltworks", end = seconds, respawn = 3f, teamMode = teams, timeLimit = seconds, scoreLimit = 0 };
        var gun = new string[players];
        var skill = new double[players];
        var back = new double[players];
        for (int i = 0; i < players; i++) { m.names.Add(tags[i]); m.human.Add(i == 0); m.teams.Add(teams ? 1 + i % 2 : 0); gun[i] = guns[r.Next(guns.Length)]; skill[i] = 0.5 + r.NextDouble() * 1.5; }
        for (double t = 6; t < seconds; t += -Math.Log(1 - r.NextDouble()) * 3.4)
        {
            for (int i = 0; i < players; i++) if (back[i] > 0 && back[i] <= t) { m.rows.Add(new RecordedMatch.Row { t = back[i], type = "RESPAWN", a = i, b = -1, extra = "" }); back[i] = 0; }
            var live = Enumerable.Range(0, players).Where(i => back[i] == 0).ToList();
            var k = live.OrderBy(i => -Math.Pow(r.NextDouble(), 1 / skill[i])).First();
            var foes = live.Where(i => i != k && (!teams || i % 2 != k % 2)).ToList();
            if (foes.Count == 0) continue;
            int v = foes[r.Next(foes.Count)];
            bool nade = r.NextDouble() < 0.08, head = !nade && r.NextDouble() < 0.2, wall = !nade && r.NextDouble() < 0.05;
            float dist = (float)(3 + r.NextDouble() * 45);
            m.rows.Add(new RecordedMatch.Row { t = t - 0.4, type = "SHOT", a = k, b = -1, extra = "" });
            if (r.NextDouble() < 0.6) m.rows.Add(new RecordedMatch.Row { t = t - 0.3, type = "SHOT", a = v, b = -1, extra = "" });
            for (int h = r.Next(5); h > 0; h--) m.rows.Add(new RecordedMatch.Row { t = t - 0.25, type = "HIT", a = v, b = k, extra = "" });
            m.rows.Add(new RecordedMatch.Row { t = t, type = "KILL", a = k, b = v, gun = nade ? "Frag" : gun[k], dist = dist, zone = head ? "Head" : "Torso", extra = (wall ? "wb=1" : "wb=0") + ";type=" + (nade ? "Explosion" : "Bullet") });
            back[v] = t + 3;
        }
        if (seed % 4 == 0) m.rows.Add(new RecordedMatch.Row { t = seconds * 0.55, type = "BIG_FALL", a = -1, b = -1, extra = "" });
        m.rows.Sort((x, y) => x.t.CompareTo(y.t));
        return m;
    }
}
