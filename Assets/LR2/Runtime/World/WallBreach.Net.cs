using System.Collections.Generic;
using LR2.Combat;
using LR2.Core;
using LR2.FX;
using LR2.Net;
using UnityEngine;

namespace LR2.World
{
    /// <summary>
    /// B329: the wall's side of a network match (<see cref="NetWorld"/>). On the server every cell that leaves is noted where it is taken
    /// out (<see cref="SetEmpty"/>), and what one frame took goes out at its end. On a client the same cells are taken out: a hole
    /// goes as dust, a chunk that was shot off flies, and what falls is made ready over a few frames as in single player, so the frame
    /// in which it comes down costs no more there. A client decides nothing: no hit counts, no support is checked, no edge is
    /// roughened.
    /// </summary>
    public sealed partial class CellWall
    {
        private uint _netId;
        /// <summary>The wall as it was built, before the damage of the map: the state of a wall is told as what is missing from it.</summary>
        private bool[] _netBuilt;
        private int[] _netBuiltCrown;
        private uint _netHash;
        private bool _netHashOld = true;
        private static readonly List<int> s_net = new List<int>(1024);

        internal void NetName(uint id) => _netId = id;
        internal bool NetNamed => _netId != 0;
        internal uint NetNumber => _netId;
        internal int NetEmptied => _emptied;
        /// <summary>It lost cells in this match, not only while the map loaded.</summary>
        internal bool NetTouched { get; private set; }
        /// <summary>It changed since its last line in the log of the checks.</summary>
        internal bool NetNew { get; set; } = true;
        /// <summary>A client: the server has let a part of this wall go, and here it has not left yet.</summary>
        internal bool NetBusy => _netGo;

        private void InitNet()
        {
            if (!NetWorld.On) return;
            _netBuilt = (bool[])_solid.Clone();
            _netBuiltCrown = (int[])_crown?.Clone();
            NetWorld.Made(this, _box);
        }

        /// <summary>The standing cells as one number.</summary>
        internal uint NetHash()
        {
            if (!_netHashOld) return _netHash;
            uint h = 2166136261u;
            unchecked
            {
                for (int k = 0; k < _solid.Length;)
                {
                    uint eight = 0u;
                    for (int b = 0; b < 8 && k < _solid.Length; b++, k++) if (_solid[k]) eight |= 1u << b;
                    h = (h ^ eight) * 16777619u;
                }
            }
            _netHashOld = false;
            return _netHash = h;
        }

        // ------------------------------------------------------------------------------------------------ the server notes what left

        private enum NetHoleKind : uint { Shots, Blast, Wider }
        private struct NetHole { public Vector2 c; public float r; public NetHoleKind kind; }

        /// <summary>Cells since the last message; the chunks that were shot off whole are stretches of it.</summary>
        private readonly List<int> _netCells = new List<int>();
        private readonly List<(int from, int to)> _netOff = new List<(int, int)>();
        private readonly List<NetHole> _netHoles = new List<NetHole>();
        private Combatant _netBy;
        private bool _netMixed, _netListed;

        private void NetNote(int k)
        {
            _netHashOld = true;
            if (_netId == 0) return;
            NetTouched = NetNew = true;
            if (!NetWorld.Decides) return;
            NetCause();
            _netCells.Add(k);
        }

        private void NetCause()
        {
            if (_netCells.Count == 0 && _netHoles.Count == 0) { _netBy = _cause; _netMixed = false; }
            else if (_netBy != _cause) _netMixed = true;
            if (_netListed) return;
            _netListed = true;
            NetWorld.Changed(this);
        }

        /// <summary>A hole opened, or a hit made one wider: its marks go on every PC, and a new one has a row in the match log.</summary>
        private void NetHoleAt(Vector2 c, float r, NetHoleKind kind)
        {
            if (!NetWorld.Decides || _netId == 0 || kind == NetHoleKind.Wider && _netCells.Count == 0) return;
            NetCause();
            _netHoles.Add(new NetHole { c = c, r = r, kind = kind });
        }

        private int NetMark() => _netCells.Count;

