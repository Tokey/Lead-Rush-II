using System;
using System.Collections.Generic;
using System.Globalization;

namespace LR2.Net
{
    public enum NetJitterShape { Uniform, Normal, Pareto }
    public enum NetLossModel { Random, Bursts }

    /// <summary>B320: the simulated condition of one direction of one player's link. The model follows tc-netem: delay with
    /// jitter and correlation, loss (random or in bursts), duplication, reordering, a rate limit and lag spikes.</summary>
    [Serializable]
    public sealed class NetLink
    {
        public float delayMs;
        public float jitterMs;
        public NetJitterShape jitterShape = NetJitterShape.Normal;
        /// <summary>0 to 1: how much each jitter value follows the one before it.</summary>
        public float jitterCorrelation;
        public float lossPercent;
        public NetLossModel lossModel = NetLossModel.Random;
        /// <summary>Mean number of packets lost in a row (burst model).</summary>
        public float burstLength = 3f;
        public float duplicatePercent;
        public float reorderPercent;
        public float reorderMs = 30f;
        /// <summary>Rate limit in kbit/s; 0 means no limit.</summary>
        public float rateKbps;
        /// <summary>A lag spike about every this many seconds; 0 means none.</summary>
        public float spikeEverySeconds;
        /// <summary>Length of the spike: nothing passes for this long, then everything held arrives together.</summary>
        public float spikeMs = 300f;

        public bool IsClean => delayMs <= 0f && jitterMs <= 0f && lossPercent <= 0f && duplicatePercent <= 0f
                               && reorderPercent <= 0f && rateKbps <= 0f && spikeEverySeconds <= 0f;

        public NetLink Clone() => (NetLink)MemberwiseClone();

        /// <summary>For values that another PC sent: each is brought into the range of the CONDITIONS page
        /// (NetConsole.LinkRows), and one that is no number ends at the low end.</summary>
        public void Limit()
        {
            delayMs = In(delayMs, 0f, 2000f);
            jitterMs = In(jitterMs, 0f, 500f);
            if (!Enum.IsDefined(typeof(NetJitterShape), jitterShape)) jitterShape = NetJitterShape.Normal;
            jitterCorrelation = In(jitterCorrelation, 0f, 0.99f);
            lossPercent = In(lossPercent, 0f, 90f);
            if (!Enum.IsDefined(typeof(NetLossModel), lossModel)) lossModel = NetLossModel.Random;
            burstLength = In(burstLength, 1f, 50f);
            duplicatePercent = In(duplicatePercent, 0f, 50f);
            reorderPercent = In(reorderPercent, 0f, 50f);
            reorderMs = In(reorderMs, 0f, 500f);
            rateKbps = In(rateKbps, 0f, 10000f);
            spikeEverySeconds = In(spikeEverySeconds, 0f, 120f);
            spikeMs = In(spikeMs, 0f, 5000f);
        }

        internal static float In(float v, float min, float max) => v >= min ? (v <= max ? v : max) : min;

        public void Write(NetWriter w)
        {
            w.F32(delayMs); w.F32(jitterMs); w.Byte((byte)jitterShape); w.F32(jitterCorrelation);
            w.F32(lossPercent); w.Byte((byte)lossModel); w.F32(burstLength); w.F32(duplicatePercent);
            w.F32(reorderPercent); w.F32(reorderMs); w.F32(rateKbps); w.F32(spikeEverySeconds); w.F32(spikeMs);
        }

        public void Read(ref NetReader r)
        {
            delayMs = r.F32(); jitterMs = r.F32(); jitterShape = (NetJitterShape)r.Byte(); jitterCorrelation = r.F32();
            lossPercent = r.F32(); lossModel = (NetLossModel)r.Byte(); burstLength = r.F32(); duplicatePercent = r.F32();
            reorderPercent = r.F32(); reorderMs = r.F32(); rateKbps = r.F32(); spikeEverySeconds = r.F32(); spikeMs = r.F32();
        }

