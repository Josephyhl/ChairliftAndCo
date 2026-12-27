using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace ChairliftCo.Core.Guests
{
    /// <summary>
    /// The skill and budget distributions of a set of guests (Step 6.1): counts by profile and skill, passes,
    /// rentals, budget quantiles and $50 budget bands. The inspection panel shows its lines; tests compare it
    /// with the profiles.
    /// </summary>
    public sealed class GuestMix
    {
        /// <summary>Width of a budget band in dollars; the last band is open-ended.</summary>
        public const long BudgetBandDollars = 50;

        /// <summary>Number of budget bands: under $50, $50–99, $100–149, $150 and over.</summary>
        public const int BudgetBands = 4;

        public const int ProfileCount = (int)GuestProfileKind.Enthusiast + 1;
        public const int SkillCount = (int)GuestSkill.Expert + 1;

        readonly int[,] _skillByProfile = new int[ProfileCount, SkillCount];
        readonly int[] _bands = new int[BudgetBands];
        readonly long[] _budgets;

        GuestMix(IReadOnlyList<Guest> guests)
        {
            Count = guests.Count;
            _budgets = new long[guests.Count];
            double variety = 0.0, patience = 0.0;
            for (int i = 0; i < guests.Count; i++)
            {
                var g = guests[i];
                _skillByProfile[(int)g.Profile, (int)g.Skill]++;
                if (g.Admission == GuestAdmission.SeasonPass) SeasonPasses++;
                if (g.NeedsRental) Renting++;
                if (g.Equipment == GuestEquipment.Snowboard) Snowboarders++;
                _budgets[i] = g.Budget;
                TotalBudget += g.Budget;
                _bands[BandOf(g.Budget)]++;
                variety += g.Variety;
                patience += g.PatienceSeconds;
            }

            Array.Sort(_budgets);
            MeanVariety = Count > 0 ? variety / Count : 0.0;
            MeanPatienceSeconds = Count > 0 ? patience / Count : 0.0;
        }

        public static GuestMix Of(IReadOnlyList<Guest> guests) => new GuestMix(guests ?? throw new ArgumentNullException(nameof(guests)));

        public int Count { get; }
        public int SeasonPasses { get; }
        public int Renting { get; }
        public int Snowboarders { get; }
        public long TotalBudget { get; }
        public double MeanVariety { get; }
        public double MeanPatienceSeconds { get; }

        public int CountOf(GuestProfileKind profile)
        {
            int n = 0;
            for (int s = 0; s < SkillCount; s++) n += _skillByProfile[(int)profile, s];
            return n;
        }

        public int CountOf(GuestSkill skill)
        {
            int n = 0;
            for (int p = 0; p < ProfileCount; p++) n += _skillByProfile[p, (int)skill];
            return n;
        }

        public int CountOf(GuestProfileKind profile, GuestSkill skill) => _skillByProfile[(int)profile, (int)skill];

        /// <summary>Guests in budget band <paramref name="band"/> (0 = under $50 … 3 = $150 and over).</summary>
        public int InBand(int band) => _bands[band];

        public static int BandOf(long budget) => (int)Math.Min(BudgetBands - 1, Math.Max(0, budget / BudgetBandDollars));

        public long MinBudget => Count > 0 ? _budgets[0] : 0;
        public long MaxBudget => Count > 0 ? _budgets[Count - 1] : 0;

        /// <summary>The budget below which a share <paramref name="q"/> of guests fall (nearest rank; 0 with no guests).</summary>
        public long BudgetQuantile(double q)
        {
            if (Count == 0) return 0;
            int rank = (int)Math.Ceiling(Math.Clamp(q, 0.0, 1.0) * Count) - 1;
            return _budgets[Math.Clamp(rank, 0, Count - 1)];
        }

        /// <summary>"Profiles  20 first-timers · 35 day visitors · 30 passholders · 15 enthusiasts".</summary>
        public string ProfileLine()
        {
            var sb = new StringBuilder("Profiles  ");
            for (int p = 0; p < ProfileCount; p++)
            {
                if (p > 0) sb.Append(" · ");
                sb.Append(CountOf((GuestProfileKind)p).ToString(CultureInfo.InvariantCulture)).Append(' ').Append(GuestProfile.PluralName((GuestProfileKind)p));
            }

            return sb.ToString();
        }

        /// <summary>"Budget    median $95 · middle half $45–$130 · $10–$180 · 31 passes · 40 renting".</summary>
        public string BudgetLine() => string.Format(CultureInfo.InvariantCulture,
            "Budget    median ${0} · middle half ${1}–${2} · ${3}–${4} · {5} pass{6} · {7} renting",
            BudgetQuantile(0.5), BudgetQuantile(0.25), BudgetQuantile(0.75), MinBudget, MaxBudget,
            SeasonPasses, SeasonPasses == 1 ? "" : "es", Renting);

        /// <summary>"Budgets   31 under $50 · 20 $50–99 · 36 $100–149 · 13 $150+".</summary>
        public string BudgetBandsLine() => string.Format(CultureInfo.InvariantCulture,
            "Budgets   {0} under $50 · {1} $50–99 · {2} $100–149 · {3} $150+", _bands[0], _bands[1], _bands[2], _bands[3]);

        /// <summary>A table of skill by profile with budgets, for logs and test output.</summary>
        public string Table()
        {
            var sb = new StringBuilder();
            sb.AppendLine("profile        guests  beginner  intermediate  advanced  expert");
            for (int p = 0; p < ProfileCount; p++)
            {
                var kind = (GuestProfileKind)p;
                sb.AppendFormat(CultureInfo.InvariantCulture, "{0,-14} {1,6}", GuestProfile.PluralName(kind), CountOf(kind));
                for (int s = 0; s < SkillCount; s++) sb.AppendFormat(CultureInfo.InvariantCulture, s == 1 ? " {0,13}" : " {0,9}", CountOf(kind, (GuestSkill)s));
                sb.AppendLine();
            }

            sb.AppendFormat(CultureInfo.InvariantCulture, "{0,-14} {1,6}", "all", Count);
            for (int s = 0; s < SkillCount; s++) sb.AppendFormat(CultureInfo.InvariantCulture, s == 1 ? " {0,13}" : " {0,9}", CountOf((GuestSkill)s));
            sb.AppendLine();
            sb.AppendLine(BudgetLine());
            sb.AppendLine(BudgetBandsLine());
            sb.AppendFormat(CultureInfo.InvariantCulture, "Patience  mean {0:0} s · variety mean {1:0.00} · {2} on snowboards", MeanPatienceSeconds, MeanVariety, Snowboarders);
            return sb.ToString();
        }
    }
}
