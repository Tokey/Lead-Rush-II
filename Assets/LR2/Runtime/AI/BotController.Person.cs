using System;
using LR2.AI.LLM;
using LR2.Core;
using UnityEngine;

namespace LR2.AI
{
    // Who an LLM bot is (LLM/HumanPopulation: one person of the population, the same through the match) and, in the mode Person, his mind
    // (LLM/BotMind). Every other bot has neither: nothing in this file runs for it, and no random number is drawn.
    public partial class BotController
    {
        private BotMind _mind;
        private HumanPopulation.Draw _draw;
        private LlmPerson _person;
        private HumanBehaviorProfile _personBody, _personBase;
        private float _personTier = -1f;

        /// <summary>The person behind this LLM bot in the mode Person, or null.</summary>
        public BotMind Mind => Archetype == BotArchetype.LlmEnhanced ? (_mind ??= MindMatch.Make(this)) : null;

        /// <summary>Who an LLM bot is, in every mode; null for all other bots and outside a match.</summary>
        public LlmPerson Person
        {
            get
            {
                if (Archetype != BotArchetype.LlmEnhanced) return null;
                RefreshPerson();
                return _person;
            }
        }

        /// <summary>The difficulty of this bot from 0 to 4. An LLM bot plays all formulas of the tier at 3, where they are neutral
        /// (<see cref="ContinuousTier"/>), because his difficulty is already in who he is.</summary>
        public float DifficultyTier => _isAdaptiveMode ? AdaptiveDifficultyTracker.GetBotSpectrumTier(this) : float.IsNaN(SoftLevel) ? Mathf.Clamp(TierIndex, 0, SkillTierCount - 1) : SoftLevel;

        private static int _peopleOn = -1;
        /// <summary>False with <c>-lr2LlmBody fitted</c>: all LLM bots then have the one body of the fitted profile, as on 12-22.</summary>
        public static bool PeopleOn
        {
            get
            {
                if (_peopleOn >= 0) return _peopleOn == 1;
                _peopleOn = 1;
                var a = Environment.GetCommandLineArgs();
                for (int i = 0; i < a.Length - 1; i++)
                    if (string.Equals(a[i], "-lr2LlmBody", StringComparison.OrdinalIgnoreCase) && string.Equals(a[i + 1], "fitted", StringComparison.OrdinalIgnoreCase)) _peopleOn = 0;
                return _peopleOn == 1;
            }
        }

        private void RefreshPerson()
        {
            if (_draw == null && (_draw = MindMatch.DrawFor(this)) == null) return;
            float tier = DifficultyTier;
            var fitted = HumanBehaviorProfileLoader.Current;
            // the same person at another difficulty is the same dice with better or worse hands; small moves of an adaptive match wait
            if (_personBody != null && _personBase == fitted && Mathf.Abs(tier - _personTier) < 0.15f) return;
            _personTier = tier;
            _personBase = fitted;
            var now = HumanPopulation.Person(_draw, tier);
            _personBody = HumanPopulation.Body(_draw, tier, fitted, now.body);
            if (_person == null) _person = now;
            else _person.Become(now);                    // the mind holds on to this object
        }

        /// <summary>The body of an LLM bot at this moment (his own numbers, a little moved by his mood), or null for all others.</summary>
        private HumanBehaviorProfile PersonBody(float now)
        {
            if (!PeopleOn) return null;
            RefreshPerson();
            if (_personBody == null) return null;
            return _personBody.moodSec > 0f ? (_mood ??= new FitMood()).Of(_personBody, now) : _personBody;
        }
    }
}
