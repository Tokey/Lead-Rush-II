using LR2.Characters;
using LR2.Combat;
using LR2.Game;
using LR2.Weapons;
using UnityEngine;
using UnityEngine.AI;

namespace LR2.AI
{
    // 12-22, model claude-opus-5-6. The player's habits that need a rule (knobs in HumanBehaviorProfile.Habits.cs, all off by default): fingers on
    // the keys, a look that follows the way, no turn through the sights, turns in parts, a calm hand while firing. BotController.cs only calls in here.
    public partial class BotController
    {
        private static float LogN(float median, float sigma, float lo, float hi) => Mathf.Clamp(median * Mathf.Exp(sigma * Gauss()), lo, hi);

        private void ResetHabits()
        {
            _fW = _fS = _fFight = _fAimedWas = _feetNow = _hurtFlip = false;
            _fSide = 0;
            _fSideNext = 0;
            _fWNext = _fSideNextAt = 0f;
            _fWUntil = _fSideUntil = _fSUntil = 0f;
            _fWOffAt = _fIdleUntil = -1f;
            _sprintSightUntil = _sightsDownUntil = _nextTurnAt = _emptyHoldUntil = 0f;
            _sprintVisWas = _viewWas = _emptyAsked = _throwAsked = _flickPart = false;
            _viewRate = _kickAcc = _strokeUntil = 0f;
            _strokeOn = false;
            _countRest = Vector2.zero;
            _throwArcUntil = _throwAskUntil = _asideUntil = _lookOnUntil = 0f;
            _reloadWas = _firesOn = false;
            _raiseAskAt = _inViewSince = _outOfViewSince = _killAt = _stringStartAt = -99f;
            _pressWaitSince = _sightsUpSince = -1f;
        }

        // ------------------------------------------------------------------ fingers on W, S and A/D
        private bool _fW, _fS, _fFight, _fAimedWas;
        private int _fSide, _fSideNext;                  // the side key that is down (-1 A, 1 D, 0 none) and the next one in a fight
        private float _fIdleUntil = -1f, _fWAt, _fWUntil, _fWNext, _fWOffAt = -1f, _fSAt, _fSWishAt, _fSUntil, _fSideAt, _fSideUntil, _fSideNextAt;
        private bool _feetNow;                           // this frame the fight's fingers walk (UpdateCombatInputs says so)
        private bool _hurtFlip;                          // a hit makes him change the side

        /// <summary>A wall, a drop or an edge within reach in the direction of these keys (x right, y forward)?</summary>
        private bool KeysBlocked(int x, int y, float reach)
        {
            Vector3 dir = transform.right * x + transform.forward * y;
            dir.y = 0f;
            if (dir.sqrMagnitude < 1e-4f || !NavMesh.SamplePosition(transform.position, out var nh, 0.6f, NavMesh.AllAreas)) return false;
            return NavMesh.Raycast(nh.position, nh.position + dir.normalized * reach, out _, NavMesh.AllAreas);
        }

        /// <summary>The feet are free for the habits of a fight: no order, no peek, no flag to stay at. When the enemy is out of view or down, his fingers go on
        /// for a moment (_lostNoFwdUntil, _postKillNoFwdUntil) before the way has them again.</summary>
        private bool FeetAreFree(HumanBehaviorProfile fit, bool inView, float now)
        {
            if (fit == null || fit.fingers <= 0f || fit.fightFeet <= 0f || FlagZoneController.Instance != null || MatchManager.IsAimLabActive
                || TryGetActiveMicroStep(now, out _)) return false;
            // first the moment after a loss or a kill: the goal often leaves Engage within .1 s, and the way would have the fingers for .3 s in between
            if ((now < _lostNoFwdUntil || now < _postKillNoFwdUntil) && !Blackboard.targetVisible && !Soldier.IsReloading
                && _intent.goal != BotGoal.Retreat && _intent.goal != BotGoal.TakeCover && _intent.goal != BotGoal.Flank) return true;
            return inView && _intent.goal == BotGoal.Engage && _intent.peekStyle == BotPeekStyle.Auto && Blackboard.targetDistance <= Mathf.Max(60f, 1.5f * Blackboard.effectiveRange);
        }

        /// <summary>The keys of this frame. <paramref name="wish"/>: the keys the way asks for (already on the eight directions).</summary>
        private Vector2 Fingers(HumanBehaviorProfile fit, Vector2 wish, bool aimed, float now, float dt)
        {
            if (now < _grenadeStopUntil) wish = Vector2.zero;
            if (_feetNow && now >= _grenadeStopUntil) FightFingers(fit, aimed, now, dt);
            else
            {
                if (_fFight)          // the way has the fingers again: the pauses of the fight are over
                {
                    _fFight = false;
                    _fWNext = Mathf.Min(_fWNext, now + LogN(0.18f, 0.6f, 0.05f, 0.6f));
                    _fSideNextAt = Mathf.Min(_fSideNextAt, now + 0.15f);
                }
                WayFingers(fit, wish, now);
            }
            _hurtFlip = false;
            int x = _fSide, y = _fW ? 1 : _fS ? -1 : 0;
            return x != 0 && y != 0 ? new Vector2(x * 0.7071f, y * 0.7071f) : new Vector2(x, y);
        }

