// Tests of the backend of the LLM bots. No test framework: each check prints one line and the exit code is the number of failures.
//   dotnet run --project Tools/llmtest                                      offline: reader, wire, budget, people, head
//   dotnet run --project Tools/llmtest -- http://127.0.0.1:8765 20          and the whole way over HTTP against Tools/llm_standin.py,
//                                                                           started with the same speed (here --speed 20)
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text.Json;
using LR2.AI.LLM;

static partial class Program
{
    static int _fail, _pass;

    static void Check(string name, bool ok, string detail = "")
    {
        if (ok) _pass++; else _fail++;
        Console.WriteLine((ok ? "pass  " : "FAIL  ") + name + (detail.Length > 0 ? "  [" + detail + "]" : ""));
    }

    static bool Near(double a, double b, double tol) => Math.Abs(a - b) <= tol;

    static int Main(string[] args)
    {
        CultureInfo.CurrentCulture = new CultureInfo("de-DE");     // a comma as decimal sign must not leak into any text
        People();
        Population();
        Map();
        ReaderGood();
        ReaderBad();
        ReaderFuzz();
        Wire();
        Budget();
        Heads();
        StateLines();
        Endpoint();
        if (args.Length > 0) OverHttp(args[0].TrimEnd('/'), args.Length > 1 ? double.Parse(args[1], CultureInfo.InvariantCulture) : 1);
        Console.WriteLine($"{_pass} passed, {_fail} failed");
        return _fail;
    }

    // ================================================================ helpers
    static MindMap TestMap()
    {
        var l = new List<MindSpot>();
        void Add(float x, float y, float z, float w, bool high = false, bool narrow = false) => l.Add(new MindSpot { x = x, y = y, z = z, weight = w, high = high, narrow = narrow });
        Add(0.5f, 3.65f, 2.5f, 0.9f, true); Add(-17.6f, 3.65f, -2f, 0.8f, true); Add(20f, 5.2f, -4.8f, 0.75f, true); Add(20f, 5.2f, 5.2f, 0.6f, true);
        Add(-1f, 5.2f, 17f, 0.7f, true); Add(0f, 0.05f, -17f, 0.6f); Add(-9f, 0.05f, -17.5f, 0.5f); Add(9f, 0.05f, -17.5f, 0.5f);
        Add(0f, 1.25f, -10.8f, 0.55f); Add(0f, 0.05f, 10f, 0.5f); Add(12f, 0.05f, 0f, 0.5f); Add(-12f, 0.05f, 4f, 0.5f);
        Add(-4.9f, 0.05f, 2f, 0.6f, false, true); Add(4.9f, 0.05f, 2f, 0.6f, false, true);
        l.Add(new MindSpot { x = 28, z = 20, spawn = true }); l.Add(new MindSpot { x = -28, z = -20, spawn = true });
        return MindMap.Build(l);
    }

    static readonly string[] Keys4 = { "A", "B", "C", "D" };

    static LlmPlan[] Owns(MindMap map, int seed, int n = 4)
    {
        var a = new LlmPlan[n];
        for (int i = 0; i < n; i++)
            a[i] = LlmPlan.Own(LlmPeople.For(seed, i, n), map, new MindSituation { here = 2 }, new MindRandom(seed * 31 + i));
        return a;
    }

    static LlmPlanReader.Result Read(string text, MindMap map, out LlmPlan[] own, string[] keys = null, int seed = 5)
    {
        keys ??= Keys4;
        var o = own = Owns(map, seed, keys.Length);
        return LlmPlanReader.Read(text, keys, map, i => o[i]);
    }

    static bool InLimits(LlmPlan p, MindMap map)
    {
        foreach (int i in p.go) if (i < 0 || i >= map.Count) return false;
        return p.go.Length > 0 && p.go.Length <= 5 && p.stay >= 0 && p.stay <= 20 && p.hurtAt >= 0.1f && p.hurtAt <= 0.65f &&
               Enum.IsDefined(typeof(PlanNear), p.near) && Enum.IsDefined(typeof(PlanFar), p.far) && Enum.IsDefined(typeof(PlanLost), p.lost) &&
               p.me.Length <= 90 && p.why.Length <= 110 && !p.me.Contains('"') && !p.me.Contains('\n');
    }

