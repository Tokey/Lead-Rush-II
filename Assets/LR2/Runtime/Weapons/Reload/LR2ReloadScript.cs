using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using LR2.Core;
using UnityEngine;

namespace LR2.Weapons.Reload
{
    /// <summary>
    /// A reload written down as keys (owner 1 January: "Some of the new weapon reloads are HORRIBLE"). One text for each gun
    /// (LR2ReloadScripts.*.cs): where the gun is held, which part moves when, what each hand holds and when it lets go, where
    /// something strikes the gun. Times are shares of the time until the rounds count, or hang on a sound (out, in, bolt), so nothing
    /// that is written here can make a reload longer or shorter. <see cref="LR2ReloadPlay"/> plays it.
    /// The words are explained in Logs/anim_qa/reload/GUIDE.md. Lengths in centimetres, turns in degrees, both in the gun's own axes
    /// (right, up, ahead; muzzle up, muzzle right, top to the left).
    /// <c>-lr2ReloadScript file</c>: texts read from a file instead, again whenever it changes.
    /// </summary>
    public sealed class LR2ReloadScript
    {
        /// <summary>A moment: a share of the reload, or so much after a sound.</summary>
        public struct When
        {
            public int cue;             // 0 = share of the reload, 1 = magazine out, 2 = magazine in, 3 = bolt
            public float add;
            public float At(Vector3 cues) => cue == 0 ? add : cues[cue - 1] + add;
        }

        /// <summary>Gun, part or elbow at a moment.</summary>
        public struct Key
        {
            public When when;
            public Vector3 move, turn;  // metres, degrees
            public bool stop, hit, jump;
            public float body;          // 1: the place is one before the soldier, which does not go with the gun
        }

        public struct Hold
        {
            public When from, to;
            public int grip;            // -1: where the clip has the hand; -2: where it was when the reload began
            public Vector3 arc;
            public bool via, hit;
            public float open;          // how far the fingers open on the way there
        }

        public struct Knock { public When when; public Vector3 move, turn; public float hz, damping; }

        public enum Act { Show, Hide, Drop, Jolt }
        public struct Event { public When when; public Act act; public int part; public Vector3 speed; }

        public sealed class Case
        {
            public Key[] gun, elbowL, elbowR;
            public Key[] clip;          // what is taken away of the clip's own motion of the gun (0 to 1, in move.x)
            public Key[][] parts;
            public Hold[] left, right;
            public Knock[] knocks;
            public Event[] events;
        }

        public enum Form { Wrap, Flat, Fist, Hook, Pinch, Thumb, Relaxed }

        public sealed class Part
        {
            public string name, bone;
            public Vector3 pivot;
            public int on = -1;         // rides on another part
            public bool sights;         // the sights stand on it
            public readonly List<Bounds> boxes = new List<Bounds>();    // what the fingers close on; none = measured
        }

        public sealed class Grip
        {
            public string name;
            public int part = -1;       // -1 the gun itself
            public bool body, right;
            public Vector3 at, fingers, palm;
            public Form form;
            public Vector3 curl;        // degrees of the three joints; zero = of the form
            public float gap;           // metres between skin and metal
            public Vector2 thumb = new Vector2(-1f, 0f);    // across the palm 0 to 1, bend in degrees; below 0 = by itself, 2 = put away along the index finger
        }

        public string gun;
        public bool overClip;           // laid over Kinemation's clip; otherwise the ready pose is what it starts from
        public Vector3 pivot;
        public int hold = -1;           // how the left hand holds the magazine: a broken-off reload brings it home so
        public readonly List<Part> parts = new List<Part>();
        public readonly List<Grip> grips = new List<Grip>();
        public Case[] tactical, empty;  // one for each variation

        // ------------------------------------------------------------------ where they are kept

        private static Dictionary<string, LR2ReloadScript> s_all;
        private static string s_file;
        private static DateTime s_read;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics() { s_all = null; s_file = null; }

        /// <summary>The text of this gun, or null.</summary>
        public static LR2ReloadScript For(string gun)
        {
            if (s_all == null)
            {
                s_all = new Dictionary<string, LR2ReloadScript>();
                foreach (string text in LR2ReloadScripts.All) Read(text, "built in");
                s_file = LR2RunFlags.HasFlag("-lr2NoReloadScripts") ? null : Word("-lr2ReloadScript");
                if (LR2RunFlags.HasFlag("-lr2NoReloadScripts")) s_all.Clear();
                s_read = default;
            }
            if (!string.IsNullOrEmpty(s_file) && File.Exists(s_file) && File.GetLastWriteTimeUtc(s_file) != s_read)
            {
                s_read = File.GetLastWriteTimeUtc(s_file);
                Read(File.ReadAllText(s_file), s_file);
            }
            return gun != null && s_all.TryGetValue(gun, out var found) ? found : null;
        }

        private static string Word(string flag)
        {
            var args = Environment.GetCommandLineArgs();
            for (int i = 0; i + 1 < args.Length; i++) if (string.Equals(args[i], flag, StringComparison.OrdinalIgnoreCase)) return args[i + 1];
            return null;
        }

