using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;
using static LR2.EditorTools.LR2EditorUtil;
using EditorAnimatorController = UnityEditor.Animations.AnimatorController;

namespace LR2.EditorTools
{
    /// <summary>
    /// B354, the clips under the body animation. Kinemation's walking set has three faults that every soldier showed:
    /// the strafe to the left is a copy of the strafe to the right (the legs walk the wrong way), the forward clips hold two
    /// steps of each foot and all others hold one (a blend of the two beats against itself), and the diagonals sit at (1, 1)
    /// while the stick stops at length 1 (so 29 % of the standing pose was mixed into every diagonal). This writes LR2's own
    /// copies, all on one step rhythm, and puts them into LR2's controller. Kinemation's files stay as they are. The copies are
    /// derived from a bought package, so their folder is kept out of the public repository.
    /// </summary>
    public static partial class LR2ContentBuilder
    {
        private const string DerivedDir = DataDir + "/KinemationDerived";
        private const string PistolOverridePath = DataDir + "/Characters/LR2_FPSAnimator_Pistol_Generic.overrideController";
        private const string UnarmedOverridePath = DataDir + "/Characters/LR2_FPSAnimator_Unarmed_Generic.overrideController";
        private const float ClipRate = 60f;

        [MenuItem("LR2/Animation/Fix the walking clips (B354)")]
        public static void FixLocomotionClips()
        {
            var ctrl = AssetDatabase.LoadAssetAtPath<EditorAnimatorController>(LR2GenericControllerPath);
            FixLocomotionClips(ctrl, new[] { PistolOverridePath, UnarmedOverridePath });
        }

        public static void FixLocomotionClipsBatch() => FixLocomotionClips();

        private static void FixLocomotionClips(EditorAnimatorController ctrl, string[] overridePaths)
        {
            if (ctrl == null) { Debug.LogError("[LR2] B354: controller not found: " + LR2GenericControllerPath); return; }
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(RobotPrefab);
            if (prefab == null) { Debug.LogWarning("[LR2] B354: Kinemation's robot is not here, the walking clips stay as they are."); return; }
            EnsureFolder(DerivedDir);

            var body = Object.Instantiate(prefab);
            body.hideFlags = HideFlags.HideAndDontSave;
            var made = new Dictionary<AnimationClip, AnimationClip>();
            try
            {
                var rig = new LegRig(body.transform);
                if (!rig.Complete) { Debug.LogError("[LR2] B354: the robot's leg bones were not found."); return; }
                foreach (var tree in MoveTrees(ctrl))
                {
                    var kids = tree.children;
                    var forward = Original(At(kids, 0f, 1f));
                    if (forward == null) continue;
                    int cycles = Cycles(forward, body, rig);
                    float beat = Phase(forward, body, rig, cycles);
                    Debug.Log($"[LR2] B354: {tree.name}: {forward.name} holds {cycles} steps of each foot, beat {beat:0.000}");
                    for (int i = 0; i < kids.Length; i++)
                    {
                        Vector2 p = kids[i].position;
                        if (p.sqrMagnitude < 0.01f) continue;                       // the standing pose
                        if (Mathf.Abs(p.x) > 0.1f && Mathf.Abs(p.y) > 0.1f) kids[i].position = new Vector2(Mathf.Sign(p.x), Mathf.Sign(p.y)) * 0.70710678f;
                        var src = Original(kids[i].motion as AnimationClip);
                        if (src == null) continue;
                        bool left = p.x < -0.1f && Mathf.Abs(p.y) < 0.1f;
                        AnimationClip mirrorOf = null;
                        if (left)
                        {
                            var right = Original(At(kids, 1f, 0f));
                            if (right != null && SameMotion(src, right, body, rig)) mirrorOf = right;
                        }
                        kids[i].motion = Derived(src, mirrorOf, forward, cycles, beat, body, rig, made);
                    }
                    tree.children = kids;
                    EditorUtility.SetDirty(tree);
                }

                // the sprint sits one level up, beside the tree of the walk
                foreach (var tree in AllTrees(ctrl))
                {
                    var kids = tree.children;
                    int walk = System.Array.FindIndex(kids, k => k.motion is BlendTree t && IsMove(t));
                    if (walk < 0) continue;
                    var forward = Original(At(((BlendTree)kids[walk].motion).children, 0f, 1f));
                    if (forward == null) continue;
                    int cycles = Cycles(forward, body, rig);
                    float beat = Phase(forward, body, rig, cycles);
                    for (int i = 0; i < kids.Length; i++)
                    {
                        if (!(kids[i].motion is AnimationClip clip)) continue;
                        var src = Original(clip);
                        if (src == null) continue;
                        kids[i].motion = Derived(src, null, forward, cycles, beat, body, rig, made);
                        foreach (string path in overridePaths)
                        {
                            var over = AssetDatabase.LoadAssetAtPath<AnimatorOverrideController>(path);
                            if (over == null) continue;
                            StoredOverrides(over).TryGetValue(src, out var other);
                            if (other != null) Derived(other, null, forward, cycles, beat, body, rig, made);
                        }
                    }
                    tree.children = kids;
                    EditorUtility.SetDirty(tree);
                }
                EditorUtility.SetDirty(ctrl);
                AssetDatabase.SaveAssets();

                foreach (string path in overridePaths)
                {
                    var over = AssetDatabase.LoadAssetAtPath<AnimatorOverrideController>(path);
                    if (over != null) RebaseOverride(over, ctrl);
                }
                WriteLegClips(ctrl, body, rig);
                AssetDatabase.SaveAssets();
                Debug.Log($"[LR2] B354: {made.Count} walking clips written to {DerivedDir}");
            }
            finally { Object.DestroyImmediate(body); }
        }