        /// <summary>The cells noted since <paramref name="mark"/> left as one piece.</summary>
        private void NetPiece(int mark) { if (_netCells.Count > mark) _netOff.Add((mark, _netCells.Count)); }

        private void NetClear() { _netCells.Clear(); _netOff.Clear(); _netHoles.Clear(); _netBy = null; }

        /// <summary>Damage from the load of the map: every PC makes it by itself. Its hash is worked out now, where a few ms are not seen.</summary>
        private void NetForget()
        {
            NetClear();
            NetTouched = false;
            if (NetWorld.On) NetHash();
        }

        private byte NetFlags(Vector3 way) => (byte)((_exitFace & 1) | (Vector3.Dot(way, WorldAxisT) >= 0f ? 2 : 0));

        /// <summary>What was noted goes into the message of this frame.</summary>
        internal void NetFlush()
        {
            _netListed = false;
            if (_netCells.Count == 0 && _netHoles.Count == 0) return;
            var w = NetWorld.Begin(NetWorld.Cells, _netId);
            w.Byte(NetFlags(_through));
            w.Byte(NetWorld.Actor(_netMixed ? null : _netBy));
            int holes = Mathf.Min(255, _netHoles.Count), off = Mathf.Min(255, _netOff.Count);
            w.Byte((byte)holes);
            for (int n = 0; n < holes; n++)
            {
                var hole = _netHoles[n];
                w.Var(Millimetres(hole.c.x)); w.Var(Millimetres(hole.c.y)); w.Var(Millimetres(hole.r) * 4u + (uint)hole.kind);
            }
            w.Byte((byte)off);
            s_net.Clear();
            for (int k = 0, n = 0; k < _netCells.Count; k++)
            {
                if (n < off && k == _netOff[n].from) { k = _netOff[n++].to - 1; continue; }
                s_net.Add(_netCells[k]);
            }
            NetSorted(w);
            for (int n = 0; n < off; n++)
            {
                s_net.Clear();
                for (int k = _netOff[n].from; k < _netOff[n].to; k++) s_net.Add(_netCells[k]);
                NetSorted(w);
            }
            NetWorld.End();
            NetClear();
        }

        private static uint Millimetres(float metres) => (uint)Mathf.Max(0, Mathf.RoundToInt(metres * 1000f));
        private static void NetSorted(NetWriter w) { s_net.Sort(); NetCells.Write(w, s_net); }

        /// <summary>The server has worked out what comes down and makes the pieces now; the clients use the same frames for theirs.</summary>
        private void NetSoon()
        {
            if (!NetWorld.Decides || _netId == 0) return;
            NetFlush();
            var w = NetWorld.Begin(NetWorld.FallSoon, _netId);
            w.Byte(NetFlags(_pendingSide));
            w.Byte(0);
            w.Var((uint)Collapses);
            s_net.Clear();
            foreach (var piece in _pendingFall)
                for (int n = 0; n < piece.fragments.Count; n++) s_net.AddRange(piece.fragments[n]);
            NetSorted(w);
            NetWorld.End();
        }

        /// <summary>It comes down: the cells that leave, and those noted since <paramref name="mark"/>, which the new edge lost.</summary>
        private void NetFell(List<int> leaves, int mark, Vector3 side, bool slab)
        {
            if (!NetWorld.Decides || _netId == 0) return;
            var w = NetWorld.Begin(NetWorld.Fall, _netId);
            w.Byte((byte)(NetFlags(side) | (slab ? 4 : 0)));
            w.Byte(NetWorld.Actor(_cause));
            w.Var((uint)Collapses);
            s_net.Clear();
            s_net.AddRange(leaves);
            NetSorted(w);
            s_net.Clear();
            for (int k = mark; k < _netCells.Count; k++) s_net.Add(_netCells[k]);
            NetSorted(w);
            NetWorld.End();
            NetClear();
            NetWorld.CameDown();
        }

        /// <summary>The wall as it stands, for whoever comes later.</summary>
        internal void NetWriteAs(NetWriter w)
        {
            w.Byte(NetFlags(_through));
            s_net.Clear();
            for (int k = 0; k < _solid.Length; k++) if (_netBuilt[k] && !_solid[k]) s_net.Add(k);
            NetCells.Write(w, s_net);
        }

