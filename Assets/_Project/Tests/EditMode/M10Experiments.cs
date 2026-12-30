using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using ChairliftCo.Core.Economy;
using ChairliftCo.Core.Snow;
using ChairliftCo.Core.Weather;
using ChairliftCo.Runtime.Simulation;
using NUnit.Framework;

namespace ChairliftCo.Tests.EditMode
{
    /// <summary>
    /// The experiments of the M10 gate: winters with real snow from November 1 on, with and without snowmaking. They run only when named
    /// ("ChairliftCo.Tests.EditMode.M10Preseason" and so on). Each prints its figures and checks what must hold, not sizes.
    /// </summary>
    public abstract class M10Experiment
    {
        /// <summary>How the owner uses the snow guns the resort came with.</summary>
        public enum Guns
        {
            None,

            /// <summary>Both trails alike, as a new game stands.</summary>
            Both,

            /// <summary>All the water for the easy trail until it is open.</summary>
            GreenFirst,
        }

        private protected static EconomyLab Winter(int seed, Guns guns, EconomySettings economy = null)
        {
            var lab = new EconomyLab(seed, economy: economy, winter: true);
            foreach (var trail in lab.Business.Operations.Snow.Trails)
                if (guns == Guns.None) trail.Care.Target = SnowTarget.Off;
                else if (guns == Guns.GreenFirst && trail.Trail.Name == "First Tracks") trail.Care.Snowmaking = CarePriority.High;
            return lab;
        }

        /// <summary>Pays a bill that keeps the next day from coming out of a loan; false when the bank gives no more: the resort is bankrupt.</summary>
        private protected static bool Settle(ResortBusiness b) => b.Funds.Unlimited || b.Solvency.State != SolvencyState.Bankrupt && (b.Solvency.State != SolvencyState.MustSettle || b.Funds.BalanceCents >= 0 || b.Bank.Borrow(b.Bank.AvailableDollars) > 0);

        /// <summary>Waits day by day until the resort can open, and longer while <paramref name="patience"/> says so; false when it is bankrupt or the winter over before.</summary>
        private protected static bool GetReady(ResortBusiness b, Func<bool> patience = null, Action eachMorning = null)
        {
            while (b.SeasonEnded == null && (!b.CanOpenSeason || patience != null && patience()))
            {
                if (!Settle(b)) return false;
                if (b.WaitADay()) eachMorning?.Invoke();
            }

            return b.SeasonEnded == null;
        }

        /// <summary>Mean temperature of the first ten weeks: what makes a winter a cold or a warm one for whoever wants to open.</summary>
        private protected static double Early(ResortBusiness b) => Enumerable.Range(1, 70).Average(d => (b.WeatherOn(d).MinC + b.WeatherOn(d).MaxC) / 2.0);

        /// <summary>Into the results, and into the log at once.</summary>
        private protected static void Say(string text)
        {
            TestContext.WriteLine(text);
            UnityEngine.Debug.LogFormat(UnityEngine.LogType.Log, UnityEngine.LogOption.NoStacktrace, null, "{0}", text);
        }

        private protected static string N(double n, string format = "0") => n.ToString(format, CultureInfo.InvariantCulture);
    }

