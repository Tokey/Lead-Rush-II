using LR2.AI.LLM;
using LR2.Core;
using LR2.Game;
using UnityEngine;
using UnityEngine.AI;

namespace LR2.AI
{
    /// <summary>
    /// Carries out what the mind of an LLM bot has decided (<see cref="MindCore"/>, mode Person): where the feet go, where the eyes
    /// rest, when a grenade flies. The decisions themselves, their delays and the plan are not made here. Nothing in this file uses
    /// what the person could not know: enemies out of view are where he last saw or believes them, nobody's health is read.
    /// Only LLM bots with a mind come here; every other bot thinks in the main file as before.
    /// </summary>
    public partial class TacticalBotBrain
    {
        private int _pLife = -1, _pFight = -1, _pHurt = -1, _pUnseen = -1, _pLost = -1, _pHeard = -1, _pPlace = -1, _pAmmo = -1;
        private Vector3 _pGoal, _pPeek, _pShuffle, _pSpot, _pDrySpot, _pFlagSpot, _pFlagAt;
        private bool _pHasGoal, _pHasPeek, _pMoving, _pFollows, _pPlaysFlag, _pDuck, _pSights, _pArrived, _pHasLast, _pHasDry;
        private float _pUntil, _pShuffleUntil, _pFollowUntil, _pFlagUntil, _pFlagSpotUntil, _pDryUntil, _pNadeAt, _pNadeAgainAt = -1f;
        private PlanAmmo _pDryWay;
        private BotIntent _pLast;

        private void ForgetPerson()
        {
            _pFight = _pHurt = _pUnseen = _pLost = _pHeard = _pPlace = _pAmmo = -1;
            _pHasGoal = _pHasPeek = _pMoving = _pDuck = _pSights = _pArrived = _pHasLast = _pHasDry = false;
            _pUntil = _pShuffleUntil = _pFlagSpotUntil = _pDryUntil = 0f;
            _pNadeAt = 0f;
            _pNadeAgainAt = -1f;
            _pLast = default;
        }

        private BotIntent Keep(BotIntent intent)
        {
            _pLast = intent;
            _pHasLast = true;
            return intent;
        }

        private BotIntent ThinkPerson(BotMind mind, BotBlackboard bb, BotIntent intent, HumanBehaviorProfile fit, float now)
        {
            var core = mind.core;
            if (_pLife != mind.Life) { _pLife = mind.Life; ForgetPerson(); }
            bool sees = bb.target != null && bb.targetVisible;
            intent.target = sees ? bb.target : null;
            intent.allowFire = true;

            // somebody has just come into view: hands and eyes are quick, the feet go on until the head has caught up
            if (core.Noticing && _pHasLast)
            {
                var on = _pLast;
                on.target = core.Overlooks ? null : bb.target;
                on.allowFire = !core.Overlooks;                      // without it the look on the way goes on too (BotController.UpdateAim)
                on.throwGrenade = on.forceReload = false;
                return on;
            }

            if (core.Hurt && core.HurtWay != PlanHurt.Fight) return Keep(PersonHurt(mind, bb, intent, fit, now, sees));

            bool fights = core.Fight != MindFight.None && (sees || (mind.LastSeenWho != null && mind.LastSeenWho.IsAlive));
            var flag = FlagZoneController.Instance;
            if (flag != null && !fights && !core.Settling && !core.Unseen && PlaysFlag(mind, now) &&
                flag.IsHostileCapturingOrContesting(_bot.Combatant, out float urgency) && urgency >= 0.35f)
                return Keep(PersonFlag(mind, bb, intent, flag, now, true));

            if (fights) return Keep(PersonFight(mind, bb, intent, fit, now, sees));

            if (core.Settling && _pHasLast)
            {
                // out of view a moment ago: he still stands in the fight and has not decided anything yet
                SetGoal(BotGoal.Engage, now);
                CurrentReason = "He is out of view";
                intent.goal = BotGoal.Engage;
                LookTo(ref intent, mind.LastSeenPos);
                return Keep(intent);
            }

            if (core.Unseen) return Keep(PersonUnseen(mind, bb, intent, now));
            if (core.Lost && core.LostWay != PlanLost.Leave) return Keep(PersonLost(mind, bb, intent, fit, now));
            ReleaseCover();
            if (core.Heard && core.HeardWay != PlanHeard.Pass) return Keep(PersonHeard(mind, bb, intent, fit, now));
            if (flag != null && PlaysFlag(mind, now)) return Keep(PersonFlag(mind, bb, intent, flag, now, false));
            if (bb.squadLeader != null && bb.squadLeader.IsAlive && Follows(mind, now)) return Keep(Follow(bb, intent, now));
            return Keep(PersonPlaces(mind, bb, intent, now));
        }