        public string Summary()
        {
            if (IsClean) return "clean";
            var ci = CultureInfo.InvariantCulture;
            string s = delayMs.ToString("0", ci) + " ms";
            if (jitterMs > 0f) s += " ±" + jitterMs.ToString("0", ci);
            if (lossPercent > 0f) s += ", " + lossPercent.ToString("0.#", ci) + "% loss" + (lossModel == NetLossModel.Bursts ? " in bursts" : "");
            if (duplicatePercent > 0f) s += ", " + duplicatePercent.ToString("0.#", ci) + "% dup";
            if (reorderPercent > 0f) s += ", " + reorderPercent.ToString("0.#", ci) + "% reorder";
            if (rateKbps > 0f) s += ", " + rateKbps.ToString("0", ci) + " kbit/s";
            if (spikeEverySeconds > 0f) s += ", spike " + spikeMs.ToString("0", ci) + " ms / " + spikeEverySeconds.ToString("0", ci) + " s";
            return s;
        }
    }

    /// <summary>B320: both directions of one player's link, plus the delay on that player's own input and display.</summary>
    [Serializable]
    public sealed class NetCondition
    {
        public string preset = "Off";
        /// <summary>Client to server.</summary>
        public NetLink up = new NetLink();
        /// <summary>Server to client.</summary>
        public NetLink down = new NetLink();
        /// <summary>Extra local latency: the player's raw input is held this long before the game reads it.</summary>
        public float inputDelayMs;

        public bool IsClean => up.IsClean && down.IsClean && inputDelayMs <= 0f;

        public NetCondition Clone() => new NetCondition { preset = preset, up = up.Clone(), down = down.Clone(), inputDelayMs = inputDelayMs };

        /// <summary>For a condition that another PC sent (see NetLink.Limit).</summary>
        public void Limit()
        {
            preset = preset ?? "Custom";
            if (preset.Length > 24) preset = preset.Substring(0, 24);
            up.Limit(); down.Limit();
            inputDelayMs = NetLink.In(inputDelayMs, 0f, 500f);
        }

        public void Write(NetWriter w) { w.String(preset); up.Write(w); down.Write(w); w.F32(inputDelayMs); }
        public void Read(ref NetReader r) { preset = r.String(); up.Read(ref r); down.Read(ref r); inputDelayMs = r.F32(); }

        public string Summary()
        {
            if (IsClean) return "clean";
            string u = up.Summary(), d = down.Summary();
            string s = u == d ? "each way " + u : "up " + u + " / down " + d;
            if (inputDelayMs > 0f) s += ", input +" + inputDelayMs.ToString("0", CultureInfo.InvariantCulture) + " ms";
            return s;
        }

        public static readonly string[] PresetNames =
        {
            "Off", "LAN", "Fibre", "Cable", "Wi-Fi", "Mobile 4G", "Far server", "Satellite", "Bad", "50 ms", "100 ms", "150 ms", "200 ms", "Custom"
        };

        /// <summary>One-way values. The round trip is the sum of both directions.</summary>
        public static NetCondition Preset(string name)
        {
            var c = new NetCondition { preset = name };
            switch (name)
            {
                case "LAN": Both(c, 1f, 0.3f, 0f); break;
                case "Fibre": Both(c, 8f, 1f, 0f); break;
                case "Cable": Both(c, 20f, 4f, 0.1f); break;
                case "Wi-Fi":
                    Both(c, 15f, 12f, 1f);
                    c.up.lossModel = c.down.lossModel = NetLossModel.Bursts;
                    c.up.jitterShape = c.down.jitterShape = NetJitterShape.Pareto;
                    c.up.spikeEverySeconds = c.down.spikeEverySeconds = 20f;
                    c.up.spikeMs = c.down.spikeMs = 200f;
                    break;
                case "Mobile 4G":
                    Both(c, 40f, 18f, 2f);
                    c.up.lossModel = c.down.lossModel = NetLossModel.Bursts;
                    c.up.jitterShape = c.down.jitterShape = NetJitterShape.Pareto;
                    c.up.reorderPercent = c.down.reorderPercent = 1f;
                    break;
                case "Far server": Both(c, 75f, 6f, 0.5f); break;
                case "Satellite": Both(c, 300f, 15f, 1f); break;
                case "Bad":
                    Both(c, 120f, 60f, 8f);
                    c.up.lossModel = c.down.lossModel = NetLossModel.Bursts;
                    c.up.duplicatePercent = c.down.duplicatePercent = 1f;
                    c.up.reorderPercent = c.down.reorderPercent = 3f;
                    break;
                case "50 ms": Both(c, 25f, 0f, 0f); break;
                case "100 ms": Both(c, 50f, 0f, 0f); break;
                case "150 ms": Both(c, 75f, 0f, 0f); break;
                case "200 ms": Both(c, 100f, 0f, 0f); break;
            }
            return c;
        }