        // ------------------------------------------------------------------ the controller

        /// <summary>
        /// The pistol and the bare hands replace the sprint, and their lists are keyed by the clip in the controller: after the
        /// controller got LR2's copies the keys (and the clips they lead to) have to follow.
        /// </summary>
        private static void RebaseOverride(AnimatorOverrideController over, EditorAnimatorController ctrl)
        {
            // GetOverrides only knows the clips that are in the controller now, so a replaced clip would be forgotten: read the stored list
            var wanted = StoredOverrides(over);
            var pairs = new List<KeyValuePair<AnimationClip, AnimationClip>>(over.overridesCount);
            over.runtimeAnimatorController = null;
            over.runtimeAnimatorController = ctrl;
            pairs.Clear();
            over.GetOverrides(pairs);
            int n = 0;
            for (int i = 0; i < pairs.Count; i++)
            {
                if (pairs[i].Key == null || !wanted.TryGetValue(Original(pairs[i].Key), out var v)) continue;
                var copy = AssetDatabase.LoadAssetAtPath<AnimationClip>($"{DerivedDir}/LR2_{v.name}.anim");
                pairs[i] = new KeyValuePair<AnimationClip, AnimationClip>(pairs[i].Key, copy != null ? copy : v);
                n++;
                Debug.Log($"[LR2] B354: {over.name}: {pairs[i].Key.name} -> {pairs[i].Value.name}");
            }
            if (n < wanted.Count) Debug.LogError($"[LR2] B354: {over.name}: only {n} of {wanted.Count} replaced clips found their place.");
            over.ApplyOverrides(pairs);
            EditorUtility.SetDirty(over);
        }

        private static Dictionary<AnimationClip, AnimationClip> StoredOverrides(AnimatorOverrideController over)
        {
            var stored = new Dictionary<AnimationClip, AnimationClip>();
            var list = new SerializedObject(over).FindProperty("m_Clips");
            for (int i = 0; i < list.arraySize; i++)
            {
                var key = list.GetArrayElementAtIndex(i).FindPropertyRelative("m_OriginalClip").objectReferenceValue as AnimationClip;
                var value = list.GetArrayElementAtIndex(i).FindPropertyRelative("m_OverrideClip").objectReferenceValue as AnimationClip;
                if (key != null && value != null) stored[Original(key)] = Original(value);
            }
            return stored;
        }

        private static bool IsMove(BlendTree t) => t.blendParameter == "MoveX" && t.blendParameterY == "MoveY";