        // ------------------------------------------------------------------ what he knows of the danger
        private static Vector3 ThreatPoint(BotMind mind, BotBlackboard bb, float now)
        {
            if (now - mind.LastSeenAt < 6f && mind.LastSeenAt >= mind.ShotAt - 1.5f) return mind.LastSeenPos;
            if (now - mind.ShotAt < 8f) return mind.ShotFrom;
            if (now - mind.LastSeenAt < 12f) return mind.LastSeenPos;
            if (now - mind.HeardAt < 8f) return mind.HeardPos;
            return bb.position + Quaternion.Euler(0f, bb.yaw, 0f) * Vector3.forward * 12f;
        }

        private static void LookTo(ref BotIntent intent, Vector3 ground)
        {
            intent.hasLookPoint = true;
            intent.lookPoint = ground + Vector3.up * 1.4f;
        }

        /// <summary>A place to get away to: off the line to the danger, out of its view if there is one, not too far.</summary>
        private static Vector3 Refuge(BotMind mind, BotBlackboard bb, Vector3 danger, float far)
        {
            Vector3 away = bb.position - danger;
            away.y = 0f;
            away = away.sqrMagnitude > 0.01f ? away.normalized : Vector3.forward;
            Vector3 eye = danger + Vector3.up * 1.5f;
            float Score(Vector3 p)
            {
                Vector3 to = p - bb.position;
                to.y = 0f;
                float d = to.magnitude;
                if (d < 3.5f || d > far + 12f) return float.MinValue;
                float s = Vector3.Dot(to / d, away) * 10f - Mathf.Abs(d - far * 0.7f) * 0.35f + mind.core.Dice.Range(0f, 4f);
                if (Physics.Linecast(eye, p + Vector3.up * 1.3f, LR2Layers.VisionMask, QueryTriggerInteraction.Ignore)) s += 7f;
                return s;
            }
            Vector3 best = AwayFrom(bb.position, danger, far * 0.6f);
            float bestScore = Score(best);
            for (int i = 0; i < MindMatch.Map.Count; i++)
            {
                Vector3 p = MindMatch.PlacePos(i);
                float s = Score(p);
                if (s > bestScore) { bestScore = s; best = p; }
            }
            return best;
        }

        // ------------------------------------------------------------------ hurt
        private BotIntent PersonHurt(BotMind mind, BotBlackboard bb, BotIntent intent, HumanBehaviorProfile fit, float now, bool sees)
        {
            var core = mind.core;
            bool cover = core.HurtWay == PlanHurt.Cover;
            Vector3 danger = ThreatPoint(mind, bb, now);
            if (_pHurt != core.HurtSerial)
            {
                _pHurt = core.HurtSerial;
                if (!cover) ReleaseCover();                          // the place he had is free for others
                _pGoal = cover && PickCover(bb, danger, 22f) ? _cover.transform.position : Refuge(mind, bb, danger, cover ? 14f : 26f);
            }
            SetGoal(BotGoal.Retreat, now);
            CurrentReason = cover ? "Hurt: into cover" : "Hurt: away from here";
            intent.goal = BotGoal.Retreat;
            float way = Vector3.Distance(bb.position, _pGoal);
            intent.hasDestination = way > 1f;
            intent.destination = _pGoal;
            intent.allowSprint = way > 2.5f;
            // somebody close in front of him is shot at on the way, far ones only from the new place
            intent.allowFire = sees && (bb.targetDistance < 7f + 9f * mind.person.courage || way < 2.5f);
            if (way < 2.5f || intent.allowFire) LookTo(ref intent, danger);
            if (way < 1.5f && !sees)
            {
                intent.crouch = _cover != null && _cover.crouchCover;
                intent.forceReload = bb.ammo01 < 0.7f && !bb.isReloading;
            }
            if (!intent.allowFire) PersonGrenade(mind, bb, ref intent, fit, now, PlanNadeFor.Escape, danger);
            return intent;
        }

