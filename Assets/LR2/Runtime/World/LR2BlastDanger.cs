using UnityEngine;
using UnityEngine.AI;

namespace LR2.World
{
    /// <summary>
    /// B440: Lightweight fixed-capacity registry of imminent explosive hazards (hissing fuel barrels,
    /// rocketing gas bottles, burning great tank / tanker ship) so bots step clear before detonation.
    /// Zero allocations; <see cref="Active"/> is a single comparison when no hazard is armed.
    /// </summary>
    internal static class LR2BlastDanger
    {
        private const int MaxHazards = 16;

        private struct Hazard
        {
            public int id;
            public Vector3 pos;
            public float radius;
            public float until;
            public bool active;
        }

        private static readonly Hazard[] s_hazards = new Hazard[MaxHazards];
        private static int s_nextId = 1;
        private static int s_activeCount;
        private static float s_maxUntil = -1f;

        private static readonly float[] s_escapeAngles = { 0f, 60f, -60f, 110f, -110f, 180f };

        public static bool Active => s_activeCount > 0 && Time.time < s_maxUntil;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            Clear();
            s_nextId = 1;
        }

        public static void Clear()
        {
            for (int i = 0; i < MaxHazards; i++) s_hazards[i] = default;
            s_activeCount = 0;
            s_maxUntil = -1f;
        }

        public static int Register(Vector3 pos, float radius, float until)
        {
            float now = Time.time;
            int slot = -1;
            int oldest = 0;
            float oldestUntil = float.MaxValue;
            for (int i = 0; i < MaxHazards; i++)
            {
                if (!s_hazards[i].active || s_hazards[i].until <= now)
                {
                    if (s_hazards[i].active) s_activeCount = Mathf.Max(0, s_activeCount - 1);
                    s_hazards[i].active = false;
                    if (slot < 0) slot = i;
                    continue;
                }
                if (s_hazards[i].until < oldestUntil)
                {
                    oldestUntil = s_hazards[i].until;
                    oldest = i;
                }
            }
            if (slot < 0)
            {
                slot = oldest;
                if (s_hazards[slot].active) s_activeCount = Mathf.Max(0, s_activeCount - 1);
            }
            int id = s_nextId++;
            if (s_nextId <= 0) s_nextId = 1;
            s_hazards[slot] = new Hazard
            {
                id = id,
                pos = pos,
                radius = Mathf.Max(1f, radius),
                until = until,
                active = true
            };
            s_activeCount++;
            if (until > s_maxUntil) s_maxUntil = until;
            return id;
        }

        public static void UpdatePos(int id, Vector3 pos, float until)
        {
            if (id <= 0) return;
            for (int i = 0; i < MaxHazards; i++)
            {
                if (!s_hazards[i].active || s_hazards[i].id != id) continue;
                s_hazards[i].pos = pos;
                s_hazards[i].until = until;
                if (until > s_maxUntil) s_maxUntil = until;
                return;
            }
        }

        public static void Remove(int id)
        {
            if (id <= 0) return;
            for (int i = 0; i < MaxHazards; i++)
            {
                if (!s_hazards[i].active || s_hazards[i].id != id) continue;
                s_hazards[i].active = false;
                s_activeCount = Mathf.Max(0, s_activeCount - 1);
                return;
            }
        }

        /// <summary>Redirects a bot away from any active blast hazard; true if the destination changed.</summary>
        public static bool Leave(Vector3 at, ref bool hasDestination, ref Vector3 destination)
        {
            float now = Time.time;
            int alive = 0;
            float maxU = -1f;
            int worstIdx = -1;
            float worstDepth = 0f;

            for (int i = 0; i < MaxHazards; i++)
            {
                if (!s_hazards[i].active) continue;
                if (s_hazards[i].until <= now) { s_hazards[i].active = false; continue; }
                alive++;
                if (s_hazards[i].until > maxU) maxU = s_hazards[i].until;
                if (Mathf.Abs(at.y - s_hazards[i].pos.y) > 6.5f) continue;

                float dx = at.x - s_hazards[i].pos.x;
                float dz = at.z - s_hazards[i].pos.z;
                float d = Mathf.Sqrt(dx * dx + dz * dz);
                float depth = s_hazards[i].radius - d;
                if (depth > worstDepth)
                {
                    worstDepth = depth;
                    worstIdx = i;
                }
            }

            s_activeCount = alive;
            s_maxUntil = maxU;

            if (worstIdx >= 0)
            {
                Hazard h = s_hazards[worstIdx];
                Vector3 away = new Vector3(at.x - h.pos.x, 0f, at.z - h.pos.z);
                if (away.sqrMagnitude < 0.01f) away = Vector3.forward;
                else away.Normalize();

                float escapeDist = h.radius + 2.5f;
                for (int k = 0; k < s_escapeAngles.Length; k++)
                {
                    Vector3 dir = k == 0 ? away : Quaternion.AngleAxis(s_escapeAngles[k], Vector3.up) * away;
                    Vector3 probe = new Vector3(h.pos.x + dir.x * escapeDist, at.y, h.pos.z + dir.z * escapeDist);
                    if (NavMesh.SamplePosition(probe, out var hit, 2.5f, NavMesh.AllAreas))
                    {
                        hasDestination = true;
                        destination = hit.position;
                        return true;
                    }
                }
                hasDestination = true;
                destination = new Vector3(h.pos.x + away.x * escapeDist, at.y, h.pos.z + away.z * escapeDist);
                return true;
            }

            if (!hasDestination) return false;
            for (int i = 0; i < MaxHazards; i++)
            {
                if (!s_hazards[i].active) continue;
                Hazard h = s_hazards[i];
                if (Mathf.Abs(destination.y - h.pos.y) > 6.5f) continue;
                float dx = destination.x - h.pos.x;
                float dz = destination.z - h.pos.z;
                float dSq = dx * dx + dz * dz;
                if (dSq >= h.radius * h.radius) continue;
                float d = Mathf.Sqrt(dSq);
                Vector3 away = d > 0.05f ? new Vector3(dx / d, 0f, dz / d) : Vector3.forward;
                Vector3 rim = new Vector3(h.pos.x + away.x * (h.radius + 1.5f), destination.y, h.pos.z + away.z * (h.radius + 1.5f));
                if (NavMesh.SamplePosition(rim, out var near, 2.5f, NavMesh.AllAreas))
                    destination = near.position;
                else
                    destination = rim;
                return true;
            }
            return false;
        }
    }
}
