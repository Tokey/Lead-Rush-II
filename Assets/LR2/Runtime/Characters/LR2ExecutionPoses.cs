using UnityEngine;

namespace LR2.Characters
{
    /// <summary>Where the attacker approached from relative to the victim's facing direction (XZ plane).</summary>
    public enum ExecutionApproach : byte
    {
        Behind = 0,
        Left = 1,
        Right = 2,
        Front = 3
    }

    /// <summary>Victim's stance at the moment of knife contact.</summary>
    public enum VictimStanceKind : byte
    {
        Standing = 0,
        Crouched = 1,
        Prone = 2
    }

    /// <summary>Which victim bone the attacker's left hand locks onto via IK (error capped at 3 cm).</summary>
    public enum ExecutionAnchorBone : byte
    {
        Collar = 0, // UpperChest (falls back to Chest)
        Helmet = 1  // Head
    }

    /// <summary>
    /// B442: Named pose tables for knife executions (0.96 - 1.18 s, contact kill happens at t = 0).
    /// Every keyframe has a plain-language comment describing what both bodies do so Claude can tune them directly from film.
    /// Coordinate conventions match <see cref="LR2.Weapons.LR2KnifeWay"/>:
    /// - knifePos / knifeBlade: attacker eye space (+x right, +y up, +z forward), metres and unit vector.
    /// - attackerTrunkEuler / Head / camTurn: degrees (x pitch down, y yaw right, z roll left).
    /// - attackerHipsShift / camMove: metres in attacker facing frame (+x right, +y up, +z forward).
    /// - victimSpine / Neck / Head: additive degrees on top of the victim's pose at contact.
    /// - victimHipsPull: metres in attacker facing frame (+z away from attacker, -z pulled back toward attacker).
    /// </summary>
    public static class LR2ExecutionPoses
    {
        public struct PoseKey
        {
            public float t;

            // Attacker
            public Vector3 knifePos;
            public Vector3 knifeBlade;
            public float knifeRoll;
            public float grabWeight;
            public Vector3 grabLocalOffset;
            public Vector3 attackerTrunkEuler;
            public Vector3 attackerHeadEuler;
            public Vector3 attackerHipsShift;
            public Vector3 camMove;
            public Vector3 camTurn;

            // Victim (additive on top of captured contact pose)
            public Vector3 victimSpineEuler;
            public Vector3 victimNeckEuler;
            public Vector3 victimHeadEuler;
            public float victimYawTurn;
            public float victimHipsDrop;
            public Vector3 victimHipsPull;
            public float victimKneeBend;
            public float victimLeftArmUp;
            public float victimRightArmUp;
        }

        public struct PoseSample
        {
            public Vector3 knifePos;
            public Vector3 knifeBlade;
            public float knifeRoll;
            public float grabWeight;
            public Vector3 grabLocalOffset;
            public Vector3 attackerTrunkEuler;
            public Vector3 attackerHeadEuler;
            public Vector3 attackerHipsShift;
            public Vector3 camMove;
            public Vector3 camTurn;

            public Vector3 victimSpineEuler;
            public Vector3 victimNeckEuler;
            public Vector3 victimHeadEuler;
            public float victimYawTurn;
            public float victimHipsDrop;
            public Vector3 victimHipsPull;
            public float victimKneeBend;
            public float victimLeftArmUp;
            public float victimRightArmUp;
        }

        public sealed class ExecutionDef
        {
            public byte id;
            public string name;
            public ExecutionApproach preferredApproach;
            public VictimStanceKind preferredStance;
            public ExecutionAnchorBone anchorBone;
            public float duration;
            public float releaseAt;
            public float grabAt;
            public float chokeAt;
            public float entryAt;
            public float twistAt;
            public float pullOutAt;
            public float idealDistance;
            public Vector3 releasePushLocal;
            public PoseKey[] keys;

            private AnimationCurve[] _curves;
            private const int ChannelCount = 43;

            private void EnsureCurves()
            {
                if (_curves != null) return;
                int n = keys.Length;
                _curves = new AnimationCurve[ChannelCount];
                for (int c = 0; c < ChannelCount; c++)
                {
                    var kfs = new Keyframe[n];
                    for (int i = 0; i < n; i++)
                    {
                        float vi = ReadChannel(in keys[i], c);
                        float ti = keys[i].t;
                        // Monotonic harmonic-mean slope (same zero-overshoot scheme as LR2KnifeWay.Way)
                        float slope = 0f;
                        if (i > 0 && i < n - 1)
                        {
                            float dt0 = Mathf.Max(0.0001f, ti - keys[i - 1].t);
                            float dt1 = Mathf.Max(0.0001f, keys[i + 1].t - ti);
                            float a = (vi - ReadChannel(in keys[i - 1], c)) / dt0;
                            float b = (ReadChannel(in keys[i + 1], c) - vi) / dt1;
                            if (a * b > 0f) slope = 2f * a * b / (a + b);
                        }
                        kfs[i] = new Keyframe(ti, vi, slope, slope);
                    }
                    _curves[c] = new AnimationCurve(kfs);
                }
            }

            public void Evaluate(float t, out PoseSample s)
            {
                EnsureCurves();
                float ct = Mathf.Clamp(t, 0f, duration);
                s.knifePos = new Vector3(_curves[0].Evaluate(ct), _curves[1].Evaluate(ct), _curves[2].Evaluate(ct));
                Vector3 blade = new Vector3(_curves[3].Evaluate(ct), _curves[4].Evaluate(ct), _curves[5].Evaluate(ct));
                s.knifeBlade = blade.sqrMagnitude > 1e-6f ? blade.normalized : Vector3.forward;
                s.knifeRoll = _curves[6].Evaluate(ct);
                s.grabWeight = Mathf.Clamp01(_curves[7].Evaluate(ct));
                s.grabLocalOffset = new Vector3(_curves[8].Evaluate(ct), _curves[9].Evaluate(ct), _curves[10].Evaluate(ct));
                s.attackerTrunkEuler = new Vector3(_curves[11].Evaluate(ct), _curves[12].Evaluate(ct), _curves[13].Evaluate(ct));
                s.attackerHeadEuler = new Vector3(_curves[14].Evaluate(ct), _curves[15].Evaluate(ct), _curves[16].Evaluate(ct));
                s.attackerHipsShift = new Vector3(_curves[17].Evaluate(ct), _curves[18].Evaluate(ct), _curves[19].Evaluate(ct));
                s.camMove = new Vector3(_curves[20].Evaluate(ct), _curves[21].Evaluate(ct), _curves[22].Evaluate(ct));
                s.camTurn = new Vector3(_curves[23].Evaluate(ct), _curves[24].Evaluate(ct), _curves[25].Evaluate(ct));

                s.victimSpineEuler = new Vector3(_curves[26].Evaluate(ct), _curves[27].Evaluate(ct), _curves[28].Evaluate(ct));
                s.victimNeckEuler = new Vector3(_curves[29].Evaluate(ct), _curves[30].Evaluate(ct), _curves[31].Evaluate(ct));
                s.victimHeadEuler = new Vector3(_curves[32].Evaluate(ct), _curves[33].Evaluate(ct), _curves[34].Evaluate(ct));
                s.victimYawTurn = _curves[35].Evaluate(ct);
                s.victimHipsDrop = _curves[36].Evaluate(ct);
                s.victimHipsPull = new Vector3(_curves[37].Evaluate(ct), _curves[38].Evaluate(ct), _curves[39].Evaluate(ct));
                s.victimKneeBend = Mathf.Clamp01(_curves[40].Evaluate(ct));
                s.victimLeftArmUp = Mathf.Clamp01(_curves[41].Evaluate(ct));
                s.victimRightArmUp = Mathf.Clamp01(_curves[42].Evaluate(ct));
            }
        }