        private static IEnumerable<BlendTree> AllTrees(EditorAnimatorController ctrl)
        {
            var open = new Stack<Motion>();
            void States(AnimatorStateMachine sm)
            {
                foreach (var s in sm.states) if (s.state.motion != null) open.Push(s.state.motion);
                foreach (var sub in sm.stateMachines) States(sub.stateMachine);
            }
            foreach (var layer in ctrl.layers) States(layer.stateMachine);
            while (open.Count > 0)
            {
                if (!(open.Pop() is BlendTree t)) continue;
                yield return t;
                foreach (var c in t.children) if (c.motion != null) open.Push(c.motion);
            }
        }

        private static List<BlendTree> MoveTrees(EditorAnimatorController ctrl) => AllTrees(ctrl).Where(IsMove).ToList();

        private static AnimationClip At(ChildMotion[] kids, float x, float y)
        {
            foreach (var k in kids) if ((k.position - new Vector2(x, y)).sqrMagnitude < 0.01f) return k.motion as AnimationClip;
            return null;
        }

        /// <summary>The clip a derived one was made from (its path is written in the copy's user data), or the clip itself.</summary>
        private static AnimationClip Original(AnimationClip clip)
        {
            if (clip == null) return null;
            string path = AssetDatabase.GetAssetPath(clip);
            if (string.IsNullOrEmpty(path) || !path.StartsWith(DerivedDir)) return clip;
            string from = AssetImporter.GetAtPath(path).userData;
            var src = string.IsNullOrEmpty(from) ? null : AssetDatabase.LoadAllAssetsAtPath(from).OfType<AnimationClip>().FirstOrDefault(c => !c.name.StartsWith("__preview"));
            return src != null ? src : clip;
        }

        // ------------------------------------------------------------------ the robot

        private sealed class LegRig
        {
            public readonly Transform root, hips;
            public readonly Transform[] left = new Transform[4], right = new Transform[4];
            public readonly Dictionary<Transform, Quaternion> bind = new Dictionary<Transform, Quaternion>();
            public readonly float hipsX;
            public readonly Vector3[] ankle0 = new Vector3[2], toes0 = new Vector3[2];
            public bool Complete => hips != null && left.All(b => b != null) && right.All(b => b != null);

            public LegRig(Transform r)
            {
                root = r;
                var bones = r.GetComponentsInChildren<Transform>(true).Where(t => t.GetComponent<Renderer>() == null).ToList();
                hips = bones.Find(t => t.name == "Hips");
                string[] parts = { "UpperLeg", "LowerLeg", "Foot", "Toes" };
                for (int i = 0; i < 4; i++)
                {
                    left[i] = bones.Find(t => t.name == "Left_" + parts[i]);
                    right[i] = bones.Find(t => t.name == "Right_" + parts[i]);
                }
                if (!Complete) return;
                foreach (var b in left.Concat(right).Append(hips)) bind[b] = Model(b);
                hipsX = root.InverseTransformPoint(hips.position).x;
                ankle0[0] = At(left[2]); ankle0[1] = At(right[2]); toes0[0] = At(left[3]); toes0[1] = At(right[3]);
            }

            public Quaternion Model(Transform b) => Quaternion.Inverse(root.rotation) * b.rotation;
            public Vector3 At(Transform b) => root.InverseTransformPoint(b.position);
        }

        private static float Lift(AnimationClip clip, GameObject body, LegRig rig, float t)
        {
            clip.SampleAnimation(body, t);
            return rig.At(rig.left[2]).y - rig.At(rig.right[2]).y;
        }

        /// <summary>Strength and phase of the wave with <paramref name="k"/> periods in the difference of the two foot heights.</summary>
        private static Vector2 Wave(AnimationClip clip, GameObject body, LegRig rig, int k)
        {
            const int n = 96;
            Vector2 sum = Vector2.zero;
            for (int i = 0; i < n; i++)
            {
                float u = i / (float)n, h = Lift(clip, body, rig, u * clip.length), a = 2f * Mathf.PI * k * u;
                sum += new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * h;
            }
            return sum / n;
        }

        private static int Cycles(AnimationClip clip, GameObject body, LegRig rig)
        {
            int best = 1;
            float most = 0f;
            for (int k = 1; k <= 3; k++)
            {
                float m = Wave(clip, body, rig, k).magnitude;
                if (m > most) { most = m; best = k; }
            }
            return best;
        }