    /// <summary>When the inherited resort can open, and what is left of the $50,000 by then.</summary>
    [Explicit("Minutes long: run by name."), Timeout(3_600_000)]
    public sealed class M10Preseason : M10Experiment
    {
        [Test]
        public void OpeningDates([Values] Guns guns)
        {
            var opened = new List<int>();
            Say("PRE|guns|seed|mean °C|opens|day|cash|debt|overhead|buildings|lifts and trails|snowmaking|grooming|interest");
            for (int seed = 1; seed <= 20; seed++)
            {
                using var lab = Winter(seed, guns);
                var b = lab.Business;
                bool opens = GetReady(b);
                if (guns != Guns.None) Assert.IsTrue(opens, "seed " + seed + " cannot open, whatever the owner does");
                opened.Add(opens ? b.Day : int.MaxValue);
                var r = FinancialReport.Of(lab.Funds.Ledger, 1, b.Day);
                Say(string.Join("|", new[]
                {
                    "PRE", guns.ToString(), N(seed), N(Early(b), "0.0"), opens ? b.Calendar.Describe(b.Day) : b.Solvency.State == SolvencyState.Bankrupt ? "bankrupt " + b.Calendar.Describe(b.Day) : "never", N(b.Day), N(lab.Funds.BalanceCents / 100.0), N(lab.Funds.Ledger.DebtCents / 100.0), N(r.Of(LedgerCategory.Overhead) / 100.0), N(r.Of(LedgerCategory.FacilityOperations) / 100.0),
                    N((r.Of(LedgerCategory.LiftMaintenance) + r.Of(LedgerCategory.TrailMaintenance)) / 100.0), N(r.Of(LedgerCategory.Snowmaking) / 100.0), N(r.Of(LedgerCategory.Grooming) / 100.0), N(r.InterestCents / 100.0),
                }));
            }

            opened.Sort();
            Say("PRE|" + guns + "|median day " + opened[opened.Count / 2] + "|latest " + opened[opened.Count - 1]);
        }
    }

    /// <summary>
    /// The month before the opening (D116): what is left of the starting cash when nothing opens until the end of November, and when the sky alone lets the
    /// resort open. Every winter is played twice, with the guns as a new game has them and without any.
    /// </summary>
    [Explicit("Minutes long: run by name."), Timeout(3_600_000)]
    public sealed class PreseasonMonth : M10Experiment
    {
        [Test]
        public void WhatAMonthOfGettingReadyCosts()
        {
            var left = new List<double>();
            var natural = new List<int>();
            Say("MONTH|seed|cash Nov 16|cash Dec 1|days until the cash is gone|snowmaking|first day of 15 cm|snow Nov 20-30, cm|opens with guns|without guns");
            for (int seed = 1; seed <= 20; seed++)
            {
                double half = 0.0, whole = 0.0, snowmaking = 0.0;
                int gone = 0, withGuns = 0, heavy = 0, without = 0;
                string fell;
                using (var lab = Winter(seed, Guns.Both))
                {
                    var b = lab.Business;
                    int thirtieth = b.Calendar.DayOn(new DateTime(2026, 11, 30)).Value, twentieth = thirtieth - 10;
                    while (b.Day <= thirtieth && b.SeasonEnded == null && Settle(b))
                    {
                        if (withGuns == 0 && b.CanOpenSeason) withGuns = b.Day;
                        if (!b.WaitADay()) continue; // the bills come first: Settle pays them
                        double cash = (lab.Funds.BalanceCents - lab.Funds.Ledger.DebtCents) / 100.0;
                        if (gone == 0 && cash < 0.0) gone = b.Day - 1;
                        if (b.Day == 16) half = cash;
                        whole = cash;
                    }

                    snowmaking = FinancialReport.Of(lab.Funds.Ledger, 1, b.Day).Of(LedgerCategory.Snowmaking) / 100.0;
                    for (int d = 1; d <= 90 && heavy == 0; d++) if (b.WeatherOn(d).SnowCm >= DayWeather.HeavySnowCm) heavy = d;
                    fell = N(Enumerable.Range(twentieth, 11).Sum(d => b.WeatherOn(d).SnowCm));
                    lab.CheckBooks();
                }

                using (var lab = Winter(seed, Guns.None))
                {
                    var b = lab.Business;
                    if (GetReady(b)) without = b.Day;
                    left.Add(whole);
                    natural.Add(without > 0 ? without : int.MaxValue);
                    string Date(int day) => day > 0 ? b.Calendar.Describe(day) : "-";
                    Say(string.Join("|", new[] { "MONTH", N(seed), N(half), N(whole), gone > 0 ? N(gone) : "-", N(snowmaking), Date(heavy), fell, Date(withGuns), Date(without) }));
                }
            }

            left.Sort();
            natural.Sort();
            Say("MONTH|median left " + N(left[10]) + "|least " + N(left[0]) + "|natural opening, median day " + natural[10] + "|latest " + natural[19]);
        }
    }

