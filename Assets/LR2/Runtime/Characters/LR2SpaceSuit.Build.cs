using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using Shapes = LR2.Characters.LR2SuitShapes;

namespace LR2.Characters
{
    /// <summary>
    /// B430: fitting. Everything is measured on the body mesh in the pose of the moment and placed in the frames of the bones; which
    /// way is forward comes from the mesh's bind pose (the aim pose turns the shoulders far off the feet).
    /// </summary>
    public sealed partial class LR2SpaceSuit
    {
        private Vector3[] _verts;
        private List<Seg> _segs;
        private Vector3 _ground, _up, _right, _front, _pelvis;
        private float _groundHeight;
        private Dictionary<string, Transform> _bones;

        private Transform Bone(string name) => _bones.TryGetValue(name, out var t) ? t : null;

        private static Dictionary<string, Transform> BonesOf(SkinnedMeshRenderer smr)
        {
            var map = new Dictionary<string, Transform>(64);
            var root = smr.rootBone != null ? smr.rootBone : smr.transform;
            foreach (var t in smr.bones)
            {
                if (t == null) continue;
                int colon = t.name.LastIndexOf(':');
                map[colon >= 0 ? t.name.Substring(colon + 1) : t.name] = t;
                foreach (Transform child in t)      // finger tips and toe ends may not be skinned
                {
                    int c = child.name.LastIndexOf(':');
                    if (c >= 0) map.TryAdd(child.name.Substring(c + 1), child);
                }
            }
            return map;
        }

        // a direction of the mesh's bind pose as the bone carries it now
        private static Vector3 Carried(SkinnedMeshRenderer smr, Transform bone, Vector3 bindDir)
        {
            int i = System.Array.IndexOf(smr.bones, bone);
            var binds = smr.sharedMesh.bindposes;
            if (i < 0 || i >= binds.Length) return Vector3.zero;
            return (bone.localToWorldMatrix * binds[i]).MultiplyVector(bindDir).normalized;
        }

        private static Vector3 BindAt(SkinnedMeshRenderer smr, Transform bone)
        {
            int i = System.Array.IndexOf(smr.bones, bone);
            return i < 0 ? Vector3.zero : (Vector3)smr.sharedMesh.bindposes[i].inverse.GetColumn(3);
        }