    // ================================================================ people
    static void People()
    {
        var a = LlmPeople.For(1234, 0, 4);
        var b = LlmPeople.For(1234, 0, 4);
        Check("the same seed gives the same person", a.ToJson() == b.ToJson());
        Check("another bot is another person", LlmPeople.For(1234, 1, 4).ToJson() != a.ToJson());

        // four bots of one match are apart from each other, in every match
        double worst = 1, mean = 0;
        int n = 0;
        var values = new List<float>();
        for (int seed = 1; seed <= 400; seed++)
        {
            var p = new LlmPerson[4];
            for (int i = 0; i < 4; i++) p[i] = LlmPeople.For(seed * 7919, i, 4);
            for (int i = 0; i < 4; i++)
            {
                values.Add(p[i].courage);
                for (int j = 0; j < i; j++)
                {
                    double d = (Math.Abs(p[i].courage - p[j].courage) + Math.Abs(p[i].patience - p[j].patience) + Math.Abs(p[i].roaming - p[j].roaming) +
                                Math.Abs(p[i].grenades - p[j].grenades) + Math.Abs(p[i].calm - p[j].calm) + Math.Abs(p[i].skill - p[j].skill)) / 6;
                    worst = Math.Min(worst, d); mean += d; n++;
                }
            }
        }
        Check("four bots are four different people", worst > 0.05 && mean / n > 0.18, "mean distance " + (mean / n).ToString("0.000", CultureInfo.InvariantCulture) + ", smallest " + worst.ToString("0.000", CultureInfo.InvariantCulture));
        values.Sort();
        Check("a trait is the place among all people", Near(values[values.Count / 2], 0.5, 0.03) && Near(values[values.Count / 10], 0.1, 0.03) && Near(values[values.Count * 9 / 10], 0.9, 0.03),
              "10/50/90 %: " + values[values.Count / 10].ToString("0.00", CultureInfo.InvariantCulture) + " " + values[values.Count / 2].ToString("0.00", CultureInfo.InvariantCulture) + " " + values[values.Count * 9 / 10].ToString("0.00", CultureInfo.InvariantCulture));

        var odd = new LlmPerson { skill = float.NaN, hurtAt = 9f, decideSec = -1f, nearM = 50f, farM = 1f, grenadesPerMin = float.PositiveInfinity }.Checked();
        Check("a broken person is brought into the limits", odd.skill == 0.5f && odd.hurtAt <= 0.7f && odd.decideSec >= 0.2f && odd.farM > odd.nearM && odd.grenadesPerMin <= 8f && odd.character.Length > 0);

        var q = new LlmPerson { id = "row7", character = "tester", skill = 0.9f, body = { ["reactMs"] = 212.5f } }.Checked();
        bool json = Parses(q.ToJson(), out var root) && root.GetProperty("id").GetString() == "row7" && root.GetProperty("body").GetProperty("reactMs").GetDouble() == 212.5;
        Check("the person and the numbers of his body go into the log", json && q.Describe() == "tester: aims well", q.Describe());
        for (int i = 0; i < 4; i++) Console.WriteLine("      person: " + LlmPeople.For(99, i, 4).Describe());
    }

    static bool Parses(string s, out JsonElement root)
    {
        root = default;
        try { root = JsonDocument.Parse(s).RootElement; return true; }
        catch (JsonException) { return false; }
    }

    // ================================================================ map
    static void Map()
    {
        var m = TestMap();
        bool names = true, apart = true;
        for (int i = 0; i < m.Count; i++)
        {
            names &= m.places[i].name == "P" + (i + 1) && m.places[i].about.Length > 5;
            for (int j = 0; j < i; j++) apart &= m.Distance(i, j) > 3 || Math.Abs(m.places[i].y - m.places[j].y) > 2;
        }
        Check("the map becomes a dozen named places", m.Count == MindMap.MostPlaces && names && apart, m.Count + " places");
        Check("the nearest place is found", m.Nearest(m.places[4].x + 1, m.places[4].y, m.places[4].z) == 4);
        var none = MindMap.Build(null);
        Check("a map without points does not break a plan", none.Count == 0 && LlmPlan.Own(LlmPeople.For(1, 0, 1), none, new MindSituation { here = -1 }, new MindRandom(1)).go.Length == 0);
        var few = MindMap.Build(new[] { new MindSpot { x = 5, z = 5, spawn = true }, new MindSpot { x = -20, z = 5, spawn = true }, new MindSpot { x = 0, z = -20, spawn = true } });
        Check("a map with spawn areas only has places too", few.Count == 3, few.places[0].about);
    }