    /// <summary>
    /// Whole winters of the inherited resort with its snow guns, without them, and with an owner who puts what is earned into more snow. One that goes
    /// bankrupt goes on in the sandbox, so that its winter can be compared all the same.
    /// </summary>
    [Explicit("An hour long: run by name."), Timeout(21_600_000)]
    public sealed class M10Season : M10Experiment
    {
        public enum Owner
        {
            WithoutGuns,
            AsInherited,
            MoreSnow,
        }

        const long Reserve = 12_000;

        /// <summary>Guns for the third trail, a larger reservoir for the three of them, a second snowcat, then one more size: a thing a day, with cash to spare.</summary>
        static string Invest(EconomyLab lab)
        {
            var (mountain, funds) = (lab.Business.Operations, lab.Funds);
            var (guns, cats) = (mountain.Snowmaking, mountain.Grooming);
            bool Affords(long dollars) => funds.Balance >= dollars + Reserve;
            var bare = mountain.Snow.Trails.FirstOrDefault(t => !t.Care.HasGuns);
            var all = bare?.Segments.Select(s => s.Index).ToArray();
            if (bare != null) return Affords(guns.Quote(bare, all, 1)) && guns.Install(bare, all, 1, funds) ? "guns on " + bare.Trail.Name : null;
            if (guns.ReservoirLevel == 0) return Affords(guns.NextSize.UpgradeDollars) && guns.Enlarge(funds) ? guns.Size.Name + " reservoir" : null;
            if (cats.Fleet.Count == 1) return Affords(cats.Settings.Of(GroomerKind.Standard).Dollars) && cats.Buy(GroomerKind.Standard, funds) ? "a standard snowcat" : null;
            return guns.NextSize != null && Affords(guns.NextSize.UpgradeDollars) && guns.Enlarge(funds) ? guns.Size.Name + " reservoir" : null;
        }

        /// <param name="seed">16 is a cold winter, 2 an ordinary one, 3 a warm one (<see cref="M10Preseason"/>).</param>
        [Test]
        public void AWholeWinter([Values(16, 2, 3)] int seed, [Values] Owner owner)
        {
            using var lab = Winter(seed, owner == Owner.WithoutGuns ? Guns.None : Guns.GreenFirst);
            var b = lab.Business;
            var mountain = b.Operations;
            var watch = System.Diagnostics.Stopwatch.StartNew();
            string name = seed + "|" + owner, bankrupt = "", bought = "";
            int trailDays = 0, dry = 0, frost = 0;
            object night = null;

            // The easy trail has the water first until it is well covered; the winter opens once it is more than just enough.
            var green = mountain.Snow.Trails.Single(t => t.Trail.Name == "First Tracks");
            bool Thin() => green.ThinnestCm < green.Need.FairCm && mountain.Snow.Trails.All(t => t.ThinnestCm < t.Need.FairCm);

            void Morning()
            {
                green.Care.Snowmaking = green.ThinnestCm < green.Need.GoodCm ? CarePriority.High : CarePriority.Normal;
                if (ReferenceEquals(night, mountain.Night)) return;
                night = mountain.Night;
                dry += mountain.Night.LimitedHours[(int)SnowmakingLimit.Water];
                frost += mountain.Night.LimitedHours.Sum();
            }

            while (b.SeasonEnded == null)
            {
                if (!Settle(b))
                {
                    bankrupt = b.Calendar.Describe(b.Day);
                    b.EnterSandbox();
                }

                if (b.Preparing)
                {
                    if (!GetReady(b, Thin, Morning)) continue;
                    Assert.IsTrue(b.OpenSeason());
                }

                foreach (var r in lab.Resort.Facilities.Restaurants.All.ToList()) r.MealsPerDay = Math.Max(20, (int)Math.Round(0.075 * Math.Min(b.Forecast().Total, 2.4 * r.Seats)) * 10); // three guests in four eat
                if (owner == Owner.MoreSnow && bankrupt == "" && b.Phase == DayPhase.Planning && Invest(lab) is string thing) bought += (bought == "" ? "" : ", ") + thing + " " + b.Calendar.Describe(b.Day);
                var d = b.RunDay(6000);
                Morning();
                int open = d.Closed ? 0 : mountain.Snow.Trails.Count(t => t.IsOpen);
                trailDays += open;
                Say(string.Join("|", new[] { "DAY", name, b.Calendar.Describe(d.Day), d.Closure.ToString(), N(open), N(mountain.Snow.Trails.Min(t => t.ThinnestCm)), N(d.Visitors.Admitted), N(d.Visitors.Admitted > 0 ? d.Visitors.AverageSatisfaction : 0.0), N(d.Reputation), N(d.Report.Of(LedgerCategory.Snowmaking) / 100.0), N(d.Report.OperatingProfitCents / 100.0), N(lab.Funds.BalanceCents / 100.0) }));
            }

            lab.CheckBooks();
            var s = b.SeasonEnded;
            int running = s.Days.Count - s.PreseasonDays - s.ClosedDays;
            Say("SEASON|seed|owner|mean °C|opened|days open|closed: weather|no trail|open trails a day|guests|satisfaction|reputation|snowmaking|m³|dry hours|of limited|grooming|profit|own cash|bankrupt|bought|min");
            Say(string.Join("|", new[]
            {
                "SEASON", name, N(Early(b), "0.0"), s.OpenedOn > 0 ? b.Calendar.Describe(s.OpenedOn) : "never", N(running), N(s.Days.Count(d => d.Closure == DayClosure.Weather)), N(s.Days.Count(d => d.Closure == DayClosure.NoTrail)), N(trailDays / (double)Math.Max(1, running), "0.0"),
                N(s.Guests), N(s.Satisfaction), N(s.Reputation), N(s.Report.Of(LedgerCategory.Snowmaking) / 100.0), N(mountain.Snowmaking.MadeCubicMeters), N(dry), N(frost), N(s.Report.Of(LedgerCategory.Grooming) / 100.0), N(s.Report.OperatingProfitCents / 100.0),
                N((lab.Funds.BalanceCents - lab.Funds.Ledger.DebtCents) / 100.0), bankrupt, bought, N(watch.Elapsed.TotalMinutes, "0.0"),
            }));
        }
    }

