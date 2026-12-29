using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using ChairliftCo.Core.Trails;

namespace ChairliftCo.Core.Economy
{
    /// <summary>What makes guests want to come (Step 9.6).</summary>
    public enum AppealFactor
    {
        Terrain,
        RunLength,
        Vertical,
        Variety,
        LiftCapacity,
        LiftNetwork,
        Tickets,
        Food,
        Rental,
        Parking,
    }

    /// <summary>
    /// How a resort's measures become its appeal (Step 9.6, D101). Gameplay defaults. The mountain earns points: each measure has a weight, reached at what
    /// the inherited resort has, and brings less the more of it there is. The buildings add to that only as far as they can serve
    /// the crowd the mountain draws, so more of them than needed bring nothing.
    /// </summary>
    public sealed class AppealSettings
    {
        /// <summary>The inherited resort's own measures: it stands for the region's starting demand.</summary>
        public ResortMeasures Reference { get; set; } = new ResortMeasures
        {
            Lifts = 1, Runs = 3, Hectares = 5.68, Kilometers = 2.43, VerticalMeters = 122.0, LevelHectares = new[] { 2.87, 2.81, 0.0, 0.0 }, RidersPerHour = 1_200.0, Network = 1.0,
            TicketServers = 1, Seats = 96, RentalSets = 60, ParkingSpaces = 200,
        };

        /// <summary>Points of the inherited resort's mountain, by <see cref="AppealFactor"/> from terrain to the lift network; together 100.</summary>
        public double[] Weights { get; set; } = { 28.0, 16.0, 8.0, 12.0, 20.0, 16.0 };

        /// <summary>How much of a measure brings half of what it ever could, in its own unit.</summary>
        public double[] Halves { get; set; } = { 250.0, 130.0, 1_500.0, 12.0, 60_000.0, 50.0 };

        /// <summary>Riders per hour a hectare of runs can take: lifts that carry more add nothing.</summary>
        public double RidersPerHectare { get; set; } = 400.0;

        /// <summary>What each kind of service adds to the mountain's points when it serves everybody who would come.</summary>
        public double ServiceShare { get; set; } = 0.07;

        /// <summary>Guests a day one ticket window or machine serves.</summary>
        public double GuestsPerTicketServer { get; set; } = 300.0;

        /// <summary>Seats, rental sets and parking spaces wanted for each guest of an ordinary day.</summary>
        public double SeatsPerGuest { get; set; } = 0.25;

        public double SetsPerGuest { get; set; } = 0.35;
        public double SpacesPerGuest { get; set; } = 0.5;

        /// <summary>How far each day brings the demand toward what the resort would have if everybody knew it (0–1).</summary>
        public double AwarenessShare { get; set; } = 0.20;

        public void Validate()
        {
            if (Reference == null || !Reference.Skiable) throw new ArgumentException("The inherited resort needs measures with something to ski.");
            if (Weights == null || Halves == null || Weights.Length != ResortAppeal.MountainFactors || Halves.Length != ResortAppeal.MountainFactors) throw new ArgumentException("Every measure of the mountain needs a weight and a half.");
            foreach (double v in Weights) if (!(v >= 0.0) || double.IsInfinity(v)) throw new ArgumentException("Weights must be finite and not negative.");
            foreach (double v in Halves.Concat(new[] { RidersPerHectare, GuestsPerTicketServer, SeatsPerGuest, SetsPerGuest, SpacesPerGuest }))
                if (!(v > 0.0) || double.IsInfinity(v)) throw new ArgumentException("Halves and needs must be finite and above 0.");
            if (!(ServiceShare >= 0.0) || double.IsInfinity(ServiceShare)) throw new ArgumentException("The service share must be finite and not negative.");
            if (!(AwarenessShare > 0.0 && AwarenessShare <= 1.0)) throw new ArgumentException("The awareness share is in (0, 1].");
        }
    }

    /// <summary>One reason to come: how much of it there is, and what it is worth.</summary>
    public readonly struct AppealPart
    {
        public AppealPart(AppealFactor factor, double amount, double points, double guests)
        {
            Factor = factor;
            Amount = amount;
            Points = points;
            Guests = guests;
        }

        public AppealFactor Factor { get; }

        /// <summary>In the factor's own unit; for a service, the share of the guests it can serve (0–1).</summary>
        public double Amount { get; }

        public double Points { get; }

        /// <summary>Its part of the target demand, by its share of the points.</summary>
        public double Guests { get; }
    }

    /// <summary>
    /// How attractive a resort is and the demand that belongs to it once everybody knows it (Step 9.6). Reputation is not in here: it acts on the
    /// demand of every day (Step 8.3) and counts once. A pure calculation.
    /// </summary>
    public sealed class ResortAppeal
    {
        public const int MountainFactors = 6;
        public static readonly int Factors = Enum.GetValues(typeof(AppealFactor)).Length;

        readonly AppealPart[] _parts;

        ResortAppeal(ResortMeasures measures, double strength, double target, AppealPart[] parts)
        {
            Measures = measures;
            Strength = strength;
            Target = target;
            _parts = parts;
        }

