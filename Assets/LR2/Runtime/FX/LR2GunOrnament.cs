using UnityEngine;

namespace LR2.FX
{
    /// <summary>
    /// B242: a small charm on a short chain that hangs from the side of the gun and swings with it (user 12-15: "physically moving
    /// ornaments ... so that it feels more alive"). A chain of six verlet points: point 0 is pinned to the gun, points 1 to 5
    /// hang under gravity, each segment keeps its length, and every point stays outside the side of the gun, so the chain does not
    /// sink into the receiver. Drawn with seven small meshes made by the editor builder (a ring, five oval links, a tag).
    /// Where it hangs (B268, user 12-16: "the ornaments are not seen when playing"): the pin sat 13 % of the gun's front half behind
    /// the ejection port and below the bore. From the hip only the top two links reached into the picture, and nothing of it did
    /// while aiming. It now hangs ahead of the ejection port from the upper left edge of the gun. That edge, and the side the chain
    /// lies against, are read from the gun's own meshes when it is drawn (<see cref="Outline"/>).
    /// The chain is simulated relative to its pin. The gun's motion acts on it only as a small sideways pull, a share of the
    /// pin's acceleration, smoothed and limited. The first version simulated the points in the world, so the pin dragged the
    /// chain behind it: starting to walk swung the charm 130 to 175 degrees, held fire 22 degrees (offline copy of the code).
    /// User 12-15: "the ornament is going off crazy ... make it wobble 10x less". Now: walking 0.2, start and stop 13, a fast
    /// 120 degree turn 14, held fire 2.8 degrees.
    /// Not a MonoBehaviour: <see cref="LR2GunFx"/> owns it and calls <see cref="Tick"/> from LateUpdate, after the gun's pose is final.
    /// No per-frame allocation: all arrays are made once in <see cref="Create"/>.
    /// </summary>
    public sealed class LR2GunOrnament
    {
        private const int PointCount = 6;
        private const int LinkCount = PointCount - 1;
        private const int SubSteps = 2;
        private const int ConstraintIterations = 4;

        private const float AccelerationSmoothing = 0.05f; // seconds

        private readonly Transform _frame;       // the gun's root (not the muzzle point: a fitted suppressor moves that one)
        private readonly Quaternion _boreLocal;  // turn from the frame to the bore: +z along the bore, +x to the gun's right, +y up
        private readonly Vector3 _anchorLocal;   // pin point, in the frame's space
        private readonly float[] _side;          // how far the gun reaches to the left (metres from the bore line, negative), per height
        private readonly float _pinHeight;       // metres of the pin above the bore line
        private readonly float _pinSide;         // metres of the pin to the right of the bore line
        private readonly float _linkPitch;       // metres between points
        private readonly float _tagLength;       // metres from the last point to the bottom of the tag
        private readonly float _gravity;
        private readonly float _dampingPerSecond;
        private readonly float _swingShare;      // share of the pin's acceleration that pulls on the chain
        private readonly float _swingLimit;      // and its upper limit, m/s2

        private readonly Vector3[] _p = new Vector3[PointCount];     // relative to the pin, world axes
        private readonly Vector3[] _prev = new Vector3[PointCount];
        private readonly Transform[] _links = new Transform[LinkCount];
        private readonly Transform _ring;
        private readonly Transform _tag;
        private readonly GameObject _root;
        private Vector3 _anchor;
        private Vector3 _velocity;
        private Vector3 _acceleration;
        private bool _started;
        private bool _hasVelocity;

        /// <summary>Angle of the chain from hanging straight down, degrees, in this frame and at most since <see cref="ResetMeasure"/>.</summary>
        public float SwingDegrees { get; private set; }
        public float MaxSwingDegrees { get; private set; }
        public void ResetMeasure() => MaxSwingDegrees = 0f;

        /// <summary>World position of the pin and of the lower edge of the tag (checks).</summary>
        public Vector3 Pin => _anchor;
        public Vector3 TagEnd => _anchor + _p[PointCount - 1] + (_p[PointCount - 1] - _p[PointCount - 2]).normalized * _tagLength;

        private LR2GunOrnament(GameObject root, Transform frame, Quaternion boreLocal, Vector3 anchorLocal, float[] side, float pinHeight, float pinSide,
            float pitch, float tagLength, float gravity, float damping, float swingShare, float swingLimit, Transform ring, Transform[] links, Transform tag)
        {
            _root = root;
            _frame = frame;
            _boreLocal = boreLocal;
            _swingShare = swingShare;
            _swingLimit = swingLimit;
            _anchorLocal = anchorLocal;
            _side = side;
            _pinHeight = pinHeight;
            _pinSide = pinSide;
            _linkPitch = pitch;
            _tagLength = tagLength;
            _gravity = gravity;
            _dampingPerSecond = damping;
            _ring = ring;
            _tag = tag;
            for (int i = 0; i < LinkCount; i++) _links[i] = links[i];
        }

