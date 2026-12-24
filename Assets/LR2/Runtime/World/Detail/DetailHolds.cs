using System;
using System.Collections.Generic;
using UnityEngine;

namespace LR2.World.Detail
{
    /// <summary>
    /// Which pieces are held. A piece with fixes stands while at least half of the wall area behind it stands; one without stands with its
    /// host. What lies over a released panel of a large roof is gone, whatever holds it. The answer comes from walls and roofs as they are
    /// now and not from what happened, so a replay may jump to any moment.
    /// Numbers only; what the walls and roofs look like is asked through the functions.
    /// </summary>
    public sealed class DetailHolds
    {
        /// <summary>0 to 1: how much of this area of the wall (metres, x along, y up from the foot) stands.</summary>
        public delegate float Share(DetailHost wall, Rect area);
        /// <summary>Whether the host stands where this piece is.</summary>
        public delegate bool Stands(DetailHost host, DetailMesh mesh, DetailMesh.Part part);
        /// <summary>Whether a roof has come down where this piece is.</summary>
        public delegate bool Felled(DetailMesh mesh, DetailMesh.Part part);

        public readonly struct Place
        {
            public readonly int Mesh, Part;
            public Place(int mesh, int part) { Mesh = mesh; Part = part; }
        }

        public readonly List<DetailMesh> Meshes = new List<DetailMesh>();
        private readonly List<bool[]> _out = new List<bool[]>();
        private readonly Dictionary<int, List<Place>> _of = new Dictionary<int, List<Place>>();
        private static readonly List<Place> s_none = new List<Place>();
        public int Out { get; private set; }

        /// <summary>Takes in a cell of merged pieces; returns its number. Meshes that are children of what they are drawn on need no watch.</summary>
        public int Add(DetailMesh m)
        {
            int k = Meshes.Count;
            Meshes.Add(m);
            _out.Add(new bool[m.Parts.Length]);
            for (int i = 0; i < m.Parts.Length; i++)
            {
                Note(m.Parts[i].Host, k, i);
                foreach (var (wall, _) in m.Parts[i].Fixes) if (wall != m.Parts[i].Host) Note(wall, k, i);
            }
            return k;
        }

        private void Note(DetailHost h, int mesh, int part)
        {
            if (!_of.TryGetValue(h.Id, out var l)) _of[h.Id] = l = new List<Place>();
            if (l.Count == 0 || l[l.Count - 1].Mesh != mesh || l[l.Count - 1].Part != part) l.Add(new Place(mesh, part));
        }

        /// <summary>The hosts that hold something.</summary>
        public IEnumerable<int> Hosts => _of.Keys;
        public List<Place> On(int host) => _of.TryGetValue(host, out var l) ? l : s_none;
        public bool IsOut(Place p) => _out[p.Mesh][p.Part];

        public static bool Held(DetailMesh mesh, DetailMesh.Part p, Share share, Stands stands, Felled felled = null)
        {
            if (felled != null && felled(mesh, p)) return false;
            if (p.Fixes.Length == 0) return stands(p.Host, mesh, p);
            float all = 0f, left = 0f;
            foreach (var (wall, area) in p.Fixes)
            {
                float a = Mathf.Max(1e-5f, area.width * area.height);
                all += a;
                left += a * share(wall, area);
            }
            return left >= all * 0.499f;
        }

        /// <summary>Looks at everything on this host again; what changed goes into the list.</summary>
        public void Check(int host, Share share, Stands stands, List<(Place place, bool gone)> changed, Felled felled = null)
        {
            foreach (var at in On(host)) Check(at, share, stands, changed, felled);
        }

        /// <summary>The same for one piece.</summary>
        public void Check(Place at, Share share, Stands stands, List<(Place place, bool gone)> changed, Felled felled = null)
        {
            var m = Meshes[at.Mesh];
            bool gone = !Held(m, m.Parts[at.Part], share, stands, felled);
            if (gone == _out[at.Mesh][at.Part]) return;
            _out[at.Mesh][at.Part] = gone;
            Out += gone ? 1 : -1;
            changed.Add((at, gone));
        }
    }
}
