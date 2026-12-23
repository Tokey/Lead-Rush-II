using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Threading;
using LR2.AI.LLM;

/// <summary>The service inside the test: limits per model as the free plan has them, answers as text and headers, so that every
/// match below goes through the same reader as in the game. Its clock is the clock of the test.</summary>
sealed class Service
{
    public int rpm = 10, rpd = 100, tpm = 8000;
    public readonly HashSet<string> gone = new HashSet<string>();
    public bool down, badKey;
    /// <summary>Requests a minute somebody else makes with the same key.</summary>
    public int others;
    /// <summary>What the model writes; null = good plans.</summary>
    public Func<int, string> text;
    public Func<int, bool> slow;
    public int asked, refused;
    public readonly List<(double at, string model, int status)> log = new List<(double, string, int)>();
    readonly Dictionary<string, List<double>> _minute = new Dictionary<string, List<double>>();
    readonly Dictionary<string, (double used, double at)> _day = new Dictionary<string, (double, double)>();

    public void UseUp(string model, double now, int n) => _day[model] = (Used(model, now) + n, now);
    double Used(string model, double now) => _day.TryGetValue(model, out var d) ? Math.Max(0, d.used - (now - d.at) * rpd / 86400.0) : 0;

    public LlmReply Ask(string model, double now, int tokens, string good)
    {
        asked++;
        LlmReply Answer(int status, string body, double sec, Dictionary<string, string> h = null)
        {
            log.Add((now, model, status));
            if (status == 429) refused++;
            return LlmWire.Read(status, body, n => h != null && h.TryGetValue(n, out string v) ? v : null, status == 0 ? "Cannot connect to destination host" : null, status == 0 && sec > 10, sec);
        }
        static string Err(string m, string code) => JsonSerializer.Serialize(new { error = new { message = m, type = "requests", code } });
        if (down) return Answer(0, null, 2.0);
        if (badKey) return Answer(401, Err("Invalid API Key", "invalid_api_key"), 0.2);
        if (gone.Contains(model)) return Answer(404, Err("The model `" + model + "` does not exist or you do not have access to it.", "model_not_found"), 0.2);
        if (!_minute.TryGetValue(model, out var min)) _minute[model] = min = new List<double>();
        min.RemoveAll(t => now - t >= 60);
        if (min.Count + others >= rpm)
        {
            double wait = min.Count > 0 ? 60 - (now - min[0]) : 6;
            return Answer(429, Err("Rate limit reached for model `" + model + "` in organization `org_x1` service tier `on_demand` on requests per minute (RPM): Limit " + rpm + ", Used " + rpm +
                ", Requested 1. Please try again in " + Math.Max(1, wait).ToString("0.##", CultureInfo.InvariantCulture) + "s. Need more tokens?", "rate_limit_exceeded"), 0.1);
        }
        double used = Used(model, now);
        if (used + 1 > rpd)
        {
            double wait = (used + 1 - rpd) * 86400.0 / rpd;
            return Answer(429, Err("Rate limit reached for model `" + model + "` in organization `org_x1` service tier `on_demand` on requests per day (RPD): Limit " + rpd + ", Used " + rpd +
                ", Requested 1. Please try again in " + (int)(wait / 60) + "m" + (int)(wait % 60) + "s. Need more tokens?", "rate_limit_exceeded"), 0.1);
        }
        min.Add(now);
        _day[model] = (used + 1, now);
        if (slow != null && slow(asked)) return Answer(0, null, 15.0);
        var head = new Dictionary<string, string>
        {
            { "x-ratelimit-limit-requests", rpd.ToString(CultureInfo.InvariantCulture) }, { "x-ratelimit-remaining-requests", ((int)(rpd - used - 1)).ToString(CultureInfo.InvariantCulture) },
            { "x-ratelimit-limit-tokens", tpm.ToString(CultureInfo.InvariantCulture) }, { "x-ratelimit-remaining-tokens", Math.Max(0, tpm - tokens).ToString(CultureInfo.InvariantCulture) }
        };
        string content = text != null ? text(asked) : good;
        return Answer(200, JsonSerializer.Serialize(new { choices = new[] { new { message = new { role = "assistant", content } } }, usage = new { prompt_tokens = 1100, completion_tokens = 520 } }), 0.4, head);
    }
}

static partial class Program
{
    static readonly string[] Three = { "openai/gpt-oss-120b", "openai/gpt-oss-20b", "qwen/qwen3.8-27b" };