        public ResortMeasures Measures { get; }

        /// <summary>Against the inherited resort: 1 is as attractive, 2 twice.</summary>
        public double Strength { get; }

        /// <summary>Guests on an ordinary day once everybody in the region knows what there is.</summary>
        public double Target { get; }

        /// <summary>By <see cref="AppealFactor"/>.</summary>
        public IReadOnlyList<AppealPart> Parts => _parts;

        public AppealPart this[AppealFactor factor] => _parts[(int)factor];

        public static ResortAppeal Of(ResortMeasures m, AppealSettings s, RegionalMarket market)
        {
            var points = Points(m, s, market, out var amounts);
            double sum = points.Sum(), strength = sum / Points(s.Reference, s, market, out _).Sum(), target = market.DemandAt(strength);
            var parts = new AppealPart[Factors];
            for (int i = 0; i < Factors; i++) parts[i] = new AppealPart((AppealFactor)i, amounts[i], points[i], sum > 0.0 ? target * points[i] / sum : 0.0);
            return new ResortAppeal(m, strength, target, parts);
        }

        static double[] Points(ResortMeasures m, AppealSettings s, RegionalMarket market, out double[] amounts)
        {
            var points = new double[Factors];
            amounts = new double[Factors];
            if (!m.Skiable) return points;
            double mountain = 0.0;
            for (int i = 0; i < MountainFactors; i++)
            {
                amounts[i] = Amount(m, (AppealFactor)i, s);
                points[i] = s.Weights[i] * Saturated(amounts[i], s.Halves[i]) / Saturated(Amount(s.Reference, (AppealFactor)i, s), s.Halves[i]);
                mountain += points[i];
            }

            // What the mountain alone would draw is what the buildings are for.
            double crowd = market.DemandAt(mountain / s.Weights.Sum());
            for (int i = MountainFactors; i < Factors; i++)
            {
                amounts[i] = Math.Min(1.0, Capacity(m, (AppealFactor)i) / Need((AppealFactor)i, crowd, s));
                points[i] = mountain * s.ServiceShare * amounts[i];
            }

            return points;
        }

        static double Saturated(double x, double half) => x / (x + half);

        static double Amount(ResortMeasures m, AppealFactor factor, AppealSettings s) => factor switch
        {
            AppealFactor.Terrain => m.Hectares,
            AppealFactor.RunLength => m.Kilometers,
            AppealFactor.Vertical => m.VerticalMeters,
            AppealFactor.Variety => m.Levels,
            AppealFactor.LiftCapacity => Math.Min(m.RidersPerHour, m.Hectares * s.RidersPerHectare),
            AppealFactor.LiftNetwork => m.Network,
            _ => 0.0,
        };

        /// <summary>What a service has: servers, seats, sets or spaces.</summary>
        public static double Capacity(ResortMeasures m, AppealFactor factor) => factor switch
        {
            AppealFactor.Tickets => m.TicketServers,
            AppealFactor.Food => m.Seats,
            AppealFactor.Rental => m.RentalSets,
            AppealFactor.Parking => m.ParkingSpaces,
            _ => 0.0,
        };

        /// <summary>What a service needs to have for <paramref name="guests"/> on an ordinary day.</summary>
        public static double Need(AppealFactor factor, double guests, AppealSettings s) => factor switch
        {
            AppealFactor.Tickets => guests / s.GuestsPerTicketServer,
            AppealFactor.Food => guests * s.SeatsPerGuest,
            AppealFactor.Rental => guests * s.SetsPerGuest,
            AppealFactor.Parking => guests * s.SpacesPerGuest,
            _ => throw new ArgumentOutOfRangeException(nameof(factor), factor, "Only services have a need."),
        };

        /// <summary>What changed the target since <paramref name="before"/>, by factor in guests, largest first; the sum is the whole change.</summary>
        public List<(AppealFactor Factor, double Guests)> ChangesSince(ResortAppeal before)
        {
            var changes = new List<(AppealFactor Factor, double Guests)>();
            for (int i = 0; i < Factors; i++)
            {
                double by = _parts[i].Guests - before._parts[i].Guests;
                if (Math.Abs(by) >= 0.5) changes.Add(((AppealFactor)i, by));
            }

            changes.Sort((a, b) => Math.Abs(b.Guests) != Math.Abs(a.Guests) ? Math.Abs(b.Guests).CompareTo(Math.Abs(a.Guests)) : a.Factor.CompareTo(b.Factor));
            return changes;
        }

        public string Describe() => string.Format(CultureInfo.InvariantCulture, "strength {0:0.00}, target {1:0} a day: {2}", Strength, Target,
            string.Join(", ", _parts.Select(p => string.Format(CultureInfo.InvariantCulture, "{0} {1:0.##} ({2:0.0})", p.Factor, p.Amount, p.Points))));
    }

    /// <summary>What the player could do next to draw more guests (Step 9.6).</summary>
    public enum AppealStep
    {
        /// <summary>One more run of <see cref="AppealAdvice.RunMeters"/>, 25 m wide.</summary>
        Run,

        /// <summary>The first real run of a difficulty there is none of.</summary>
        NewDifficulty,