        private void Build()
        {
            _built = true;
            _visual = _body.transform.parent != null ? _body.transform.parent : transform;
            // a copy of a dressed soldier (killcam) carries the parts of the original: they go
            foreach (var t in GetComponentsInChildren<MeshRenderer>(true))
                if (t != null && t.name.StartsWith("Suit ", System.StringComparison.Ordinal)) Destroy(t.gameObject);
            _bones = BonesOf(_body);
            if (FromTemplate()) return;
            Transform hips = Bone("Hips"), spine = Bone("Spine"), chest = Bone("Spine2") ?? Bone("Spine1"), neck = Bone("Neck"),
                // the head itself hangs on the head mesh's own rig
                head = Bone("Head") ?? (_head != null && BonesOf(_head).TryGetValue("Head", out var hh) ? hh : Bone("Neck1")),
                lArm = Bone("LeftArm"), rArm = Bone("RightArm"), lFore = Bone("LeftForeArm"), rFore = Bone("RightForeArm"),
                lHand = Bone("LeftHand"), rHand = Bone("RightHand"), lLeg = Bone("LeftUpLeg"), rLeg = Bone("RightUpLeg"),
                lShin = Bone("LeftLeg"), rShin = Bone("RightLeg"), lFoot = Bone("LeftFoot"), rFoot = Bone("RightFoot");
            if (hips == null || spine == null || chest == null || neck == null || head == null || lArm == null || rArm == null || lFore == null
                || rFore == null || lHand == null || rHand == null || lLeg == null || rLeg == null || lShin == null || rShin == null || lFoot == null || rFoot == null)
            {
                Debug.LogWarning($"[LR2] SUIT: a bone is missing, fabric and helmet left out; have {string.Join(" ", _bones.Keys)}");
                return;
            }

            // the frame of the body by its bind pose
            Vector3 bindUp = (BindAt(_body, neck) - BindAt(_body, spine)).normalized;
            Vector3 bindAcross = Vector3.ProjectOnPlane(BindAt(_body, rArm) - BindAt(_body, lArm), bindUp).normalized;
            Vector3 bindFwd = Vector3.Cross(bindAcross, bindUp).normalized;
            Vector3 toes = lFoot.childCount > 0 ? lFoot.GetChild(0).position - lFoot.position : transform.forward;
            toes = Vector3.ProjectOnPlane(toes, Vector3.up);
            if (Vector3.Dot(Carried(_body, lFoot, bindFwd), toes) < 0f) bindFwd = -bindFwd;

            var mesh = new Mesh();
            _body.BakeMesh(mesh, false);
            _verts = mesh.vertices;
            var m = Matrix4x4.TRS(_body.transform.position, _body.transform.rotation, Vector3.one);
            for (int i = 0; i < _verts.Length; i++) _verts[i] = m.MultiplyPoint3x4(_verts[i]);

            _up = Vector3.up;
            _front = Vector3.ProjectOnPlane(Carried(_body, hips, bindFwd), _up).normalized;
            _right = Vector3.Cross(_up, _front);
            _pelvis = hips.position;
            _groundHeight = Mathf.Min(lFoot.position.y, rFoot.position.y) - 0.09f;

            _segs = new List<Seg>(20);
            void Add(Vector3 a, Vector3 b, Limb limb, float girth)
            {
                Vector3 d = b - a;
                float len = d.magnitude;
                if (len < 0.01f) return;
                d /= len;
                Vector3 side = Vector3.ProjectOnPlane(_front, d);
                if (side.sqrMagnitude < 0.05f) side = Vector3.ProjectOnPlane(_up, d);
                side.Normalize();
                _segs.Add(new Seg { a = a, axis = d, side = side, other = Vector3.Cross(d, side), len = len, girth = girth, limb = limb });
            }
            Add(hips.position - _up * 0.02f, chest.position, Limb.Torso, 0.17f);
            Add(chest.position, neck.position, Limb.Torso, 0.17f);
            Add(neck.position, head.position + (head.position - neck.position) * 0.6f, Limb.Neck, 0.075f);
            foreach (var (arm, fore, hand) in new[] { (lArm, lFore, lHand), (rArm, rFore, rHand) })
            {
                Add(arm.position, fore.position, Limb.UpperArm, 0.068f);
                Add(fore.position, hand.position, Limb.ForeArm, 0.058f);
                Vector3 tip = hand.position + (hand.position - fore.position).normalized * 0.17f;
                foreach (Transform f in hand) if (f.name.Contains("Middle")) tip = hand.position + (f.position - hand.position).normalized * 0.19f;
                Add(hand.position, tip, Limb.Hand, 0.05f);
                // fingers curl away from the hand's line: each joint is its own small segment
                foreach (var t in hand.GetComponentsInChildren<Transform>(true))
                    if (t != hand && t.parent != null && t.GetComponent<Renderer>() == null && t.name.Contains("Hand") && (t.position - t.parent.position).sqrMagnitude < 0.01f)
                        Add(t.parent.position, t.position, Limb.Hand, 0.035f);
            }
            foreach (var (leg, shin, foot) in new[] { (lLeg, lShin, lFoot), (rLeg, rShin, rFoot) })
            {
                Add(leg.position, shin.position, Limb.Thigh, 0.095f);
                Add(shin.position, foot.position + (foot.position - shin.position).normalized * -0.07f, Limb.Shin, 0.075f);
                Vector3 toe = foot.childCount > 0 ? foot.GetChild(0).position : foot.position + _front * 0.12f;
                Add(foot.position + (shin.position - foot.position).normalized * 0.09f, foot.position, Limb.Foot, 0.075f);
                Add(foot.position, toe + (toe - foot.position).normalized * 0.09f, Limb.Foot, 0.065f);
            }

            if (!s_bakes.ContainsKey(_body.sharedMesh))
            {
                var uv = mesh.uv;
                var tris = new List<int>(48000);
                for (int s = 0; s < mesh.subMeshCount; s++) tris.AddRange(mesh.GetTriangles(s));
                if (uv != null && uv.Length == _verts.Length)
                {
                    var frame0 = new Bake { segs = _segs, ground = _groundHeight, up = _up, right = _right, front = _front, pelvis = _pelvis };
                    Vector3[] v = _verts; int[] t3 = tris.ToArray();
                    s_bakes[_body.sharedMesh] = System.Threading.Tasks.Task.Run(() => BakeBody(v, uv, t3, frame0));
                    SkinOf(_body.sharedMesh, 0); SkinOf(_body.sharedMesh, 1);     // both usual sides at once, at map load
                }
                else Debug.LogWarning($"[LR2] SUIT: no unwrap ({(uv != null ? uv.Length : 0)} of {_verts.Length}), plain fabric");
            }
            Destroy(mesh);

            Parts(bindUp, bindFwd, hips, chest, neck, head, lArm, rArm, lFore, rFore, lHand, rHand, lLeg, rLeg, lShin, rShin, lFoot, rFoot);
            Merge();
            KeepTemplate();
            _verts = null;
        }