        // ------------------------------------------------------------------ an enemy in view
        private BotIntent PersonFight(BotMind mind, BotBlackboard bb, BotIntent intent, HumanBehaviorProfile fit, float now, bool sees)
        {
            var core = mind.core;
            var dice = core.Dice;
            Vector3 foe = sees ? bb.targetLastKnown : mind.LastSeenPos;
            float dist = Vector3.Distance(bb.position, foe);
            SetGoal(BotGoal.Engage, now);
            intent.goal = BotGoal.Engage;
            LookTo(ref intent, foe);

            // ---- few rounds left
            if (core.LowAmmo && _pAmmo != core.AmmoSerial)
            {
                _pAmmo = core.AmmoSerial;
                _pDryWay = core.AmmoWay;
                _pDryUntil = now + 4.5f;
                _pHasDry = _pDryWay == PlanAmmo.Away || (_pDryWay == PlanAmmo.Cover && PickCover(bb, foe, 13f));
                if (_pHasDry) _pDrySpot = _pDryWay == PlanAmmo.Cover ? _cover.transform.position : Refuge(mind, bb, foe, 16f);
            }
            if (_pHasDry && now < _pDryUntil && _pDryWay != PlanAmmo.Fight && (core.LowAmmo || bb.isReloading))
            {
                float left = Vector3.Distance(bb.position, _pDrySpot);
                SetGoal(BotGoal.TakeCover, now);
                CurrentReason = _pDryWay == PlanAmmo.Cover ? "Few rounds: into cover to reload" : "Few rounds: away to reload";
                intent.goal = BotGoal.TakeCover;
                intent.hasDestination = left > 0.9f;
                intent.destination = _pDrySpot;
                intent.allowSprint = left > 4f && (!sees || dist > 10f);
                intent.allowFire = sees && !bb.isReloading && dist < 11f;
                intent.forceReload = !bb.isReloading && (!sees || dist > 12f || left < 2f);
                return intent;
            }

            bool fresh = _pFight != core.FightSerial;
            if (fresh)
            {
                _pFight = core.FightSerial;
                _pHasGoal = false;
                _pDuck = dist > 12f && dice.Chance(0.22f);
                _pUntil = 0f;
                if (sees) { _pPeek = bb.position; _pHasPeek = true; }
            }

            switch (core.Fight)
            {
                case MindFight.Push:
                    CurrentReason = "Push him";
                    intent.hasDestination = dist > 2.4f;
                    intent.destination = foe;
                    intent.allowSprint = !sees && dist > 6f;
                    break;

                case MindFight.Back:
                    if (fresh) { _pGoal = AwayFrom(bb.position, foe, dice.Range(5f, 9f)); _pHasGoal = true; }
                    CurrentReason = "Back off and shoot";
                    intent.hasDestination = _pHasGoal && Vector3.Distance(bb.position, _pGoal) > 1f;
                    intent.destination = _pGoal;
                    break;

                case MindFight.Hold:
                    CurrentReason = "Hold the angle";
                    intent.peekStyle = BotPeekStyle.HoldAngle;
                    intent.crouch = _pDuck && sees;
                    break;

                case MindFight.Close:
                    CurrentReason = "Get closer";
                    intent.hasDestination = dist > mind.person.nearM + 3f;
                    intent.destination = foe;
                    intent.allowSprint = !sees && dist > 9f;
                    break;

                case MindFight.Leave:
                    if (fresh) { _pGoal = Refuge(mind, bb, foe, 22f); _pHasGoal = true; }
                    SetGoal(BotGoal.Retreat, now);
                    CurrentReason = "Break off";
                    intent.goal = BotGoal.Retreat;
                    intent.hasDestination = Vector3.Distance(bb.position, _pGoal) > 1.2f;
                    intent.destination = _pGoal;
                    intent.allowSprint = true;
                    intent.allowFire = sees && (dist < 9f || !intent.hasDestination);
                    if (!intent.allowFire) intent.hasLookPoint = false;          // he looks where he runs
                    break;

                case MindFight.Peek:
                case MindFight.Cover:
                    bool hides = core.Fight == MindFight.Cover;
                    if (fresh)
                    {
                        _pHasGoal = PickCover(bb, foe, hides ? 16f : 9f);
                        if (_pHasGoal) _pGoal = _cover.transform.position;
                        _pUntil = now + (hides ? dice.Range(0f, 0.5f) : dice.LogNormal(1.5f, 0.4f, 0.7f, 3.2f));
                    }
                    if (!_pHasGoal || now < _pUntil) CurrentReason = _pHasGoal ? "Peek and shoot" : "No cover near: strafe";
                    else
                    {
                        SetGoal(BotGoal.TakeCover, now);
                        CurrentReason = "Behind cover again";
                        intent.goal = BotGoal.TakeCover;
                        intent.hasDestination = Vector3.Distance(bb.position, _pGoal) > 0.8f;
                        intent.destination = _pGoal;
                        intent.allowSprint = !sees;
                    }
                    break;

                default:
                    CurrentReason = "Strafe and shoot";
                    intent.hasDestination = !sees && dist > 3f;
                    intent.destination = foe;
                    break;
            }
            KeepNearFlag(ref intent, bb);
            if (sees) PersonGrenade(mind, bb, ref intent, fit, now, CountInView(now) >= 2 ? PlanNadeFor.Group : PlanNadeFor.Flush, foe);
            return intent;
        }