        private static float ReadChannel(in PoseKey k, int c)
        {
            switch (c)
            {
                case 0: return k.knifePos.x;
                case 1: return k.knifePos.y;
                case 2: return k.knifePos.z;
                case 3: return k.knifeBlade.x;
                case 4: return k.knifeBlade.y;
                case 5: return k.knifeBlade.z;
                case 6: return k.knifeRoll;
                case 7: return k.grabWeight;
                case 8: return k.grabLocalOffset.x;
                case 9: return k.grabLocalOffset.y;
                case 10: return k.grabLocalOffset.z;
                case 11: return k.attackerTrunkEuler.x;
                case 12: return k.attackerTrunkEuler.y;
                case 13: return k.attackerTrunkEuler.z;
                case 14: return k.attackerHeadEuler.x;
                case 15: return k.attackerHeadEuler.y;
                case 16: return k.attackerHeadEuler.z;
                case 17: return k.attackerHipsShift.x;
                case 18: return k.attackerHipsShift.y;
                case 19: return k.attackerHipsShift.z;
                case 20: return k.camMove.x;
                case 21: return k.camMove.y;
                case 22: return k.camMove.z;
                case 23: return k.camTurn.x;
                case 24: return k.camTurn.y;
                case 25: return k.camTurn.z;
                case 26: return k.victimSpineEuler.x;
                case 27: return k.victimSpineEuler.y;
                case 28: return k.victimSpineEuler.z;
                case 29: return k.victimNeckEuler.x;
                case 30: return k.victimNeckEuler.y;
                case 31: return k.victimNeckEuler.z;
                case 32: return k.victimHeadEuler.x;
                case 33: return k.victimHeadEuler.y;
                case 34: return k.victimHeadEuler.z;
                case 35: return k.victimYawTurn;
                case 36: return k.victimHipsDrop;
                case 37: return k.victimHipsPull.x;
                case 38: return k.victimHipsPull.y;
                case 39: return k.victimHipsPull.z;
                case 40: return k.victimKneeBend;
                case 41: return k.victimLeftArmUp;
                case 42: return k.victimRightArmUp;
                default: return 0f;
            }
        }

        private static PoseKey K(
            float t,
            float kx, float ky, float kz, float bx, float by, float bz, float roll,
            float grab, float gx, float gy, float gz,
            float atx, float aty, float atz, float ahx, float ahy, float ahz,
            float hsx, float hsy, float hsz,
            float cmx, float cmy, float cmz, float ctx, float cty, float ctz,
            float vsx, float vsy, float vsz, float vnx, float vny, float vnz, float vhx, float vhy, float vhz,
            float vyaw, float vdrop, float vpx, float vpy, float vpz,
            float vknee, float vla, float vra)
        {
            return new PoseKey
            {
                t = t,
                knifePos = new Vector3(kx, ky, kz),
                knifeBlade = new Vector3(bx, by, bz),
                knifeRoll = roll,
                grabWeight = grab,
                grabLocalOffset = new Vector3(gx, gy, gz),
                attackerTrunkEuler = new Vector3(atx, aty, atz),
                attackerHeadEuler = new Vector3(ahx, ahy, ahz),
                attackerHipsShift = new Vector3(hsx, hsy, hsz),
                camMove = new Vector3(cmx, cmy, cmz),
                camTurn = new Vector3(ctx, cty, ctz),
                victimSpineEuler = new Vector3(vsx, vsy, vsz),
                victimNeckEuler = new Vector3(vnx, vny, vnz),
                victimHeadEuler = new Vector3(vhx, vhy, vhz),
                victimYawTurn = vyaw,
                victimHipsDrop = vdrop,
                victimHipsPull = new Vector3(vpx, vpy, vpz),
                victimKneeBend = vknee,
                victimLeftArmUp = vla,
                victimRightArmUp = vra,
            };
        }

