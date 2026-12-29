using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using ChairliftCo.Core.Buildings;
using ChairliftCo.Core.Demo;
using ChairliftCo.Core.Economy;
using ChairliftCo.Core.Guests;
using ChairliftCo.Core.Lifts;
using ChairliftCo.Core.Terrain;
using ChairliftCo.Core.Weather;
using NUnit.Framework;

namespace ChairliftCo.Tests.EditMode
{
    /// <summary>
    /// The experiments of the M9 gate: whole winters with their calendar and weather, and single days with one thing changed. They take minutes, so
    /// they run only when named ("ChairliftCo.Tests.EditMode.M9Season" and so on). Each prints its figures and checks what must hold, not sizes.
    /// </summary>
    public abstract class M9Experiment
    {
        /// <summary>The resort the player takes over, on real dates in real weather.</summary>
        private protected static EconomyLab Resort(int seed, long cash = Funds.DefaultStartingCash)
        {
            var lab = new EconomyLab(seed, cash: cash);
            lab.Business.FixedModifiers = null;
            return lab;
        }

        /// <summary>Into the results, and into the log at once: a winter takes long enough to want to watch it.</summary>
        private protected static void Say(string text)
        {
            TestContext.WriteLine(text);
            UnityEngine.Debug.LogFormat(UnityEngine.LogType.Log, UnityEngine.LogOption.NoStacktrace, null, "{0}", text);
        }

        private protected static string N(double n, string format = "0") => n.ToString(format, CultureInfo.InvariantCulture);

        /// <summary>Goes on to a later day without running those between: for looking at single days.</summary>
        private protected static void SkipTo(EconomyLab lab, int day)
        {
            if (day > lab.Business.Day) lab.Funds.Ledger.StartDay(day);
        }
    }

    /// <summary>A whole winter, Thanksgiving to March 31, left as it was taken over or built up by a careful owner out of what it earns.</summary>
    [Explicit("An hour or more long: run by name."), Timeout(21_600_000)]
    public sealed class M9Season : M9Experiment
    {
        const long Reserve = 12_000;

        /// <summary>
        /// What a careful owner buys next, going by what went wrong yesterday: whatever turned most guests away, a lift when the lines are long,
        /// food when guests went hungry, and new ground when nothing is short. One thing a day at most, with cash to spare and no loan.
        /// </summary>
        static (string Name, long Dollars, Action Buy) Next(EconomyLab lab, HashSet<string> built)
        {
            var b = lab.Business;
            var facilities = lab.Resort.Facilities;
            var last = b.LastDay;

            (string, long, Action) Larger(FacilityKind kind)
            {
                foreach (var site in facilities.Plan.Sites.Where(s => s.Kind == kind))
                {
                    var quote = facilities.UpgradeOf(site);
                    if (quote?.Next != null) return ("a larger " + FacilityCatalog.Get(kind).Name.ToLowerInvariant(), quote.CostDollars, () => lab.Enlarge(site));
                }

                return ("another " + FacilityCatalog.Get(kind).Name.ToLowerInvariant(), facilities.BuildDollars(kind), () => lab.Build(kind));
            }

            (string, long, Action) Ground()
            {
                foreach (var (plan, dollars) in new[] { (EconomyLab.SecondChair, 70_000L), (EconomyLab.Meadow, 45_000L), (EconomyLab.WestRidge, EconomyLab.WestRidgeDollars) })
                    if (!built.Contains(plan.Name)) return (plan.Name, dollars, () => { lab.Build(plan); built.Add(plan.Name); });
                return (null, 0L, null);
            }

            if (last == null) return Larger(FacilityKind.Lodge);
            var v = last.Visitors;
            if (last.Closed || v.Admitted == 0) return (null, 0L, null);
            if (v.AverageLiftWaitSeconds > 75.0 * 60.0 && Ground().Item1 != null) return Ground(); // more guests would only make the lines longer
            string worst = v.LostTotal > 0.04 * v.Visitors ? v.Lost.OrderByDescending(l => l.Value).First().Key : "";
            if (worst.Contains("parking")) return Larger(FacilityKind.ParkingLot);
            if (worst.Contains("rental")) return facilities.UpgradeOf(lab.Site(FacilityKind.Lodge))?.Next != null ? Larger(FacilityKind.Lodge) : built.Add("rental") ? ("a rental shop", facilities.BuildDollars(FacilityKind.RentalShop), () => lab.Build(FacilityKind.RentalShop)) : Larger(FacilityKind.RentalShop);
            if (worst.Contains("ticket")) return built.Add("tickets") ? ("a ticket office", facilities.BuildDollars(FacilityKind.TicketOffice), () => lab.Build(FacilityKind.TicketOffice)) : Larger(FacilityKind.TicketOffice);
            if (v.AverageLiftWaitSeconds < 45.0 * 60.0 && v.MealsMissed > 0.3 * v.Admitted) return built.Add("food") ? ("a restaurant", facilities.BuildDollars(FacilityKind.Restaurant), () => lab.Build(FacilityKind.Restaurant)) : Larger(FacilityKind.Restaurant);
            return Ground();
        }

