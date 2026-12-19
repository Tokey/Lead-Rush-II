using System;
using System.Runtime.InteropServices;
using UnityEngine;

namespace LR2.Core
{
    /// <summary>
    /// B336 test aid (user 12-19, about Apex Neural Rendering frame generation: "Make it come in focus"). NVIDIA Streamline turns frame
    /// generation off while the game window is not the foreground window ("DLSS-G disabled: window not focused"), and on a locked PC no
    /// window ever is. With <c>-lr2FakeFocus</c> the game points <c>GetForegroundWindow</c> in the import table of <c>sl.common.dll</c>
    /// (loaded by OptiScaler) at a function that answers this game's window, so a scripted run can time generated frames. Only in this
    /// process, only that one module, nothing on disk; without the flag nothing happens.
    /// </summary>
    public sealed class LR2FakeFocus : MonoBehaviour
    {
        private const string Target = "sl.common.dll";
        private static IntPtr s_window;
        private static ForegroundFn s_fn;          // kept alive: native code holds a pointer to it
        private float _next;
        private int _tries;

        [UnmanagedFunctionPointer(CallingConvention.Winapi)] private delegate IntPtr ForegroundFn();

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Boot()
        {
            if (!LR2RunFlags.HasFlag("-lr2FakeFocus") || Application.isEditor) return;
            var go = new GameObject("[LR2 Fake Focus]") { hideFlags = HideFlags.DontSave };
            DontDestroyOnLoad(go);
            go.AddComponent<LR2FakeFocus>();
        }

        private void Update()
        {
            if (Time.realtimeSinceStartup < _next) return;
            _next = Time.realtimeSinceStartup + 1f;
            if (s_window == IntPtr.Zero) s_window = System.Diagnostics.Process.GetCurrentProcess().MainWindowHandle;
            IntPtr mod = GetModuleHandleW(Target);
            if (s_window == IntPtr.Zero || mod == IntPtr.Zero)
            {
                if (++_tries == 60) { Debug.Log("[LR2] Fake focus: " + Target + " never loaded"); enabled = false; }
                return;
            }
            s_fn = () => s_window;
            IntPtr fn = Marshal.GetFunctionPointerForDelegate(s_fn);
            int patched = PatchImport(mod, "user32.dll", "GetForegroundWindow", fn);
            Debug.Log($"[LR2] Fake focus: {patched} import(s) of GetForegroundWindow in {Target} now answer window 0x{s_window.ToInt64():X}");
            enabled = false;
        }

        /// <summary>Walks the module's import descriptors and replaces the address of one named import.</summary>
        private static int PatchImport(IntPtr module, string dll, string name, IntPtr replacement)
        {
            long b = module.ToInt64();
            int peOff = Marshal.ReadInt32(module, 0x3C);
            // optional header at pe + 24; PE32+ data directory 1 (imports) at optional + 112 + 8
            int importRva = Marshal.ReadInt32(new IntPtr(b + peOff + 24 + 112 + 8));
            if (importRva == 0) return 0;
            int count = 0;
            for (long d = b + importRva; ; d += 20)
            {
                int nameRva = Marshal.ReadInt32(new IntPtr(d + 12));
                if (nameRva == 0) break;
                string modName = Marshal.PtrToStringAnsi(new IntPtr(b + nameRva));
                if (!string.Equals(modName, dll, StringComparison.OrdinalIgnoreCase)) continue;
                int lookupRva = Marshal.ReadInt32(new IntPtr(d + 0));      // OriginalFirstThunk
                int iatRva = Marshal.ReadInt32(new IntPtr(d + 16));        // FirstThunk
                if (lookupRva == 0) lookupRva = iatRva;
                for (int i = 0; ; i++)
                {
                    long entry = Marshal.ReadInt64(new IntPtr(b + lookupRva + i * 8));
                    if (entry == 0) break;
                    if (entry < 0) continue;                                // by ordinal
                    string fn = Marshal.PtrToStringAnsi(new IntPtr(b + (entry & 0x7fffffff) + 2));
                    if (fn != name) continue;
                    var slot = new IntPtr(b + iatRva + i * 8);
                    if (!VirtualProtect(slot, (UIntPtr)8, 0x04, out uint old)) continue;   // PAGE_READWRITE
                    Marshal.WriteIntPtr(slot, replacement);
                    VirtualProtect(slot, (UIntPtr)8, old, out _);
                    count++;
                }
            }
            return count;
        }

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] private static extern IntPtr GetModuleHandleW(string name);
        [DllImport("kernel32.dll")] private static extern bool VirtualProtect(IntPtr address, UIntPtr size, uint protect, out uint old);
    }
}
