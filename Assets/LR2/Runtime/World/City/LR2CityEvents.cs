using System;
using System.Collections.Generic;
using System.Globalization;
using LR2.AI;
using LR2.Combat;
using LR2.Core;
using LR2.FX;
using LR2.Game;
using LR2.UI;
using Unity.AI.Navigation;
using UnityEngine;
using UnityEngine.AI;

namespace LR2.World.City
{
    /// <summary>
    /// Lane D: the four events of the city. D: the display walls fall off the corner blocks (20 % of the match). C: the road breaks into the station
    /// (35 %). A: the tower comes down (50 to 60 %, <see cref="LR2CityTower"/>, driven by <see cref="LR2LevoStrike"/>). B: the jib of
    /// the crane falls and is a way to the roof of the diner (75 %). Whoever runs the match draws moments and seeds once; an event is a number, a
    /// seed and a beginning, everything else follows from the seconds since then: that is what the log rows (CITY_EVENT) and the network
    /// entry hold, and a replay can go to any moment.
    /// <para>In automated runs only with <c>-lr2Levolution</c> and <c>-lr2CityAt D=8,C=20,B=70</c> (seconds of the match; the tower: <c>-lr2LevoAt</c>).
    /// Without events the tower leans and burns all the same.</para>
    /// </summary>
    public static class LR2CityEvents
    {
        /// <summary>Trial and bake: only a place with the materials in it. The pieces are made while the map starts (<see cref="CityEventHost"/>).</summary>
        public static void Build(CityContext c)
        {
            var go = new GameObject("Events");
            go.transform.SetParent(c.Gameplay, false);
            var h = go.AddComponent<CityEventHost>();
            h.mesh = new Material[(int)CityMat.Count];
            for (int i = 0; i < h.mesh.Length; i++) h.mesh[i] = c.Mat((CityMat)i);
            h.lid = CityCore.RoadLid;
        }

        /// <summary>How far the evening is, for music and sky: 0 before anything, 1 after the display walls, 2 the road, 3 the tower tips, 4 it lies, 5 the crane.</summary>
        public static int Stage => CityEventHost.Instance != null ? CityEventHost.Instance.Stage : 0;
        /// <summary>The power of the streets is gone (the tower lies).</summary>
        public static bool Blackout => CityEventHost.PowerFails >= 0f && Time.time > CityEventHost.PowerFails;

        internal static void NetRead(float since, int id, int seed) => CityEventHost.Net(id, seed, since);
        internal static void ReplayPrepare() => CityEventHost.Instance?.ReplaySet(null);
        /// <summary>The world of a moment: these events (id, seed, seconds since) had begun.</summary>
        internal static void ReplaySet(List<(int id, int seed, float since)> begun) => CityEventHost.Instance?.ReplaySet(begun);
        internal static void ReplayBegin(int id, int seed) => CityEventHost.Instance?.Begin(id, seed, 0f, true);
        internal static bool Read(string extra, out int id, out int seed)
        {
            seed = 0;
            return int.TryParse(TelemetryMatchReplayer.ExtraField(extra, "id"), NumberStyles.Integer, CultureInfo.InvariantCulture, out id)
                && int.TryParse(TelemetryMatchReplayer.ExtraField(extra, "seed"), NumberStyles.Integer, CultureInfo.InvariantCulture, out seed);
        }
        /// <summary>For a replay of a match with the tower: puts it on the list of the large things again.</summary>
        internal static bool Register() { var h = CityEventHost.Instance; if (h == null || h.Tower == null) return false; LR2Levolution.Register(h.Tower); return true; }
    }

    /// <summary>What happens when, in order. A step that was passed in one go (a jump, a late guest) is told that it is not happening now.</summary>
    internal sealed class CityTimeline
    {
        private readonly List<(float at, Action<bool> what)> _all = new List<(float, Action<bool>)>();
        private int _next;
        private bool _sorted;
        public void At(float at, Action<bool> what) { _all.Add((at, what)); _sorted = false; }
        public void Rewind() => _next = 0;
        public void Run(float t, bool live)
        {
            if (!_sorted)
            {
                _sorted = true;
                // stable: steps of one moment stay in the order they were given in
                for (int i = 1; i < _all.Count; i++) for (int k = i; k > 0 && _all[k].at < _all[k - 1].at; k--) (_all[k], _all[k - 1]) = (_all[k - 1], _all[k]);
            }
            while (_next < _all.Count && t >= _all[_next].at) _all[_next++].what(live);
        }
    }

    /// <summary>One of the three smaller events.</summary>
    internal abstract class CityEvent
    {
        public CityEventHost Host;
        /// <summary><see cref="Never"/>, or the <see cref="Time.time"/> it began. That is below zero for a player who joins a match in
        /// which it began longer ago than his game has been running, so the sign says nothing.</summary>
        public float Began = Never;
        public const float Never = float.MinValue;
        public bool Begun => Began != Never;
        public int Seed;
        public bool Replay;
        protected readonly CityTimeline Line = new CityTimeline();
        protected bool Kills(bool live) => live && !Replay;

        public abstract string Name { get; }
        /// <summary>Seconds from the first sign to the blow, and until nothing of it moves any more.</summary>
        public abstract float Warn { get; }
        public abstract float Over { get; }
        public abstract string Says { get; }
        public abstract Vector3 Place { get; }
        public abstract void Build();
        protected abstract void Pose(float t);
        protected virtual void Reset() { }
        /// <summary>Marks and clears the places.</summary>
        protected virtual void Danger(float until) { }
        /// <summary>Dust of it that still hangs after a jump.</summary>
        protected virtual void Dust(float since) { }

        public float Seconds => Begun ? Time.time - Began : -1f;

        public void Start(int seed, float ago, bool replay)
        {
            Seed = seed; Replay = replay;
            Began = Time.time - ago;
            Line.Rewind();
            if (ago > 1.5f) { Dust(ago); Pose(Mathf.Min(ago, Over)); Line.Run(ago, false); }
            else if (!replay && !CityEventHost.Stay) Danger(Began + Warn + 1.5f);
        }

        public void Tick()
        {
            if (!Begun) { Idle(); return; }
            float t = Time.time - Began;
            Pose(Mathf.Min(t, Over));
            Line.Run(t, true);
        }
        protected virtual void Idle() { }

        public void Whole()
        {
            if (!Begun) return;
            Began = Never;
            Line.Rewind();
            Reset();
            Pose(0f);
        }

        protected float R(int k, float a, float b) => Mathf.Lerp(a, b, LR2ShellMesh.Rnd(Seed, k, 4263));
    }
}