        // ------------------------------------------------------------------------------------------------ a client shows it

        private readonly List<int> _netLeaves = new List<int>(), _netEdge = new List<int>();
        private Combatant _netFallBy;
        private Vector3 _netSide;
        private int _netNumber, _netStubs;
        private bool _netGo;
        /// <summary>All that can be made before is made; only the word of the server is missing.</summary>
        private bool _netReady;
        private float _netSince;
        /// <summary>A PC that is not ready with the pieces this long after the server let them go lets go as well.</summary>
        private const float NetFallWait = 2f;
        // The time limit of this work holds for a frame, not for each wall: two walls hit by one blast take turns
        private static int s_netFrame = -1;
        private static double s_netMs;

        private void NetExit(byte flags) { _exitFace = flags & 1; _exitFixed = true; }

        /// <summary>A wall that was only just cut into cells is drawn once, with its hole.</summary>
        internal void NetFirst() { if (_anyDirty) RebuildDirty(); }

        /// <summary>Holes, and chunks that were shot off.</summary>
        internal void NetTake(ref NetReader r, byte flags, Combatant by, List<int> cells)
        {
            NetExit(flags);
            SetThrough((flags & 2) != 0 ? WorldAxisT : -WorldAxisT);
            _cause = by;
            bool blast = false;
            for (int n = r.Byte(); n > 0; n--)
            {
                float u = r.Var() / 1000f, v = r.Var() / 1000f;
                uint size = r.Var();
                if (!r.Ok) return;
                Vector3 at = PlaneToWorld(u, v, 0f);
                float radius = (size >> 2) / 1000f;
                var kind = (NetHoleKind)(size & 3u);
                ImpactSystem.ClearDecalsNear(at, radius + 0.06f, WorldAxisT, _thick * 0.5f + 0.25f);
                BiggestHole = Mathf.Max(BiggestHole, radius);
                if (kind == NetHoleKind.Wider) continue;
                blast |= kind == NetHoleKind.Blast;
                WallBreach.HolesOpened++;
                LogHole(at, radius, kind == NetHoleKind.Blast ? "src=blast" : "src=bullet");
            }
            int off = r.Byte();
            if (!NetCells.Read(ref r, cells, _solid.Length)) return;
            _dustOn = LR2WallDust.Enabled;
            if (blast) _dustPower = 1.7f;
            foreach (int k in cells) SetEmpty(k % _nu, k / _nu);
            for (; off > 0 && NetCells.Read(ref r, cells, _solid.Length); off--)
            {
                if (cells.Count == 0) continue;
                ReplayKnockOff(cells);
                NetClearMarks(cells);
                ChunksKnocked++;
            }
            _dustOn = false;
            if (Building && !Bricked && _chunk == null && ChunksOn) _supportDue = true;     // its map of chunks is made in the next frames: a fall needs it
        }

        private void NetClearMarks(List<int> cells)
        {
            int i0 = _nu, i1 = 0, j0 = cells[0] / _nu, j1 = cells[cells.Count - 1] / _nu;
            foreach (int k in cells) { i0 = Mathf.Min(i0, k % _nu); i1 = Mathf.Max(i1, k % _nu); }
            float wide = (i1 + 1 - i0) * _cu, high = (j1 + 1 - j0) * _cv;
            ImpactSystem.ClearDecalsNear(PlaneToWorld(i0 * _cu + wide * 0.5f, j0 * _cv + high * 0.5f, 0f), Mathf.Max(wide, high) * 0.5f + 0.06f, WorldAxisT, _thick * 0.5f + 0.25f);
        }

        /// <summary>The server is about to let this part go: its pieces are made from now on.</summary>
        internal void NetFallSoon(ref NetReader r, byte flags, List<int> cells)
        {
            int number = (int)r.Var();
            if (!NetCells.Read(ref r, cells, _solid.Length) || !ChunksOn) return;
            NetExit(flags);
            NetDropFall();
            NetFallOf(flags, number, cells);
        }