        private static readonly Dictionary<(Mesh, int), Material> s_cloth = new Dictionary<(Mesh, int), Material>();

        private Material ClothFor(int side, Mats mats)
        {
            _waiting = false;
            if (s_cloth.TryGetValue((_body.sharedMesh, Key(side)), out var have) && have != null) return have;
            var pictures = Pictures(_body.sharedMesh, side);
            if (pictures == null) { _waiting = SkinOf(_body.sharedMesh, side) != null; return mats.cloth; }     // still being painted
            var m = Made(new Material(mats.cloth) { name = mats.cloth.name, hideFlags = HideFlags.DontSave });
            m.SetTexture("_BaseColorMap", pictures[0]);
            if (m.HasProperty("_MainTex")) m.SetTexture("_MainTex", pictures[0]);
            m.SetTexture("_MaskMap", pictures[1]);
            m.SetColor("_BaseColor", Color.white);
            if (m.HasProperty("_Color")) m.SetColor("_Color", Color.white);
            // the uniform's folds and weave stay
            if (m.HasProperty("_NormalScale")) m.SetFloat("_NormalScale", 0.85f);
            return s_cloth[(_body.sharedMesh, Key(side))] = m;
        }

        // ------------------------------------------------------------------ parts

        private static readonly Dictionary<(Mesh, string, int, bool), Mesh> s_merged = new Dictionary<(Mesh, string, int, bool), Mesh>();

        // parts that share a bone, a material and the own-view rule become one renderer (a full match had 700 and more); the visor
        // stays alone, its glass changes when it cracks
        private void Merge()
        {
            var groups = new Dictionary<(Transform bone, int kind, bool own), List<MeshRenderer>>();
            foreach (var (r, kind) in _kinds)
            {
                if (kind == KindVisor) continue;
                var key = (r.transform.parent, kind, _own.Contains(r));
                if (!groups.TryGetValue(key, out var list)) groups[key] = list = new List<MeshRenderer>();
                list.Add(r);
            }
            foreach (var pair in groups)
            {
                var list = pair.Value;
                var first = list[0];
                var cache = (_body.sharedMesh, pair.Key.bone.name, pair.Key.kind, pair.Key.own);
                if (!s_merged.TryGetValue(cache, out var mesh) || mesh == null)
                {
                    var join = new CombineInstance[list.Count];
                    for (int i = 0; i < list.Count; i++)
                        join[i] = new CombineInstance { mesh = list[i].GetComponent<MeshFilter>().sharedMesh, transform = first.transform.worldToLocalMatrix * list[i].transform.localToWorldMatrix };
                    mesh = new Mesh { name = "SuitMerged " + pair.Key.bone.name, hideFlags = HideFlags.DontSave, indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 };
                    Made(mesh);
                    mesh.CombineMeshes(join, true, true);
                    s_merged[cache] = mesh;
                }
                for (int i = 0; i < list.Count; i++)
                {
                    if (list[i].name == "Suit Shell") first.name = "Suit Shell";
                    Destroy(list[i].GetComponent<MeshFilter>().sharedMesh);
                    if (i == 0) continue;
                    _parts.Remove(list[i]); _own.Remove(list[i]);
                    _kinds.RemoveAll(k => k.r == list[i]);
                    list[i].gameObject.name = "gone";
                    Destroy(list[i].gameObject);
                }
                first.GetComponent<MeshFilter>().sharedMesh = mesh;
                // rings and fittings lie inside the body's own shadow: theirs is not worth a shadow pass
                if (!pair.Key.own && mesh.bounds.size.magnitude < 0.45f) first.shadowCastingMode = ShadowCastingMode.Off;
            }
        }

