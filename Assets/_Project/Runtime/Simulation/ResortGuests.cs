using System.Collections.Generic;
using ChairliftCo.Core.Guests;
using ChairliftCo.Core.Randomness;
using ChairliftCo.Core.Terrain;
using ChairliftCo.Core.Trails;
using ChairliftCo.Runtime.Terrain;
using UnityEngine;

namespace ChairliftCo.Runtime.Simulation
{
    /// <summary>
    /// The game's guest roster (Step 5.1): generated on first use from the linked terrain's seed (else the
    /// default seed) with <see cref="InitialGuests"/> guests, all expected. Moving guests come in 5.3–5.9;
    /// arrivals replace the fixed initial count in M6–M7.
    /// </summary>
    [DisallowMultipleComponent]
    [AddComponentMenu("Chairlift & Co./Resort Guests")]
    public sealed class ResortGuests : MonoBehaviour
    {
        /// <summary>Development fixture: guests generated up front until arrivals exist.</summary>
        public const int DefaultInitialGuests = 100;

        [Tooltip("Terrain whose seed the roster uses (optional; the default seed otherwise).")]
        [SerializeField] TerrainView terrain;

        [Tooltip("Guests generated when the roster is created (development fixture until arrivals, M6–M7).")]
        [SerializeField, Min(0)] int initialGuests = DefaultInitialGuests;

        GuestRoster _roster;
        int _rosterSeed;
        GuestRosterSettings _settings;

        public TerrainView Terrain { get => terrain; set => terrain = value; }

        public int InitialGuests
        {
            get => initialGuests;
            set => initialGuests = Mathf.Max(0, value);
        }

        /// <summary>What the roster draws guests from (profiles, needs, satisfaction, arrivals); defaults unless set. Takes effect at the next <see cref="ResetRoster"/>.</summary>
        public GuestRosterSettings Settings
        {
            get => _settings ??= new GuestRosterSettings();
            set => _settings = value;
        }

        /// <summary>A seed of its own for this game's visitors, so games on one map can differ; null uses the terrain's.</summary>
        public int? GameSeed { get; set; }

        /// <summary>The seed the roster is generated from: the game's own, else the terrain's, else the default.</summary>
        public int Seed => GameSeed ?? (terrain != null ? terrain.Seed : MountainSettings.DefaultSeed);

        /// <summary>The roster: the day's guests once a day has been opened (Step 8.3), else created on first access.</summary>
        public GuestRoster Roster
        {
            get
            {
                if (_roster == null || _rosterSeed != Seed) ResetRoster();
                return _roster;
            }
        }

        /// <summary>Starts over: a fresh roster from the seed with the initial guests.</summary>
        public void ResetRoster()
        {
            _rosterSeed = Seed;
            _roster = new GuestRoster(Seed, Settings);
            _roster.Generate(initialGuests);
        }

        /// <summary>
        /// Replaces the roster with the visitors of operating day <paramref name="day"/> (Step 8.3): their own guests each day, from
        /// the day's seed (<see cref="DeterministicRandom.DaySeed"/>). Yesterday's guests must have left.
        /// </summary>
        public GuestRoster StartDay(int day, VisitorDay visitors)
        {
            if (_roster != null && _roster.Present > 0) throw new System.InvalidOperationException(_roster.Present + " guests are still at the resort.");
            _rosterSeed = Seed;
            _roster = new GuestRoster(DeterministicRandom.DaySeed(Seed, day), Settings);
            _roster.Generate(visitors);
            return _roster;
        }

        /// <summary>The people of a saved day in place of these (Step 12.5); <paramref name="requests"/> gets what they asked for.</summary>
        public GuestRoster Restore(GuestsState state, TrailNetwork trails, List<GuestRequest> requests)
        {
            _rosterSeed = Seed;
            _roster = new GuestRoster(state.Seed, Settings);
            _roster.Restore(state, trails, requests);
            return _roster;
        }
    }
}