        [Test]
        public void AWholeWinter([Values(8, 21, 34)] int seed) => Winter(seed, false, int.MaxValue);

        /// <summary>From Thanksgiving to the first Sunday of January: by then a resort that grows is a different one.</summary>
        [Test]
        public void AGrowingResort_ToTheNewYear([Values(8, 21, 34)] int seed) => Winter(seed, true, 39);

        static void Winter(int seed, bool builds, int lastDay)
        {
            using var lab = Resort(seed);
            var b = lab.Business;
            var watch = Stopwatch.StartNew();
            var built = new HashSet<string>();
            int days = b.Calendar.DaysIn(1);
            double worst = 0.0;
            Say("DAY|date|kind|weather|snow|rain|min|max|gust|factor|expected|came|admitted|lost|satisfaction|reputation|wait|held|slow|revenue|expenses|profit|cash|debt|demand|ms|lost why");
            while (b.SeasonEnded == null && b.Day <= lastDay)
            {
                if (builds) Invest(lab, built);
                if (b.Solvency.State == SolvencyState.MustSettle) b.Bank.Borrow(b.Bank.AvailableDollars);
                Assert.AreNotEqual(SolvencyState.Bankrupt, b.Solvency.State, "bankrupt on " + b.Calendar.Describe(b.Day));
                foreach (var r in lab.Resort.Facilities.Restaurants.All.ToList()) r.MealsPerDay = Math.Max(20, (int)Math.Round(0.075 * Math.Min(b.Forecast().Total, 2.4 * r.Seats)) * 10); // three guests in four eat
                double from = watch.Elapsed.TotalMilliseconds;
                var d = b.RunDay(6000);
                double ms = watch.Elapsed.TotalMilliseconds - from;
                worst = Math.Max(worst, ms);
                var v = d.Visitors;
                Say(string.Join("|", new[]
                {
                    "DAY", b.Calendar.DateOf(d.Day).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), b.BusyDay(d.Day).Name, d.Weather.Kind.ToString(), N(d.Weather.SnowCm), N(d.Weather.RainMm), N(d.Weather.MinC), N(d.Weather.MaxC), N(d.Weather.GustKmh),
                    N(d.Impact.Factor, "0.00"), N(d.Forecast.Total), N(v.Visitors), N(v.Admitted), N(v.LostTotal), N(v.Admitted > 0 ? v.AverageSatisfaction : 0.0, "0.0"), N(d.Reputation, "0.0"), N(v.AverageLiftWaitSeconds / 60.0, "0.0"),
                    N(d.HeldHours, "0.0"), N(d.SlowHours, "0.0"), N(d.Report.RevenueCents / 100.0), N(d.Report.ExpenseCents / 100.0), N(d.Report.OperatingProfitCents / 100.0), N(d.Report.ClosingCashCents / 100.0),
                    N(lab.Funds.Ledger.DebtCents / 100.0), N(b.Awareness.Demand), N(ms), string.Join("; ", v.Lost.Select(l => l.Key + " " + l.Value)),
                }));
                Assert.AreEqual(v.Visitors, v.Admitted + v.LostTotal, "everybody is accounted for");
                Assert.AreEqual((0, 0, 0), (lab.Resort.Guests.Roster.Present, lab.Resort.Facilities.Parking.Used, lab.Resort.Facilities.Rentals.Out), "nobody and nothing is left behind");
                if (d.Closed) Assert.AreEqual((0, 0L), (v.Visitors, d.Report.Of(LedgerCategory.Tickets)));
            }