        private void LiftW(float now, float gap) { _fW = false; _fWOffAt = -1f; _fWNext = now + gap; }

        private void PressW(HumanBehaviorProfile fit, float now, float hold)
        {
            _fW = true;
            _fS = false;
            _fWAt = now;
            _fWOffAt = -1f;
            _fWUntil = now + LogN(hold, fit.keyForwardHoldSigma, fit.keyMinPressSec, 8f);
        }

        private void PressSide(HumanBehaviorProfile fit, int side, float now, float hold)
        {
            _fSide = side;
            _fSideAt = now;
            _fSideUntil = now + LogN(hold, fit.keySideHoldSigma, fit.keyMinPressSec, 5f);
            _lastNonZeroStrafeSign = side;
        }

        /// <summary>The way asks for keys; the fingers press them as he does: no taps, W stays down through a short bend, A and D with a rest between them.</summary>
        private void WayFingers(HumanBehaviorProfile fit, Vector2 wish, float now)
        {
            int ws = wish.x > 0.35f ? 1 : wish.x < -0.35f ? -1 : 0, wf = wish.y > 0.35f ? 1 : wish.y < -0.35f ? -1 : 0;
            bool stand = ws == 0 && wf == 0;
            if (wf >= 0) _fSWishAt = now;
            if (Agent != null && Agent.isOnOffMeshLink)   // a hole in a wall: exactly the way that is asked for
            {
                _fW = wf > 0; _fS = wf < 0; _fSide = ws;
                _fWAt = _fSAt = _fSideAt = now;
                _fWUntil = _fSUntil = _fSideUntil = now;
                return;
            }
            // W
            if (_fW)
            {
                if (wf > 0) _fWOffAt = -1f;
                else
                {
                    bool lift = wf < 0 || stand;
                    if (!lift)
                    {
                        if (_fWOffAt < 0f) _fWOffAt = now;
                        lift = now >= _fWUntil || now - _fWOffAt > fit.keyForwardOverrunSec || KeysBlocked(ws, 1, 1.3f);
                    }
                    if (lift && now - _fWAt >= fit.keyMinPressSec) LiftW(now, LogN(0.18f, 0.6f, 0.05f, 0.6f));
                }
            }
            else if (wf > 0 && now >= _fWNext) PressW(fit, now, fit.keyForwardHoldSec);
            // S
            if (_fS)
            {
                if (wf >= 0 && now - _fSAt >= 0.2f && (wf > 0 || now >= _fSUntil)) _fS = false;
            }
            else if (wf < 0 && !_fW && now - _fSWishAt >= 0.2f)      // a short look away from the way is no step back
            {
                _fS = true;
                _fSAt = now;
                _fSUntil = now + LogN(fit.keyBackHoldSec, 0.6f, 0.15f, 2f);
            }
            // A and D
            if (_fSide != 0)
            {
                if (ws != _fSide && now - _fSideAt >= fit.keyMinPressSec
                    && (ws == -_fSide || stand || now >= _fSideUntil || KeysBlocked(_fSide, _fW ? 1 : _fS ? -1 : 0, 1f)))
                {
                    _fSideNextAt = now + (ws == -_fSide ? LogN(fit.keySideRestRoamSec, fit.keySideRestSigma, 0.01f, 0.9f) : 0.04f);
                    _fSide = 0;
                }
            }
            else if (ws != 0 && now >= _fSideNextAt) PressSide(fit, ws, now, fit.keySideHoldRoamSec);
            // the rests are between two keys: he does not stand still while his way goes on
            if (stand || _fW || _fS || _fSide != 0) _fIdleUntil = -1f;
            else if (_fIdleUntil < 0f) _fIdleUntil = now + LogN(fit.keyIdleSec, 0.6f, 0.01f, 0.4f);
            else if (now >= _fIdleUntil)
            {
                _fIdleUntil = -1f;
                if (wf > 0) PressW(fit, now, fit.keyForwardHoldSec);
                else if (ws != 0) PressSide(fit, ws, now, fit.keySideHoldRoamSec);
                else
                {
                    _fS = true;
                    _fSAt = now;
                    _fSUntil = now + LogN(fit.keyBackHoldSec, 0.6f, 0.15f, 2f);
                }
            }
        }

        /// <summary>How long W is up between two presses, so that it is down for the share <paramref name="duty"/> of the time.</summary>
        private static float ForwardGap(HumanBehaviorProfile fit, float duty)
        {
            float s = fit.keyForwardHoldSigma, mean = fit.keyForwardHoldViewSec * Mathf.Exp(0.5f * s * s);
            duty = Mathf.Clamp(duty, 0.02f, 0.95f);
            return LogN(mean * (1f - duty) / duty * 0.726f, 0.8f, 0.08f, 20f);   // 0.726 = median / mean of a log-normal with sigma 0.8
        }

