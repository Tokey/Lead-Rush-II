using System;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace LR2.World
{
    /// <summary>
    /// Large parts of a map (the desert's town and riverbed, the jungle's ruins) are shaped on other threads beside the rest of its build. What only the main thread may do
    /// (objects, colliders, materials, meshes) is handed to <see cref="Do"/>: noted down there and done in the same order in
    /// <see cref="Finish"/>. Called on the main thread, <see cref="Do"/> does it at once.
    /// </summary>
    internal static class LR2Later
    {
        [ThreadStatic] private static List<Action> s_notes;
        private static readonly Dictionary<string, Task<List<Action>>> s_open = new Dictionary<string, Task<List<Action>>>();

        public static void Do(Action act)
        {
            if (s_notes != null) s_notes.Add(act); else act();
        }

        public static void Start(string name, Action shape)
        {
            s_open[name] = Task.Run(() =>
            {
                var notes = s_notes = new List<Action>(1024);
                try { shape(); }
                finally { s_notes = null; }
                return notes;
            });
        }

        /// <summary>Waits for the part and does what it noted. Returns the milliseconds of waiting.</summary>
        public static long Finish(string name)
        {
            var clock = System.Diagnostics.Stopwatch.StartNew();
            var task = s_open[name];
            s_open.Remove(name);
            var notes = task.GetAwaiter().GetResult();
            long waited = clock.ElapsedMilliseconds;
            bool tell = LR2BuildClock.On;
            foreach (var act in notes)
            {
                long from = tell ? clock.ElapsedMilliseconds : 0;
                act();
                if (tell && clock.ElapsedMilliseconds - from > 14) UnityEngine.Debug.Log($"[LR2] BUILD CLOCK {name}: one thing took {clock.ElapsedMilliseconds - from} ms: {act.Method.DeclaringType?.Name} {act.Method.Name}");
            }
            return waited;
        }

        public static void Abort() => s_open.Clear();
    }
}
