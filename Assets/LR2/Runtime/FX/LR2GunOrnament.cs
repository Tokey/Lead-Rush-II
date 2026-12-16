using UnityEngine;

namespace LR2.FX
{
    /// <summary>
    /// B242: a small charm on a short chain that hangs from the side of the gun and swings with it (user 12-15: "physically moving
    /// ornaments ... so that it feels more alive"). A chain of six verlet points: point 0 is pinned to the gun, points 1 to 5
    /// hang under gravity, each segment keeps its length, and every point is pushed out of a capsule around the gun body so the
    /// chain does not sink into the receiver. Drawn with seven small meshes made by the editor builder (a ring, five oval
    /// links, a tag).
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
        private readonly Vector3 _capsuleA;      // gun body capsule: muzzle end, in the frame's space
        private readonly Vector3 _capsuleB;      // gun body capsule: rear end
        private readonly float _capsuleRadius;   // metres (world)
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

        private LR2GunOrnament(GameObject root, Transform frame, Quaternion boreLocal, Vector3 anchorLocal, Vector3 capA, Vector3 capB, float capRadius,
            float pitch, float tagLength, float gravity, float damping, float swingShare, float swingLimit, Transform ring, Transform[] links, Transform tag)
        {
            _root = root;
            _frame = frame;
            _boreLocal = boreLocal;
            _swingShare = swingShare;
            _swingLimit = swingLimit;
            _anchorLocal = anchorLocal;
            _capsuleA = capA;
            _capsuleB = capB;
            _capsuleRadius = capRadius;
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
        /// direction of the muzzle without a suppressor (world). The anchor sits behind the muzzle on the gun's left, away from
        /// the ejection port (which throws brass to the right) and below the sight line.
        /// </summary>
        public static LR2GunOrnament Create(LR2FxLibrary lib, Transform frame, Vector3 bareMuzzle, Quaternion bore, Transform ejectionPort,
            Renderer layerSource, float sideOffset, float drop, float gravity, float damping, float swingShare, float swingLimit, float scale)
        {
            if (lib == null || frame == null || lib.ornamentLinkMesh == null || lib.ornamentTagMesh == null ||
                lib.ornamentChainMat == null || lib.ornamentTagMat == null) return null;

            // gun length from the ejection port (the builder puts it about 0.1 of the half length behind the middle)
            float halfLength = ejectionPort != null ? Vector3.Distance(bareMuzzle, ejectionPort.position) / 1.1f : 0.25f;
            halfLength = Mathf.Clamp(halfLength, 0.06f, 0.5f);
            float sizeT = Mathf.Clamp01(halfLength / 0.35f);                 // 0 = pistol, 1 = rifle
            float bodyRadius = Mathf.Lerp(0.017f, 0.030f, sizeT);
            float side = Mathf.Max(sideOffset, bodyRadius + 0.003f);         // the pin stays outside the body capsule
            Vector3 anchorLocal = frame.InverseTransformPoint(bareMuzzle + bore * new Vector3(-side, -drop, -halfLength * 1.45f));
            Vector3 capA = frame.InverseTransformPoint(bareMuzzle + bore * new Vector3(0f, -drop * 0.5f, -0.02f));
            Vector3 capB = frame.InverseTransformPoint(bareMuzzle + bore * new Vector3(0f, -drop * 0.5f, -halfLength * 2f));
            Quaternion boreLocal = Quaternion.Inverse(frame.rotation) * bore;

            var root = new GameObject("LR2 Gun Ornament");
            if (layerSource != null) root.layer = layerSource.gameObject.layer;
            var ring = MakePiece(root.transform, "Ring", lib.ornamentLinkMesh, lib.ornamentChainMat, layerSource, scale * 0.75f);
            var links = new Transform[LinkCount];
            for (int i = 0; i < LinkCount; i++)
                links[i] = MakePiece(root.transform, "Link" + i, lib.ornamentLinkMesh, lib.ornamentChainMat, layerSource, scale);
            var tag = MakePiece(root.transform, "Tag", lib.ornamentTagMesh, lib.ornamentTagMat, layerSource, scale);
            return new LR2GunOrnament(root, frame, boreLocal, anchorLocal, capA, capB, bodyRadius + 0.004f, 0.0102f * scale, 0.034f * scale,
                gravity, damping, swingShare, swingLimit, ring, links, tag);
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
                Vector3 pull = Vector3.down * _gravity - Vector3.ClampMagnitude(_acceleration * _swingShare, _swingLimit);

                float h = Mathf.Min(dt, 1f / 30f) / SubSteps;
                float damp = Mathf.Pow(_dampingPerSecond, h);
                Vector3 step = pull * (h * h);
                Vector3 capA = _frame.TransformPoint(_capsuleA) - anchor;
                Vector3 capB = _frame.TransformPoint(_capsuleB) - anchor;
                Vector3 outward = _frame.rotation * _boreLocal * Vector3.left;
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
                        for (int i = 1; i < PointCount; i++) PushOut(ref _p[i], capA, capB, outward);
                        // the tag hangs below the last point: if its lower edge is inside the body, lift the point by the same push
                        Vector3 down = _p[PointCount - 1] - _p[PointCount - 2];
                        if (down.sqrMagnitude > 1e-8f)
                        {
                            Vector3 bottom = _p[PointCount - 1] + down.normalized * _tagLength;
                            Vector3 pushed = bottom;
                            PushOut(ref pushed, capA, capB, outward);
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

        private void PushOut(ref Vector3 p, Vector3 a, Vector3 b, Vector3 outward)
        {
            Vector3 ab = b - a;
            float len2 = ab.sqrMagnitude;
            float t = len2 > 1e-8f ? Mathf.Clamp01(Vector3.Dot(p - a, ab) / len2) : 0f;
            Vector3 c = a + ab * t;
            Vector3 d = p - c;
            float m = d.magnitude;
            if (m >= _capsuleRadius) return;
            d = m > 1e-5f ? d / m : outward;
            p = c + d * _capsuleRadius;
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