        /// <summary>Where in one step of the left foot (0 to 1) the clip begins.</summary>
        private static float Phase(AnimationClip clip, GameObject body, LegRig rig, int cycles)
        {
            Vector2 w = Wave(clip, body, rig, cycles);
            return Mathf.Repeat(Mathf.Atan2(w.y, w.x) / (2f * Mathf.PI), 1f);
        }

        private static bool SameMotion(AnimationClip a, AnimationClip b, GameObject body, LegRig rig)
        {
            if (Mathf.Abs(a.length - b.length) > 0.02f) return false;
            for (int i = 0; i < 6; i++)
            {
                a.SampleAnimation(body, a.length * i / 6f);
                Vector3 pa = rig.At(rig.left[2]), qa = rig.At(rig.right[2]);
                b.SampleAnimation(body, b.length * i / 6f);
                if ((rig.At(rig.left[2]) - pa).magnitude + (rig.At(rig.right[2]) - qa).magnitude > 0.004f) return false;
            }
            return true;
        }

        // ------------------------------------------------------------------ the same clips for the captured legs

        /// <summary>
        /// Writes the jog, the side steps and the sprint in the format of Tools/anim/build_legs.py (LR2LegData): the open motion data
        /// was captured in a small room, where nobody runs faster than 3 m/s. The clips run on the spot, so the speed of the ground
        /// comes from the feet that stand. The sprint is written three times, with shorter strides for the speeds below it.
        /// </summary>
        private static void WriteLegClips(EditorAnimatorController ctrl, GameObject body, LegRig rig)
        {
            const int columns = 24, rate = 30;
            var takes = new List<(int group, List<float[]> rows)>();
            void Add(AnimationClip clip, Vector2 way, int group, float stride)
            {
                if (clip == null) return;
                int n = Mathf.CeilToInt(8f * rate);
                var ball = new Vector3[2][]; var ankle = new Vector3[2][]; var knee = new Vector3[2][]; var hip = new Vector3[2][];
                for (int s = 0; s < 2; s++) { ball[s] = new Vector3[n]; ankle[s] = new Vector3[n]; knee[s] = new Vector3[n]; hip[s] = new Vector3[n]; }
                var hips = new Vector3[n];
                for (int i = 0; i < n; i++)
                {
                    clip.SampleAnimation(body, Mathf.Repeat(i / (float)rate, clip.length));
                    hips[i] = rig.At(rig.hips);
                    for (int s = 0; s < 2; s++)
                    {
                        var leg = s == 0 ? rig.left : rig.right;
                        hip[s][i] = rig.At(leg[0]); knee[s][i] = rig.At(leg[1]); ankle[s][i] = rig.At(leg[2]); ball[s][i] = rig.At(leg[3]);
                    }
                }
                Vector3 sum = Vector3.zero; int down = 0;
                var low = new float[2]; var flat = new float[2];
                // see build_legs.py: the foot swings past the vertical in a run, the frames in which it lies flat decide where it points
                float Yaw(int s, int i)
                {
                    float x = 0f, z = 1e-6f, usualX = 0f, usualZ = 1e-6f;
                    for (int m = 0; m < n; m++)
                    {
                        int o = m - i;
                        Vector3 d = ball[s][m] - ankle[s][m];
                        float lies = new Vector2(d.x, d.z).magnitude / d.magnitude;
                        if (d.z < 0f || lies < 0.6f) continue;
                        float w = Mathf.Pow(lies, 4f) / d.magnitude, near = Mathf.Exp(-0.5f * o * o / (2.2f * 2.2f)) / 5.5f;
                        x += d.x * w * near; z += d.z * w * near;
                        usualX += d.x * w; usualZ += d.z * w;
                    }
                    float size = Mathf.Max(1e-6f, Mathf.Sqrt(usualX * usualX + usualZ * usualZ));
                    return Mathf.Atan2(x + 0.12f * usualX / size, z + 0.12f * usualZ / size);
                }
                float Pitch(int s, int i)
                {
                    Vector3 d = ball[s][i] - ankle[s][i];
                    float yaw = Yaw(s, i);
                    return Mathf.Atan2(-d.y, d.x * Mathf.Sin(yaw) + d.z * Mathf.Cos(yaw));
                }
                for (int s = 0; s < 2; s++)
                {
                    low[s] = ball[s].Min(p => p.y);
                    Vector3 rest = rig.toes0[s] - rig.ankle0[s];
                    flat[s] = Mathf.Atan2(-rest.y, new Vector2(rest.x, rest.z).magnitude);
                    for (int i = 1; i < n - 1; i++)
                    {
                        if (ball[s][i].y - low[s] > 0.025f) continue;
                        sum -= (ball[s][i + 1] - ball[s][i - 1]) * (0.5f * rate);
                        down++;
                    }
                }
                Vector3 v = down > 0 ? sum / down : Vector3.zero;
                v.y = 0f;
                float along = Vector3.Dot(v, new Vector3(way.x, 0f, way.y).normalized);
                Debug.Log($"[LR2] B354: legs of {clip.name}: feet stand {down / (2f * n):0.00} of the time, ground {along:0.00} m/s along the way ({v.x:0.00}, {v.z:0.00}), stride x{stride:0.00}");
                if (along < 0.4f) { Debug.LogError($"[LR2] B354: {clip.name} does not walk the way it is used for."); return; }
                var rows = new List<float[]>();
                Vector3 dir = new Vector3(way.x, 0f, way.y).normalized;
                for (int i = 0; i < n; i++)
                {
                    var r = new float[columns];
                    r[0] = v.x * stride; r[1] = v.z * stride;
                    r[3] = hips[i].x - rig.hipsX; r[4] = hips[i].y; r[5] = 0f;
                    Vector3 across = hip[1][i] - hip[0][i];
                    r[6] = Mathf.Atan2(-across.z, across.x);
                    r[7] = Mathf.Atan2(across.y, new Vector2(across.x, across.z).magnitude);
                    for (int s = 0; s < 2; s++)
                    {
                        int c = 8 + s * 8;
                        Vector3 b = ball[s][i];
                        b += dir * (Vector3.Dot(b, dir) * (stride - 1f));
                        r[c] = b.x; r[c + 1] = b.y - low[s]; r[c + 2] = b.z;
                        r[c + 3] = Yaw(s, i);
                        r[c + 4] = Pitch(s, i) - flat[s];
                        // a leg that is nearly straight has no knee direction, only noise: weigh the neighbours by the bend
                        float kx = 0f, kz = 1e-6f;
                        for (int o = -3; o <= 3; o++)
                        {
                            int m = Mathf.Clamp(i + o, 0, n - 1);
                            Vector3 l = (ankle[s][m] - hip[s][m]).normalized, d = knee[s][m] - hip[s][m];
                            d -= l * Vector3.Dot(d, l);
                            float weight = d.sqrMagnitude * (4 - Mathf.Abs(o));
                            kx += d.x * weight; kz += Mathf.Max(0f, d.z) * weight;
                        }
                        r[c + 5] = Mathf.Clamp(Mathf.Atan2(kx, kz), -0.7f, 0.7f);
                        r[c + 6] = b.y - low[s] < 0.03f ? 1f : 0f;
                    }
                    rows.Add(r);
                }
                takes.Add((group, rows));
            }
            foreach (var tree in AllTrees(ctrl))
            {
                var kids = tree.children;
                int walk = System.Array.FindIndex(kids, k => k.motion is BlendTree t && IsMove(t));
                if (walk < 0) continue;
                foreach (var k in ((BlendTree)kids[walk].motion).children) if (k.position.sqrMagnitude > 0.01f) Add(k.motion as AnimationClip, k.position, 0, 1f);
                foreach (var k in kids) if (k.motion is AnimationClip sprint) foreach (float s in new[] { 0.72f, 0.86f, 1f }) Add(sprint, Vector2.up, 0, s);
            }
            if (takes.Count == 0) return;
            var scale = new float[columns];
            foreach (var t in takes) foreach (var r in t.rows) for (int c = 0; c < columns; c++) scale[c] = Mathf.Max(scale[c], Mathf.Abs(r[c]));
            string path = DerivedDir + "/Resources/LR2/lr2_legs_clips.bytes";
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            using (var w = new BinaryWriter(File.Create(path)))
            {
                w.Write(new[] { (byte)'L', (byte)'R', (byte)'2', (byte)'L' });
                w.Write(1); w.Write(rate); w.Write(columns); w.Write(takes.Count); w.Write(takes.Sum(t => t.rows.Count));
                for (int c = 0; c < columns; c++) { scale[c] = Mathf.Max(1e-6f, scale[c]) / 32000f; w.Write(scale[c]); }
                int at = 0;
                foreach (var t in takes) { w.Write(at); w.Write(t.rows.Count); w.Write(t.group); w.Write(10); at += t.rows.Count; }
                foreach (var t in takes) foreach (var r in t.rows) for (int c = 0; c < columns; c++) w.Write((short)Mathf.RoundToInt(r[c] / scale[c]));
            }
            AssetDatabase.ImportAsset(path);
            Debug.Log($"[LR2] B354: {takes.Count} own motions written to {path}");
        }

