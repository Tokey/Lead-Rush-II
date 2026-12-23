using System;

namespace LR2.Score
{
    /// <summary>What the game (or a match log) knows about the player at this moment. No smoothing: <see cref="ScoreFeeder"/> does that.</summary>
    public struct ScoreFacts
    {
        public ScorePhase phase;
        public bool alive, sprinting, aiming, crouching;
        public bool enemySeen;                   // a living enemy is in the picture and nothing is in between
        public float health;                     // 0..1
        public float speed;                      // metres per second over the ground
        public int myScore, bestOther, scoreLimit;
        public float timeLeft, timeLimit;        // seconds; timeLimit 0 = no clock
        public float dark, storm, indoors;       // 0..1
    }

    /// <summary>
    /// The rules that turn facts into <see cref="ScoreState"/> and <see cref="ScoreEvent"/>s, the same for the game (LR2ScorePlayer) and for a match
    /// log (console renderer). The idea of the leaky counters comes from LR2MusicIntensity (B211): shots, hits and near misses each fill a
    /// counter that runs empty by itself, and the heats of all counters are merged like chances, so that no single one decides.
    /// The numbers were set on eight matches of the owner (12-22): a third of the time below 0.3, a third above 0.6.
    /// The music must not tell what the player cannot know: enemies count only when they are seen, when they shoot, or when they hit.
    /// </summary>
    public sealed class ScoreFeeder
    {
        private float _fire, _taken, _dealt, _near, _nearby, _blast;
        private float _seen;                     // 1 while an enemy is in view, falls off after that
        private float _usual = 0.3f;             // the average of the last minute
        private float _value = 0.05f, _danger, _style = 0.4f, _flow = 0.35f, _lead;
        private float _sinceKill = 99f, _sinceHitOut = 9f, _sinceHitIn = 9f, _sinceNear = 9f, _hitOut, _hitIn, _nearSize;
        private int _multi, _streak;
        private int _leadSaid = 99;              // which side of a level score the music has told last
        private ScorePhase _phase = ScorePhase.Silent;
        private bool _said30, _said10;
        private readonly ScoreEvent[] _events = new ScoreEvent[32];
        private int _count;

        public ScoreState State;
        /// <summary>Events before smoothing, for the tuning tools.</summary>
        public float Heat { get; private set; }

        public void Reset()
        {
            _fire = _taken = _dealt = _near = _nearby = _blast = _seen = 0f;
            _usual = 0.3f; _value = 0.05f; _danger = 0f; _style = 0.4f; _flow = 0.35f; _lead = 0f;
            _sinceKill = 99f; _sinceHitOut = _sinceHitIn = _sinceNear = 9f; _hitOut = _hitIn = _nearSize = 0f;
            _multi = _streak = 0;
            _leadSaid = 99;
            _phase = ScorePhase.Silent;
            _said30 = _said10 = false;
            _count = 0;
            State = new ScoreState { phase = ScorePhase.Silent, health = 1f, alive = true, secondsLeft = 9999f };
        }

        public ScoreFeeder() => Reset();

        private void Say(ScoreEventKind kind, float size)
        {
            if (_count < _events.Length) _events[_count++] = new ScoreEvent(kind, ScoreMath.Clamp01(size), 0.0);
        }

        /// <summary>Hands over the events since the last call; returns how many.</summary>
        public int Take(ScoreEvent[] into)
        {
            int n = Math.Min(_count, into.Length);
            Array.Copy(_events, into, n);
            _count = 0;
            return n;
        }

        // ------------------------------------------------------------------------------------------------ what happens

        /// <summary>The player fired one round.</summary>
        public void Shot() { _fire += 1f; }

        /// <summary>Somebody else fired so many metres away.</summary>
        public void ShotNearby(float metres) { if (metres < 45f) _nearby += ScoreMath.Lerp(1f, 0.1f, metres / 45f); }

        /// <summary>The player hit somebody, who lives on.</summary>
        public void HitDealt(float damage)
        {
            _dealt += 0.5f;
            _flow = Math.Min(1f, _flow + 0.03f);
            _hitOut = Math.Max(_hitOut, 0.25f + damage / 80f);
        }

