using System;
using System.Collections.Generic;
using System.Linq;
using ChairliftCo.Core.Economy;
using ChairliftCo.Core.Snow;
using ChairliftCo.Core.Weather;
using NUnit.Framework;

namespace ChairliftCo.Tests.EditMode
{
    /// <summary>Snow guns, the reservoir and what they cost (Steps 10.5 and 10.6).</summary>
    public sealed class SnowmakingTests
    {
        static readonly SnowmakingSettings S = new SnowmakingSettings();

        /// <summary>Frost day and night and not a flake from the sky, so all snow there is was made.</summary>
        static SnowLab Lab(Func<int, DayWeather> weather = null, long limitDollars = 1_000_000, double waterFor = 1.0, EconomySettings economy = null)
        {
            economy ??= new EconomySettings();
            foreach (var size in economy.Snowmaking.Reservoirs) size.CubicMeters *= waterFor;
            economy.Snowmaking.DailyLimitDollars = limitDollars;
            var lab = new SnowLab(weather, economy: economy);
            lab.Mountain.StartSeason(1);
            return lab;
        }

        static TrailSnow Equipped(SnowLab lab, double east = 500, int level = 1, SnowTarget target = SnowTarget.Standard, CarePriority priority = CarePriority.Normal)
        {
            var trail = lab.Snow.Of(lab.Trail(east).Id);
            lab.Mountain.Snowmaking.Put(trail, All(trail), level);
            trail.Care.Target = target;
            trail.Care.Snowmaking = priority;
            trail.Care.Grooming = GroomingPolicy.Never;
            return trail;
        }

        static List<int> All(TrailSnow trail) => trail.Segments.Select(s => s.Index).ToList();

        static double MadeOn(TrailSnow trail) => trail.Segments.Sum(s => trail[s.Index].MadeCm * s.AreaSquareMeters / 100.0);

        // 10.5 Snow guns

        [Test]
        public void GunsRunFullyInFrost_LessOnADayThatThaws_AndNotWithoutFrost_WhereTheyStand()
        {
            var guns = Lab().Mountain.Snowmaking;
            foreach (var (min, max, output) in new[] { (-9.0, -0.1, 1.0), (-9.0, 0.0, 0.7), (-3.0, 6.0, 0.7), (0.0, 6.0, 0.7), (0.1, 6.0, 0.0) })
                Assert.AreEqual(output, guns.OutputAt(min, max, 0.0), min + " to " + max);
            Assert.AreEqual(0.0, guns.OutputAt(1.0, 5.0, 100.0), "0.65 °C colder is not enough");
            Assert.AreEqual(0.7, guns.OutputAt(1.0, 5.0, 200.0), "it freezes 200 m higher");
            Assert.AreEqual(1.0, guns.OutputAt(-5.0, 1.0, 200.0));

            // The same day on one trail: snow on its upper stretches only.
            var lab = Lab(_ => new DayWeather(1, 2), waterFor: 50);
            var trail = Equipped(lab);
            lab.Mountain.RunTo(33.0);
            var made = trail.Segments.Where(s => trail[s.Index].MadeCm > 0.0).ToList();
            Assert.That(made.Count, Is.InRange(1, trail.Segments.Count - 1));
            foreach (var s in made) Assert.LessOrEqual(1.0 - 0.0065 * (s.ElevationMeters - 300.0), 0.0);
        }

        [Test]
        public void HigherLevels_MakeMore_AndACubicMeterCostsLess()
        {
            foreach (var (level, output, unitCost) in new[] { (1, 1.0, 1.0), (2, 1.6, 0.85), (3, 2.3, 0.7) })
            {
                var lab = Lab(waterFor: 50);
                var trail = Equipped(lab, level: level, target: SnowTarget.Maximum);
                lab.Mountain.RunTo(10.0);
                double full = 10.0 * trail.Segments.Sum(s => s.LengthMeters) / 100.0 * output;
                Assert.AreEqual(full, MadeOn(trail), full * 1e-6);
                Assert.AreEqual(full * 70.0 * unitCost, lab.Mountain.Snowmaking.Bills[trail.Trail.Id].Cents(S), 1e-3, "electricity, water, maintenance and labour together");
            }
        }

