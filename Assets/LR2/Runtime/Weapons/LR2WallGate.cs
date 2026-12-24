using LR2.Characters;
using LR2.Core;
using UnityEngine;

namespace LR2.Weapons
{
    /// <summary>
    /// B354 follow-on: a soldier who leans on a wall he faces can neither fire nor raise the sight. One for each soldier; the same
    /// code on server and client, from a ray that does not depend on animation. SoldierController steps it every frame of a living
    /// soldier, before it decides on fire and aim, and leaves out the knife.
    /// </summary>
    public sealed class LR2WallGate
    {
        public bool Blocked { get; private set; }

        // metres from the middle of the body for a gun as long as the MK18 (leaning on a wall is 0.43), and what more lets go
        private const float At = 0.45f, LetGo = 0.10f, Rifle = 0.52f;
        private const float LeanOut = 0.25f;                                  // metres the lean brings the eye aside
        private const float StandEye = 1.6f, CrouchEye = 1.05f, ProneEye = 0.35f;

        /// <param name="lean">-1 to the left, 1 to the right</param>
        public void Step(SoldierController soldier, float lean)
        {
            var gun = soldier.ActiveFirearm;
            // a replayed soldier does what was recorded, also in logs from before this rule
            if (!LR2MoveRules.WallBlock || gun == null || soldier.IsDead || soldier.ReplayPoseBypass) { Blocked = false; return; }
            // the eye by the stance, not the camera: server and client must find the same
            Vector3 eye = soldier.transform.position;
            eye.y += soldier.IsProning ? ProneEye : soldier.IsCrouching ? CrouchEye : StandEye;
            // the bare muzzle: the server does not know what the client has screwed on
            float length = gun.transform.InverseTransformPoint(gun.BareMuzzlePosition).z;
            float block = At * Mathf.Clamp(length / Rifle, 0.8f, 1.35f);
            float reach = Blocked ? block + LetGo : block;
            // only an upright surface: not the floor he looks down on, nor the top of a crate
            Blocked = Upright(eye, soldier.AimDirection, reach);
            // leaning out past the edge of his cover he sees and shoots beside it
            if (Blocked && Mathf.Abs(lean) > 0.5f)
                Blocked = Upright(eye + Quaternion.Euler(0f, soldier.Yaw, 0f) * new Vector3(lean > 0f ? LeanOut : -LeanOut, 0f, 0f), soldier.AimDirection, reach);
        }

        private static bool Upright(Vector3 eye, Vector3 aim, float reach) =>
            Physics.Raycast(eye, aim, out var wall, reach, LR2Layers.EnvironmentMask, QueryTriggerInteraction.Ignore) && Mathf.Abs(wall.normal.y) < 0.5f;

        public void Clear() => Blocked = false;
    }
}
