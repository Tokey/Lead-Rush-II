using System;

namespace LR2.Score
{
    // The character of each map for the live score. The composer invents key, tempo, motif, chords, figures and order new for every match;
    // what stays the same from match to match on one map is what stands in this table.

    public enum ScoreScale : byte { Aeolian, Dorian, Phrygian, Harmonic, Count }

    /// <summary>Drum grammars of a rock band. Each match writes its own patterns inside the rules of a grammar.</summary>
    public enum GrooveKind : byte { Rock, Drive, Gallop, HalfTime, Toms, Punk, Stomp, Count }

    /// <summary>What the picked bass does under the riff: straight eighths, the riff itself, long roots, the gallop.</summary>
    public enum BassKind : byte { Eighths, Lock, Root, Gallop, Count }

    /// <summary>How a guitar riff is built. The last two are chords for the wide parts.</summary>
    public enum RiffKind : byte { Chug, Gallop, Pedal, Stomp, Run, Ring, Down, Count }

    public enum OstinatoKind : byte { Eighths, Sixteenths, Octaves, Neighbour, Falling, Count }

    /// <summary>Weights and limits of one map. Every weight is relative: 1 = usual, 0 = never.</summary>
    public sealed class ScoreStyle
    {
        public string map;
        public float bpmLow, bpmHigh;
        public float[] modes;        // by ScoreScale
        public float[] grooves;      // by GrooveKind
        public float[] basses;       // by BassKind
        public float[] riffs;        // by RiffKind, the first five
        public float[] ostinatos;    // by OstinatoKind
        public float down;           // share of the wide parts in struck eighths instead of ringing chords
        public float light;          // -1 dark .. 1 open: which chords the map leans to
        public float grit;           // share of the distorted bass
        public float metal, toms;    // how early they enter
        public float lead, arp, strings, brass, ostinato, warm;   // how often each colour is chosen (brass and warm chords: 0, the kits leave them out)
        public float leadSpace;      // share of the phrases without a tune
        public float topsCap;        // energy the hats see at most (keeps room for steps and shots)
        public float pedal;          // share of chord paths over a held bass note
        public int motifColour;      // semitone above the tonic that the riff and the motif like to touch (1 flat second, 3 third, 6 tritone, 8 flat sixth, 10 flat seventh)
        public int leadShift;        // semitones: a map may sing lower than the others
        public int rootLow;          // lowest note of the bass register
        public float[] tonics;       // weight of each first key, by semitone from C: a riff wants the open low string
    }

    public static class ScoreStyles
    {
        // order of the weights:            Aeolian Dorian Phrygian Harmonic
        // grooves:                          rock drive gallop halftime toms punk stomp
        // basses:                           eighths lock root gallop
        // riffs:                            chug gallop pedal stomp run
        // ostinatos:                        eighths sixteenths octaves neighbour falling
        // tonics:                           c c# d d# e f f# g g# a a# b

        /// <summary>Salt heaps by the sea in low gold light: wide open strings, driving eighths, ringing chords, octave tunes.</summary>
        private static readonly ScoreStyle Saltworks = new ScoreStyle
        {
            map = "Saltworks", bpmLow = 126f, bpmHigh = 136f,
            modes = new[] { 4.0f, 0.8f, 0.8f, 0.2f },
            grooves = new[] { 2.6f, 3.0f, 1.4f, 0.4f, 0.8f, 0.7f, 0.8f },
            basses = new[] { 3.0f, 1.6f, 0.5f, 0.8f },
            riffs = new[] { 1.8f, 1.2f, 3.0f, 0.8f, 1.4f },
            ostinatos = new[] { 2.0f, 1.2f, 1.2f, 0.6f, 1.2f },
            down = 0.30f, light = 0.10f, grit = 0.55f, metal = 0.15f, toms = 0.7f,
            lead = 1.1f, arp = 1.0f, strings = 0.8f, brass = 0f, ostinato = 0.8f, warm = 0f,
            leadSpace = 0.42f, topsCap = 0.95f, pedal = 0.15f, motifColour = 8, leadShift = 0, rootLow = 26,
            tonics = new[] { 0f, 0f, 1.4f, 0f, 4f, 0.5f, 1.4f, 0f, 0f, 1f, 0f, 0f }
        };