        // ------------------------------------------------------------------ one clip

        private static Quaternion Mirror(Quaternion q) => new Quaternion(q.x, -q.y, -q.z, q.w);

        private static AnimationClip Derived(AnimationClip src, AnimationClip mirrorOf, AnimationClip forward, int cycles, float beat,
            GameObject body, LegRig rig, Dictionary<AnimationClip, AnimationClip> made)
        {
            if (made.TryGetValue(src, out var done)) return done;
            var motion = mirrorOf != null ? mirrorOf : src;
            int own = Cycles(motion, body, rig);
            int repeat = Mathf.Max(1, Mathf.RoundToInt(cycles / (float)own));
            float phase = Phase(motion, body, rig, own);
            if (mirrorOf != null) phase = Mathf.Repeat(phase + 0.5f, 1f);          // the other foot
            // value(t) = src(t + shift): the copy must begin where the forward clip begins
            float shift = Mathf.Repeat(phase - beat, 1f) / own * motion.length;
            if (repeat == 1 && mirrorOf == null && Mathf.Min(shift, motion.length / own - shift) < 0.01f * motion.length)
            {
                made[src] = src;
                return src;
            }

            float length = motion.length * repeat;
            int frames = Mathf.Max(2, Mathf.RoundToInt(length * ClipRate));
            var clip = new AnimationClip { name = "LR2_" + src.name, frameRate = ClipRate, legacy = false };
            float From(int f) => Mathf.Repeat(f / (float)frames * length + shift, motion.length);

            var legs = new Dictionary<string, Transform>();
            foreach (var b in rig.left.Concat(rig.right).Append(rig.hips)) legs[AnimationUtility.CalculateTransformPath(b, rig.root)] = b;
            foreach (var binding in AnimationUtility.GetCurveBindings(motion))
            {
                if (mirrorOf != null && legs.ContainsKey(binding.path) && binding.type == typeof(Transform) &&
                    (binding.propertyName.StartsWith("m_LocalRotation") || binding.propertyName.StartsWith("localEuler") ||
                     (binding.path == AnimationUtility.CalculateTransformPath(rig.hips, rig.root) && binding.propertyName.StartsWith("m_LocalPosition")))) continue;
                var from = AnimationUtility.GetEditorCurve(motion, binding);
                var keys = new Keyframe[frames + 1];
                for (int f = 0; f <= frames; f++) keys[f] = new Keyframe(f / (float)frames * length, from.Evaluate(From(f == frames ? 0 : f)));
                AnimationUtility.SetEditorCurve(clip, binding, Smooth(keys));
            }
            if (mirrorOf != null) MirrorLegs(clip, motion, body, rig, frames, length, From);

            var settings = AnimationUtility.GetAnimationClipSettings(src);
            settings.startTime = 0f;
            settings.stopTime = length;
            settings.loopTime = true;
            settings.cycleOffset = 0f;
            AnimationUtility.SetAnimationClipSettings(clip, settings);
            clip.EnsureQuaternionContinuity();

            string path = $"{DerivedDir}/LR2_{src.name}.anim";
            var old = AssetDatabase.LoadAssetAtPath<AnimationClip>(path);
            if (old != null) { EditorUtility.CopySerialized(clip, old); Object.DestroyImmediate(clip); clip = old; EditorUtility.SetDirty(clip); }
            else AssetDatabase.CreateAsset(clip, path);
            AssetDatabase.SaveAssets();
            var importer = AssetImporter.GetAtPath(path);
            importer.userData = AssetDatabase.GetAssetPath(src);
            importer.SaveAndReimport();
            clip = AssetDatabase.LoadAssetAtPath<AnimationClip>(path);
            made[src] = clip;
            Debug.Log($"[LR2] B354: {clip.name}: {(mirrorOf != null ? "mirror of " + mirrorOf.name + ", " : "")}{own} -> {own * repeat} steps, shifted {shift:0.000} s, " +
                      $"{length:0.000} s, beat {Phase(clip, body, rig, own * repeat):0.000} (wanted {beat:0.000})");
            return clip;
        }