        private static readonly System.Collections.Generic.List<ThreatRecord> PThreats = new System.Collections.Generic.List<ThreatRecord>(16);

        private int CountInView(float now)
        {
            int n = 0;
            if (_bot.Perception == null) return 0;
            _bot.Perception.CopyThreatsNonAlloc(PThreats);
            foreach (var r in PThreats) if (r.visible || now - r.lastSeenTime < 1.5f) n++;
            return n;
        }

        /// <summary>Who fights at the flag does not run after somebody out of the zone.</summary>
        private void KeepNearFlag(ref BotIntent intent, BotBlackboard bb)
        {
            var flag = FlagZoneController.Instance;
            if (flag == null || !intent.hasDestination || intent.goal == BotGoal.Retreat || !_pPlaysFlag) return;
            if (Vector3.Distance(bb.position, flag.ActiveFlagPosition) > flag.ActiveRadius + 1f) return;
            Vector3 off = intent.destination - flag.ActiveFlagPosition;
            off.y = 0f;
            float most = Mathf.Max(2f, flag.ActiveRadius * 0.85f);
            if (off.magnitude <= most) return;
            Vector3 p = flag.ActiveFlagPosition + off.normalized * most;
            intent.destination = NavMesh.SamplePosition(p, out var hit, 2.5f, NavMesh.AllAreas) ? hit.position : p;
        }

        // ------------------------------------------------------------------ shot at from somewhere
        private BotIntent PersonUnseen(BotMind mind, BotBlackboard bb, BotIntent intent, float now)
        {
            var core = mind.core;
            var dice = core.Dice;
            Vector3 from = mind.ShotFrom;
            if (_pUnseen != core.UnseenSerial)
            {
                _pUnseen = core.UnseenSerial;
                _pUntil = 0f;
                switch (core.UnseenWay)
                {
                    case PlanUnseen.Cover:
                        _pGoal = PickCover(bb, from, 16f) ? _cover.transform.position : Refuge(mind, bb, from, 13f);
                        break;
                    case PlanUnseen.Run:
                        ReleaseCover();
                        // on his way, or to the side when the way leads to the gun
                        Vector3 on = _pHasLast && _pLast.hasDestination ? _pLast.destination : MindMatch.PlacePos(core.Place);
                        Vector3 a = on - bb.position, b = from - bb.position;
                        a.y = b.y = 0f;
                        _pGoal = core.Place < 0 || a.sqrMagnitude < 16f || Vector3.Angle(a, b) < 45f ? Refuge(mind, bb, from, 18f) : on;
                        break;
                }
            }
            if (core.UnseenWay == PlanUnseen.Turn)
            {
                SetGoal(BotGoal.Investigate, now);
                CurrentReason = "Shot at: turn round";
                intent.goal = BotGoal.Investigate;
                if (now >= _pUntil)
                {
                    // nobody who is shot at stands still while he looks for the gun
                    _pUntil = now + dice.Range(0.6f, 1.3f);
                    Vector3 to = from - bb.position;
                    to.y = 0f;
                    Vector3 side = to.sqrMagnitude > 0.01f ? Vector3.Cross(Vector3.up, to.normalized) : Vector3.right;
                    Vector3 p = bb.position + side * (dice.Chance(0.5f) ? 1f : -1f) * dice.Range(1.8f, 3.6f);
                    _pGoal = NavMesh.SamplePosition(p, out var hit, 2f, NavMesh.AllAreas) ? hit.position : bb.position;
                }
                intent.hasDestination = Vector3.Distance(bb.position, _pGoal) > 0.7f;
                intent.destination = _pGoal;
                LookTo(ref intent, from);
                return intent;
            }
            bool cover = core.UnseenWay == PlanUnseen.Cover;
            SetGoal(cover ? BotGoal.TakeCover : BotGoal.MoveTo, now);
            CurrentReason = cover ? "Shot at: into cover" : "Shot at: keep running";
            intent.goal = cover ? BotGoal.TakeCover : BotGoal.MoveTo;
            float way = Vector3.Distance(bb.position, _pGoal);
            intent.hasDestination = way > 1f;
            intent.destination = _pGoal;
            intent.allowSprint = way > 2f;
            if (way < 2.5f) LookTo(ref intent, from);
            return intent;
        }

