using System;
using System.Collections.Generic;

namespace ChairliftCo.Core.Guests
{
    /// <summary>The kind of visitor a guest is (Step 6.1); each kind has its own attribute distributions.</summary>
    public enum GuestProfileKind
    {
        FirstTimer,
        DayVisitor,
        Passholder,
        Enthusiast,
    }

    /// <summary>How a guest got on the hill: a ticket bought for the day, or a season pass paid for earlier.</summary>
    public enum GuestAdmission
    {
        DayTicket,
        SeasonPass,
    }

    /// <summary>
    /// One kind of visitor and the distributions its guests are drawn from (Step 6.1, D61). Shares are
    /// probabilities; budgets are whole dollars for the day, drawn from a triangular distribution between the
    /// bounds (most guests near the middle) and rounded to <see cref="GuestProfile.BudgetStepDollars"/>;
    /// patience (seconds) and variety (0–1) are drawn evenly between theirs. A starting set, not tuned figures.
    /// </summary>
    public sealed class GuestProfile
    {
        /// <summary>Budgets are rounded to this many dollars.</summary>
        public const int BudgetStepDollars = 5;

        public GuestProfile(GuestProfileKind kind, double weight)
        {
            Kind = kind;
            Weight = weight;
        }

        public GuestProfileKind Kind { get; }

        /// <summary>Relative share of arriving guests of this kind.</summary>
        public double Weight { get; set; }

        /// <summary>Relative weights of beginner, intermediate, advanced and expert guests of this kind.</summary>
        public double[] SkillWeights { get; set; } = { 0.25, 0.25, 0.25, 0.25 };

        /// <summary>Share on snowboards (the rest ski).</summary>
        public double SnowboardShare { get; set; } = 0.30;

        /// <summary>Share holding a season pass (the rest buy a day ticket).</summary>
        public double SeasonPassShare { get; set; }

        /// <summary>Share bringing their own equipment (the rest need to rent, Step 7.6).</summary>
        public double OwnGearShare { get; set; } = 0.5;

        /// <summary>
        /// Spending money for the day, whole dollars: ticket, rental, food and shop for day guests; food, shop
        /// and rental for passholders, whose pass is already paid.
        /// </summary>
        public long MinBudget { get; set; }

        public long MaxBudget { get; set; }

        /// <summary>Longest queue wait, seconds, a guest accepts before looking for another lift (Step 6.5).</summary>
        public double MinPatienceSeconds { get; set; } = 300.0;

        public double MaxPatienceSeconds { get; set; } = 600.0;

        /// <summary>How much a guest values runs they have not done yet today: 0 repeats favourites, 1 seeks new ones (Step 6.4).</summary>
        public double MinVariety { get; set; }

        public double MaxVariety { get; set; } = 1.0;

        /// <summary>"first-timers", "day visitors", "passholders", "enthusiasts".</summary>
        public static string PluralName(GuestProfileKind kind) => kind switch
        {
            GuestProfileKind.FirstTimer => "first-timers",
            GuestProfileKind.DayVisitor => "day visitors",
            GuestProfileKind.Passholder => "passholders",
            GuestProfileKind.Enthusiast => "enthusiasts",
            _ => kind.ToString(),
        };