        private MeshRenderer Part(string name, Mesh mesh, Transform bone, Vector3 at, Quaternion rot, int kind, bool own = false)
        {
            var go = new GameObject("Suit " + name) { layer = _body.gameObject.layer };
            go.transform.SetPositionAndRotation(at, rot);
            go.transform.SetParent(bone, true);
            float s = Mathf.Max(0.001f, Mathf.Abs(bone.lossyScale.x));
            go.transform.localScale = Vector3.one / s;
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var r = go.AddComponent<MeshRenderer>();
            r.rayTracingMode = UnityEngine.Experimental.Rendering.RayTracingMode.Off;
            r.motionVectorGenerationMode = MotionVectorGenerationMode.Object;
            r.renderingLayerMask = _body.renderingLayerMask;
            _parts.Add(r);
            _kinds.Add((r, kind));
            if (own) _own.Add(r);
            return r;
        }

        // half widths of the body round a point of a limb, along two ways across it (90th share of the vertices in the slice)
        private Vector2 Girth(Vector3 at, Vector3 axis, Vector3 side, Vector3 other, float max, float fallback)
        {
            var a = new List<float>(64); var b = new List<float>(64);
            foreach (var v in _verts)
            {
                Vector3 d = v - at;
                if (Mathf.Abs(Vector3.Dot(d, axis)) > 0.025f) continue;
                float x = Vector3.Dot(d, side), y = Vector3.Dot(d, other);
                if (x * x + y * y > max * max) continue;
                a.Add(Mathf.Abs(x)); b.Add(Mathf.Abs(y));
            }
            if (a.Count < 8) return new Vector2(fallback, fallback);
            a.Sort(); b.Sort();
            return new Vector2(a[(int)(a.Count * 0.9f)], b[(int)(b.Count * 0.9f)]);
        }

        // a ring round a limb: seated on the cloth, on the bone that carries that stretch
        private void Ring(string name, Transform bone, Vector3 from, Vector3 to, float share, float thick, int kind, float max = 0.12f, float fallback = 0.055f, bool own = false)
        {
            Vector3 axis = (to - from).normalized;
            Vector3 at = Vector3.Lerp(from, to, share);
            Vector3 side = Vector3.ProjectOnPlane(_front, axis);
            if (side.sqrMagnitude < 0.05f) side = Vector3.ProjectOnPlane(_up, axis);
            side.Normalize();
            Vector3 other = Vector3.Cross(axis, side);
            var g = Girth(at, axis, other, side, max, fallback);
            var path = Shapes.Ellipse(g.x + thick * 0.35f, g.y + thick * 0.35f, 0f, 28);
            Part(name, Shapes.Tube("Suit" + name, path, thick, true, 0, 0f, 8), bone, at, Quaternion.LookRotation(side, axis), kind, own);
        }