        // ==================================================================
        // 0: BehindCollarDrive — Behind, Standing, 1.10 s, Collar anchor
        // Free left hand snaps onto the victim's left collar and yanks him back-left off balance;
        // right hand drives the blade deep into the right ribs, twists 45 deg, rips clear, shoves forward-left.
        // ==================================================================
        private static readonly PoseKey[] BehindCollarDriveKeys =
        {
            // t=0.00: contact frame from quick-stab lunge; left hand starts shooting toward left collar
            K(0.00f,  0.06f, -0.10f, 0.44f, -0.10f, 0.25f, 0.96f,   0f,  0.25f, -0.11f, 0.14f, -0.02f,   6f, -10f,  0f,  2f,  4f,  0f,   0.00f, -0.02f, 0.04f,   0.000f, -0.006f,  0.012f,  1.2f, -1.0f,  0.8f,   -6f,   0f,  0f,   -4f,   0f,  0f,   -6f,   0f,  0f,    0f, 0.01f,  0.00f, 0f,  0.00f,  0.08f, 0.05f, 0.05f),
            // t=0.14: left hand locks hard on collar, yanks victim back and off heels; right cocks knife wide low
            K(0.14f,  0.19f, -0.12f, 0.30f, -0.22f, 0.12f, 0.97f, -10f,  1.00f, -0.11f, 0.14f, -0.02f,   9f,  14f, -2f,  4f, -4f, -2f,   0.00f, -0.05f, 0.08f,  -0.010f, -0.014f,  0.018f,  2.6f,  1.8f, -1.8f,  -16f, -10f, -4f,  -10f,  -8f, -4f,  -14f, -10f, -6f,   -8f, 0.06f, -0.03f, 0f, -0.08f,  0.25f, 0.35f, 0.20f),
            // t=0.30: blade drives deep straight into right ribs/kidney; attacker throws shoulder behind it
            K(0.30f,  0.08f, -0.14f, 0.56f, -0.18f, 0.08f, 0.98f,  14f,  1.00f, -0.11f, 0.14f, -0.02f,  14f, -22f,  4f,  6f,  8f,  3f,   0.01f, -0.06f, 0.10f,   0.014f, -0.018f,  0.030f,  4.5f, -3.2f,  2.8f,  -22f,  12f,  6f,  -16f,  10f,  6f,  -22f,  14f,  8f,  -14f, 0.10f, -0.04f, 0f, -0.10f,  0.42f, 0.72f, 0.45f),
            // t=0.48: heavy pause buried in torso — aggressive 46 deg twist wrenches ribs while victim arches and chokes
            K(0.48f,  0.05f, -0.12f, 0.54f, -0.12f, 0.18f, 0.98f,  46f,  1.00f, -0.11f, 0.14f, -0.02f,  16f, -26f,  5f,  7f,  9f,  4f,   0.01f, -0.07f, 0.10f,   0.016f, -0.020f,  0.032f,  5.2f, -3.8f,  3.5f,  -28f,  18f,  9f,  -20f,  16f,  8f,  -26f,  20f, 10f,  -18f, 0.14f, -0.05f, 0f, -0.11f,  0.58f, 0.90f, 0.65f),
            // t=0.66: blade rips back and out diagonally; victim's legs give way sharply
            K(0.66f,  0.18f, -0.10f, 0.34f, -0.40f, 0.28f, 0.87f,  12f,  1.00f, -0.11f, 0.14f, -0.02f,  10f,   6f, -2f,  3f, -2f, -2f,   0.00f, -0.05f, 0.05f,  -0.012f, -0.010f,  0.008f,  2.0f,  2.0f, -2.2f,  -10f,  22f, 12f,  -10f,  18f, 10f,  -12f,  22f, 14f,  -22f, 0.22f, -0.06f, 0f, -0.04f,  0.76f, 0.82f, 0.55f),
            // t=0.84: left hand shoves collar forward-left to clear the blade and dump him
            K(0.84f,  0.16f, -0.16f, 0.31f, -0.52f, 0.45f, 0.72f,   0f,  0.80f, -0.11f, 0.14f, -0.02f,   8f,  -8f,  0f,  2f,  2f,  0f,   0.00f, -0.03f, 0.02f,  -0.004f, -0.006f,  0.000f,  1.4f, -1.2f,  1.2f,   12f,  26f, 16f,    8f,  20f, 12f,   14f,  26f, 16f,  -26f, 0.30f, -0.08f, 0f,  0.10f,  0.88f, 0.50f, 0.35f),
            // t=0.94: release into ragdoll with forward-left momentum
            K(0.94f,  0.14f, -0.18f, 0.29f, -0.55f, 0.48f, 0.68f,   0f,  0.20f, -0.11f, 0.14f, -0.02f,   4f,  -4f,  0f,  1f,  1f,  0f,   0.00f, -0.01f, 0.00f,   0.000f, -0.002f, -0.004f,  0.5f, -0.4f,  0.4f,   18f,  28f, 18f,   14f,  22f, 14f,   20f,  28f, 18f,  -28f, 0.34f, -0.10f, 0f,  0.16f,  0.94f, 0.30f, 0.20f),
            // t=1.10: attacker settles back to knife ready
            K(1.10f,  0.135f, -0.135f, 0.32f, -0.65f, 0.65f, 0.40f, 0f,  0.00f, -0.11f, 0.14f, -0.02f,   0f,   0f,  0f,  0f,  0f,  0f,   0.00f,  0.00f, 0.00f,   0.000f,  0.000f,  0.000f,  0.0f,  0.0f,  0.0f,   18f,  28f, 18f,   14f,  22f, 14f,   20f,  28f, 18f,  -28f, 0.36f, -0.10f, 0f,  0.18f,  0.96f, 0.20f, 0.15f),
        };

        // ==================================================================
        // 1: BehindChinPull — Behind, Standing, 1.18 s, Helmet/Chin anchor
        // Left hand hooks chin/helmet rim and yanks head back over left shoulder;
        // right slashes/drives across upper chest/throat, holds & twists, drops him back-right.
        // ==================================================================
        private static readonly PoseKey[] BehindChinPullKeys =
        {
            // t=0.00: contact lunge from behind; left hand whips high toward victim's helmet/chin
            K(0.00f,  0.07f, -0.08f, 0.42f, -0.12f, 0.34f, 0.93f,   0f,  0.30f, -0.06f, 0.04f, 0.09f,   5f,  -8f,  0f,  1f,  3f,  0f,   0.00f, -0.02f, 0.03f,   0.000f, -0.004f,  0.010f,  0.8f, -0.8f,  0.6f,   -4f,   0f,  0f,   -6f,   0f,  0f,   -8f,   0f,  0f,    0f, 0.01f,  0.00f, 0f,  0.00f,  0.06f, 0.10f, 0.05f),
            // t=0.16: left hand wrenches head hard back-left; right coils high near ear
            K(0.16f,  0.22f,  0.03f, 0.28f, -0.42f, 0.38f, 0.82f, -18f,  1.00f, -0.06f, 0.04f, 0.09f,   8f,  18f, -3f,  2f, -6f, -3f,  -0.02f, -0.04f, 0.07f,  -0.014f, -0.008f,  0.016f, -1.5f,  2.4f, -2.2f,  -20f, -14f, -8f,  -18f, -16f, -8f,  -24f, -20f, -10f,  -10f, 0.05f,  0.03f, 0f, -0.09f,  0.22f, 0.45f, 0.25f),
            // t=0.34: blade drives deep across collarbone/throat line
            K(0.34f,  0.06f, -0.03f, 0.54f, -0.68f, 0.12f, 0.72f,  16f,  1.00f, -0.06f, 0.04f, 0.09f,  12f, -20f,  4f,  4f,  6f,  3f,   0.01f, -0.06f, 0.10f,   0.012f, -0.014f,  0.028f,  3.8f, -2.8f,  2.6f,  -28f,   8f,  4f,  -26f,   6f,  6f,  -32f,  10f, 10f,  -12f, 0.10f,  0.02f, 0f, -0.12f,  0.38f, 0.80f, 0.55f),
            // t=0.54: pulls blade violently across right-to-left while keeping head pinned back
            K(0.54f, -0.10f, -0.06f, 0.48f, -0.78f, 0.18f, 0.60f,  38f,  1.00f, -0.06f, 0.04f, 0.09f,  14f, -28f,  6f,  5f,  9f,  4f,   0.02f, -0.07f, 0.10f,   0.018f, -0.016f,  0.024f,  4.8f, -4.2f,  3.6f,  -32f,  16f,  8f,  -30f,  16f, 10f,  -36f,  22f, 12f,  -16f, 0.16f,  0.00f, 0f, -0.13f,  0.56f, 0.95f, 0.72f),
            // t=0.76: wrenches blade clear downward-right; victim slumps heavily against left hand
            K(0.76f,  0.14f, -0.14f, 0.34f, -0.45f, 0.36f, 0.82f,  10f,  1.00f, -0.06f, 0.04f, 0.09f,   9f,   6f, -2f,  3f, -2f, -2f,   0.00f, -0.06f, 0.04f,  -0.010f, -0.012f,  0.004f,  2.2f,  1.8f, -1.8f,  -12f,  20f, 12f,  -14f,  20f, 12f,  -18f,  24f, 14f,  -20f, 0.25f,  0.04f, 0f, -0.06f,  0.78f, 0.78f, 0.50f),
            // t=1.00: left hand lets go and drops him back-right
            K(1.00f,  0.16f, -0.18f, 0.30f, -0.58f, 0.50f, 0.64f,   0f,  0.18f, -0.06f, 0.04f, 0.09f,   4f,  -3f,  0f,  1f,  1f,  0f,   0.00f, -0.02f, 0.00f,   0.000f, -0.004f, -0.004f,  0.8f, -0.6f,  0.5f,   10f,  24f, 16f,    6f,  24f, 16f,   12f,  28f, 18f,  -24f, 0.36f,  0.08f, 0f,  0.12f,  0.92f, 0.32f, 0.20f),
            // t=1.18: attacker recovers guard
            K(1.18f,  0.135f, -0.135f, 0.32f, -0.65f, 0.65f, 0.40f, 0f,  0.00f, -0.06f, 0.04f, 0.09f,   0f,   0f,  0f,  0f,  0f,  0f,   0.00f,  0.00f, 0.00f,   0.000f,  0.000f,  0.000f,  0.0f,  0.0f,  0.0f,   10f,  24f, 16f,    6f,  24f, 16f,   12f,  28f, 18f,  -24f, 0.38f,  0.10f, 0f,  0.14f,  0.95f, 0.20f, 0.15f),
        };