        /// <summary>An enemy is in view: his keys follow habits of his own. W, the side keys and S each go down and up in their times.</summary>
        private void FightFingers(HumanBehaviorProfile fit, bool aimed, float now, float dt)
        {
            float duty = aimed ? fit.fightForwardShareAimed : fit.fightForwardShare;
            if (!_fFight || aimed != _fAimedWas)
            {
                if (_fW)
                {
                    if (!_fFight) _fWUntil = now + LogN(fit.keyForwardHoldViewSec, fit.keyForwardHoldSigma, 0.05f, 8f);   // the run goes on into the fight for a while
                    // the sights come up or the trigger goes down: he lets go of W then, but not always
                    if (aimed && Random.value > duty / Mathf.Max(0.05f, fit.fightForwardShare)) _fWUntil = Mathf.Min(_fWUntil, now + Random.Range(0f, 0.18f));
                }
                else _fWNext = now + ForwardGap(fit, duty) * Random.value;
                if (!_fFight && _fSide == 0 && _fSideNextAt < now) _fSideNextAt = now + 0.35f * Random.value;
                _fFight = true;
                _fAimedWas = aimed;
            }
            // W
            if (_fW)
            {
                bool close = Blackboard.targetVisible && Blackboard.targetDistance < 2.2f;      // the distance of a dead man is the last one
                if (now >= _fWUntil || (now - _fWAt >= fit.keyMinPressSec && (close || KeysBlocked(_fSide, 1, 1.2f)))) LiftW(now, ForwardGap(fit, duty));
            }
            else if (now >= _fWNext && !_fS)
            {
                if ((Blackboard.targetVisible && Blackboard.targetDistance < 3f) || KeysBlocked(_fSide, 1, 1.6f)) _fWNext = now + 0.25f;
                else PressW(fit, now, fit.keyForwardHoldViewSec);
            }
            // S
            Vector3 fwd = transform.forward;
            fwd.y = 0f;
            if (_fS)
            {
                if (now >= _fSUntil || (now - _fSAt >= 0.2f && BackBlocked(fwd.normalized))) _fS = false;
            }
            else if (!_fW && fit.fightBackPerMin > 0f && Random.value < dt * fit.fightBackPerMin / 60f && !BackBlocked(fwd.normalized))
            {
                _fS = true;
                _fSAt = now;
                _fSUntil = now + LogN(fit.keyBackHoldSec, 0.6f, 0.2f, 2f);
                if (_fSide != 0 && Random.value > 0.3f) { _fSideNext = -_fSide; _fSide = 0; _fSideNextAt = _fSUntil; }
            }
            if (_fS) _deliberateBackFrame = true;
            // A and D
            if (_fSide != 0)
            {
                bool wall = now - _fSideAt >= fit.keyMinPressSec && KeysBlocked(_fSide, _fW ? 1 : 0, 0.9f);
                if (now >= _fSideUntil || wall || _hurtFlip)
                {
                    bool other = wall || _hurtFlip || Random.value < fit.fightSideChangeProb;
                    _fSideNext = other ? -_fSide : _fSide;
                    _fSideNextAt = now + (other ? LogN(fit.keySideRestViewSec, fit.keySideRestSigma, 0.008f, 1f)
                                                : LogN(Soldier.IsAiming ? fit.fightSideGapSightsSec : fit.fightSideGapSec, 1f, 0.05f, 3f));
                    _fSide = 0;
                }
            }
            else if (now >= _fSideNextAt)
            {
                if (_fSideNext == 0) _fSideNext = Random.value < 0.5f ? -1 : 1;
                if (KeysBlocked(_fSideNext, _fW ? 1 : 0, 0.9f)) _fSideNext = -_fSideNext;
                if (aimed && _fW && Random.value < 0.65f) _fSideNextAt = _fWUntil;      // under fire he walks at him or sideways, seldom both
                else if (!KeysBlocked(_fSideNext, _fW ? 1 : 0, 0.9f)) PressSide(fit, _fSideNext, now, fit.keySideHoldSec);
                else _fSideNextAt = now + 0.2f;
            }
        }

        // ------------------------------------------------------------------ sprint
        private float _sprintSightUntil;
        private bool _sprintVisWas;

        /// <summary>An enemy comes into view of a runner: the run goes on for a moment (his finger does not leave the key in that frame), unless he fires.</summary>
        private bool SprintGoesOn(HumanBehaviorProfile fit, ref SoldierInput input, bool want, bool stuck, float now)
        {
            bool vis = Blackboard.targetVisible;
            if (vis && !_sprintVisWas && _wasSprintingInput)
            {
                _sprintSightUntil = now + LogN(fit.sprintSightTailMedianSec, fit.sprintSightTailSigma, 0.03f, 1.6f);
                if (_fW) _fWUntil = Mathf.Max(_fWUntil, _sprintSightUntil);
            }
            _sprintVisWas = vis;
            if (want || !vis || !_wasSprintingInput || now >= _sprintSightUntil) return want;
            if (stuck || input.fire || input.reload || input.crouch || input.prone || _intent.throwGrenade || input.move.y < 0.6f)
            {
                _sprintSightUntil = 0f;
                return want;
            }
            input.aim = false;   // the sights wait for the end of the run
            return true;
        }

