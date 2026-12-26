// B320: where a soldier's input comes from in a network match, apart from this PC's own devices or AI.
using LR2.Characters;
using UnityEngine;

namespace LR2.Net
{
    /// <summary>Server: a remote player's soldier. The input is the commands the server spends this frame.</summary>
    public sealed class NetCommandInput : ISoldierInputSource
    {
        public NetCommand held;      // the newest command spent: held buttons, look, move
        public uint oneShots;        // one-shot buttons of every command spent this frame
        public int weaponSlot = -1, attachmentSlot = -1;
        public bool any;
        private bool _fireSeen;      // fire was down in some command spent this frame (a tap inside one server frame)

        // A grenade or knife press is judged after this frame's input was used (NetGame.Server, StepCommands). What came with it or
        // after it waits for that verdict: on the player's own PC the throw was first, and a reload or a weapon key then did nothing.
        public bool pressPending;
        private uint _lateShots;
        private int _lateSlot = -1;
        private bool _lateFire, _fireWas;

        /// <summary>No command has come for a while: nothing stays held (a stalled PC does not keep firing).</summary>
        public void Release()
        {
            held.buttons = 0;
            held.moveX = 0f; held.moveY = 0f;
            held.lean = 0;
            oneShots = 0;
            _fireSeen = _fireWas = _lateFire = false;
            DropLate();
        }

        public void DropLate() { pressPending = false; _lateShots = 0; _lateSlot = -1; }

        /// <summary>The gun on the player's own PC does not reload: the key did nothing there.</summary>
        public void DropReload() { oneShots &= ~NetCommand.Reload; _lateShots &= ~NetCommand.Reload; }

        /// <summary>The keys that waited for a grenade or knife press, given once the press is judged.</summary>
        public void TakeLate(out bool reload, out int slot, out bool next)
        {
            reload = (_lateShots & NetCommand.Reload) != 0;
            next = (_lateShots & NetCommand.NextWeapon) != 0;
            slot = _lateSlot;
            DropLate();
        }

        public void Take(in NetCommand c)
        {
            held = c;
            bool blocked = (c.flags & NetCommand.Blocked) != 0;
            if (!blocked && (c.Has(NetCommand.Grenade) || c.Has(NetCommand.Melee))) pressPending = true;
            if (c.Has(NetCommand.Fire) && !blocked) { if (pressPending) _lateFire = true; else _fireSeen = true; }
            uint shots = c.buttons & NetCommand.OneShots;
            if (pressPending)
            {
                _lateShots |= shots & (NetCommand.Reload | NetCommand.NextWeapon);
                shots &= ~(NetCommand.Reload | NetCommand.NextWeapon);
                if (c.weaponSlot >= 0) _lateSlot = c.weaponSlot;
            }
            else if (c.weaponSlot >= 0) weaponSlot = c.weaponSlot;
            oneShots |= shots;
            if (c.attachmentSlot >= 0) attachmentSlot = c.attachmentSlot;
            any = true;
        }

        public void GetInput(SoldierController soldier, ref SoldierInput input)
        {
            if (!any) return; // nothing arrived yet: stand still
            bool blocked = (held.flags & NetCommand.Blocked) != 0;
            input.move = blocked ? Vector2.zero : new Vector2(held.moveX, held.moveY);
            input.absoluteLook = true;
            input.snapLook = true;
            input.aimYaw = held.yaw;
            input.aimPitch = held.pitch;
            // with a press pending, no trigger pull that came with it or later: held from before, or pulled before it, only
            input.fire = !blocked && (pressPending ? _fireSeen || _fireWas && held.Has(NetCommand.Fire) : held.Has(NetCommand.Fire) || _fireSeen);
            _fireWas = input.fire;
            _fireSeen = _lateFire;   // a tap that waited comes next frame; a throw that started takes no notice of it
            _lateFire = false;
            input.aim = !blocked && held.Has(NetCommand.Aim);
            input.sprint = !blocked && held.Has(NetCommand.Sprint);
            input.crouchHold = !blocked && held.Has(NetCommand.CrouchHold);
            input.lean = held.lean / 127f;
            input.reload = (oneShots & NetCommand.Reload) != 0;
            input.jump = (oneShots & NetCommand.Jump) != 0;
            input.crouch = (oneShots & NetCommand.Crouch) != 0;
            input.prone = (oneShots & NetCommand.Prone) != 0;
            input.slide = (oneShots & NetCommand.Slide) != 0;
            input.interact = (oneShots & NetCommand.Interact) != 0;
            input.grenade = (oneShots & NetCommand.Grenade) != 0;
            input.melee = (oneShots & NetCommand.Melee) != 0;
            input.cycleScope = (oneShots & NetCommand.CycleScope) != 0;
            input.fireMode = (oneShots & NetCommand.FireMode) != 0;
            input.inspect = (oneShots & NetCommand.Inspect) != 0;
            input.nextWeapon = (oneShots & NetCommand.NextWeapon) != 0;
            input.weaponSlot = weaponSlot;
            input.attachmentSlot = attachmentSlot;
            oneShots = 0;
            weaponSlot = -1;
            attachmentSlot = -1;
        }
    }