        private void NetFallOf(byte flags, int number, List<int> cells)
        {
            _netSide = (flags & 2) != 0 ? WorldAxisT : -WorldAxisT;
            _netNumber = number;
            _netLeaves.AddRange(cells);
            _supportDue = true;
        }

        /// <summary>The server let it go. It leaves here as soon as its pieces are made, which began with <see cref="NetFallSoon"/>.</summary>
        internal void NetFall(ref NetReader r, byte flags, Combatant by, List<int> cells, List<int> edge)
        {
            int number = (int)r.Var();
            if (!NetCells.Read(ref r, cells, _solid.Length) || !NetCells.Read(ref r, edge, _solid.Length) || cells.Count == 0) return;
            NetExit(flags);
            if ((flags & 4) != 0 || !ChunksOn)
            {
                NetDropFall();
                _cause = by;
                _lastShotNormal = (flags & 2) != 0 ? WorldAxisT : -WorldAxisT;
                SetThrough(-_lastShotNormal);       // a wall of bricks tips against the way of the fire
                Collapses = number;
                Fall(cells);
                NetCrumble(edge);
                RebuildDirty();
                return;
            }
            if (!NetSameFall(cells))
            {
                NetDropFall();
                NetFallOf(flags, number, cells);
            }
            _netNumber = number;
            _netFallBy = by;
            _netEdge.Clear();
            _netEdge.AddRange(edge);
            _netGo = true;
            _netSince = Time.unscaledTime;
            if (_standBusy && !NetStandingRight()) { DropStanding(); _netReady = false; }     // it was made with a guess at the edge, or before a new hole
        }

        private bool NetSameFall(List<int> cells)
        {
            if (cells.Count != _netLeaves.Count) return false;
            for (int n = 0; n < cells.Count; n++) if (cells[n] != _netLeaves[n]) return false;
            return true;
        }

        /// <summary>The wall that stays, worked out ahead, with the edge that the server named in place of the guess at it.</summary>
        private void NetStandingEdge()
        {
            System.Array.Copy(_solid, _standing, _solid.Length);
            foreach (int k in _netLeaves) _standing[k] = false;
            foreach (int k in _netEdge) _standing[k] = false;
        }

        private bool NetStandingRight()
        {
            int fewer = 0;
            for (int k = 0; k < _solid.Length; k++)
            {
                if (_solid[k] == _standing[k]) continue;
                if (!_solid[k]) return false;
                fewer++;
            }
            foreach (int k in _netLeaves) if (_solid[k] && (_standing[k] || --fewer < 0)) return false;
            foreach (int k in _netEdge) if (_solid[k] && (_standing[k] || --fewer < 0)) return false;
            return fewer == 0;
        }

        /// <summary>A client's share of a fall in this frame. The way is that of single player (<see cref="DrainPendingFall"/>), only the last
        /// step waits for the server.</summary>
        private void ShowLate()
        {
            bool stubs = _pendingStubs && !_fallWaiting;
            if (!stubs && _netLeaves.Count == 0 && (_chunk != null || _map == null && !_supportDue)) return;     // nothing to do
            if (_netReady && !_netGo) return;
            if (s_netFrame != Time.frameCount) { s_netFrame = Time.frameCount; s_netMs = 0.0; }
            bool late = _netGo && Time.unscaledTime - _netSince > NetFallWait;
            if (!late && s_netMs > PrepareBudgetMs) return;
            long from = System.Diagnostics.Stopwatch.GetTimestamp();
            try
            {
                if (stubs) { Collapses = _netStubs; DrainPendingFall(); }
                else if (!MapChunks() && _netLeaves.Count > 0) ShowFall(late);
            }
            catch (System.Exception e) { NetWithoutPieces(e); }
            s_netMs += NetWorld.Ms(from);
        }

        /// <summary>Its pieces cannot be made, so what the server let go leaves without them. A wall that stays on its way down would hold
        /// up all that comes after it, and no check would look at this map again.</summary>
        private void NetWithoutPieces(System.Exception e)
        {
            Debug.LogException(e);
            _pendingStubs = _supportDue = false;
            if (_netGo)
            {
                foreach (int k in _netLeaves) SetEmpty(k % _nu, k / _nu);
                foreach (int k in _netEdge) SetEmpty(k % _nu, k / _nu);
            }
            NetDropFall();
        }