        // ------------------------------------------------------------------ the look follows the way
        /// <summary>Direction to the point of the way he reaches in <paramref name="leadSec"/> seconds: at a corner it turns before the feet do.</summary>
        private bool WayAheadYaw(Vector3 eye, float leadSec, out float yaw)
        {
            yaw = 0f;
            int n = NavCorners();
            if (n < 2) return false;
            float speed = Soldier.Movement != null ? Soldier.Movement.Speed : 3f;
            float left = Mathf.Clamp(speed * leadSec, 1.8f, 6f);
            Vector3 at = eye, p = _cornerBuf[n - 1];
            at.y = 0f;
            for (int i = 1; i < n; i++)
            {
                Vector3 c = _cornerBuf[i];
                c.y = 0f;
                float leg = (c - at).magnitude;
                if (leg >= left) { p = at + (c - at) * (left / leg); break; }
                left -= leg;
                at = c;
            }
            Vector3 f = p - eye;
            f.y = 0f;
            if (f.sqrMagnitude < 0.36f) return false;
            yaw = Mathf.Atan2(f.x, f.z) * Mathf.Rad2Deg;
            return true;
        }

        private bool _gliding;                           // the view turns with a bend of the way
        private float _glideVel;

        /// <summary>One slow, long turn with a bend of the way: a spring takes up the degrees the view owes to the direction ahead, and the hand rests when they are taken up.</summary>
        private float WayGlide(HumanBehaviorProfile fit, bool start, Vector3 eye, float now, float dt)
        {
            if (!_gliding)
            {
                if (!start) return 0f;
                _gliding = true;
                _glideVel = 0f;
                _scanSteerStepDeg = Random.Range(Mathf.Max(0.5f, fit.scanSteerStepMinDeg), Mathf.Max(fit.scanSteerStepMinDeg, fit.scanSteerStepMaxDeg));
            }
            float h = Mathf.Clamp(dt, 0.001f, 0.05f), w = Mathf.Min(Mathf.Min(fit.scanSteerGlide, 20f), 0.5f / h);     // the second limit: stable below 25 frames a second
            _glideVel = Mathf.Clamp(_glideVel + (w * w * _scanSteerDebt - 2f * w * _glideVel) * h, -260f, 260f);
            float step = _glideVel * h;
            _scanSteerDebt -= step;
            _scanLookPoint = eye + Quaternion.Euler(0f, step, 0f) * (_scanLookPoint - eye);
            _scanPanGoalYaw += step;
            if (Mathf.Abs(_scanSteerDebt) < 2f && Mathf.Abs(_glideVel) < 12f)
            {
                _gliding = false;
                BeginScanRest(fit, now);
            }
            return step;
        }

        /// <summary>Where a look ends vertically: the wall of a short view is looked at lower than the far end of a long one, and now and then he looks at the floor
        /// ahead. <paramref name="basePitch"/> brings the lean of this life and moment.</summary>
        private float LookPitch(HumanBehaviorProfile fit, float basePitch, float sightM)
        {
            if (fit.scanPitchBySight == null || fit.scanPitchBySight.Length < 3) return basePitch;
            float lean = basePitch - (fit.offCombatPitchDownDeg + 0.86f);   // 0.86 deg: the look point of the way lies 0.12 m under the eyes, 8 m ahead
            float goal = fit.scanPitchBySight[sightM < 8f ? 0 : sightM < 15f ? 1 : 2];
            if (fit.scanFloorProb > 0f && Random.value < fit.scanFloorProb)
                goal = Mathf.Atan2(1.62f, fit.scanFloorM * Mathf.Exp(0.45f * Gauss())) * Mathf.Rad2Deg;
            return goal + lean;
        }

        // ------------------------------------------------------------------ sights and turns
        private float _sightsDownUntil;                  // the sights are asked down until then: a turn waits for it
        private float _raiseErrDeg, _raiseLead, _sightsUpSince = -1f, _pressWaitSince = -1f, _raiseWaitSince, _raiseAskAt = -99f;
        private bool _hipStart;
        private float _viewRate;                         // speed of the hand's turn, smoothed over 40 ms (deg/s)
        private float TurnRate => Mathf.Max(0f, _viewRate - 1.2f * Mathf.Abs(_trackYawRate));     // what is left of it beyond the speed of the target he follows
        private float _inViewSince = -99f, _outOfViewSince = -99f;
        private bool _viewWas;
        private float _scanPointed;
        private float _nextTurnAt;                       // no turn to another enemy before that: he looks at the man he has just hit
        private float _killAt = -99f;

        /// <summary>Once a frame, before the view moves.</summary>
        private void WatchView(float now)
        {
            bool vis = Blackboard.targetVisible;
            if (vis && !_viewWas) { if (now - _outOfViewSince > 0.3f) _inViewSince = now; }
            else if (!vis && _viewWas) _outOfViewSince = now;
            _viewWas = vis;
            if (Soldier.IsAiming) { if (_sightsUpSince < 0f) _sightsUpSince = now; } else _sightsUpSince = -1f;
            Vector2 climb = Soldier.LastPatternRecoilDelta + Soldier.LastViewKickDelta;
            _kickAcc -= climb.y;                         // up is negative
        }

