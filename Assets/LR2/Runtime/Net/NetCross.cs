// Crossplay: a phone and a PC in one match. What the two need to know about each other, and what only a phone needs.
// This file is in the PC game and in the phone version alike.
using System;
using System.Collections.Generic;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Text;
using LR2.Core;
using LR2.Game;
using UnityEngine;

namespace LR2.Net
{
    public static class NetCross
    {
        private static bool? s_asPhone, s_touch;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics() { s_asPhone = null; s_touch = null; }

        /// <summary>-lr2NetAsPhone: a check on one PC. This copy answers as a phone does and has a phone's one map.</summary>
        public static bool AsPhone => s_asPhone ??= LR2RunFlags.HasFlag("-lr2NetAsPhone");

        /// <summary>This game is the phone version (or plays its part in a check).</summary>
        public static bool Phone
        {
            get
            {
#if LR2_MOBILE
                return true;
#else
                return Application.isMobilePlatform || AsPhone;
#endif
            }
        }

        /// <summary>Played with fingers: the multiplayer screen is drawn large enough for them.</summary>
        public static bool Touch => s_touch ??= Phone || LR2RunFlags.HasFlag("-lr2Touch");

        // ================================================================ maps
        /// <summary>The phone version's one map (LR2_TestRange), for -lr2NetAsPhone.</summary>
        private const int PhoneTryMap = 3;

        /// <summary>One bit for each map that this game can load. A phone build holds fewer than a PC build.</summary>
        public static int OwnMaps
        {
            get
            {
                if (AsPhone) return 1 << PhoneTryMap;
                int mask = 0;
                for (int i = 0; i < LR2Session.MapScenes.Length && i < 32; i++)
                    if (Application.CanStreamedLevelBeLoaded(LR2Session.MapScenes[i])) mask |= 1 << i;
                return mask;
            }
        }

        public static bool Has(int mask, int map) => map >= 0 && map < 32 && (mask & (1 << map)) != 0;

        /// <summary>The maps that the server and every player of the lobby have.</summary>
        public static int CommonMaps(NetLobby lobby)
        {
            int mask = lobby.hostMaps;
            for (int i = 0; i < lobby.players.Count; i++) mask &= lobby.players[i].maps;
            return mask;
        }

        /// <summary>The lobby's map picker: the next combat map that everyone has.</summary>
        public static int StepMap(NetLobby lobby, int from, int step)
        {
            int common = CommonMaps(lobby), n = LR2Session.MapScenes.Length, next = Mathf.Clamp(from, 0, n - 1), dir = step < 0 ? -1 : 1;
            for (int i = 0; i < n; i++)
            {
                next = (next + dir + n) % n;
                if (LR2Session.IsCombatMap(next) && Has(common, next)) return next;
            }
            return from;
        }

        /// <summary>What the others read while a phone host is in the background.</summary>
        public const string HostPausedText = "The host's phone is paused.";

        /// <summary>Takes the line about a changed map off the lobby, if it is still the one shown.</summary>
        public static void DropFitNotice(NetLobby lobby)
        {
            if (lobby.fitNotice != null && lobby.notice == lobby.fitNotice) lobby.notice = "";
            lobby.fitNotice = null;
        }

        /// <summary>Host, in the lobby: a map that somebody does not have gives way to one that all have, and the lobby says so.</summary>
        public static void FitMap(NetLobby lobby)
        {
            if (lobby.inMatch) return;
            int common = CommonMaps(lobby);
            // the line stays only as long as its reason: the player without the map is still there, and the map is still the new one
            if (lobby.fitNotice != null && (Has(common, lobby.fitFrom) || lobby.mapIndex != lobby.fitTo)) DropFitNotice(lobby);
            if (Has(common, lobby.mapIndex)) return;
            for (int i = 0; i < LR2Session.MapScenes.Length; i++)
            {
                if (!Has(common, i) || !LR2Session.IsCombatMap(i)) continue;
                string who = null;
                foreach (var p in lobby.players) if (!Has(p.maps, lobby.mapIndex)) { who = p.phone ? "a phone" : p.name; break; }
                lobby.fitFrom = lobby.mapIndex; lobby.fitTo = i;
                lobby.notice = lobby.fitNotice = "Map changed to " + NetSession.MapName(i) + (who != null ? ": " + who + " does not have " + NetSession.MapName(lobby.mapIndex) + "." : ".");
                lobby.mapIndex = i;
                return;
            }
        }

