using System;
using UnityEngine;

namespace LR2.Characters
{
    /// <summary>One moment of the roll, as <see cref="LR2FallData.Sample"/> fills it. Make one and use it again: sampling writes into it.</summary>
    public sealed class LR2FallPose
    {
        /// <summary>Place of the hips bone over the point of the floor under the soldier, metres, in his yaw frame (+z ahead).</summary>
        public Vector3 pelvis;
        /// <summary>Turn of the hips bone in the yaw frame.</summary>
        public Quaternion pelvisTurn;
        /// <summary>Turns of the bones <see cref="LR2FallData.Bones"/> in the yaw frame, same order.</summary>
        public readonly Quaternion[] bones = new Quaternion[LR2FallData.BoneCount];
    }

    /// <summary>
    /// The roll after a high drop: a captured man, retargeted to the driver skeleton (Tools/anim/build_falls.py; CMU Graphics Lab
    /// Motion Capture Database, take 127_23, mocap.cs.cmu.edu; the database was created with funding from NSF EIA-0196217).
    ///
    /// The stored roll goes over the LEFT shoulder: both hands, left forearm and upper arm, back, right hip, right knee, feet.
    /// It starts crouched on both feet at the touch-down and ends rising into a run, the hips facing ahead.
    ///
    /// Turns are whole turns in the yaw frame of the soldier, not turns against the parent: set them parents first (the order of
    /// <see cref="Bones"/>) as <c>bone.rotation = Quaternion.Euler(0, yaw, 0) * turn</c>, after the hips:
    /// <c>hips.SetPositionAndRotation(floor + Quaternion.Euler(0, yaw, 0) * pose.pelvis, Quaternion.Euler(0, yaw, 0) * pose.pelvisTurn)</c>.
    /// <c>floor</c> is the ground under the soldier, not his transform: the capsule keeps its skin width (0.04 m) over it.
    /// The way over the ground is not in here, the capsule makes it; only a sway of up to 0.12 m to the side.
    /// </summary>
    public static class LR2FallData
    {
        public const float RollSeconds = 0.75f;
        public const int BoneCount = 21;

        /// <summary>The bones of <see cref="LR2FallPose.bones"/>, parents before children. The hips are apart.</summary>
        public static readonly HumanBodyBones[] Bones =
        {
            HumanBodyBones.Spine, HumanBodyBones.Chest, HumanBodyBones.UpperChest, HumanBodyBones.Neck, HumanBodyBones.Head,
            HumanBodyBones.LeftShoulder, HumanBodyBones.LeftUpperArm, HumanBodyBones.LeftLowerArm, HumanBodyBones.LeftHand,
            HumanBodyBones.RightShoulder, HumanBodyBones.RightUpperArm, HumanBodyBones.RightLowerArm, HumanBodyBones.RightHand,
            HumanBodyBones.LeftUpperLeg, HumanBodyBones.LeftLowerLeg, HumanBodyBones.LeftFoot, HumanBodyBones.LeftToes,
            HumanBodyBones.RightUpperLeg, HumanBodyBones.RightLowerLeg, HumanBodyBones.RightFoot, HumanBodyBones.RightToes,
        };

        // the file has the hips first and then Bones; who is who in a mirror
        private static readonly int[] Partner = { 0, 1, 2, 3, 4, 5, 10, 11, 12, 13, 6, 7, 8, 9, 18, 19, 20, 21, 14, 15, 16, 17 };
        private const int Joints = BoneCount + 1;
        private const int HeaderBytes = 24;

        private static Quaternion[] s_rest;         // the T-pose of the driver
        private static Quaternion[] s_turns;        // frames x joints: turns away from the T-pose
        private static Vector3[] s_pelvis;
        private static float s_rate;
        private static bool s_missing;

        /// <summary>True when the roll is in this build; the first question loads it.</summary>
        public static bool Ready => s_turns != null || Load();

        /// <param name="t">seconds into the roll, 0..<see cref="RollSeconds"/> (held at the ends).</param>
        /// <param name="mirror">below zero: the roll goes over the right shoulder; else over the left, as stored.</param>
        /// <param name="pose">is filled; left alone when the data is missing.</param>
        public static void Sample(float t, float mirror, LR2FallPose pose)
        {
            if (pose == null || !Ready) return;
            int frames = s_pelvis.Length;
            float at = Mathf.Clamp(t * s_rate, 0f, frames - 1);
            int a = Mathf.Min((int)at, frames - 2);
            float f = at - a;
            bool right = mirror < 0f;
            Vector3 p = Vector3.LerpUnclamped(s_pelvis[a], s_pelvis[a + 1], f);
            if (right) p.x = -p.x;
            pose.pelvis = p;
            for (int i = 0; i < Joints; i++)
            {
                int from = right ? Partner[i] : i;
                Quaternion q = Quaternion.Slerp(s_turns[a * Joints + from], s_turns[(a + 1) * Joints + from], f);
                if (right) q = new Quaternion(q.x, -q.y, -q.z, q.w);
                q *= s_rest[i];
                if (i == 0) pose.pelvisTurn = q;
                else pose.bones[i - 1] = q;
            }
        }

        private static bool Load()
        {
            if (s_missing) return false;
            var file = Resources.Load<TextAsset>("LR2Falls");
            byte[] b = file != null ? file.bytes : null;
            if (file != null) Resources.UnloadAsset(file);
            if (b == null || b.Length < HeaderBytes || b[0] != 'L' || b[1] != 'R' || b[2] != '2' || b[3] != 'F' ||
                BitConverter.ToInt32(b, 4) != 1 || BitConverter.ToInt32(b, 16) != Joints)
            {
                s_missing = true;
                Debug.LogWarning("[LR2] Falls: the roll (LR2Falls) is not in this build or does not fit it.");
                return false;
            }
            int rate = BitConverter.ToInt32(b, 8), frames = BitConverter.ToInt32(b, 12);
            if (frames < 2 || b.Length < HeaderBytes + Joints * 16 + frames * (12 + Joints * 16))
            {
                s_missing = true;
                Debug.LogWarning("[LR2] Falls: the roll (LR2Falls) is cut short.");
                return false;
            }
            int at = HeaderBytes;
            float Next() { float v = BitConverter.ToSingle(b, at); at += 4; return v; }
            Quaternion Turn() => new Quaternion(Next(), Next(), Next(), Next());
            var rest = new Quaternion[Joints];
            for (int i = 0; i < Joints; i++) rest[i] = Turn();
            var pelvis = new Vector3[frames];
            var turns = new Quaternion[frames * Joints];
            for (int f = 0; f < frames; f++)
            {
                pelvis[f] = new Vector3(Next(), Next(), Next());
                for (int i = 0; i < Joints; i++) turns[f * Joints + i] = Turn();
            }
            s_rest = rest;
            s_pelvis = pelvis;
            s_rate = rate;
            s_turns = turns;
            return true;
        }
    }
}
