using System.Collections.Generic;
using System.IO;
using LR2.Core;
using UnityEngine;

namespace LR2.World
{
    /// <summary>
    /// The soldiers' new look at run time (the pictures come from Tools/uniforms, the lasting materials from the content builder):
    /// <list type="bullet">
    /// <item>no light of their own: the uniforms and masks gave off a fixed glow that ignored the exposure, so sleeves and gloves
    /// read pale in the dark and flat in shade. What keeps a soldier visible is now real albedo and LR2SoldierRim.</item>
    /// <item>several faces: a dull, cracked skull print on part of the men, plain balaclavas and wrapped scarves on the rest, chosen
    /// by the soldier's name, so the same man looks the same on every machine and after every respawn.</item>
    /// </list>
    /// <c>-lr2NoSoldierLook</c> keeps the old glow and the one mask. <c>-lr2SoldierTry folder</c> (research) puts the pictures of a
    /// folder into the materials, to judge them without a build.
    /// </summary>
    public static class LR2SoldierLook
    {
        public const string OffFlag = "-lr2NoSoldierLook", TryFlag = "-lr2SoldierTry";
        public static bool Enabled => s_enabled ??= !LR2RunFlags.HasFlag(OffFlag);
        private static bool? s_enabled;

        // share of the men with the skull print and with a plain balaclava; the rest wear the scarf
        private const int SkullShare = 40, PlainShare = 35;

        private static readonly HashSet<Material> s_prepared = new HashSet<Material>();
        private static readonly Dictionary<(Material, int), Material> s_faces = new Dictionary<(Material, int), Material>();
        private static readonly Dictionary<string, Texture2D> s_pictures = new Dictionary<string, Texture2D>();
        private static string s_folder;
        private static bool s_folderAsked;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics() { s_enabled = null; s_prepared.Clear(); s_faces.Clear(); s_pictures.Clear(); s_folder = null; s_folderAsked = false; }

        private static string Folder
        {
            get
            {
                if (!s_folderAsked)
                {
                    s_folderAsked = true;
                    string d = LR2Edition.Research ? LR2RunFlags.Text(TryFlag, null) : null;
                    s_folder = !string.IsNullOrEmpty(d) && Directory.Exists(d) ? d : null;
                }
                return s_folder;
            }
        }

        /// <summary>A uniform or mask material made ready, once: the glow off and, in a try run, the folder's pictures in.</summary>
        public static Material Prepare(Material m)
        {
            if (m == null || !Enabled || !s_prepared.Add(m)) return m;
            if (m.HasProperty("_EmissiveColor")) m.SetColor("_EmissiveColor", Color.black);
            if (Folder != null)
            {
                bool uniform = m.name.StartsWith("M_Uniform_", System.StringComparison.Ordinal);
                string set = "T_" + (m.name.StartsWith("M_", System.StringComparison.Ordinal) ? m.name.Substring(2) : m.name);
                Put(m, set, uniform ? "T_Uniform_Normal" : "T_Face_Normal_Knit");
            }
            return m;
        }

        private static void Put(Material m, string set, string normal)
        {
            var colour = Picture(set, false);
            if (colour == null) return;
            m.SetTexture("_BaseColorMap", colour);
            if (m.HasProperty("_MainTex")) m.SetTexture("_MainTex", colour);
            var mask = Picture(set + "_Mask", true);
            if (mask != null)
            {
                m.SetTexture("_MaskMap", mask);
                m.EnableKeyword("_MASKMAP");
                foreach (var r in new[] { "_SmoothnessRemap", "_MetallicRemap", "_AORemap" }) { m.SetFloat(r + "Min", 0f); m.SetFloat(r + "Max", 1f); }
            }
            var n = Picture(normal, true);
            if (n != null)
            {
                m.SetTexture("_NormalMap", n);
                m.SetFloat("_NormalScale", 1f);
                m.EnableKeyword("_NORMALMAP");
                m.EnableKeyword("_NORMALMAP_TANGENT_SPACE");
            }
        }

        private static Texture2D Picture(string name, bool linear)
        {
            if (s_pictures.TryGetValue(name, out var t) && t != null) return t;
            string file = Path.Combine(Folder, name + ".png");
            if (!File.Exists(file)) return null;
            t = new Texture2D(2, 2, TextureFormat.RGBA32, true, linear) { name = name, anisoLevel = 8, hideFlags = HideFlags.DontSave };
            t.LoadImage(File.ReadAllBytes(file), true);
            return s_pictures[name] = t;
        }

        /// <summary>The face this man wears: <paramref name="skull"/> is his side's skull mask (the one the prefab carries).</summary>
        public static Material Face(Material skull, string soldier)
        {
            if (skull == null || !Enabled) return skull;
            uint h = 2166136261u;
            foreach (char ch in soldier ?? "") h = (h ^ ch) * 16777619u;
            int roll = (int)(((h >> 7) ^ h) % 100u);
            int kind = roll < SkullShare ? 0 : roll < SkullShare + PlainShare ? 1 : 2;
            if (kind == 0) return Prepare(skull);
            if (s_faces.TryGetValue((skull, kind), out var m) && m != null) return m;

            string side = skull.name.IndexOf("Enemy", System.StringComparison.OrdinalIgnoreCase) >= 0 ? "Enemy" : "Allied";
            string wear = kind == 1 ? "Plain" : "Shemagh";
            m = Resources.Load<Material>($"LR2/Soldiers/M_FaceMask_{side}_{wear}");   // made by the builder
            if (m != null) Prepare(m);
            else if (Folder != null && File.Exists(Path.Combine(Folder, $"T_Face_{side}_{wear}.png")))
            {
                m = new Material(Prepare(skull)) { name = $"M_FaceMask_{side}_{wear}", hideFlags = HideFlags.DontSave };
                Put(m, $"T_Face_{side}_{wear}", kind == 1 ? "T_Face_Normal_Knit" : "T_Face_Normal_Shemagh");
                s_prepared.Add(m);
            }
            else m = Prepare(skull);       // a build from before the new faces
            return s_faces[(skull, kind)] = m;
        }
    }
}