        private static AnimationCurve Smooth(Keyframe[] keys)
        {
            int n = keys.Length;
            float dt = keys[1].time - keys[0].time;
            for (int i = 0; i < n; i++)
            {
                float before = keys[i == 0 ? n - 2 : i - 1].value, after = keys[i == n - 1 ? 1 : i + 1].value;
                float slope = (after - before) / (2f * dt);
                keys[i].inTangent = keys[i].outTangent = slope;
            }
            return new AnimationCurve(keys);
        }

        /// <summary>
        /// Hips and legs seen in a mirror that stands on the soldier's own middle plane. It works in the space of the model with
        /// the turn of each bone away from its resting pose, so the axes of the bones do not matter.
        /// </summary>
        private static void MirrorLegs(AnimationClip clip, AnimationClip motion, GameObject body, LegRig rig, int frames, float length, System.Func<int, float> from)
        {
            var bones = new List<Transform> { rig.hips };
            var twins = new List<Transform> { rig.hips };
            for (int i = 0; i < 4; i++) { bones.Add(rig.left[i]); twins.Add(rig.right[i]); }
            for (int i = 0; i < 4; i++) { bones.Add(rig.right[i]); twins.Add(rig.left[i]); }
            var turn = new Keyframe[bones.Count, 4][];
            var move = new Keyframe[3][];
            for (int b = 0; b < bones.Count; b++) for (int c = 0; c < 4; c++) turn[b, c] = new Keyframe[frames + 1];
            for (int c = 0; c < 3; c++) move[c] = new Keyframe[frames + 1];
            var last = new Quaternion[bones.Count];
            var seen = new Quaternion[bones.Count];
            for (int f = 0; f <= frames; f++)
            {
                float t = f / (float)frames * length;
                motion.SampleAnimation(body, from(f == frames ? 0 : f));
                for (int b = 0; b < bones.Count; b++)
                    seen[b] = Mirror(rig.Model(twins[b]) * Quaternion.Inverse(rig.bind[twins[b]])) * rig.bind[bones[b]];
                Vector3 at = rig.At(rig.hips);
                at.x = 2f * rig.hipsX - at.x;
                Vector3 local = rig.hips.parent.InverseTransformPoint(rig.root.TransformPoint(at));
                for (int c = 0; c < 3; c++) move[c][f] = new Keyframe(t, local[c]);
                for (int b = 0; b < bones.Count; b++)
                {
                    int parent = bones.IndexOf(bones[b].parent);
                    Quaternion above = parent >= 0 ? seen[parent] : rig.Model(bones[b].parent);
                    Quaternion q = Quaternion.Inverse(above) * seen[b];
                    if (f > 0 && Quaternion.Dot(q, last[b]) < 0f) q = new Quaternion(-q.x, -q.y, -q.z, -q.w);
                    last[b] = q;
                    for (int c = 0; c < 4; c++) turn[b, c][f] = new Keyframe(t, q[c]);
                }
            }
            string[] axis = { "x", "y", "z", "w" };
            for (int b = 0; b < bones.Count; b++)
            {
                string path = AnimationUtility.CalculateTransformPath(bones[b], rig.root);
                for (int c = 0; c < 4; c++)
                    AnimationUtility.SetEditorCurve(clip, EditorCurveBinding.FloatCurve(path, typeof(Transform), "m_LocalRotation." + axis[c]), Smooth(turn[b, c]));
                if (b == 0)
                    for (int c = 0; c < 3; c++)
                        AnimationUtility.SetEditorCurve(clip, EditorCurveBinding.FloatCurve(path, typeof(Transform), "m_LocalPosition." + axis[c]), Smooth(move[c]));
            }
        }
    }
}
