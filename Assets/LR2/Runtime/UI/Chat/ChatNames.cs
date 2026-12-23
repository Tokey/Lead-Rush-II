using System;
using System.Collections.Generic;
using System.Text;

namespace LR2.UI.Chat
{
    /// <summary>
    /// What players call somebody whose gamertag stands in the kill feed: hardly ever the whole tag, but the one word of it that is quick to
    /// type ("AshleshaNeverMisses" is "ash" or "ashlesha", "Tokey_99" is "tokey"). Rules only, no Unity, so Tools/chattest runs them over
    /// the whole list of names.
    /// </summary>
    public static class ChatNames
    {
        // words nobody would pick as the short form
        private static readonly HashSet<string> Never = Set(
            "the a an on in of my to me it is and for at after by with your you i im its this that or no not one more too so " +
            "ttv yt tv official real pro mr mrs ms dr sir gg xx ceo player subject operator unknown bot guest user unnamed " +
            "game games free form purpose wasd bullet fire fingers dust gee " +
            "mom dad mommy daddy mother father mum momma papa grandma grandpa granny son daughter sister brother wife husband girl boy");

        // possible, but only when the tag has nothing better
        private static readonly HashSet<string> Weak = Set(
            "forgot sent check touch pulled ran out off walked never always misses missed unplugged disconnected later moley holy enjoyer " +
            "delivery king queen lord master break party time attack again only just very big best top super ultra mega friendly budget alt full " +
            "after before went lost left right hates loves likes has had got gets does did can cant dont stop goes going made make official wants " +
            "issue spike assist year old new last first some any every plays playing gaming gamer terror action rage angry");

        // everyday words in gamertags: they are used whole, never cut to a syllable
        private static readonly HashSet<string> Whole = Set(
            "noscope scope tax form plug wifi potato crouch spammer knee slapper reload ping warrior grass touch campfire controller hero lag larry " +
            "tactical snack lobby hipfire killcam sweaty palms prone bush skill mousepad tactician cheesy dust fingers lagging purpose cat bullet " +
            "loot goblin enchanted jack clutch tokey hdmi friendly fire aim alt tab aimassist lagspike skillissue alttab shadow ghost sniper killer " +
            "hunter dragon wolf ninja panda pickle banana toaster coffee pizza taco burger noodle waffle cookie muffin turtle monkey chicken penguin " +
            "thunder storm frost blaze phantom reaper viper falcon eagle raven tiger bandit pirate wizard knight soldier captain major general " +
            "silent toxic crazy lucky lazy sleepy hungry grumpy happy golden silver purple orange yellow double trigger rocket grenade shotgun " +
            "pistol rifle bullet hammer hunter gamer slayer destroyer assassin demon angel devil monster zombie vampire samurai viking spartan " +
            "legend master champion prince princess sweat camper rusher runner jumper slider flicker keyboard mouse monitor cable router");

        private static HashSet<string> Set(string words) => new HashSet<string>(words.Split(' '), StringComparer.Ordinal);

        /// <summary>The short forms of a gamertag, the most natural one first; empty when there is none (then nobody is called by name).</summary>
        public static List<string> Short(string gamertag)
        {
            var found = new List<string>(4);
            if (string.IsNullOrWhiteSpace(gamertag)) return found;
            string s = gamertag.Trim();
            int tag = s.IndexOf(" [", StringComparison.Ordinal);            // "Name [HUMAN 2]" of a mixed lobby
            if (tag > 0) s = s.Substring(0, tag);
            if (s.StartsWith("[", StringComparison.Ordinal) && s.IndexOf(']') is int close && close > 0 && close < s.Length - 2) s = s.Substring(close + 1);
            if (s.StartsWith("Subject_", StringComparison.OrdinalIgnoreCase)) return found;

            var words = Words(s);
            // two short words that belong together in the kill feed ("AltTab", "WiFi")
            var good = new List<string>(4);
            var weak = new List<string>(4);
            for (int i = 0; i < words.Count; i++)
            {
                string w = words[i];
                if (w.Length < 3 || Never.Contains(w)) continue;
                if (ChatWords.BadStub(w)) continue;
                if (Weak.Contains(w)) { if (w.Length <= 8) weak.Add(w); }
                else if (w.Length <= 10) good.Add(w);
            }
            for (int i = 0; i + 1 < words.Count; i++)
            {
                string pair = words[i] + words[i + 1];
                if (!Whole.Contains(pair)) continue;
                good.Remove(words[i]);
                good.Remove(words[i + 1]);
                weak.Remove(words[i]);
                weak.Remove(words[i + 1]);
                good.Insert(0, pair);
            }
            foreach (string w in good)
            {
                if (found.Count >= 3) break;
                string cut = Whole.Contains(w) ? null : Syllable(w);
                if (found.Count == 0 && cut != null) found.Add(cut);
                if (!found.Contains(w)) found.Add(w);
            }
            if (found.Count == 0 && weak.Count > 0) found.Add(weak[0]);
            return found;
        }