        // ==================================================================
        // 2: LeftFlankTurn — Left flank, Standing/Crouched, 1.05 s, Helmet anchor
        // Left hand clamps left jaw/helmet rim and spins victim's chest into attacker;
        // right plunges steep into upper chest/collarbone, twists 40 deg, wrenches clear.
        // ==================================================================
        private static readonly PoseKey[] LeftFlankTurnKeys =
        {
            // t=0.00: contact from victim's left; left hand drives onto side of helmet
            K(0.00f,  0.08f, -0.09f, 0.44f, -0.15f, 0.30f, 0.94f,   0f,  0.28f, -0.09f, 0.06f, 0.03f,   6f, -12f,  0f,  2f,  4f,  0f,   0.00f, -0.02f, 0.04f,   0.000f, -0.005f,  0.010f,  1.2f, -1.2f,  0.8f,    0f, -10f,  0f,    0f, -10f,  0f,    0f, -12f,  0f,   -6f, 0.01f,  0.00f, 0f,  0.00f,  0.06f, 0.15f, 0.05f),
            // t=0.14: yanks victim's head/shoulders sharply toward attacker; knife cocks high right
            K(0.14f,  0.21f,  0.04f, 0.26f, -0.20f, 0.56f, 0.80f, -14f,  1.00f, -0.09f, 0.06f, 0.03f,   8f,  16f, -3f,  3f, -5f, -2f,   0.01f, -0.05f, 0.08f,  -0.012f, -0.012f,  0.016f, -1.2f,  2.2f, -2.0f,    8f, -28f, -8f,    6f, -24f, -10f,   8f, -30f, -12f,  -36f, 0.06f, -0.04f, 0f, -0.07f,  0.24f, 0.50f, 0.22f),
            // t=0.30: plunges steep downward into upper chest/collarbone
            K(0.30f,  0.06f, -0.10f, 0.54f, -0.24f, -0.28f, 0.93f, 18f,  1.00f, -0.09f, 0.06f, 0.03f,  15f, -22f,  4f,  6f,  7f,  3f,   0.00f, -0.08f, 0.10f,   0.014f, -0.022f,  0.028f,  5.6f, -3.0f,  2.8f,   14f, -32f, -10f,  -8f, -28f, -12f, -10f, -34f, -14f,  -48f, 0.12f, -0.05f, 0f, -0.09f,  0.44f, 0.82f, 0.45f),
            // t=0.48: twists 40 deg buried in collarbone as victim drops onto one knee
            K(0.48f,  0.03f, -0.12f, 0.52f, -0.18f, -0.18f, 0.97f, 40f,  1.00f, -0.09f, 0.06f, 0.03f,  16f, -26f,  5f,  6f,  8f,  4f,   0.00f, -0.09f, 0.10f,   0.016f, -0.024f,  0.030f,  6.2f, -3.6f,  3.4f,   18f, -34f, -14f, -12f, -30f, -14f, -16f, -36f, -16f,  -54f, 0.18f, -0.06f, 0f, -0.10f,  0.62f, 0.92f, 0.60f),
            // t=0.68: wrenches knife upward-right; victim twists hard away
            K(0.68f,  0.19f, -0.06f, 0.31f, -0.44f, 0.36f, 0.82f,   8f,  1.00f, -0.09f, 0.06f, 0.03f,   9f,   8f, -2f,  3f, -3f, -2f,   0.00f, -0.06f, 0.04f,  -0.010f, -0.008f,  0.006f,  2.2f,  2.2f, -2.0f,   12f, -22f, -16f,  -4f, -20f, -14f,  -6f, -24f, -16f,  -58f, 0.26f, -0.07f, 0f, -0.02f,  0.80f, 0.72f, 0.45f),
            // t=0.89: release and shove right-back into ragdoll
            K(0.89f,  0.16f, -0.16f, 0.30f, -0.56f, 0.48f, 0.67f,   0f,  0.15f, -0.09f, 0.06f, 0.03f,   4f,  -3f,  0f,  1f,  1f,  0f,   0.00f, -0.02f, 0.00f,   0.000f, -0.003f, -0.003f,  0.8f, -0.5f,  0.4f,   16f, -14f, -18f,   8f, -12f, -16f,  12f, -16f, -18f,  -62f, 0.34f, -0.08f, 0f,  0.14f,  0.94f, 0.28f, 0.20f),
            // t=1.05: attacker back to knife ready
            K(1.05f,  0.135f, -0.135f, 0.32f, -0.65f, 0.65f, 0.40f, 0f,  0.00f, -0.09f, 0.06f, 0.03f,   0f,   0f,  0f,  0f,  0f,  0f,   0.00f,  0.00f, 0.00f,   0.000f,  0.000f,  0.000f,  0.0f,  0.0f,  0.0f,   16f, -14f, -18f,   8f, -12f, -16f,  12f, -16f, -18f,  -62f, 0.36f, -0.08f, 0f,  0.16f,  0.96f, 0.20f, 0.15f),
        };

