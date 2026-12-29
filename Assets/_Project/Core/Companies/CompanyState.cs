using System;
using ChairliftCo.Core.Buildings;
using ChairliftCo.Core.Economy;
using ChairliftCo.Core.Guests;
using ChairliftCo.Core.Lifts;
using ChairliftCo.Core.Simulation;
using ChairliftCo.Core.Snow;
using ChairliftCo.Core.Spatial;
using ChairliftCo.Core.Trails;

namespace ChairliftCo.Core.Companies
{
    /// <summary>
    /// A whole saved game (Step 12.1): one company with its money, its part of the world, its calendar and its resorts. Only plain figures and
    /// ids, so it reads the same on every computer. What is here is what somebody decided or what chance has brought; whatever follows from it
    /// (the ground, the forest, statistics, models) is worked out again.
    /// </summary>
    [Serializable]
    public sealed class CompanyState
    {
        public string Id, Name;
        public GameDifficulty Difficulty;
        public SandboxOptions Sandbox;

        /// <summary>The year of the first November; with it the ledger's day gives the date.</summary>
        public int FirstYear;

        /// <summary>All weather, guests and chance of this company come from here.</summary>
        public int Seed;

        public double PlayedSeconds;
        public FinanceState Finance;
        public WorldState World;

        /// <summary>The time of the day, the same at every resort. The day itself is the ledger's.</summary>
        public ClockState Clock;

        public ResortState[] Resorts;

        /// <summary>The resort the player is at, and where they look.</summary>
        public int ActiveResort;
        public ViewState View;

        /// <summary>The money, one for the whole company: every entry says which resort it belongs to. Loans are entries like all others.</summary>
        [Serializable]
        public sealed class FinanceState
        {
            public bool Unlimited;
            public LedgerState Ledger;
        }

        [Serializable]
        public sealed class WorldState
        {
            public string Id;
            public RegionState[] Regions;
        }

        /// <summary>A region the company knows. Which ground it has is fixed by the region and does not change.</summary>
        [Serializable]
        public struct RegionState
        {
            public string Id;
            public int X, Y;
            public bool Owned;
        }

        /// <summary>The camera: the point it looks at in the map's coordinates, and from where.</summary>
        [Serializable]
        public struct ViewState
        {
            public double East, North, HeightMeters, YawDegrees, PitchDegrees, DistanceMeters;
        }

        /// <summary>A company on its first day, before anything stands. It knows only the region it starts in.</summary>
        public static CompanyState Begin(NewCompany c, int seed)
        {
            var region = WorldRegion.Find(c.RegionId);
            return new CompanyState
            {
                Id = Guid.NewGuid().ToString("N"), Name = c.CompanyName.Trim(), Difficulty = c.Difficulty, Sandbox = c.Sandbox, FirstYear = c.Year, Seed = seed,
                World = new WorldState { Id = region.WorldId, Regions = new[] { new RegionState { Id = region.Id, X = region.X, Y = region.Y, Owned = true } } },
                Resorts = new[] { new ResortState { Id = 1, Name = c.ResortName.Trim(), RegionId = region.Id } },
                ActiveResort = 1,
            };
        }

        /// <summary>What was chosen for it, to begin it again.</summary>
        public NewCompany ToNewCompany() => new NewCompany
        {
            CompanyName = Name, ResortName = Resorts[0].Name, RegionId = Resorts[0].RegionId, Difficulty = Difficulty, Sandbox = Sandbox, Year = FirstYear, Seed = Seed,
        };

        /// <summary>Who the company is, without its money, its time and what stands at its resorts.</summary>
        public CompanyState Outline() => new CompanyState
        {
            Id = Id, Name = Name, Difficulty = Difficulty, Sandbox = Sandbox, FirstYear = FirstYear, Seed = Seed, World = World, ActiveResort = ActiveResort,
            Resorts = Array.ConvertAll(Resorts, r => new ResortState { Id = r.Id, Name = r.Name, RegionId = r.RegionId }),
        };
    }

    /// <summary>One resort of a company: its ground and what stands on it, its business, and the day as it is there.</summary>
    [Serializable]
    public sealed class ResortState
    {
        /// <summary>Its number in the ledger (<see cref="LedgerEntry.Resort"/>), 1 for the first.</summary>
        public int Id;

        public string Name, RegionId;
        public GroundState Ground;
        public ClearingState[] Clearings;
        public TrailsState Trails;
        public LiftsState Lifts;
        public BuildingsState Buildings;
        public BusinessState Business;

        /// <summary>Snow, guns and snowcats (M10).</summary>
        public MountainState Mountain;

        public TrafficState Traffic;
    }

    /// <summary>Which ground it is. It is generated again; the checksum tells whether it is still the same.</summary>
    [Serializable]
    public struct GroundState
    {
        public int Seed, GeneratorVersion;
        public ulong Checksum;
    }

    /// <summary>The business of a resort at one moment: where it is in its day and its winter, and all that <see cref="EconomyState"/> keeps.</summary>
    [Serializable]
    public sealed class BusinessState
    {
        /// <summary>Guests are here; otherwise it is planned, or night.</summary>
        public bool Open;

        /// <summary>The winter is over and the next has not been begun.</summary>
        public bool SeasonOver;

        /// <summary>The player watches the night go by.</summary>
        public bool Watching;

        /// <summary>The next day opens by itself.</summary>
        public bool OpensNext;

        public bool SandboxUsed;
        public int OpenedOn, GoalMetOnDay;
        public EconomyState.ForecastState Forecast;
        public EconomyState Economy;
    }
}
