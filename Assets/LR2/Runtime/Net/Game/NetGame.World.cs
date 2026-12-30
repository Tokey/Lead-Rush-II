// B329: what breaks in a network match. LR2.World.NetWorld knows what broke and shows it; this file gives it a number, cuts it to fit
// a packet and decides who gets what. Everything goes over the reliable channel, which keeps the order.
//
// The worst case, a grenade in the corner of a thin wooden room with 12 players (NetCells, made-up walls of 6 x 3 m): four holes of up to
// 1.2 m radius and eight props 0.6 kB, then two of the walls come down, 0.6 kB. That is two packets for each player and 13 kB from the
// server for the eleven others, once. A round that takes a few cells: about 30 bytes. A joiner with 40 broken walls: 5 kB.
using System;
using LR2.Core;
using LR2.World;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace LR2.Net
{
    public sealed partial class NetGame
    {
        /// <summary>Bytes in one message. With its head it fits the smallest packet, so the network library cuts nothing.</summary>
        private const int WorldPart = 980;
        private const byte WorldState = 1, WorldAll = 2, WorldFirst = 4, WorldLast = 8;
        private const double CheckSeconds = 5.0, CheckWaits = 5.0;
        private const float CheckAfterFall = 1f;
        private const int MapSetUpFrames = 4;
        private const int MaxAsks = 5;

        /// <summary>The match this object plays. The lobby can be at the next one already.</summary>
        private int _matchNo;
        /// <summary>Server: the message sent last. Client: the one that came last.</summary>
        private uint _worldNo;
        private bool _worldStarted;
        private readonly NetWriter _worldIn = new NetWriter(2048);
        private int _sayLoadedIn, _worldAsks;
        private double _nextWorldCheck, _worldAskAt;
        private long _worldBytes;
        private int _worldBiggest;

        /// <summary>For the report of a scripted run.</summary>
        public string WorldNote => NetWorld.Note() + "; messages " + _worldNo + ", bytes " + _worldBytes + ", the biggest " + _worldBiggest;

        private void ResetWorld(Scene scene)
        {
            _worldNo = 0; _worldStarted = false; _worldIn.Reset();
            _worldAsks = 0; _worldAskAt = 0.0;
            _worldBytes = 0; _worldBiggest = 0;
            _nextWorldCheck = NetTime.Now + CheckSeconds;
            NetWorld.Number(scene);
            if (LR2Edition.Research && NetWorld.Decides && LR2RunFlags.HasFlag("-lr2NetWallShots"))
                StartCoroutine(NetWallTest.Run(Mathf.Max(1, (int)LR2RunFlags.Number("-lr2NetWallShots", 4f))));
        }

        // ================================================================ server
        /// <summary>What broke since the last call goes to everyone who plays; one message with one number, in parts when it is long.</summary>
        private void ServerWorld(bool mayCheck)
        {
            if (!NetWorld.Decides) return;
            var w = NetWorld.Collect();
            if (mayCheck) ServerWorldCheck();
            if (w.Length == 0) return;
            _worldNo++;
            SendWorld(w, 0, null);
            w.Reset();
        }

        /// <summary>Every 5 s, when something broke or somebody got the map, the clients compare their map with this one. A moment without a
        /// wall on its way down is waited for, but not for long.</summary>
        private void ServerWorldCheck()
        {
            double now = NetTime.Now;
            if (now < _nextWorldCheck || (NetWorld.Unchanged && !NetWorld.LogChecks)) return;
            if (Time.unscaledTime - NetWorld.FellAt < CheckAfterFall && now < _nextWorldCheck + CheckWaits) return;
            _nextWorldCheck = now + CheckSeconds;
            NetWorld.WriteCheck(_matchNo, _worldNo + 1);
        }

        private void SendWorld(NetWriter from, byte kind, NetPlayer to)
        {
            _worldBiggest = Math.Max(_worldBiggest, from.Length);
            for (int at = 0; at < from.Length;)
            {
                int n = Math.Min(WorldPart, from.Length - at);
                var w = _s.Begin(NetMsg.World);
                w.U16((ushort)_matchNo);
                w.Byte((byte)(kind | (at == 0 ? WorldFirst : 0) | (at + n == from.Length ? WorldLast : 0)));
                w.Var(_worldNo);
                w.Bytes(from.Data, at, n);
                at += n;
                if (to != null) { _s.SendTo(to, w, true); _worldBytes += w.Length; continue; }
                foreach (var p in _s.Lobby.players)
                    if (p.peer >= 0 && p.loaded) { _s.SendTo(p, w, true); _worldBytes += w.Length; }
            }
        }

        /// <summary>The map as it stands, for one player. Everything up to message <see cref="_worldNo"/> is in it.</summary>
        private void SendWorldState(NetPlayer to, bool all)
        {
            if (NetWorld.Decides) SendWorld(NetWorld.State(all), (byte)(WorldState | (all ? WorldAll : 0)), to);
        }

        private void ServerWorldAsked(NetPlayer from, ref NetReader r)
        {
            int match = r.U16();
            var e = Find(from.id);
            double now = NetTime.Now;
            if (!r.Ok || match != (ushort)_matchNo || !NetWorld.Decides || !from.loaded || e == null || now < e.worldAskAt) return;
            e.worldAskAt = now + 3.0;
            Debug.LogWarning("[LR2] B329 net walls: " + from.name + " asks for the whole map.");
            ServerWorld(false);
            SendWorldState(from, true);
        }

        // ================================================================ client
        /// <summary>The server sends the map as it stands when it hears this, so it is said when this PC's map has set itself up.</summary>
        private void SayLoaded()
        {
            var w = _s.Begin(NetMsg.Loaded);
            w.U16((ushort)_matchNo);
            _s.SendToServer(w, true);
        }

        private void ClientWorld()
        {
            if (_sayLoadedIn > 0 && --_sayLoadedIn == 0) SayLoaded();
            if (NetWorld.Shows) NetWorld.Step(_matchNo);
        }

        private void ReadWorld(ref NetReader r)
        {
            int match = r.U16();
            byte kind = r.Byte();
            uint number = r.Var();
            if (!r.Ok || match != (ushort)_matchNo || !NetWorld.Shows) return;
            if ((kind & WorldFirst) != 0) _worldIn.Reset();
            _worldIn.Bytes(r.Data, r.Pos, r.Remaining);
            if ((kind & WorldLast) == 0) return;
            _worldBytes += _worldIn.Length;
            _worldBiggest = Math.Max(_worldBiggest, _worldIn.Length);
            if ((kind & WorldState) != 0)
            {
                NetWorld.ShowState(_worldIn, (kind & WorldAll) != 0);
                _worldNo = number;
                _worldStarted = true;
                return;
            }
            if (!_worldStarted) return;
            if (number != _worldNo + 1)
            {
                // the channel keeps the order and loses nothing, so this does not happen; if it does, the whole map puts it right. What
                // has come is shown all the same: an entry only takes away, so it is right without the one before it
                Debug.LogError("[LR2] B329 net walls: message " + number + " came after " + _worldNo + ". Asking for the whole map.");
                AskWorld();
            }
            _worldNo = number;
            NetWorld.Take(_worldIn, number);
        }

        /// <summary>This map is not the server's any more: it sends all of it.</summary>
        internal void AskWorld()
        {
            double now = NetTime.Now;
            if (_server || _worldAsks >= MaxAsks || now < _worldAskAt) return;
            _worldAsks++;
            _worldAskAt = now + 4.0;
            var w = _s.Begin(NetMsg.WorldAsk);
            w.U16((ushort)_matchNo);
            _s.SendToServer(w, true);
        }
    }
}