        // ================================================================ what a phone does differently in a match
        /// <summary>A phone that hosts for somebody else: far soldiers keep their whole pose, because the other player's shots
        /// are judged against it.</summary>
        public static bool PhoneServesOthers
        {
            get
            {
                if (!Phone || !NetSession.IsServer) return false;
                var players = NetSession.Instance.Lobby.players;
                for (int i = 0; i < players.Count; i++) if (players[i].peer >= 0) return true;
                return false;
            }
        }

        /// <summary>The match's frame cap. A phone keeps its own lower limit, or it would heat up.</summary>
        public static int FrameCap(int match, int own) => !Phone ? match : Math.Min(match, own > 0 ? own : 60);

        // ================================================================ addresses
        /// <summary>This device's IPv4 addresses, for the lobby of a host: a phone has no other simple way to show them.</summary>
        public static string Addresses()
        {
            var found = new List<string>();
            try
            {
                foreach (var a in Unicast()) found.Add(a.Address.ToString());
            }
            catch (Exception e) { Debug.Log("[LR2] net: no list of network interfaces (" + e.Message + ")"); }
            if (found.Count == 0)
            {
                // picks the way out without sending anything
                try
                {
                    using (var s = new Socket(AddressFamily.InterNetwork, SocketType.Dgram, ProtocolType.Udp))
                    {
                        s.Connect("192.0.2.1", 9);
                        if (s.LocalEndPoint is IPEndPoint ep && !IPAddress.Any.Equals(ep.Address)) found.Add(ep.Address.ToString());
                    }
                }
                catch (Exception e) { Debug.Log("[LR2] net: no own address (" + e.Message + ")"); }
            }
            // home networks first, and no more than the line holds
            found.Sort((x, y) => Rank(x).CompareTo(Rank(y)));
            if (found.Count > 3) found.RemoveRange(3, found.Count - 3);
            return string.Join("  or  ", found);
        }

        private static int Rank(string a) => a.StartsWith("192.168.") ? 0 : a.StartsWith("10.") ? 1 : 2;

        private static IEnumerable<UnicastIPAddressInformation> Unicast()
        {
            foreach (var nic in NetworkInterface.GetAllNetworkInterfaces())
            {
                if (nic.OperationalStatus != OperationalStatus.Up || nic.NetworkInterfaceType == NetworkInterfaceType.Loopback) continue;
                foreach (var a in nic.GetIPProperties().UnicastAddresses)
                {
                    if (a.Address.AddressFamily != AddressFamily.InterNetwork || IPAddress.IsLoopback(a.Address)) continue;
                    var b = a.Address.GetAddressBytes();
                    if (b[0] == 169 && b[1] == 254) continue; // an interface without a network
                    yield return a;
                }
            }
        }

        /// <summary>The broadcast address of each local network. The general 255.255.255.255 leaves by one interface only, so a
        /// hotspot or a PC with virtual adapters would be missed.</summary>
        public static List<IPAddress> Broadcasts()
        {
            var list = new List<IPAddress>();
            try
            {
                foreach (var a in Unicast())
                {
                    var ip = a.Address.GetAddressBytes();
                    var mask = a.IPv4Mask != null ? a.IPv4Mask.GetAddressBytes() : null;
                    if (mask == null || mask.Length != 4 || mask[0] == 0) continue;
                    for (int i = 0; i < 4; i++) ip[i] |= (byte)~mask[i];
                    var to = new IPAddress(ip);
                    if (!list.Contains(to)) list.Add(to);
                }
            }
            catch (Exception e) { Debug.Log("[LR2] net: no subnet broadcast (" + e.Message + ")"); }
            return list;
        }
    }

    public sealed partial class NetSession
    {
        /// <summary>Longer in the background than this and the others have long given up waiting.</summary>
        private const double AwaySeconds = 20.0;
        private DateTime _pausedAt;
        private bool _paused;

        // Android stops the game loop of an app in the background. Without a word the match would just freeze for the others.
        private void OnApplicationPause(bool pause)
        {
            if (!Application.isMobilePlatform || Role == NetRole.Off) { _paused = false; return; }
            if (pause)
            {
                _paused = true;
                _pausedAt = DateTime.UtcNow; // the wall clock: a sleeping phone stops the others
                if (Role != NetRole.Host) return;
                Lobby.hostPaused = true;
                Lobby.version++;
                foreach (var p in Lobby.players) if (p.peer >= 0) SendLobbyStateTo(p); // now: no frame follows
                return;
            }
            if (!_paused) return;
            _paused = false;
            if ((DateTime.UtcNow - _pausedAt).TotalSeconds > AwaySeconds)
                Leave(Role == NetRole.Host ? "You were away too long. The game was closed." : "You were away. Join again to get back in.");
            else if (Role == NetRole.Host) { Lobby.hostPaused = false; MarkLobby(); }
        }
    }
}
