using System.Collections.Generic;
using UnityEngine;

namespace LR2.Weapons
{
    /// <summary>
    /// B274: the mark of a reflex sight stands at infinity, on the line of the gun. Until now it was painted on the middle of the
    /// window, so a gun that moved in front of the eye took the mark along, and the window had to be pushed the other way to hide
    /// that. Here the place of the mark in the window is worked out every frame: the spot where a line from the eye along the gun's
    /// sight line goes through the glass. The housing can shake, drift and jump around the mark, the mark shows where the gun
    /// points, and that is where the next round goes (SoldierController.FollowDrawnSight).
    /// The gun the player looks through, or the killcam's copy of it, reports its window every frame.
    /// </summary>
    [DefaultExecutionOrder(10060)] // LateUpdate, behind everything that moves the gun or the eye
    public sealed class LR2CollimatedMark : MonoBehaviour
    {
        /// <summary>The plane of a window and how its texture lies on it, in the space of the mesh.</summary>
        private struct Pane { public bool ok; public Vector3 at, normal, right, up; public Vector2 uv; }
        private struct Request { public Renderer window; public Transform line; public Transform eye; }

        private const int MaxTracked = 4;
        private static readonly int CenterId = Shader.PropertyToID("_CenterUV");
        private static readonly Dictionary<Mesh, Pane> Panes = new Dictionary<Mesh, Pane>();
        private static LR2CollimatedMark s_instance;
        private static MaterialPropertyBlock s_block;

        private readonly List<Request> _requests = new List<Request>(MaxTracked);
        private readonly List<Renderer> _moved = new List<Renderer>(MaxTracked);
        private readonly List<Renderer> _askedNow = new List<Renderer>(MaxTracked);
        private int _frame = -10;

        /// <summary>Degrees between the mark and the middle of the window in the last frame (checks).</summary>
        public static Vector2 Offset { get; private set; }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            s_instance = null;
            Panes.Clear();
            Offset = Vector2.zero;
            MarkWorld = Vector3.zero;
            MarkFrame = -1;
            MarkEye = Vector3.zero;
            MarkLine = Vector3.zero;
        }

        /// <summary>Checks: where the mark was drawn in the world, and in which frame.</summary>
        public static Vector3 MarkWorld;
        public static int MarkFrame = -1;
        /// <summary>Checks (B314): the eye and the gun's sight line the mark of that frame was placed for.</summary>
        public static Vector3 MarkEye, MarkLine;

        /// <summary>True when the mark of this window can be moved: a flat window whose mesh can be read.</summary>
        public static bool Fits(Renderer window) => window != null && PaneOf(window).ok;

        /// <summary>Asks for this frame: the mark of <paramref name="window"/> stands on the line of <paramref name="line"/> as seen from <paramref name="eye"/>.</summary>
        public static bool Track(Renderer window, Transform line, Transform eye)
        {
            if (window == null || line == null || eye == null || !PaneOf(window).ok) return false;
            if (s_instance == null)
            {
                var go = new GameObject("LR2_CollimatedMark") { hideFlags = HideFlags.HideAndDontSave };
                DontDestroyOnLoad(go);
                s_instance = go.AddComponent<LR2CollimatedMark>();
            }
            if (s_instance._frame != Time.frameCount)
            {
                s_instance._requests.Clear();
                s_instance._frame = Time.frameCount;
            }
            for (int i = 0; i < s_instance._requests.Count; i++)
            {
                if (s_instance._requests[i].window == window)
                {
                    s_instance._requests[i] = new Request { window = window, line = line, eye = eye };
                    return true;
                }
            }
            if (s_instance._requests.Count < MaxTracked)
                s_instance._requests.Add(new Request { window = window, line = line, eye = eye });
            return true;
        }