        [Test]
        public void TheyStopAtTheTarget()
        {
            foreach (var (target, cm) in new[] { (SnowTarget.Off, 0.0), (SnowTarget.Maintenance, 30.0), (SnowTarget.Standard, 50.0), (SnowTarget.Maximum, 80.0), (SnowTarget.Custom, 64.0) })
            {
                var lab = Lab(waterFor: 50);
                var trail = Equipped(lab, level: 3, target: target);
                trail.Care.CustomCm = 64.0;
                trail.Put(3, new SnowPack { NaturalCm = 100 });
                lab.Days(12);
                foreach (var s in trail.Segments) Assert.AreEqual(s.Index == 3 ? 100.0 : cm, trail[s.Index].DepthCm, 0.6, target + ", stretch " + s.Index);
                Assert.AreEqual(0.0, trail[3].MadeCm, 1e-9, "there is enough");
                double made = lab.Mountain.Snowmaking.MadeCubicMeters;
                lab.Days(1);
                Assert.Less(lab.Mountain.Snowmaking.MadeCubicMeters - made, 0.02 * trail.AreaSquareMeters, "only what wears off");
            }
        }

        [Test]
        public void OnATrailWithGuests_TheyWaitForTheEvening_OnAClosedOneTheyRunAllDay()
        {
            var lab = Lab(waterFor: 50);
            var (open, closed) = (Equipped(lab, 400), Equipped(lab, 600));
            foreach (var s in open.Segments) open.Put(s.Index, new SnowPack { NaturalCm = 20 });
            closed.Care.Closed = true;
            lab.Mountain.Assess();
            lab.Mountain.GuestsHere = true;
            lab.Mountain.RunTo(16.0);
            Assert.AreEqual(0.0, MadeOn(open));
            Assert.Greater(MadeOn(closed), 0.0);
            Assert.IsTrue(lab.Mountain.Snowmakers.All(g => g.IsRunning == (g.TrailId == closed.Trail.Id)));
            lab.Mountain.RunTo(17.0);
            Assert.Greater(MadeOn(open), 0.0);
            lab.Mountain.GuestsHere = false;
            lab.Mountain.RunTo(33.0);
            double night = MadeOn(open);
            lab.Mountain.RunTo(35.0);
            Assert.Greater(MadeOn(open), night, "nobody came today: it is like a night");
        }

        [Test]
        public void ThoseWithPriority_ComeFirst_WhenWaterOrMoneyIsShort()
        {
            foreach (bool water in new[] { true, false })
            {
                var lab = Lab(limitDollars: water ? 1_000_000 : 400, waterFor: water ? 0.4 : 50);
                var (low, normal, high) = (Equipped(lab, 300, priority: CarePriority.Low), Equipped(lab, 500), Equipped(lab, 700, priority: CarePriority.High));
                lab.Mountain.RunTo(16.0);
                Assert.AreEqual(7 * lab.Mountain.Snowmaking.FullOutput(high, 0) * 12, MadeOn(high), 1.0, "all it could");
                Assert.Greater(MadeOn(high), MadeOn(normal));
                Assert.GreaterOrEqual(MadeOn(normal), MadeOn(low));
                Assert.AreEqual(water ? SnowmakingLimit.Water : SnowmakingLimit.Budget, lab.Mountain.Snowmaking.Limit);
            }
        }

        [Test]
        public void NoDayCostsMoreThanItsLimit_NorMoreThanThereIsCash()
        {
            var lab = Lab(limitDollars: 300, waterFor: 50);
            var trail = Equipped(lab, level: 2, target: SnowTarget.Maximum);
            lab.Mountain.RunTo(16.0);
            Assert.AreEqual(300_00.0, lab.Mountain.Snowmaking.SpentCents, 0.01);
            lab.Mountain.RunTo(40.0);
            Assert.AreEqual(600_00.0, lab.Mountain.Snowmaking.Bills[trail.Trail.Id].Cents(S), 0.02, "a new day, a new limit");
            Assert.IsTrue(lab.Mountain.Night.LimitedHours[(int)SnowmakingLimit.Budget] > 0);

            var poor = new SnowLab(cash: 100);
            poor.Mountain.Snowmaking.DailyLimitDollars = 5_000;
            trail = Equipped(poor);
            poor.Days(3);
            Assert.AreEqual(100_00.0, poor.Mountain.Snowmaking.Bills[trail.Trail.Id].Cents(S), 0.01, "guns do not run on credit");
            Assert.AreEqual(SnowmakingLimit.Cash, poor.Mountain.Snowmaking.Limit);
            poor.Mountain.Pay("night", 0.0);
            Assert.AreEqual(0, poor.Funds.Balance);
        }