        private void Parts(Vector3 bindUp, Vector3 bindFwd, Transform hips, Transform chest, Transform neck, Transform head, Transform lArm, Transform rArm,
            Transform lFore, Transform rFore, Transform lHand, Transform rHand, Transform lLeg, Transform rLeg, Transform lShin, Transform rShin,
            Transform lFoot, Transform rFoot)
        {
            // ---- limbs: metal bearing at the shoulder, the arms' own gear (LR2SpaceSuit.Arm), bellows at the knee, bands at ankle and thigh
            foreach (var (arm, fore, hand) in new[] { (lArm, lFore, lHand), (rArm, rFore, rHand) })
            {
                Ring("Shoulder", arm, arm.position, fore.position, 0.30f, 0.011f, KindMetal, 0.11f, 0.065f, true);
                ArmParts(bindUp, arm, fore, hand, arm == lArm);
            }
            foreach (var (leg, shin, foot) in new[] { (lLeg, lShin, lFoot), (rLeg, rShin, rFoot) })
            {
                Ring("Thigh", leg, leg.position, shin.position, 0.30f, 0.010f, KindDark, 0.13f, 0.09f);
                Ring("KneeA", leg, leg.position, shin.position, 0.86f, 0.011f, KindRubber, 0.11f, 0.07f);
                Ring("KneeB", shin, shin.position, foot.position, 0.13f, 0.011f, KindRubber, 0.11f, 0.07f);
                Ring("Ankle", shin, shin.position, foot.position, 0.86f, 0.013f, KindMetal, 0.10f, 0.055f);
            }

            // ---- the chest's frame: up the spine, forward by the bind pose
            Vector3 up = (neck.position - chest.position).normalized;
            Vector3 up2 = (neck.position - Bone("Spine").position).normalized;
            up = Vector3.Slerp(up, up2, 0.6f).normalized;
            Vector3 fwd = Vector3.ProjectOnPlane(Carried(_body, chest, bindFwd), up).normalized;
            if (fwd.sqrMagnitude < 0.5f) fwd = _front;
            Vector3 right = Vector3.Cross(up, fwd);
            var frame = Quaternion.LookRotation(fwd, up);
            // surfaces of the torso ahead and behind, from the slice through the chest
            Vector3 mid = chest.position - up * 0.02f;
            float Depth(float sign, float high)
            {
                float best = 0.09f;
                foreach (var v in _verts)
                {
                    Vector3 d = v - mid;
                    if (Mathf.Abs(Vector3.Dot(d, up) - high) > 0.11f || Mathf.Abs(Vector3.Dot(d, right)) > 0.08f) continue;
                    float z = Vector3.Dot(d, fwd) * sign;
                    if (z > best && z < 0.24f) best = z;
                }
                return best;
            }
            float back = Depth(-1f, 0f), front = Depth(1f, -0.04f);
            Vector3 At(float x, float y, float z) => mid + right * x + up * y + fwd * z;
            _packBone = chest;
            _packAt = chest.InverseTransformPoint(At(0f, 0f, -(back + 0.09f)));
            _packRot = Quaternion.Inverse(chest.rotation) * frame;

            // ---- life-support pack
            float z0 = -(back + 0.075f);
            Part("Pack", Shapes.RoundedBox("SuitPack", new Vector3(0.31f, 0.43f, 0.155f), 0.045f), chest, At(0f, 0.0f, z0), frame, KindHard, true);
            Part("PackLid", Shapes.RoundedBox("SuitPackLid", new Vector3(0.27f, 0.13f, 0.035f), 0.016f), chest, At(0f, 0.115f, z0 - 0.082f), frame, KindDark, true);
            Part("PackDoor", Shapes.RoundedBox("SuitPackDoor", new Vector3(0.19f, 0.17f, 0.022f), 0.01f), chest, At(0f, -0.07f, z0 - 0.079f), frame, KindHard, true);
            for (int i = 0; i < 4; i++)
                Part("PackVent", Shapes.RoundedBox("SuitVent", new Vector3(0.14f, 0.009f, 0.012f), 0.004f), chest, At(0f, -0.115f + i * 0.03f, z0 - 0.090f), frame, KindRubber, true);
            foreach (float s in new[] { -1f, 1f })
            {
                // a gas bottle on each flank of the pack
                var bottle = new[] { At(s * 0.178f, -0.17f, z0), At(s * 0.178f, 0.11f, z0) };
                for (int i = 0; i < 2; i++) bottle[i] -= bottle[0] * 0f;
                Vector3 c = (bottle[0] + bottle[1]) * 0.5f;
                Part("Bottle", Shapes.RoundedBox("SuitBottle", new Vector3(0.076f, 0.31f, 0.076f), 0.036f, 3), chest, c, frame, KindMetal, true);
                Part("BottleStrap", Shapes.Tube("SuitStrap", Shapes.Ellipse(0.04f, 0.04f, 0f, 20), 0.006f, true), chest, c - up * 0.08f, frame, KindDark, true);
                Part("BottleStrapB", Shapes.Tube("SuitStrap", Shapes.Ellipse(0.04f, 0.04f, 0f, 20), 0.006f, true), chest, c + up * 0.08f, frame, KindDark, true);
            }
            Part("Antenna", Shapes.Tube("SuitAntenna", new[] { At(0.115f, 0.21f, z0) - mid, At(0.125f, 0.33f, z0 - 0.015f) - mid, At(0.13f, 0.44f, z0 - 0.04f) - mid }, 0.004f, false, 0, 0f, 6),
                chest, mid, Quaternion.identity, KindRubber, true);
            // shoulder harness over the top to the front
            foreach (float s in new[] { -1f, 1f })
            {
                var path = Shapes.Bezier(At(s * 0.10f, 0.17f, z0 + 0.05f) - mid, At(s * 0.115f, 0.30f, -back * 0.5f) - mid,
                    At(s * 0.115f, 0.28f, front * 0.7f) - mid, At(s * 0.095f, 0.07f, front + 0.012f) - mid);
                Part("Harness", Shapes.Tube("SuitHarness", path, 0.014f, false, 0, 0f, 6), chest, mid, Quaternion.identity, KindDark, true);
            }

            // ---- chest unit and hoses
            float zf = front + 0.022f;
            Part("Unit", Shapes.RoundedBox("SuitUnit", new Vector3(0.155f, 0.095f, 0.05f), 0.014f), chest, At(0f, -0.045f, zf), frame, KindHard, true);
            Part("UnitFace", Shapes.RoundedBox("SuitUnitFace", new Vector3(0.072f, 0.044f, 0.008f), 0.003f), chest, At(-0.026f, -0.038f, zf + 0.027f), frame, KindRubber, true);
            for (int i = 0; i < 3; i++)
                Part("Knob", Shapes.RoundedBox("SuitKnob", new Vector3(0.018f, 0.018f, 0.014f), 0.007f), chest, At(0.036f + 0.0f * i, -0.018f - i * 0.026f, zf + 0.028f), frame, KindMetal, true);
            foreach (float s in new[] { -1f, 1f })
            {
                // from the pack's lower corner round the ribs to the chest unit
                var path = Shapes.Bezier(At(s * 0.13f, -0.14f, z0 + 0.03f) - mid, At(s * 0.27f, -0.19f, -0.03f) - mid,
                    At(s * 0.23f, -0.15f, front + 0.09f) - mid, At(s * 0.074f, -0.07f, zf) - mid);
                Part("Hose", Shapes.Tube("SuitHose", path, 0.017f, false, 26, 0.16f), chest, mid, Quaternion.identity, s < 0f ? KindRubber : KindMetal, true);
                Part("Socket", Shapes.RoundedBox("SuitSocket", new Vector3(0.034f, 0.044f, 0.044f), 0.015f), chest, At(s * 0.082f, -0.07f, zf), frame, KindMetal, true);
            }

            // ---- neck ring and collar
            Vector3 neckUp = up;
            var ng = Girth(neck.position + neckUp * 0.01f, neckUp, right, fwd, 0.13f, 0.08f);
            float nx = Mathf.Clamp(ng.x, 0.085f, 0.105f), nz = Mathf.Clamp(ng.y, 0.085f, 0.11f);
            Part("Collar", Shapes.Tube("SuitCollar", Shapes.Ellipse(nx + 0.016f, nz + 0.016f, 0f), 0.024f, true), chest, neck.position + neckUp * 0.012f, frame, KindDark, true);
            Part("NeckRing", Shapes.Tube("SuitNeckRing", Shapes.Ellipse(nx + 0.008f, nz + 0.008f, 0f), 0.014f, true), chest, neck.position + neckUp * 0.043f, frame, KindMetal, true);

            Helmet(bindUp, bindFwd, head);
        }

