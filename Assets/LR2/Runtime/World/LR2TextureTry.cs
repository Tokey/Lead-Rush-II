using System.Collections.Generic;
using System.Globalization;
using System.IO;
using LR2.Core;
using UnityEngine;

namespace LR2.World
{
    /// <summary>
    /// Research edition: <c>-lr2TexTry &lt;folder&gt;</c> puts picture files of a folder in place of the textures of the same name, so a
    /// surface can be judged in the game without a build. <c>tiles.txt</c> in the folder ("name metres" a line) also sets how large a
    /// tile is in the world for the materials whose colour picture has that name. <c>mats.txt</c> ("material property value" or
    /// "material property r g b" a line) sets numbers and colours, or a whole set ("material @T_LR2_Gen2_Name metres"). For film runs; see Docs/TOOLING.md.
    /// </summary>
    internal static class LR2TextureTry
    {
        private static readonly Dictionary<string, Texture2D> _made = new Dictionary<string, Texture2D>();

        public static void Apply()
        {
            string dir = LR2Edition.Research ? LR2RunFlags.Text("-lr2TexTry", null) : null;
            if (string.IsNullOrEmpty(dir) || !Directory.Exists(dir)) return;
            var files = new Dictionary<string, string>();
            foreach (var f in Directory.GetFiles(dir)) if (f.EndsWith(".jpg") || f.EndsWith(".png")) files[Path.GetFileNameWithoutExtension(f)] = f;
            var tiles = new Dictionary<string, float>();
            string t = Path.Combine(dir, "tiles.txt"), m = Path.Combine(dir, "mats.txt");
            if (File.Exists(t)) foreach (var l in File.ReadAllLines(t)) { var p = l.Split(' '); if (p.Length == 2) tiles[p[0]] = float.Parse(p[1], CultureInfo.InvariantCulture); }
            var sets = new List<string[]>();
            if (File.Exists(m)) foreach (var l in File.ReadAllLines(m)) { var p = l.Split(' '); if (p.Length == 3 || p.Length == 5) sets.Add(p); }
            int n = 0;
            foreach (var mat in Resources.FindObjectsOfTypeAll<Material>())
            {
                if (mat == null || !mat.HasProperty("_BaseColorMap")) continue;
                var bc = mat.GetTexture("_BaseColorMap");
                if (bc != null && tiles.TryGetValue(bc.name, out float metres)) mat.SetFloat("_TexWorldScale", 1f / metres);
                foreach (var prop in new[] { "_BaseColorMap", "_NormalMap", "_MaskMap" })
                {
                    if (!mat.HasProperty(prop)) continue;
                    var old = mat.GetTexture(prop);
                    if (old == null || !files.TryGetValue(old.name, out string file)) continue;
                    mat.SetTexture(prop, Load(old.name, file, prop != "_BaseColorMap"));
                    n++;
                }
                foreach (var p in sets)
                {
                    if (mat.name != p[0] && mat.name != p[0] + " (Instance)") continue;
                    if (p[1][0] == '@')                              // a whole set: "material @T_LR2_Gen2_Name metres"
                    {
                        string set = p[1].Substring(1);
                        foreach (var (prop, end) in new[] { ("_BaseColorMap", "_BC"), ("_NormalMap", "_N"), ("_MaskMap", "_Mask") })
                            if (files.TryGetValue(set + end, out string file)) mat.SetTexture(prop, Load(set + end, file, end != "_BC"));
                        mat.SetFloat("_TexWorldScale", 1f / float.Parse(p[2], CultureInfo.InvariantCulture));
                        foreach (var r in new[] { "_MetallicRemap", "_SmoothnessRemap", "_AORemap" }) { mat.SetFloat(r + "Min", 0f); mat.SetFloat(r + "Max", 1f); }
                        mat.SetFloat("_NormalScale", 1f);
                        mat.EnableKeyword("_MASKMAP");
                        n++;
                        continue;
                    }
                    float F(int i) => float.Parse(p[i], CultureInfo.InvariantCulture);
                    if (p.Length == 3) mat.SetFloat(p[1], F(2)); else mat.SetColor(p[1], new Color(F(2), F(3), F(4), 1f));
                    n++;
                }
            }
            Debug.Log($"[LR2] TEXTRY {n} changes from {dir}, {_made.Count} pictures");
        }

        private static Texture2D Load(string name, string file, bool linear)
        {
            if (_made.TryGetValue(name, out var t) && t != null) return t;
            t = new Texture2D(2, 2, TextureFormat.RGBA32, true, linear) { name = name, wrapMode = TextureWrapMode.Repeat, anisoLevel = 8 };
            t.LoadImage(File.ReadAllBytes(file), true);
            return _made[name] = t;
        }
    }
}
