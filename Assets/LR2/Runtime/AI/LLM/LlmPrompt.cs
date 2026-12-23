using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace LR2.AI.LLM
{
    /// <summary>The match as everybody in it knows it.</summary>
    public sealed class MatchReport
    {
        public string map = "";
        /// <summary>"everybody against everybody", "two teams", ...</summary>
        public string mode = "";
        public int players;
        public int secondsLeft;
        /// <summary>What there is to win besides kills, "" = nothing.</summary>
        public string goal = "";
    }

    /// <summary>
    /// One person as the prompt tells about him: only what he himself knows. Nobody has a name in it; the persons are letters and
    /// everybody else is E1, E2, ..., so the model cannot tell who of them is the human at the keyboard and no player name leaves the PC.
    /// </summary>
    public sealed class PersonReport
    {
        public string key = "A";
        public string who = "";
        public bool alive = true;
        public int health = 100, magazine = 100, grenades;
        /// <summary>The place he is at (index of the map), -1 = none near.</summary>
        public int here = -1;
        public int kills, deaths, rank, of;
        /// <summary>In a team game: points of his team and of the best other team; both 0 = not told.</summary>
        public int teamScore, otherScore;
        public readonly List<string> happened = new List<string>();
        public readonly List<string> knows = new List<string>();
        public string plan = "";
    }

    /// <summary>
    /// The question to the model: fixed rules first (the service does not count a beginning it has just seen), then the places of the
    /// map, then one short paragraph for each person.
    /// </summary>
    public static class LlmPrompt
    {
        public const string Rules =
            "You think for several people who play a first person shooter. Each has his own character and knows only what his own lines say: " +
            "never use for one of them what you read about another. For each write the plan a real player like him would have in his head for " +
            "the next minutes: simple, sometimes stubborn, not always the best. Different people get different plans.\n" +
            "Reply with one JSON object and nothing else, one member for each letter:\n" +
            "{\"A\":{\"me\":\"how he plays now, up to 8 words\",\"go\":[\"P#\",\"P#\"],\"why\":\"up to 8 words\",\"stay\":#," +
            "\"near\":\"push|strafe|back\",\"far\":\"hold|peek|close|leave\",\"many\":\"fight|cover|leave\",\"unseen\":\"turn|cover|run\"," +
            "\"hurt\":\"cover|fight|run\",\"hurtAt\":#,\"ammo\":\"cover|fight|away\",\"lost\":\"watch|chase|wait|flank|leave\",\"heard\":\"go|wait|pass\"," +
            "\"quiet\":\"roam|listen|centre|edge|seek\",\"nade\":\"none|rare|some|often\",\"nadeFor\":[\"flush|corner|group|escape\"]," +
            "\"pace\":\"slow|normal|fast\",\"change\":[\"death|kill|quiet|losing\"]}}\n" +
            "Take one word of each group, the one that fits him. go: 2 to 4 places in order, not first the one he is at. stay: seconds at a place, " +
            "0 to 15. near: an enemy closer than 9 m. far: farther than 26 m. many: two or more at once. unseen: shot at by somebody he does not " +
            "see. hurt: health under hurtAt percent. ammo: few rounds left. lost: the enemy went out of sight. heard: steps or shots close by. " +
            "quiet: nobody for a while. watch: moves about with the crosshair on the place. nade: how often he throws grenades. change: what makes him drop this plan. nadeFor and change: one or two words. " +
            "What real players do most: hurt, they fight on (6 of 10); close, they push or strafe; when he is gone, they watch the place; few run after him, " +
            "few back off, most turn to a gun they do not see.";

        /// <summary>Room for the answer: each person needs about 130 tokens, and some models think a little first.</summary>
        public static int AnswerTokens(int persons) => Math.Min(6000, 500 + 210 * Math.Max(1, persons));

        public static string Letter(int i) => i < 26 ? ((char)('A' + i)).ToString() : "A" + (char)('A' + i % 26);

        public static string User(MatchReport match, MindMap map, IReadOnlyList<PersonReport> people)
        {
            var ci = CultureInfo.InvariantCulture;
            var sb = new StringBuilder(400 + people.Count * 360);
            sb.Append("Map ").Append(Plain(match.map)).Append(": ");
            for (int i = 0; i < map.Count; i++)
            {
                if (i > 0) sb.Append(", ");
                sb.Append(map.places[i].name).Append(' ').Append(map.places[i].about);
            }
            sb.Append(".\n").Append(Upper(match.mode)).Append(", ").Append(match.players.ToString(ci)).Append(" players, ")
              .Append(match.secondsLeft.ToString(ci)).Append(" s left.");
            if (!string.IsNullOrEmpty(match.goal)) sb.Append(' ').Append(match.goal).Append('.');
            foreach (var p in people)
            {
                sb.Append('\n').Append(p.key).Append(", ").Append(p.who).Append(". ");
                sb.Append(p.kills.ToString(ci)).Append(" kills, ").Append(p.deaths.ToString(ci)).Append(" deaths");
                if (p.of > 1 && p.rank > 0) sb.Append(", ").Append(p.rank.ToString(ci)).Append(". of ").Append(p.of.ToString(ci));
                if (p.teamScore > 0 || p.otherScore > 0) sb.Append(", team ").Append(p.teamScore.ToString(ci)).Append(" to ").Append(p.otherScore.ToString(ci));
                sb.Append(". ");
                if (!p.alive) sb.Append("Dead, back soon. ");
                else
                {
                    sb.Append("Health ").Append(p.health.ToString(ci)).Append(", magazine ").Append(p.magazine.ToString(ci)).Append(" %, grenades ")
                      .Append(p.grenades.ToString(ci));
                    if (p.here >= 0 && p.here < map.Count) sb.Append(", at ").Append(map.places[p.here].name);
                    sb.Append(". ");
                }
                if (p.happened.Count > 0) sb.Append("Happened: ").Append(string.Join("; ", p.happened)).Append(". ");
                sb.Append(p.knows.Count > 0 ? "Knows: " + string.Join("; ", p.knows) + ". " : "Knows of nobody. ");
                if (p.plan.Length > 0) sb.Append("Plan so far: ").Append(p.plan).Append('.');
            }
            return sb.ToString();
        }

        private static string Upper(string s) => string.IsNullOrEmpty(s) ? "" : char.ToUpperInvariant(s[0]) + s.Substring(1);

        private static string Plain(string s)
        {
            if (string.IsNullOrEmpty(s)) return "?";
            var sb = new StringBuilder(s.Length);
            foreach (char c in s) if (char.IsLetterOrDigit(c) || c == ' ') sb.Append(c);
            return sb.ToString();
        }

        /// <summary>A rough count of tokens, on the high side: text with this many signs has about three and a half letters in each.</summary>
        public static int Tokens(string s) => string.IsNullOrEmpty(s) ? 0 : (int)(s.Length / 3.5) + 1;
    }
}