        [Test]
        public void WhatWasMade_IsPaidOnce_ToTheDollar_UnderSnowmaking()
        {
            var lab = Lab(limitDollars: 777, waterFor: 50);
            var (a, b) = (Equipped(lab, 400), Equipped(lab, 600, level: 3));
            double made = 0.0;
            for (int day = 1; day <= 5; day++)
            {
                lab.Mountain.RunTo(lab.Mountain.OpeningOf(day) + 0.5);
                made = lab.Mountain.Snowmaking.Bills.Values.Sum(bill => bill.Cents(S)) / 100.0;
                lab.Mountain.Pay("night", 0.0);
                lab.Mountain.Pay("night", 0.0); // paid already
                Assert.Less(lab.Mountain.Snowmaking.Bills.Values.Sum(bill => bill.Cents(S)), 200.0, "cents stay on the bill");
                lab.Funds.Ledger.StartDay(day + 1);
            }

            var entries = lab.Funds.Entries;
            Assert.Greater(entries.Count, 5);
            Assert.IsTrue(entries.All(e => e.Category == LedgerCategory.Snowmaking && e.Source.Kind == LedgerSourceKind.Trail && e.Cents % 100 == 0));
            Assert.AreEqual(new[] { a.Trail.Id, b.Trail.Id }, entries.Select(e => e.Source.Id).Distinct().OrderBy(id => id));
            StringAssert.Contains("electricity", entries[0].Description);
            Assert.IsNull(lab.Funds.Ledger.Check());
            var report = FinancialReport.Of(lab.Funds.Ledger, 1, 5);
            Assert.AreEqual(report.Of(LedgerCategory.Snowmaking), report.Segments[0].ExpenseCents, "part of the skiing");
        }

        [Test]
        public void GunsCostByTheMeter_AndABetterOneOnlyTheDifference()
        {
            var lab = Lab();
            var trail = lab.Snow.Of(lab.Trail().Id);
            var guns = lab.Mountain.Snowmaking;
            double meters = trail.Segments.Sum(s => s.LengthMeters);
            Assert.AreEqual(meters / 100.0 * 5_000, guns.Quote(trail, All(trail), 1), 1.0);
            var upper = All(trail).Take(6).ToList();
            long half = guns.Quote(trail, upper, 1), before = lab.Funds.Balance;
            Assert.IsTrue(guns.Install(trail, upper, 1, lab.Funds));
            Assert.AreEqual(before - half, lab.Funds.Balance);
            Assert.AreEqual(new[] { 1, 1, 1, 1, 1, 1, 0, 0, 0, 0, 0, 0 }, trail.Care.Guns);
            Assert.IsFalse(guns.Install(trail, upper, 1, lab.Funds), "they stand already");
            Assert.AreEqual(meters / 200.0 * (4_000 + 9_000), guns.Quote(trail, All(trail), 2), 2.0, "half of them are only exchanged");
            Assert.IsTrue(guns.Install(trail, All(trail), 2, lab.Funds));
            Assert.AreEqual(new[] { LedgerCategory.Construction, LedgerCategory.Upgrades }, lab.Funds.Entries.Select(e => e.Category));
            Assert.AreEqual(12, lab.Mountain.Snowmakers.Count);
            Assert.AreEqual(12, lab.Mountain.Snowmakers.Select(g => g.Id).Distinct().Count());
            Assert.IsTrue(lab.Mountain.SegmentsOf(trail.Trail.Id).All(s => s.HasSnowmaking));

            var poor = new SnowLab(cash: 1_000);
            trail = poor.Snow.Of(poor.Trail().Id);
            Assert.IsFalse(poor.Mountain.Snowmaking.Install(trail, All(trail), 1, poor.Funds));
            Assert.IsFalse(trail.Care.HasGuns);
            Assert.AreEqual(0, poor.Funds.Entries.Count);
        }

        [Test]
        public void AnEstimate_TellsWhatComesTrue_WhileTheWeatherHolds()
        {
            var lab = Lab(limitDollars: 900);
            Equipped(lab, 400, priority: CarePriority.High);
            Equipped(lab, 600, level: 2);
            lab.Mountain.RunTo(16.0);
            var guns = lab.Mountain.Snowmaking;
            double made = guns.MadeCubicMeters, water = guns.UsedWaterCubicMeters;
            var parts = new Dictionary<int, SnowBill>();
            var told = lab.Mountain.SnowmakingAhead(_ => (-12, -6), parts);
            Assert.AreEqual(told.CubicMeters, parts.Values.Sum(p => p.CubicMeters), 1e-6);
            lab.Mountain.GuestsHere = true;
            lab.Mountain.RunTo(40.0);
            Assert.AreEqual(told.CubicMeters, guns.MadeCubicMeters - made, told.CubicMeters * 0.02);
            Assert.AreEqual(told.WaterCubicMeters, guns.UsedWaterCubicMeters - water, told.WaterCubicMeters * 0.02);
            Assert.AreEqual(told.Cents, guns.SpentCents, told.Cents * 0.02);
            Assert.AreEqual(SnowmakingLimit.Budget, told.Limit);
            told = lab.Mountain.SnowmakingAhead(_ => (3, 8));
            Assert.AreEqual((SnowmakingLimit.Warm, 0.0), (told.Limit, told.CubicMeters));
        }