        // ==================================================================
        // 3: RightFlankHook — Right flank, Standing/Crouched, 1.05 s, Collar anchor
        // Left hand crosses chest to hook victim's far collar and yank him close;
        // right drives sharply upward under sternum/ribs, torques 42 deg, rips down-right.
        // ==================================================================
        private static readonly PoseKey[] RightFlankHookKeys =
        {
            // t=0.00: contact from victim's right; left hand darts onto shoulder rig
            K(0.00f,  0.07f, -0.11f, 0.44f, -0.08f, 0.28f, 0.96f,   0f,  0.28f,  0.09f, 0.13f, 0.02f,   6f,  -8f,  0f,  2f,  3f,  0f,   0.00f, -0.02f, 0.04f,   0.000f, -0.006f,  0.010f,  1.2f, -0.8f,  0.8f,    0f,  10f,  0f,    0f,  10f,  0f,    0f,  12f,  0f,    6f, 0.01f,  0.00f, 0f,  0.00f,  0.06f, 0.05f, 0.15f),
            // t=0.14: left hooks far collar and spins chest toward attacker; knife drops low to thrust upward
            K(0.14f,  0.18f, -0.22f, 0.30f, -0.24f, 0.36f, 0.90f, -12f,  1.00f,  0.09f, 0.13f, 0.02f,   9f,  14f, -2f,  3f, -5f, -2f,  -0.01f, -0.06f, 0.08f,  -0.010f, -0.016f,  0.016f,  2.8f,  1.8f, -1.8f,   -8f,  28f,  8f,   -6f,  24f,  8f,   -8f,  30f, 10f,   38f, 0.06f,  0.04f, 0f, -0.08f,  0.24f, 0.25f, 0.50f),
            // t=0.30: right drives steeply upward under sternum/ribs
            K(0.30f,  0.05f, -0.08f, 0.55f, -0.14f, 0.42f, 0.90f,  16f,  1.00f,  0.09f, 0.13f, 0.02f,  14f, -20f,  4f,  5f,  7f,  3f,   0.01f, -0.07f, 0.10f,   0.014f, -0.014f,  0.030f,  3.2f, -3.0f,  2.6f,  -18f,  34f, 10f,  -16f,  28f, 12f,  -20f,  34f, 14f,   48f, 0.10f,  0.05f, 0f, -0.10f,  0.42f, 0.50f, 0.85f),
            // t=0.48: torques 42 deg deep in ribs; victim gasps and doubles up
            K(0.48f,  0.02f, -0.07f, 0.53f, -0.10f, 0.36f, 0.93f,  42f,  1.00f,  0.09f, 0.13f, 0.02f,  16f, -24f,  5f,  6f,  8f,  4f,   0.01f, -0.08f, 0.10f,   0.016f, -0.016f,  0.030f,  3.8f, -3.6f,  3.2f,   12f,  36f, 14f,  -14f,  30f, 14f,  -18f,  36f, 16f,   52f, 0.16f,  0.06f, 0f, -0.11f,  0.60f, 0.65f, 0.94f),
            // t=0.68: blade rips down-right out of chest; victim folds sideways
            K(0.68f,  0.19f, -0.19f, 0.32f, -0.40f, 0.24f, 0.88f,   8f,  1.00f,  0.09f, 0.13f, 0.02f,  10f,   8f, -2f,  3f, -2f, -2f,   0.00f, -0.06f, 0.04f,  -0.010f, -0.014f,  0.006f,  2.8f,  2.0f, -2.0f,   18f,  28f, 18f,    6f,  24f, 16f,   10f,  28f, 18f,   56f, 0.26f,  0.06f, 0f, -0.03f,  0.78f, 0.50f, 0.78f),
            // t=0.89: release into ragdoll with left-back push
            K(0.89f,  0.16f, -0.18f, 0.29f, -0.54f, 0.45f, 0.71f,   0f,  0.15f,  0.09f, 0.13f, 0.02f,   4f,  -3f,  0f,  1f,  1f,  0f,   0.00f, -0.02f, 0.00f,   0.000f, -0.004f, -0.003f,  0.9f, -0.5f,  0.4f,   22f,  22f, 20f,   14f,  18f, 16f,   18f,  22f, 18f,   60f, 0.35f,  0.08f, 0f,  0.14f,  0.94f, 0.25f, 0.35f),
            // t=1.05: attacker returns to knife ready
            K(1.05f,  0.135f, -0.135f, 0.32f, -0.65f, 0.65f, 0.40f, 0f,  0.00f,  0.09f, 0.13f, 0.02f,   0f,   0f,  0f,  0f,  0f,  0f,   0.00f,  0.00f, 0.00f,   0.000f,  0.000f,  0.000f,  0.0f,  0.0f,  0.0f,   22f,  22f, 20f,   14f,  18f, 16f,   18f,  22f, 18f,   60f, 0.36f,  0.08f, 0f,  0.16f,  0.96f, 0.20f, 0.15f),
        };