        // ------------------------------------------------------------------ out of sight
        private BotIntent PersonLost(BotMind mind, BotBlackboard bb, BotIntent intent, HumanBehaviorProfile fit, float now)
        {
            var core = mind.core;
            var dice = core.Dice;
            var way = core.LostWay;
            if (_pLost != core.LostSerial)
            {
                _pLost = core.LostSerial;
                _pArrived = _pMoving = false;
                _pShuffleUntil = 0f;
                _pSights = dice.Chance(0.3f + 0.4f * mind.person.patience);
                _pUntil = now + dice.LogNormal(1.3f + 1.6f * mind.person.patience, 0.4f, 0.7f, 4.5f);
                _pHasGoal = false;
                if (way == PlanLost.Flank && TryPickFlank(bb, out var flank)) { _pGoal = flank; _pHasGoal = true; }
                else if (way != PlanLost.Wait && way != PlanLost.Watch) _pGoal = Ahead(mind, dice.Range(0.3f, 1.2f));
            }
            Vector3 there = mind.LastSeenPos;
            float dist = Vector3.Distance(bb.position, there);
            LookTo(ref intent, there);

            if (way == PlanLost.Wait)
            {
                SetGoal(BotGoal.HoldPosition, now);
                intent.goal = BotGoal.HoldPosition;
                bool again = now >= _pUntil && _pHasPeek && Vector3.Distance(bb.position, _pPeek) < 12f;
                CurrentReason = again ? "Look for him again" : "Wait for him";
                if (again)
                {
                    intent.hasDestination = Vector3.Distance(bb.position, _pPeek) > 0.8f;
                    intent.destination = _pPeek;
                }
                else intent.crouch = _cover != null && _cover.crouchCover && Vector3.Distance(bb.position, _cover.transform.position) < 1.3f;
                intent.forceAds = _pSights && dist > 6f && !bb.isReloading;
                PersonGrenade(mind, bb, ref intent, fit, now, PlanNadeFor.Flush, there);
                return intent;
            }

            if (way == PlanLost.Watch)
            {
                // what most people do: they go on moving about, the crosshair stays where he went
                SetGoal(BotGoal.Engage, now);
                CurrentReason = "Watch where he went";
                intent.goal = BotGoal.Engage;
                if (now >= _pShuffleUntil)
                {
                    _pShuffleUntil = now + dice.LogNormal(0.9f, 0.4f, 0.45f, 2.2f);
                    Vector3 to = there - bb.position;
                    to.y = 0f;
                    Vector3 side = to.sqrMagnitude > 0.01f ? Vector3.Cross(Vector3.up, to.normalized) : Vector3.right;
                    Vector3 p = bb.position + side * ((dice.Chance(0.5f) ? 1f : -1f) * dice.Range(1.2f, 3.4f)) + to.normalized * dice.Range(-1.2f, 1.6f);
                    _pMoving = false;
                    if (dice.Chance(0.8f) && NavMesh.SamplePosition(p, out var hit, 1.5f, NavMesh.AllAreas)) { _pMoving = true; _pShuffle = hit.position; }
                }
                intent.hasDestination = _pMoving && Vector3.Distance(bb.position, _pShuffle) > 0.6f;
                intent.destination = _pShuffle;
                intent.forceReload = bb.ammo01 < 0.3f && !bb.isReloading;
                PersonGrenade(mind, bb, ref intent, fit, now, PlanNadeFor.Flush, there);
                return intent;
            }

            ReleaseCover();
            if (way == PlanLost.Flank && _pHasGoal && !_pArrived)
            {
                SetGoal(BotGoal.Flank, now);
                CurrentReason = "Go round to him";
                intent.goal = BotGoal.Flank;
                intent.hasDestination = true;
                intent.destination = _pGoal;
                intent.allowSprint = true;
                if (Vector3.Distance(bb.position, _pGoal) < 2f)
                {
                    _pArrived = true;
                    _pGoal = there;
                }
                PersonGrenade(mind, bb, ref intent, fit, now, PlanNadeFor.Flush, there);
                return intent;
            }

            // after him: to where he was seen last, and once further the way he was running
            SetGoal(BotGoal.Hunt, now);
            CurrentReason = "Go after him";
            intent.goal = BotGoal.Hunt;
            float left = Vector3.Distance(bb.position, _pGoal);
            if (left < 1.7f && !_pArrived)
            {
                _pArrived = true;
                Vector3 run = mind.LastSeenVelocity;
                run.y = 0f;
                Vector3 p = _pGoal + (run.sqrMagnitude > 1f ? run.normalized : Quaternion.Euler(0f, bb.yaw, 0f) * Vector3.forward) * dice.Range(4f, 8f);
                if (NavMesh.SamplePosition(p, out var hit, 3f, NavMesh.AllAreas)) _pGoal = hit.position;
                left = Vector3.Distance(bb.position, _pGoal);
            }
            intent.hasDestination = left > 1.2f;
            intent.destination = _pGoal;
            intent.allowSprint = left > (core.Pace == PlanPace.Fast ? 4f : 7f);
            if (_pArrived) intent.hasLookPoint = false;                          // the old spot is empty: he looks where he goes
            else PersonGrenade(mind, bb, ref intent, fit, now, PlanNadeFor.Flush, there);
            return intent;
        }

