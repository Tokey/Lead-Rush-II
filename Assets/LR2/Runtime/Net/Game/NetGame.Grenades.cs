// B329: every PC of a match shows the grenade of the server. Its throw goes out as before; a small body bounces a little otherwise on each PC,
// so on a client one grenade in four went off more than 2 m from the one that did the damage (12-23, 79 throws). While it flies, the server
// says 20 times a second where it is and how fast, and the client's grenade is led there. It goes off when and where the server says.
using LR2.Characters;
using LR2.Combat;
using LR2.Weapons;
using UnityEngine;

namespace LR2.Net
{
    public sealed partial class NetGame
    {
        private const double FlightSeconds = 0.05;
        private const int MostInFlight = 40;       // of one message: 25 bytes each
        private byte _nadeNo, _flightNo;
        private bool _flightSeen;
        private double _nextFlight;
        private readonly bool[] _thrownHere = new bool[256];       // by number: this PC threw it and its blast has not come yet
        private int _blasts;
        private float _gapSum, _gapMax;

        /// <summary>For the report of a scripted run: how far a client's grenade was from the server's when it went off.</summary>
        public string GrenadeNote => _blasts == 0 ? "none" : System.FormattableString.Invariant($"{_blasts} went off, gap before it mean {_gapSum / _blasts:0.00} m, max {_gapMax:0.00} m");

        /// <summary>The server: the grenade that this soldier has just thrown gets its number.</summary>
        private byte NumberGrenade(Combatant thrower)
        {
            var live = LR2Grenade.Active;
            for (int i = live.Count - 1; i >= 0; i--)
            {
                if (live[i] == null || live[i].Thrower != thrower || live[i].NetNumber != 0) continue;
                if (++_nadeNo == 0) _nadeNo = 1;
                return live[i].NetNumber = _nadeNo;
            }
            return 0;
        }

        private static LR2Grenade GrenadeOf(byte number)
        {
            foreach (var g in LR2Grenade.Active) if (g != null && g.NetNumber == number) return g;
            return null;
        }

        private void ServerFlight(double now)
        {
            if (now < _nextFlight) return;
            int n = 0;
            foreach (var g in LR2Grenade.Active) if (g != null && g.NetNumber != 0 && n < MostInFlight) n++;
            if (n == 0) return;
            _nextFlight = now + FlightSeconds;
            var w = _s.Begin(NetMsg.Flight);
            w.Byte(++_flightNo);
            w.Byte((byte)n);
            foreach (var g in LR2Grenade.Active)
            {
                if (g == null || g.NetNumber == 0) continue;
                if (n-- == 0) break;
                w.Byte(g.NetNumber);
                Vector3 p = g.NetPosition, v = g.NetVelocity;
                w.F32(p.x); w.F32(p.y); w.F32(p.z);
                w.F32(v.x); w.F32(v.y); w.F32(v.z);
            }
            _s.SendAll(w, false);
        }

        /// <summary>The server, before the blast hurts anyone: so the bang is there before the deaths it brings.</summary>
        private void ServerGrenadeBlast(LR2Grenade g)
        {
            if (!_matchRunning || g.NetNumber == 0) return;
            var by = Find(g.Thrower);
            var w = _s.Begin(NetMsg.GrenadeBlast);
            w.Byte(g.NetNumber);
            w.Byte(by != null ? (byte)by.id : (byte)0);
            Vector3 p = g.transform.position;
            w.F32(p.x); w.F32(p.y); w.F32(p.z);
            _s.SendAll(w, true);
        }

        private void ReadFlight(ref NetReader r)
        {
            byte no = r.Byte();
            int n = r.Byte();
            if (!r.Ok) return;
            if (_flightSeen && (sbyte)(byte)(no - _flightNo) <= 0) return;     // overtaken by a newer one
            _flightSeen = true;
            _flightNo = no;
            for (int i = 0; i < n; i++)
            {
                byte number = r.Byte();
                var p = new Vector3(r.F32(), r.F32(), r.F32());
                var v = new Vector3(r.F32(), r.F32(), r.F32());
                if (!r.Ok) return;
                var g = GrenadeOf(number);
                if (g != null) g.NetLead(p, v);
            }
        }

        private void ReadGrenadeBlast(ref NetReader r)
        {
            byte number = r.Byte();
            var by = Find(r.Byte());
            var p = new Vector3(r.F32(), r.F32(), r.F32());
            if (!r.Ok) return;
            var g = GrenadeOf(number);
            if (g != null)
            {
                float gap = Vector3.Distance(g.transform.position, p);
                _blasts++; _gapSum += gap; _gapMax = Mathf.Max(_gapMax, gap);
            }
            // Thrown before this PC came in: shown all the same. One that was thrown here and is gone went off on its own clock (the message
            // came more than 1.5 s late): no second blast.
            bool had = _thrownHere[number];
            _thrownHere[number] = false;
            if (g == null && !had && by != null && by.sc != null) g = by.sc.NetThrowGrenade(p, Vector3.zero);
            if (g != null) g.NetExplode(p);
        }
    }
}