        public bool Valid => _root != null && _frame != null;

        /// <summary>
        /// Builds the pieces and returns the ornament, or null when the library has no ornament assets (builder not run).
        /// <paramref name="frame"/> is the gun's root, <paramref name="bareMuzzle"/> and <paramref name="bore"/> the place and the
        /// direction of the muzzle without a suppressor (world). The pin sits on the gun's left, away from the ejection port (which
        /// throws brass to the right) and below the sight line, <paramref name="ahead"/> metres ahead of the port on a rifle.
        /// </summary>
        public static LR2GunOrnament Create(LR2FxLibrary lib, Transform frame, Vector3 bareMuzzle, Quaternion bore, Transform ejectionPort,
            Renderer layerSource, float ahead, float highest, float gravity, float damping, float swingShare, float swingLimit, float scale)
        {
            if (lib == null || frame == null || lib.ornamentLinkMesh == null || lib.ornamentTagMesh == null ||
                lib.ornamentChainMat == null || lib.ornamentTagMat == null) return null;

            // gun length from the ejection port (the builder puts it about 0.1 of the half length behind the middle)
            float halfLength = ejectionPort != null ? Vector3.Distance(bareMuzzle, ejectionPort.position) / 1.1f : 0.25f;
            halfLength = Mathf.Clamp(halfLength, 0.06f, 0.5f);
            float sizeT = Mathf.Clamp01(halfLength / 0.35f);                 // 0 = pistol, 1 = rifle
            float along = -halfLength * 1.1f + ahead * sizeT;
            float[] outline = Outline(frame, bareMuzzle, bore, along, 0.013f * scale);
            // the highest edge of the gun's left side that is not above the limit and at least 8 mm away from the middle
            float height = -0.012f, side = -Mathf.Lerp(0.017f, 0.030f, sizeT);
            for (int i = outline.Length - 1; i >= 0; i--)
            {
                float y = LowestSide + (i + 0.5f) * SideStep;
                if (y > highest || outline[i] > -0.008f || outline[i] == NoSide) continue;
                height = y;
                side = outline[i];
                break;
            }
            float clear = 0.0016f * scale;
            Vector3 anchorLocal = frame.InverseTransformPoint(bareMuzzle + bore * new Vector3(side - clear, height, along));
            Quaternion boreLocal = Quaternion.Inverse(frame.rotation) * bore;

            var root = new GameObject("LR2 Gun Ornament");
            if (layerSource != null) root.layer = layerSource.gameObject.layer;
            var ring = MakePiece(root.transform, "Ring", lib.ornamentLinkMesh, lib.ornamentChainMat, layerSource, scale * 0.75f);
            var links = new Transform[LinkCount];
            for (int i = 0; i < LinkCount; i++)
                links[i] = MakePiece(root.transform, "Link" + i, lib.ornamentLinkMesh, lib.ornamentChainMat, layerSource, scale);
            var tag = MakePiece(root.transform, "Tag", lib.ornamentTagMesh, lib.ornamentTagMat, layerSource, scale);
            for (int i = 0; i < outline.Length; i++) if (outline[i] != NoSide) outline[i] -= clear;
            return new LR2GunOrnament(root, frame, boreLocal, anchorLocal, outline, height, side - clear, 0.0102f * scale, 0.034f * scale,
                gravity, damping, swingShare, swingLimit, ring, links, tag);
        }

        private const float LowestSide = -0.18f, SideStep = 0.004f, NoSide = 1f;
        private const int SideCount = 65;

