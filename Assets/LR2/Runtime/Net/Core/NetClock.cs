using System;

namespace LR2.Net
{
    /// <summary>B320: smoothed round trip time and its variation, from ping answers.</summary>
    public sealed class RttEstimator
    {
        public double Rtt { get; private set; }
        public double Jitter { get; private set; }
        public double Last { get; private set; }
        public double Min { get; private set; } = double.MaxValue;
        public int Samples { get; private set; }

        private double _best = double.MaxValue;

        public void Reset() { Rtt = Jitter = Last = 0.0; Min = double.MaxValue; Samples = 0; _best = double.MaxValue; }

        /// <summary>An answer that came this frame. After a PC has loaded a map the answers of the whole load come together: they
        /// count as one measurement, the shortest of them, or the ping would be seconds too high at the start of the match.</summary>
        public void Offer(double rttSeconds) { if (rttSeconds < _best) _best = rttSeconds; }

        /// <summary>Once a frame: takes the measurement of the answers since the last call, if there were any.</summary>
        public void Take()
        {
            if (_best == double.MaxValue) return;
            Add(_best);
            _best = double.MaxValue;
        }

        /// <summary>No connection lives that long without a word.</summary>
        public const double MaxSeconds = 60.0;

        public void Add(double rttSeconds)
        {
            if (!(rttSeconds >= 0.0 && rttSeconds <= MaxSeconds)) return; // written so that a value that is no number goes out too
            Last = rttSeconds;
            if (rttSeconds < Min) Min = rttSeconds;
            if (Samples == 0) { Rtt = rttSeconds; Jitter = 0.0; }
            else
            {
                // the same gains as TCP (RFC 6298): 1/8 for the mean, 1/4 for the variation
                Jitter += (Math.Abs(rttSeconds - Rtt) - Jitter) * 0.25;
                Rtt += (rttSeconds - Rtt) * 0.125;
            }
            Samples++;
        }
    }

    /// <summary>B320: the client's clock for showing other players. It runs on the server's timeline, a set delay behind
    /// the newest snapshot, and speeds up or slows down a little to stay there. The time it gives is the exact time the
    /// picture shows, which the client sends with its commands as the view time.</summary>
    public sealed class PlaybackClock
    {
        /// <summary>The time on the server's timeline that the picture shows now.</summary>
        public double Time { get; private set; }
        /// <summary>Server time of the newest snapshot minus the local time it arrived, smoothed.</summary>
        public double Offset { get; private set; }
        /// <summary>Smoothed variation of snapshot arrival, in seconds.</summary>
        public double ArrivalJitter { get; private set; }
        public double NewestSnapshotTime { get; private set; }
        public double NewestArrival { get; private set; }
        public double Interval { get; private set; } = 1.0 / 60.0;
        public bool Started { get; private set; }
        public int Snaps { get; private set; }
        public double LastRate { get; private set; } = 1.0;

        private double _lastArrival = -1.0, _lastSnapTime;

        public void Reset() { Started = false; Time = 0.0; Offset = 0.0; ArrivalJitter = 0.0; _lastArrival = -1.0; Snaps = 0; }

        /// <summary>Tells the clock about a snapshot that arrived at <paramref name="localNow"/>.</summary>
        public void OnSnapshot(double snapshotTime, double localNow, int ticksSinceLast = 1)
        {
            double offset = snapshotTime - localNow;
            if (!Started)
            {
                Offset = offset;
                NewestSnapshotTime = snapshotTime;
            }
            else
            {
                if (snapshotTime <= NewestSnapshotTime) return; // old or doubled
                if (_lastArrival >= 0.0)
                {
                    double sent = snapshotTime - _lastSnapTime, came = localNow - _lastArrival;
                    // lost snapshots leave a gap of several intervals: the gap is divided by the ticks it spans
                    int ticks = ticksSinceLast < 1 ? 1 : (ticksSinceLast > 60 ? 60 : ticksSinceLast);
                    Interval += (sent / ticks - Interval) * 0.1;
                    ArrivalJitter += (Math.Abs(came - sent) - ArrivalJitter) * 0.1;
                }
                // a large jump (a stall, or the server changed its outgoing delay) is taken at once
                if (Math.Abs(offset - Offset) > 0.25) Offset = offset;
                else Offset += (offset - Offset) * 0.1;
                NewestSnapshotTime = snapshotTime;
            }
            NewestArrival = localNow;
            _lastArrival = localNow;
            _lastSnapTime = snapshotTime;
        }

