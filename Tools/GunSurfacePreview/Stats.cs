using System;
using UnityEngine;
using N = LR2.EditorTools.LR2SurfNoise;
static class Stats
{
    public static void Run()
    {
        var rnd = new Random(5); int n = 400000; float tx = 0.00012f;
        var a = new float[n]; var b = new float[n]; var c = new float[n];
        for (int i = 0; i < n; i++)
        {
            var p = new Vector3((float)rnd.NextDouble() * 0.1f, (float)rnd.NextDouble() * 0.25f, (float)rnd.NextDouble() * 0.9f);
            LR2.EditorTools.LR2SurfLook.Story(p, tx, out a[i], out b[i]);
            c[i] = N.At(p, 0.0011f, tx, 74u);
        }
        foreach (var (name, v) in new[] { ("story", a), ("along", b), ("tiny", c) })
        {
            Array.Sort(v);
            Console.Write(name + ":");
            foreach (float q in new[] { 0.02f, 0.1f, 0.2f, 0.3f, 0.4f, 0.5f, 0.6f, 0.7f, 0.8f, 0.9f, 0.98f }) Console.Write($" {q:0.00}:{v[(int)(q * (n - 1))]:0.000}");
            Console.WriteLine();
        }
    }
}