        /// <summary>Where somebody who was running that way should be by now, as far as the floor goes.</summary>
        private static Vector3 Ahead(BotMind mind, float seconds)
        {
            Vector3 run = mind.LastSeenVelocity;
            run.y = 0f;
            Vector3 p = mind.LastSeenPos + Vector3.ClampMagnitude(run * seconds, 6f);
            if (!NavMesh.SamplePosition(mind.LastSeenPos, out var from, 2f, NavMesh.AllAreas)) return mind.LastSeenPos;
            return NavMesh.Raycast(from.position, p, out var edge, NavMesh.AllAreas) ? edge.position : p;
        }

        // ------------------------------------------------------------------ a sound
        private BotIntent PersonHeard(BotMind mind, BotBlackboard bb, BotIntent intent, HumanBehaviorProfile fit, float now)
        {
            var core = mind.core;
            if (_pHeard != core.HeardSerial || ((_pGoal - mind.HeardPos).sqrMagnitude > 25f && now >= _pUntil))
            {
                _pHeard = core.HeardSerial;
                _pGoal = mind.HeardPos;
                _pUntil = now + core.Dice.Range(1f, 2f);
            }
            LookTo(ref intent, _pGoal);
            float way = Vector3.Distance(bb.position, _pGoal);
            if (core.HeardWay == PlanHeard.Go)
            {
                SetGoal(BotGoal.Investigate, now);
                CurrentReason = "Go to the sound";
                intent.goal = BotGoal.Investigate;
                intent.hasDestination = way > 1.5f;
                intent.destination = _pGoal;
                intent.allowSprint = way > (core.Pace == PlanPace.Slow ? 18f : 10f);
            }
            else
            {
                SetGoal(BotGoal.HoldPosition, now);
                CurrentReason = "Stand still and listen";
                intent.goal = BotGoal.HoldPosition;
            }
            PersonGrenade(mind, bb, ref intent, fit, now, PlanNadeFor.Corner, _pGoal);
            return intent;
        }

        // ------------------------------------------------------------------ the flag
        /// <summary>Nobody plays for the flag all the time: now and then he follows his own plan for a while.</summary>
        private bool PlaysFlag(BotMind mind, float now)
        {
            if (now >= _pFlagUntil)
            {
                _pFlagUntil = now + mind.core.Dice.Range(14f, 30f);
                _pPlaysFlag = mind.core.Dice.Chance(0.72f + 0.25f * mind.person.company);
            }
            return _pPlaysFlag;
        }

