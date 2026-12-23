using System;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Threading;
using UnityEngine;

namespace LR2.Core
{
    /// <summary>
    /// B290: the game's scripts are compiled by the runtime when they are first called. No script library is shipped precompiled, so
    /// the first round, the first blast and the first death of a match paid for that in their own frame. Here one thread of low
    /// priority compiles them while the start screen and the menu are up. Nothing is run by it, only compiled; what the game needs
    /// before its turn comes is compiled at the call as before. Methods with long loops carry AggressiveOptimization: without it the
    /// runtime compiles them a second time, during their first call. Off with <c>-lr2NoJitWarmup</c>.
    /// </summary>
    internal static class LR2JitWarmup
    {
        // what a match calls most comes first
        private static readonly string[] Libraries =
        {
            "LR2.Runtime", "FPSAnimationFramework.Runtime", "KAnimationCore.Runtime", "RecoilAnimation.Runtime", "KinemationDemo.Runtime",
            "UnityEngine.UI", "Unity.TextMeshPro", "Unity.RenderPipelines.HighDefinition.Runtime", "Unity.RenderPipelines.Core.Runtime",
            "Unity.InputSystem", "LiteNetLib", "UnityEngine.PhysicsModule", "UnityEngine.ParticleSystemModule", "UnityEngine.AnimationModule",
            "UnityEngine.AudioModule", "UnityEngine.AIModule", "UnityEngine.CoreModule",
        };

        private static volatile bool s_stop;

#if !UNITY_EDITOR
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterAssembliesLoaded)]
#endif
        private static void Begin()
        {
            if (LR2RunFlags.HasFlag("-lr2NoJitWarmup") || SystemInfo.processorCount < 4) return;
            s_stop = false;
            Application.quitting += () => s_stop = true;
            new Thread(Work, 16 * 1024 * 1024) { IsBackground = true, Priority = System.Threading.ThreadPriority.BelowNormal, Name = "LR2 compile ahead" }.Start();
        }

        private static void Work()
        {
            const BindingFlags All = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly;
            var clock = System.Diagnostics.Stopwatch.StartNew();
            int done = 0, not = 0;
            double own = 0.0;
            var seen = new System.Collections.Generic.HashSet<Type>();
            var loaded = AppDomain.CurrentDomain.GetAssemblies();
            foreach (string name in Libraries)
            {
                Assembly library = null;
                foreach (var one in loaded)
                    if (one.GetName().Name == name) { library = one; break; }
                if (library == null) continue;
                Type[] types;
                try { types = library.GetTypes(); }
                catch (ReflectionTypeLoadException e) { types = e.Types; }
                foreach (var type in types)
                {
                    if (s_stop) return;
                    if (type == null || type.ContainsGenericParameters || type.IsInterface) continue;
                    try
                    {
                        foreach (var m in type.GetMethods(All)) Compile(m, ref done, ref not);
                        foreach (var m in type.GetConstructors(All)) Compile(m, ref done, ref not);
                        if (name != Libraries[0]) continue;
                        // lists and tables of the game's own structs have code of their own
                        foreach (var f in type.GetFields(All))
                        {
                            var g = f.FieldType;
                            if (!g.IsConstructedGenericType || g.ContainsGenericParameters || !seen.Add(g)) continue;
                            var with = Array.ConvertAll(g.GenericTypeArguments, a => a.TypeHandle);
                            foreach (var m in g.GetMethods(All)) Compile(m, ref done, ref not, with);
                            foreach (var m in g.GetConstructors(All)) Compile(m, ref done, ref not, with);
                        }
                    }
                    catch (Exception) { not++; }
                }
                if (own == 0.0) own = clock.Elapsed.TotalSeconds;
            }
            Debug.Log(FormattableString.Invariant($"[LR2] B290 compiled ahead: {done} methods in {clock.Elapsed.TotalSeconds:0.0} s, the game's own in the first {own:0.0} s, {not} not possible"));
        }

        private static void Compile(MethodBase m, ref int done, ref int not, RuntimeTypeHandle[] with = null)
        {
            if (m.IsAbstract || m.ContainsGenericParameters || m.GetMethodImplementationFlags() != MethodImplAttributes.IL && (m.GetMethodImplementationFlags() & MethodImplAttributes.InternalCall) != 0
                || (m.Attributes & MethodAttributes.PinvokeImpl) != 0) return;
            try
            {
                if (with == null) RuntimeHelpers.PrepareMethod(m.MethodHandle); else RuntimeHelpers.PrepareMethod(m.MethodHandle, with);
                done++;
            }
            catch (Exception) { not++; }
        }
    }
}
