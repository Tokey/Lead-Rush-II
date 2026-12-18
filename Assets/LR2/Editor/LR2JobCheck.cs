using System;
using System.Collections.Generic;
using System.Reflection;
using System.Text;
using Unity.Collections.LowLevel.Unsafe;
using UnityEditor;
using UnityEngine;
using UnityEngine.Animations;

namespace LR2.EditorTools
{
    /// <summary>
    /// B279: an animation job's data lies in memory the garbage collector does not know, and from Unity 7 on that collector moves objects. A job with a
    /// plain reference in it then reads rubbish: guns vanish, the sway becomes infinite, the editor crashes. This check names every such field
    /// (the cure is <c>LR2.Core.JobRef</c>, for the paid framework applied by Tools/Kinemation/coreclr_patch.py). It runs when scripts were compiled.
    /// </summary>
    public static class LR2JobCheck
    {
        [InitializeOnLoadMethod]
        private static void OnLoad()
        {
#if UNITY_7000_0_OR_NEWER
            string problems = Problems();
            if (problems.Length > 0) Debug.LogError("[LR2] ANIMATION JOBS WITH REFERENCES (run Tools/Kinemation/coreclr_patch.py):\n" + problems);
#endif
        }

        [MenuItem("LR2/Verification/Check the animation jobs")]
        private static void Menu()
        {
            string problems = Problems();
            Debug.Log(problems.Length > 0 ? "[LR2] animation jobs with references:\n" + problems : "[LR2] no animation job holds a reference");
        }

        public static string Problems()
        {
            var text = new StringBuilder();
            foreach (var type in TypeCache.GetTypesDerivedFrom<IAnimationJob>())
            {
                if (!type.IsValueType || type.ContainsGenericParameters || UnsafeUtility.IsUnmanaged(type)) continue;
                string assembly = type.Assembly.GetName().Name;
                if (assembly.StartsWith("Unity", StringComparison.Ordinal)) continue;
                var found = new List<string>();
                Collect(type, "", found, 0);
                if (found.Count > 0) text.Append("  ").Append(type.FullName).Append(": ").AppendLine(string.Join(", ", found));
            }
            return text.ToString();
        }

        private static void Collect(Type type, string path, List<string> found, int depth)
        {
            foreach (var f in type.GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic))
            {
                var t = f.FieldType;
                if (!t.IsValueType) found.Add($"{path}{f.Name} ({t.Name})");
                else if (!t.IsPrimitive && !t.IsEnum && t != type && depth < 6 && !UnsafeUtility.IsUnmanaged(t) && !IsNative(t)) Collect(t, path + f.Name + ".", found, depth + 1);
            }
        }

        /// <summary>NativeArray and its like hold a safety handle of the editor, which Unity itself takes care of.</summary>
        private static bool IsNative(Type t) => t.GetCustomAttribute<NativeContainerAttribute>() != null;
    }
}