        private BotIntent PersonFlag(BotMind mind, BotBlackboard bb, BotIntent intent, FlagZoneController flag, float now, bool urgent)
        {
            var dice = mind.core.Dice;
            Vector3 centre = flag.ActiveFlagPosition;
            if (now >= _pFlagSpotUntil || (centre - _pFlagAt).sqrMagnitude > 1f)
            {
                _pFlagAt = centre;
                _pFlagSpotUntil = now + dice.Range(4f, 10f);
                // who is brave stands at the pole, who is patient at the edge
                float ring = Mathf.Lerp(flag.CoreRadius * 0.6f, flag.ActiveRadius * 0.85f, Mathf.Clamp01(0.5f + 0.5f * (mind.person.patience - mind.person.courage) + dice.Range(-0.35f, 0.35f)));
                Vector3 p = centre + Quaternion.Euler(0f, dice.Range(0f, 360f), 0f) * Vector3.forward * ring;
                _pFlagSpot = NavMesh.SamplePosition(p, out var hit, 3f, NavMesh.AllAreas) ? hit.position : centre;
            }
            SetGoal(BotGoal.MoveTo, now);
            CurrentReason = urgent ? "Save the flag" : "Go for the flag";
            intent.goal = BotGoal.MoveTo;
            float way = Vector3.Distance(bb.position, _pFlagSpot);
            intent.hasDestination = way > 1.2f;
            intent.destination = _pFlagSpot;
            intent.allowSprint = way > (urgent ? 5f : Mathf.Max(6f, mind.core.RunBeyond));
            if (bb.target != null && bb.TimeSinceInfo < 8f) LookTo(ref intent, bb.targetLastKnown);
            else TrySetWatchLookPoint(ref intent, bb, way > 2f ? _pFlagSpot : centre + (_pFlagSpot - centre) * 4f, now);
            return intent;
        }

        // ------------------------------------------------------------------ on his own way
        private bool Follows(BotMind mind, float now)
        {
            if (now >= _pFollowUntil)
            {
                _pFollowUntil = now + mind.core.Dice.Range(12f, 28f);
                _pFollows = mind.core.Dice.Chance(0.1f + 0.8f * mind.person.company);
            }
            return _pFollows;
        }

        private BotIntent PersonPlaces(BotMind mind, BotBlackboard bb, BotIntent intent, float now)
        {
            var core = mind.core;
            var dice = core.Dice;
            if (core.Place < 0) return Patrol(bb, intent, now);
            if (_pPlace != core.PlaceSerial)
            {
                _pPlace = core.PlaceSerial;
                _pShuffleUntil = 0f;
                _pMoving = false;
                // nobody stops twice on the same stone
                Vector3 p = MindMatch.PlacePos(core.Place) + new Vector3(dice.Range(-1.6f, 1.6f), 0f, dice.Range(-1.6f, 1.6f));
                _pSpot = NavMesh.SamplePosition(p, out var hit, 1.5f, NavMesh.AllAreas) ? hit.position : MindMatch.PlacePos(core.Place);
            }
            if (core.Staying)
            {
                SetGoal(BotGoal.HoldPosition, now);
                CurrentReason = core.Quiet ? "Nobody here: listen" : "Stay here a while";
                intent.goal = BotGoal.HoldPosition;
                if (now >= _pShuffleUntil)
                {
                    _pMoving = !_pMoving;
                    if (_pMoving)
                    {
                        Vector3 p = _pSpot + new Vector3(dice.Range(-2.6f, 2.6f), 0f, dice.Range(-2.6f, 2.6f));
                        _pShuffle = NavMesh.SamplePosition(p, out var hit, 2f, NavMesh.AllAreas) ? hit.position : _pSpot;
                        _pShuffleUntil = now + dice.Range(0.7f, 1.7f);
                    }
                    else _pShuffleUntil = now + dice.LogNormal(0.7f + 1.1f * mind.person.patience, 0.55f, 0.35f, 4.5f);
                }
                if (_pMoving)
                {
                    intent.hasDestination = Vector3.Distance(bb.position, _pShuffle) > 0.6f;
                    intent.destination = _pShuffle;
                }
                Vector3 outwards = _pSpot - new Vector3(MindMatch.Map.centreX, _pSpot.y, MindMatch.Map.centreZ);
                TrySetWatchLookPoint(ref intent, bb, bb.position - outwards, now);
                return intent;
            }
            SetGoal(BotGoal.Patrol, now);
            CurrentReason = core.Quiet ? "Nobody here: go and look" : "On the way to the next place";
            intent.goal = BotGoal.Patrol;
            float way = Vector3.Distance(bb.position, _pSpot);
            intent.hasDestination = true;
            intent.destination = _pSpot;
            intent.allowSprint = way > core.RunBeyond;
            TrySetWatchLookPoint(ref intent, bb, _pSpot, now);
            return intent;
        }