        private void ShowFall(bool late)
        {
            Collapses = _netNumber;       // it decides how the pieces are cut and how the edge crumbles
            _cause = _netFallBy;
            if (!_fallWaiting && !NetLayOut())
            {
                // nothing of it stands any more
                if (_netGo) { NetCrumble(_netEdge); RebuildDirty(); }
                NetDropFall();
                return;
            }
            if (!late) { DrainPendingFall(); return; }
            var clock = System.Diagnostics.Stopwatch.StartNew();
            while (_making != null || _pendingFall.Count > 0) PrepareFall(clock);
            LetGo(clock);
        }

        /// <summary>The server's cells are shared out to pieces as <see cref="FallInChunks"/> did it there.</summary>
        private bool NetLayOut()
        {
            if (_chunk == null) return false;
            var clock = System.Diagnostics.Stopwatch.StartNew();
            _lastShotNormal = _netSide;
            _take.Clear();
            foreach (int k in _netLeaves) if (_solid[k]) _take.Add(_chunk[k]);
            if (_take.Count == 0) return false;
            LayOut();
            foreach (int k in _netLeaves) if (_solid[k]) Lay(k % _nu, k / _nu);
            return LaidOut(clock);
        }

        /// <summary>What the edge of a fall lost on the server.</summary>
        private void NetCrumble(List<int> edge)
        {
            _dustOn = LR2WallDust.Enabled;
            foreach (int k in edge) SetEmpty(k % _nu, k / _nu);
            _dustOn = false;
        }

        private void NetFallDone()
        {
            _netStubs = Collapses;
            _netGo = _netReady = false;
            _netLeaves.Clear();
            _netEdge.Clear();
        }

        /// <summary>A fall that was being made ready does not happen, or happens otherwise.</summary>
        private void NetDropFall()
        {
            if (_fallWaiting) DropFall();
            DropStanding();
            _netGo = _netReady = false;
            _netFallBy = null;
            _netLeaves.Clear();
            _netEdge.Clear();
        }

        // ------------------------------------------------------------------------------------------------ the wall as the server has it

        internal bool NetReadAs(ref NetReader r, List<int> cells)
        {
            byte flags = r.Byte();
            if (!NetCells.Read(ref r, cells, _solid.Length)) return false;
            NetExit(flags);
            SetThrough((flags & 2) != 0 ? WorldAxisT : -WorldAxisT);
            NetStand(cells);
            return true;
        }

        internal void NetWhole()
        {
            s_net.Clear();
            NetStand(s_net);
        }

        /// <summary>Nothing but these cells is gone: no dust, no sound, nothing falls.</summary>
        private void NetStand(List<int> gone)
        {
            NetDropFall();
            _cause = null;
            var want = (bool[])_netBuilt.Clone();
            int empty = 0;
            foreach (int k in gone) if (want[k]) { want[k] = false; empty++; }
            bool same = true;
            for (int k = 0; k < want.Length; k++)
            {
                if (want[k] == _solid[k]) continue;
                same = false;
                if (_solid[k] && GameEvents.WorldLogWanted) NoteGone(k);     // the match log of this PC gets them when it begins
            }
            if (same) return;
            NetTouched = NetNew = _netHashOld = true;
            System.Array.Copy(want, _solid, want.Length);
            if (_crown != null)
                for (int i = 0; i < _nu; i++) _crown[i] = _netBuiltCrown[i] >= 0 && want[_netBuiltCrown[i] * _nu + i] ? _netBuiltCrown[i] : -1;
            _emptied = empty;
            _skinStep = 0;
            if (_chunk != null)
            {
                System.Array.Clear(_chunkSolid, 0, _chunkSolid.Length);
                for (int k = 0; k < _solid.Length; k++) if (_solid[k]) _chunkSolid[_chunk[k]]++;
            }
            _dustCells.Clear();
            if (Bricked) NetShowBricks();
            else RebuildAll();
        }
    }
}