    // ================================================================ reader
    const string Good =
        "{\"A\":{\"me\":\"holds the roof\",\"go\":[\"P3\",\"P1\"],\"why\":\"good view\",\"stay\":9,\"near\":\"back\",\"far\":\"hold\",\"many\":\"leave\",\"unseen\":\"cover\"," +
        "\"hurt\":\"cover\",\"hurtAt\":50,\"ammo\":\"cover\",\"lost\":\"wait\",\"heard\":\"wait\",\"quiet\":\"listen\",\"nade\":\"often\",\"nadeFor\":[\"corner\",\"flush\"],\"pace\":\"slow\",\"change\":[\"death\"]}," +
        "\"B\":{\"me\":\"runs around\",\"go\":[\"P5\",\"P7\",\"P2\"],\"why\":\"look for a fight\",\"stay\":0,\"near\":\"push\",\"far\":\"close\",\"many\":\"fight\",\"unseen\":\"run\"," +
        "\"hurt\":\"fight\",\"hurtAt\":20,\"ammo\":\"fight\",\"lost\":\"chase\",\"heard\":\"go\",\"quiet\":\"seek\",\"nade\":\"rare\",\"nadeFor\":\"group\",\"pace\":\"fast\",\"change\":\"kill, quiet\"}," +
        "\"C\":{\"me\":\"careful\",\"go\":[\"P8\",\"P9\"],\"why\":\"edge\",\"stay\":4,\"near\":\"strafe\",\"far\":\"peek\",\"many\":\"cover\",\"unseen\":\"turn\"," +
        "\"hurt\":\"run\",\"hurtAt\":40,\"ammo\":\"away\",\"lost\":\"leave\",\"heard\":\"pass\",\"quiet\":\"edge\",\"nade\":\"none\",\"nadeFor\":[],\"pace\":\"normal\",\"change\":[\"losing\"]}," +
        "\"D\":{\"me\":\"tries the side\",\"go\":[\"P4\",\"P6\"],\"why\":\"behind them\",\"stay\":2,\"near\":\"push\",\"far\":\"leave\",\"many\":\"cover\",\"unseen\":\"run\"," +
        "\"hurt\":\"cover\",\"hurtAt\":35,\"ammo\":\"cover\",\"lost\":\"flank\",\"heard\":\"go\",\"quiet\":\"roam\",\"nade\":\"some\",\"nadeFor\":[\"escape\"],\"pace\":\"fast\",\"change\":[\"death\",\"losing\"]}}";

    static bool IsGood(LlmPlanReader.Result r) =>
        r.found == 4 && r.wordsOwn == 0 && r.plans[0].near == PlanNear.Back && r.plans[0].far == PlanFar.Hold && r.plans[0].hurtAt == 0.5f && r.plans[0].stay == 9 &&
        r.plans[0].nadeFor == (PlanNadeFor.Corner | PlanNadeFor.Flush) && r.plans[0].go.Length == 2 && r.plans[0].go[0] == 2 &&
        r.plans[1].lost == PlanLost.Chase && r.plans[1].go.Length == 3 && r.plans[1].go[1] == 6 && r.plans[1].change == (PlanChange.Kill | PlanChange.Quiet) &&
        r.plans[2].nade == PlanNades.None && r.plans[2].heard == PlanHeard.Pass && r.plans[2].ammo == PlanAmmo.Away && r.plans[2].hurt == PlanHurt.Run &&
        r.plans[3].quiet == PlanQuiet.Roam && r.plans[3].pace == PlanPace.Fast && r.plans[3].me == "tries the side" && r.plans[3].fromModel;

