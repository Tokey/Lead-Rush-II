using LR2.Core;
using UnityEngine;

namespace LR2.Weapons
{
    /// <summary>
    /// B273 (user 12-16: "have slight bullet drop, like bf6... our maps are small so the effect should be tiny"): the path of one
    /// round. A hit is still instant; only the line it is searched along is not straight any more.
    /// <para>
    /// Real gravity, a muzzle speed per gun that is about a third below the real one (as shooters of this kind have it), and a
    /// little drag. The sights are set to <c>zeroDistance</c>: the round starts on the sight line, is a hair above it up to there
    /// and falls away behind it. For a rifle (530 m/s, 50 m): 1.3 cm high at 25 m, 1.3 cm low at 60 m, 4 cm at 75 m, 12 cm at
    /// 100 m, 40 cm at 150 m. So nothing changes where fights on these maps happen, and a far head wants a little holdover.
    /// </para>
    /// Every shooter has the same path, bots too. Scripted runs keep the straight line, so that their numbers stay comparable
    /// (<c>-lr2BulletDrop</c> switches it on there).
    /// </summary>
    public readonly struct BulletPath
    {
        public const float Gravity = 9.81f;
        /// <summary>The round loses speed as if its travel time grew by x / (2 * DragLength).</summary>
        private const float DragLength = 420f;
        /// <summary>Length of the straight pieces the path is searched in. A piece is never more than 2 mm beside the curve.</summary>
        public const float Step = 20f;
        private const float SuppressedSpeed = 0.82f, SoundSpeed = 343f;
        /// <summary>A suppressor slows the round down, but not one that is slower than sound anyway: the pistol (270 m/s) shoots to
        /// the same place with and without it (12-22, its suppressor is on from the start now; 221 m/s would fall 5 cm more at 50 m).</summary>
        public static bool SlowedBySuppressor(WeaponDefinition def) => def == null || def.muzzleVelocity > SoundSpeed;

        private readonly float _speed;
        private readonly float _slope;

        private static int _on = -1;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics() => _on = -1;

        public static bool Enabled
        {
            get
            {
                if (_on < 0) _on = (!LR2RunFlags.IsAutomatedRun || LR2RunFlags.HasFlag("-lr2BulletDrop")) && !LR2RunFlags.HasFlag("-lr2NoBulletDrop") ? 1 : 0;
                return _on == 1;
            }
        }

        private BulletPath(float speed, float zero)
        {
            _speed = speed;
            _slope = zero > 1f ? Fall(zero, speed) / zero : 0f;
        }

        public static BulletPath For(WeaponDefinition def, bool suppressed)
        {
            if (!Enabled || def == null || def.muzzleVelocity < 50f) return default;
            return new BulletPath(def.muzzleVelocity * (suppressed && SlowedBySuppressor(def) ? SuppressedSpeed : 1f), def.zeroDistance);
        }

        public bool Straight => _speed <= 0f;
        /// <summary>Muzzle speed in m/s, 0 for a straight line.</summary>
        public float Speed => _speed;

        private static float Fall(float x, float speed)
        {
            float t = x / speed * (1f + x * LR2World.AirDensity / (2f * DragLength));
            return 0.5f * LR2World.Gravity * t * t;
        }

        /// <summary>Metres above the sight line after x metres (negative = below).</summary>
        public float Rise(float x) => _speed <= 0f ? 0f : _slope * x - Fall(x, _speed);

        public Vector3 At(Vector3 origin, Vector3 direction, float x) => origin + direction * x + Vector3.up * Rise(x);

        /// <summary>How far the path lies above the straight line between its start and its end (for what is drawn between the muzzle and the hit).</summary>
        public float Bow(float x, float end)
        {
            if (_speed <= 0f || end < 1f) return 0f;
            return Rise(x) - Rise(end) * (x / end);
        }
    }
}
