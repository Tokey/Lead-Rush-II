using System.Collections.Generic;
using LR2.Combat;
using LR2.Core;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace LR2.World
{
    /// <summary>
    /// B329 stage 3 (12-23): pieces that hold each other. The wall over a door or a window is a box of its own with nothing under it; until
    /// now it stood in the air as built, also when the walls beside it were shot away. Now the walls at its two ends carry it. An end
    /// counts as long as about a third of the wall that touches it is there. With one end gone it breaks off like any piece of wall that
    /// hangs too far out (<see cref="SpanLimit"/>), with both gone it comes down whatever its size; the fall itself is the one of
    /// WallBreach.Collapse. Decided where the walls are decided: alone here, in a network match on the server.
    /// </summary>
    public sealed partial class CellWall
    {
        private const int EndPoints = 8;             // places looked at along the height of each end
        private const float EndShare = 0.35f, IntoNext = 0.08f;

        private sealed class Lintel
        {
            public BoxCollider box;
            /// <summary>What touches the two ends: a building wall, or null for something that never breaks.</summary>
            public readonly List<(BoxCollider wall, Vector3 at)>[] ends = { new List<(BoxCollider, Vector3)>(EndPoints), new List<(BoxCollider, Vector3)>(EndPoints) };
            public readonly bool[] holds = new bool[2];
        }

        private static readonly List<Lintel> s_lintels = new List<Lintel>();
        private static readonly Collider[] s_touch = new Collider[16];
        /// <summary>Cells gone from any wall so far: only then can a lintel have lost an end.</summary>
        private static int s_goneAnywhere, s_goneSeen;
        private static float s_nextLintels;
        /// <summary>Which ends still carry this wall; null: it rests on its foot, as every wall that is no lintel.</summary>
        private bool[] _ends;

        /// <summary>Finds the lintels of a map while all its walls are whole.</summary>
        internal static void FindLintels(Scene scene)
        {
            s_lintels.Clear();
            s_goneSeen = s_goneAnywhere;
            if (!CollapseOn || LR2RunFlags.HasFlag("-lr2NoLintels")) return;
            var clock = System.Diagnostics.Stopwatch.StartNew();
            Physics.SyncTransforms();
            foreach (var root in scene.GetRootGameObjects())
                foreach (var box in root.GetComponentsInChildren<BoxCollider>())
                {
                    if (!BuildingWall(box, out bool lenZ) || Rests(box, lenZ)) continue;
                    var l = new Lintel { box = box };
                    for (int e = 0; e < 2; e++) { Touching(l, e, lenZ); l.holds[e] = l.ends[e].Count >= 2; }
                    if (l.holds[0] || l.holds[1]) s_lintels.Add(l);
                }
            Debug.Log(System.FormattableString.Invariant($"[LR2] B329 lintels of {scene.name}: {s_lintels.Count}, {clock.Elapsed.TotalMilliseconds:0.0} ms"));
        }

        private static bool BuildingWall(BoxCollider box, out bool lenZ)
        {
            lenZ = false;
            return box != null && box.enabled && !box.isTrigger && box.attachedRigidbody == null && IsWallShape(box.transform, box, out lenZ) && !IsOuterWall(box.transform)
                   && box.TryGetComponent(out MeshRenderer drawn) && drawn.enabled && SurfaceDetector.Detect(box) != SurfaceType.Glass;
        }

        /// <summary>Something other than glass is under its foot.</summary>
        private static bool Rests(BoxCollider box, bool lenZ)
        {
            var t = box.transform;
            Vector3 s = t.lossyScale;
            float thick = lenZ ? s.x : s.z;
            var half = lenZ ? new Vector3(thick * 0.35f, 0.15f, 0.03f) : new Vector3(0.03f, 0.15f, thick * 0.35f);
            for (int k = 0; k < 5; k++)
            {
                float a = -0.4f + 0.2f * k;
                Vector3 foot = t.TransformPoint(lenZ ? new Vector3(0f, -0.5f, a) : new Vector3(a, -0.5f, 0f));
                int n = Physics.OverlapBoxNonAlloc(foot + Vector3.down * 0.1f, half, s_touch, t.rotation, LR2Layers.EnvironmentMask | (1 << LR2Layers.Water), QueryTriggerInteraction.Ignore);
                for (int i = 0; i < n; i++) if (s_touch[i] != box && SurfaceDetector.Detect(s_touch[i]) != SurfaceType.Glass) return true;
            }
            return false;
        }

        private static void Touching(Lintel l, int end, bool lenZ)
        {
            var t = l.box.transform;
            Vector3 s = t.lossyScale;
            float a = (end == 0 ? -1f : 1f) * (0.5f + IntoNext / (lenZ ? s.z : s.x));
            for (int k = 0; k < EndPoints; k++)
            {
                float y = (k + 0.5f) / EndPoints - 0.5f;
                Vector3 at = t.TransformPoint(lenZ ? new Vector3(0f, y, a) : new Vector3(a, y, 0f));
                int n = Physics.OverlapSphereNonAlloc(at, 0.015f, s_touch, LR2Layers.EnvironmentMask, QueryTriggerInteraction.Ignore);
                BoxCollider wall = null;
                bool any = false, always = false;
                for (int i = 0; i < n; i++)
                {
                    var c = s_touch[i];
                    if (c == l.box || SurfaceDetector.Detect(c) == SurfaceType.Glass) continue;
                    any = true;
                    if (c is BoxCollider b && BuildingWall(b, out _)) wall = b; else always = true;
                }
                if (any) l.ends[end].Add((always ? null : wall, at));
            }
        }

        /// <summary>Every fifth of a second, and only when some wall lost cells: does each lintel still have its ends.</summary>
        private static void LookAtLintels()
        {
            if (Time.time < s_nextLintels && s_nextLintels - Time.time < 1f) return;
            s_nextLintels = Time.time + 0.2f;
            if (s_goneSeen == s_goneAnywhere || s_lintels.Count == 0 || !CollapseOn) return;
            s_goneSeen = s_goneAnywhere;
            for (int i = s_lintels.Count - 1; i >= 0; i--)
            {
                var l = s_lintels[i];
                if (l.box == null) { s_lintels.RemoveAt(i); continue; }
                CellWall from = null;
                bool lost = false;
                for (int e = 0; e < 2; e++)
                {
                    if (!l.holds[e] || Holds(l.ends[e], out var gave)) continue;
                    l.holds[e] = false;
                    lost = true;
                    from = gave;
                }
                if (!lost) continue;
                bool last = !l.holds[0] && !l.holds[1];
                if (last) s_lintels.RemoveAt(i);
                long clock = LR2HitchLog.Begin;
                if (NetWorld.On && !NetWorld.Names(l.box)) continue;
                bool made = !l.box.TryGetComponent(out CellWall wall);
                if (made) wall = Make(l.box, l.box.gameObject.scene);
                if (wall == null || wall._footHeld == null) continue;
                wall.LoseEnd(l.holds, from);
                if (made) wall.RebuildAll();
                LR2HitchLog.Took("lintel lost an end", clock);
                Debug.Log($"[LR2] B329 {wall.name} of {(l.box.transform.parent != null ? l.box.transform.parent.name : "")} lost {(last ? "its last end" : "an end")}");
                s_goneSeen = -1;
                break;      // one in a look: the others come a fifth of a second later
            }
        }

        /// <summary>For the picture run: this wall has lost an end.</summary>
        internal static bool LintelLoose(Transform t) => t.TryGetComponent(out CellWall wall) && wall._ends != null;

        /// <summary>For the picture run: the middle of each lintel, its direction, and where to hit the wall at its first end.</summary>
        internal static List<(Transform lintel, Vector3 along, List<Vector3> end)> LintelPlaces()
        {
            var list = new List<(Transform, Vector3, List<Vector3>)>();
            foreach (var l in s_lintels)
            {
                if (l.box == null || !l.holds[0] || l.ends[0].Exists(x => x.wall == null)) continue;
                Vector3 s = l.box.transform.lossyScale;
                list.Add((l.box.transform, s.z > s.x ? l.box.transform.forward : l.box.transform.right, l.ends[0].ConvertAll(x => x.at)));
            }
            return list;
        }

        private static bool Holds(List<(BoxCollider wall, Vector3 at)> end, out CellWall gave)
        {
            gave = null;
            int was = 0, there = 0;
            foreach (var (box, at) in end)
            {
                if (box == null || !box.TryGetComponent(out CellWall wall)) { was++; there++; continue; }
                int is_ = wall.SolidAt(at);
                if (is_ < 0) continue;
                was++;
                if (is_ > 0) there++; else gave = wall;
            }
            return was == 0 || there >= Mathf.Max(1f, was * EndShare);
        }

        /// <summary>1: wall, 0: shot away, -1: over the broken top, where there never was any.</summary>
        private int SolidAt(Vector3 at)
        {
            Vector2 p = PlanePoint(transform, _lenZ, at);
            int i = Mathf.Clamp((int)(p.x / _cu), 0, _nu - 1), j = Mathf.Clamp((int)(p.y / _cv), 0, _nv - 1);
            if (S(i, j)) return 1;
            return _topAt != null && p.y > Mathf.Min(_topAt[i], _topAt[i + 1]) - _cv ? -1 : 0;
        }

        private void LoseEnd(bool[] left, CellWall from)
        {
            _ends = new[] { left[0], left[1] };
            for (int i = 0; i < _nu; i++) _footHeld[i] = false;
            _supportDue = true;
            _nextSupport = Time.time + 0.1f;
            if (from == null) return;
            _supportBy = from._supportBy;
            _lastBy = from._lastBy;
            _lastShotNormal = from._lastShotNormal;
        }
    }
}
