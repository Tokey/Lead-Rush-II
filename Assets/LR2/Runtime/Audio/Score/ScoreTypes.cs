using System;
using System.Collections.Generic;

namespace LR2.Score
{
    // The contract between the game, the composer and the mixer of the live score (12-22, user: "procedural music that changes based on how the
    // player is playing and what is happening in the match, so everytime it sounds new"). Core files use no UnityEngine: the same code runs
    // in the console renderer (scratch folder music1/render), which turns a match log into a WAV file.

    /// <summary>Where the match stands. Menu music is a piece of its own.</summary>
    public enum ScorePhase { Silent, Menu, Countdown, Play, SuddenDeath, Won, Lost, Draw }

    /// <summary>What just happened. The mixer and the composer hear each one once.</summary>
    public enum ScoreEventKind
    {
        None, Kill, Headshot, MultiKill, Death, Respawn, HitTaken, HitDealt, NearMiss, Explosion, WallCollapse, GrenadeThrown, LastRound, Reload,
        LeadTaken, LeadLost, Objective, LastThirtySeconds, LastTenSeconds, PlayerCustom,
        PhaseChanged             // state.phase is a new one (start, sudden death, won, lost): answered at once
    }

    /// <summary>Bits of NoteEvent.group: which layer a note belongs to, so that the composer can take back what it has planned.</summary>
    public static class ScoreLayer
    {
        public const short Kick = 1, Snare = 2, Tops = 4, Perc = 8, Bass = 16, Ostinato = 32, Harmony = 64, Lead = 128, Fx = 256, Heart = 512;
        public const short Floor = Kick | Snare | Tops | Perc | Bass | Ostinato;
        public const short All = Floor | Harmony | Lead | Fx | Heart;
    }

    /// <summary>One thing that happened; size 0..1 (an explosion next to the player is 1, one far away 0.2).</summary>
    public struct ScoreEvent
    {
        public ScoreEventKind kind;
        public float size;
        public double time;          // seconds on the clock of the score
        public ScoreEvent(ScoreEventKind kind, float size, double time) { this.kind = kind; this.size = size; this.time = time; }
    }

    /// <summary>How the player plays and what the match does, smoothed by the feeder, 10 or more times a second.</summary>
    public struct ScoreState
    {
        public ScorePhase phase;
        public float intensity;      // 0..1 how hot it is for the player right now (own shots, hits, near misses, enemies in view)
        public float contact;        // 0..1 an enemy is in view or was a moment ago
        public float danger;         // 0..1 hits taken, low health, rounds passing close
        public float aggression;     // 0..1 the player's style over the last half minute: running and pushing 1, holding and sneaking 0
        public float flow;           // 0..1 a good run: kills without dying, hits per round; falls after a death
        public float health;         // 0..1
        public float lead;           // -1..1 behind .. ahead, 0 level
        public float progress;       // 0..1 of the match (clock or score, the nearer end)
        public float secondsLeft;    // to the end of the match, or 9999
        public float dark, storm, indoors;   // 0..1
        public bool sprinting, aiming, alive;
        public int streak;           // kills since the last death
    }

    /// <summary>Fixed for one match.</summary>
    public struct ScoreSetup
    {
        public ulong seed;           // a new one for every match; network matches may share it
        public string map;           // Saltworks, Deadsector, Foundry, TestRange, Menu
        public float matchSeconds;
        public int sampleRate;
    }

    /// <summary>One note or hit. Times are seconds on the clock of the score, so that human timing needs no grid.</summary>
    public struct NoteEvent
    {
        public double start;
        public float length;         // seconds, for held sounds; a one shot rings out by itself
        public short instrument;     // index in the kit, IScoreKit.Find
        public float midi;           // 60 for drums
        public float velocity;       // 0..1
        public float pan;            // -1..1
        public float cutoff;         // 0..1 of the open filter, 1 = open
        public float slideTo;        // midi the pitch slides to over the length, 0 = none
        public short group;          // bits of ScoreLayer (0 = never stopped): the composer may stop what it has planned (StopGroup)
        public float attack;         // seconds of fade in, 0 = as recorded (swells of pads, strings, brass)
        public float release;        // seconds of fade out after the length, 0 = the usual one of the mixer
    }

    /// <summary>The bar line the composer works on.</summary>
    public struct ScoreClock
    {
        public double barStart;      // seconds
        public double secondsPerBeat;
        public int bar;              // since the start of the piece
        public int beatsPerBar;
    }

    /// <summary>Slow wishes of the composer to the mixer, one set per bar, reached smoothly.</summary>
    public struct ScoreMix
    {
        public float drums, bass, harmony, lead, fx;     // gains, 1 = as mixed in the kit
        public float cutoff;                             // 0..1 low pass over everything but the drums
        public float sideChain;                          // 0..1 how deep the kick pushes the rest down
        public float width;                              // 0..1.2
        public float hold;                               // only in React: seconds this mix lasts before the mix of the bar comes back, 0 = to the next bar line
        public static ScoreMix Unity => new ScoreMix { drums = 1f, bass = 1f, harmony = 1f, lead = 1f, fx = 1f, cutoff = 1f, sideChain = 0.35f, width = 1f };
    }

    public interface IScoreKit
    {
        /// <summary>Index of an instrument by its name, -1 if the kit does not have it.</summary>
        short Find(string name);
        string Name { get; }
        /// <summary>Lowest and highest note the instrument sounds good at.</summary>
        void Range(short instrument, out float lowMidi, out float highMidi);
        /// <summary>Length in seconds of a one shot at its own pitch (so that a riser can end on a bar line).</summary>
        float Seconds(short instrument);
    }

    /// <summary>Writes the music. Called from one worker thread only, never from the audio thread; allocates nothing after Begin.</summary>
    public interface IScoreComposer
    {
        void Begin(in ScoreSetup setup, IScoreKit kit);
        /// <summary>Seconds per beat and beats of the next bar (tempo may drift or jump at a bar line).</summary>
        void NextBar(ref ScoreClock clock);
        /// <summary>Writes the notes of this bar into the list (cleared by the caller) and the mix of the bar.</summary>
        void ComposeBar(in ScoreClock clock, in ScoreState state, List<NoteEvent> notes, ref ScoreMix mix);
        /// <summary>Something happened: notes at once or on the next beat or bar line (the composer decides), written like in ComposeBar.</summary>
        void React(in ScoreEvent what, in ScoreClock clock, in ScoreState state, List<NoteEvent> notes, ref ScoreMix mix);
        /// <summary>
        /// A mask of ScoreLayer bits, read after every ComposeBar and React (0 = none). Every planned note with (group and StopGroup) != 0 that starts
        /// at StopFrom or later and has not started yet is dropped BEFORE the notes of the same call are added.
        /// </summary>
        short StopGroup { get; }
        /// <summary>Seconds on the clock of the score: notes that start earlier stay.</summary>
        double StopFrom { get; }
        /// <summary>A mask of ScoreLayer bits: voices of these layers that sound at StopFrom are let go there (fade of about 80 ms).</summary>
        short ReleaseGroup { get; }
    }
}