        /// <summary>One form for every player; a word that would fit two of them is given to neither.</summary>
        public static string[][] ForLobby(IReadOnlyList<string> gamertags)
        {
            var all = new List<string>[gamertags.Count];
            var uses = new Dictionary<string, int>(StringComparer.Ordinal);
            for (int i = 0; i < all.Length; i++)
            {
                all[i] = Short(gamertags[i]);
                var seen = new HashSet<string>(StringComparer.Ordinal);
                foreach (string w in Words(gamertags[i] ?? "")) if (seen.Add(w)) uses[w] = Uses(uses, w) + 1;
                foreach (string w in all[i]) if (seen.Add(w)) uses[w] = Uses(uses, w) + 1;
            }
            var result = new string[all.Length][];
            for (int i = 0; i < all.Length; i++)
            {
                all[i].RemoveAll(w => Uses(uses, w) > 1);
                result[i] = all[i].ToArray();
            }
            return result;
        }

        private static int Uses(Dictionary<string, int> d, string w) => d.TryGetValue(w, out int n) ? n : 0;

        /// <summary>Lower-case words of a gamertag: xX frames and numbers go, 0 and 1 between letters are read as letters, CamelCase and _ split.</summary>
        private static List<string> Words(string s)
        {
            var list = new List<string>(6);
            var b = new StringBuilder(s.Length);
            if (s.Length > 6 && (s.StartsWith("xX", StringComparison.Ordinal) || s.StartsWith("Xx", StringComparison.Ordinal))) s = s.Substring(2);
            if (s.Length > 4 && (s.EndsWith("xX", StringComparison.Ordinal) || s.EndsWith("Xx", StringComparison.Ordinal))) s = s.Substring(0, s.Length - 2);
            for (int i = 0; i < s.Length; i++)
            {
                char c = s[i];
                if (char.IsDigit(c) && i > 0 && i + 1 < s.Length && char.IsLetter(s[i - 1]) && char.IsLower(s[i + 1]))
                    c = c switch { '0' => 'o', '1' => 'i', '3' => 'e', '4' => 'a', '5' => 's', '7' => 't', _ => c };
                bool letter = char.IsLetter(c);
                if (letter && char.IsUpper(c) && b.Length > 0)
                {
                    char before = s[i - 1];
                    bool start = char.IsLower(before) || (char.IsUpper(before) && i + 1 < s.Length && char.IsLower(s[i + 1]));
                    if (start) Flush(b, list);
                }
                if (letter) b.Append(char.ToLowerInvariant(c));
                else Flush(b, list);
            }
            Flush(b, list);
            return list;
        }

        private static void Flush(StringBuilder b, List<string> list)
        {
            if (b.Length > 0) list.Add(b.ToString());
            b.Clear();
        }

        /// <summary>The first syllable of an unusual long name ("claypool" is "clay"), or null when the cut would sound silly.</summary>
        private static string Syllable(string w)
        {
            if (w.Length < 7) return null;
            int i = 0;
            while (i < w.Length && !Vowel(w[i])) i++;
            if (i > 2) return null;
            int v = i;
            while (i < w.Length && Vowel(w[i])) i++;
            int end = i;
            if (i - v < 2)
            {
                if (i + 1 >= w.Length || Vowel(w[i + 1]) && w[i] != 'x') return null;        // an open syllable ("lu-cas"): nobody cuts there
                end = i + (w[i + 1] == 'h' && (w[i] == 's' || w[i] == 'c' || w[i] == 't') ? 2 : 1);
            }
            if (end < 3 || end > 4 || w.Length - end < 3) return null;
            string cut = w.Substring(0, end);
            return ChatWords.BadStub(cut) ? null : cut;
        }

        private static bool Vowel(char c) => c == 'a' || c == 'e' || c == 'i' || c == 'o' || c == 'u' || c == 'y';
    }