        private static void Both(NetCondition c, float delay, float jitter, float loss)
        {
            c.up.delayMs = c.down.delayMs = delay;
            c.up.jitterMs = c.down.jitterMs = jitter;
            c.up.lossPercent = c.down.lossPercent = loss;
        }
    }

    /// <summary>B320: applies one <see cref="NetLink"/> to a stream of packets. Unreliable packets can be lost, doubled
    /// and reordered. Reliable packets are never lost and keep their order; a simulated loss adds a resend delay, as the
    /// transport underneath would. Time is passed in, so the class runs the same in a test as in the game.</summary>
    public sealed class NetConditioner
    {
        public struct Packet
        {
            public byte[] data;
            public int length;
            public bool reliable;
            public double release;
            public long order;
            public int tag;
        }

        public NetLink Link = new NetLink();
        /// <summary>Resend delay for a reliable packet that the model lost, in ms, before the link's own delay is added twice.</summary>
        public float ResendBaseMs = 100f;
        /// <summary>A rate-limited queue longer than this drops new packets (tail drop).</summary>
        public float MaxQueueMs = 400f;
        /// <summary>More unreliable packets than this are never held (the slowest link the CONDITIONS page allows holds about
        /// 2500 of the fastest sender). Reliable ones always are: a lost one would leave the two games in different states.</summary>
        public const int MaxHeld = 4096;

        public long Sent, Lost, Duplicated, Reordered, Released;
        public double LastDelayMs;

        private readonly List<Packet> _queue = new List<Packet>(64);
        private readonly NetRng _rng;
        private long _order;
        private double _lastUnreliableRelease, _lastReliableRelease, _linkFreeAt;
        private double _prevJitter;
        private bool _burstBad;
        private double _nextSpikeAt = -1.0, _spikeEnd = -1.0;

        public NetConditioner(ulong seed) { _rng = new NetRng(seed); }

        public int Queued => _queue.Count;

        public void Clear()
        {
            _queue.Clear();
            _lastUnreliableRelease = _lastReliableRelease = _linkFreeAt = 0.0;
            _burstBad = false;
            _nextSpikeAt = _spikeEnd = -1.0;
        }

        private double JitterMs()
        {
            double j = Link.jitterMs;
            if (j <= 0.0) return 0.0;
            double v;
            switch (Link.jitterShape)
            {
                case NetJitterShape.Uniform: v = _rng.Range(-j, j); break;
                case NetJitterShape.Pareto: v = Math.Min((_rng.Pareto(3.0) - 1.0) * j * 2.0, j * 10.0) - j * 0.5; break;
                default: v = Math.Max(-3.0 * j, Math.Min(3.0 * j, _rng.Normal() * j)); break;
            }
            double c = Link.jitterCorrelation;
            if (c > 0.0) v = _prevJitter * c + v * (1.0 - c);
            _prevJitter = v;
            return v;
        }

        private bool LoseOne()
        {
            double loss = Link.lossPercent * 0.01;
            if (loss <= 0.0) return false;
            if (loss >= 1.0) return true;
            if (Link.lossModel == NetLossModel.Random) return _rng.Chance(loss);
            // Gilbert model: a good state that loses nothing and a bad state that loses everything. The mean burst is
            // 1/r packets and the long-run loss is p/(p+r).
            double r = 1.0 / Math.Max(1.0, Link.burstLength);
            double p = r * loss / (1.0 - loss);
            if (_burstBad) { if (_rng.Chance(r)) _burstBad = false; }
            else if (_rng.Chance(p)) _burstBad = true;
            return _burstBad;
        }

        private double SpikeHold(double now)
        {
            if (Link.spikeEverySeconds <= 0f) { _nextSpikeAt = -1.0; return 0.0; }
            if (_nextSpikeAt < 0.0) _nextSpikeAt = now + Link.spikeEverySeconds * _rng.Range(0.5, 1.5);
            if (now >= _nextSpikeAt)
            {
                _spikeEnd = now + Link.spikeMs * 0.001;
                _nextSpikeAt = _spikeEnd + Link.spikeEverySeconds * _rng.Range(0.7, 1.3);
            }
            return now < _spikeEnd ? _spikeEnd - now : 0.0;
        }