        // ==================================================================
        // 4: FrontOffGuardCheck — Front off-guard, Standing/Crouched, 1.02 s, Collar anchor
        // Left hand jams straight into the distracted victim's chest rig/collar to pin him off balance;
        // right slams deep into the lower chest, twists 45 deg, rips out and shoves him back.
        // ==================================================================
        private static readonly PoseKey[] FrontOffGuardCheckKeys =
        {
            // t=0.00: contact on caught-off-guard target; left palm shoots straight into collar
            K(0.00f,  0.08f, -0.10f, 0.44f, -0.12f, 0.26f, 0.96f,   0f,  0.30f,  0.02f, 0.14f, 0.10f,   6f,  -8f,  0f,  2f,  3f,  0f,   0.00f, -0.02f, 0.04f,   0.000f, -0.006f,  0.012f,  1.2f, -0.8f,  0.8f,   -6f,   0f,  0f,   -4f,   0f,  0f,   -6f,   0f,  0f,    0f, 0.01f,  0.00f, 0f,  0.00f,  0.06f, 0.15f, 0.15f),
            // t=0.14: left jams victim back on heels; right coils tight by ribs
            K(0.14f,  0.20f, -0.14f, 0.28f, -0.18f, 0.16f, 0.97f, -12f,  1.00f,  0.02f, 0.14f, 0.10f,  10f,  16f, -2f,  4f, -5f, -2f,   0.00f, -0.05f, 0.09f,  -0.012f, -0.014f,  0.020f,  2.8f,  2.0f, -1.8f,  -18f,  -8f, -4f,  -12f,  -6f, -4f,  -18f,  -8f, -6f,   -6f, 0.05f,  0.00f, 0f,  0.05f,  0.22f, 0.55f, 0.45f),
            // t=0.28: right plunges straight and hard into center-right chest
            K(0.28f,  0.06f, -0.11f, 0.56f, -0.14f, 0.14f, 0.98f,  16f,  1.00f,  0.02f, 0.14f, 0.10f,  16f, -22f,  4f,  6f,  7f,  3f,   0.01f, -0.07f, 0.11f,   0.014f, -0.018f,  0.032f,  4.8f, -3.2f,  2.8f,  -22f,  10f,  6f,  -18f,   8f,  6f,  -24f,  12f,  8f,  -12f, 0.10f,  0.00f, 0f,  0.02f,  0.40f, 0.85f, 0.72f),
            // t=0.46: brutal 45 deg twist holding collar rigid
            K(0.46f,  0.03f, -0.10f, 0.54f, -0.08f, 0.22f, 0.97f,  45f,  1.00f,  0.02f, 0.14f, 0.10f,  17f, -26f,  5f,  7f,  8f,  4f,   0.01f, -0.08f, 0.11f,   0.016f, -0.020f,  0.032f,  5.4f, -3.8f,  3.4f,  -26f,  16f, 10f,  -22f,  14f, 10f,  -28f,  18f, 12f,  -16f, 0.16f, -0.02f, 0f, -0.02f,  0.58f, 0.95f, 0.85f),
            // t=0.66: rips blade out backward and starts pushing chest away
            K(0.66f,  0.18f, -0.13f, 0.31f, -0.44f, 0.30f, 0.85f,  10f,  1.00f,  0.02f, 0.14f, 0.10f,  10f,   8f, -2f,  3f, -3f, -2f,   0.00f, -0.05f, 0.05f,  -0.012f, -0.012f,  0.006f,  2.4f,  2.0f, -2.0f,   -6f,  18f, 12f,   -8f,  16f, 12f,  -10f,  20f, 14f,  -18f, 0.24f, -0.02f, 0f,  0.10f,  0.76f, 0.72f, 0.62f),
            // t=0.86: hard shove releases victim backwards into ragdoll
            K(0.86f,  0.15f, -0.17f, 0.29f, -0.56f, 0.48f, 0.67f,   0f,  0.15f,  0.02f, 0.14f, 0.10f,   4f,  -4f,  0f,  1f,  1f,  0f,   0.00f, -0.02f, 0.00f,   0.000f, -0.004f, -0.004f,  0.8f, -0.5f,  0.4f,  -18f,  22f, 14f,  -12f,  18f, 14f,  -16f,  22f, 16f,  -20f, 0.32f, -0.02f, 0f,  0.22f,  0.92f, 0.30f, 0.28f),
            // t=1.02: attacker settles back
            K(1.02f,  0.135f, -0.135f, 0.32f, -0.65f, 0.65f, 0.40f, 0f,  0.00f,  0.02f, 0.14f, 0.10f,   0f,   0f,  0f,  0f,  0f,  0f,   0.00f,  0.00f, 0.00f,   0.000f,  0.000f,  0.000f,  0.0f,  0.0f,  0.0f,  -18f,  22f, 14f,  -12f,  18f, 14f,  -16f,  22f, 16f,  -20f, 0.34f, -0.02f, 0f,  0.24f,  0.95f, 0.20f, 0.15f),
        };

        // ==================================================================
        // 5: LowDropFinish — Crouched / Prone victim, 0.96 s, Helmet/Nape anchor
        // Attacker drops hips low, left hand pins victim's helmet/nape down,
        // right slams steep downward into upper back/shoulder blade, twists 35 deg, rips upward.
        // ==================================================================
        private static readonly PoseKey[] LowDropFinishKeys =
        {
            // t=0.00: contact lunge downward; left hand dives onto helmet/nape
            K(0.00f,  0.09f, -0.16f, 0.42f, -0.18f, -0.35f, 0.92f,  0f,  0.35f,  0.00f, 0.10f, -0.06f,  10f,  -8f,  0f,  4f,  3f,  0f,   0.00f, -0.12f, 0.04f,   0.000f, -0.018f,  0.012f,  3.2f, -0.8f,  0.8f,    8f,   0f,  0f,    6f,   0f,  0f,    8f,   0f,  0f,    0f, 0.02f,  0.00f, 0f,  0.00f,  0.15f, 0.10f, 0.10f),
            // t=0.14: left slams head down and pins it; right raises high for downward plunge
            K(0.14f,  0.20f, -0.02f, 0.30f, -0.18f, -0.58f, 0.79f, -12f, 1.00f,  0.00f, 0.10f, -0.06f,  16f,  14f, -2f,  6f, -4f, -2f,   0.00f, -0.22f, 0.08f,  -0.010f, -0.026f,  0.018f,  5.0f,  1.6f, -1.8f,   20f,  -8f, -4f,   18f,  -6f, -4f,   22f,  -8f, -6f,   -6f, 0.08f,  0.00f, 0f, -0.04f,  0.38f, 0.45f, 0.35f),
            // t=0.29: blade slams steeply down into upper back/shoulder blade
            K(0.29f,  0.06f, -0.24f, 0.52f, -0.14f, -0.68f, 0.72f,  14f, 1.00f,  0.00f, 0.10f, -0.06f,  22f, -20f,  4f,  7f,  6f,  3f,   0.01f, -0.28f, 0.10f,   0.012f, -0.032f,  0.028f,  6.8f, -2.6f,  2.6f,   26f,  10f,  6f,   24f,   8f,  6f,   28f,  10f,  8f,  -10f, 0.14f,  0.00f, 0f, -0.06f,  0.58f, 0.75f, 0.60f),
            // t=0.46: twists 35 deg holding victim pinned down
            K(0.46f,  0.04f, -0.25f, 0.50f, -0.10f, -0.62f, 0.78f,  35f, 1.00f,  0.00f, 0.10f, -0.06f,  24f, -24f,  5f,  7f,  7f,  4f,   0.01f, -0.28f, 0.10f,   0.014f, -0.034f,  0.028f,  7.2f, -3.2f,  3.2f,   30f,  14f, 10f,   26f,  12f,  8f,   32f,  14f, 10f,  -14f, 0.18f,  0.00f, 0f, -0.06f,  0.72f, 0.88f, 0.72f),
            // t=0.64: rips knife sharply up and back clear
            K(0.64f,  0.18f, -0.12f, 0.34f, -0.40f,  0.18f, 0.90f,   6f, 1.00f,  0.00f, 0.10f, -0.06f,  14f,   6f, -2f,  4f, -2f, -2f,   0.00f, -0.20f, 0.04f,  -0.010f, -0.022f,  0.008f,  4.0f,  1.8f, -1.8f,   24f,  16f, 12f,   20f,  14f, 10f,   26f,  16f, 12f,  -18f, 0.24f,  0.00f, 0f,  0.00f,  0.86f, 0.65f, 0.50f),
            // t=0.82: lets go of head — victim collapses flat
            K(0.82f,  0.15f, -0.17f, 0.30f, -0.54f,  0.44f, 0.71f,   0f, 0.16f,  0.00f, 0.10f, -0.06f,   6f,  -3f,  0f,  2f,  1f,  0f,   0.00f, -0.08f, 0.00f,   0.000f, -0.010f, -0.002f,  1.8f, -0.6f,  0.5f,   32f,  18f, 14f,   26f,  16f, 12f,   34f,  18f, 14f,  -20f, 0.30f,  0.00f, 0f,  0.04f,  0.96f, 0.25f, 0.20f),
            // t=0.96: attacker rises back to knife ready
            K(0.96f,  0.135f, -0.135f, 0.32f, -0.65f, 0.65f, 0.40f, 0f, 0.00f,  0.00f, 0.10f, -0.06f,   0f,   0f,  0f,  0f,  0f,  0f,   0.00f,  0.00f, 0.00f,   0.000f,  0.000f,  0.000f,  0.0f,  0.0f,  0.0f,   32f,  18f, 14f,   26f,  16f, 12f,   34f,  18f, 14f,  -20f, 0.32f,  0.00f, 0f,  0.04f,  0.96f, 0.15f, 0.15f),
        };