        // ------------------------------------------------------------------ reading

        private static readonly string[] Words = { "reload", "overclip", "variations", "pivot", "hold", "part", "box", "grip", "tac", "empty", "gun", "clip", "rest", "elbow", "left", "right", "knock", "show", "hide", "drop", "jolt" };
        private static readonly char[] Space = { ' ', '\t' };

        private static void Read(string text, string from)
        {
            if (string.IsNullOrEmpty(text)) return;
            var lines = text.Split('\n');
            int start = -1;
            for (int i = 0; i <= lines.Length; i++)
            {
                if (i < lines.Length && !lines[i].TrimStart().StartsWith("reload ", StringComparison.Ordinal)) continue;
                if (start >= 0)
                {
                    try { var one = new LR2ReloadScript(); one.Parse(lines, start, i); s_all[one.gun] = one; }
                    catch (Exception e) { Debug.LogError($"[LR2] RELOAD SCRIPT {from}: {e.Message}"); }
                }
                start = i;
            }
        }

        private sealed class Draft
        {
            public readonly List<Key> gun = new List<Key>(), clip = new List<Key>(), elbowL = new List<Key>(), elbowR = new List<Key>();
            public List<Key>[] parts;
            public readonly List<Hold> left = new List<Hold>(), right = new List<Hold>();
            public readonly List<Knock> knocks = new List<Knock>();
            public readonly List<Event> events = new List<Event>();
        }

        private void Parse(string[] lines, int from, int to)
        {
            int variations = 1;
            var drafts = new Dictionary<string, Draft[]>();
            Draft[] now = null;
            for (int n = from; n < to; n++)
            {
                string line = lines[n];
                int hash = line.IndexOf('#');
                if (hash >= 0) line = line.Substring(0, hash);
                line = line.Trim();
                if (line.Length == 0) continue;
                int only = -1;
                if (line[0] == '@')
                {
                    only = 0;
                    int c = 1;
                    for (; c < line.Length && char.IsLetter(line[c]); c++) only |= 1 << (char.ToLowerInvariant(line[c]) - 'a');
                    line = line.Substring(c).Trim();
                }
                var w = line.Split(Space, StringSplitOptions.RemoveEmptyEntries);
                try
                {
                    switch (w[0])
                    {
                        case "reload": gun = line.Substring(7).Trim(); continue;
                        case "overclip": overClip = true; continue;
                        case "variations": variations = Mathf.Clamp(int.Parse(w[1]), 1, 8); continue;
                        case "pivot": pivot = V(w, 1) * 0.01f; continue;
                        case "hold": hold = GripOf(w[1]); continue;
                        case "part": parts.Add(ReadPart(w)); continue;
                        case "box": { Vector3 a = V(w, 2) * 0.01f, b = V(w, 5) * 0.01f; var box = new Bounds(a, Vector3.zero); box.Encapsulate(b); parts[PartOf(w[1])].boxes.Add(box); continue; }
                        case "grip": grips.Add(ReadGrip(w)); continue;
                        case "tac": case "empty":
                            now = new Draft[variations];
                            for (int i = 0; i < variations; i++)
                            {
                                now[i] = new Draft { parts = new List<Key>[parts.Count] };
                                for (int p = 0; p < parts.Count; p++) now[i].parts[p] = new List<Key>();
                            }
                            drafts[w[0]] = now;
                            continue;
                    }
                    if (now == null) throw new Exception("a key before 'tac' or 'empty'");
                    for (int i = 0; i < now.Length; i++)
                    {
                        if (only >= 0 && (only >> i & 1) == 0) continue;
                        var d = now[i];
                        switch (w[0])
                        {
                            case "gun": d.gun.Add(ReadKey(w, 1)); break;
                            case "clip": d.clip.Add(new Key { when = T(w[1]), move = new Vector3(1f - F(w[2]), 0f, 0f) }); break;
                            case "elbow": (w[1] == "left" ? d.elbowL : d.elbowR).Add(ReadKey(w, 2)); break;
                            case "left": d.left.Add(ReadHold(w)); break;
                            case "right": d.right.Add(ReadHold(w)); break;
                            case "knock": d.knocks.Add(new Knock { when = T(w[1]), move = V(w, 2) * 0.01f, turn = V(w, 5), hz = w.Length > 8 ? F(w[8]) : 5f, damping = w.Length > 9 ? F(w[9]) : 0.42f }); break;
                            case "show": d.events.Add(new Event { act = Act.Show, part = PartOf(w[1]), when = T(w[2]) }); break;
                            case "hide": d.events.Add(new Event { act = Act.Hide, part = PartOf(w[1]), when = T(w[2]) }); break;
                            case "drop": d.events.Add(new Event { act = Act.Drop, part = PartOf(w[1]), when = T(w[2]), speed = V(w, 3) }); break;
                            case "jolt": d.events.Add(new Event { act = Act.Jolt, when = T(w[1]), speed = new Vector3(F(w[2]), 0f, 0f) }); break;
                            default: d.parts[PartOf(w[0])].Add(ReadKey(w, 1)); break;
                        }
                    }
                }
                catch (Exception e) { throw new Exception($"{gun}, line {n - from + 1} \"{line}\": {e.Message}"); }
            }
            foreach (var pair in drafts)
            {
                var all = new Case[pair.Value.Length];
                for (int i = 0; i < all.Length; i++)
                {
                    var d = pair.Value[i];
                    all[i] = new Case
                    {
                        gun = d.gun.ToArray(), clip = d.clip.ToArray(), elbowL = d.elbowL.ToArray(), elbowR = d.elbowR.ToArray(), left = d.left.ToArray(), right = d.right.ToArray(),
                        knocks = d.knocks.ToArray(), events = d.events.ToArray(), parts = Array.ConvertAll(d.parts, p => p.ToArray()),
                    };
                }
                if (pair.Key == "tac") tactical = all; else empty = all;
            }
        }

