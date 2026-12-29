using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using ChairliftCo.Core.Buildings;
using ChairliftCo.Core.Companies;
using ChairliftCo.Core.Demo;
using ChairliftCo.Core.Economy;
using ChairliftCo.Core.Guests;
using ChairliftCo.Core.Lifts;
using ChairliftCo.Core.Spatial;
using ChairliftCo.Core.Trails;
using ChairliftCo.Core.Weather;
using ChairliftCo.Runtime.Construction;
using ChairliftCo.Runtime.Demo;
using ChairliftCo.Runtime.Simulation;
using NUnit.Framework;

namespace ChairliftCo.Tests.EditMode
{
    /// <summary>
    /// The starting resort run for whole days with one thing changed (M8 gate): the same seed gives the same visitors, so what
    /// differs between two runs comes from the change. Everything is built and bought through the player's tools with the
    /// player's money.
    /// </summary>
    sealed class EconomyLab : IDisposable
    {
        public DemoResortFixture Resort { get; }
        public ResortBusiness Business { get; }
        public Funds Funds => Resort.Funds;

        /// <param name="visitors">Demand against an ordinary day, the same every day whatever the date and the weather.</param>
        /// <param name="winter">The game as it is played: real dates, weather and snow, from November 1 on (M10); then <paramref name="visitors"/> does not count.</param>
        public EconomyLab(int seed, double visitors = 1.0, long cash = Funds.DefaultStartingCash, EconomySettings economy = null, bool winter = false)
        {
            Resort = new DemoResortFixture(guests: 0, timed: true, restaurants: true, layout: ResortLayout.Starter, funds: new Funds(cash, false, economy));
            Resort.Guests.GameSeed = seed;
            Business = Resort.NewBusiness(ordinary: !winter, snow: winter, preseason: winter);
            if (!winter) Business.FixedModifiers = new DemandModifiers(visitors, 1.0);
        }

        /// <summary>A saved resort in a scene of its own (M12): the bare mountain first, then everything as it was.</summary>
        public EconomyLab(int seed, LedgerState ledger, ResortState saved, EconomySettings economy = null, Func<int, DayWeather> weather = null)
        {
            Resort = new DemoResortFixture(guests: 0, timed: true, restaurants: true, layout: null, funds: new Funds(0, false, economy));
            Resort.Guests.GameSeed = seed;
            Business = Resort.NewBusiness(ordinary: false, snow: true, preseason: true);
            if (weather != null) Business.FixedWeather = weather;
            Funds.Ledger.Restore(ledger);
            Business.Restore(saved);
        }

        /// <summary>A second area beside the lodge: a short double chair and a wide beginners' run.</summary>
        public static readonly ResortPlan Meadow = new ResortPlan("Meadow", new[] { DemoResortPlan.FindLift("Meadow Double") }, new[] { DemoResortPlan.FindTrail("Meadow") });

        /// <summary>What <see cref="WestRidge"/> costs with everything in it, rounded up.</summary>
        public const long WestRidgeDollars = 132_000;

        /// <summary>
        /// A second area across the hill: a quad with a run of its own, a way there from First Tracks and a traverse back to Birch Run,
        /// so guests go round between the two lifts.
        /// </summary>
        public static readonly ResortPlan WestRidge = new ResortPlan("West Ridge", new[] { DemoResortPlan.FindLift("West Ridge Quad") }, new[]
        {
            new DemoTrail("Westside", DifficultyLevel.Green, 20, DemoEnd.Trail("First Tracks"), DemoEnd.Lift("West Ridge Quad"), new[]
            {
                new MapPoint(752, 780), new MapPoint(735, 740), new MapPoint(725, 700), new MapPoint(715, 660), new MapPoint(715, 620),
                new MapPoint(715, 580), new MapPoint(715, 540), new MapPoint(720, 500), new MapPoint(735, 460), new MapPoint(760, 422),
            }),
            DemoResortPlan.FindTrail("Upper Traverse"), DemoResortPlan.FindTrail("Hemlock"),
        });

        /// <summary>A second chair beside the first, up the same hill: the starter chair's line is what holds crowded days back.</summary>
        public static readonly ResortPlan SecondChair = new ResortPlan("Second chair", new[] { new DemoLift("Second Chair", LiftPreset.FixedQuad, new MapPoint(1278, 406), new MapPoint(1278, 1006)) }, new[]
        {
            new DemoTrail("Short Cut", DifficultyLevel.Blue, 16, DemoEnd.Lift("Second Chair"), DemoEnd.Trail("Pine Hollow"), new[]
            {
                new MapPoint(1290, 992), new MapPoint(1296, 960), new MapPoint(1292, 925), new MapPoint(1287, 883),
            }),
        });

        /// <summary>Builds lifts and trails with the player's cash.</summary>
        public void Build(ResortPlan plan)
        {
            var builder = Resort.View.GetComponent<DemoResortBuilder>();
            var report = builder.Build(plan, Funds);
            Assert.IsTrue(report.Complete, report.ToString());
        }

