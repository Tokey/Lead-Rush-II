using System;

namespace LR2.Score
{
    // The character of each map for the live score. The composer invents key, tempo, motif, chords, figures and order new for every match;
    // what stays the same from match to match on one map is what stands in this table.

    public enum ScoreScale : byte { Aeolian, Dorian, Phrygian, Harmonic, Count }

    /// <summary>Drum grammars. Each match writes its own patterns inside the rules of a grammar.</summary>
    public enum GrooveKind : byte { FourFloor, HalfTime, Broken, Toms, Industrial, Electro, Straight, Count }

    public enum BassKind : byte { Rolling, OffBeat, Gallop, Riff, Long, Eighths, Pulse, Count }

    public enum OstinatoKind : byte { PedalLine, Neighbour, Dotted, Octaves, Falling, Count }

    /// <summary>Weights and limits of one map. Every weight is relative: 1 = usual, 0 = never.</summary>
    public sealed class ScoreStyle
    {
        public string map;
        public float bpmLow, bpmHigh;
        public float[] modes;        // by ScoreScale
        public float[] grooves;      // by GrooveKind
        public float[] basses;       // by BassKind
        public float[] ostinatos;    // by OstinatoKind
        public float light;          // -1 dark .. 1 open: which chords the map leans to
        public float grit;           // share of the distorted bass
        public float metal, toms;    // how early they enter
        public float lead, arp, stab, strings, brass, ostinato, warm;   // how often each colour is chosen
        public float swing;          // delay of every second 16th, share of a 16th
        public float leadSpace;      // share of the phrases without a tune
        public float topsCap;        // energy the hats see at most (keeps room for steps and shots)
        public float pedal;          // share of chord paths over a held bass note
        public int motifColour;      // semitone above the tonic that the motif likes to touch (1 flat second, 2 ninth, 6 tritone, 8 flat sixth, 9 dorian sixth)
        public int leadShift;        // semitones: a map may sing lower than the others
        public int rootLow;          // lowest note of the bass register
    }

    public static class ScoreStyles
    {
        // order of the weights:            Aeolian Dorian Phrygian Harmonic
        // grooves:                          4floor half broken toms industrial electro straight
        // basses:                           rolling offbeat gallop riff long eighths pulse
        // ostinatos:                        pedalline neighbour dotted octaves falling

        /// <summary>Salt heaps by the sea in low gold light: wide and cold, driving, open fifths, high strings.</summary>
        private static readonly ScoreStyle Saltworks = new ScoreStyle
        {
            map = "Saltworks", bpmLow = 117f, bpmHigh = 125f,
            modes = new[] { 3.0f, 3.0f, 0.6f, 0.2f },
            grooves = new[] { 3.0f, 1.0f, 1.7f, 0.8f, 0.4f, 1.7f, 1.5f },
            basses = new[] { 2.4f, 1.4f, 1.1f, 2.0f, 1.0f, 1.4f, 1.3f },
            ostinatos = new[] { 2.0f, 0.7f, 2.0f, 1.0f, 1.4f },
            light = 0.18f, grit = 0.45f, metal = 0.45f, toms = 0.6f,
            lead = 1.0f, arp = 0.7f, stab = 0.8f, strings = 1.1f, brass = 0.5f, ostinato = 1.0f, warm = 1.1f,
            swing = 0.05f, leadSpace = 0.42f, topsCap = 0.95f, pedal = 0.45f, motifColour = 2, leadShift = 0, rootLow = 28
        };

        /// <summary>Abandoned blocks under sodium lamps: gritty, broken beats, distrust, flat seconds.</summary>
        private static readonly ScoreStyle Deadsector = new ScoreStyle
        {
            map = "Deadsector", bpmLow = 108f, bpmHigh = 116f,
            modes = new[] { 2.4f, 0.5f, 3.0f, 0.3f },
            grooves = new[] { 1.1f, 2.0f, 3.0f, 0.6f, 1.2f, 3.0f, 0.9f },
            basses = new[] { 1.1f, 0.6f, 0.8f, 3.6f, 1.3f, 0.9f, 1.7f },
            ostinatos = new[] { 1.4f, 2.0f, 1.2f, 1.4f, 1.0f },
            light = -0.20f, grit = 0.90f, metal = 0.85f, toms = 0.5f,
            lead = 0.85f, arp = 0.5f, stab = 1.3f, strings = 0.5f, brass = 0.5f, ostinato = 1.0f, warm = 0.6f,
            swing = 0.10f, leadSpace = 0.48f, topsCap = 0.95f, pedal = 0.55f, motifColour = 1, leadShift = -3, rootLow = 28
        };