        // 10.6 The reservoir

        [Test]
        public void EveryDropIsAccountedFor_AndTheReservoirNeverRunsBelowEmpty()
        {
            var lab = Lab();
            var trails = new[] { Equipped(lab, 300, 3, SnowTarget.Maximum), Equipped(lab, 500, 3, SnowTarget.Maximum), Equipped(lab, 700, 3, SnowTarget.Maximum) };
            var guns = lab.Mountain.Snowmaking;
            Assert.AreEqual(1_000.0, guns.WaterCubicMeters, "full at the start");
            for (int hour = 10; hour <= 9 + 24 * 15; hour++)
            {
                double before = guns.WaterCubicMeters, used = guns.UsedWaterCubicMeters;
                lab.Mountain.RunTo(hour);
                Assert.GreaterOrEqual(guns.WaterCubicMeters, 0.0);
                Assert.LessOrEqual(guns.WaterCubicMeters, 1_000.0);
                Assert.AreEqual(Math.Min(1_000.0, before + 300.0 / 24.0) - (guns.UsedWaterCubicMeters - used), guns.WaterCubicMeters, 1e-6, "hour " + hour);
            }

            Assert.AreEqual(SnowmakingLimit.Water, guns.Limit);
            Assert.AreEqual(1_000.0 + 300.0 * 15, guns.UsedWaterCubicMeters, 60.0, "what there was and what ran in");
            Assert.AreEqual(guns.UsedWaterCubicMeters, trails.Sum(t => t.WaterCubicMeters(lab.Snow.Settings)) + lab.Snow.MeltedCubicMeters, 0.5, "all of it lies on the trails");
        }

        [Test]
        public void ALargerReservoir_HoldsAndTakesInMore_ForItsPrice()
        {
            var lab = Lab();
            var guns = lab.Mountain.Snowmaking;
            Assert.AreEqual(("Small", 1_000.0, 300.0), (guns.Size.Name, guns.Size.CubicMeters, guns.Size.RefillPerDay));
            Assert.IsTrue(guns.Enlarge(lab.Funds));
            Assert.AreEqual(("Medium", 3_000.0, 800.0), (guns.Size.Name, guns.Size.CubicMeters, guns.Size.RefillPerDay));
            Assert.AreEqual(1_000.0, guns.WaterCubicMeters, "the new part is still empty");
            lab.Mountain.RunTo(33.0);
            Assert.AreEqual(1_800.0, guns.WaterCubicMeters, 1e-6);
            Assert.IsTrue(guns.Enlarge(lab.Funds));
            Assert.AreEqual((8_000.0, 2_000.0), (guns.Size.CubicMeters, guns.Size.RefillPerDay));
            Assert.IsFalse(guns.Enlarge(lab.Funds), "there is no larger one");
            Assert.AreEqual(1_000_000 - 60_000 - 150_000, lab.Funds.Balance);
            Assert.IsTrue(lab.Funds.Entries.All(e => e.Category == LedgerCategory.Upgrades && e.Source.Kind == LedgerSourceKind.Reservoir));

            var poor = new SnowLab(cash: 59_999);
            Assert.IsFalse(poor.Mountain.Snowmaking.Enlarge(poor.Funds));
            Assert.AreEqual(0, poor.Mountain.Snowmaking.ReservoirLevel);
        }

        [Test]
        public void TheSameNights_ComeToTheSame_HoweverTimeIsCut()
        {
            DayWeather Changing(int day) => new DayWeather(-7 + (day + 30) % 9, 1 + (day + 30) % 9, snowCm: day % 5 == 0 ? 8 : 0);
            var labs = new[] { new SnowLab(Changing), new SnowLab(Changing) };
            foreach (var lab in labs)
            {
                Equipped(lab, 400, priority: CarePriority.High);
                Equipped(lab, 600, level: 2);
                lab.Mountain.StartSeason(1);
            }

            labs[0].Days(20);
            for (int i = 1; i <= 20 * 24 * 60; i++) labs[1].Mountain.RunTo(labs[1].Mountain.OpeningOf(1) + i / 60.0);
            var (a, b) = (labs[0].Mountain, labs[1].Mountain);
            Assert.Greater(a.Snowmaking.MadeCubicMeters, 100.0);
            Assert.AreEqual((a.Snowmaking.MadeCubicMeters, a.Snowmaking.WaterCubicMeters, a.Snowmaking.SpentCents), (b.Snowmaking.MadeCubicMeters, b.Snowmaking.WaterCubicMeters, b.Snowmaking.SpentCents));
            foreach (var trail in a.Snow.Trails)
                foreach (var s in trail.Segments) Assert.AreEqual(trail[s.Index], b.Snow.Of(trail.Trail.Id)[s.Index]);
        }
    }
}