    // ================================================================ one match with the asker, on the clock of the test
    static LlmAsker Play(Service s, LlmBudget b, double from, double length, int toCome, string[] models, int seed = 1, double everyDeath = 9, List<double> got = null)
    {
        var map = TestMap();
        var a = new LlmAsker(b, models, length, toCome, from, seed);
        double answerAt = 0, death = everyDeath;
        LlmReply pending = null;
        for (double t = 0; t < length; t += 0.25)
        {
            double now = from + t;
            if (t > death) { a.pacer.Urge(0.34f); death += everyDeath; }
            if (pending != null && now >= answerAt)
            {
                int plans = pending.HasText ? Read(pending.content, map, out _).found : 0;
                a.Got(pending, plans, now, length - t);
                if (plans > 0) got?.Add(t);
                pending = null;
            }
            if (a.Want(now, length - t, 1700, out string model))
            {
                a.Sent(model, now);
                pending = s.Ask(model, now, 1700, Good);
                answerAt = now + pending.seconds;
            }
        }
        a.Dropped(from + length);
        return a;
    }

    static string Show(LlmAsker a) => a.Requests + " asked, " + a.Answers + " answers, " + a.CountsJson();

    static void Budget()
    {
        // ---- the wanted case: 5 minutes, 4 bots, 10 a minute, 100 a day
        var s = new Service();
        var b = new LlmBudget();
        var got = new List<double>();
        var a = Play(s, b, 0, 300, 1, Three, got: got);
        double gap = got.Count > 0 ? Math.Max(got[0], 300 - got[got.Count - 1]) : 999;
        for (int i = 1; i < got.Count; i++) gap = Math.Max(gap, got[i] - got[i - 1]);
        Check("a match of 5 minutes with 4 bots stays far under 10 a minute and 100 a day", s.refused == 0 && a.Answers >= 5 && a.Answers <= 10 && a.Plans == a.Answers * 4 && s.asked == a.Answers, Show(a));
        Check("the first plans come within the first seconds and never later than 100 s after the last", got[0] < 5 && gap <= 105, "first after " + got[0].ToString("0.0", CultureInfo.InvariantCulture) + " s, longest gap " + gap.ToString("0", CultureInfo.InvariantCulture) + " s");

        // ---- a whole session on one model only
        s = new Service(); b = new LlmBudget();
        int least = 99, all = 0;
        double at = 0;
        for (int m = 0; m < 12; m++) { a = Play(s, b, at, 300, 12 - m, new[] { Three[0] }, m); least = Math.Min(least, a.Answers); all += a.Answers; at += 330; }
        Check("12 matches of 5 minutes on one model of 100 a day: no refusal, answers in every match", s.refused == 0 && least >= 5, all + " answers, at least " + least + " in a match");

        // ---- 40 matches on one model: more than the day holds
        s = new Service(); b = new LlmBudget(); least = 99; at = 0; int none = 0;
        for (int m = 0; m < 40; m++) { a = Play(s, b, at, 300, 40 - m, new[] { Three[0] }, m); if (a.Answers == 0) none++; least = Math.Min(least, a.Answers); at += 330; }
        Check("40 matches on one model share the day", s.refused == 0 && none == 0, "at least " + least + " answers in a match, " + s.asked + " requests in all");

        // ---- the day is used up from outside
        s = new Service(); b = new LlmBudget();
        s.UseUp(Three[0], 0, 100);
        a = Play(s, b, 0, 300, 1, Three);
        Check("the first model is used up for the day: one refusal, then the next model", a.Count(LlmAnswer.Day) == 1 && a.Answers >= 5 && a.Model == Three[1], Show(a));
        a = Play(s, b, 330, 300, 1, Three);
        Check("the next match remembers that", a.Count(LlmAnswer.Day) == 0 && a.Answers >= 5, Show(a));

        s = new Service(); b = new LlmBudget();
        foreach (string m in Three) s.UseUp(m, 0, 130);
        int calls = 0;
        for (int m = 0; m < 4; m++) { a = Play(s, b, m * 330, 300, 4 - m, Three, m); calls += a.Requests; }
        Check("everything used up: a handful of refusals in 4 matches (today: 40 in one)", calls <= 9 && a.Answers == 0 && a.StateLine(true).Contains("THE LIMIT OF THE DAY"), calls + " calls; " + a.StateLine(true));

        // ---- dead models
        s = new Service(); b = new LlmBudget(); s.gone.Add(Three[0]); s.gone.Add(Three[1]);
        a = Play(s, b, 0, 300, 2, Three);
        var a2 = Play(s, b, 330, 300, 1, Three);
        Check("a model that is gone is asked once and never again", a.Count(LlmAnswer.Gone) == 2 && a2.Count(LlmAnswer.Gone) == 0 && a.Answers >= 5 && a2.Answers >= 5, Show(a) + " / " + Show(a2));
        s = new Service(); b = new LlmBudget(); foreach (string m in Three) s.gone.Add(m);
        a = Play(s, b, 0, 300, 1, Three);
        Check("no model left", a.Requests == 3 && a.Answers == 0 && a.StateLine(true).Contains("NO MODEL"), a.StateLine(true));

        // ---- no net, net comes back, key turned down, no key
        s = new Service { down = true }; b = new LlmBudget();
        a = Play(s, b, 0, 300, 1, Three);
        Check("no connection: a few tries in 5 minutes", a.Requests >= 3 && a.Requests <= 8 && a.StateLine(true).Contains("NO CONNECTION"), a.Requests + " tries; " + a.StateLine(true));
        s.down = false;
        a = Play(s, b, 330, 300, 1, Three);
        Check("the connection is back in the next match", a.Answers >= 5, Show(a));
        s = new Service { badKey = true }; b = new LlmBudget();
        a = Play(s, b, 0, 300, 1, Three);
        a2 = Play(s, b, 330, 300, 1, Three);
        Check("a key that is not accepted: one request in the whole session", s.asked == 1 && a2.StateLine(true).Contains("THE KEY WAS NOT ACCEPTED"), a2.StateLine(true));
        s = new Service(); b = new LlmBudget();
        a = new LlmAsker(b, Three, 300, 1, 0, 1) { HasKey = false };
        bool asked = false;
        for (double t = 0; t < 300; t += 0.25) asked |= a.Want(t, 300 - t, 1500, out _);
        Check("without a key nothing is asked", !asked && a.StateLine(true).StartsWith("LLM: NO KEY FOUND."), a.StateLine(true));

        // ---- somebody else uses the same key
        s = new Service { others = 9 }; b = new LlmBudget();
        a = Play(s, b, 0, 300, 1, Three);
        Check("another program takes 9 of the 10 requests of every minute", a.Answers >= 4 && a.Count(LlmAnswer.Minute) <= 8, Show(a));
        s = new Service { others = 10 }; b = new LlmBudget();
        a = Play(s, b, 0, 300, 1, Three);
        Check("another program takes all of them", a.Answers == 0 && a.Requests <= 40 && a.StateLine(true).Contains("LIMIT OF THE MINUTE"), Show(a));

        // ---- limits are learned
        b = new LlmBudget();
        b.Got("m", 0, Reply(429, Err("on requests per minute (RPM): Limit 3, Used 3, Requested 1. Please try again in 20s.")));
        Check("a smaller limit is learned from the refusal", b.Of("m").minuteLimit == 3 && !b.Ready("m", 10, 0, out double w, out var why) && why == LlmAnswer.Minute && Near(w, 10.5, 0.01) && b.Ready("m", 20.6, 0, out _, out _));
        b.Sent("m", 21);
        Check("and kept from then on", !b.Ready("m", 30, 0, out w, out why) && why == LlmAnswer.Minute && Near(w, 51, 0.01), "again after " + w.ToString("0.0", CultureInfo.InvariantCulture) + " s");
        b = new LlmBudget();
        b.Sent("m", 0);
        b.Got("m", 0.4, Reply(200, JsonSerializer.Serialize(new { choices = new[] { new { message = new { content = "x" } } } }), "x-ratelimit-limit-requests", "1000", "x-ratelimit-remaining-requests", "2", "x-ratelimit-limit-tokens", "6000", "x-ratelimit-remaining-tokens", "500"));
        Check("the headers name the limits of the day and the tokens", b.Of("m").dayLimit == 1000 && Near(b.Of("m").DayLeft(0.4), 2, 0.01) && !b.Ready("m", 5, 1500, out w, out why) && why == LlmAnswer.Tokens && Near(w, 5.4, 0.1), "wait " + w.ToString("0.0", CultureInfo.InvariantCulture) + " s for tokens");
        Check("the day gives requests back one by one", Near(b.Of("m").DayLeft(0.4 + 864), 12, 0.1));

        // ---- answers nobody can read
        s = new Service { text = i => "Sorry, no." }; b = new LlmBudget();
        a = Play(s, b, 0, 300, 1, Three);
        Check("answers without a plan do not eat up the day", a.Answers == 0 && a.Requests <= 8 && a.StateLine(true).Contains("COULD NOT BE READ"), Show(a) + "; " + a.StateLine(true));
        s = new Service { text = i => i % 2 == 0 ? Good : "{\"A\":" }; b = new LlmBudget();
        a = Play(s, b, 0, 300, 1, Three);
        Check("every second answer is broken", a.Answers >= 2 && a.StateLine(true).Contains("WITHOUT USE"), a.StateLine(true));
        s = new Service { slow = i => true }; b = new LlmBudget();
        a = Play(s, b, 0, 300, 1, Three);
        Check("no answer in time, again and again", a.Requests <= 12 && a.StateLine(true).Contains("IN TIME"), Show(a));
        s = new Service { slow = i => i == 1 }; b = new LlmBudget();
        a = Play(s, b, 0, 300, 1, Three);
        Check("one slow answer: the next model at once", a.Answers >= 5 && a.Count(LlmAnswer.Slow) == 1, Show(a));

        Check("the state of the budget is proper JSON", Parses("{\"b\":" + b.ToJson(300) + ",\"c\":" + a.CountsJson() + "}", out _));
        Check("short and long matches", LlmPacer.Wanted(60) == 2 && LlmPacer.Wanted(300) == 6 && LlmPacer.Wanted(3600) == 12);
    }

