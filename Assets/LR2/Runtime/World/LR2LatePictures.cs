using System.Collections.Generic;
using System.Threading.Tasks;
using UnityEngine;

namespace LR2.World
{
    /// <summary>
    /// Small pictures that a map's materials are painted with: while the map is built the material gets an empty texture, the picture
    /// is painted on another thread and put in by <see cref="Fill"/> at the end. Outside a build <see cref="Open"/> is false.
    /// </summary>
    internal static class LR2LatePictures
    {
        private static readonly List<(Texture2D tex, Task<Color32[][]> paint, int which)> s_open = new List<(Texture2D, Task<Color32[][]>, int)>();

        public static bool Open { get; private set; }

        public static void Begin(bool editor)
        {
            s_open.Clear();
            Open = Application.isPlaying && !editor;
        }

        /// <summary>The texture gets picture number <paramref name="which"/> of the painter's.</summary>
        public static void Add(Texture2D empty, Task<Color32[][]> paint, int which) => s_open.Add((empty, paint, which));

        public static void Fill()
        {
            Open = false;
            foreach (var (tex, paint, which) in s_open)
            {
                var px = paint.Result[which];
                if (tex == null) continue;
                tex.SetPixels32(px);
                tex.Apply(true, false);
                tex.Compress(true);
                tex.Apply(false, true);
            }
            s_open.Clear();
        }

        public static void Abort() { Open = false; s_open.Clear(); }
    }
}