    static void ReaderGood()
    {
        var map = TestMap();
        var r = Read(Good, map, out _);
        Check("a correct answer is read word for word", IsGood(r) && r.note == "", r.found + " plans, note '" + r.note + "'");
        Check("words around it and a code fence", IsGood(Read("Sure, here are the plans:\n```json\n" + Good + "\n```\nHave fun {really}!", map, out _)));
        Check("a thinking block with a draft before it", IsGood(Read("<think>maybe {\"A\":{\"near\":\"push\",\"far\":\"hold\",\"many\":\"fight\",\"hurt\":\"run\",\"lost\":\"wait\"}} no</think>" + Good, map, out _)));
        Check("wrapped in another object", IsGood(Read("{\"plans\":" + Good + "}", map, out _)));
        Check("a list with names", IsGood(Read("{\"bots\":[" + Good.Substring(1, Good.Length - 2).Replace("\"A\":{", "{\"id\":\"A\",").Replace("\"B\":{", "{\"id\":\"B\",").Replace("\"C\":{", "{\"id\":\"Bot C\",").Replace("\"D\":{", "{\"id\":\"d\",") + "]}", map, out _)));
        Check("a list without names, in the order of the question", IsGood(Read("[" + Good.Substring(1, Good.Length - 2).Replace("\"A\":", "").Replace("\"B\":", "").Replace("\"C\":", "").Replace("\"D\":", "") + "]", map, out _)));
        Check("one plan too deep", IsGood(Read(Good.Replace("\"A\":{", "\"A\":{\"plan\":{").Replace("\"change\":[\"death\"]}", "\"change\":[\"death\"]}}"), map, out _)));
        Check("other names of the persons", IsGood(Read(Good.Replace("\"A\":", "\"Person A\":").Replace("\"B\":", "\"b\":").Replace("\"C\":", "\"C (careful)\":"), map, out _)));
        string loose = Good.Replace("\"near\"", "near").Replace("\"far\":\"hold\"", "far: 'hold'").Replace("\"lost\":\"chase\"", "\"lost\":chase").Replace("]}", "],}").Replace("},\"B\"", "}, // the next one\n\"B\"");
        Check("names without quotes, single quotes, commas too many, comments", IsGood(Read(loose, map, out _)));
        Check("curly quotes", IsGood(Read(Good.Replace("\"near\":\"back\"", "\u201Cnear\u201D:\u201Cback\u201D"), map, out _)));
        Check("a quote inside a text", IsGood(Read(Good.Replace("good view", "he said \"stay up\", so"), map, out _)));
        Check("a forgotten comma", IsGood(Read(Good.Replace("\"stay\":9,\"near\"", "\"stay\":9,\"near\"").Replace("\"far\":\"hold\",", "\"far\":\"hold\" "), map, out _)));
        Check("two objects one after the other", IsGood(Read(Good.Replace("},\"C\"", "}}\n{\"C\""), map, out _)));

        r = Read("{\"A\":{\"route\":\"P3 (high ground) then p5\",\"stay\":\"12 seconds\",\"close\":\"Push forward!\",\"far\":\"take a peek\",\"many\":\"Get into cover\",\"unseen\":\"keeps moving\"," +
                 "\"hurt\":\"retreat and heal\",\"hurtAt\":\"40%\",\"low_ammo\":\"reload behind something\",\"lost\":\"FLANK left\",\"noise\":\"investigate\",\"quiet\":\"look for them at the spawn\"," +
                 "\"grenades\":\"lots\",\"grenadesFor\":\"clear rooms and corners\",\"speed\":\"Sprint\",\"until\":\"I die or get bored\"}}", map, out _);
        var p = r.plans[0];
        Check("whole sentences and other spellings", p != null && r.found == 1 && p.go.Length == 2 && p.go[0] == 2 && p.go[1] == 4 && p.stay == 12 && p.near == PlanNear.Push && p.far == PlanFar.Peek &&
              p.many == PlanMany.Cover && p.unseen == PlanUnseen.Run && p.hurt == PlanHurt.Cover && Near(p.hurtAt, 0.4, 1e-4) && p.ammo == PlanAmmo.Cover && p.lost == PlanLost.Flank &&
              p.heard == PlanHeard.Go && p.quiet == PlanQuiet.Seek && p.nade == PlanNades.Often && p.nadeFor == (PlanNadeFor.Flush | PlanNadeFor.Corner) && p.pace == PlanPace.Fast &&
              p.change == (PlanChange.Death | PlanChange.Quiet), p == null ? "none" : p.ToJson(map));

        r = Read("{\"near\":\"push\",\"far\":\"hold\",\"many\":\"fight\",\"hurt\":\"run\",\"lost\":\"wait\",\"go\":[1,\"2\"]}", map, out var own1, new[] { "A" });
        Check("one bot without a letter", r.found == 1 && r.plans[0].near == PlanNear.Push && r.plans[0].go[0] == 0 && r.plans[0].go[1] == 1 && r.plans[0].heard == own1[0].heard && r.plans[0].wordsOwn > 0);
        Check("a plan can be written and read again", Read("{\"A\":" + r.plans[0].ToJson(map) + "}", map, out _, new[] { "A" }).plans[0].SameWords(r.plans[0]) == 11);
    }