        // ==================================================================
        // 6: ProneRollOver — Prone victim, any side, 1.08 s, Collar anchor
        // Attacker drops low beside the lying victim, left hand hooks collar/shoulder pulling torso slightly up,
        // right plunges into ribs/side, twists 40 deg, rips out and drops him flat into ragdoll.
        // ==================================================================
        private static readonly PoseKey[] ProneRollOverKeys =
        {
            // t=0.00: contact while crouching down beside lying victim; left reaches for collar/shoulder
            K(0.00f,  0.08f, -0.18f, 0.44f, -0.16f, -0.42f, 0.89f,  0f,  0.30f, -0.12f, 0.10f,  0.02f,  14f,  -8f,  0f,  5f,  3f,  0f,   0.00f, -0.14f, 0.04f,   0.000f, -0.018f,  0.010f,  3.8f, -0.8f,  0.8f,    0f,   0f,  0f,    0f,   0f,  0f,    0f,   0f,  0f,    0f, 0.00f,  0.00f,  0.00f, 0.00f,  0.00f, 0.10f, 0.05f),
            // t=0.18: left yanks shoulder up slightly, rolling upper torso toward attacker; knife cocks high
            K(0.18f,  0.22f, -0.04f, 0.30f, -0.22f, -0.60f, 0.77f, -14f, 1.00f, -0.12f, 0.10f,  0.02f,  20f,  16f, -3f,  6f, -5f, -2f,  -0.02f, -0.28f, 0.08f,  -0.012f, -0.028f,  0.016f,  5.8f,  2.0f, -2.0f,  -10f, -16f, -18f, -10f, -14f, -10f, -14f, -18f, -12f,  -14f, 0.00f,  0.00f,  0.08f, -0.04f, 0.05f, 0.45f, 0.25f),
            // t=0.36: knife slams steep downward into side/ribs
            K(0.36f,  0.05f, -0.28f, 0.54f, -0.12f, -0.74f, 0.66f,  16f, 1.00f, -0.12f, 0.10f,  0.02f,  26f, -22f,  4f,  7f,  6f,  3f,   0.01f, -0.34f, 0.10f,   0.012f, -0.036f,  0.028f,  7.4f, -2.8f,  2.6f,  -16f, -20f, -24f, -14f, -18f, -14f, -18f, -22f, -16f,  -18f, 0.00f,  0.00f,  0.10f, -0.06f, 0.10f, 0.78f, 0.52f),
            // t=0.54: twists 40 deg deep in ribs while victim arches off floor slightly
            K(0.54f,  0.03f, -0.28f, 0.52f, -0.08f, -0.68f, 0.73f,  40f, 1.00f, -0.12f, 0.10f,  0.02f,  26f, -26f,  5f,  7f,  7f,  4f,   0.01f, -0.34f, 0.10f,   0.014f, -0.036f,  0.028f,  7.6f, -3.4f,  3.2f,  -20f, -22f, -26f, -16f, -20f, -16f, -22f, -24f, -18f,  -20f, 0.00f,  0.00f,  0.12f, -0.06f, 0.15f, 0.90f, 0.65f),
            // t=0.74: rips knife sharply up clear of body
            K(0.74f,  0.19f, -0.14f, 0.34f, -0.42f,  0.12f, 0.90f,   8f, 1.00f, -0.12f, 0.10f,  0.02f,  16f,   8f, -2f,  4f, -2f, -2f,   0.00f, -0.24f, 0.04f,  -0.010f, -0.024f,  0.008f,  4.4f,  2.0f, -2.0f,  -10f, -18f, -18f,  -8f, -16f, -12f, -10f, -18f, -14f,  -22f, 0.00f,  0.00f,  0.04f,  0.00f, 0.10f, 0.65f, 0.45f),
            // t=0.92: left lets go and victim slumps flat into ragdoll
            K(0.92f,  0.15f, -0.17f, 0.30f, -0.56f,  0.46f, 0.69f,   0f, 0.15f, -0.12f, 0.10f,  0.02f,   6f,  -3f,  0f,  2f,  1f,  0f,   0.00f, -0.10f, 0.00f,   0.000f, -0.010f, -0.002f,  1.8f, -0.5f,  0.4f,    0f,  -8f,  -6f,   0f,  -8f,  -4f,   0f,  -8f,  -6f,  -22f, 0.00f,  0.00f,  0.00f,  0.02f, 0.00f, 0.25f, 0.20f),
            // t=1.08: attacker back to ready
            K(1.08f,  0.135f, -0.135f, 0.32f, -0.65f, 0.65f, 0.40f, 0f, 0.00f, -0.12f, 0.10f,  0.02f,   0f,   0f,  0f,  0f,  0f,  0f,   0.00f,  0.00f, 0.00f,   0.000f,  0.000f,  0.000f,  0.0f,  0.0f,  0.0f,    0f,  -8f,  -6f,   0f,  -8f,  -4f,   0f,  -8f,  -6f,  -22f, 0.00f,  0.00f,  0.00f,  0.02f, 0.00f, 0.15f, 0.15f),
        };

