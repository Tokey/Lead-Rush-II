using System;
using System.Collections.Generic;

namespace LR2.Net
{
    /// <summary>B320: what one player wanted during one frame of their game. The command is the unit of movement:
    /// the server steps a soldier once for each command, with the command's own duration, and never splits one.</summary>
    public struct NetCommand
    {
        public const uint Fire = 1, Aim = 2, Sprint = 4, CrouchHold = 8;
        public const uint Reload = 16, Jump = 32, Crouch = 64, Prone = 128, Slide = 256, Interact = 512, Grenade = 1024,
                          CycleScope = 2048, FireMode = 4096, Inspect = 8192, NextWeapon = 16384, Melee = 32768; // the last free bit of the 16 that are sent
        /// <summary>Buttons that act once. They are merged when a command is dropped, and cleared when one is repeated.</summary>
        public const uint OneShots = Reload | Jump | Crouch | Prone | Slide | Interact | Grenade | CycleScope | FireMode | Inspect | NextWeapon | Melee;
        public const byte ViewExtrapolated = 1, HasAim = 2, Blocked = 4;
        /// <summary>The state of the player's gun on their own PC: it reloads, and which weapon is in hand (<see cref="Slot"/>). A key
        /// press is lost for good with its packet; the state comes again with the next one.</summary>
        public const byte Reloading = 8, HasSlot = 16;
        private const int SlotShift = 5; // two bits

        public uint seq;
        /// <summary>Duration in seconds (1 to 100 ms).</summary>
        public float dt;
        public float moveX, moveY;
        public float yaw, pitch;
        public uint buttons;
        public sbyte lean;
        /// <summary>-1 for none.</summary>
        public sbyte weaponSlot, attachmentSlot;
        /// <summary>The time on the server's clock at which this player's picture showed the other players.</summary>
        public double viewTime;
        public byte flags;
        /// <summary>Where the gun pointed from, relative to the soldier's position, and its direction as angles. Sent while
        /// fire is held, for a shot the server fires.</summary>
        public float aimOx, aimOy, aimOz, aimYaw, aimPitch;

        public bool Has(uint button) => (buttons & button) != 0;

        /// <summary>The weapon slot in hand (0 to 3), or -1 when the command does not say.</summary>
        public int Slot => (flags & HasSlot) != 0 ? (flags >> SlotShift) & 3 : -1;
        public static byte SlotFlags(int slot) => slot >= 0 && slot <= 3 ? (byte)(HasSlot | (slot << SlotShift)) : (byte)0;

        public void Write(NetWriter w)
        {
            w.U32(seq);
            w.U16((ushort)Math.Max(1.0, Math.Min(65535.0, Math.Round(dt * 100000.0))));
            w.Unit8(moveX); w.Unit8(moveY);
            w.Angle(yaw); w.Ranged16(pitch, 90f);
            w.U16((ushort)buttons);
            w.SByte(lean); w.SByte(weaponSlot); w.SByte(attachmentSlot);
            w.Time(viewTime);
            w.Byte(flags);
            if ((flags & HasAim) != 0)
            {
                w.Ranged16(aimOx, 4f); w.Ranged16(aimOy, 4f); w.Ranged16(aimOz, 4f);
                w.Angle(aimYaw); w.Ranged16(aimPitch, 90f);
            }
        }

        public static NetCommand Read(ref NetReader r)
        {
            var c = new NetCommand();
            c.seq = r.U32();
            c.dt = r.U16() / 100000f;
            c.moveX = r.Unit8(); c.moveY = r.Unit8();
            c.yaw = r.Angle(); c.pitch = r.Ranged16(90f);
            c.buttons = r.U16();
            c.lean = r.SByte(); c.weaponSlot = r.SByte(); c.attachmentSlot = r.SByte();
            c.viewTime = r.Time();
            c.flags = r.Byte();
            if ((c.flags & HasAim) != 0)
            {
                c.aimOx = r.Ranged16(4f); c.aimOy = r.Ranged16(4f); c.aimOz = r.Ranged16(4f);
                c.aimYaw = r.Angle(); c.aimPitch = r.Ranged16(90f);
            }
            return c;
        }
    }

    /// <summary>B320: the server's queue of one player's commands. It hands out whole commands at the rate of real
    /// time: a time credit grows with the server's clock and each command spends its own duration.</summary>
    public sealed class CommandQueue
    {
        public const int MaxQueued = 256;
        private readonly List<NetCommand> _q = new List<NetCommand>(64);
        private double _credit;
        private bool _any;

        /// <summary>Sequence number of the newest command taken into the queue.</summary>
        public uint NewestSeq { get; private set; }
        /// <summary>Sequence number of the last command handed out. The server acknowledges this one.</summary>
        public uint LastStepped { get; private set; }
        public NetCommand Last { get; private set; }
        public double DroppedSeconds { get; private set; }
        public double IdleSeconds { get; private set; }
        public int DroppedCommands { get; private set; }
        public int Duplicates { get; private set; }

        public double QueuedSeconds
        {
            get { double s = 0.0; for (int i = 0; i < _q.Count; i++) s += _q[i].dt; return s; }
        }
        public int Count => _q.Count;

        public void Reset()
        {
            _q.Clear(); _credit = 0.0; _any = false; NewestSeq = 0; LastStepped = 0;
        }

        /// <summary>Takes a command from a packet. A command that was seen before (packets repeat them) is ignored.</summary>
        public void Enqueue(in NetCommand c)
        {
            if (_any && !Newer(c.seq, NewestSeq)) { Duplicates++; return; }
            _any = true;
            NewestSeq = c.seq;
            var copy = c;
            if (copy.dt < 0.0002f) copy.dt = 0.0002f;
            if (copy.dt > 0.1f) copy.dt = 0.1f;
            if (_q.Count >= MaxQueued) { DroppedCommands++; DroppedSeconds += copy.dt; return; } // a flood: no more is held
            _q.Add(copy);
        }

        private static bool Newer(uint a, uint b) => (int)(a - b) > 0;

        /// <summary>Called once for each server frame. Fills <paramref name="steps"/> with the commands to step now, in
        /// order. <paramref name="idle"/> is time to step with no input, when the player's commands are later than the
        /// slack allows.</summary>
        public void Drain(double serverDt, double slackSeconds, List<NetCommand> steps, out float idle)
        {
            steps.Clear();
            idle = 0f;
            _credit += serverDt;

            // More queued than the slack allows: the oldest commands are dropped, and what they did once is kept.
            double queued = QueuedSeconds;
            uint carried = 0;
            while (_q.Count > 1 && queued > slackSeconds + _credit)
            {
                var d = _q[0];
                _q.RemoveAt(0);
                queued -= d.dt;
                carried |= d.buttons & NetCommand.OneShots;
                DroppedSeconds += d.dt;
                DroppedCommands++;
                LastStepped = d.seq;
            }
            if (carried != 0 && _q.Count > 0)
            {
                var n = _q[0];
                n.buttons |= carried;
                _q[0] = n;
            }

            while (_q.Count > 0 && _q[0].dt <= _credit + 1e-6)
            {
                var c = _q[0];
                _q.RemoveAt(0);
                _credit -= c.dt;
                steps.Add(c);
                LastStepped = c.seq;
                Last = c;
            }

            if (_q.Count == 0 && _credit > slackSeconds)
            {
                idle = (float)(_credit - slackSeconds);
                _credit = slackSeconds;
                IdleSeconds += idle;
            }
        }
    }
}
