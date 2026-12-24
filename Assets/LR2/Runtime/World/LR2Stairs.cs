using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace LR2.World
{
    /// <summary>
    /// B354 follow-on: where the steps of the stairs are. A flight is drawn as steps without colliders, and soldiers walk on a smooth
    /// invisible ramp (an object named <c>RampCollider</c>, LR2MapBuilder.Stairs). From that box the flight is built again here with
    /// the builder's own numbers, so feet can stand on treads without new data in the scenes. Found on first use in a scene; a
    /// flight that was destroyed, switched off or has moved no longer counts. A map has few flights, so they are searched in a row.
    /// </summary>
    public static class LR2Stairs
    {
        private const string RampName = "RampCollider";
        private const float StepRise = 0.18f;   // the builder's aim for one step
        private const float NearRamp = 0.6f;    // TryTread: metres a point may be above or below the line of the flight

        private struct Flight
        {
            public BoxCollider box;
            public Vector3 at;                  // of the box when it was read
            public Quaternion turn;
            public Vector3 bottom, dir, side;   // foot of the flight, up it (level) and to its right (level)
            public float rise, run, width;
            public int steps;
            public Vector3 top, normal;         // a point and the normal of the upper face of the ramp
        }

        private static readonly List<Flight> Flights = new List<Flight>(32);
        private static bool s_read;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void Reset()
        {
            Forget();
            SceneManager.sceneLoaded -= OnLoaded;
            SceneManager.sceneUnloaded -= OnUnloaded;
            SceneManager.sceneLoaded += OnLoaded;
            SceneManager.sceneUnloaded += OnUnloaded;
        }

        private static void OnLoaded(Scene scene, LoadSceneMode mode) => Forget();
        private static void OnUnloaded(Scene scene) => Forget();

        /// <summary>The flights are read again at the next question.</summary>
        public static void Forget()
        {
            s_read = false;
            Flights.Clear();
        }

        /// <summary>Flights found in the loaded scenes.</summary>
        public static int Count
        {
            get { Read(); return Flights.Count; }
        }

        /// <summary>One flight, for checks and films: its foot, the level way up it, its height, level length and width, the number
        /// of steps and the name of the stairs. False when it no longer stands.</summary>
        public static bool TryGetFlight(int i, out Vector3 bottom, out Vector3 dir, out float rise, out float run, out float width, out int steps, out string name)
        {
            Read();
            bottom = dir = default; rise = run = width = 0f; steps = 0; name = null;
            if (i < 0 || i >= Flights.Count || !Stands(Flights[i])) return false;
            var f = Flights[i];
            bottom = f.bottom; dir = f.dir; rise = f.rise; run = f.run; width = f.width; steps = f.steps;
            var parent = f.box.transform.parent;
            name = parent != null ? parent.name : f.box.name;
            return true;
        }

        /// <summary>The flight a soldier is walking: over its ramp, or so close to an end of it that his feet reach it. The capsule
        /// rides above the line of the steps' noses (the ramp's box and its own round foot) and begins to climb before the first one.</summary>
        public static bool TryFlight(Vector3 feet, out Vector3 bottom, out Vector3 dir, out float rise, out float run, out int steps)
        {
            Read();
            bottom = dir = default; rise = run = 0f; steps = 0;
            for (int i = 0; i < Flights.Count; i++)
            {
                var f = Flights[i];
                Vector3 to = feet - f.bottom;
                float s = to.x * f.dir.x + to.z * f.dir.z;
                if (s < -0.6f || s > f.run + 0.6f || Mathf.Abs(to.x * f.side.x + to.z * f.side.z) > f.width * 0.5f) continue;
                if (Mathf.Abs(to.y - Mathf.Clamp(s * f.rise / f.run + 0.17f, 0f, f.rise)) > 0.35f || !Stands(f)) continue;
                bottom = f.bottom; dir = f.dir; rise = f.rise; run = f.run; steps = f.steps;
                return true;
            }
            return false;
        }

        /// <summary>The tread under (or over) a point on a flight.</summary>
        /// <param name="top">height of that tread's top</param>
        /// <param name="treadCentreS">metres from the point to the middle of the tread, along <paramref name="dir"/>: add <c>dir * treadCentreS</c></param>
        /// <param name="dir">level direction up the flight</param>
        /// <param name="riser">height of one step</param>
        /// <param name="tread">depth of one step</param>
        public static bool TryTread(Vector3 p, out float top, out float treadCentreS, out Vector3 dir, out float riser, out float tread)
        {
            Read();
            top = treadCentreS = riser = tread = 0f;
            dir = default;
            int best = -1;
            float bestOff = NearRamp, bestS = 0f;
            for (int i = 0; i < Flights.Count; i++)
            {
                var f = Flights[i];
                Vector3 to = p - f.bottom;
                float s = to.x * f.dir.x + to.z * f.dir.z;
                if (s < 0f || s > f.run || Mathf.Abs(to.x * f.side.x + to.z * f.side.z) > f.width * 0.5f) continue;
                float off = Mathf.Abs(to.y - f.rise * (s / f.run));
                if (off >= bestOff || !Stands(f)) continue;
                best = i; bestOff = off; bestS = s;
            }
            if (best < 0) return false;
            var at = Flights[best];
            tread = at.run / at.steps;
            riser = at.rise / at.steps;
            int step = Mathf.Clamp(Mathf.FloorToInt(bestS / tread), 0, at.steps - 1);
            top = at.bottom.y + (step + 1) * riser;
            treadCentreS = (step + 0.5f) * tread - bestS;
            dir = at.dir;
            return true;
        }

        /// <summary>Are these feet on a stair: inside the ramp's footprint and within 0.3 m of its upper face.</summary>
        public static bool On(Vector3 feet, out float slopeDeg)
        {
            Read();
            slopeDeg = 0f;
            for (int i = 0; i < Flights.Count; i++)
            {
                var f = Flights[i];
                Vector3 to = feet - f.bottom;
                float s = to.x * f.dir.x + to.z * f.dir.z;
                // the ramp's box runs 10 cm past both ends
                if (s < -0.1f || s > f.run + 0.1f || Mathf.Abs(to.x * f.side.x + to.z * f.side.z) > f.width * 0.5f) continue;
                Vector3 over = feet - f.top;
                float surface = f.top.y - (f.normal.x * over.x + f.normal.z * over.z) / f.normal.y;
                if (Mathf.Abs(feet.y - surface) > 0.3f || !Stands(f)) continue;
                slopeDeg = Mathf.Atan2(f.rise, f.run) * Mathf.Rad2Deg;
                return true;
            }
            return false;
        }

        private static bool Stands(in Flight f)
        {
            if (f.box == null || !f.box.enabled || !f.box.gameObject.activeInHierarchy) return false;
            f.box.transform.GetPositionAndRotation(out Vector3 at, out Quaternion turn);
            return (at - f.at).sqrMagnitude < 0.0025f && Quaternion.Dot(turn, f.turn) is > 0.9999f or < -0.9999f;
        }

        private static void Read()
        {
            if (s_read) return;
            s_read = true;
            Flights.Clear();
            foreach (var box in Object.FindObjectsByType<BoxCollider>(FindObjectsInactive.Include))
            {
                if (box.name != RampName) continue;
                var t = box.transform;
                Vector3 size = Vector3.Scale(box.size, t.lossyScale), centre = t.TransformPoint(box.center), forward = t.forward;
                if (forward.y < 0f) forward = -forward;
                float len = size.z - 0.2f, level = new Vector2(forward.x, forward.z).magnitude;
                if (len <= 0f || level < 0.1f || forward.y < 0.05f) continue;   // flat or upright: not a flight
                var f = new Flight
                {
                    box = box,
                    rise = forward.y * len,
                    run = level * len,
                    width = Mathf.Abs(size.x),
                    bottom = centre - Vector3.up * 0.02f - forward * (len * 0.5f),
                    dir = new Vector3(forward.x / level, 0f, forward.z / level),
                    normal = t.up,
                    top = centre + t.up * (Mathf.Abs(size.y) * 0.5f),
                };
                f.side = new Vector3(f.dir.z, 0f, -f.dir.x);
                f.steps = Mathf.Max(2, Mathf.RoundToInt(f.rise / StepRise));
                t.GetPositionAndRotation(out f.at, out f.turn);
                Flights.Add(f);
            }
        }
    }
}
