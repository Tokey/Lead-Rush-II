using System.Collections.Generic;
using LR2.Core;
using UnityEngine;
using UnityEngine.AI;

namespace LR2.World
{
    /// <summary>
    /// B329, bots and holes: where a hole in a building's wall is low, wide and high enough for a standing soldier, the bots' map
    /// gets a link through it, so they walk through a wall that is gone in place of round the house. The map itself is not made
    /// anew. A second after the last cell went the wall looks at its columns once; a gap gets a link when there is floor on both
    /// sides, a soldier's body fits all the way and the two sides are not joined already (a door). On in live play, in automated
    /// runs only with <c>-lr2WallPaths</c>, off with <c>-lr2NoWallPaths</c>.
    /// </summary>
    public sealed partial class CellWall
    {
        // the soldier: 0.38 m radius, 1.8 m high, steps up 0.42 m (LR2ContentBuilder)
        private const float BodyRadius = 0.38f, BodyHeight = 1.8f, SillMax = 0.35f, GapMin = 0.9f;
        private const int MaxPaths = 4;
        private const float PathsWait = 1f;

        // In a network match the server works them out for its bots, and a client for a bot that plays on that PC.
        public static bool PathsOn => (CollapseOn || NetWorld.Shows) && !LR2RunFlags.HasFlag("-lr2NoWallPaths")
                                      && (!LR2RunFlags.IsAutomatedRun || LR2RunFlags.ServesPeople || LR2RunFlags.HasFlag("-lr2WallPaths"));
        /// <summary>Links made in this map, for the log and the checks.</summary>
        public static int PathsMade { get; private set; }

        private struct WayThrough { public NavMeshLinkInstance link; public float u0, u1; }
        private List<WayThrough> _ways;
        private int _pathsSeen;
        private float _pathsAt;
        private bool _pathsDue;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetPaths() => NewMap();
        internal static void NewMap() { PathsMade = 0; PathsUsed = 0; }

        /// <summary>A bot has walked through one of the links.</summary>
        public static int PathsUsed { get; private set; }
        internal static void WalkedThrough(Object owner, string who)
        {
            if (!(owner is CellWall wall)) return;
            PathsUsed++;
            if (PathsUsed <= 20) Debug.Log($"[LR2] B329 {who} walked through the hole in {wall.name} ({PathsUsed} so far)");
        }

        /// <summary>Every frame; does nothing until cells went and the wall has come to rest.</summary>
        private void PathsLate()
        {
            if (_emptied != _pathsSeen)
            {
                if (_emptied < _pathsSeen) DropWays();      // made whole again (a replay that goes back)
                _pathsSeen = _emptied;
                _pathsAt = Time.time + PathsWait;
                _pathsDue = Building;
            }
            // a fall can end during a killcam: its way is looked for afterwards
            if (!_pathsDue || Time.time < _pathsAt || _anyDirty || BricksBusy || HasPendingFall || KillcamDirector.IsPlaying) return;
            _pathsDue = false;
            if (!PathsOn) return;
            long from = LR2HitchLog.Begin;
            FindWays();
            LR2HitchLog.Took("ways through a wall", from);
        }

        private void FindWays()
        {
            // a column can only be part of a way when a man's height of it is open somewhere above the lowest cells
            int need = Mathf.CeilToInt((BodyHeight - 0.05f) / _cv);
            int first = -1;
            for (int i = 0; i <= _nu; i++)
            {
                bool open = i < _nu && OpenFrom(i, need) >= 0;
                if (open && first < 0) first = i;
                if (open || first < 0) continue;
                if ((i - first) * _cu >= GapMin) TryWay(first, i - 1);
                first = -1;
            }
        }

        /// <summary>The lowest row from which <paramref name="need"/> rows of the column are open, -1 when there is none. The space
        /// over the wall's top counts as open: a wall that is down to its foot is a way.</summary>
        private int OpenFrom(int i, int need)
        {
            int from = 0;
            for (int j = 0; j < _nv; j++)
            {
                if (S(i, j)) from = j + 1;
                else if (j - from + 1 >= need) return from;
            }
            return from < _nv ? from : -1;
        }