    // ================================================================ heads
    static MindSense Calm(float now) => new MindSense
    {
        now = now, health = 1, ammo = 1, sinceSeen = 1e6f, sinceHit = 1e6f, sinceMiss = 1e6f, sinceHeard = 1e6f, heardDistance = 1e6f,
        placeDistance = 20, noiseDistance = 1e6f, situation = new MindSituation { here = 0 }
    };

    static float Pct(List<float> l, double p) { l.Sort(); return l[(int)Math.Min(l.Count - 1, p * l.Count)]; }
    static string F(double v, string f = "0.00") => v.ToString(f, CultureInfo.InvariantCulture);

    static void Heads()
    {
        var map = TestMap();
        const float dt = 0.05f;

        // ---- somebody comes into view: how long until the feet change
        var times = new List<float>();
        var closest = new List<float>();
        for (int match = 0; match < 300; match++)
        {
            var at = new List<float>();
            for (int i = 0; i < 4; i++)
            {
                var m = new MindCore(LlmPeople.For(match, i, 4), map, match * 10 + i);
                float t = 0;
                for (; t < 5; t += dt) { var c = Calm(t); m.Step(c); }
                float from = t;
                while (m.Fight == MindFight.None && t < from + 5) { t += dt; var c = Calm(t); c.sees = true; c.knowsOne = true; c.distance = 14; c.seenLately = 1; c.sinceSeen = 0; m.Step(c); }
                at.Add(t - from);
                times.Add(t - from);
            }
            at.Sort();
            float g = 9;
            for (int i = 1; i < 4; i++) g = Math.Min(g, at[i] - at[i - 1]);
            closest.Add(g);
        }
        Check("a changed decision takes a human time after an enemy comes into view", Pct(times, 0.5) > 0.3 && Pct(times, 0.5) < 0.6 && Pct(times, 0.05) >= 0.15 && Pct(times, 0.85) < 1.1 && Pct(times, 0.99) < 4.5,
              "5/50/95 %: " + F(Pct(times, 0.05)) + " " + F(Pct(times, 0.5)) + " " + F(Pct(times, 0.95)) + " s");
        int same = closest.FindAll(x => x < 0.03f).Count;
        Check("the bots of a match do not decide in the same moment", same < 300 * 0.45, "in " + (same * 100 / 300) + " % of 300 matches two of four within 50 ms");

        // ---- a glimpse
        int moved = 0;
        for (int k = 0; k < 500; k++)
        {
            var m = new MindCore(LlmPeople.For(k, 0, 1), map, k);
            float t = 0;
            for (; t < 5; t += dt) m.Step(Calm(t));
            for (int i = 0; i < 2; i++) { t += dt; var c = Calm(t); c.sees = true; c.knowsOne = true; c.distance = 14; c.sinceSeen = 0; m.Step(c); }
            float seen = t;
            for (; t < seen + 4; t += dt) { var c = Calm(t); c.knowsOne = true; c.sinceSeen = t - seen; m.Step(c); if (m.Fight != MindFight.None || m.Lost) moved++; }
        }
        Check("a glimpse of a tenth of a second changes nothing", moved == 0, moved.ToString());

        // ---- the hit out of nowhere
        var turn = new int[3];
        times.Clear();
        for (int k = 0; k < 3000; k++)
        {
            var m = new MindCore(LlmPeople.For(k, k % 4, 4), map, k);
            float t = 0;
            for (; t < 5; t += dt) m.Step(Calm(t));
            float hit = t;
            for (; t < hit + 3; t += dt) { var c = Calm(t); c.health = 0.7f; c.sinceHit = (t - hit) % 0.3f; m.Step(c); if (m.Unseen) { times.Add(t - hit); turn[(int)m.UnseenWay]++; break; } }
        }
        Check("shot at from out of view: about six in ten turn round, and after a time", turn[0] > 3000 * 0.5 && turn[0] < 3000 * 0.7 && times.Count > 2900 && Pct(times, 0.5) > 0.3 && Pct(times, 0.5) < 0.75,
              "turn " + turn[0] * 100 / times.Count + " %, cover " + turn[1] * 100 / times.Count + " %, run on " + turn[2] * 100 / times.Count + " %; median " + F(Pct(times, 0.5)) + " s");

        // ---- hurt or shot at a second time in the same trouble: the body has to hear of it (a new serial), or it runs to an old place
        int again = 0, silent = 0;
        for (int k = 0; k < 400; k++)
        {
            var m = new MindCore(LlmPeople.For(k, k % 4, 4), map, k);
            float t = 0;
            for (; t < 5; t += dt) m.Step(Calm(t));
            bool hurtWas = false, unseenWas = false;
            int hurtSerial = 0, unseenSerial = 0;
            for (; t < 60; t += dt)
            {
                var c = Calm(t); c.health = 0.1f; c.sinceHit = t % 0.3f; m.Step(c);
                if (m.Hurt && !hurtWas) { if (hurtSerial > 0) { again++; if (m.HurtSerial == hurtSerial) silent++; } hurtSerial = m.HurtSerial; }
                if (m.Unseen && !unseenWas) { if (unseenSerial > 0) { again++; if (m.UnseenSerial == unseenSerial) silent++; } unseenSerial = m.UnseenSerial; }
                hurtWas = m.Hurt; unseenWas = m.Unseen;
            }
        }
        Check("trouble that comes back is a new one for the body", again > 1000 && silent == 0, again + " times again, " + silent + " without a new number");

        // ---- a plan from the model
        var plan = Read(Good, map, out _).plans[1];
        int inFight = 0, early = 0;
        times.Clear();
        for (int k = 0; k < 300; k++)
        {
            var m = new MindCore(LlmPeople.For(k, 0, 1), map, k);
            float t = 0;
            for (; t < 60; t += dt) m.Step(Calm(t));
            m.Offer(plan, t);
            float offer = t;
            for (; t < offer + 20; t += dt) { var c = Calm(t); c.sees = true; c.knowsOne = true; c.distance = 14; c.sinceSeen = 0; m.Step(c); if (m.Plan == plan) inFight++; }
            float end = t;
            for (; t < end + 60; t += dt) { var c = Calm(t); c.knowsOne = true; c.sinceSeen = t - end; m.Step(c); if (m.Plan == plan) { times.Add(t - end); if (t - end < 0.5f) early++; break; } }
        }
        Check("a new plan is never taken over in the middle of a fight", inFight == 0 && early == 0 && times.Count == 300, "after the fight: 5/50/95 % " + F(Pct(times, 0.05), "0.0") + " " + F(Pct(times, 0.5), "0.0") + " " + F(Pct(times, 0.95), "0.0") + " s");

        // ---- nobody answers
        int fewest = 99, most = 0, kinds = 0;
        for (int k = 0; k < 100; k++)
        {
            var (m, d) = Life(map, k, null);
            fewest = Math.Min(fewest, m.OwnPlans); most = Math.Max(most, m.OwnPlans); kinds += d;
        }
        Check("without any answer he makes his own plans", fewest >= 2 && most <= 25, "between " + fewest + " and " + most + " in 5 minutes");
        var (w1, x1) = Life(map, 7, null);
        var (w2, x2) = Life(map, 7, null);
        Check("the same seed plays the same life", w1.Plan.ToJson(map) == w2.Plan.ToJson(map) && w1.Decisions == w2.Decisions && x1 == x2);

        // ---- with and without the model: the same amount of doing
        double dec1 = 0, dec2 = 0, pl1 = 0, pl2 = 0;
        int used = 0;
        for (int k = 0; k < 200; k++)
        {
            var (m, _) = Life(map, k, null); dec1 += m.Decisions; pl1 += m.PlaceSerial;
            (m, _) = Life(map, k, i => Read(Good, map, out _, null, k + i).plans[(k + i) % 4]); dec2 += m.Decisions; pl2 += m.PlaceSerial; used += m.PlansUsed;
        }
        Check("a match without answers has as many decisions and ways as one with them", Math.Abs(dec1 / dec2 - 1) < 0.15 && Math.Abs(pl1 / pl2 - 1) < 0.35 && used > 200 * 3,
              "decisions " + F(dec1 / 200, "0") + " and " + F(dec2 / 200, "0") + ", places " + F(pl1 / 200, "0") + " and " + F(pl2 / 200, "0") + ", " + F(used / 200.0, "0.0") + " plans used of 6");

        // ---- a map without places
        var empty = new MindCore(LlmPeople.For(1, 0, 1), new MindMap(), 1);
        for (float t = 0; t < 120; t += 0.25f) empty.Step(Calm(t));
        Check("a map without places", empty.Place == -1 && !empty.Staying);

        // ---- words for grenades and pace
        var often = plan.Copy(); often.nade = PlanNades.Often; often.nadeFor = PlanNadeFor.Corner;
        var h = new MindCore(LlmPeople.For(1, 0, 1), map, 1);
        for (float t = 0; t < 60; t += 0.25f) h.Step(Calm(t));
        h.Offer(often, 60); for (float t = 60; t < 200 && h.Plan != often; t += 0.25f) h.Step(Calm(t));
        often = plan.Copy(); often.nade = PlanNades.Often; often.nadeFor = PlanNadeFor.Flush;
        var quiet = plan.Copy(); quiet.nade = PlanNades.None; quiet.nadeFor = PlanNadeFor.Flush;
        float Rate(LlmPlan p, PlanNadeFor c) { var x = new MindCore(LlmPeople.For(1, 0, 1), map, 1); for (float t = 0; t < 60; t += 0.25f) x.Step(Calm(t)); x.Offer(p, 60); for (float t = 60; t < 200 && x.Plan != p; t += 0.25f) x.Step(Calm(t)); return x.Plan == p ? x.NadeRate(4.3f, c) : -1; }
        Check("the liking for grenades follows the plan", h.Plan != null && Rate(often, PlanNadeFor.Flush) > 6 && Rate(quiet, PlanNadeFor.Flush) < 2.5 && Rate(quiet, PlanNadeFor.Flush) > 0,
              F(Rate(often, PlanNadeFor.Flush)) + " / " + F(Rate(quiet, PlanNadeFor.Flush)) + " a minute for a body with 4.3");

        // ---- what a crowd of people does without the model, against the shares that were counted
        var near = new int[3]; var far = new int[4]; var hurt = new int[3]; var lost = new int[5]; var unseen = new int[3]; var many = new int[3];
        const int crowd = 20000;
        for (int k = 0; k < crowd; k++)
        {
            var p = LlmPlan.Own(LlmPeople.For(k / 4, k % 4, 4), map, new MindSituation { here = 2 }, new MindRandom(k));
            near[(int)p.near]++; far[(int)p.far]++; hurt[(int)p.hurt]++; lost[(int)p.lost]++; unseen[(int)p.unseen]++; many[(int)p.many]++;
        }
        bool as_(int[] n, params double[] share) { for (int i = 0; i < share.Length; i++) if (Math.Abs(n[i] / (double)crowd - share[i]) > 0.035) return false; return true; }
        string S(int[] n) => string.Join("/", Array.ConvertAll(n, x => F(x / (double)crowd)));
        Check("their own plans do what was counted on people", as_(near, .44, .49, .07) && as_(far, .40, .21, .33, .06) && as_(hurt, .23, .60, .17) && as_(lost, .18, .08, .08, .14, .52) && as_(unseen, .60, .16, .24) && as_(many, .75, .14, .11),
              "near " + S(near) + " far " + S(far) + " hurt " + S(hurt) + " lost " + S(lost) + " unseen " + S(unseen) + " many " + S(many));

        // ---- not everybody who comes into view is taken in
        int over = 0; times.Clear();
        for (int k = 0; k < 4000; k++)
        {
            var m = new MindCore(LlmPeople.For(k / 4, k % 4, 4), map, k);
            float t = 0;
            for (; t < 5; t += dt) m.Step(Calm(t));
            float from = t;
            bool was = false;
            while (m.Fight == MindFight.None && t < from + 6) { t += dt; var c = Calm(t); c.sees = true; c.knowsOne = true; c.distance = 14; c.seenLately = 1; c.sinceSeen = 0; m.Step(c); was |= m.Overlooks; }
            if (was) { over++; times.Add(t - from); }
        }
        Check("one in ten who come into view is overlooked for a moment", over > 4000 * 0.07 && over < 4000 * 0.14 && Pct(times, 0.99) < 5, F(over / 40.0, "0.0") + " %, 5/50/95 %: " + F(Pct(times, 0.05)) + " " + F(Pct(times, 0.5)) + " " + F(Pct(times, 0.95)) + " s");
    }

