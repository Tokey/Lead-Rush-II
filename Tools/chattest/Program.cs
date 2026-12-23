using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using LR2.UI.Chat;

public static class Program
{
    public static int Main(string[] args)
    {
        Console.OutputEncoding = System.Text.Encoding.UTF8;
        if (args.Length > 1 && args[0] == "play")
        {
            var memory = new ChatMemory();
            int seed = args.Contains("-seed") ? int.Parse(args[Array.IndexOf(args, "-seed") + 1]) : 7;
            foreach (string f in args.Skip(1).Where(a => a.EndsWith(".csv")))
            {
                var m = RecordedMatch.Read(f);
                if (m == null) { Console.WriteLine("not a match: " + f); continue; }
                m.Play(seed++, memory, args.Contains("-clean") ? ChatTone.Clean : ChatTone.Lobby);
                m.Print(Console.Out, args.Contains("-all"));
            }
            return 0;
        }
        if (args.Length > 0 && args[0] == "made")                       // made up lobbies of 12
        {
            var memory = new ChatMemory();
            for (int i = 0; i < (args.Length > 1 ? int.Parse(args[1]) : 2); i++) { var m = Synthetic.Make(12, i % 2 == 0, 480, i); m.Play(50 + i, memory); m.Print(Console.Out, false); }
            return 0;
        }
        if (args.Length > 2 && args[0] == "why")                        // why 30 files...: random lines, each with its cause, to read by eye
        {
            var memory = new ChatMemory();
            int seed = args.Contains("-seed") ? int.Parse(args[Array.IndexOf(args, "-seed") + 1]) : 7;
            var all = new List<string>();
            foreach (var m in args.Where(a => a.EndsWith(".csv")).Select(RecordedMatch.Read).Where(m => m != null).Concat(Enumerable.Range(0, 6).Select(i => Synthetic.Make(12, i % 2 == 0, 480, i + seed))))
            {
                m.Play(seed++, memory);
                for (int i = 0; i < m.chat.Count; i++) all.Add(m.Why(i));
            }
            var r = new Random(seed);
            foreach (string s in all.OrderBy(_ => r.Next()).Take(int.Parse(args[1]))) Console.WriteLine(s);
            return 0;
        }
        return Tests.Run(args);
    }
}