        /// <summary>The next thing to look at is off the sights by more than a few degrees: he takes them down first and turns from the hip.</summary>
        private bool TurnWaitsForSights(HumanBehaviorProfile fit, float offDeg, float now)
        {
            if (fit == null || fit.adsTurnMaxDeg <= 0f || !Soldier.IsAiming || _intent.forceAds || TryGetActiveMicroStep(now, out _)) return false;
            bool firing = now - _lastShotFiredAt < 0.2f && _burstShotsLeft > 0;
            if (offDeg <= (firing ? 2f : 1f) * fit.adsTurnMaxDeg) return false;
            _sightsDownUntil = now + 0.12f;
            return true;
        }

        /// <summary>The rest of the sights' logic has spoken; his habits have the last word: down for a turn, up only on a view that has nearly arrived.
        /// <paramref name="ordered"/>: an ambush or a peek step wants them up on its own terms.</summary>
        private void SightsHabits(HumanBehaviorProfile fit, ref bool wantAds, bool visible, Combatant target, bool ordered, float now)
        {
            if (ordered || _intent.forceAds) return;
            if (now < _lookOnUntil) { wantAds = false; _adsHoldActive = false; _adsHoldUntil = 0f; return; }
            if (fit.adsTurnMaxDeg > 0f && now < _sightsDownUntil) { wantAds = false; _adsHoldActive = false; _adsHoldUntil = 0f; }
            if (fit.adsRaiseErrMedianDeg <= 0f || Soldier.IsAiming || (!wantAds && !_adsHoldActive)) return;
            if (now - _raiseAskAt > 0.5f)                    // a new wish
            {
                _raiseWaitSince = now;
                _raiseErrDeg = LogN(fit.adsRaiseErrMedianDeg, fit.adsRaiseErrSigma, 1.5f, 20f);
                _raiseLead = LogN(fit.adsRaiseLeadSec, 0.8f, 0.01f, 0.4f);
            }
            _raiseAskAt = now;
            float off = visible && target != null ? Vector3.Angle(Soldier.AimDirection, target.ChestPosition - Soldier.AimOrigin) : 180f;
            float limit = _raiseErrDeg + 6f * Mathf.Max(0f, now - _raiseWaitSince - 0.4f);   // he does not wait for ever
            bool early = now - _inViewSince < fit.adsRaiseAfterViewSec;
            if (off > limit || early || _flickActive || TurnRate > fit.adsRaiseMaxRateDps) { wantAds = false; _adsHoldActive = false; }
        }

        /// <summary>A new press waits: for the end of a turn, for the sights, for a rest after a kill.</summary>
        private bool PressWaits(HumanBehaviorProfile fit, float now)
        {
            if (fit == null || _burstShotsLeft > 0) return false;
            if (fit.postKillNextMedianSec > 0f && now < _nextTurnAt) return true;
            if (fit.pressMaxTurnDps > 0f && (_flickActive || TurnRate > fit.pressMaxTurnDps)) return true;
            if (fit.adsRaiseErrMedianDeg > 0f && _burstWantsAds)
            {
                if (_pressWaitSince < 0f || now - _pressWaitSince > 2f) { _pressWaitSince = now; _hipStart = Random.value < fit.adsHipStartProb; }
                if (!_hipStart && now - _pressWaitSince < 0.7f)
                {
                    if (!Soldier.IsAiming) return true;
                    if (_sightsUpSince >= 0f && now - _sightsUpSince < _raiseLead) return true;
                }
            }
            _pressWaitSince = -1f;                           // the press begins; the next one has its own draw
            return false;
        }

        /// <summary>He has killed somebody: a rest before the next one in view.</summary>
        private void RestAfterKill(HumanBehaviorProfile fit, Combatant victim, float now)
        {
            if (fit == null || (victim != Blackboard.target && victim != _lastTarget)) return;      // a grenade somewhere else ends no fight
            if (fit.postKillFireMedianSec > 0f || fit.postKillNextMedianSec > 0f || fit.scanAfterLossSec > 0f) _killAt = now;      // the last one: the look after a loss must know that this one is none
            if (fit.postKillFireMedianSec > 0f && _postKillFireUntil > 0f)
            {
                _postKillFireUntil = now + LogN(fit.postKillFireMedianSec, fit.postKillFireSigma, 0.08f, 1f);
                _postKillLookHoldUntil = Mathf.Max(_postKillLookHoldUntil, _postKillFireUntil);      // the view stays while he fires on
                _firesOn = true;
            }
            if (fit.postKillNextMedianSec <= 0f) return;
            _nextTurnAt = now + LogN(fit.postKillNextMedianSec, fit.postKillNextSigma, 0.1f, 1.5f);
            bool another = Blackboard.targetVisible && Blackboard.target != null && Blackboard.target != victim && Blackboard.target.IsAlive;
            // the player's view is 15 deg away .38 s after his last round in the median, in .30 of the kills after .2 s, in .28 not after .8 s (387 kills)
            float rest = another ? _nextTurnAt : Mathf.Max(_postKillFireUntil, now + 0.15f) + LogN(0.25f, 1.4f, 0.01f, 1.2f);
            _postKillLookHoldUntil = Mathf.Max(_postKillLookHoldUntil, rest);
        }