        // ------------------------------------------------------------------ grenades
        /// <summary>
        /// A throw at the place where he believes somebody: how often is his own (the rate of his body, or of his person), more or
        /// less by the plan and by the kind of chance. The rules of the fitted bot about when a player throws hold here too.
        /// </summary>
        private void PersonGrenade(BotMind mind, BotBlackboard bb, ref BotIntent intent, HumanBehaviorProfile fit, float now, PlanNadeFor chance, Vector3 at)
        {
            var soldier = _bot != null ? _bot.Soldier : null;
            if (intent.throwGrenade || soldier == null || soldier.GrenadesLeft <= 0 || soldier.IsThrowingGrenade || now < _pNadeAt) return;
            const float step = 0.45f;
            _pNadeAt = now + step;
            bool sees = bb.targetVisible && bb.target != null;
            float d = Vector3.Distance(bb.position, at);
            float farthest = fit != null && fit.grenadeMaxDistM > 0f ? fit.grenadeMaxDistM : 30f;
            if (d < (sees ? 6.8f : 5.2f) || d > farthest) return;
            if (sees && _bot.TimeSinceLastTargetAcquire < 1.1f && bb.targetDistance < 16f) return;
            if (chance != PlanNadeFor.Escape && bb.underFire && bb.health01 < 0.3f) return;
            float sinceShot = _bot.TimeSinceLastShot;

            if (_pNadeAgainAt > 0f && now >= _pNadeAgainAt)
            {
                bool late = now - _pNadeAgainAt > 2.5f;
                _pNadeAgainAt = -1f;
                if (!late && !(sees && sinceShot < 0.5f)) { ThrowAt(ref intent, at, d, "Grenade: one more"); return; }
            }

            float perMinute = fit != null && fit.grenadeRatePerMin > 0.1f ? fit.grenadeRatePerMin : mind.person.grenadesPerMin;
            perMinute = Mathf.Clamp(mind.core.NadeRate(perMinute, chance), 0f, 11.5f);
            if (perMinute < 0.02f) return;
            float gap = 60f / perMinute;
            float p = step * 2.85f / Mathf.Max(2.1f, gap);
            if (fit != null)
            {
                p *= sees ? fit.grenadeVisibleThrowScale : fit.grenadeHiddenThrowScale;
                if (sees) p *= sinceShot < 0.5f ? fit.grenadeFiringScale : sinceShot < 1.5f ? fit.grenadeAfterShotScale : 1f;
                else if (now - mind.LastSeenAt < 1f) p *= fit.grenadeLostFreshScale;
                else if (now - mind.LastSeenAt < 3f) p *= fit.grenadeLostScale;
                if (soldier.IsSprinting) p *= fit.grenadeSprintScale;
            }
            if (!mind.core.Dice.Chance(Mathf.Clamp01(p))) return;
            ThrowAt(ref intent, at, d, chance == PlanNadeFor.Corner ? "Grenade: into the corner"
                                     : chance == PlanNadeFor.Group ? "Grenade: at the group"
                                     : chance == PlanNadeFor.Escape ? "Grenade: to get away" : sees ? "Grenade: at him" : "Grenade: get him out of there");
            _pNadeAt = now + Mathf.Max(2.1f, gap * mind.core.Dice.Range(0.2f, 0.42f));
            if (fit != null && fit.grenadeFollowupProb > 0f && mind.core.Dice.Chance(fit.grenadeFollowupProb))
            {
                _pNadeAgainAt = now + mind.core.Dice.Range(0.6f, 1.1f);
                _pNadeAt = Mathf.Min(_pNadeAt, _pNadeAgainAt);
            }
        }

        private void ThrowAt(ref BotIntent intent, Vector3 at, float distance, string reason)
        {
            intent.throwGrenade = true;
            intent.allowFire = false;
            intent.hasLookPoint = true;
            intent.lookPoint = at + Vector3.up * (1.2f + distance * 0.08f);
            CurrentReason = reason;
        }
    }
}