        /// <summary>One more lift, with a run of its own.</summary>
        Lift,

        /// <summary>A faster or larger lift where the runs could take more riders than the lifts carry.</summary>
        StrongerLift,
        Tickets,
        Food,
        Rental,
        Parking,
    }

    /// <summary>One piece of advice: what to do, how much of it, and the guests a day it would bring once known.</summary>
    public readonly struct AppealAdvice
    {
        public const double RunMeters = 700.0;
        const double RunHectares = 1.75, LiftRiders = 1_800.0, StrongerRiders = 1_200.0;

        AppealAdvice(AppealStep step, double guests, double amount, DifficultyLevel level = default)
        {
            Step = step;
            Guests = guests;
            Amount = amount;
            Level = level;
        }

        public AppealStep Step { get; }

        /// <summary>Guests a day more on an ordinary day.</summary>
        public double Guests { get; }

        /// <summary>For a service: how many more servers, seats, sets or spaces would do.</summary>
        public double Amount { get; }

        /// <summary>For <see cref="AppealStep.NewDifficulty"/>.</summary>
        public DifficultyLevel Level { get; }

        /// <summary>Everything that would help, the most first. Each is tried on the resort as it is.</summary>
        public static List<AppealAdvice> For(ResortAppeal now, AppealSettings s, RegionalMarket market)
        {
            var advice = new List<AppealAdvice>();
            if (!now.Measures.Skiable) return advice;
            void Try(AppealStep step, Action<ResortMeasures> change, double amount = 1.0, DifficultyLevel level = default)
            {
                var then = now.Measures.Copy();
                change(then);
                double guests = ResortAppeal.Of(then, s, market).Target - now.Target;
                if (guests >= 1.0) advice.Add(new AppealAdvice(step, guests, amount, level));
            }

            void AddRun(ResortMeasures m, int level)
            {
                m.Runs++;
                m.Hectares += RunHectares;
                m.Kilometers += RunMeters / 1000.0;
                m.LevelHectares[level] += RunHectares;
            }

            int common = Array.IndexOf(now.Measures.LevelHectares, now.Measures.LevelHectares.Max());
            Try(AppealStep.Run, m => AddRun(m, common));
            for (int level = 0; level < 4; level++)
                if (now.Measures.LevelHectares[level] < ResortMeasures.FullHectares / 2.0)
                {
                    int missing = level;
                    Try(AppealStep.NewDifficulty, m => AddRun(m, missing), 1.0, (DifficultyLevel)level);
                    break; // the next easiest one
                }

            Try(AppealStep.Lift, m =>
            {
                AddRun(m, common);
                m.Lifts++;
                m.Network += 1.0;
                m.RidersPerHour += LiftRiders;
            });
            Try(AppealStep.StrongerLift, m => m.RidersPerHour += StrongerRiders);
            foreach (var (step, factor) in new[] { (AppealStep.Tickets, AppealFactor.Tickets), (AppealStep.Food, AppealFactor.Food), (AppealStep.Rental, AppealFactor.Rental), (AppealStep.Parking, AppealFactor.Parking) })
            {
                if (!(now[factor].Amount < 1.0)) continue;
                double has = ResortAppeal.Capacity(now.Measures, factor);
                int more = (int)Math.Ceiling((now[factor].Amount > 0.0 ? has / now[factor].Amount : ResortAppeal.Need(factor, now.Target, s)) - has - 1e-6);
                Try(step, m =>
                {
                    if (factor == AppealFactor.Tickets) m.TicketServers += more;
                    else if (factor == AppealFactor.Food) m.Seats += more;
                    else if (factor == AppealFactor.Rental) m.RentalSets += more;
                    else m.ParkingSpaces += more;
                }, more);
            }

            advice.Sort((a, b) => b.Guests != a.Guests ? b.Guests.CompareTo(a.Guests) : a.Step.CompareTo(b.Step));
            return advice;
        }
    }

    /// <summary>
    /// How well the region knows the resort (Step 9.6): the demand of an ordinary day follows what the resort has to offer a part of the
    /// way each day, up after building and down after tearing down. Prices, weather, the date and closed lifts act at once and are not in here.
    /// </summary>
    public sealed partial class Awareness
    {
        readonly double _share;

        public Awareness(double startingDemand, double share)
        {
            Demand = startingDemand;
            _share = share;
        }

        /// <summary>Guests who want to come on an ordinary day with everything open.</summary>
        public double Demand { get; private set; }

        /// <summary>The change made by the last day.</summary>
        public double LastChange { get; private set; }

        /// <summary>How well the resort is known: today's demand against what it should have. Above 1 people still come for what is gone.</summary>
        public double Of(double target) => target > 0.0 ? Demand / target : 1.0;

        /// <summary>What tomorrow brings if nothing is built until then.</summary>
        public double Next(double target) => Demand + _share * (target - Demand);

        /// <summary>Ends a day.</summary>
        public double EndDay(double target)
        {
            double before = Demand;
            Demand = Next(target);
            LastChange = Demand - before;
            return Demand;
        }
    }
}
