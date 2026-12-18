using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Threading;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace LR2.Core
{
    /// <summary>
    /// B279: a reference to an object that may lie in the data of an animation job. Unity copies a job's data into memory that the garbage
    /// collector does not know. Under Mono that was harmless, because objects never moved. Unity 7 runs on CoreCLR, whose collector moves them:
    /// after the first collection the jobs of the animation framework read rubbish through their old pointers, the sway of the guns became
    /// infinite, the guns left the world and the editor crashed. This struct holds a number instead; the object itself stays in a table the
    /// collector knows. Reading is safe from every thread.
    /// The file is compiled into the animation framework's assembly (LR2.FpsFramework.asmref); Tools/Kinemation/coreclr_patch.py puts it into the jobs.
    /// </summary>
    public readonly struct JobRef<T> where T : class
    {
        private readonly int _id;
        private JobRef(int id) => _id = id;
        public T Value { [MethodImpl(MethodImplOptions.AggressiveInlining)] get => JobObjects.Get(_id) as T; }
        public static JobRef<T> Of(T target) => new JobRef<T>(JobObjects.Number(target));
    }

    /// <summary>The objects animation jobs refer to, each once. A place is freed when its Unity object is gone.</summary>
    internal static class JobObjects
    {
        private sealed class Same : IEqualityComparer<object>
        {
            bool IEqualityComparer<object>.Equals(object a, object b) => ReferenceEquals(a, b);
            int IEqualityComparer<object>.GetHashCode(object o) => RuntimeHelpers.GetHashCode(o);
        }

        private static readonly object Gate = new object();
        private static readonly Dictionary<object, int> Numbers = new Dictionary<object, int>(512, new Same());
        private static readonly Stack<int> Free = new Stack<int>();
        private static object[] s_table = new object[512];
        private static int s_used = 1;      // 0 is null

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        internal static object Get(int id) => Volatile.Read(ref s_table)[id];

        internal static int Number(object o)
        {
            if (o is null) return 0;
            lock (Gate)
            {
                if (Numbers.TryGetValue(o, out int id)) return id;
                if (Free.Count > 0) id = Free.Pop();
                else
                {
                    if (s_used == s_table.Length)
                    {
                        // a job that is running keeps reading the old table, which holds the same objects
                        var bigger = new object[s_table.Length * 2];
                        Array.Copy(s_table, bigger, s_table.Length);
                        Volatile.Write(ref s_table, bigger);
                    }
                    id = s_used++;
                }
                s_table[id] = o;
                Numbers.Add(o, id);
                return id;
            }
        }

        /// <summary>After a scene has gone its soldiers and guns are destroyed, and with them the jobs that used them.</summary>
        private static void Sweep()
        {
            lock (Gate)
            {
                for (int id = 1; id < s_used; id++)
                {
                    if (!(s_table[id] is UnityEngine.Object u) || u != null) continue;
                    Numbers.Remove(s_table[id]);
                    s_table[id] = null;
                    Free.Push(id);
                }
            }
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void Watch()
        {
            SceneManager.sceneUnloaded -= OnUnloaded;
            SceneManager.sceneUnloaded += OnUnloaded;
        }

        private static void OnUnloaded(Scene scene) => Sweep();
    }
}
