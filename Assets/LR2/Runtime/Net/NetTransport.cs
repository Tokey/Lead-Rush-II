using System;
using System.Collections.Generic;
using System.Net;
using System.Net.Sockets;
using LiteNetLib;
using LiteNetLib.Utils;

namespace LR2.Net
{
    /// <summary>B320: what the session needs from a transport. LiteNetLib is the one in use; a relay or a platform
    /// transport can replace it later without touching the session or the game code.</summary>
    public interface INetTransport
    {
        bool StartHost(int port, int maxPeers);
        bool StartClient();
        void Connect(string address, int port, byte[] hello, int helloLength);
        void Poll();
        void Stop();
        void Send(int peer, byte[] data, int length, bool reliable);
        void Disconnect(int peer, byte[] reason, int reasonLength);
        void SendUnconnected(IPEndPoint to, byte[] data, int length);
        void Broadcast(byte[] data, int length, int port);
        int LocalPort { get; }
        int TransportRtt(int peer);
        /// <summary>Milliseconds since this peer was last heard. A living connection is heard twice a second.</summary>
        float SilentMs(int peer);
        INetTransportEvents Events { get; set; }
    }

    public interface INetTransportEvents
    {
        /// <summary>Host: a client asks to connect. Return null to accept, or the reason for the refusal.</summary>
        byte[] OnConnectRequest(byte[] hello, int offset, int length, IPEndPoint from);
        void OnConnected(int peer, IPEndPoint address);
        void OnDisconnected(int peer, string reason, byte[] data, int offset, int length);
        void OnData(int peer, byte[] data, int offset, int length, bool reliable);
        void OnUnconnected(IPEndPoint from, byte[] data, int offset, int length, bool broadcast);
    }

    /// <summary>B320: LiteNetLib (MIT, RevenantX) as the transport: reliable ordered and unreliable datagrams over UDP.</summary>
    public sealed class LiteNetTransport : INetTransport, INetEventListener
    {
        private NetManager _net;
        private readonly Dictionary<int, NetPeer> _peers = new Dictionary<int, NetPeer>();
        private int _maxPeers = 16;
        private bool _host;

        public INetTransportEvents Events { get; set; }
        public int LocalPort => _net != null ? _net.LocalPort : 0;

        private NetManager Make()
        {
            return new NetManager(this)
            {
                AutoRecycle = true,
                UnconnectedMessagesEnabled = true,
                BroadcastReceiveEnabled = true,
                IPv6Enabled = false,
                UpdateTime = 5,
                PingInterval = 500,
                // long enough for a scene load on a slow disk and for the worst simulated stall
                DisconnectTimeout = 20000,
                ReuseAddress = true,
            };
        }

        // the picture tour (LR2UiTour) stays on this PC: no question from the firewall and no answer to other PCs
        private bool Bind(int port) => LR2.World.LR2UiTour.Active
            ? _net.Start(System.Net.IPAddress.Loopback, System.Net.IPAddress.IPv6Loopback, port)
            : _net.Start(port);

        public bool StartHost(int port, int maxPeers)
        {
            Stop();
            _host = true;
            _maxPeers = maxPeers;
            _net = Make();
            return Bind(port);
        }

        public bool StartClient()
        {
            Stop();
            _host = false;
            _net = Make();
            return Bind(0);
        }

        public void Connect(string address, int port, byte[] hello, int helloLength)
        {
            if (_net == null) return;
            var w = new NetDataWriter();
            w.Put(hello, 0, helloLength);
            _net.Connect(address, port, w);
        }

        public void Poll() => _net?.PollEvents();

        public void Stop()
        {
            if (_net != null) _net.Stop(true);
            _net = null;
            _peers.Clear();
        }

        public void Send(int peer, byte[] data, int length, bool reliable)
        {
            if (_peers.TryGetValue(peer, out var p))
                p.Send(data, 0, length, reliable ? DeliveryMethod.ReliableOrdered : DeliveryMethod.Unreliable);
        }

        public void Disconnect(int peer, byte[] reason, int reasonLength)
        {
            if (_net == null || !_peers.TryGetValue(peer, out var p)) return;
            if (reason != null && reasonLength > 0) _net.DisconnectPeer(p, reason, 0, reasonLength);
            else _net.DisconnectPeer(p);
        }

        public void SendUnconnected(IPEndPoint to, byte[] data, int length) => _net?.SendUnconnectedMessage(data, 0, length, to);
        public void Broadcast(byte[] data, int length, int port) => _net?.SendBroadcast(data, 0, length, port);
        public int TransportRtt(int peer) => _peers.TryGetValue(peer, out var p) ? p.RoundTripTime : 0;
        public float SilentMs(int peer) => _peers.TryGetValue(peer, out var p) ? p.TimeSinceLastPacket : float.MaxValue;

        // ---------------------------------------------------------------- LiteNetLib callbacks
        void INetEventListener.OnPeerConnected(NetPeer peer)
        {
            _peers[peer.Id] = peer;
            Events?.OnConnected(peer.Id, peer.Address != null ? new IPEndPoint(peer.Address, peer.Port) : null);
        }

        void INetEventListener.OnPeerDisconnected(NetPeer peer, DisconnectInfo info)
        {
            _peers.Remove(peer.Id);
            byte[] data = null; int offset = 0, length = 0;
            if (info.AdditionalData != null && info.AdditionalData.AvailableBytes > 0)
            {
                data = info.AdditionalData.RawData;
                offset = info.AdditionalData.Position;
                length = info.AdditionalData.AvailableBytes;
            }
            Events?.OnDisconnected(peer.Id, info.Reason.ToString(), data, offset, length);
        }

        void INetEventListener.OnNetworkError(IPEndPoint endPoint, SocketError socketError)
        {
            UnityEngine.Debug.LogWarning("[LR2] B320 net: socket error " + socketError);
        }

        void INetEventListener.OnNetworkReceive(NetPeer peer, NetPacketReader reader, byte channelNumber, DeliveryMethod deliveryMethod)
        {
            Events?.OnData(peer.Id, reader.RawData, reader.Position, reader.AvailableBytes, deliveryMethod == DeliveryMethod.ReliableOrdered);
        }

        void INetEventListener.OnNetworkReceiveUnconnected(IPEndPoint remoteEndPoint, NetPacketReader reader, UnconnectedMessageType messageType)
        {
            Events?.OnUnconnected(remoteEndPoint, reader.RawData, reader.Position, reader.AvailableBytes, messageType == UnconnectedMessageType.Broadcast);
        }

        void INetEventListener.OnNetworkLatencyUpdate(NetPeer peer, int latency) { }

        void INetEventListener.OnConnectionRequest(ConnectionRequest request)
        {
            if (!_host || _net.ConnectedPeersCount >= _maxPeers)
            {
                request.Reject(System.Text.Encoding.UTF8.GetBytes("The server is full."));
                return;
            }
            var d = request.Data;
            byte[] refusal = Events != null ? Events.OnConnectRequest(d.RawData, d.Position, d.AvailableBytes, request.RemoteEndPoint) : null;
            if (refusal == null) request.Accept();
            else request.Reject(refusal);
        }
    }

    /// <summary>B320: one clock for everything in the network code. It does not stop with the game's time scale.</summary>
    public static class NetTime
    {
        private static readonly System.Diagnostics.Stopwatch Watch = System.Diagnostics.Stopwatch.StartNew();
        /// <summary>Seconds since the program started, from the system's steady clock.</summary>
        public static double Now => Watch.Elapsed.TotalSeconds;
    }
}