        public static readonly ExecutionDef[] All =
        {
            new ExecutionDef
            {
                id = 0, name = "BehindCollarDrive",
                preferredApproach = ExecutionApproach.Behind, preferredStance = VictimStanceKind.Standing,
                anchorBone = ExecutionAnchorBone.Collar,
                duration = 1.10f, releaseAt = 0.94f, grabAt = 0.12f, chokeAt = 0.24f, entryAt = 0.28f, twistAt = 0.44f, pullOutAt = 0.64f,
                idealDistance = 0.60f, releasePushLocal = new Vector3(-0.75f, 0.0f, 1.35f),
                keys = BehindCollarDriveKeys
            },
            new ExecutionDef
            {
                id = 1, name = "BehindChinPull",
                preferredApproach = ExecutionApproach.Behind, preferredStance = VictimStanceKind.Standing,
                anchorBone = ExecutionAnchorBone.Helmet,
                duration = 1.18f, releaseAt = 1.00f, grabAt = 0.14f, chokeAt = 0.26f, entryAt = 0.32f, twistAt = 0.50f, pullOutAt = 0.72f,
                idealDistance = 0.58f, releasePushLocal = new Vector3(0.85f, 0.0f, 0.95f),
                keys = BehindChinPullKeys
            },
            new ExecutionDef
            {
                id = 2, name = "LeftFlankTurn",
                preferredApproach = ExecutionApproach.Left, preferredStance = VictimStanceKind.Standing,
                anchorBone = ExecutionAnchorBone.Helmet,
                duration = 1.05f, releaseAt = 0.89f, grabAt = 0.12f, chokeAt = 0.24f, entryAt = 0.28f, twistAt = 0.45f, pullOutAt = 0.66f,
                idealDistance = 0.60f, releasePushLocal = new Vector3(0.95f, 0.0f, 1.10f),
                keys = LeftFlankTurnKeys
            },
            new ExecutionDef
            {
                id = 3, name = "RightFlankHook",
                preferredApproach = ExecutionApproach.Right, preferredStance = VictimStanceKind.Standing,
                anchorBone = ExecutionAnchorBone.Collar,
                duration = 1.05f, releaseAt = 0.89f, grabAt = 0.12f, chokeAt = 0.24f, entryAt = 0.28f, twistAt = 0.45f, pullOutAt = 0.66f,
                idealDistance = 0.60f, releasePushLocal = new Vector3(-0.95f, 0.0f, 1.10f),
                keys = RightFlankHookKeys
            },
            new ExecutionDef
            {
                id = 4, name = "FrontOffGuardCheck",
                preferredApproach = ExecutionApproach.Front, preferredStance = VictimStanceKind.Standing,
                anchorBone = ExecutionAnchorBone.Collar,
                duration = 1.02f, releaseAt = 0.86f, grabAt = 0.12f, chokeAt = 0.22f, entryAt = 0.26f, twistAt = 0.44f, pullOutAt = 0.64f,
                idealDistance = 0.62f, releasePushLocal = new Vector3(0.15f, 0.0f, 1.75f),
                keys = FrontOffGuardCheckKeys
            },
            new ExecutionDef
            {
                id = 5, name = "LowDropFinish",
                preferredApproach = ExecutionApproach.Behind, preferredStance = VictimStanceKind.Crouched,
                anchorBone = ExecutionAnchorBone.Helmet,
                duration = 0.96f, releaseAt = 0.82f, grabAt = 0.12f, chokeAt = 0.22f, entryAt = 0.27f, twistAt = 0.44f, pullOutAt = 0.62f,
                idealDistance = 0.60f, releasePushLocal = new Vector3(0.30f, -0.25f, 0.95f),
                keys = LowDropFinishKeys
            },
            new ExecutionDef
            {
                id = 6, name = "ProneRollOver",
                preferredApproach = ExecutionApproach.Behind, preferredStance = VictimStanceKind.Prone,
                anchorBone = ExecutionAnchorBone.Collar,
                duration = 1.08f, releaseAt = 0.92f, grabAt = 0.16f, chokeAt = 0.28f, entryAt = 0.34f, twistAt = 0.52f, pullOutAt = 0.72f,
                idealDistance = 0.78f, releasePushLocal = new Vector3(0.0f, -0.20f, 0.45f),
                keys = ProneRollOverKeys
            },
        };

        // Pre-allocated candidate pools per (approach, stance) — always >= 2 entries so never same twice running.
        private static readonly byte[] StandBehind = { 0, 1 };
        private static readonly byte[] StandLeft = { 2, 1 };
        private static readonly byte[] StandRight = { 3, 0 };
        private static readonly byte[] StandFront = { 4, 3 };
        private static readonly byte[] CrouchBehind = { 5, 0 };
        private static readonly byte[] CrouchLeft = { 5, 2 };
        private static readonly byte[] CrouchRight = { 5, 3 };
        private static readonly byte[] CrouchFront = { 5, 4 };
        private static readonly byte[] ProneAny = { 6, 5 };

        public static ExecutionDef Get(byte id) => All[id < All.Length ? id : 0];

        /// <summary>Deterministic LCG selection by approach, victim stance and seed; never repeats <paramref name="lastId"/>.</summary>
        public static byte Pick(ExecutionApproach approach, VictimStanceKind stance, int lastId, uint seed)
        {
            byte[] pool;
            if (stance == VictimStanceKind.Prone) pool = ProneAny;
            else if (stance == VictimStanceKind.Crouched)
            {
                pool = approach switch
                {
                    ExecutionApproach.Left => CrouchLeft,
                    ExecutionApproach.Right => CrouchRight,
                    ExecutionApproach.Front => CrouchFront,
                    _ => CrouchBehind,
                };
            }
            else
            {
                pool = approach switch
                {
                    ExecutionApproach.Left => StandLeft,
                    ExecutionApproach.Right => StandRight,
                    ExecutionApproach.Front => StandFront,
                    _ => StandBehind,
                };
            }

            unchecked
            {
                uint s = seed == 0u ? 0x6D2B79F5u : seed;
                s = s * 1664525u + 1013904223u;
                int idx = (int)((s >> 8) % (uint)pool.Length);
                if (pool.Length > 1 && pool[idx] == lastId) idx = (idx + 1) % pool.Length;
                return pool[idx];
            }
        }
    }
}
