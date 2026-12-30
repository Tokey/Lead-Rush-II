using System.Collections.Generic;
using LR2.Combat;
using LR2.Core;
using UnityEngine;

namespace LR2.AI
{
    /// <summary>
    /// B426: jobs away from the street, for a map that names them (only Manhattan does; without places here no bot code runs and no random
    /// number is drawn, so the other maps play as before). Two kinds: a <see cref="Stand"/> is a window, a gap in a parapet or a column that a
    /// bot holds for 10 to 25 s, mostly in pairs; a <see cref="Way"/> is a round trip through the station or over a deck that ends behind the
    /// enemy. The desk below gives them out: some of each team, near ones first, the second of a pair before a new place.
    /// What bots see and how they aim is not touched. <c>-lr2NoPosts</c> turns it off.
    /// </summary>
    public static class BotPosts
    {
        public sealed class Stand
        {
            public string group;
            public Vector3 at;
            /// <summary>Points on the ground of the places he watches from here.</summary>
            public Vector3[] watch;
            public float weight = 1f;
            public BotController holder;
            public float freeAt;
        }

        public sealed class Way
        {
            public string name;
            public Vector3[] at;
            public float weight = 1f;
            public BotController walker;
            public float freeAt;
        }

        public static readonly List<Stand> Stands = new List<Stand>();
        public static readonly List<Way> Ways = new List<Way>();
        public static bool Any => (Stands.Count > 0 || Ways.Count > 0) && !Off;
        private static readonly bool Off = LR2RunFlags.HasFlag("-lr2NoPosts");

        /// <summary>The part of a team that may have a job at one time, and the part of these that go round instead of holding a window.</summary>
        public static float Share = 0.12f, WayShare = 0.28f;

        /// <summary>Where a team match opens: in its first seconds who has no job runs to one of these places, not to the far end of the map.</summary>
        public static Vector3[] Opening = System.Array.Empty<Vector3>();
        public const float OpeningSeconds = 9f;

        /// <summary>The place in the middle where all ways cross: people run past it anyway, so a fight there draws the others less than one elsewhere.</summary>
        public static float MiddleRadius;

        /// <summary>How often somebody runs to another floor after a sound.</summary>
        public static float StoreyShare = LR2RunFlags.Number("-lr2CityStorey", 0.25f);
        /// <summary>Another floor begins this far above or below.</summary>
        public const float Storey = 2.6f;
        /// <summary>Who has no job walks the street: what lies above and below it is given out by the desk (the weights of these points were made
        /// for a time when nobody went there otherwise).</summary>
        public static bool ForPatrol(Vector3 p) => !Any || Mathf.Abs(p.y) < Storey;

        // where the match is hot: the last deaths, as everybody reads them off the kill feed and hears them
        private static readonly List<(float t, Vector3 at)> Hot = new List<(float, Vector3)>();
        private static void OnKilled(KillEvent e)
        {
            if (!Any || e.victim == null) return;
            if (Hot.Count > 7) Hot.RemoveAt(0);
            Hot.Add((Time.time, e.victimPosition));
        }

        /// <summary>From the map, when its places stand.</summary>
        public static void Listen()
        {
            GameEvents.Killed -= OnKilled;
            GameEvents.Killed += OnKilled;
        }

        /// <summary>0 to 1: how many of the places where somebody fell in the last 25 s this stand looks on.</summary>
        public static float Heat(Stand s)
        {
            int all = 0, seen = 0;
            Vector3 eye = s.at + Vector3.up * 1.55f;
            foreach (var (t, at) in Hot)
            {
                if (Time.time - t > 25f) continue;
                all++;
                if ((at - s.at).sqrMagnitude < 2000f && !Physics.Linecast(eye, at + Vector3.up * 1.2f, LR2Layers.VisionMask, QueryTriggerInteraction.Ignore)) seen++;
            }
            return all == 0 ? 0f : seen / (float)all;
        }

        /// <summary>1 when somebody fell beside this way in the last 25 s: a fight in the station draws the next ones down.</summary>
        public static float Heat(Way w)
        {
            foreach (var (t, at) in Hot)
                if (Time.time - t < 25f)
                    for (int i = 0; i < w.at.Length - 1; i++) if (Mathf.Abs(at.y - w.at[i].y) < Storey && (at - w.at[i]).sqrMagnitude < 144f) return 1f;
            return 0f;
        }

        /// <summary>Points for the choice of who walks the street: the newest fight within 45 m, from the kill feed, on his own floor.</summary>
        public static float Near(Vector3 point, Vector3 me)
        {
            float best = 0f;
            foreach (var (t, at) in Hot)
            {
                float age = Time.time - t;
                if (age > 14f || Mathf.Abs(at.y - point.y) > Storey || (at - me).sqrMagnitude > 2025f) continue;
                float draw = at.sqrMagnitude < MiddleRadius * MiddleRadius ? 0.25f : 1f;
                best = Mathf.Max(best, draw * (1f - age / 14f) * Mathf.Clamp01(1f - (at - point).magnitude / 16f));
            }
            return best * 22f;
        }

        public static int Taken, Held;          // for the checks

        public static void Clear() { Stands.Clear(); Ways.Clear(); Opening = System.Array.Empty<Vector3>(); Hot.Clear(); MiddleRadius = 0f; Taken = Held = 0; }

        public static bool Busy(BotController b) => b != null && b.isActiveAndEnabled && b.Combatant != null && b.Combatant.IsAlive
            && b.Brain is TacticalBotBrain t && t.HasPost;

        /// <summary>May one more of this team leave the street? Counts who is on a job now; free for all counts everybody as one team.</summary>
        public static bool Room(BotController bot, float share, out bool wayFirst)
        {
            int people = 0, holds = 0, walks = 0;
            var all = Combatant.All;
            for (int i = 0; i < all.Count; i++)
            {
                var c = all[i];
                if (c == null || c.Team != bot.Combatant.Team || c.Team == TeamId.Hostile) continue;
                people++;
            }
            wayFirst = false;
            if (people < 3) return false;          // one or two against as many must find each other
            foreach (var s in Stands) if (Busy(s.holder) && s.holder != bot && s.holder.Combatant.Team == bot.Combatant.Team) holds++;
            foreach (var w in Ways) if (Busy(w.walker) && w.walker != bot && w.walker.Combatant.Team == bot.Combatant.Team) walks++;
            float room = people * share;
            wayFirst = walks < room * WayShare && (holds >= room * (1f - WayShare) || Random.value < WayShare);
            int most = Mathf.FloorToInt(room + Random.value);
            if (holds + walks < most) return true;
            if (holds + walks > most || holds == 0 || share <= 0f) return false;
            // one more, when somebody of his stands alone at a pair of windows
            wayFirst = false;
            foreach (var s in Stands)
            {
                if (!Busy(s.holder) || s.holder == bot || s.holder.Combatant.Team != bot.Combatant.Team || bot.Combatant.Team == TeamId.None) continue;
                bool open = false, two = false;
                foreach (var q in Stands) if (q != s && q.group == s.group) { if (Busy(q.holder)) two = true; else open = true; }
                if (open && !two && (s.at - bot.transform.position).sqrMagnitude < 900f) return true;
            }
            return false;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics() => Clear();
    }
}