        /// <summary>
        /// The left side of the gun around one place along the bore: for every 4 mm of height, from 18 cm below the bore line to 8 cm
        /// above it, how far the gun's meshes reach to the left. Read from the gun's own triangles, about 20,000, once per gun.
        /// </summary>
        private static float[] Outline(Transform frame, Vector3 bareMuzzle, Quaternion bore, float along, float halfWidth)
        {
            var side = new float[SideCount];
            for (int i = 0; i < side.Length; i++) side[i] = NoSide;
            var toBore = Matrix4x4.TRS(bareMuzzle, bore, Vector3.one).inverse;
            var points = new System.Collections.Generic.List<Vector3>();
            var tris = new System.Collections.Generic.List<int>();
            var poly = new Vector3[8];
            var cut = new Vector3[8];
            Mesh baked = null;
            foreach (var r in frame.GetComponentsInChildren<Renderer>(false))
            {
                if (!r.enabled || r.sharedMaterial == null || r.sharedMaterial.renderQueue >= 2900 || r.name == GunBloodFX.RunoffName) continue;
                Mesh mesh;
                Matrix4x4 m;
                if (r is SkinnedMeshRenderer skin)
                {
                    if (baked == null) baked = new Mesh { hideFlags = HideFlags.HideAndDontSave };
                    skin.BakeMesh(baked, true);
                    mesh = baked;
                    m = toBore * skin.transform.localToWorldMatrix;
                }
                else if (r is MeshRenderer && r.TryGetComponent(out MeshFilter filter) && filter.sharedMesh != null && filter.sharedMesh.isReadable)
                {
                    mesh = filter.sharedMesh;
                    m = toBore * r.transform.localToWorldMatrix;
                }
                else continue;
                mesh.GetVertices(points);
                for (int i = 0; i < points.Count; i++) points[i] = m.MultiplyPoint3x4(points[i]);
                for (int s = 0; s < mesh.subMeshCount; s++)
                {
                    if (mesh.GetTopology(s) != MeshTopology.Triangles) continue;
                    mesh.GetTriangles(tris, s);
                    for (int t = 0; t < tris.Count; t += 3)
                    {
                        poly[0] = points[tris[t]]; poly[1] = points[tris[t + 1]]; poly[2] = points[tris[t + 2]];
                        if (Mathf.Min(poly[0].x, Mathf.Min(poly[1].x, poly[2].x)) > 0f) continue;
                        int n = Cut(poly, 3, cut, along - halfWidth, 1f);
                        n = Cut(cut, n, poly, along + halfWidth, -1f);
                        for (int i = 0; i < n; i++)
                        {
                            Vector3 a = poly[i], b = poly[(i + 1) % n];
                            int steps = Mathf.Clamp(Mathf.CeilToInt(Mathf.Abs(b.y - a.y) / (SideStep * 0.5f)), 1, 200);
                            for (int k = 0; k <= steps; k++)
                            {
                                Vector3 p = Vector3.Lerp(a, b, k / (float)steps);
                                int at = Mathf.FloorToInt((p.y - LowestSide) / SideStep);
                                if (at >= 0 && at < side.Length && p.x < side[at]) side[at] = p.x;
                            }
                        }
                    }
                }
            }
            if (baked != null) Object.Destroy(baked);
            return side;
        }

        /// <summary>Keeps the part of a polygon with z beyond <paramref name="at"/> (sign 1) or before it (sign -1).</summary>
        private static int Cut(Vector3[] from, int count, Vector3[] into, float at, float sign)
        {
            int n = 0;
            for (int i = 0; i < count; i++)
            {
                Vector3 a = from[i], b = from[(i + 1) % count];
                float da = (a.z - at) * sign, db = (b.z - at) * sign;
                if (da >= 0f && n < into.Length) into[n++] = a;
                if (da * db < 0f && n < into.Length) into[n++] = Vector3.Lerp(a, b, da / (da - db));
            }
            return n;
        }

        private static Transform MakePiece(Transform parent, string name, Mesh mesh, Material mat, Renderer layerSource, float scale)
        {
            var go = new GameObject(name);
            go.layer = parent.gameObject.layer;
            go.transform.SetParent(parent, false);
            go.transform.localScale = Vector3.one * scale;
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var r = go.AddComponent<MeshRenderer>();
            r.sharedMaterial = mat;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            r.receiveShadows = false;
            if (layerSource != null) r.renderingLayerMask = layerSource.renderingLayerMask;
            return go.transform;
        }

        public void SetActive(bool on)
        {
            if (_root != null && _root.activeSelf != on) _root.SetActive(on);
            if (on) _started = false; // hang straight down again when it comes back (gun drawn, killcam copy, etc.)
        }

        public void Destroy()
        {
            if (_root != null) Object.Destroy(_root);
        }

        /// <summary>Resets the chain to hang from the anchor (also done after a jump of more than 0.6 m in one frame).</summary>
        public void Reset()
        {
            _started = false;
        }