        public void HitTaken(float damage)
        {
            _taken += ScoreMath.Clamp(damage / 34f, 0.4f, 2f);
            _hitIn = Math.Max(_hitIn, 0.25f + damage / 70f);
        }

        /// <summary>One event for each kill: MultiKill for the second and more within 4.5 s, else Headshot, else Kill.</summary>
        public void Kill(bool headshot, float metres)
        {
            _dealt += 1.4f;
            _multi = _sinceKill < 4.5f ? _multi + 1 : 1;
            _sinceKill = 0f;
            _streak++;
            _flow = Math.Min(1f, _flow + (headshot ? 0.24f : 0.19f));
            _hitOut = 0f;                        // the kill says it
            float size = 0.5f + 0.2f * ScoreMath.Clamp01((metres - 15f) / 30f) + 0.05f * Math.Min(4, _streak - 1);
            if (State.health < 0.35f) size += 0.15f;
            if (_multi >= 2) Say(ScoreEventKind.MultiKill, 0.35f + 0.2f * _multi);
            else Say(headshot ? ScoreEventKind.Headshot : ScoreEventKind.Kill, size);
        }

        /// <summary>A drone shot down. On the range that happens every second: it keeps the music warm, but it is no kill.</summary>
        public void Drone()
        {
            _dealt += 0.8f;
            _flow = Math.Min(1f, _flow + 0.03f);
            _hitOut = Math.Max(_hitOut, 0.6f);
        }

        public void Death()
        {
            _fire = _near = _nearby = _dealt = 0f;
            _taken *= 0.4f;
            _streak = 0;
            _multi = 0;
            _flow *= 0.4f;
            _hitIn = 0f;
            Say(ScoreEventKind.Death, 1f);
        }

        public void Respawn()
        {
            _taken = _blast = 0f;
            Say(ScoreEventKind.Respawn, 0.6f);
        }

        /// <summary>A round passed the player's head this close.</summary>
        public void NearMiss(float metres)
        {
            float close = ScoreMath.Clamp01(1f - metres / 3.5f);
            _near += 0.35f + 0.65f * close;
            _nearSize = Math.Max(_nearSize, 0.2f + 0.8f * close);
        }

        /// <summary>A grenade, a drum, a car.</summary>
        public void Explosion(float metres)
        {
            float close = ScoreMath.Clamp01(1f - metres / 45f);
            if (close <= 0f) return;
            _blast += 1.4f * close * close;
            Say(ScoreEventKind.Explosion, 0.12f + 0.88f * close * close);
        }

        /// <summary>Part of a wall came down; area in square metres.</summary>
        public void Collapse(float metres, float area)
        {
            float close = ScoreMath.Clamp01(1f - metres / 40f);
            float big = ScoreMath.Clamp01(0.25f + area / 6f);
            if (close * big > 0.06f) Say(ScoreEventKind.WallCollapse, close * big);
        }

        public void GrenadeThrown() => Say(ScoreEventKind.GrenadeThrown, 0.5f);
        public void LastRound() => Say(ScoreEventKind.LastRound, 0.5f);
        public void Reload() => Say(ScoreEventKind.Reload, 0.4f);
        public void Objective(float size) { _flow = Math.Min(1f, _flow + 0.1f); Say(ScoreEventKind.Objective, size); }

        // ------------------------------------------------------------------------------------------------ the state

        private static float Fall(float x, float dt, float tau) => x * ScoreMath.Exp(-dt / tau);
        private static float Full(float x, float half, float top) => top * (1f - ScoreMath.Exp(-x / half));