        private Part ReadPart(string[] w)
        {
            var p = new Part { name = w[1], bone = w[2] };
            if (Array.IndexOf(Words, p.name) >= 0) throw new Exception($"'{p.name}' is a word of this language, name the part otherwise");
            for (int i = 3; i < w.Length; i++)
                switch (w[i])
                {
                    case "pivot": p.pivot = V(w, i + 1) * 0.01f; i += 3; break;
                    case "on": p.on = PartOf(w[++i]); break;
                    case "sights": p.sights = true; break;
                    default: throw new Exception("unknown word " + w[i]);
                }
            return p;
        }

        private Grip ReadGrip(string[] w)
        {
            var g = new Grip { name = w[1], gap = 0.001f };
            for (int i = 2; i < w.Length; i++)
                switch (w[i])
                {
                    case "on": if (w[++i] != "gun") g.part = PartOf(w[i]); break;
                    case "body": g.body = true; break;
                    case "right": g.right = true; break;
                    case "at": g.at = V(w, i + 1) * 0.01f; i += 3; break;
                    case "fingers": g.fingers = V(w, i + 1); i += 3; break;
                    case "palm": g.palm = V(w, i + 1); i += 3; break;
                    case "curl": g.curl = V(w, i + 1); i += 3; break;
                    case "thumbat": g.thumb = new Vector2(F(w[i + 1]), F(w[i + 2])); i += 2; break;
                    case "gap": g.gap = F(w[++i]) * 0.01f; break;
                    default: g.form = (Form)Enum.Parse(typeof(Form), w[i], true); break;
                }
            if (g.fingers == Vector3.zero || g.palm == Vector3.zero) throw new Exception("a grip needs 'fingers' and 'palm'");
            return g;
        }

        private static Key ReadKey(string[] w, int i)
        {
            var k = new Key { when = T(w[i]), move = V(w, i + 1) * 0.01f };
            i += 4;
            if (i + 2 < w.Length && IsNumber(w[i])) { k.turn = V(w, i); i += 3; }
            for (; i < w.Length; i++)
                switch (w[i])
                {
                    case "stop": k.stop = true; break;
                    case "hit": k.hit = true; break;
                    case "jump": k.jump = true; break;
                    case "body": k.body = 1f; break;
                    default: throw new Exception("unknown word " + w[i]);
                }
            return k;
        }

        /// <summary>left from to grip [arc x y z] [via] [hit] [open share]</summary>
        private Hold ReadHold(string[] w)
        {
            var h = new Hold { from = T(w[1]), to = T(w[2]), grip = w[3] == "rest" ? -2 : w[3] == "clip" ? -1 : GripOf(w[3]), open = 0.55f };
            for (int i = 4; i < w.Length; i++)
                switch (w[i])
                {
                    case "arc": h.arc = V(w, i + 1) * 0.01f; i += 3; break;
                    case "via": h.via = true; break;
                    case "hit": h.hit = true; break;
                    case "open": h.open = F(w[++i]); break;
                    default: throw new Exception("unknown word " + w[i]);
                }
            return h;
        }

        private int PartOf(string name)
        {
            int i = parts.FindIndex(p => p.name == name);
            return i >= 0 ? i : throw new Exception("no part " + name);
        }

        private int GripOf(string name)
        {
            int i = grips.FindIndex(g => g.name == name);
            return i >= 0 ? i : throw new Exception("no grip " + name);
        }

        private static float F(string s) => float.Parse(s, NumberStyles.Float, CultureInfo.InvariantCulture);
        private static bool IsNumber(string s) => float.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out _);
        private static Vector3 V(string[] w, int i) => new Vector3(F(w[i]), F(w[i + 1]), F(w[i + 2]));

        private static When T(string s)
        {
            int cue = s.StartsWith("out", StringComparison.Ordinal) ? 1 : s.StartsWith("in", StringComparison.Ordinal) ? 2 : s.StartsWith("bolt", StringComparison.Ordinal) ? 3 : 0;
            string rest = cue == 0 ? s : s.Substring(cue == 1 ? 3 : cue == 2 ? 2 : 4);
            return new When { cue = cue, add = rest.Length == 0 ? 0f : F(rest) };
        }
    }
}