    /// <summary>Five minutes of a made up life: enemies come and go, shots, wounds, deaths, sounds. Checks at every step that nothing
    /// is out of range and nothing lasts for ever.</summary>
    static (MindCore, int) Life(MindMap map, int seed, Func<int, LlmPlan> model)
    {
        var world = new Random(seed * 31 + 5);
        var m = new MindCore(LlmPeople.For(seed, seed % 4, 4), map, seed);
        const float dt = 0.25f;
        float health = 1, ammo = 1, seen = -1e6f, hit = -1e6f, heard = -1e6f, sightUntil = -1, next = 4, distance = 15, way = 20, aliveAt = 0, deadUntil = -1, ask = 2;
        int place = -1, answers = 0, changes = 0;
        var lastPlan = m.Plan;
        float longest = 0, since = 0;
        string state = "";
        for (float t = 0; t < 300; t += dt)
        {
            if (model != null && t >= ask) { m.Offer(model(answers++), t); ask += 52; }
            if (deadUntil > 0)
            {
                if (t < deadUntil) continue;
                deadUntil = -1; health = 1; ammo = 1; seen = hit = heard = -1e6f; sightUntil = -1; aliveAt = t; m.OnRespawn(t); next = t + 3 + (float)world.NextDouble() * 6;
            }
            if (t >= next) { sightUntil = t + 0.2f + (float)world.NextDouble() * 5; distance = 3 + (float)world.NextDouble() * 40; next = sightUntil + 2 + (float)world.NextDouble() * 18; }
            bool sees = t < sightUntil;
            if (sees) { seen = t; ammo = Math.Max(0, ammo - 0.03f); if (world.NextDouble() < 0.2) { hit = t; health -= 0.22f; } if (world.NextDouble() < 0.05) m.OnKill(t); }
            else { health = Math.Min(1, health + (t - hit > 4 ? 0.06f : 0)); if (t - seen > 2) ammo = 1; if (world.NextDouble() < 0.04) { hit = t; health -= 0.2f; } }
            if (world.NextDouble() < 0.06) heard = t;
            if (health <= 0) { m.OnDeath(t); deadUntil = t + 3; continue; }
            if (m.Place != place) { place = m.Place; way = 8 + (float)world.NextDouble() * 30; }
            if (!m.Staying) way = Math.Max(0, way - 5.5f * dt);
            var c = new MindSense
            {
                now = t, health = health, ammo = ammo, sees = sees, distance = distance, seenLately = sees ? (world.NextDouble() < 0.1 ? 2 : 1) : 0, knowsOne = t - seen < 12,
                sinceSeen = t - seen, sinceHit = t - hit, sinceMiss = 1e6f, sinceHeard = t - heard, heardDistance = 18, placeDistance = way, noiseDistance = 12,
                situation = new MindSituation { here = 0, knowsEnemy = t - seen < 20, enemyX = 3, enemyZ = 4, behind = seed % 7 }
            };
            m.Step(c);
            if (m.Plan != lastPlan) { changes++; lastPlan = m.Plan; }
            if (m.Place < 0 || m.Place >= map.Count) { Check("a place of the map at every moment", false, "seed " + seed + " t " + t); return (m, changes); }
            string now = m.Hurt ? "hurt" : m.Unseen ? "unseen" : m.Lost ? "lost" : m.Heard ? "heard" : "";
            if (now != state) { state = now; since = t; }
            if (state != "") longest = Math.Max(longest, t - since);
            if (longest > 16) { Check("every episode ends", false, state + " for " + longest + " s, seed " + seed); return (m, changes); }
            _ = aliveAt;
        }
        return (m, changes);
    }