        /// <summary>10 or more times a second.</summary>
        public void Tick(float dt, in ScoreFacts f)
        {
            if (dt <= 0f) return;
            dt = Math.Min(dt, 0.25f);
            bool play = f.phase == ScorePhase.Play || f.phase == ScorePhase.SuddenDeath;

            _fire = Fall(_fire, dt, 2.2f);
            _taken = Fall(_taken, dt, 3.5f);
            _dealt = Fall(_dealt, dt, 3.2f);
            _near = Fall(_near, dt, 2.2f);
            _nearby = Fall(_nearby, dt, 1.8f);
            _blast = Fall(_blast, dt, 2.5f);
            _seen = f.enemySeen && f.alive ? Math.Min(1f, _seen + dt * 6f) : Fall(_seen, dt, 1.6f);
            _sinceKill += dt;

            float hSeen = 0.16f * _seen;
            float hFire = Full(_fire, 7f, 0.42f);
            float hTaken = Full(_taken, 2f, 0.6f);
            float hDealt = Full(_dealt, 1.8f, 0.52f);
            float hNear = Full(_near, 4.5f, 0.36f);
            float hNearby = Full(_nearby, 14f, 0.16f);
            float hBlast = Full(_blast, 1.4f, 0.4f);
            Heat = 1f - (1f - hSeen) * (1f - hFire) * (1f - hTaken) * (1f - hDealt) * (1f - hNear) * (1f - hNearby) * (1f - hBlast);

            // the heat of a normal fight lies between 0.2 and 0.8: spread it over the whole range, and in a match that never lets up move the
            // scale with the average of the last minute, so that its quieter moments are still quieter
            float low = f.alive && f.health < 0.45f ? (0.45f - f.health) / 0.45f : 0f;
            float to = 0f;
            if (play)
            {
                to = ScoreMath.Pow(ScoreMath.Clamp01((Heat - 0.12f) / 0.72f), 1.25f) - ScoreMath.Clamp(0.45f * (_usual - 0.42f), -0.05f, 0.14f);
                to = Math.Max(to + (f.sprinting && f.alive ? 0.05f : 0f), 0.3f * low);
                if (!f.alive) to = Math.Min(to, 0.25f);
                to = ScoreMath.Clamp01(to);
                _usual += (to - _usual) * (1f - ScoreMath.Exp(-dt / 50f));
            }
            _value = to > _value ? ScoreMath.MoveTowards(_value, to, 2.6f * dt) : _value + (to - _value) * (1f - ScoreMath.Exp(-dt / 2.6f));

            float danger = f.alive ? 1f - (1f - Full(_taken, 1.7f, 0.8f)) * (1f - Full(_near, 5f, 0.35f)) * (1f - 0.7f * low) * (1f - 0.6f * hBlast) : 0f;
            _danger = danger > _danger ? ScoreMath.MoveTowards(_danger, danger, 4f * dt) : _danger + (danger - _danger) * (1f - ScoreMath.Exp(-dt / 1.8f));

            // the style of the last half minute; a dead or waiting player has none
            if (play && f.alive)
            {
                float push = 0.75f * ScoreMath.Clamp01((f.speed - 0.8f) / 4.6f) + (f.sprinting ? 0.2f : 0f) + 0.35f * ScoreMath.Clamp01(_fire / 6f);
                if (f.crouching) push *= 0.4f;
                if (f.aiming && f.speed < 1.5f) push *= 0.7f;
                _style += (ScoreMath.Clamp01(push) - _style) * (1f - ScoreMath.Exp(-dt / 14f));
            }
            _flow += (0.3f - _flow) * (1f - ScoreMath.Exp(-dt / 38f));

            int limit = Math.Max(1, f.scoreLimit);
            int diff = f.myScore - f.bestOther;
            float leadTo = ScoreMath.Clamp(diff / Math.Max(3f, limit * 0.24f), -1f, 1f);
            _lead += (leadTo - _lead) * (1f - ScoreMath.Exp(-dt / 0.8f));

            float byClock = f.timeLimit > 1f ? ScoreMath.Clamp01(1f - f.timeLeft / f.timeLimit) : 0f;
            float byScore = limit > 1 ? ScoreMath.Clamp01(Math.Max(f.myScore, f.bestOther) / (float)limit) : 0f;

            State.intensity = _value;
            State.contact = _seen;
            State.danger = ScoreMath.Clamp01(_danger);
            State.aggression = ScoreMath.Clamp01((_style - 0.31f) / 0.36f);
            State.flow = ScoreMath.Clamp01(_flow);
            State.health = f.alive ? ScoreMath.Clamp01(f.health) : 0f;
            State.lead = _lead;
            State.progress = f.phase == ScorePhase.SuddenDeath || f.phase >= ScorePhase.Won ? 1f : Math.Max(byClock, byScore);
            State.secondsLeft = f.timeLimit > 1f ? Math.Max(0f, f.timeLeft) : 9999f;
            State.dark = ScoreMath.Clamp01(f.dark);
            State.storm = ScoreMath.Clamp01(f.storm);
            State.indoors = ScoreMath.Clamp01(f.indoors);
            State.sprinting = f.sprinting && f.alive;
            State.aiming = f.aiming && f.alive;
            State.alive = f.alive;
            State.streak = _streak;
            State.phase = f.phase;

            // hits and near misses come in bursts: the largest one of a quarter of a second speaks for them
            _sinceHitOut += dt; _sinceHitIn += dt; _sinceNear += dt;
            if (_hitOut > 0f && _sinceHitOut >= 0.25f) { Say(ScoreEventKind.HitDealt, _hitOut); _hitOut = 0f; _sinceHitOut = 0f; }
            if (_hitIn > 0f && _sinceHitIn >= 0.2f) { Say(ScoreEventKind.HitTaken, _hitIn); _hitIn = 0f; _sinceHitIn = 0f; }
            if (_nearSize > 0.3f && _sinceNear >= 0.8f) { Say(ScoreEventKind.NearMiss, _nearSize); _nearSize = 0f; _sinceNear = 0f; }

            if (f.phase != _phase)
            {
                _phase = f.phase;
                Say(ScoreEventKind.PhaseChanged, 1f);
            }
            if (!play) return;

            int sign = Math.Sign(diff);
            if (_leadSaid == 99) _leadSaid = sign;
            if (sign > 0 && _leadSaid <= 0) { _leadSaid = 1; Say(ScoreEventKind.LeadTaken, ScoreMath.Lerp(0.4f, 1f, State.progress)); }
            else if (sign < 0 && _leadSaid >= 0) { _leadSaid = -1; Say(ScoreEventKind.LeadLost, ScoreMath.Lerp(0.4f, 1f, State.progress)); }
            else if (sign == 0 && _leadSaid != 0) _leadSaid = 0;

            if (f.timeLimit > 45f)
            {
                if (!_said30 && f.timeLeft <= 30f) { _said30 = true; Say(ScoreEventKind.LastThirtySeconds, 1f); }
                if (!_said10 && f.timeLeft <= 10f) { _said10 = true; Say(ScoreEventKind.LastTenSeconds, 1f); }
            }
        }
    }