        private void TryWay(int i0, int i1)
        {
            if (!Floors((i0 + i1 + 1) * 0.5f * _cu, out Vector3 a, out Vector3 b)) return;
            // now with the height of the floor known: the widest stretch without a sill a soldier cannot step over
            float floor = Mathf.Max(a.y, b.y) - (transform.position.y - _height * 0.5f);
            int low = Mathf.Max(0, Mathf.CeilToInt((floor + SillMax) / _cv)), high = Mathf.Min(_nv, Mathf.CeilToInt((floor + BodyHeight + 0.05f) / _cv));
            if (low >= _nv) return;     // the wall ends below a knee: it never stood in the way
            int best0 = -1, best1 = -2, start = -1;
            for (int i = i0; i <= i1 + 1; i++)
            {
                bool open = i <= i1;
                for (int j = low; open && j < high; j++) if (S(i, j)) open = false;
                if (open && start < 0) start = i;
                if (open || start < 0) continue;
                if (i - 1 - start > best1 - best0) { best0 = start; best1 = i - 1; }
                start = -1;
            }
            float width = (best1 - best0 + 1) * _cu;
            if (best0 < 0 || width < GapMin) return;
            float u0 = best0 * _cu, u1 = u0 + width;

            // the same gap has a link already, and has not grown much
            _ways ??= new List<WayThrough>(2);
            int same = _ways.FindIndex(w => w.u0 < u1 && w.u1 > u0);
            if (same >= 0 && _ways[same].u1 - _ways[same].u0 > width - 0.3f) return;
            if (same < 0 && _ways.Count >= MaxPaths) return;

            if (!Floors((u0 + u1) * 0.5f, out a, out b)) return;
            // a door or a corner close by joins the two sides already
            if (same < 0 && !NavMesh.Raycast(a, b, out _, NavMesh.AllAreas)) return;
            if (!BodyFits(a, b)) return;

            if (same >= 0) { NavMesh.RemoveLink(_ways[same].link); _ways.RemoveAt(same); }
            var link = NavMesh.AddLink(new NavMeshLinkData
            {
                startPosition = a, endPosition = b, width = Mathf.Max(0f, width - BodyRadius * 2f - 0.1f),
                costModifier = -1f, bidirectional = true, area = 0, agentTypeID = NavMesh.GetSettingsByIndex(0).agentTypeID,
            });
            if (!NavMesh.IsLinkValid(link)) return;
            NavMesh.SetLinkOwner(link, this);
            _ways.Add(new WayThrough { link = link, u0 = u0, u1 = u1 });
            PathsMade++;
            Debug.Log(System.FormattableString.Invariant($"[LR2] B329 way through {name}: {width:0.00} m wide at {(a + b) * 0.5f}, bots may use it ({PathsMade} in this map)"));
        }

        /// <summary>The floor the bots know in front of and behind the wall at this place of its length.</summary>
        private bool Floors(float u, out Vector3 a, out Vector3 b)
        {
            b = default;
            return Floor(u, 1f, out a) && Floor(u, -1f, out b) && Mathf.Abs(a.y - b.y) <= 0.4f;
        }

        private bool Floor(float u, float side, out Vector3 at)
        {
            at = default;
            // the bots' floor ends a body's radius before the wall; searched near the wall's foot, not on the storey above
            Vector3 from = PlaneToWorld(u, 0.1f, side * (_thick * 0.5f + BodyRadius + 0.15f));
            if (!NavMesh.SamplePosition(from, out var hit, 0.9f, NavMesh.AllAreas)) return false;
            Vector3 off = hit.position - from;
            if (Mathf.Abs(Vector3.Dot(off, WorldAxisL)) > 0.35f) return false;
            if (Vector3.Dot(hit.position - PlaneToWorld(u, 0f, 0f), WorldAxisT) * side < _thick * 0.5f) return false;
            at = hit.position;
            return true;
        }

        private static bool BodyFits(Vector3 a, Vector3 b)
        {
            int mask = LR2Layers.GroundMask | (1 << LR2Layers.PlayerClip);
            int steps = Mathf.Max(3, Mathf.CeilToInt((b - a).magnitude / 0.2f));
            // the lowest part is left out: a sill of that height is stepped over
            float r = BodyRadius * 0.95f;
            for (int k = 0; k <= steps; k++)
            {
                Vector3 p = Vector3.Lerp(a, b, k / (float)steps);
                if (Physics.CheckCapsule(p + Vector3.up * (SillMax + 0.07f + r), p + Vector3.up * (BodyHeight - r), r, mask, QueryTriggerInteraction.Ignore)) return false;
            }
            return true;
        }

        private void DropWays()
        {
            if (_ways == null) return;
            foreach (var w in _ways) NavMesh.RemoveLink(w.link);
            _ways.Clear();
        }
    }
}