    // ================================================================ the line for the player
    static void StateLines()
    {
        var lines = new List<string>();
        foreach (LlmAnswer k in Enum.GetValues(typeof(LlmAnswer)))
        {
            var a = new LlmAsker(new LlmBudget(), Three, 300, 1, 0, 1);
            lines.Add(a.StateLine(false));
            a.Sent(Three[0], 1);
            lines.Add(a.StateLine(false));
            a.Got(new LlmReply { kind = k, status = 1, content = k == LlmAnswer.Ok ? "x" : "" }, k == LlmAnswer.Ok ? 4 : 0, 2, 298);
            lines.Add(a.StateLine(false));
            lines.Add(a.StateLine(true));
        }
        bool plain = true;
        foreach (string l in lines) plain &= l.Length > 0 && l.Length < 150 && !l.Contains('\u2014') && !l.Contains('\u2013') && !l.Contains('\'') && !l.Contains('!') && !l.Contains('"') && l.EndsWith(".") && l == l.ToUpperInvariant();
        Check("the lines for the player are plain", plain);
        foreach (string l in new HashSet<string>(lines)) Console.WriteLine("      " + l);
        var one = new LlmAsker(new LlmBudget(), Three, 300, 1, 0, 1);
        one.Sent(Three[0], 1); one.Got(new LlmReply { kind = LlmAnswer.Ok, status = 200, content = Good }, 4, 2, 298);
        Check("a match with answers says so", one.StateLine(true) == "LLM: 1 ANSWER, 4 PLANS.", one.StateLine(true));
    }