        /// <summary>Abandoned blocks under sodium lamps: low, mean, tight muted strings, flat seconds, a synth pulse behind.</summary>
        private static readonly ScoreStyle Deadsector = new ScoreStyle
        {
            map = "Deadsector", bpmLow = 116f, bpmHigh = 125f,
            modes = new[] { 1.8f, 0.2f, 4.0f, 0.3f },
            grooves = new[] { 3.0f, 1.8f, 1.2f, 0.5f, 0.7f, 0.3f, 1.4f },
            basses = new[] { 1.8f, 3.0f, 0.5f, 0.8f },
            riffs = new[] { 3.4f, 1.3f, 1.4f, 1.1f, 1.4f },
            ostinatos = new[] { 1.6f, 1.6f, 1.0f, 1.8f, 0.8f },
            down = 0.35f, light = -0.25f, grit = 0.95f, metal = 0.45f, toms = 0.6f,
            lead = 0.85f, arp = 0.7f, strings = 0.7f, brass = 0f, ostinato = 1.3f, warm = 0f,
            leadSpace = 0.50f, topsCap = 0.95f, pedal = 0.20f, motifColour = 1, leadShift = -3, rootLow = 26,
            tonics = new[] { 0f, 0f, 3.4f, 0.8f, 3.0f, 1f, 0.8f, 0f, 0f, 0f, 0f, 0f }
        };

        /// <summary>Hammers and hot steel: the heaviest, slow and square, big toms, anvils on the backbeat, tritones.</summary>
        private static readonly ScoreStyle Foundry = new ScoreStyle
        {
            map = "Foundry", bpmLow = 110f, bpmHigh = 119f,
            modes = new[] { 2.2f, 0.1f, 3.0f, 0.8f },
            grooves = new[] { 2.2f, 1.0f, 2.2f, 1.1f, 1.5f, 0.1f, 2.2f },
            basses = new[] { 1.2f, 3.4f, 0.8f, 1.2f },
            riffs = new[] { 2.4f, 2.6f, 0.7f, 2.0f, 0.8f },
            ostinatos = new[] { 2.4f, 0.8f, 0.8f, 1.6f, 1.0f },
            down = 0.20f, light = -0.15f, grit = 0.85f, metal = 1.2f, toms = 1.3f,
            lead = 0.7f, arp = 0.45f, strings = 0.8f, brass = 0f, ostinato = 0.8f, warm = 0f,
            leadSpace = 0.52f, topsCap = 0.88f, pedal = 0.25f, motifColour = 6, leadShift = -5, rootLow = 26,
            tonics = new[] { 0f, 0f, 4.0f, 1.0f, 2.4f, 0.6f, 0f, 0f, 0f, 0f, 0f, 0f }
        };

        /// <summary>Lit lanes and steel targets: the fastest, exact running eighths, gallops, clean edges, little drama.</summary>
        private static readonly ScoreStyle TestRange = new ScoreStyle
        {
            map = "TestRange", bpmLow = 138f, bpmHigh = 149f,
            modes = new[] { 4.0f, 1.2f, 0.6f, 0.0f },
            grooves = new[] { 2.0f, 3.4f, 1.6f, 0.1f, 0.4f, 2.4f, 0.4f },
            basses = new[] { 4.0f, 1.2f, 0.2f, 0.8f },
            riffs = new[] { 2.2f, 1.6f, 2.0f, 0.3f, 2.2f },
            ostinatos = new[] { 2.4f, 1.0f, 1.6f, 0.4f, 0.8f },
            down = 0.60f, light = 0.05f, grit = 0.45f, metal = 0.10f, toms = 0.45f,
            lead = 0.8f, arp = 0.8f, strings = 0.4f, brass = 0f, ostinato = 1.0f, warm = 0f,
            leadSpace = 0.52f, topsCap = 0.92f, pedal = 0.10f, motifColour = 10, leadShift = 0, rootLow = 26,
            tonics = new[] { 0f, 0f, 0.8f, 0f, 3.4f, 0.4f, 2.0f, 0.6f, 0f, 1.4f, 0f, 0f }
        };

        /// <summary>A besieged city at dusk (B426): urgent and dark, harmonic minor and flat seconds, a pulse under strings, big toms.</summary>
        private static readonly ScoreStyle Manhattan = new ScoreStyle
        {
            map = "Manhattan", bpmLow = 122f, bpmHigh = 132f,
            modes = new[] { 2.4f, 0.1f, 1.6f, 2.6f },
            grooves = new[] { 1.8f, 2.6f, 1.4f, 1.2f, 1.6f, 0.2f, 1.0f },
            basses = new[] { 2.0f, 2.4f, 0.8f, 1.0f },
            riffs = new[] { 2.6f, 2.0f, 2.2f, 0.8f, 1.2f },
            ostinatos = new[] { 1.2f, 3.0f, 1.2f, 1.6f, 0.8f },
            down = 0.30f, light = -0.20f, grit = 0.80f, metal = 0.55f, toms = 1.1f,
            lead = 1.0f, arp = 1.0f, strings = 1.6f, brass = 0f, ostinato = 1.6f, warm = 0f,
            leadSpace = 0.40f, topsCap = 0.85f, pedal = 0.35f, motifColour = 1, leadShift = -2, rootLow = 26,
            tonics = new[] { 0f, 0f, 2.6f, 0.6f, 3.2f, 0.8f, 0.6f, 0f, 0f, 0.8f, 0f, 0f }
        };