        /// <summary>The view stays on the man he has just killed until then. With postKillFireMedianSec it goes when the trigger is up; the hold of .42 to .68 s for
        /// reload and feet (_postKillHoldUntil) does not bind the view then.</summary>
        private float PostKillViewUntil(HumanBehaviorProfile fit) =>
            fit != null && fit.postKillFireMedianSec > 0f ? _postKillLookHoldUntil : Mathf.Max(_postKillHoldUntil, _postKillLookHoldUntil);

        private bool _firesOn;                           // the string that has killed is still running

        /// <summary>The enemy is down and he fires on for a moment (4 rounds); then the trigger comes up and the string is over.</summary>
        private bool FiresOnAfterKill(HumanBehaviorProfile fit, LR2Firearm gun, float now)
        {
            if (!_firesOn) return false;
            if (fit != null && now < _postKillFireUntil && gun != null && !gun.IsReloading && gun.AmmoInMagazine > 0 && !Soldier.IsThrowingGrenade) return true;
            _firesOn = false;
            _postKillFireUntil = 0f;
            _burstShotsLeft = 0;
            _pressReleaseAt = -1f;
            _pressPlannedRelease = true;
            if (fit != null) _burstPauseUntil = Mathf.Max(_burstPauseUntil, now + Mathf.Clamp(fit.sprayGapSec * Mathf.Exp(fit.sprayGapSigma * Gauss()), 0.03f, 1.5f));
            return false;
        }

        /// <summary>The next enemy is in view, but the rest after the kill is not over (a hit ends it).</summary>
        private bool TurnWaitsForKill(HumanBehaviorProfile fit, float now)
        {
            if (fit == null || fit.postKillNextMedianSec <= 0f || now >= _nextTurnAt || now >= PostKillViewUntil(fit) || !Blackboard.targetVisible) return false;
            if (Blackboard.lastDamageTime <= _killAt) return true;
            _nextTurnAt = 0f;
            return false;
        }

        private bool StillInView(Combatant who)
        {
            if (who == null || !who.IsAlive || Perception == null) return false;
            foreach (var t in Perception.Threats)
                if (t.combatant == who) return t.visible;
            return false;
        }

        /// <summary>A new enemy: after a string at somebody else he is not his at once, and some he notices late.</summary>
        private void NoticeLater(HumanBehaviorProfile fit, Combatant target, float now)
        {
            if (fit.nextEnemyRestAlways && fit.postKillNextMedianSec > 0f && _lastTarget != null && target != _lastTarget && now >= _nextTurnAt
                && now - _lastShotFiredAt < 1.2f && !Blackboard.recentlyDamaged && !StillInView(_lastTarget))
            {
                _killAt = now;
                _nextTurnAt = now + LogN(fit.postKillNextMedianSec, fit.postKillNextSigma, 0.1f, 1.5f);
                _postKillLookDir = Soldier.AimDirection;
                _postKillLookHoldUntil = Mathf.Max(_postKillLookHoldUntil, _nextTurnAt);
            }
            if (fit.contactLateProb <= 0f || fit.contactLookGoesOn <= 0f || !_scanActive || Blackboard.targetDistance < 8f || now - _outOfViewSince < 1f || Blackboard.recentlyDamaged
                || Random.value >= fit.contactLateProb) return;
            _aimReactUntil = Mathf.Max(_aimReactUntil, now + LogN(fit.contactLateSec, 0.6f, 0.2f, 2.5f));
            _reactionReadyAt = Mathf.Max(_reactionReadyAt, _aimReactUntil + Random.Range(0.15f, 0.35f));
        }

        private float _lookOnUntil;                      // after a string: the look goes on although the enemy is still in view
        private Combatant _lookOnWho;

        /// <summary>A string is over and the enemy still stands: often he does not stare at him; the sights come down and the look goes on for a moment.</summary>
        private void AfterString(HumanBehaviorProfile fit, bool tap, float now)
        {
            if (fit.afterStringLookProb <= 0f || !Blackboard.targetVisible || Blackboard.targetDistance < 8f || Blackboard.recentlyDamaged || TryGetActiveMicroStep(now, out _)
                || Random.value >= fit.afterStringLookProb * (tap ? 0.5f : 1f)) return;
            _lookOnWho = Blackboard.target;
            _lookOnUntil = now + LogN(fit.afterStringLookSec, 0.5f, 0.25f, 2f);
            _burstPauseUntil = Mathf.Max(_burstPauseUntil, _lookOnUntil + 0.05f);
        }

        /// <summary>An enemy has come into view of somebody who looks around on his way: the hand goes on until he has noticed him (a hit ends that at once).</summary>
        private bool LookGoesOn(HumanBehaviorProfile fit, float now)
        {
            if (now < _lookOnUntil)
            {
                if (fit != null && Blackboard.targetVisible && Blackboard.target == _lookOnWho && !Blackboard.recentlyDamaged && _burstShotsLeft <= 0) return true;
                _lookOnUntil = 0f;                       // a hit, another enemy or a press: the pause of the trigger ends with the look
                _burstPauseUntil = Mathf.Min(_burstPauseUntil, now + 0.1f);
            }
            if (fit == null || fit.contactLookGoesOn <= 0f || !Blackboard.targetVisible || now >= _aimReactUntil) return false;
            if (!Blackboard.recentlyDamaged) return _scanActive;
            _aimReactUntil = now;
            _reactionReadyAt = Mathf.Min(_reactionReadyAt, now + Random.Range(0.2f, 0.3f));
            return false;
        }