        private void Helmet(Vector3 bindUp, Vector3 bindFwd, Transform head)
        {
            // the helmet goes on the head mesh's own head bone, which is the one that turns the face
            Transform bone = head;
            Transform skull = Bone("Neck1") ?? Bone("Neck");
            Vector3 up = Carried(_body, skull, bindUp), fwd = Carried(_body, skull, bindFwd);
            Vector3 centre = head.position + up * 0.085f + fwd * 0.012f;
            Vector3 radii = new Vector3(0.148f, 0.160f, 0.165f);
            if (_head != null)
            {
                var bones = BonesOf(_head);
                if (bones.TryGetValue("Head", out var h))
                {
                    bone = h;
                    var u = Carried(_head, h, bindUp);
                    var f = Carried(_head, h, bindFwd);
                    if (u.sqrMagnitude > 0.5f && f.sqrMagnitude > 0.5f) { up = u; fwd = f; }
                }
                fwd = Vector3.ProjectOnPlane(fwd, up).normalized;
                Vector3 r = Vector3.Cross(up, fwd);
                var mesh = new Mesh();
                _head.BakeMesh(mesh, false);
                var m = Matrix4x4.TRS(_head.transform.position, _head.transform.rotation, Vector3.one);
                // the middle of what is above the head bone: helmet and face (the neck below does not count)
                Vector3 lo = Vector3.one * 9f, hi = -lo;
                foreach (var v in mesh.vertices)
                {
                    Vector3 d = m.MultiplyPoint3x4(v) - bone.position;
                    var p = new Vector3(Vector3.Dot(d, r), Vector3.Dot(d, up), Vector3.Dot(d, fwd));
                    if (p.y < 0f) continue;
                    lo = Vector3.Min(lo, p); hi = Vector3.Max(hi, p);
                }
                Destroy(mesh);
                if (hi.y > lo.y)
                {
                    float top = Mathf.Min(hi.y, 0.30f);
                    centre = bone.position + up * Mathf.Clamp(top - 0.125f, 0.05f, 0.14f) + fwd * Mathf.Clamp((lo.z + hi.z) * 0.5f, -0.01f, 0.035f);
                    float rx = Mathf.Clamp((hi.x - lo.x) * 0.5f + 0.022f, 0.14f, 0.162f);
                    radii = new Vector3(rx, Mathf.Clamp(rx + 0.012f, 0.152f, 0.172f), Mathf.Clamp((hi.z - lo.z) * 0.5f + 0.028f, 0.155f, 0.178f));
                    Debug.Log(System.FormattableString.Invariant($"[LR2] SUIT: head {hi.x - lo.x:0.00} x {top:0.00} x {hi.z - lo.z:0.00} m, helmet radii {radii.x:0.000} {radii.y:0.000} {radii.z:0.000}"));
                }
            }
            fwd = Vector3.ProjectOnPlane(fwd, up).normalized;
            Vector3 right = Vector3.Cross(up, fwd);
            var rot = Quaternion.LookRotation(fwd, up);
            _helmBone = bone; _helmAt = bone.InverseTransformPoint(centre); _helmRadius = radii.x + 0.008f;
            Part("Shell", Shapes.Shell(radii), bone, centre, rot, KindHard, true);
            _visor = Part("Visor", Shapes.Visor(radii), bone, centre, rot, KindVisor, true);
            Part("VisorRim", Shapes.VisorRim(radii, 0.0085f), bone, centre, rot, KindDark, true);
            Part("Brim", Shapes.Brim(radii), bone, centre, rot, KindHard, true);
            foreach (float s in new[] { -1f, 1f })
            {
                Part("EarPod", Shapes.RoundedBox("SuitEar", new Vector3(0.038f, 0.088f, 0.088f), 0.018f), bone, centre + right * (s * radii.x * 0.985f) - up * 0.01f - fwd * 0.02f, rot, KindDark, true);
                Part("EarBolt", Shapes.RoundedBox("SuitBolt", new Vector3(0.014f, 0.034f, 0.034f), 0.006f), bone, centre + right * (s * (radii.x + 0.016f)) - up * 0.01f - fwd * 0.02f, rot, KindMetal, true);
            }
            // a lamp on one temple, a low rib over the crown
            Vector3 lampAt = centre + right * (radii.x * 0.86f) + up * (radii.y * 0.46f) + fwd * (radii.z * 0.12f);
            Part("Lamp", Shapes.RoundedBox("SuitLamp", new Vector3(0.038f, 0.034f, 0.062f), 0.012f), bone, lampAt, rot, KindDark, true);
            Part("LampGlass", Shapes.RoundedBox("SuitLampGlass", new Vector3(0.028f, 0.024f, 0.008f), 0.003f), bone, lampAt + fwd * 0.032f, rot, KindLamp, true);
            var rib = new Vector3[14];
            for (int i = 0; i < rib.Length; i++)
            {
                float a = Mathf.Lerp(62f, 178f, i / 13f) * Mathf.Deg2Rad;
                rib[i] = new Vector3(0f, Mathf.Sin(a) * radii.y, Mathf.Cos(a) * radii.z) * 1.005f;
            }
            Part("Rib", Shapes.Tube("SuitRib", rib, 0.012f, false, 0, 0f, 8), bone, centre, rot, KindDark, true);
        }
    }
}