    /// <summary>Small checks on words that a cut or a slip of the fingers could make by accident.</summary>
    internal static class ChatWords
    {
        // hashes of words that a cut, a slip or a gamertag must not bring into the chat; the list itself is in the test (Tools/chattest)
        private static readonly HashSet<uint> Bad = new HashSet<uint> {
            0x03285DFCu, 0x0BA81191u, 0x0BB73A7Du, 0x0BD2C6D5u, 0x0E8B13FAu, 0x106183B4u, 0x1414E96Au, 0x1429CA85u, 0x16B047E6u, 0x17760EAAu,
            0x17929DEBu, 0x18A40A3Du, 0x1D016FDDu, 0x21286CC8u, 0x23E3D71Au, 0x243C4BAEu, 0x26B64FE6u, 0x2BDB317Au, 0x2C6A97A3u, 0x2F633D36u,
            0x30F467ACu, 0x3272EFDAu, 0x35BC1205u, 0x3899AF41u, 0x3F520F5Eu, 0x41ECF2D2u, 0x44FF1484u, 0x481B9EFDu, 0x4C55EA33u, 0x4C7D5FC6u,
            0x4CEECD49u, 0x4F172CD4u, 0x50335E3Du, 0x50C52B9Du, 0x521D0429u, 0x54882378u, 0x568F4BA4u, 0x5822D884u, 0x5C224973u, 0x5C23B670u,
            0x5D735A9Fu, 0x5DFEFD7Du, 0x5EF0DAC4u, 0x6537D094u, 0x655EEA98u, 0x658D40D6u, 0x6A164F08u, 0x6A1EC5EEu, 0x6B440ED1u, 0x6C729EA7u,
            0x6CD5E87Bu, 0x705D25DFu, 0x718D53BAu, 0x71ADCC7Au, 0x71C67FC5u, 0x71F7C316u, 0x7326F837u, 0x76442022u, 0x7A4BA541u, 0x7C9AE63Fu,
            0x7DF6521Eu, 0x7E8DDE33u, 0x853FEBAEu, 0x860605D9u, 0x8A1CCF21u, 0x8A8DF117u, 0x8C384F51u, 0x8C7007BCu, 0x8DDD7337u, 0x91B887D3u,
            0x91E43548u, 0x928EF299u, 0x98BD2385u, 0x9AD9074Au, 0x9B5FAC47u, 0xA25535A3u, 0xA6CA6CCBu, 0xA856EB33u, 0xADDB803Du, 0xADF89F41u,
            0xB0FEE263u, 0xB1F8089Du, 0xB70AE53Eu, 0xB7DF2E4Du, 0xB90AA4F5u, 0xB99BF986u, 0xBC809D40u, 0xBE70DD32u, 0xBEF81D14u, 0xC0AD762Eu,
            0xC19B2ED9u, 0xC3552078u, 0xC736C855u, 0xC8C8B2D0u, 0xC97160D1u, 0xCBEDAB6Cu, 0xCC54E07Du, 0xCDA2CE75u, 0xD17B0B82u, 0xD22719E7u,
            0xD32DE37Eu, 0xD5EB5091u, 0xD6069F54u, 0xD6CC0DDBu, 0xD7337605u, 0xD9386E0Du, 0xD9505B1Fu, 0xD95C3B1Fu, 0xD9A89939u, 0xDA6299F7u,
            0xDAE335ADu, 0xDC08AE09u, 0xDDBF67B7u, 0xDE020766u, 0xE00925C8u, 0xE0363A7Bu, 0xE19D9FD0u, 0xE52DF395u, 0xE5819366u, 0xE6774D4Au,
            0xE69E7D88u, 0xE74F26B6u, 0xE7C3839Fu, 0xE92DF9E1u, 0xE96898D5u, 0xEA84EBEEu, 0xEB8DC96Cu, 0xED561F98u, 0xEF08753Cu, 0xEF8DCFB8u,
            0xEFC39037u, 0xF0562451u, 0xF0EEA943u, 0xF23BB04Fu, 0xF23E2DE2u, 0xF2E77009u, 0xF44DA116u, 0xF46E7FC5u, 0xF4B48D8Cu, 0xF6A4B84Eu,
            0xF7C451C0u, 0xF9603045u, 0xFCE80062u, 0xFDD2B0CBu, 0xFE691321u,
        };

        public static uint Hash(string s, int from, int length)
        {
            uint h = 2166136261u;
            unchecked { for (int i = 0; i < length; i++) h = (h ^ char.ToLowerInvariant(s[from + i])) * 16777619u; }
            return h;
        }

        public static bool BadStub(string word) => Bad.Contains(Hash(word, 0, word.Length));

        /// <summary>True when one of the words of the text is on the list.</summary>
        public static bool HasBadStub(string text)
        {
            int from = 0;
            for (int i = 0; i <= text.Length; i++)
            {
                if (i < text.Length && (char.IsLetterOrDigit(text[i]) || text[i] == '*')) continue;      // "sh*t" is one word, not "sh"
                if (i > from && Bad.Contains(Hash(text, from, i - from))) return true;
                from = i + 1;
            }
            return false;
        }
    }
}