        private float _asideDeg, _asideUntil;
        private bool _reloadWas;

        /// <summary>He turns away from the enemy while he reloads, mostly to the side he walks to, and is back before the gun is ready.</summary>
        private float ReloadLookAside(HumanBehaviorProfile fit, bool enemyInView, float now)
        {
            bool reloads = Soldier.IsReloading;
            if (reloads && !_reloadWas)
            {
                _asideUntil = 0f;
                if (enemyInView && Random.value < fit.reloadLookAsideProb && !TryGetActiveMicroStep(now, out _))
                {
                    float walk = Soldier.Movement != null ? Vector3.Dot(Soldier.Movement.Velocity, transform.right) : 0f;
                    float side = Mathf.Abs(walk) > 0.5f ? Mathf.Sign(walk) : Random.value < 0.5f ? -1f : 1f;
                    _asideDeg = side * LogN(fit.reloadLookAsideDeg, 0.7f, 5f, 75f);
                    _asideUntil = now + LogN(1.1f, 0.35f, 0.4f, 2f);
                }
            }
            _reloadWas = reloads;
            return reloads && now < _asideUntil ? _asideDeg : 0f;
        }

        /// <summary>First round after an enemy has come into view: not before this moment.</summary>
        private float FirstRoundNotBefore(HumanBehaviorProfile fit, float dist, float now)
        {
            if (fit == null || fit.contactTriggerSec == null || fit.contactTriggerSec.Length < 4 || now - _outOfViewSince < 1f) return 0f;
            return now + LogN(fit.contactTriggerSec[dist < 12f ? 0 : dist < 20f ? 1 : dist < 30f ? 2 : 3], fit.contactTriggerSigma, 0.2f, 3.5f);
        }

        // ------------------------------------------------------------------ the hand while firing, the mouse
        private bool _flickPart;                         // this turn covers only a part of the way
        private float _kickAcc, _kickPerRound;           // climb of the view since the last round, and its mean (he knows his gun)
        private float _stringStartAt = -99f;
        private bool _strokeOn;
        private float _strokeUntil, _strokeGain;
        private Vector2 _countRest;

        /// <summary>A round leaves; <paramref name="first"/>: it opens a string.</summary>
        private void WatchRound(bool first, float sinceLast, float now)
        {
            if (first) _stringStartAt = now;
            else if (sinceLast < 0.2f && _kickAcc > 0f) _kickPerRound = _kickPerRound <= 0f ? _kickAcc : Mathf.Lerp(_kickPerRound, _kickAcc, 0.12f);
            _kickAcc = 0f;
        }

        /// <summary>
        /// His hand in a string works in strokes of .15 s with rests of .05 s between them. Downwards it only pulls: by the climb of his gun, full from the third
        /// round on, a little more with the view above the target, less with it below (then the gun lifts it); it never pushes up. Sideways it follows in the strokes.
        /// </summary>
        private void FiringHand(HumanBehaviorProfile fit, float aboveDeg, float now, float dt, ref float yawStep, ref float pitchStep)
        {
            if (now >= _strokeUntil)
            {
                _strokeOn = !_strokeOn;
                _strokeUntil = now + (_strokeOn ? LogN(fit.sprayStrokeSec, 0.8f, 0.03f, 0.8f) : LogN(fit.sprayRestSec, 0.5f, 0.02f, 0.25f));
                float work = fit.sprayStrokeSec * 1.38f, rest = fit.sprayRestSec * 1.13f, sd = fit.sprayStrokeSpread;      // means of the two log-normals
                _strokeGain = Mathf.Exp(sd * Gauss() - 0.5f * sd * sd) * (work + rest) / Mathf.Max(0.01f, work);
            }
            _pitchVel = 0f;
            if (!_strokeOn)
            {
                yawStep = pitchStep = _yawVel = 0f;
                return;
            }
            yawStep += (Mathf.PerlinNoise(now * 5.2f, _noiseSeed + 73f) - 0.5f) * 2f * fit.sprayWeaveDps * dt;
            var gun = Soldier.ActiveFirearm;
            float interval = gun != null && gun.Definition != null ? Mathf.Max(0.05f, gun.Definition.SecondsBetweenShots) : 0.095f;
            float kick = _kickPerRound > 0f ? _kickPerRound : 1.6f * interval * ExpectedGunKickDegPerSec(gun);
            float ramp = now - _lastShotFiredAt > 1.2f * interval ? 0f : Mathf.Clamp01((now - _stringStartAt + 0.5f * dt) / Mathf.Max(0.02f, fit.recoilPullRampSec));
            pitchStep = fit.recoilPullShare * _strokeGain * ramp * kick / interval * Mathf.Clamp(1f + fit.sprayHeightGain * aboveDeg, 0f, 3f) * dt;
        }