        /// <summary>Hammers and hot steel: heavy, slower, toms and metal, low brass and strings.</summary>
        private static readonly ScoreStyle Foundry = new ScoreStyle
        {
            map = "Foundry", bpmLow = 104f, bpmHigh = 112f,
            modes = new[] { 2.4f, 0.5f, 2.0f, 1.0f },
            grooves = new[] { 1.2f, 2.2f, 0.7f, 3.0f, 3.0f, 0.8f, 0.9f },
            basses = new[] { 0.8f, 0.4f, 1.9f, 1.6f, 1.6f, 2.0f, 2.0f },
            ostinatos = new[] { 2.4f, 1.6f, 1.2f, 0.8f, 1.2f },
            light = -0.12f, grit = 0.65f, metal = 1.3f, toms = 1.3f,
            lead = 0.6f, arp = 0.25f, stab = 0.7f, strings = 1.0f, brass = 1.3f, ostinato = 1.5f, warm = 0.6f,
            swing = 0.0f, leadSpace = 0.50f, topsCap = 0.85f, pedal = 0.50f, motifColour = 8, leadShift = -5, rootLow = 28
        };

        /// <summary>Lit lanes and steel targets: exact, quick, clean lines, little drama.</summary>
        private static readonly ScoreStyle TestRange = new ScoreStyle
        {
            map = "TestRange", bpmLow = 122f, bpmHigh = 130f,
            modes = new[] { 2.2f, 3.2f, 0.3f, 0.0f },
            grooves = new[] { 3.0f, 0.6f, 1.6f, 0.4f, 0.6f, 1.6f, 2.0f },
            basses = new[] { 2.6f, 2.2f, 0.9f, 1.4f, 0.4f, 1.6f, 1.6f },
            ostinatos = new[] { 1.6f, 0.5f, 2.2f, 1.6f, 1.0f },
            light = 0.10f, grit = 0.30f, metal = 0.35f, toms = 0.35f,
            lead = 0.75f, arp = 0.95f, stab = 0.9f, strings = 0.6f, brass = 0.25f, ostinato = 1.1f, warm = 0.9f,
            swing = 0.03f, leadSpace = 0.52f, topsCap = 0.90f, pedal = 0.45f, motifColour = 9, leadShift = 0, rootLow = 28
        };

        /// <summary>The menu: the same world before the match, a slower piece that goes through a form of its own.</summary>
        private static readonly ScoreStyle Menu = new ScoreStyle
        {
            map = "Menu", bpmLow = 104f, bpmHigh = 112f,
            modes = new[] { 3.0f, 2.0f, 0.8f, 0.4f },
            grooves = new[] { 1.6f, 2.2f, 1.2f, 0.9f, 0.5f, 1.6f, 0.8f },
            basses = new[] { 1.6f, 0.6f, 0.8f, 1.8f, 1.8f, 1.4f, 1.6f },
            ostinatos = new[] { 2.0f, 1.0f, 1.8f, 0.8f, 1.4f },
            light = 0.0f, grit = 0.45f, metal = 0.5f, toms = 0.7f,
            lead = 1.2f, arp = 0.7f, stab = 0.6f, strings = 1.2f, brass = 0.8f, ostinato = 1.1f, warm = 1.1f,
            swing = 0.04f, leadSpace = 0.34f, topsCap = 0.70f, pedal = 0.45f, motifColour = 2, leadShift = -2, rootLow = 28
        };

        /// <summary>The style of a map by its scene name; anything unknown plays like Saltworks.</summary>
        public static ScoreStyle For(string map)
        {
            if (string.IsNullOrEmpty(map)) return Menu;
            if (Has(map, "deadsector")) return Deadsector;
            if (Has(map, "foundry")) return Foundry;
            if (Has(map, "testrange") || Has(map, "range") || Has(map, "aimlab")) return TestRange;
            if (Has(map, "menu")) return Menu;
            return Saltworks;
        }

        private static bool Has(string text, string part) => text.IndexOf(part, StringComparison.OrdinalIgnoreCase) >= 0;
    }
}