            lab.CheckBooks();
            var s = b.SeasonEnded;
            if (s == null)
            {
                Assert.AreEqual(lastDay, b.Days.Count);
                Assert.Greater(b.Days.Skip(lastDay - 7).Sum(d => d.Report.OperatingProfitCents), b.Days.Take(7).Sum(d => d.Report.OperatingProfitCents), "what is built pays");
                return;
            }

            Assert.AreEqual(days, s.Days.Count);
            long passes = s.Days.Sum(d => d.Report.Of(LedgerCategory.PassRevenue));
            Assert.AreEqual(0, lab.Funds.Ledger.DeferredPassCents, "every pass was earned to the cent by the last day");
            Assert.AreEqual(s.Months.Sum(m => m.Guests), s.Guests);
            Assert.AreEqual(s.Months.Sum(m => m.Report.OperatingProfitCents), s.Report.OperatingProfitCents);
            var open = s.Days.Where(d => !d.Closed).ToList();
            Say("SEASON|" + string.Join("|", new[]
            {
                "seed " + seed, builds ? "built up" : "as taken over", "days " + s.Days.Count, "demand/day " + N(s.Days.Average(d => (double)d.Visitors.Visitors)), "admitted/day " + N(s.GuestsPerDay), "peak " + s.Busiest.Visitors.Admitted + " on " + b.Calendar.Describe(s.Busiest.Day),
                "lost " + s.Lost, "satisfaction " + N(s.Satisfaction, "0.0"), "reputation " + N(s.Reputation, "0.0"), "snow " + s.SnowCm, "rain " + s.RainMm, "closed " + s.ClosedDays, "powder " + s.PowderDays, "held h " + N(s.HeldHours, "0.0"), "slow h " + N(s.Days.Sum(d => d.SlowHours), "0.0"),
                "by weather " + N(s.ByWeather), "revenue " + N(s.Report.RevenueCents / 100.0), "expenses " + N(s.Report.ExpenseCents / 100.0), "profit " + N(s.Report.OperatingProfitCents / 100.0), "interest " + N(s.Report.InterestCents / 100.0), "invested " + N(s.Report.CapitalCents / 100.0),
                "cash " + N(s.Report.ClosingCashCents / 100.0), "debt " + N(s.DebtCents / 100.0), "passes sold " + s.PassesSold, "pass revenue " + N(passes / 100.0), "losing days " + s.Days.Count(d => d.Report.OperatingProfitCents < 0), "ordinary demand " + N(b.Awareness.Demand),
                "seconds " + N(watch.Elapsed.TotalSeconds), "slowest day ms " + N(worst),
            }));
            foreach (var m in s.Months)
                Say("MONTH|seed " + seed + "|" + m.Name + "|days " + m.Days.Count + "|guests " + m.Guests + "|per day " + N(m.Guests / (double)m.Days.Count) + "|revenue " + N(m.Report.RevenueCents / 100.0) + "|expenses " + N(m.Report.ExpenseCents / 100.0) + "|profit " + N(m.Report.OperatingProfitCents / 100.0));
            Say("LOST|seed " + seed + "|" + string.Join("|", s.Days.SelectMany(d => d.Visitors.Lost).GroupBy(l => l.Key).OrderByDescending(g => g.Sum(l => l.Value)).Select(g => g.Key + " " + g.Sum(l => l.Value))));
            Say("WEATHER|seed " + seed + "|" + string.Join("|", s.Days.GroupBy(d => d.Weather.Kind).OrderBy(g => g.Key).Select(g => g.Key + " " + g.Count())));
            Assert.IsNotEmpty(open);
        }