        /// <summary>Takes a packet at time <paramref name="now"/> (seconds). The data is copied.</summary>
        public void Send(double now, byte[] data, int offset, int length, bool reliable, int tag = 0)
        {
            Sent++;
            double hold = SpikeHold(now);
            bool lost = LoseOne();
            double delay = Math.Max(0.0, Link.delayMs + JitterMs()) * 0.001;

            if (Link.rateKbps > 0f)
            {
                double start = Math.Max(now, _linkFreeAt);
                if (!reliable && (start - now) * 1000.0 > MaxQueueMs) { Lost++; return; }
                _linkFreeAt = start + (length + 28) * 8.0 / (Link.rateKbps * 1000.0);
                delay += _linkFreeAt - now;
            }

            double release;
            if (reliable)
            {
                int resends = 0;
                while (lost && resends < 5) { resends++; lost = LoseOne(); }
                delay += resends * (ResendBaseMs + 2.0 * Link.delayMs) * 0.001;
                release = Math.Max(now + hold + delay, _lastReliableRelease);
                _lastReliableRelease = release;
            }
            else
            {
                if (lost || _queue.Count >= MaxHeld) { Lost++; return; }
                release = now + hold + delay;
                if (_rng.Chance(Link.reorderPercent * 0.01))
                {
                    release += Link.reorderMs * 0.001;
                    Reordered++;
                }
                else
                {
                    release = Math.Max(release, _lastUnreliableRelease);
                    _lastUnreliableRelease = release;
                }
            }
            Add(data, offset, length, reliable, release, tag);
            if (!reliable && _rng.Chance(Link.duplicatePercent * 0.01))
            {
                Duplicated++;
                Add(data, offset, length, false, release + 0.001, tag);
            }
        }

        private void Add(byte[] data, int offset, int length, bool reliable, double release, int tag)
        {
            var copy = new byte[length];
            Buffer.BlockCopy(data, offset, copy, 0, length);
            var p = new Packet { data = copy, length = length, reliable = reliable, release = release, order = _order++, tag = tag };
            int i = _queue.Count;
            // keep the queue sorted by release time, then by arrival order
            while (i > 0 && (_queue[i - 1].release > release)) i--;
            _queue.Insert(i, p);
        }

        /// <summary>Gives the next packet whose time has come, oldest first.</summary>
        public bool TryReceive(double now, out Packet packet)
        {
            if (_queue.Count > 0 && _queue[0].release <= now)
            {
                packet = _queue[0];
                _queue.RemoveAt(0);
                Released++;
                return true;
            }
            packet = default;
            return false;
        }
    }

    /// <summary>B320: holds items for a delay that can change. Items leave in the order they came, so a falling delay
    /// releases a burst and never reorders. Used for the time delay techniques and for input latency.</summary>
    public sealed class DelayLine<T>
    {
        private struct Entry { public double pushed, release; public T item; }
        private readonly Queue<Entry> _q = new Queue<Entry>();

        public int Count => _q.Count;

        public void Push(double now, T item, double delaySeconds)
        {
            _q.Enqueue(new Entry { pushed = now, release = now + Math.Max(0.0, delaySeconds), item = item });
        }

        /// <summary>Gives the next item whose time has come. Items leave in the order they came.</summary>
        public bool TryPop(double now, out T item)
        {
            if (_q.Count > 0 && _q.Peek().release <= now)
            {
                item = _q.Dequeue().item;
                return true;
            }
            item = default;
            return false;
        }

        /// <summary>For a delay that fell: no held item waits longer than the new delay.</summary>
        public void Retime(double delaySeconds)
        {
            int n = _q.Count;
            if (n == 0) return;
            double d = Math.Max(0.0, delaySeconds);
            for (int i = 0; i < n; i++)
            {
                var e = _q.Dequeue();
                if (e.release > e.pushed + d) e.release = e.pushed + d;
                _q.Enqueue(e);
            }
        }

        public void Clear() => _q.Clear();
    }
}
