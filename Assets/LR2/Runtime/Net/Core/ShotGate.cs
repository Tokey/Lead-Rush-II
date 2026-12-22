using System;

namespace LR2.Net
{
    /// <summary>
    /// B320: could this gun have fired the rounds another PC reports? A player's own PC decides when it shoots, reloads and changes
    /// the weapon, and the server hears of it late, in bursts, or (a reload that a sprint cut short, a key press in a lost packet)
    /// not at all. So the server does not count along; it asks whether any way of playing explains the report. For each number of
    /// rounds fired since the last reload it keeps the earliest time at which the newest round can have left the barrel. A round is
    /// refused when all of these times lie in the future. An honest player's game is one of those ways, so an honest round passes.
    /// </summary>
    public sealed class ShotGate
    {
        public enum Refusal : byte { None, Rate, Draw, Reload, Pellets }

        /// <summary>The shortest times this gun allows, in seconds.</summary>
        public struct Gun
        {
            /// <summary>Between two rounds; from a round to the first one of a new magazine; from a round of another weapon to
            /// the first one of this gun.</summary>
            public double interval, reload, draw;
            public int magazine, pellets;
        }

        /// <summary>Shot reports in one packet of commands, and how many a client keeps until the server has answered them.</summary>
        public const int ReportsPerPacket = 8, MaxWaiting = 64;
        public const int Slots = 8;
        /// <summary>Any packet may take this much longer than another: changing delays, a slow frame on either PC.</summary>
        private const double Patience = 1.0;
        /// <summary>No honest report is explained by more than this: the rounds a client keeps take less time to fire, and a
        /// connection that is silent for 20 s ends. Without it a changed client could save up time for a whole match.</summary>
        private const double Longest = 30.0;
        /// <summary>The clocks of two PCs do not run at the same speed.</summary>
        private const double Margin = 0.9;
        private const double Never = double.PositiveInfinity, Always = double.NegativeInfinity;

        // [slot][n]: the earliest time of the newest round, if n rounds have left this gun since its last reload
        private readonly double[][] _at = new double[Slots][];
        private double[] _next = new double[32];
        private int _slot = -1, _pelletsLeft;
        private double _lifeBegan, _died = Never;
        private double _lastPacket, _late, _bestTrip = Never, _toldUntil = Always;
        private uint _newest;

        public ShotGate(double now) { _lifeBegan = _lastPacket = now; }

        /// <summary>The player is dead in this frame.</summary>
        public void Dead(double now) => _died = Math.Min(_died, now);

        /// <summary>A new life: every magazine is full and the first weapon is in the hand.</summary>
        public void NewLife(double now)
        {
            foreach (var at in _at) if (at != null) Fill(at);
            _slot = -1; _pelletsLeft = 0;
            _lifeBegan = now;
            // A dead player's PC sends nothing: that is no outage. Silence that began before the death is one.
            if (_lastPacket > _died) _lastPacket = now;
            _died = Never;
        }

        /// <summary>A packet of commands came in. Returns the earliest time at which a round that the server first hears of in this
        /// packet can have been fired.</summary>
        /// <param name="command">number of the newest command in it</param>
        /// <param name="room">the packet could have held more reports, so nothing waits behind it</param>
        public double PacketCame(double now, uint command, bool room, double roundTrip)
        {
            // After a time without packets, what the player did in it comes in late by up to that time. A queue that grows
            // somewhere on the way shows in the round trip.
            double gap = now - _lastPacket;
            _lastPacket = now;
            if (roundTrip > 0.0) _bestTrip = Math.Min(_bestTrip, roundTrip);
            _late = Math.Max(_late - gap * 0.25, Math.Max(gap, roundTrip - _bestTrip));

            // A packet with room for more holds every round fired until it was sent; what comes later was fired later. Rounds
            // that wait behind a full packet can be much older: they go out when the answer to the first ones is there.
            double since = _toldUntil;
            int newer = (int)(command - _newest);
            if (room && newer >= 0) _toldUntil = now - Patience - _late;
            if (newer > 0) _newest = command;
            return Math.Max(since, now - Longest);
        }

        /// <summary>May the bullet of this report fly? <paramref name="since"/> is the answer of <see cref="PacketCame"/> for its
        /// packet.</summary>
        public Refusal Take(double now, double since, in Gun gun, int slot, int pellet)
        {
            if (pellet > 0)
            {
                // the other pellets of a round come right behind the first
                if (slot != _slot || _pelletsLeft <= 0) return Refusal.Pellets;
                _pelletsLeft--;
                return Refusal.None;
            }
            _pelletsLeft = 0;

            int most = Math.Max(1, gun.magazine) + 1; // one more than the magazine: a reload before it is empty keeps a round in the barrel
            var at = _at[slot];
            if (at == null || at.Length != most + 1) { at = _at[slot] = new double[most + 1]; Fill(at); }
            if (_next.Length < at.Length) _next = new double[at.Length];

            double interval = gun.interval * Margin;
            double last = Earliest(at);
            double drawn = _slot >= 0 && _slot != slot ? Earliest(_at[_slot]) + gun.draw : Always;

            bool possible = false;
            _next[0] = Never;
            for (int n = 0; n < most; n++)
            {
                double t = Math.Max(since, Math.Max(at[n] + interval, drawn));
                // or it is the first of a new magazine (put in before the gun was put away, or after it was drawn again)
                if (n == 0) t = Math.Min(t, Math.Max(since, Math.Max(last + gun.reload, drawn)));
                _next[n + 1] = t <= now ? t : Never;
                possible |= t <= now;
            }
            if (!possible) return drawn > now ? Refusal.Draw : last + interval > now ? Refusal.Rate : Refusal.Reload;

            Array.Copy(_next, at, at.Length);
            if (since < _lifeBegan) at[0] = Earliest(at); // perhaps from before the last death: then the new magazine is still full
            _slot = slot;
            _pelletsLeft = Math.Max(0, gun.pellets - 1);
            return Refusal.None;
        }

        private static void Fill(double[] at)
        {
            for (int n = 1; n < at.Length; n++) at[n] = Never;
            at[0] = Always;
        }

        private static double Earliest(double[] at)
        {
            double t = Never;
            foreach (double x in at) if (x < t) t = x;
            return t;
        }
    }
}
