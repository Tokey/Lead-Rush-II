using System;

namespace LR2.Net
{
    /// <summary>B320: the delay of one player under adaptive time delay (Tokey, Boudaoud, Spjut, Claypool, FDG 2026).
    /// The detector says whether this player can interact with an opponent and what delay would make them equal. This
    /// class turns that into a delay over time: a start fraction, separate ramps up and down, a hold after each change
    /// and an optional latch.</summary>
    public sealed class AdaptiveDelayController
    {
        public float RampUpMs = 1000f, RampDownMs = 1000f;
        /// <summary>0 to 1: when the delay turns on it starts at this share of the target.</summary>
        public float StartFraction;
        /// <summary>After the delay reaches the target or zero it stays for this long, whatever the detector says.</summary>
        public float HoldMs;
        public bool Latch;

        /// <summary>The delay to apply now, in ms.</summary>
        public float CurrentMs { get; private set; }
        public float TargetMs { get; private set; }
        public bool On { get; private set; }
        public int Changes { get; private set; }
        public double SecondsOn { get; private set; }
        public double SecondsTotal { get; private set; }
        public double SumMs { get; private set; }
        public float PeakMs { get; private set; }

        private double _holdLeft;
        private bool _settled = true;

        public void Reset()
        {
            CurrentMs = 0f; TargetMs = 0f; On = false; Changes = 0; SecondsOn = SecondsTotal = SumMs = 0.0; PeakMs = 0f;
            _holdLeft = 0.0; _settled = true;
        }

        /// <param name="dt">Frame time in seconds.</param>
        /// <param name="interacting">The detector's answer for this player.</param>
        /// <param name="wantedMs">The delay that would make this player equal to the opponent, in ms.</param>
        public float Update(double dt, bool interacting, float wantedMs)
        {
            bool want = interacting && wantedMs > 0.01f;
            if (Latch && On) want = true;
            if (_holdLeft > 0.0)
            {
                _holdLeft -= dt;
                want = On; // the direction is fixed during the hold
            }

            if (want != On)
            {
                On = want;
                Changes++;
                _settled = false;
                if (On)
                {
                    TargetMs = wantedMs;
                    float start = TargetMs * Math.Max(0f, Math.Min(1f, StartFraction));
                    if (CurrentMs < start) CurrentMs = start;
                }
            }
            else if (On && wantedMs > 0.01f && interacting) TargetMs = wantedMs; // the lag difference can move while on

            float goal = On ? TargetMs : 0f;
            if (CurrentMs != goal)
            {
                float ramp = CurrentMs < goal ? RampUpMs : RampDownMs;
                if (ramp <= 0f) CurrentMs = goal;
                else
                {
                    // the speed is set by the size of the full step, so a ramp takes its set time
                    float span = Math.Max(1f, TargetMs);
                    float step = (float)(span * (dt * 1000.0 / ramp));
                    CurrentMs = CurrentMs < goal ? Math.Min(goal, CurrentMs + step) : Math.Max(goal, CurrentMs - step);
                }
                _settled = false;
            }
            if (CurrentMs == goal && !_settled)
            {
                _settled = true;
                _holdLeft = HoldMs * 0.001;
            }

            SecondsTotal += dt;
            if (CurrentMs > 0.01f) SecondsOn += dt;
            SumMs += CurrentMs * dt;
            if (CurrentMs > PeakMs) PeakMs = CurrentMs;
            return CurrentMs;
        }

        public double ShareOn => SecondsTotal > 0.0 ? SecondsOn / SecondsTotal : 0.0;
        public double MeanMs => SecondsTotal > 0.0 ? SumMs / SecondsTotal : 0.0;
    }

    /// <summary>B320: shared rules of time warp, kept apart from Unity so they can be tested.</summary>
    public static class TimeWarpRules
    {
        public enum Reason { Applied, Off, PingTooLow, PingTooHigh, OverCap, NotNeeded }

        /// <summary>How far to rewind for one shot, in seconds.</summary>
        /// <param name="askedSeconds">Server now minus the time the shooter's picture showed.</param>
        public static double Rewind(NetSettings s, double askedSeconds, double shooterRttSeconds, out Reason reason)
        {
            if (!s.timeWarp) { reason = Reason.Off; return 0.0; }
            double pingMs = shooterRttSeconds * 1000.0;
            if (pingMs < s.rewindMinPingMs) { reason = Reason.PingTooLow; return 0.0; }
            if (pingMs > s.rewindMaxPingMs) { reason = Reason.PingTooHigh; return 0.0; }
            double want = Math.Max(0.0, askedSeconds) * Math.Max(0f, Math.Min(1f, s.rewindShare));
            double cap = s.rewindCapMs * 0.001;
            if (want > cap)
            {
                reason = Reason.OverCap;
                return s.overCap == NetOverCap.NoRewind ? 0.0 : cap;
            }
            reason = want > 0.0 ? Reason.Applied : Reason.NotNeeded;
            return want;
        }

        /// <summary>The server's own guess of how old the shooter's picture was.</summary>
        public static double EstimatedAge(double rttSeconds, double interpolationDelaySeconds) => Math.Max(0.0, rttSeconds + interpolationDelaySeconds);

        /// <summary>World adjustment: a factor that grows with lag above the floor.</summary>
        public static float PerLag(float per100, float lagMs, float floorMs) => per100 * Math.Max(0f, lagMs - floorMs) / 100f;
    }
}