        /// <summary>The server's present as far as the client can tell from arrivals (it is one trip old).</summary>
        public double ArrivedNow(double localNow) => localNow + Offset;

        /// <summary>Moves the clock by one frame toward "arrived time minus delay".</summary>
        public double Advance(double localNow, double frameSeconds, double delaySeconds)
        {
            double target = ArrivedNow(localNow) - delaySeconds;
            if (!Started)
            {
                if (NewestArrival <= 0.0 && NewestSnapshotTime <= 0.0) return Time;
                Started = true;
                Time = target;
                return Time;
            }
            double error = target - Time;
            if (Math.Abs(error) > 0.4)
            {
                Time = target;
                Snaps++;
                LastRate = 1.0;
                return Time;
            }
            // close the error over about half a second, never faster than 10 percent off real time
            double rate = 1.0 + Math.Max(-0.1, Math.Min(0.1, error * 2.0));
            LastRate = rate;
            Time += frameSeconds * rate;
            return Time;
        }

        /// <summary>The interpolation delay for the adaptive mode: one snapshot interval plus a multiple of the jitter.</summary>
        public double AdaptiveDelay(double jitterFactor, double minSeconds, double maxSeconds)
        {
            double d = Interval + ArrivalJitter * jitterFactor;
            return Math.Max(minSeconds, Math.Min(maxSeconds, d));
        }
    }

    /// <summary>B320: a ring of time-stamped values, newest last, for snapshots and for the history that time warp reads.</summary>
    public sealed class TimedRing<T>
    {
        private readonly double[] _time;
        private readonly T[] _value;
        private int _start, _count;

        public TimedRing(int capacity) { _time = new double[capacity]; _value = new T[capacity]; }

        public int Count => _count;
        public int Capacity => _time.Length;
        public void Clear() { _start = 0; _count = 0; }

        public double TimeAt(int i) => _time[(_start + i) % _time.Length];
        public T ValueAt(int i) => _value[(_start + i) % _time.Length];
        public ref T RefAt(int i) => ref _value[(_start + i) % _time.Length];
        public double NewestTime => _count > 0 ? TimeAt(_count - 1) : double.MinValue;
        public double OldestTime => _count > 0 ? TimeAt(0) : double.MaxValue;
        public T Newest => _count > 0 ? ValueAt(_count - 1) : default;

        /// <summary>Adds a value. A value older than the newest is put in its place; one with a known time is ignored.</summary>
        public bool Add(double time, T value)
        {
            int cap = _time.Length;
            if (_count > 0 && time <= NewestTime)
            {
                // late arrival: find its place
                int at = _count;
                while (at > 0 && TimeAt(at - 1) > time) at--;
                if (at > 0 && TimeAt(at - 1) == time) return false;
                if (_count == cap)
                {
                    if (at == 0) return false; // older than everything kept
                    _start = (_start + 1) % cap; _count--; at--;
                }
                for (int i = _count; i > at; i--)
                {
                    int dst = (_start + i) % cap, src = (_start + i - 1) % cap;
                    _time[dst] = _time[src]; _value[dst] = _value[src];
                }
                int slot = (_start + at) % cap;
                _time[slot] = time; _value[slot] = value;
                _count++;
                return true;
            }
            if (_count == cap) { _start = (_start + 1) % cap; _count--; }
            int idx = (_start + _count) % cap;
            _time[idx] = time; _value[idx] = value;
            _count++;
            return true;
        }

        /// <summary>Finds the two entries around <paramref name="time"/>. Returns false when the ring is empty.
        /// <paramref name="t"/> is 0 at <paramref name="a"/> and 1 at <paramref name="b"/>; it is below 0 or above 1 when
        /// the time is outside the ring, and then a and b are the two entries at that end.</summary>
        public bool Bracket(double time, out int a, out int b, out double t)
        {
            a = b = 0; t = 0.0;
            if (_count == 0) return false;
            if (_count == 1) { t = 0.0; return true; }
            int hi = _count - 1;
            if (time >= TimeAt(hi)) { a = hi - 1; b = hi; }
            else if (time <= TimeAt(0)) { a = 0; b = 1; }
            else
            {
                int lo = 0;
                while (hi - lo > 1)
                {
                    int mid = (lo + hi) >> 1;
                    if (TimeAt(mid) <= time) lo = mid; else hi = mid;
                }
                a = lo; b = hi;
            }
            double ta = TimeAt(a), tb = TimeAt(b);
            t = tb > ta ? (time - ta) / (tb - ta) : 0.0;
            return true;
        }
    }
}