    // ================================================================ over HTTP, against the stand-in server
    static readonly HttpClient Http = new HttpClient { Timeout = TimeSpan.FromSeconds(30) };

    /// <summary>The way the game itself takes to an address on this PC.</summary>
    static LlmReply Post(string url, string body, double timeoutSec) => LlmEndpoint.PostLocal(LlmEndpoint.Resolve(url), body, timeoutSec).GetAwaiter().GetResult();

    static void Endpoint()
    {
        string At(params string[] a) => LlmEndpoint.Of(a);
        Check("endpoint: the service without the flag", LlmEndpoint.IsService(At("game.exe", "-lr2Mute")));
        Check("endpoint: the stand-in", At("game.exe", "-lr2LlmEndpoint", "http://127.0.0.1:8765") == "http://127.0.0.1:8765/openai/v1/chat/completions" &&
              At("-lr2llmendpoint", "http://localhost:8765/openai/v1/") == "http://localhost:8765/openai/v1/chat/completions");
        foreach (string bad in new[] { "", "8765", "127.0.0.1:8765", "http://192.0.2.1:8765", "http://api.groq.com", "ftp://127.0.0.1", "https://a:b@example.org", "file:///c:/x" })
            Check("endpoint: no questions with \"" + bad + "\"", At("-lr2LlmEndpoint", bad) == "", At("-lr2LlmEndpoint", bad));
        Check("endpoint: nothing behind the flag", At("game.exe", "-lr2LlmEndpoint") == "");
    }

