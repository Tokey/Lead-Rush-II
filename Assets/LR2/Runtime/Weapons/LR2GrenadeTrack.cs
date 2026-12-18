using System.Collections.Generic;
using LR2.Combat;
using UnityEngine;

namespace LR2.Weapons
{
    /// <summary>
    /// The path of every frag grenade of the last few seconds (user 12-18: "add a grenade killcam too ... it should follow the
    /// grenade... similarly to the headshot bullet"). Each grenade writes where it is 60 times a second from the throw to the blast;
    /// the killcam finds the one that killed and flies after it. Kept 8 s, at most 16 grenades.
    /// </summary>
    public sealed class LR2GrenadeTrack
    {
        public Combatant thrower;
        public float thrownAt, explodeAt = -1f;
        public Vector3 blastPos;
        public GameObject prefab;
        public readonly List<float> t = new List<float>(200);
        public readonly List<Vector3> p = new List<Vector3>(200);
        public readonly List<Quaternion> r = new List<Quaternion>(200);
        public bool Exploded => explodeAt >= 0f;

        private const float Keep = 8f, Step = 1f / 60f;
        private const int MaxTracks = 16, MaxSamples = 400;
        private static readonly List<LR2GrenadeTrack> s_tracks = new List<LR2GrenadeTrack>();

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics() => s_tracks.Clear();

        internal static LR2GrenadeTrack Start(Combatant thrower, GameObject prefab, Transform at)
        {
            float now = Time.time;
            s_tracks.RemoveAll(x => now - x.thrownAt > Keep);
            while (s_tracks.Count >= MaxTracks) s_tracks.RemoveAt(0);
            var track = new LR2GrenadeTrack { thrower = thrower, thrownAt = now, prefab = prefab };
            track.Add(at);
            s_tracks.Add(track);
            return track;
        }

        internal void Add(Transform at)
        {
            float now = Time.time;
            if (t.Count > 0 && now - t[t.Count - 1] < Step * 0.9f) return;
            if (t.Count >= MaxSamples) return;
            t.Add(now);
            p.Add(at.position);
            r.Add(at.rotation);
        }

        internal void Blast(Vector3 pos, Transform at)
        {
            Add(at);
            explodeAt = Time.time;
            blastPos = pos;
        }

        /// <summary>The grenade of this thrower that went off closest to <paramref name="time"/> (within 0.6 s) near the victim.</summary>
        public static LR2GrenadeTrack Find(Combatant thrower, float time, Vector3 victimPos)
        {
            LR2GrenadeTrack best = null;
            float bestScore = float.MaxValue;
            foreach (var x in s_tracks)
            {
                if (x.thrower != thrower || !x.Exploded || x.t.Count < 2) continue;
                float dt = Mathf.Abs(x.explodeAt - time);
                if (dt > 0.6f) continue;
                float score = dt * 10f + Vector3.Distance(x.blastPos, victimPos) * 0.1f;
                if (score < bestScore) { bestScore = score; best = x; }
            }
            return best;
        }

        /// <summary>Where the grenade was at <paramref name="time"/> (held at the ends).</summary>
        public void Sample(float time, out Vector3 pos, out Quaternion rot)
        {
            int n = t.Count;
            if (time <= t[0]) { pos = p[0]; rot = r[0]; return; }
            if (time >= t[n - 1]) { pos = p[n - 1]; rot = r[n - 1]; return; }
            int lo = 0, hi = n - 1;
            while (hi - lo > 1) { int m = (lo + hi) >> 1; if (t[m] <= time) lo = m; else hi = m; }
            float k = Mathf.InverseLerp(t[lo], t[hi], time);
            pos = Vector3.Lerp(p[lo], p[hi], k);
            rot = Quaternion.Slerp(r[lo], r[hi], k);
        }

        /// <summary>Its velocity at <paramref name="time"/>, from the path 0.05 s either side.</summary>
        public Vector3 Velocity(float time)
        {
            Sample(time - 0.05f, out var a, out _);
            Sample(time + 0.05f, out var b, out _);
            return (b - a) / 0.1f;
        }
    }
}