        static void Invest(EconomyLab lab, HashSet<string> built)
        {
            var before = new HashSet<string>(built);
            var (name, dollars, buy) = Next(lab, built);
            if (name == null || lab.Funds.BalanceCents / 100 < dollars + Reserve)
            {
                built.IntersectWith(before); // not today
                return;
            }

            long cash = lab.Funds.BalanceCents;
            buy();
            Say("PLAN|" + lab.Business.Calendar.Describe(lab.Business.Day) + "|" + name + " for " + N((cash - lab.Funds.BalanceCents) / 100.0));
        }
    }

    /// <summary>One thing changed, everything else alike: the comparisons the owner asked for, one day each.</summary>
    [Explicit("Minutes long: run by name."), Timeout(1_800_000)]
    public sealed class M9Comparison : M9Experiment
    {
        static readonly DayWeather Dull = new DayWeather(-4, 3, cloud: 0.5);

        /// <summary>One day on a date, in a weather, with a resort built for it.</summary>
        static BusinessDay Day(string name, int seed, int day = 5, DayWeather weather = null, DayWeather before = null, Action<EconomyLab> build = null, long cash = 400_000)
        {
            using var lab = Resort(seed, cash);
            var b = lab.Business;
            b.FixedWeather = d => (d == day ? weather : d == day - 1 ? before : null) ?? Dull;
            build?.Invoke(lab);
            SkipTo(lab, day);
            var done = b.RunDay(6000);
            lab.CheckBooks();
            var v = done.Visitors;
            Assert.AreEqual(v.Visitors, v.Admitted + v.LostTotal);
            Say("PAIR|" + string.Join("|", new[]
            {
                name, "seed " + seed, b.Calendar.Describe(day), "expected " + N(done.Forecast.Total), "came " + v.Visitors, "admitted " + v.Admitted, "lost " + v.LostTotal, "satisfaction " + N(v.Admitted > 0 ? v.AverageSatisfaction : 0.0, "0.0"), "wait " + N(v.AverageLiftWaitSeconds / 60.0, "0.0"),
                "held h " + N(done.HeldHours, "0.0"), "slow h " + N(done.SlowHours, "0.0"), "revenue " + N(done.Report.RevenueCents / 100.0), "expenses " + N(done.Report.ExpenseCents / 100.0), "profit " + N(done.Report.OperatingProfitCents / 100.0), string.Join("; ", v.Lost.Select(l => l.Key + " " + l.Value)),
            }));
            return done;
        }

        /// <summary>Gear, tickets and parking for more guests, so that demand is what differs.</summary>
        static void Room(EconomyLab lab)
        {
            lab.Enlarge(lab.Site(FacilityKind.Lodge), 2);
            lab.Enlarge(lab.Site(FacilityKind.ParkingLot), 2);
        }

        [Test]
        public void MoreToSki_DrawsMore([Values(8, 21, 34)] int seed)
        {
            var start = Day("starting resort", seed);
            var more = Day("expanded resort", seed, build: l =>
            {
                Room(l);
                l.Build(EconomyLab.SecondChair);
                for (int i = 0; i < 30; i++) l.Business.Awareness.EndDay(l.Business.Appeal.Target); // word has got around
            });
            Assert.Greater(more.Forecast.Total, 1.1 * start.Forecast.Total);
            Assert.Greater(more.Visitors.Admitted, start.Visitors.Admitted);
        }

        [Test]
        public void TheDate_DecidesHowMany([Values(8, 21, 34)] int seed)
        {
            var monday = Day("Monday", seed, 5, build: Room);
            var saturday = Day("Saturday", seed, 10, build: Room);
            var holiday = Day("Christmas week", seed, 31, build: Room);
            Assert.AreEqual((0.90, 1.80), (monday.Forecast.Modifiers.Calendar, saturday.Forecast.Modifiers.Calendar));
            Assert.AreEqual(2.00, holiday.Forecast.Modifiers.Calendar);
            Assert.Greater(saturday.Visitors.Visitors, 1.7 * monday.Visitors.Visitors);
            Assert.Greater(holiday.Visitors.Visitors, saturday.Visitors.Visitors);
        }

        [Test]
        public void SnowDraws_RainKeepsAway_APowderDayDrawsMost([Values(8, 21, 34)] int seed)
        {
            var clear = Day("clear", seed, weather: Dull);
            var snow = Day("moderate snow", seed, weather: new DayWeather(-4, 0, 10, cloud: 1.0));
            var rain = Day("heavy rain", seed, weather: new DayWeather(1, 5, 0, 12, cloud: 1.0));
            var powder = Day("powder day", seed, weather: Dull, before: new DayWeather(-6, -1, 25, cloud: 1.0));
            var storm = Day("snowstorm", seed, weather: new DayWeather(-9, -4, 70, cloud: 1.0));
            Assert.AreEqual(1.35, powder.Impact.Factor, 1e-9);
            Assert.Greater(snow.Visitors.Visitors, 1.2 * clear.Visitors.Visitors);
            Assert.Greater(powder.Visitors.Visitors, 1.25 * clear.Visitors.Visitors);
            Assert.Less(rain.Visitors.Visitors, 0.5 * clear.Visitors.Visitors);
            Assert.AreEqual((true, 0), (storm.Closed, storm.Visitors.Visitors));
            Assert.Greater(clear.Report.OperatingProfitCents, rain.Report.OperatingProfitCents);
            Assert.Less(storm.Report.ExpenseCents, clear.Report.ExpenseCents);
        }

        /// <summary>The same wind over four kinds of lift side by side.</summary>
        [Test]
        public void OneWind_FourLifts([Values(48, 58, 68, 78)] int gust)
        {
            using var lab = Resort(8, 900_000);
            var b = lab.Business;
            b.FixedWeather = _ => new DayWeather(-4, 3, windKmh: 30, gustKmh: gust, gustHour: 12.5, gustHours: 3.0);
            var held = new Dictionary<string, (double Hold, double Slow)>();
            foreach (var preset in LiftPreset.All)
            {
                var wind = LiftWindDay.Of(b.Economy.LiftWind, preset, s => b.WeatherOn(1).GustAt(9.0 + s / 3600.0), 7.0 * 3600.0);
                held[preset.Id] = (wind.HeldSeconds / 3600.0, wind.SlowSeconds / 3600.0);
                Say("WIND|" + gust + "|" + preset.Name + "|" + wind.Worst + "|hold h " + N(wind.HeldSeconds / 3600.0, "0.0") + "|slow h " + N(wind.SlowSeconds / 3600.0, "0.0"));
            }

            Assert.GreaterOrEqual(held[LiftPreset.Double.Id].Hold, held[LiftPreset.FixedQuad.Id].Hold);
            Assert.GreaterOrEqual(held[LiftPreset.FixedQuad.Id].Hold, held[LiftPreset.ExpressQuad.Id].Hold);
            Assert.GreaterOrEqual(held[LiftPreset.ExpressQuad.Id].Hold, held[LiftPreset.ExpressSix.Id].Hold);
            lab.Build(EconomyLab.SecondChair);
            var day = b.RunDay(6000);
            lab.CheckBooks();
            foreach (var lift in lab.Resort.Lifts.Lifts.Lifts) Say("RAN|" + gust + "|" + lift.Preset.Name + "|boarded " + lift.Operation.TotalBoarded + "|hold h " + N(lift.Operation.HeldSeconds / 3600.0, "0.0") + "|slow h " + N(lift.Operation.SlowSeconds / 3600.0, "0.0"));
            Assert.AreEqual(day.Visitors.Visitors, day.Visitors.Admitted + day.Visitors.LostTotal);
        }

        /// <summary>A healthy resort and one short of money through the same fortnight without a single good day, far worse than any the climate brings.</summary>
        [Test]
        public void ABadFortnight_IsSurvivedWithMoney_AndHurtsWithout([Values(8, 21)] int seed)
        {
            var soundDays = new List<int>();
            foreach (bool poor in new[] { false, true })
            {
                using var lab = Resort(seed, poor ? 4_000 : Funds.DefaultStartingCash);
                var b = lab.Business;
                b.FixedWeather = d => d % 3 == 0 ? new DayWeather(-9, -4, 70, cloud: 1.0) : d % 3 == 1 ? new DayWeather(2, 6, 0, 9, cloud: 1.0) : new DayWeather(-3, 2, windKmh: 40, gustKmh: 78, gustHour: 11.0, gustHours: 5.0);
                if (poor) b.Bank.Borrow(5_000);
                var states = new List<string>();
                for (int i = 0; i < 14 && b.Solvency.State != SolvencyState.Bankrupt; i++)
                {
                    if (b.Solvency.State == SolvencyState.MustSettle) b.Bank.Borrow(b.Bank.AvailableDollars);
                    b.RunDay(6000);
                    states.Add(b.Solvency.State + " " + N(lab.Funds.BalanceCents / 100.0));
                }

                lab.CheckBooks();
                Say("FORTNIGHT|" + (poor ? "stressed" : "healthy") + "|seed " + seed + "|debt " + N(lab.Funds.Ledger.DebtCents / 100.0) + "|" + string.Join(", ", states));
                soundDays.Add(states.TakeWhile(x => x.StartsWith("Sound", StringComparison.Ordinal)).Count());
                if (!poor) Assert.AreNotEqual(SolvencyState.Bankrupt, b.Solvency.State);
            }

            Assert.GreaterOrEqual(soundDays[0], 10, "the starting cash lasts through ten such days");
            Assert.Less(soundDays[1], soundDays[0] / 2, "without it they are felt at once");
        }
    }
}
