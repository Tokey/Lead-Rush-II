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
        public static float Share = 0.67f, WayShare = 0.4f;

        /// <summary>Where a team match opens: in its first seconds who has no job runs to one of these places, not to the far end of the map.</summary>
        public static Vector3[] Opening = System.Array.Empty<Vector3>();
        public const float OpeningSeconds = 9f;

        /// <summary>Another floor begins this far above or below.</summary>
        public const float Storey = 2.6f;
        /// <summary>Who has no job walks the street: what lies above and below it is given out by the desk (the weights of these points were made
        /// for a time when nobody went there otherwise).</summary>
        public static bool ForPatrol(Vector3 p) => !Any || Mathf.Abs(p.y) < Storey;

        public static int Taken, Held;          // for the checks

        public static void Clear() { Stands.Clear(); Ways.Clear(); Opening = System.Array.Empty<Vector3>(); Taken = Held = 0; }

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
            foreach (var s in Stands) if (Busy(s.holder) && s.holder != bot && s.holder.Combatant.Team == bot.Combatant.Team) holds++;
            foreach (var w in Ways) if (Busy(w.walker) && w.walker != bot && w.walker.Combatant.Team == bot.Combatant.Team) walks++;
            float room = people * share;
            wayFirst = walks < room * WayShare && (holds >= room * (1f - WayShare) || Random.value < WayShare);
            return holds + walks < Mathf.FloorToInt(room + Random.value);
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics() => Clear();
    }
}
