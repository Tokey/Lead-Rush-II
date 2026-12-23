using System;
using System.Text;
using LR2.AI.LLM;

namespace LR2.UI.Chat
{
    /// <summary>How the chat may sound.</summary>
    public enum ChatTone { Lobby = 0, Clean = 1, Off = 2 }

    /// <summary>
    /// The person behind one bot as far as the chat goes: how much he writes, how fast, how he spells and how quickly he gets angry. Drawn
    /// once per match from its own dice. Sources of the numbers: Docs/Research/CHAT_BEHAVIOUR.md.
    /// </summary>
    public sealed class ChatPerson
    {
        /// <summary>1 = the average player. Most people are far below it and one or two carry the chat.</summary>
        public float talk;
        public float temper, brag;
        /// <summary>Share of his lines that he wants a swear word in.</summary>
        public float mouth;
        /// <summary>Characters per second, 3 to 7 (mean of 168,000 people: 4.3).</summary>
        public float speed;
        /// <summary>Wrong characters that stay in the text, per character (mean of the same study: 0.0117).</summary>
        public float slips;
        /// <summary>0 all lower case, 1 capital at the start, 2 shouts when angry, 3 always caps.</summary>
        public int caps;
        public bool shortYou, stretches;
        public string laugh, bro;

        private static readonly string[] Laughs = { "lol", "lmao", "lmfao", "haha", "hahaha", "xd", "lool" };
        private static readonly float[] LaughShare = { 5f, 4f, 1.5f, 2f, 1f, 1f, 0.5f };
        private static readonly string[] Bros = { "bro", "bruh", "dude", "man", "buddy", "kid", "my guy" };
        private static readonly float[] BroShare = { 5f, 2f, 2f, 2f, 1f, 1f, 0.7f };

        public static ChatPerson Draw(MindRandom r)
        {
            var p = new ChatPerson
            {
                // CONDA: 4 of 10 players write nothing in a match, and the loudest one writes 37 % of it
                talk = r.Chance(0.38f) ? r.Range(0.02f, 0.12f) : r.LogNormal(0.75f, 0.85f, 0.15f, 5f),
                temper = Mid(r), brag = Mid(r),
                mouth = r.Chance(0.3f) ? 0f : r.Range(0.08f, 0.55f),
                speed = r.LogNormal(4.7f, 0.24f, 3f, 7f),
                slips = r.LogNormal(0.007f, 0.8f, 0f, 0.035f),
                shortYou = r.Chance(0.62f), stretches = r.Chance(0.3f),
                laugh = Laughs[r.Pick(LaughShare)], bro = Bros[r.Pick(BroShare)]
            };
            p.caps = r.Pick(0.74f, 0.13f, 0.11f, 0.02f);
            return p;
        }

        /// <summary>An LLM bot is somebody already: a calm one stays calm here as well. Never used in a blind match.</summary>
        public void Take(float calm, float courage, float company)
        {
            temper = Clamp01(0.35f * temper + 0.65f * (1f - calm));
            brag = Clamp01(0.5f * brag + 0.5f * courage);
            talk *= 0.6f + 0.8f * Clamp01(company);
        }

        private static float Mid(MindRandom r) => Clamp01(0.5f + 0.22f * r.Gauss());
        private static float Clamp01(float v) => v < 0f ? 0f : v > 1f ? 1f : v;

        // ------------------------------------------------------------------ spelling
        private static readonly string[] Long = { "you", "your", "youre", "are", "please", "because", "though", "people", "probably", "thanks", "okay" };
        private static readonly string[] Quick = { "u", "ur", "ur", "r", "pls", "cuz", "tho", "ppl", "prob", "ty", "k" };
        private const string Rows = "qwertyuiop asdfghjkl  zxcvbnm";

        /// <summary>The plain line the way he types it. <paramref name="keep"/>: no slips (one word, or a name in it).</summary>
        public string Write(StringBuilder b, string plain, MindRandom r, float anger, bool keep)
        {
            b.Clear();
            int from = 0;
            for (int i = 0; i <= plain.Length; i++)
            {
                if (i < plain.Length && plain[i] != ' ') continue;
                if (i > from) Word(b, plain, from, i - from);
                if (i < plain.Length) b.Append(' ');
                from = i + 1;
            }
            if (stretches && anger > 0.35f && b.Length < 18 && r.Chance(0.3f)) Stretch(b, r);
            if (!keep && b.Length >= 6 && r.Chance(Math.Min(0.4f, slips * b.Length))) Slip(b, r);
            bool shout = caps == 3 || (caps == 2 && r.Chance(0.1f + 0.8f * anger));
            if (shout) for (int i = 0; i < b.Length; i++) b[i] = char.ToUpperInvariant(b[i]);
            else if (caps == 1)
            {
                if (b.Length > 0) b[0] = char.ToUpperInvariant(b[0]);
                for (int i = 0; i < b.Length; i++)
                    if (b[i] == 'i' && (i == 0 || b[i - 1] == ' ') && (i + 1 == b.Length || b[i + 1] == ' ')) b[i] = 'I';
            }
            return b.ToString();
        }

        private void Word(StringBuilder b, string s, int from, int n)
        {
            if (shortYou)
            {
                int core = n;
                while (core > 0 && !char.IsLetter(s[from + core - 1])) core--;
                for (int k = 0; k < Long.Length; k++)
                    if (Long[k].Length == core && string.CompareOrdinal(s, from, Long[k], 0, core) == 0)
                    {
                        b.Append(Quick[k]).Append(s, from + core, n - core);
                        return;
                    }
            }
            b.Append(s, from, n);
        }

        private static void Stretch(StringBuilder b, MindRandom r)
        {
            char last = b[b.Length - 1];
            if (last == '?') { b.Append('?', 1 + r.Index(3)); return; }
            if ("aeo".IndexOf(last) < 0 || b.Length < 2) return;
            if (b.Length >= 3 && b[b.Length - 2] == last) return;
            b.Append(last, 2 + r.Index(3));
        }

        /// <summary>One slip of the fingers inside a longer word: two letters swapped, one missing, one doubled, or the key next to it.</summary>
        private static void Slip(StringBuilder b, MindRandom r)
        {
            for (int tries = 0; tries < 6; tries++)
            {
                int i = 1 + r.Index(b.Length - 2);
                if (!char.IsLetter(b[i]) || !char.IsLetter(b[i - 1]) || !char.IsLetter(b[i + 1])) continue;
                int a = i, z = i;
                while (a > 0 && b[a - 1] != ' ') a--;
                while (z + 1 < b.Length && b[z + 1] != ' ') z++;
                bool plain = z - a + 1 >= 4;
                for (int k = a; k <= z && plain; k++) plain = char.IsLetter(b[k]);
                if (!plain) continue;
                switch (r.Index(4))
                {
                    case 0: if (i + 1 > z || b[i] == b[i + 1]) continue; (b[i], b[i + 1]) = (b[i + 1], b[i]); break;
                    case 1: b.Remove(i, 1); break;
                    case 2: b.Insert(i, b[i]); break;
                    default:
                        int at = Rows.IndexOf(b[i]);
                        if (at < 0 || at + 1 >= Rows.Length || Rows[at + 1] == ' ') continue;
                        b[i] = Rows[at + 1];
                        break;
                }
                return;
            }
        }
    }
}
