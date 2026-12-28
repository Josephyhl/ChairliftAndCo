using System;
using System.Collections.Generic;
using System.Linq;
using ChairliftCo.Core.Economy;
using ChairliftCo.Core.Lifts;
using ChairliftCo.Core.Weather;
using ChairliftCo.Runtime.Simulation;
using NUnit.Framework;

namespace ChairliftCo.Tests.EditMode
{
    /// <summary>Whole days of the starting resort in bad weather (Step 9.8): nobody and nothing gets lost, and the books balance.</summary>
    public sealed class WeatherDayTests
    {
        static readonly DayWeather Blizzard = new DayWeather(-9, -4, 70, 0, 35, 55, 1.0);

        [Test]
        public void AStormClosesTheResort_ForADay_AndOnlyTheFixedCostsAreOwed()
        {
            using var lab = new EconomyLab(8, 1.0, 50_000);
            var business = lab.Business;
            business.FixedModifiers = null;
            business.FixedWeather = day => day == 1 ? Blizzard : DayWeather.Calm;
            Assert.AreEqual(10_000, business.Bank.Borrow(10_000));
            var forecast = business.Forecast();
            Assert.AreEqual((0.0, 0.0), (forecast.Expected, forecast.PassVisits), "nobody is expected, holiday or not");
            int holders = business.Passes.Holders;
            var day = business.RunDay();
            Assert.AreEqual((1, true, WeatherClosure.Snow, 70), (day.Day, day.Closed, day.Impact.Closure, day.Weather.SnowCm));
            Assert.AreEqual((0, 0, 0), (day.Visitors.Visitors, day.Visitors.Admitted, day.Visitors.LostTotal));
            Assert.AreEqual(DemandModel.Forecast(forecast.Offer, business.Prices, 75.0, business.Economy, new DemandModifiers(business.BusyDay(1).Factor, 1.0), baseline: 250.0).Expected, day.KeptAway, 45.0, "whoever would have come is on record");
            Assert.AreEqual(2, business.Day, "the next day can be planned");
            Assert.AreEqual(DayPhase.Planning, business.Phase);

            var r = day.Report;
            foreach (var category in new[] { LedgerCategory.Tickets, LedgerCategory.Grooming, LedgerCategory.LiftEnergy, LedgerCategory.Ingredients, LedgerCategory.FoodPurchase, LedgerCategory.FoodWaste, LedgerCategory.RentalMaintenance })
                Assert.AreEqual(0, r.Of(category), category + " needs guests or a running lift");
            foreach (var category in new[] { LedgerCategory.FacilityOperations, LedgerCategory.LiftMaintenance, LedgerCategory.TrailMaintenance, LedgerCategory.Overhead, LedgerCategory.Interest })
                Assert.Greater(r.Of(category), 0, category + " is owed whatever the weather");
            Assert.Greater(r.Of(LedgerCategory.PassRevenue), 0, "the passes earn their day");
            Assert.GreaterOrEqual(business.Passes.Holders, holders);
            Assert.IsNull(lab.Funds.Ledger.Check());
            Assert.IsTrue(DayReview.Of(day).Any(l => l.Contains("70 cm of snow")), "the evening says why");
            foreach (var lift in lab.Resort.Lifts.Lifts.Lifts) Assert.AreEqual((0.0, 0), (lift.Operation.RunningSeconds, lift.Operation.RidersAboard));
            long shut = r.Of(LedgerCategory.FacilityOperations);

            var next = business.RunDay();
            Assert.IsFalse(next.Closed);
            Assert.AreEqual((2, true, 1.60), (next.Day, next.Impact.PowderDay, next.Impact.Factor), "and the powder after it draws a crowd");
            Assert.Greater(next.Visitors.Admitted, 100);
            Assert.Less(shut, next.Report.Of(LedgerCategory.FacilityOperations), "closed buildings cost their upkeep only");
        }