    /// <summary>
    /// Side by side play: two soldiers on one screen and one score. The score follows the one it is hotter for. It changes over only when the other one
    /// has had clearly more to do for more than a second, and then slides, so that the music does not jump between two pictures.
    /// </summary>
    public sealed class ScorePair
    {
        private float _blend, _hotter;

        /// <summary>0 or 1: whose state and events the composer hears.</summary>
        public int Leader { get; private set; }

        public void Reset() { Leader = 0; _blend = 0f; _hotter = 0f; }

        public ScoreState Blend(in ScoreState first, in ScoreState second, float dt)
        {
            var leads = Leader == 0 ? first : second;
            var other = Leader == 0 ? second : first;
            _hotter = other.alive && (other.intensity > leads.intensity + 0.14f || !leads.alive) ? _hotter + dt : 0f;
            if (_hotter > 1.2f) { Leader = 1 - Leader; _hotter = 0f; }
            _blend = ScoreMath.MoveTowards(_blend, Leader, dt * 1.6f);

            var s = Leader == 0 ? first : second;
            s.intensity = ScoreMath.Lerp(first.intensity, second.intensity, _blend);
            s.contact = ScoreMath.Lerp(first.contact, second.contact, _blend);
            s.danger = ScoreMath.Lerp(first.danger, second.danger, _blend);
            s.aggression = ScoreMath.Lerp(first.aggression, second.aggression, _blend);
            s.flow = ScoreMath.Lerp(first.flow, second.flow, _blend);
            s.health = ScoreMath.Lerp(first.health, second.health, _blend);
            s.lead = ScoreMath.Lerp(first.lead, second.lead, _blend);
            return s;
        }

        /// <summary>Of the soldier who does not lead only the kills are heard, smaller: everything else would be told twice or fits only his picture.</summary>
        public bool Hears(int soldier, ref ScoreEvent what)
        {
            if (soldier == Leader) return true;
            what.size *= 0.6f;
            return what.kind == ScoreEventKind.Kill || what.kind == ScoreEventKind.Headshot || what.kind == ScoreEventKind.MultiKill;
        }
    }
}
