using ChairliftCo.Core.Guests;
using ChairliftCo.Core.Terrain;
using ChairliftCo.Runtime.Terrain;
using UnityEngine;

namespace ChairliftCo.Runtime.Simulation
{
    /// <summary>
    /// The game's guest roster (Step 5.1): generated on first use from the linked terrain's seed (else the
    /// default seed) with <see cref="InitialGuests"/> guests, all expected. Moving guests come in 5.3–5.9;
    /// arrivals replace the fixed initial count in M6–M7. Not saved yet (saving is M10).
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

        /// <summary>The seed the roster is generated from: the terrain's, else the default.</summary>
        public int Seed => terrain != null ? terrain.Seed : MountainSettings.DefaultSeed;

        /// <summary>The roster, created on first access.</summary>
        public GuestRoster Roster
        {
            get
            {
                if (_roster == null || _roster.Seed != Seed) ResetRoster();
                return _roster;
            }
        }

        /// <summary>Starts over: a fresh roster from the seed with the initial guests.</summary>
        public void ResetRoster()
        {
            _roster = new GuestRoster(Seed, Settings);
            _roster.Generate(initialGuests);
        }
    }
}