        /// <summary>The starter chair stops at 65 km/h and the quad beside it at 70: one wind, two answers.</summary>
        [Test]
        public void OneWind_HoldsTheDouble_SlowsTheQuad_AndGuestsChangeOver()
        {
            using var lab = new EconomyLab(8, 0.5, 900_000);
            lab.Build(EconomyLab.SecondChair);
            var business = lab.Business;
            business.FixedWeather = _ => new DayWeather(-4, 2, windKmh: 35, gustKmh: 68, gustHour: 12.0, gustHours: 3.0);
            Assert.IsTrue(business.OpenDay());
            var traffic = lab.Resort.Traffic;
            traffic.AdvanceTicks(3 * 36_000);
            var lifts = lab.Resort.Lifts.Lifts.Lifts;
            var chair = lifts.Single(l => l.Preset == LiftPreset.Double).Operation;
            var quad = lifts.Single(l => l.Preset == LiftPreset.FixedQuad).Operation;
            Assert.AreEqual((LiftState.WindHold, LiftState.Open, LiftWindState.Reduced), (chair.State, quad.State, quad.Wind), "noon, 68 km/h");
            Assert.AreEqual(0, chair.Queue.Count, "nobody is left standing at the chair that takes nobody");
            Assert.IsFalse(traffic.AdmissionsSuspended, "the quad still runs");
            CollectionAssert.AreEqual(new[] { LiftPreset.FixedQuad }, traffic.LiftsRunning().Select(l => l.Preset).ToArray());
            Assert.AreEqual(2, traffic.LiftsInUse().Count);
            int boarded = chair.TotalBoarded;
            Assert.Greater(boarded, 0);
            while (!traffic.DayOver) traffic.AdvanceTicks(3000);
            Assert.IsTrue(business.CloseDay());
            var day = business.LastDay;
            Assert.AreEqual(day.Visitors.Visitors, day.Visitors.Admitted + day.Visitors.LostTotal, "everybody is accounted for");
            Assert.AreEqual(0, lab.Resort.Guests.Roster.Present);
            Assert.AreEqual((0, 0), (chair.RidersAboard, quad.RidersAboard));
            Assert.AreEqual(lab.Resort.Facilities.Rentals.Sets, lab.Resort.Facilities.Rentals.Available, "all gear is back");
            Assert.Greater(chair.TotalBoarded, boarded, "it went on again in the afternoon");
            Assert.Greater(day.HeldHours, 1.0);
            Assert.Greater(day.SlowHours, 1.0);
            Assert.IsNull(lab.Funds.Ledger.Check());
        }

        /// <summary>The forecast is only read (Step 9.9): days run the same whether anybody looked ahead or not, and expect the weather they have.</summary>
        [Test]
        public void LookingAhead_ChangesNothingThatComes()
        {
            string[] Days(bool look)
            {
                var economy = new EconomySettings();
                economy.Region.Market = new RegionalMarket { StartingDemand = 60, MatureDemand = 360, DailyCap = 720 }; // short days
                using var lab = new EconomyLab(13, economy: economy);
                var business = lab.Business;
                business.FixedModifiers = null;
                var said = new List<string>();
                for (int i = 0; i < 2; i++)
                {
                    for (int d = 9; look && d >= -1; d--)
                    {
                        Assert.AreEqual(d >= 1 && d <= 7, business.ExpectedOn(business.Day + d) != null);
                        if (d >= 0) business.ForecastFor(business.Day + d);
                        if (d >= 1 && d <= 7) Assert.AreEqual(business.ExpectedOn(business.Day + d).Factor, business.ForecastFor(business.Day + d).Modifiers.Weather);
                    }

                    var day = business.RunDay();
                    Assert.AreEqual(day.Impact.Factor, day.Forecast.Modifiers.Weather, "the day itself goes by what the weather is");
                    said.Add(day.Weather + " " + day.Visitors.Describe() + " " + lab.Funds.BalanceCents);
                }

                return said.ToArray();
            }

            CollectionAssert.AreEqual(Days(false), Days(true));
        }

        /// <summary>With its only lift on hold the resort lets nobody new in, says why, and the day is the same whatever the speed.</summary>
        [Test]
        public void TheOnlyLiftOnHold_SuspendsAdmissions_TheSameAtEverySpeed()
        {
            string[] Day(long step)
            {
                using var lab = new EconomyLab(8, 0.35);
                var business = lab.Business;
                business.FixedWeather = _ => new DayWeather(-4, 2, windKmh: 40, gustKmh: 75, gustHour: 10.5, gustHours: 2.0);
                Assert.IsTrue(business.OpenDay());
                var traffic = lab.Resort.Traffic;
                bool suspended = false;
                while (!traffic.DayOver)
                {
                    traffic.AdvanceTicks(step);
                    if (!traffic.AdmissionsSuspended) continue;
                    suspended = true;
                    foreach (var point in lab.Resort.Facilities.TicketWindows.Points) Assert.AreEqual(0, point.Queue.Waiting, "nobody buys a ticket for a lift that stands");
                }

                Assert.IsTrue(suspended);
                Assert.IsTrue(business.CloseDay());
                var day = business.LastDay;
                Assert.AreEqual(day.Visitors.Visitors, day.Visitors.Admitted + day.Visitors.LostTotal);
                Assert.Greater(day.Visitors.Lost.Where(l => l.Key == "every lift was on wind hold").Sum(l => l.Value), 0);
                Assert.AreEqual(lab.Resort.Facilities.Rentals.Sets, lab.Resort.Facilities.Rentals.Available, "all gear is back");
                Assert.Greater(day.Visitors.Admitted, 0, "they come again once it runs");
                Assert.IsNull(lab.Funds.Ledger.Check());
                return new[] { day.Visitors.Describe(), day.Report.OperatingProfitCents.ToString(), day.HeldHours.ToString("R"), lab.Funds.BalanceCents.ToString() };
            }

            CollectionAssert.AreEqual(Day(3000), Day(170));
        }
    }
}