        /// <summary>
        /// The default mix for a small resort (D61): many learners renting everything, day visitors, local
        /// passholders who bring their own gear and spend little on the hill, and a few strong enthusiasts who
        /// want variety. Overall about 24 % beginner, 36 % intermediate, 28 % advanced, 12 % expert.
        /// </summary>
        public static GuestProfile[] Defaults() => new[]
        {
            new GuestProfile(GuestProfileKind.FirstTimer, 0.20)
            {
                SkillWeights = new[] { 0.85, 0.15, 0.0, 0.0 },
                SnowboardShare = 0.35, SeasonPassShare = 0.0, OwnGearShare = 0.05,
                MinBudget = 90, MaxBudget = 180,
                MinPatienceSeconds = 360, MaxPatienceSeconds = 900,
                MinVariety = 0.0, MaxVariety = 0.2,
            },
            new GuestProfile(GuestProfileKind.DayVisitor, 0.35)
            {
                SkillWeights = new[] { 0.15, 0.55, 0.25, 0.05 },
                SnowboardShare = 0.30, SeasonPassShare = 0.05, OwnGearShare = 0.55,
                MinBudget = 70, MaxBudget = 160,
                MinPatienceSeconds = 300, MaxPatienceSeconds = 720,
                MinVariety = 0.2, MaxVariety = 0.5,
            },
            new GuestProfile(GuestProfileKind.Passholder, 0.30)
            {
                SkillWeights = new[] { 0.05, 0.40, 0.40, 0.15 },
                SnowboardShare = 0.30, SeasonPassShare = 0.95, OwnGearShare = 0.95,
                MinBudget = 10, MaxBudget = 50,
                MinPatienceSeconds = 180, MaxPatienceSeconds = 480,
                MinVariety = 0.3, MaxVariety = 0.7,
            },
            new GuestProfile(GuestProfileKind.Enthusiast, 0.15)
            {
                SkillWeights = new[] { 0.0, 0.10, 0.50, 0.40 },
                SnowboardShare = 0.25, SeasonPassShare = 0.50, OwnGearShare = 0.95,
                MinBudget = 60, MaxBudget = 140,
                MinPatienceSeconds = 240, MaxPatienceSeconds = 600,
                MinVariety = 0.6, MaxVariety = 1.0,
            },
        };

        /// <summary>Throws <see cref="ArgumentException"/> naming the first invalid value.</summary>
        public void Validate()
        {
            string name = PluralName(Kind);
            if (!(Weight >= 0.0) || double.IsInfinity(Weight)) throw new ArgumentException("The weight of " + name + " must not be negative.");
            if (SkillWeights == null || SkillWeights.Length != 4) throw new ArgumentException("Four skill weights are needed for " + name + ".");
            double total = 0.0;
            foreach (double w in SkillWeights)
            {
                if (!(w >= 0.0) || double.IsInfinity(w)) throw new ArgumentException("Skill weights of " + name + " must not be negative.");
                total += w;
            }

            if (total <= 0.0) throw new ArgumentException("At least one skill weight of " + name + " must be positive.");
            CheckShare(SnowboardShare, "snowboard share", name);
            CheckShare(SeasonPassShare, "season pass share", name);
            CheckShare(OwnGearShare, "own gear share", name);
            if (MinBudget < 0 || MaxBudget < MinBudget) throw new ArgumentException("The budget of " + name + " needs 0 ≤ min ≤ max.");
            if (!(MinPatienceSeconds >= 0.0) || !(MaxPatienceSeconds >= MinPatienceSeconds) || double.IsInfinity(MaxPatienceSeconds))
                throw new ArgumentException("The patience of " + name + " needs 0 ≤ min ≤ max.");
            if (!(MinVariety >= 0.0) || !(MaxVariety >= MinVariety) || MaxVariety > 1.0) throw new ArgumentException("The variety of " + name + " needs 0 ≤ min ≤ max ≤ 1.");
        }

        /// <summary>Checks a whole set: at least one profile, no kind twice, a positive total weight.</summary>
        public static void ValidateSet(IReadOnlyList<GuestProfile> profiles)
        {
            if (profiles == null || profiles.Count == 0) throw new ArgumentException("At least one guest profile is needed.");
            var seen = new HashSet<GuestProfileKind>();
            double total = 0.0;
            foreach (var p in profiles)
            {
                if (p == null) throw new ArgumentException("A guest profile is missing.");
                p.Validate();
                if (!seen.Add(p.Kind)) throw new ArgumentException("Two profiles for " + PluralName(p.Kind) + ".");
                total += p.Weight;
            }

            if (total <= 0.0) throw new ArgumentException("At least one profile weight must be positive.");
        }

        static void CheckShare(double share, string what, string name)
        {
            if (!(share >= 0.0 && share <= 1.0)) throw new ArgumentException("The " + what + " of " + name + " is between 0 and 1.");
        }
    }
}