    static void ReaderBad()
    {
        var map = TestMap();
        var r = Read("I am sorry, I cannot help with that.", map, out _);
        Check("no JSON at all", r.found == 0 && r.note.Contains("no JSON"), r.note);
        Check("an empty text and null", Read("", map, out _).found == 0 && Read(null, map, out _).found == 0);
        r = Read("{\"error\":\"overloaded\"}", map, out _);
        Check("JSON without persons", r.found == 0 && r.note.Contains("no person"), r.note);
        r = Read("{\"A\":{\"near\":\"push\"},\"B\":{}}", map, out _);
        Check("too few words are not a plan", r.found == 0 && r.refused == 2, r.note);

        int cut = Good.IndexOf("\"C\":", StringComparison.Ordinal) + 130;
        r = Read(Good.Substring(0, cut), map, out _);
        Check("an answer cut off in the middle of the third person", r.found == 3 && r.plans[3] == null && r.plans[2].far == PlanFar.Peek && r.note.Contains("cut off"), r.note);

        r = Read(Good.Replace("[\"P3\",\"P1\"]", "[\"P99\",\"north\",0,-4]").Replace("\"stay\":9", "\"stay\":-50").Replace("\"hurtAt\":50", "\"hurtAt\":\"high\"").Replace("\"far\":\"hold\"", "\"far\":\"banana\""), map, out var own);
        Check("wrong places, numbers and words come from the person himself", r.found == 4 && InLimits(r.plans[0], map) && r.plans[0].SamePlaces(own[0]) &&
              r.plans[0].stay == own[0].stay && r.plans[0].hurtAt == own[0].hurtAt && r.plans[0].far == own[0].far && r.plans[0].wordsOwn == 4, r.plans[0].wordsOwn + " words of his own");

        r = Read(Good.Replace("\"stay\":9", "\"stay\":500").Replace("\"hurtAt\":50", "\"hurtAt\":99").Replace("[\"P3\",\"P1\"]", "[\"P3\",\"P3\",\"P1\",\"P2\",\"P4\",\"P5\",\"P6\",\"P7\"]"), map, out _);
        Check("numbers and lists are cut to size", InLimits(r.plans[0], map) && r.plans[0].stay == 20 && r.plans[0].hurtAt == 0.65f && r.plans[0].go.Length == 5);

        string same = Good.Substring(Good.IndexOf("\"A\":", StringComparison.Ordinal) + 4, Good.IndexOf(",\"B\":", StringComparison.Ordinal) - Good.IndexOf("\"A\":", StringComparison.Ordinal) - 4);
        r = Read("{\"A\":" + same + ",\"B\":" + same + ",\"C\":" + same + ",\"D\":" + same + "}", map, out _);
        bool differ = true;
        for (int i = 1; i < 4; i++) for (int j = 0; j < i; j++) differ &= !(r.plans[i].SamePlaces(r.plans[j]) && r.plans[i].SameWords(r.plans[j]) >= 11);
        Check("the same plan for everybody is mixed with their own", r.twins == 3 && differ, r.note);
        Check("deep nesting does not end the program", Read(new string('[', 50000) + new string('{', 50000), map, out _).found == 0);
    }

    static void ReaderFuzz()
    {
        var map = TestMap();
        var rnd = new Random(7);
        int plans = 0, bad = 0;
        string junk = "{}[]\",:'\\/ PA1\n\u201C}";
        for (int k = 0; k < 20000; k++)
        {
            var c = new List<char>(Good);
            int edits = 1 + rnd.Next(12);
            for (int e = 0; e < edits; e++)
            {
                int at = rnd.Next(c.Count);
                switch (rnd.Next(4))
                {
                    case 0: c.RemoveAt(at); break;
                    case 1: c.Insert(at, junk[rnd.Next(junk.Length)]); break;
                    case 2: c[at] = junk[rnd.Next(junk.Length)]; break;
                    default: if (rnd.Next(4) == 0) c.RemoveRange(at, c.Count - at); break;
                }
                if (c.Count == 0) c.Add('{');
            }
            try
            {
                var r = Read(new string(c.ToArray()), map, out _, seed: k);
                foreach (var p in r.plans) if (p != null) { plans++; if (!InLimits(p, map)) bad++; }
            }
            catch (Exception ex) { bad++; if (bad < 4) Console.WriteLine("      " + ex); }
        }
        Check("20000 damaged answers: nothing breaks and every plan is within the limits", bad == 0, "still " + (plans / 800.0).ToString("0", CultureInfo.InvariantCulture) + " % of the plans read");
    }

