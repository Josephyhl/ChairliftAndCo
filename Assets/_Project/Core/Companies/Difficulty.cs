using System;
using System.Collections.Generic;
using static ChairliftCo.Core.Languages.Speech;

namespace ChairliftCo.Core.Companies
{
    /// <summary>How hard a company's business is (M12.9). Chosen once, for a new company.</summary>
    public enum GameDifficulty
    {
        Easy,
        Normal,
        Hard,
        Sandbox,
    }

    /// <summary>What happens to a company that cannot pay its bills.</summary>
    public enum BankruptcyRule
    {
        /// <summary>More days to find the money.</summary>
        Lenient,

        /// <summary>The rule of Step 8.10: a day of grace, then settle before the next day opens.</summary>
        Standard,

        /// <summary>No day of grace.</summary>
        Strict,

        /// <summary>Never.</summary>
        None,
    }

    /// <summary>
    /// What a difficulty changes. All of it is here and nowhere else, and all figures are provisional. Weather and snow are the same at every
    /// level; <see cref="GameDifficulty.Normal"/> is the economy as it was balanced from M8 to M10, changed in nothing.
    /// </summary>
    public sealed class DifficultyPreset
    {
        DifficultyPreset(GameDifficulty difficulty, string about)
        {
            Difficulty = difficulty;
            About = about;
        }

        public GameDifficulty Difficulty { get; }
        public string Name => Difficulty.ToString();

        /// <summary>One sentence for the player.</summary>
        public string About { get; }

        /// <summary>Cash of a new company, whole dollars; says nothing when <see cref="UnlimitedCash"/>.</summary>
        public long StartingCashDollars { get; private set; } = 50_000;

        public bool UnlimitedCash { get; private set; }

        /// <summary>Price of lifts, trails, buildings, upgrades and snow equipment against Normal: 1 the same, 0 free.</summary>
        public double ConstructionCost { get; private set; } = 1.0;

        /// <summary>Wages, energy, upkeep, food and everything else a day costs, against Normal.</summary>
        public double OperatingCost { get; private set; } = 1.0;

        /// <summary>Guests who would come to the same resort, against Normal.</summary>
        public double Demand { get; private set; } = 1.0;

        /// <summary>Interest on a loan and on cash below zero, a share a day.</summary>
        public double LoanInterest { get; private set; } = 0.003;

        public double OverdraftInterest { get; private set; } = 0.01;
        public BankruptcyRule Bankruptcy { get; private set; } = BankruptcyRule.Standard;

        /// <summary>Days that may close below zero before the company must settle.</summary>
        public int GraceDays { get; private set; } = 1;

        /// <summary>The player sets operating cost and demand (<see cref="SandboxOptions"/>).</summary>
        public bool Adjustable => Difficulty == GameDifficulty.Sandbox;

        /// <summary>In the order they are offered.</summary>
        public static IReadOnlyList<DifficultyPreset> All { get; } = new[]
        {
            new DifficultyPreset(GameDifficulty.Easy, "More money, more guests and lower bills. The bank is patient.")
            {
                StartingCashDollars = 150_000, ConstructionCost = 0.8, OperatingCost = 0.8, Demand = 1.2,
                LoanInterest = 0.002, OverdraftInterest = 0.007, Bankruptcy = BankruptcyRule.Lenient, GraceDays = 3,
            },
            new DifficultyPreset(GameDifficulty.Normal, "The resort business as it is meant to be."),
            new DifficultyPreset(GameDifficulty.Hard, "Little money, dear building and fewer guests. Bills are due at once.")
            {
                StartingCashDollars = 30_000, ConstructionCost = 1.2, OperatingCost = 1.15, Demand = 0.9,
                LoanInterest = 0.004, OverdraftInterest = 0.013, Bankruptcy = BankruptcyRule.Strict, GraceDays = 0,
            },
            new DifficultyPreset(GameDifficulty.Sandbox, "Build whatever you like for nothing, and set the rest yourself.")
            {
                UnlimitedCash = true, ConstructionCost = 0.0, Bankruptcy = BankruptcyRule.None,
            },
        };

        public static DifficultyPreset Of(GameDifficulty difficulty)
        {
            foreach (var preset in All)
                if (preset.Difficulty == difficulty)
                    return preset;
            throw new ArgumentOutOfRangeException(nameof(difficulty), difficulty, "Unknown difficulty.");
        }
    }

    /// <summary>What the player sets in the sandbox; it changes nothing at the other levels.</summary>
    [Serializable]
    public struct SandboxOptions : IEquatable<SandboxOptions>
    {
        public const double LeastCost = 0.0, MostCost = 2.0, LeastDemand = 0.5, MostDemand = 3.0;

        /// <summary>Operating cost and demand against Normal.</summary>
        public double OperatingCost, Demand;

        /// <summary>Heavy snow or rain closes the resort for the day, as at the other levels.</summary>
        public bool StormsClose;

        public static SandboxOptions Default => new SandboxOptions { OperatingCost = 1.0, Demand = 1.0, StormsClose = true };

        /// <summary>Why these cannot be used, or null.</summary>
        public string Problem() =>
            !(OperatingCost >= LeastCost && OperatingCost <= MostCost) ? T("The operating cost is between 0 and 200 %.")
            : !(Demand >= LeastDemand && Demand <= MostDemand) ? T("The demand is between 50 and 300 %.")
            : null;

        public bool Equals(SandboxOptions other) => OperatingCost.Equals(other.OperatingCost) && Demand.Equals(other.Demand) && StormsClose == other.StormsClose;
        public override bool Equals(object obj) => obj is SandboxOptions o && Equals(o);
        public override int GetHashCode() => (OperatingCost.GetHashCode() * 397 ^ Demand.GetHashCode()) * 2 + (StormsClose ? 1 : 0);
    }
}