        /// <summary>A mouse moves the view in whole counts. What is left over waits for the next frame.</summary>
        private void WholeCounts(HumanBehaviorProfile fit, ref float yawStep, ref float pitchStep)
        {
            if (fit == null || fit.mouseCountDeg <= 0f || (yawStep == 0f && pitchStep == 0f)) return;
            float c = fit.mouseCountDeg * (Soldier.IsAiming ? 0.6f : 1f);
            if (_scanMoving || _flickActive) _countRest = Vector2.zero;      // these moves are planned on the real view: the rest is already in this step
            _countRest += new Vector2(yawStep, pitchStep);
            yawStep = Mathf.Round(_countRest.x / c) * c;
            pitchStep = Mathf.Round(_countRest.y / c) * c;
            _countRest -= new Vector2(yawStep, pitchStep);
        }

        /// <summary>His big turns are more pointed than a smooth curve: a slow start and end around the same peak, so they last longer.</summary>
        private float Pointed(HumanBehaviorProfile fit, float sizeDeg) => fit.panPointed <= 0f ? 0f : fit.panPointed * Mathf.Clamp01((sizeDeg - 5f) / 40f);

        // ------------------------------------------------------------------ trigger on an empty magazine, throws
        private float _emptyHoldUntil;
        private bool _emptyAsked;

        /// <summary>The magazine is empty and his finger is still down. The gun changes it by itself then, as in the player's hands.</summary>
        private bool FingerStaysOnEmpty(HumanBehaviorProfile fit, LR2Firearm gun, float now)
        {
            if (fit == null || fit.emptyHoldMedianSec <= 0f || gun == null) return false;
            if (gun.AmmoInMagazine > 0) { _emptyAsked = false; return false; }
            if (!_emptyAsked)
            {
                _emptyAsked = true;
                _emptyHoldUntil = _prevFireOut ? now + LogN(fit.emptyHoldMedianSec, fit.emptyHoldSigma, 0.02f, 1.2f) : 0f;
            }
            return now < _emptyHoldUntil;
        }

        private bool _throwAsked;
        private float _throwYaw, _throwPitch, _throwAskUntil, _throwArcUntil;

        /// <summary>A throw: he stands for some of them (grenadeStopProb), looks to the spot and up by the range, and throws once the view is there.</summary>
        private void WatchThrow(HumanBehaviorProfile fit, ref SoldierInput input, float now)
        {
            bool asks = _intent.throwGrenade, begins = asks && !_throwAsked;
            _throwAsked = asks;
            if (begins && fit.grenadeStopProb < 1f && fit.grenadeStopSec > 0f && Random.value < fit.grenadeStopProb) _grenadeStopUntil = now + fit.grenadeStopSec;
            if (fit.grenadeArc <= 0f) { if (asks) input.grenade = true; return; }
            if (begins)
            {
                Vector3 delta = (_intent.hasLookPoint ? _intent.lookPoint : Blackboard.targetLastKnown) - Soldier.AimOrigin;
                float dy = delta.y;
                delta.y = 0f;
                _throwYaw = Mathf.Atan2(delta.x, delta.z) * Mathf.Rad2Deg;
                _throwPitch = ThrowPitch(delta.magnitude, dy) + Gauss();
                _throwAskUntil = _throwArcUntil = now + 0.8f;
                _nextFlickAllowedAt = Mathf.Min(_nextFlickAllowedAt, now);
            }
            if (now >= _throwAskUntil) return;
            if (Soldier.IsThrowingGrenade) { _throwAskUntil = 0f; _throwArcUntil = now + 0.4f; return; }      // the view stays until the hand opens
            if (Mathf.Abs(Mathf.DeltaAngle(Soldier.Yaw, _throwYaw)) < 9f && Mathf.Abs(Soldier.Pitch - _throwPitch) < 5f) input.grenade = true;
        }

        /// <summary>He throws in an arc: the further, the higher (2 deg at 15 m, 4 at 28 m, 10 at 40 m; negative = up).</summary>
        private static float ThrowPitch(float dist, float dy = 0f)
        {
            if (LR2.Core.LR2World.IsEarthDefault)
                return -(2f + 0.154f * Mathf.Clamp(dist - 15f, -13f, 13f) + 0.5f * Mathf.Clamp(dist - 28f, 0f, 16f));
            // B430: solve low ballistic arc for LR2World.Gravity (grenadeThrowSpeed = 18.5 m/s, ReleaseGrenade adds +0.12 up bias).
            const float speed = 18.5f;
            const float builtInLoftDeg = 6.84f;
            float d = Mathf.Max(2f, dist * 0.82f);
            float g = LR2.Core.LR2World.Gravity;
            float v2 = speed * speed;
            dy -= 1.5f;     // the hand is that high over the ground: without this a throw under low gravity sails far past
            float disc = v2 * v2 - g * (g * d * d + 2f * dy * v2);
            float elevDeg = disc >= 0f
                ? Mathf.Atan2(v2 - Mathf.Sqrt(disc), g * d) * Mathf.Rad2Deg
                : 42f;
            return Mathf.Clamp(-(elevDeg - builtInLoftDeg), -55f, 32f);
        }
    }
}