    // ================================================================ wire
    static LlmReply Reply(int status, string text, params string[] headers)
    {
        var d = new Dictionary<string, string>();
        for (int i = 0; i + 1 < headers.Length; i += 2) d[headers[i]] = headers[i + 1];
        return LlmWire.Read(status, text, h => d.TryGetValue(h, out string v) ? v : null, null, false, 0.4);
    }

    static string Err(string msg, string code = "") => JsonSerializer.Serialize(new { error = new { message = msg, type = "x", code } });

    static void Wire()
    {
        string user = "He said \"go\"\nC:\\maps\ttab \u0001 end";
        string body = LlmWire.Body("openai/gpt-oss-120b", LlmPrompt.Rules, user, 900, 0.75, true);
        bool ok = Parses(body, out var root) && root.GetProperty("model").GetString() == "openai/gpt-oss-120b" && root.GetProperty("temperature").GetDouble() == 0.75 &&
                  root.GetProperty("max_tokens").GetInt32() == 900 && root.GetProperty("response_format").GetProperty("type").GetString() == "json_object" &&
                  root.GetProperty("reasoning_effort").GetString() == "low" && root.GetProperty("messages")[0].GetProperty("content").GetString() == LlmPrompt.Rules &&
                  root.GetProperty("messages")[1].GetProperty("content").GetString() == user;
        Check("the request is proper JSON", ok);
        Check("each model gets the switches it knows", LlmWire.Body("qwen/qwen3.8-27b", "", "", 1, 0, false).Contains("\"reasoning_effort\":\"none\"") && !LlmWire.Body("other", "", "", 1, 0, false).Contains("reasoning"));

        string answer = JsonSerializer.Serialize(new { choices = new[] { new { index = 0, message = new { role = "assistant", content = Good }, finish_reason = "stop" } }, usage = new { prompt_tokens = 712, completion_tokens = 488, prompt_tokens_details = new { cached_tokens = 256 } } });
        var r = Reply(200, answer, "x-ratelimit-limit-requests", "100", "x-ratelimit-remaining-requests", "87", "x-ratelimit-limit-tokens", "8000", "x-ratelimit-remaining-tokens", "7403", "x-ratelimit-reset-tokens", "4.4775s");
        Check("a good answer with its headers", r.Ok && r.content == Good && r.promptTokens == 712 && r.completionTokens == 488 && r.cachedTokens == 256 && r.dayLimit == 100 && r.dayLeft == 87 && r.tokenLimit == 8000 && r.tokensLeft == 7403 && Near(r.tokenResetSec, 4.4775, 1e-6));

        // the words of the real refusals of 12-22, with another account number
        r = Reply(429, Err("Rate limit reached for model `openai/gpt-oss-20b` in organization `org_01abcDEF` service tier `on_demand` on requests per minute (RPM): Limit 10, Used 10, Requested 1. Please try again in 6s. Need more tokens? Upgrade", "rate_limit_exceeded"));
        Check("429 of the minute", r.kind == LlmAnswer.Minute && r.waitSec == 6 && r.limit == 10 && r.used == 10 && !r.error.Contains("01abcDEF") && r.error.Contains("org_***"), r.error.Substring(0, 60));
        r = Reply(429, Err("Rate limit reached for model `openai/gpt-oss-20b` in organization `org_01abcDEF` service tier `on_demand` on requests per day (RPD): Limit 100, Used 100, Requested 1. Please try again in 14m24s. Need more tokens?"));
        Check("429 of the day", r.kind == LlmAnswer.Day && r.waitSec == 864 && r.limit == 100);
        r = Reply(429, Err("Rate limit reached for model `m` on tokens per minute (TPM): Limit 8000, Used 7900, Requested 1500. Please try again in 10.5s."));
        Check("429 of the tokens", r.kind == LlmAnswer.Tokens && Near(r.waitSec, 10.5, 1e-9) && r.limit == 8000);
        r = Reply(429, Err("on tokens per day (TPD): Limit 200000, Used 199999, Requested 900. Please try again in 6m28.8s."));
        Check("429 of the tokens of the day", r.kind == LlmAnswer.TokensDay && Near(r.waitSec, 388.8, 1e-6));
        r = Reply(429, "<html>slow down</html>", "retry-after", "17");
        Check("429 without words takes the header", r.kind == LlmAnswer.Minute && r.waitSec == 17 && r.limit == 0);
        r = Reply(404, Err("The model `llama-3.1-8b-instant` does not exist or you do not have access to it.", "model_not_found"));
        Check("404 of a model that is gone", r.kind == LlmAnswer.Gone);
        Check("404 of a wrong address is no reason to give up the model", Reply(404, "Not Found").kind == LlmAnswer.Server);
        Check("400 of a retired model", Reply(400, Err("The model `x` has been decommissioned and is no longer supported.", "model_decommissioned")).kind == LlmAnswer.Gone);
        r = Reply(400, JsonSerializer.Serialize(new { error = new { message = "Failed to generate JSON. Please adjust your prompt. See 'failed_generation' for more details.", type = "invalid_request_error", code = "json_validate_failed", failed_generation = Good.Substring(0, 900) } }));
        Check("400 with JSON the service did not like: what the model wrote is kept", r.kind == LlmAnswer.BadJson && r.HasText && r.content == Good.Substring(0, 900));
        Check("401, 413, 498, 503, 500", Reply(401, Err("Invalid API Key")).kind == LlmAnswer.BadKey && Reply(413, Err("Request too large for model")).kind == LlmAnswer.TooLarge &&
              Reply(498, "").kind == LlmAnswer.Busy && Reply(503, "").kind == LlmAnswer.Busy && Reply(500, "oops").kind == LlmAnswer.Server);
        Check("no connection and no answer in time", LlmWire.Read(0, null, null, "Cannot resolve destination host", false, 0).kind == LlmAnswer.NoNet && LlmWire.Read(0, null, null, "Request timeout", true, 15).kind == LlmAnswer.Slow);
        Check("an answer without words", Reply(200, "{\"choices\":[{\"message\":{\"content\":null}}]}").kind == LlmAnswer.Empty && Reply(200, "<html>").kind == LlmAnswer.Empty && Reply(200, "").kind == LlmAnswer.Empty);
        bool dur = true;
        foreach (var (s, v) in new[] { ("6s", 6.0), ("14m24s", 864.0), ("2m59.56s", 179.56), ("1h3m2.5s", 3782.5), ("740ms", 0.74), ("7.66", 7.66), ("1d", 86400.0) })
            dur &= LlmWire.TryDuration(s, out double got) && Near(got, v, 1e-9);
        Check("times in every spelling", dur && !LlmWire.TryDuration("soon", out _) && !LlmWire.TryDuration("", out _));

        var map = TestMap();
        var people = new List<PersonReport>();
        for (int i = 0; i < 4; i++)
        {
            var pr = new PersonReport { key = LlmPrompt.Letter(i), who = LlmPeople.For(3, i, 4).Describe(), health = 70, magazine = 45, grenades = 1, here = i, kills = 3, deaths = 5, rank = 3, of = 6, plan = Owns(map, 5)[i].Short(map) };
            pr.happened.Add("20 s ago killed by E3 (18 m, not seen before)"); pr.happened.Add("50 s ago killed E1 at P3");
            pr.knows.Add("E2 seen 12 s ago at P3"); pr.knows.Add("shots 5 s ago near P8");
            people.Add(pr);
        }
        string q = LlmPrompt.User(new MatchReport { map = "Test_Map 1", mode = "everybody against everybody", players = 6, secondsLeft = 190 }, map, people);
        int all = LlmPrompt.Tokens(LlmPrompt.Rules) + LlmPrompt.Tokens(q);
        Check("the question for four bots is short", all < 1300 && q.Contains("Map TestMap 1: P1"), "about " + LlmPrompt.Tokens(LlmPrompt.Rules) + " tokens of rules + " + LlmPrompt.Tokens(q) + "; before it was 480 to 680 for each bot");
        Console.WriteLine("      " + q.Replace("\n", "\n      "));
    }
}