    /// <summary>Client: someone else's soldier. Its place comes from snapshots; this gives the look and the shown actions.</summary>
    public sealed class NetReplicaInput : ISoldierInputSource
    {
        public float yaw, pitch;
        public Vector2 move;
        public bool aim, sprint;
        public float lean;
        public int weaponSlot = -1;
        public bool grenade, fireMode, cycleScope, melee;

        public void GetInput(SoldierController soldier, ref SoldierInput input)
        {
            input.move = move;
            input.absoluteLook = true;
            input.snapLook = true;
            input.aimYaw = yaw;
            input.aimPitch = pitch;
            input.fire = false;
            input.aim = aim;
            input.sprint = sprint;
            input.lean = lean;
            input.weaponSlot = weaponSlot;
            input.grenade = grenade;
            input.melee = melee;
            input.fireMode = fireMode;
            input.cycleScope = cycleScope;
            weaponSlot = -1;
            grenade = false; fireMode = false; cycleScope = false; melee = false;
        }
    }

    /// <summary>
    /// Client: this PC's own soldier when self-prediction of movement is off, or with local lag or an input delay. It wraps
    /// the real source (devices or AI) and can hold the input back by a set time.
    /// </summary>
    public sealed class NetDelayedInput : ISoldierInputSource
    {
        public ISoldierInputSource inner;
        public float delaySeconds;
        /// <summary>Sticky aim: share of the look movement that is kept (1 = all of it).</summary>
        public float lookScale = 1f;
        private readonly DelayLine<SoldierInput> _line = new DelayLine<SoldierInput>();
        private SoldierInput _last = SoldierInput.Empty;
        private SoldierInput _scratch = SoldierInput.Empty;

        public void GetInput(SoldierController soldier, ref SoldierInput input)
        {
            if (inner == null) return;
            if (delaySeconds <= 0.0005f && _line.Count == 0)
            {
                inner.GetInput(soldier, ref input);
                if (lookScale < 0.999f && !input.absoluteLook) input.look *= lookScale;
                return;
            }
            // the look stays immediate (a delayed view makes people sick); buttons and movement wait
            _scratch.ResetOneShots();
            inner.GetInput(soldier, ref _scratch);
            double now = NetTime.Now;
            _line.Retime(delaySeconds);
            _line.Push(now, _scratch, delaySeconds);
            bool got = false;
            SoldierInput merged = _last;
            merged.ResetOneShots();
            while (_line.TryPop(now, out var item))
            {
                // keep one-shots of every frame that comes due together
                bool reload = merged.reload | item.reload, jump = merged.jump | item.jump, crouch = merged.crouch | item.crouch;
                bool prone = merged.prone | item.prone, slide = merged.slide | item.slide, next = merged.nextWeapon | item.nextWeapon;
                bool interact = merged.interact | item.interact, grenade = merged.grenade | item.grenade, melee = merged.melee | item.melee;
                bool scope = merged.cycleScope | item.cycleScope, mode = merged.fireMode | item.fireMode, inspect = merged.inspect | item.inspect;
                int slot = item.weaponSlot >= 0 ? item.weaponSlot : merged.weaponSlot;
                int att = item.attachmentSlot >= 0 ? item.attachmentSlot : merged.attachmentSlot;
                merged = item;
                merged.reload = reload; merged.jump = jump; merged.crouch = crouch; merged.prone = prone; merged.slide = slide;
                merged.nextWeapon = next; merged.interact = interact; merged.grenade = grenade; merged.melee = melee; merged.cycleScope = scope;
                merged.fireMode = mode; merged.inspect = inspect; merged.weaponSlot = slot; merged.attachmentSlot = att;
                got = true;
            }
            if (got) _last = merged;
            else { merged = _last; merged.ResetOneShots(); }
            input = merged;
            input.look = lookScale < 0.999f && !_scratch.absoluteLook ? _scratch.look * lookScale : _scratch.look;
            input.absoluteLook = _scratch.absoluteLook;
            input.snapLook = _scratch.snapLook;
            input.aimYaw = _scratch.aimYaw;
            input.aimPitch = _scratch.aimPitch;
        }
    }
}