    /// <summary>
    /// The gate of M10: the inherited resort in the same warm spell twice, once with its snow guns at work by night and once without. Demand is that of
    /// an ordinary day throughout, so that everything that differs comes from the snow.
    /// </summary>
    [Explicit("Minutes long: run by name."), Timeout(3_600_000)]
    public sealed class M10WarmSpell : M10Experiment
    {
        const int Days = 14;

        /// <summary>
        /// Enough natural snow to open with, two nights of hard frost, then nine days that thaw while their nights just freeze, with rain on two of them;
        /// in the end it is cold again.
        /// </summary>
        static DayWeather Spell(int day) => day < 1 ? new DayWeather(-7, -2, snowCm: day > -14 ? 6 : 0) : day <= 2 || day > 11 ? new DayWeather(-8, -3) : new DayWeather(-2, 6, rainMm: day == 5 || day == 9 ? 6 : 0);

        [Test]
        public void WithAndWithoutGuns([Values(8, 21)] int seed)
        {
            var results = new List<(double Hours, double TrailHours, double Snow, double Profit)>();
            Say("SPELL|seed|guns|day|°C|closure|hours open|trail hours|thinnest cm|guests|satisfaction|snowmaking|profit");
            foreach (bool guns in new[] { true, false })
            {
                using var lab = new EconomyLab(seed, winter: true);
                var b = lab.Business;
                b.Preseason = false;
                b.FixedModifiers = new DemandModifiers(1.0, 1.0);
                b.FixedWeather = Spell;
                var mountain = b.Operations;
                if (!guns) foreach (var trail in mountain.Snow.Trails) trail.Care.Target = SnowTarget.Off;
                double hours = 0.0, trailHours = 0.0;
                for (int i = 0; i < Days; i++)
                {
                    Assert.IsTrue(Settle(b) && b.OpenDay());
                    double open = 0.0, trails = 0.0;
                    for (int quarter = 0; b.Phase == DayPhase.Open && !lab.Resort.Traffic.DayOver; quarter++)
                    {
                        int now = mountain.Snow.Trails.Count(t => t.IsOpen);
                        if (quarter < 28) (open, trails) = (open + (now > 0 ? 0.25 : 0.0), trails + 0.25 * now); // 9:00 to 16:00
                        lab.Resort.Traffic.AdvanceTicks(9_000);
                    }

                    if (b.Phase == DayPhase.Open) b.CloseDay();
                    var d = b.LastDay;
                    (hours, trailHours) = (hours + open, trailHours + trails);
                    Say(string.Join("|", "SPELL", N(seed), guns ? "guns" : "none", N(d.Day), N(Spell(d.Day).MinC) + " to " + N(Spell(d.Day).MaxC), d.Closure, N(open, "0.##"), N(trails, "0.##"), N(mountain.Snow.Trails.Min(t => t.ThinnestCm)), N(d.Visitors.Admitted),
                        N(d.Visitors.Admitted > 0 ? d.Visitors.AverageSatisfaction : 0.0), N(d.Report.Of(LedgerCategory.Snowmaking) / 100.0), N(d.Report.OperatingProfitCents / 100.0)));
                }

                lab.CheckBooks();
                var report = FinancialReport.Of(lab.Funds.Ledger, 1, Days);
                results.Add((hours, trailHours, report.Of(LedgerCategory.Snowmaking) / 100.0, report.OperatingProfitCents / 100.0));
            }

            var (with, without) = (results[0], results[1]);
            Say(string.Join("|", "GATE", N(seed), "hours open " + N(with.Hours) + " against " + N(without.Hours), "trail hours " + N(with.TrailHours) + " against " + N(without.TrailHours), "snowmaking $" + N(with.Snow), "profit $" + N(with.Profit) + " against $" + N(without.Profit), "margin of the guns $" + N(with.Profit - without.Profit)));
            Assert.Greater(with.TrailHours, without.TrailHours, "guns keep trails open");
            Assert.Greater(with.Snow, 0.0);
            Assert.AreEqual(0.0, without.Snow);
        }
    }