        /// <summary>Builds a facility on the first free place by the base with the player's cash.</summary>
        public FacilitySite Build(FacilityKind kind)
        {
            var tool = Resort.Facilities;
            tool.Activate();
            tool.Step(default);
            tool.Draft.SetKind(kind);
            if (kind == FacilityKind.ParkingLot) return BuildLot(tool);
            for (double north = 330; north <= 480; north += 10)
            for (double east = 1270; east <= 1460; east += 10)
            {
                var p = new MapPoint(east, north);
                if (tool.Check(tool.Draft.At(p)).HasErrors) continue;
                var site = tool.TryPlace(p);
                Assert.IsNotNull(site, tool.LastMessage);
                tool.Deactivate();
                return site;
            }

            throw new AssertionException("no free place for " + kind);
        }

        /// <summary>A further lot is far larger than the other buildings: it goes on the level ground below the base, as near the lodge as there is room.</summary>
        FacilitySite BuildLot(FacilityPlacementTool tool)
        {
            tool.Draft.SetFacing(90.0);
            var lodge = Site(FacilityKind.Lodge).Footprint.Center;
            var places = new List<MapPoint>();
            for (double north = 60; north <= 480; north += 20)
            for (double east = 700; east <= 1600; east += 20) places.Add(new MapPoint(east, north));
            foreach (var p in places.OrderBy(p => Math.Pow(p.East - lodge.East, 2) + Math.Pow(p.North - lodge.North, 2)))
            {
                if (tool.Check(tool.Draft.At(p)).HasErrors) continue;
                var site = tool.TryPlace(p);
                Assert.IsNotNull(site, tool.LastMessage);
                tool.Deactivate();
                return site;
            }

            throw new AssertionException("no free place for a parking lot");
        }

        public void Enlarge(FacilitySite site, int times = 1)
        {
            for (int i = 0; i < times; i++) Assert.IsTrue(Resort.Facilities.TryUpgrade(site), Resort.Facilities.LastMessage);
        }

        public FacilitySite Site(FacilityKind kind) => Resort.Facilities.Plan.Sites.First(s => s.Kind == kind);

        public LabRow Run(string name, int days)
        {
            int from = Business.Days.Count;
            for (int i = 0; i < days; i++) Business.RunDay(6000);
            CheckBooks();
            return new LabRow(name, Resort.Guests.Seed, Business.Days.Skip(from).ToList(), Funds.Ledger);
        }

        /// <summary>The ledger and every day's report agree, nothing was refused as a duplicate, and nothing is left behind.</summary>
        public void CheckBooks()
        {
            Assert.IsNull(Funds.Ledger.Check());
            Assert.AreEqual(0, Funds.Ledger.DuplicatesRefused);
            foreach (var day in Business.Days) Assert.IsNull(day.Report.Check());
            var traffic = Resort.Traffic;
            Assert.AreEqual((0, 0, 0), (traffic.Parking.Used, traffic.Rentals.Out, traffic.Restaurants.InUse));
        }

        public void Dispose() => Resort.Dispose();
    }

    /// <summary>What a stretch of days came to, per day.</summary>
    sealed class LabRow
    {
        public LabRow(string name, int seed, IReadOnlyList<BusinessDay> days, Ledger ledger)
        {
            Name = name;
            Seed = seed;
            Days = days;
            Report = FinancialReport.Of(ledger, days[0].Day, days[days.Count - 1].Day);
        }

        public string Name { get; }
        public int Seed { get; }
        public IReadOnlyList<BusinessDay> Days { get; }
        public FinancialReport Report { get; }
        double PerDay(long cents) => cents / 100.0 / Days.Count;
        public double Guests => Days.Average(d => d.Visitors.Admitted);
        public double Lost => Days.Average(d => d.Visitors.LostTotal);
        public double Satisfaction => Days.Sum(d => d.Visitors.Admitted > 0 ? d.Visitors.AverageSatisfaction * d.Visitors.Admitted : 0.0) / Math.Max(1, Days.Sum(d => d.Visitors.Admitted));
        public double WaitMinutes => Days.Average(d => d.Visitors.AverageLiftWaitSeconds) / 60.0;
        public double Meals => Days.Average(d => d.Visitors.Meals);
        public double MealsMissed => Days.Average(d => d.Visitors.MealsMissed);
        public double Revenue => PerDay(Report.RevenueCents);
        public double Expenses => PerDay(Report.ExpenseCents);
        public double Profit => PerDay(Report.OperatingProfitCents);

        public const string Heads = "ROW|run|seed|days|guests|lost|satisfaction|lift wait min|meals|missed|revenue|expenses|profit|interest|invested|cash";

        /// <summary>One line, figures per day but for what was invested, the interest and the closing cash.</summary>
        public override string ToString() => string.Join("|", new[]
        {
            "ROW", Name, Seed.ToString(CultureInfo.InvariantCulture), Days.Count.ToString(CultureInfo.InvariantCulture), N(Guests), N(Lost), N(Satisfaction, "0.0"), N(WaitMinutes, "0.0"), N(Meals), N(MealsMissed),
            N(Revenue), N(Expenses), N(Profit), N(Report.InterestCents / 100.0), N(Report.CapitalCents / 100.0), N(Report.ClosingCashCents / 100.0),
        });

        static string N(double n, string format = "0") => n.ToString(format, CultureInfo.InvariantCulture);
    }
}