    static void Tell(string url, string json)
    {
        using var c = new StringContent(json, Encoding.UTF8, "application/json");
        using var r = Http.PostAsync(url + "/set", c).GetAwaiter().GetResult();
        r.EnsureSuccessStatusCode();
    }

    /// <summary>One match over real HTTP. The clock of the server and of the match runs <paramref name="speed"/> times too fast.</summary>
    static LlmAsker PlayHttp(string url, double speed, double length, LlmBudget b, int toCome, string[] models, Stopwatch clock, double timeout = 0)
    {
        var map = TestMap();
        double Now() => clock.Elapsed.TotalSeconds * speed;
        double from = Now();
        var a = new LlmAsker(b, models, length, toCome, from, 3);
        var people = new List<PersonReport>();
        for (int i = 0; i < 4; i++) people.Add(new PersonReport { key = LlmPrompt.Letter(i), who = LlmPeople.For(3, i, 4).Describe(), here = i });
        while (Now() - from < length)
        {
            double now = Now(), left = length - (now - from);
            string user = LlmPrompt.User(new MatchReport { map = "Test", mode = "everybody against everybody", players = 6, secondsLeft = (int)left }, map, people);
            int tokens = LlmPrompt.Tokens(LlmPrompt.Rules) + LlmPrompt.Tokens(user) + 700;
            if (a.Want(now, left, tokens, out string model))
            {
                a.Sent(model, now);
                var r = Post(url, LlmWire.Body(model, LlmPrompt.Rules, user, LlmPrompt.AnswerTokens(4), 0.8, true), timeout > 0 ? timeout : 15 / speed + 0.2);
                int plans = r.HasText ? Read(r.content, map, out _).found : 0;
                a.Got(r, plans, Now(), length - (Now() - from));
            }
            Thread.Sleep(2);
        }
        return a;
    }