        /// <summary>Humid jungle ruins (B431): heavy toms, low woody pulse, sparse tense melody.</summary>
        private static readonly ScoreStyle Jungle = new ScoreStyle
        {
            map = "Jungle", bpmLow = 108f, bpmHigh = 118f,
            modes = new[] { 2.0f, 1.2f, 1.8f, 1.0f },
            grooves = new[] { 1.4f, 2.2f, 1.8f, 1.2f, 1.0f, 0.4f, 1.4f },
            basses = new[] { 2.2f, 1.8f, 1.2f, 0.6f },
            riffs = new[] { 2.0f, 1.4f, 2.2f, 1.0f, 1.0f },
            ostinatos = new[] { 1.6f, 2.4f, 1.4f, 1.2f, 0.8f },
            down = 0.25f, light = -0.10f, grit = 0.55f, metal = 0.25f, toms = 1.6f,
            lead = 0.85f, arp = 0.8f, strings = 1.1f, brass = 0f, ostinato = 1.3f, warm = 0.2f,
            leadSpace = 0.45f, topsCap = 0.78f, pedal = 0.40f, motifColour = 4, leadShift = -2, rootLow = 26,
            tonics = new[] { 0f, 0.6f, 2.2f, 0.4f, 2.8f, 0.8f, 0.8f, 0.4f, 0f, 1.0f, 0f, 0f }
        };

        /// <summary>Sun-baked wadi and oil field (B432): dry wide pulse, phrygian colour, driving percussion.</summary>
        private static readonly ScoreStyle Desert = new ScoreStyle
        {
            map = "Desert", bpmLow = 114f, bpmHigh = 124f,
            modes = new[] { 1.4f, 0.4f, 1.2f, 3.0f },
            grooves = new[] { 2.0f, 2.0f, 1.4f, 1.6f, 1.2f, 0.4f, 1.0f },
            basses = new[] { 2.4f, 2.0f, 0.8f, 0.8f },
            riffs = new[] { 2.4f, 1.6f, 2.0f, 1.0f, 1.2f },
            ostinatos = new[] { 1.4f, 2.6f, 1.6f, 1.2f, 0.8f },
            down = 0.18f, light = 0.05f, grit = 0.68f, metal = 0.40f, toms = 1.3f,
            lead = 1.1f, arp = 1.2f, strings = 0.9f, brass = 0f, ostinato = 1.4f, warm = 0.3f,
            leadSpace = 0.42f, topsCap = 0.82f, pedal = 0.35f, motifColour = 6, leadShift = 0, rootLow = 26,
            tonics = new[] { 0f, 1.0f, 2.4f, 0.4f, 2.6f, 0.6f, 0.6f, 0.2f, 0f, 0.8f, 0f, 0f }
        };

        /// <summary>The menu: the same band before the match, slow burning, a clean guitar over a drone, then the weight comes in.</summary>
        private static readonly ScoreStyle Menu = new ScoreStyle
        {
            map = "Menu", bpmLow = 96f, bpmHigh = 104f,
            modes = new[] { 3.4f, 0.4f, 1.6f, 0.4f },
            grooves = new[] { 2.4f, 1.4f, 0.4f, 1.6f, 1.6f, 0.0f, 1.0f },
            basses = new[] { 2.4f, 1.6f, 1.6f, 0.0f },
            riffs = new[] { 2.2f, 0.4f, 3.0f, 1.6f, 0.8f },
            ostinatos = new[] { 2.4f, 1.0f, 1.0f, 1.0f, 1.4f },
            down = 0.10f, light = -0.05f, grit = 0.55f, metal = 0.2f, toms = 0.8f,
            lead = 1.3f, arp = 1.8f, strings = 1.1f, brass = 0f, ostinato = 0.8f, warm = 0f,
            leadSpace = 0.32f, topsCap = 0.72f, pedal = 0.30f, motifColour = 8, leadShift = -2, rootLow = 26,
            tonics = new[] { 0f, 0f, 2.4f, 0f, 4f, 0f, 0.8f, 0f, 0f, 0.6f, 0f, 0f }
        };

        /// <summary>The style of a map by its scene name; anything unknown plays like Saltworks.</summary>
        public static ScoreStyle For(string map)
        {
            if (string.IsNullOrEmpty(map)) return Menu;
            if (Has(map, "deadsector")) return Deadsector;
            if (Has(map, "foundry")) return Foundry;
            if (Has(map, "manhattan")) return Manhattan;
            if (Has(map, "jungle")) return Jungle;
            if (Has(map, "desert")) return Desert;
            if (Has(map, "testrange") || Has(map, "range") || Has(map, "aimlab")) return TestRange;
            if (Has(map, "menu")) return Menu;
            return Saltworks;
        }

        private static bool Has(string text, string part) => text.IndexOf(part, StringComparison.OrdinalIgnoreCase) >= 0;
    }
}