        private static Pane PaneOf(Renderer window)
        {
            var mesh = window.TryGetComponent<MeshFilter>(out var filter) ? filter.sharedMesh : null;
            if (mesh == null) return default;
            if (Panes.TryGetValue(mesh, out var pane)) return pane;
            if (mesh.isReadable && mesh.subMeshCount == 1 && mesh.GetTopology(0) == MeshTopology.Triangles)
            {
                var corners = mesh.vertices;
                var uvs = mesh.uv;
                var tris = mesh.triangles;
                if (uvs.Length == corners.Length && tris.Length >= 3)
                {
                    // the largest triangle of the window
                    int best = 0;
                    float size = 0f;
                    for (int i = 0; i + 2 < tris.Length; i += 3)
                    {
                        float s = Vector3.Cross(corners[tris[i + 1]] - corners[tris[i]], corners[tris[i + 2]] - corners[tris[i]]).sqrMagnitude;
                        if (s > size) { size = s; best = i; }
                    }
                    Vector3 p = corners[tris[best]], e1 = corners[tris[best + 1]] - p, e2 = corners[tris[best + 2]] - p;
                    Vector2 t = uvs[tris[best]], t1 = uvs[tris[best + 1]] - t, t2 = uvs[tris[best + 2]] - t;
                    Vector3 n = Vector3.Cross(e1, e2);
                    if (size > 0f && Mathf.Abs(t1.x * t2.y - t1.y * t2.x) > 1e-9f)
                    {
                        Vector3 g1 = Vector3.Cross(e2, n) / size, g2 = Vector3.Cross(n, e1) / size;   // 1 along one side, 0 along the other
                        pane = new Pane { ok = true, at = p, normal = n, uv = t, right = g1 * t1.x + g2 * t2.x, up = g1 * t1.y + g2 * t2.y };
                    }
                }
            }
            Panes[mesh] = pane;
            return pane;
        }

        private void LateUpdate()
        {
            bool anyAsked = Time.frameCount == _frame && _requests.Count > 0;
            _askedNow.Clear();
            if (anyAsked)
            {
                for (int i = 0; i < _requests.Count; i++)
                {
                    var req = _requests[i];
                    if (req.window != null && req.line != null && req.eye != null)
                        _askedNow.Add(req.window);
                }
            }
            for (int i = _moved.Count - 1; i >= 0; i--)
            {
                var r = _moved[i];
                if (r == null) { _moved.RemoveAt(i); continue; }
                if (!_askedNow.Contains(r))
                {
                    Put(r, Own(r));
                    _moved.RemoveAt(i);
                }
            }
            if (_askedNow.Count == 0) { Offset = Vector2.zero; return; }

            bool recordedFirst = false;
            for (int i = 0; i < _requests.Count; i++)
            {
                var req = _requests[i];
                if (req.window == null || req.line == null || req.eye == null) continue;
                var pane = PaneOf(req.window);
                if (!pane.ok) continue;
                Matrix4x4 toWindow = req.window.transform.worldToLocalMatrix;
                Vector3 from = toWindow.MultiplyPoint3x4(req.eye.position), along = toWindow.MultiplyVector(req.line.forward);
                float down = Vector3.Dot(along, pane.normal);
                if (Mathf.Abs(down) < 1e-12f) continue;
                float way = Vector3.Dot(pane.at - from, pane.normal) / down;
                if (way <= 0f) continue;                                  // the eye is in front of the window
                Vector3 spot = from + along * way, on = spot - pane.at;
                Vector2 uv = pane.uv + new Vector2(Vector3.Dot(on, pane.right), Vector3.Dot(on, pane.up));
                if (!float.IsFinite(uv.x) || !float.IsFinite(uv.y)) continue;
                Put(req.window, uv);
                if (!_moved.Contains(req.window)) _moved.Add(req.window);
                if (!recordedFirst)
                {
                    recordedFirst = true;
                    MarkWorld = req.window.transform.TransformPoint(spot);
                    MarkFrame = Time.frameCount;
                    MarkEye = req.eye.position;
                    MarkLine = req.line.forward;
                    Vector3 middle = req.window.bounds.center - req.eye.position, mark = MarkWorld - req.eye.position;
                    Vector3 a = req.eye.InverseTransformDirection(middle.normalized), b = req.eye.InverseTransformDirection(mark.normalized);
                    Offset = new Vector2(b.x - a.x, b.y - a.y) * Mathf.Rad2Deg;
                }
            }
            if (!recordedFirst) Offset = Vector2.zero;
        }

        private static Vector2 Own(Renderer window)
        {
            var material = window.sharedMaterial;
            return material != null && material.HasProperty(CenterId) ? (Vector2)material.GetVector(CenterId) : new Vector2(0.5f, 0.5f);
        }

        private static void Put(Renderer window, Vector2 uv)
        {
            s_block ??= new MaterialPropertyBlock();
            window.GetPropertyBlock(s_block);
            s_block.SetVector(CenterId, uv);
            window.SetPropertyBlock(s_block);
        }
    }
}