        public void Tick(float dt)
        {
            if (!Valid) return;
            Vector3 anchor = _frame.TransformPoint(_anchorLocal);
            if (!_started || (anchor - _anchor).sqrMagnitude > 0.36f)
            {
                for (int i = 0; i < PointCount; i++)
                {
                    _p[i] = Vector3.down * (_linkPitch * i);
                    _prev[i] = _p[i];
                }
                _anchor = anchor;
                _acceleration = Vector3.zero;
                _hasVelocity = false;
                _started = true;
            }

            if (dt > 1e-5f)
            {
                // what the pin does, as a pull on the chain: a share of its acceleration, smoothed and limited
                Vector3 velocity = (anchor - _anchor) / dt;
                if (!_hasVelocity) { _velocity = velocity; _hasVelocity = true; }
                Vector3 raw = (velocity - _velocity) / dt;
                _velocity = velocity;
                _acceleration += (raw - _acceleration) * (1f - Mathf.Exp(-dt / AccelerationSmoothing));
                Vector3 pull = Vector3.down * (_gravity * LR2.Core.LR2World.GravityScale) - Vector3.ClampMagnitude(_acceleration * _swingShare, _swingLimit);

                float h = Mathf.Min(dt, 1f / 30f) / SubSteps;
                float damp = Mathf.Pow(_dampingPerSecond, h);
                Vector3 step = pull * (h * h);
                Quaternion bore = _frame.rotation * _boreLocal, toBore = Quaternion.Inverse(bore);
                for (int s = 0; s < SubSteps; s++)
                {
                    for (int i = 1; i < PointCount; i++)
                    {
                        Vector3 v = (_p[i] - _prev[i]) * damp;
                        _prev[i] = _p[i];
                        _p[i] += v + step;
                    }
                    for (int it = 0; it < ConstraintIterations; it++)
                    {
                        for (int i = 0; i < PointCount - 1; i++)
                        {
                            Vector3 d = _p[i + 1] - _p[i];
                            float len = d.magnitude;
                            if (len < 1e-6f) continue;
                            Vector3 corr = d * ((len - _linkPitch) / len);
                            if (i == 0) _p[1] -= corr;
                            else { _p[i] += corr * 0.5f; _p[i + 1] -= corr * 0.5f; }
                        }
                        for (int i = 1; i < PointCount; i++) PushOut(ref _p[i], bore, toBore);
                        // the tag hangs below the last point: if its lower edge is inside the body, lift the point by the same push
                        Vector3 down = _p[PointCount - 1] - _p[PointCount - 2];
                        if (down.sqrMagnitude > 1e-8f)
                        {
                            Vector3 bottom = _p[PointCount - 1] + down.normalized * _tagLength;
                            Vector3 pushed = bottom;
                            PushOut(ref pushed, bore, toBore);
                            _p[PointCount - 1] += pushed - bottom;
                        }
                    }
                }
                SwingDegrees = Vector3.Angle(Vector3.down, _p[PointCount - 1]);
                if (SwingDegrees > MaxSwingDegrees) MaxSwingDegrees = SwingDegrees;
            }
            _anchor = anchor;
            Apply();
        }

        /// <summary>Moves a point of the chain to the left until it is outside the side of the gun at its height.</summary>
        private void PushOut(ref Vector3 p, Quaternion bore, Quaternion toBore)
        {
            Vector3 q = toBore * p;
            float at = (q.y + _pinHeight - LowestSide) / SideStep - 0.5f;
            int i = Mathf.FloorToInt(at);
            if (i < 0 || i + 1 >= _side.Length) return;
            float a = _side[i], b = _side[i + 1];
            if (a == NoSide && b == NoSide) return;
            float limit = a == NoSide ? b : b == NoSide ? a : Mathf.Lerp(a, b, at - i);
            limit -= _pinSide;                         // measured from the pin, as the points are
            if (q.x <= limit) return;
            q.x = limit;
            p = bore * q;
        }

        /// <summary>The gun is drawn in another place than play has it: for this picture the chain hangs there. Its swing stays as it is.</summary>
        public void Follow()
        {
            if (!Valid || !_started || !_root.activeSelf) return;
            Vector3 own = _anchor;
            _anchor = _frame.TransformPoint(_anchorLocal);
            Apply();
            _anchor = own;
        }

        private void Apply()
        {
            Quaternion bore = _frame.rotation * _boreLocal;
            Vector3 side = bore * Vector3.right, forward = bore * Vector3.forward;
            _ring.SetPositionAndRotation(_anchor, Quaternion.LookRotation(forward, side));
            Vector3 lastDir = Vector3.down;
            Vector3 lastRef = side;
            for (int i = 0; i < LinkCount; i++)
            {
                Vector3 seg = _p[i + 1] - _p[i];
                if (seg.sqrMagnitude < 1e-10f) continue;
                Vector3 dir = seg.normalized;
                Vector3 refN = side - dir * Vector3.Dot(side, dir);          // the side direction made perpendicular to the link
                if (refN.sqrMagnitude < 1e-6f) refN = forward - dir * Vector3.Dot(forward, dir);
                refN.Normalize();
                // alternate links are turned a quarter turn about the chain, as in a real chain
                Vector3 up = (i & 1) == 0 ? refN : Vector3.Cross(dir, refN);
                _links[i].SetPositionAndRotation(_anchor + (_p[i] + _p[i + 1]) * 0.5f, Quaternion.LookRotation(dir, up));
                lastDir = dir;
                lastRef = refN;
            }
            // tag: its +y points up the chain, its face (z) looks to the side, flat against the gun
            _tag.SetPositionAndRotation(_anchor + _p[PointCount - 1], Quaternion.LookRotation(lastRef, -lastDir));
        }
    }
}