    static void OverHttp(string url, double speed)
    {
        Console.WriteLine("---- over HTTP, " + url + ", " + F(speed, "0.#") + " times too fast");
        var clock = Stopwatch.StartNew();
        Tell(url, "{\"reset\":true}");
        var a = PlayHttp(url, speed, 300, new LlmBudget(), 1, Three, clock);
        Check("http: a match of 5 minutes", a.Answers >= 5 && a.Plans >= a.Answers * 4 && a.Requests == a.Answers, Show(a));

        Tell(url, "{\"reset\":true,\"gone\":[\"openai/gpt-oss-120b\"]}");
        a = PlayHttp(url, speed, 150, new LlmBudget(), 1, Three, clock);
        Check("http: 404 for the first model", a.Count(LlmAnswer.Gone) == 1 && a.Answers >= 2 && a.Model == Three[1], Show(a));

        Tell(url, "{\"reset\":true,\"used\":{\"openai/gpt-oss-120b\":100}}");
        a = PlayHttp(url, speed, 150, new LlmBudget(), 1, Three, clock);
        Check("http: the day of the first model is used up", a.Count(LlmAnswer.Day) == 1 && a.Answers >= 2, Show(a));

        Tell(url, "{\"reset\":true,\"script\":[\"slow\",\"broken\",\"busy\",\"empty\",\"badjson\",\"chatty\",\"down\",\"minute\",\"ok\"]}");
        a = PlayHttp(url, speed, 900, new LlmBudget(), 1, Three, clock);
        Check("http: everything goes wrong once", a.Answers >= 3 && a.Requests >= 9 && a.Requests <= 40, Show(a) + "; " + a.StateLine(true));

        Tell(url, "{\"reset\":true,\"script\":[\"badkey\"]}");
        a = PlayHttp(url, speed, 150, new LlmBudget(), 1, Three, clock);
        Check("http: the key is not accepted", a.Requests == 1 && a.StateLine(true).Contains("KEY"), a.StateLine(true));

        a = PlayHttp("http://127.0.0.1:9", speed, 150, new LlmBudget(), 1, Three, clock, 10);      // Windows itself needs 2 s to say so
        Check("http: nobody there", a.Answers == 0 && a.Requests <= 7 && a.StateLine(true).Contains("NO CONNECTION"), a.Requests + " tries; " + a.StateLine(true));
        Tell(url, "{\"reset\":true}");
    }
}