    /// <summary>What real snow costs in computing time: the demo resort (5 lifts, 21 trails) with everybody on the mountain at once.</summary>
    [Explicit("Minutes long: run by name."), Timeout(3_600_000)]
    public sealed class M10Speed : M10Experiment
    {
        [Test]
        public void AnHourOnTheMountain([Values(250, 1000, 3000)] int guests, [Values] bool snow)
        {
            using var resort = new DemoResortFixture(guests, restaurants: true);
            var b = resort.NewBusiness(snow: snow);
            b.FixedWeather = day => day < 1 ? new DayWeather(-8, -3, snowCm: 12) : new DayWeather(-9, -4);
            var mountain = b.Operations;
            Assert.AreEqual(snow, mountain != null);
            resort.Traffic.StartDay();
            resort.Traffic.AdvanceTicks(12_000 + 8 * guests); // until the last has come, one every 0.8 s, and they are all over the place
            Assert.AreEqual(guests, resort.Guests.Roster.Present);
            int runs = resort.Traffic.CompletedRuns;
            var watch = System.Diagnostics.Stopwatch.StartNew();
            double hour = 0.0;
            for (int minute = 1; minute <= 60; minute++)
            {
                resort.Traffic.AdvanceTicks(600);
                if (minute < 60 || !snow) continue;
                double before = watch.Elapsed.TotalMilliseconds;
                mountain.RunTo(mountain.Hours + 1.0);
                hour = watch.Elapsed.TotalMilliseconds - before;
            }

            double seconds = watch.Elapsed.TotalSeconds;
            runs = resort.Traffic.CompletedRuns - runs;
            Assert.Greater(runs, guests / 2);
            if (snow) Assert.Greater(mountain.Snow.WornCubicMeters, 0.0);
            Say("SPEED|" + guests + " guests|" + (snow ? "snow" : "no snow") + "|" + N(seconds, "0.0") + " s for an hour|" + N(3600.0 / seconds) + " times real time|" + N(runs) + " runs|the mountain's hour " + N(hour, "0.0") + " ms");
        }
    }
}
