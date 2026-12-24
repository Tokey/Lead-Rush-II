using System.Collections.Generic;

namespace LR2.Net
{
    /// <summary>B329: cells of a wall as runs: how many runs, then for each the gap since the last one and its length. The row of a
    /// hole takes 2 to 3 bytes, however wide the hole is.</summary>
    public static class NetCells
    {
        /// <summary><paramref name="cells"/> go up and hold no number twice.</summary>
        public static void Write(NetWriter w, List<int> cells)
        {
            int runs = 0;
            for (int a = 0; a < cells.Count; a++) if (a == 0 || cells[a] != cells[a - 1] + 1) runs++;
            w.Var((uint)runs);
            int end = 0;
            for (int a = 0; a < cells.Count;)
            {
                int b = a + 1;
                while (b < cells.Count && cells[b] == cells[b - 1] + 1) b++;
                w.Var((uint)(cells[a] - end));
                w.Var((uint)(b - a - 1));
                end = cells[b - 1] + 1;
                a = b;
            }
        }

        /// <summary>Fills <paramref name="cells"/>, going up. False, and the reader is no longer Ok, when a run leaves a wall of
        /// <paramref name="size"/> cells.</summary>
        public static bool Read(ref NetReader r, List<int> cells, int size)
        {
            cells.Clear();
            uint runs = r.Var();
            long at = 0;
            for (uint n = 0; n < runs && r.Ok; n++)
            {
                at += r.Var();
                long end = at + r.Var() + 1L;
                if (!r.Ok || end > size) { r.Ok = false; break; }
                while (at < end) cells.Add((int)at++);
            }
            if (!r.Ok) cells.Clear();
            return r.Ok;
        }
    }
}
