using System.Collections.Generic;
using System.Linq;
using ChairliftCo.Core.Buildings;
using ChairliftCo.Core.Economy;
using ChairliftCo.Core.Guests;
using ChairliftCo.Core.Lifts;
using ChairliftCo.Core.Seasons;
using ChairliftCo.Runtime.Demo;
using ChairliftCo.Runtime.Simulation;
using NUnit.Framework;

namespace ChairliftCo.Tests.EditMode
{
    /// <summary>
    /// Step 8.3 on the starting resort: days open and close one by one, the price posted in the morning is what every day guest
    /// pays, once, and it decides how many come; each day starts clean and nothing is lost between two of them.
    /// </summary>
    public sealed class ResortBusinessTests
    {
        DemoResortFixture _resort;

        [TearDown]
        public void TearDown()
        {
            _resort?.Dispose();
            _resort = null;
        }

        ResortBusiness Start()
        {
            _resort?.Dispose();
            _resort = new DemoResortFixture(guests: 0, timed: true, restaurants: true, layout: ResortLayout.Starter);
            return _resort.NewBusiness();
        }

        [Test]
        public void TwoDays_ChargeThePostedPriceOnce_AndEachStartsClean()
        {
            var business = Start();
            var traffic = _resort.Traffic;
            Assert.AreEqual((DayPhase.Planning, 1), (business.Phase, business.Day));
            traffic.AdvanceTicks(3000);
            Assert.AreEqual(0.0, traffic.LiftSeconds, "time stands still while planning");
            Assert.IsFalse(business.CloseDay(), "no day to close");

            Assert.AreEqual(90, business.SetTicketPrice(90));
            Assert.AreEqual(220, business.SetTicketPrice(9_999));
            Assert.AreEqual(0, business.SetTicketPrice(-5));
            business.SetTicketPrice(90);
            var forecast = business.Forecast();
            Assert.AreEqual((1, 3, 2), (forecast.Offer.Lifts, forecast.Offer.Runs, forecast.Offer.Difficulties));
            Assert.IsTrue(business.OpenDay());
            Assert.IsFalse(business.OpenDay(), "a day opens once");
            Assert.AreEqual(forecast.Expected, business.TodaysForecast.Expected, 1e-9);

            // A new price during the day is for tomorrow.
            traffic.AdvanceTicks(18_000);
            business.SetTicketPrice(60);
            Assert.AreEqual((0L, 50L), (business.SetParkingFee(-1), business.SetParkingFee(99)));
            Assert.AreEqual((6L, 35L, 24L), (business.SetParkingFee(6), business.SetRentalPrice(35), business.SetMealPrice(24)));
            Assert.AreEqual((90L, 60L), (business.Posted.TicketDollars, business.Prices.TicketDollars));
            Assert.IsFalse(business.CloseDay(), "guests are still here");
            var first = business.RunDay();
            Assert.AreEqual((DayPhase.Planning, 2, 1), (business.Phase, business.Day, business.Days.Count));
            CheckDay(first, 90);
            Assert.AreEqual(first.Reputation, business.Reputation.Score);
            var firstGuests = _resort.Guests.Roster.Guests.Select(g => (g.Profile, g.Budget, g.ArrivalSeconds)).ToList();

            // Step 8.7: a larger lodge from the second day on, for its price and a higher daily cost.
            var lodge = _resort.Facilities.Plan.Sites.First();
            var quote = _resort.Facilities.UpgradeOf(lodge);
            long cash = _resort.Funds.Balance;
            Assert.IsTrue(_resort.Facilities.TryUpgrade(lodge), _resort.Facilities.LastMessage);
            Assert.AreEqual(quote.CostDollars, cash - _resort.Funds.Balance);
            Assert.AreEqual(quote.CapacityNext.RentalSets, traffic.Rentals.Of(lodge.Id).Sets);

            var second = business.RunDay();
            CheckDay(second, 60);
            Assert.Greater(second.Visitors.Visitors, first.Visitors.Visitors, "a lower price brings more");
            CollectionAssert.AreNotEqual(firstGuests, _resort.Guests.Roster.Guests.Take(firstGuests.Count).Select(g => (g.Profile, g.Budget, g.ArrivalSeconds)).ToList(), "other guests");
            Assert.IsNull(_resort.Funds.Ledger.Check());
            Assert.AreEqual(0, _resort.Funds.Ledger.DuplicatesRefused);
            Assert.AreEqual(3, business.Day);
            CheckReports(business, first, second);
        }

        /// <summary>Step 8.9: the accounts of the days, of both together and of the day being planned, and the reasons given.</summary>
        void CheckReports(ResortBusiness business, BusinessDay first, BusinessDay second)
        {
            var ledger = _resort.Funds.Ledger;
            foreach (var day in business.Days) Assert.IsNull(day.Report.Check());
            Assert.AreEqual(ledger.OpeningCents, first.Report.OpeningCashCents);
            Assert.AreEqual(first.Report.ClosingCashCents, second.Report.OpeningCashCents);
            Assert.AreEqual((0L, 30_000_00L), (first.Report.CapitalCents, second.Report.CapitalCents), "the lodge was enlarged while planning the second day");
            Assert.AreEqual(ledger.ProfitCents, first.Report.OperatingProfitCents + second.Report.OperatingProfitCents);
            foreach (var period in new[] { ReportPeriod.Week, ReportPeriod.Month, ReportPeriod.Season, ReportPeriod.All })
            {
                var r = business.Report(period);
                Assert.AreEqual((1, 2, ledger.CashCents, ledger.ProfitCents), (r.FromDay, r.ToDay, r.ClosingCashCents, r.NetResultCents), period.ToString());
            }

            Assert.AreEqual(second.Report.NetCashCents, business.Report(ReportPeriod.LastDay).NetCashCents);
            var today = business.Report(ReportPeriod.Today);
            Assert.AreEqual((3, 0L, ledger.CashCents), (today.FromDay, today.NetCashCents, today.OpeningCashCents));

            // At the break-even number of guests, each leaving as much as today's did, the day's costs are just covered.
            foreach (var day in business.Days)
            {
                int needed = DayReview.BreakEvenGuests(day);
                long each = DayReview.PerGuestCents(day), costs = DayReview.FixedCents(day.Report);
                Assert.GreaterOrEqual(needed * each, costs);
                Assert.Less((needed - 1) * each, costs);
                Assert.AreEqual(day.Report.OperatingProfitCents > 0, day.Visitors.Admitted >= needed, "a profit needs that many");
            }

            var panel = _resort.View.gameObject.AddComponent<ChairliftCo.Runtime.Inspection.BusinessPanel>();
            panel.Business = business;
            var why = panel.WhyLines();
            foreach (string line in why) TestContext.WriteLine("  " + line);
            StringAssert.StartsWith("Day 2 made $", why[0]);
            StringAssert.Contains("against day 1", why[1]);
            Assert.IsTrue(why.Any(l => l.StartsWith("You invested $30,000")));
            foreach (var row in panel.ReportRows(second.Report)) TestContext.WriteLine("  " + row);
            Assert.AreEqual(ChairliftCo.Runtime.Inspection.BusinessPanel.HistoryHeads.Length, ChairliftCo.Runtime.Inspection.BusinessPanel.HistoryCells(first).Length);
            TestContext.WriteLine(string.Join(" | ", ChairliftCo.Runtime.Inspection.BusinessPanel.HistoryCells(second)));
        }

        /// <summary>A finished day: everyone accounted for, gone, and every ticket charged once at the day's price.</summary>
        void CheckDay(BusinessDay day, long price)
        {
            var traffic = _resort.Traffic;
            var ledger = _resort.Funds.Ledger;
            var roster = _resort.Guests.Roster;
            TestContext.WriteLine(day.ToString());
            Assert.AreEqual(price, day.Prices.TicketDollars);
            Assert.AreEqual(roster.Count, day.Visitors.Visitors);
            Assert.AreEqual(roster.Count, roster.CountIn(GuestState.Departed), "everyone went home");
            Assert.AreEqual(roster.Count, traffic.Departures.Count);
            Assert.AreEqual(day.Visitors.Visitors, day.Visitors.Admitted + day.Visitors.LostTotal);
            Assert.Greater(day.Visitors.Admitted, 60);

            var tickets = ledger.Entries.Where(e => e.Day == day.Day && e.Category == LedgerCategory.Tickets).ToList();
            Assert.AreEqual(day.Visitors.DayTickets, tickets.Count, "one charge for each ticket issued");
            Assert.IsTrue(tickets.All(e => e.Cents == Money.Cents(price)), "at the posted price");
            Assert.AreEqual(traffic.TicketWindows.PassesScanned, day.Visitors.PassVisits);
            Assert.AreEqual(traffic.TicketWindows.Records.Count, day.Visitors.Admitted);

            // Step 8.4: passes sold that morning are cash, a day of each is earned, and holders pay for everything but admission.
            var passSales = ledger.Entries.Where(e => e.Day == day.Day && e.Category == LedgerCategory.PassSales).ToList();
            Assert.AreEqual(day.PassesSold, passSales.Count);
            Assert.AreEqual(1, ledger.Entries.Count(e => e.Day == day.Day && e.Category == LedgerCategory.PassRevenue), "earned once a day");
            var holders = new HashSet<int>(roster.Guests.Where(g => g.Admission == GuestAdmission.SeasonPass).Select(g => g.Id));
            Assert.LessOrEqual(holders.Count, day.Passholders);
            Assert.AreEqual(0, traffic.CompletedServices.Count(c => c.Kind == ServiceKind.DayTicket && holders.Contains(c.GuestId)), "no passholder buys a ticket");
            Assert.AreEqual(0L, traffic.CompletedServices.Where(c => c.Kind == ServiceKind.PassScan && holders.Contains(c.GuestId)).Sum(c => c.Dollars));
            Assert.Greater(traffic.CompletedServices.Where(c => c.Kind == ServiceKind.Meal && holders.Contains(c.GuestId)).Sum(c => c.Dollars), 0L, "but they pay for lunch");

            // Only this day in the figures, nothing left over.
            Assert.AreEqual((0, 0, 0), (traffic.Parking.Used, traffic.Rentals.Out, traffic.Restaurants.InUse));
            Assert.AreEqual(traffic.Rentals.RentedToday, traffic.Rentals.Returned);
            Assert.AreEqual(traffic.Restaurants.Prepared, traffic.Restaurants.Sold + traffic.Restaurants.Wasted);

            // Step 8.5: the day's food is bought once, and all of it is eaten or wasted by the evening.
            long Posted(LedgerCategory category) => ledger.Entries.Where(e => e.Day == day.Day && e.Category == category).Sum(e => e.Cents);
            long meal = Money.Cents(_resort.Funds.Settings.IngredientDollars);
            Assert.AreEqual(traffic.Restaurants.Prepared * meal, Posted(LedgerCategory.FoodPurchase));
            Assert.AreEqual(traffic.Restaurants.Sold * meal, Posted(LedgerCategory.Ingredients));
            Assert.AreEqual(traffic.Restaurants.Wasted * meal, Posted(LedgerCategory.FoodWaste));
            Assert.AreEqual(0, ledger.FoodStockCents);
            Assert.AreEqual(traffic.Restaurants.Sold * Money.Cents(day.Prices.MealDollars), Posted(LedgerCategory.Food));
            Assert.AreEqual(traffic.Restaurants.Sold, day.Visitors.Meals);

            // Step 8.6: every car and every set paid for once at the day's price, every set tuned once when it came back.
            Assert.AreEqual(traffic.Parking.ParkedToday * Money.Cents(day.Prices.ParkingDollars), Posted(LedgerCategory.Parking));
            Assert.AreEqual(traffic.Rentals.RentedToday * Money.Cents(day.Prices.RentalDollars), Posted(LedgerCategory.Rentals));
            Assert.AreEqual(traffic.Rentals.RentedToday, ledger.Entries.Count(e => e.Day == day.Day && e.Category == LedgerCategory.Rentals));
            Assert.AreEqual(traffic.Rentals.Returned * Money.Cents(_resort.Funds.Settings.RentalUpkeepDollars), Posted(LedgerCategory.RentalMaintenance));
            Assert.AreEqual(day.Prices.ParkingDollars > 0 ? traffic.Parking.ParkedToday : 0, traffic.CompletedServices.Count(c => c.Kind == ServiceKind.Parking));

            // Step 8.7: each building's day charged once, at its size.
            Assert.AreEqual(Money.Cents(_resort.Facilities.Plan.Sites.Sum(s => _resort.Facilities.DayCostOf(s).Open)), Posted(LedgerCategory.FacilityOperations));
            Assert.AreEqual(_resort.Facilities.Plan.Count, ledger.Entries.Count(e => e.Day == day.Day && e.Category == LedgerCategory.FacilityOperations));

            // Step 8.8: fixed costs whatever happened, running costs by use, wear only of what the player paid for.
            var lifts = _resort.Lifts.Lifts.Lifts;
            var trails = _resort.Trails.Network.Trails;
            Assert.AreEqual(Money.Cents(lifts.Sum(l => l.Quote.DailyUpkeep)), Posted(LedgerCategory.LiftMaintenance));
            Assert.AreEqual(Money.Cents(lifts.Sum(l => (long)System.Math.Round(l.Operation.RunningSeconds / 3600.0 * l.Quote.HourlyRunning))), Posted(LedgerCategory.LiftEnergy));
            Assert.AreEqual(Money.Cents(trails.Sum(t => t.Quote.DailyMaintenance)), Posted(LedgerCategory.TrailMaintenance));
            Assert.AreEqual(Money.Cents(trails.Sum(t => t.Quote.NightlyGrooming)), Posted(LedgerCategory.Grooming), "all three trails were open");
            Assert.AreEqual(Money.Cents(_resort.Funds.Settings.OverheadDollars), Posted(LedgerCategory.Overhead));
            Assert.AreEqual(day.Day == 1 ? 0 : 30_000_00 / 900, Posted(LedgerCategory.Depreciation), "the larger lodge wears; what was inherited does not");
            foreach (var category in System.Enum.GetValues(typeof(LedgerCategory)).Cast<LedgerCategory>().Where(c => LedgerCategories.Section(c) == LedgerSection.OperatingExpense))
                TestContext.WriteLine("  " + LedgerCategories.Name(category) + " " + Money.Format(Posted(category)));
            Assert.That(traffic.LiftSeconds, Is.InRange(traffic.Day.CloseSeconds, traffic.Day.NightSeconds));
            Assert.IsTrue(ledger.Entries.Where(e => e.Day == day.Day).All(e => e.Seconds >= 0.0 && e.Seconds <= traffic.LiftSeconds + 0.1));
            foreach (var lift in _resort.Lifts.Lifts.Lifts)
            {
                Assert.AreEqual((0, 0), (lift.Operation.RidersAboard, lift.Operation.Queue.Count));
                Assert.AreEqual(lift.Operation.TotalBoarded, lift.Operation.TotalUnloaded);
                Assert.AreEqual(traffic.LiftSeconds, lift.Operation.RunningSeconds, 1e-6, "ran all day");
            }
        }

        [Test]
        public void TheSameDay_ComesOutTheSame_InBigStepsOrSmall()
        {
            string Run(long step)
            {
                var business = Start();
                business.OpenDay();
                // Two hours in big or small steps, then the rest alike: the split must not show.
                for (long done = 0; done < 72_000; done += step) _resort.Traffic.AdvanceTicks(step);
                business.RunDay(step == 3_000 ? 5_000 : 3_000);
                return string.Join("\n", _resort.Funds.Entries.Select(e => e.Key + " " + e.Cents + " " + e.Seconds.ToString("R"))) + "\n" + business.LastDay + " " + _resort.Traffic.LiftSeconds.ToString("R");
            }

            string big = Run(3_000);
            Assert.AreEqual(big, Run(450));
        }

        [Test]
        public void ALiftLeftStopped_DoesNotHoldTheDay_NightStaffBringEveryoneHome()
        {
            var business = Start();
            business.OpenDay();
            var traffic = _resort.Traffic;
            var lift = _resort.Lifts.Lifts.Lifts.Single();
            while (lift.Operation.RidersAboard == 0) traffic.AdvanceTicks(100);
            Assert.IsTrue(lift.Operation.Stop());
            int aboard = lift.Operation.RidersAboard;
            var day = business.RunDay();
            TestContext.WriteLine(day.ToString());
            Assert.GreaterOrEqual(day.Visitors.Recovered, aboard);
            Assert.AreEqual(traffic.Day.NightSeconds, traffic.LiftSeconds, 0.11, "at night");
            Assert.AreEqual(_resort.Guests.Roster.Count, _resort.Guests.Roster.CountIn(GuestState.Departed));
            Assert.AreEqual((0, 0, 0, 0), (lift.Operation.RidersAboard, traffic.Rentals.Out, traffic.Parking.Used, traffic.TicketWindows.Waiting));
            Assert.Less(business.Reputation.Score, 75.0, "nobody liked it");

            // With no lift running nobody comes at all; the resort still opens, closes and goes on.
            lift.Operation.Resume();
            lift.Operation.Close();
            Assert.AreEqual(LiftState.Closed, lift.Operation.State);
            Assert.AreEqual(0, business.RunDay().Visitors.Visitors);
            // Step 8.8: with the lift closed all day nothing runs and nothing is groomed, but the upkeep is owed all the same.
            long Posted(LedgerCategory category) => _resort.Funds.Ledger.Entries.Where(e => e.Day == business.LastDay.Day && e.Category == category).Sum(e => e.Cents);
            Assert.AreEqual((0L, 0L), (Posted(LedgerCategory.LiftEnergy), Posted(LedgerCategory.Grooming)));
            Assert.AreEqual(Money.Cents(lift.Quote.DailyUpkeep), Posted(LedgerCategory.LiftMaintenance));
            Assert.Greater(Posted(LedgerCategory.TrailMaintenance), 0);
            lift.Operation.Open();
            Assert.Greater(business.Forecast().Expected, 20.0);
            Assert.IsNull(_resort.Funds.Ledger.Check());
        }

        /// <summary>Step 9.5: the date decides how many set out, and the forecast for a day to come says so beforehand.</summary>
        [Test]
        public void TheCalendar_DecidesHowManySetOut()
        {
            var economy = new EconomySettings();
            economy.Region.Season = new SeasonSettings { FirstYear = 2026, Opens = DateRule.On(1, 11), Closes = DateRule.On(1, 20) }; // from a Sunday; MLK Weekend is the 17th to the 19th
            economy.Region.Market = new RegionalMarket { StartingDemand = 40, MatureDemand = 240, DailyCap = 480 }; // a small region, so that days are short
            _resort = new DemoResortFixture(guests: 0, timed: true, restaurants: true, layout: ResortLayout.Starter, funds: new Funds(50_000, false, economy));
            var business = _resort.NewBusiness(ordinary: false);
            business.FixedWeather = _ => ChairliftCo.Core.Weather.DayWeather.Calm; // the date alone is looked at here
            CollectionAssert.AreEqual(new[] { 1.50, 0.90, 0.65, 0.75, 0.80, 1.15, 2.20, 2.20, 2.20, 0.65 }, Enumerable.Range(1, 10).Select(d => business.ForecastFor(d).Modifiers.Calendar));
            Assert.AreEqual((1.0, "Sunday", "MLK Weekend"), (business.Forecast().Modifiers.Weather, business.BusyDay(1).Name, business.BusyDay(7).Name));
            Assert.AreEqual(1.5 * 40.0, business.Forecast().Total, 1e-6);
            double ahead = business.ExpectedOn(8).Factor; // a week away even calm weather is not certain
            Assert.AreEqual(ahead, business.ForecastFor(8).Modifiers.Weather);
            Assert.AreEqual(1.0, ahead, 0.15);
            Assert.AreEqual(2.2 * 40.0 * ahead, business.ForecastFor(8).Expected + 2.2 * ahead * business.ForecastFor(8).PassBaseline, 1e-6);

            foreach (double factor in new[] { 1.50, 0.90, 0.65 })
            {
                var expected = business.Forecast();
                Assert.AreEqual(factor, expected.Modifiers.Calendar);
                Assert.IsTrue(business.OpenDay());
                Assert.AreEqual(business.Day + 1, business.PlannedDay);
                Assert.AreEqual(business.BusyDay(business.Day + 1).Factor, business.Forecast().Modifiers.Calendar, "from the morning on the forecast is for tomorrow");
                var day = business.RunDay();
                Assert.AreEqual(expected.Total, day.Visitors.Visitors, 0.05 * expected.Total + 2.0, day.Describe());
                Assert.AreEqual(factor, day.Forecast.Modifiers.Calendar);
                TestContext.WriteLine(business.Calendar.Describe(day.Day) + ": " + day.Visitors.Describe());
            }
        }

        /// <summary>Step 9.6: what is built draws more guests a fifth of the way each day; what is closed keeps them away at once.</summary>
        [Test]
        public void WhatIsBuilt_IsKnownDayByDay_AndAClosedLiftIsMissedAtOnce()
        {
            var economy = new EconomySettings();
            economy.Region.Market = new RegionalMarket { StartingDemand = 40, MatureDemand = 240, DailyCap = 480 }; // a small region, so that days are short
            using var lab = new EconomyLab(8, 1.0, 400_000, economy);
            var business = lab.Business;
            Assert.AreEqual(40.0, business.Appeal.Target, 0.5, "the inherited resort is what the region's figure stands for");
            Assert.AreEqual((40.0, 1.0), (business.Forecast().Baseline, business.OpenShare));
            lab.Build(EconomyLab.WestRidge);
            double target = business.Appeal.Target;
            Assert.Greater(target, 60.0);
            Assert.AreEqual(40.0, business.Forecast().Baseline, 1e-9, "nobody has heard of it on the day it is built");

            business.RunDay();
            Assert.AreEqual(40.0 + 0.2 * (target - 40.0), business.Forecast().Baseline, 1e-9);
            CollectionAssert.Contains(business.Appeal.ChangesSince(business.AppealAfter(0)).Select(c => c.Factor), AppealFactor.LiftNetwork);
            CollectionAssert.IsEmpty(business.Appeal.ChangesSince(business.AppealAfter(1)));

            var quad = lab.Resort.Lifts.Lifts.Lifts.Last();
            double open = business.Forecast().Baseline;
            quad.Operation.Close();
            Assert.Less(business.Forecast().Baseline, 0.8 * open, "a closed lift is missed at once");
            Assert.AreEqual(target, business.Appeal.Target, 1e-9, "but it still stands");
            quad.Operation.Open();
            Assert.AreEqual(open, business.Forecast().Baseline, 1e-9);
        }

        /// <summary>Step 9.1: a season's last evening stops the days until the player goes on; the resort goes on as it was and the old passes have run out.</summary>
        [Test]
        public void TheSeasonsEnd_StopsTheDays_AndTheNextOneGoesOn()
        {
            var business = Start();
            business.Economy.Region.Season = new SeasonSettings { Opens = DemoResortFixture.Thanksgiving, Closes = DemoResortFixture.Thanksgiving.Plus(1) };
            business.AutoContinue = true;
            business.Bank.Borrow(10_000);
            Assert.IsFalse(business.ContinueToNextSeason(), "none has ended");
            Assert.IsTrue(business.OpenDay());
            while (!_resort.Traffic.DayOver) _resort.Traffic.AdvanceTicks(3_000);
            Assert.IsTrue(business.CloseDay());
            Assert.AreEqual((DayPhase.Open, 2), (business.Phase, business.Day), "days follow by themselves within a season");
            while (!_resort.Traffic.DayOver) _resort.Traffic.AdvanceTicks(3_000);
            Assert.IsTrue(business.CloseDay());

            Assert.AreEqual((DayPhase.Planning, 3, 2), (business.Phase, business.Day, business.Season), "but not into the next one");
            var ended = business.SeasonEnded;
            Assert.AreEqual((1, 2, 1), (ended.Season, ended.Days.Count, ended.Months.Count));
            Assert.AreEqual(business.Days.Sum(d => d.Visitors.Admitted), ended.Guests);
            Assert.AreEqual(business.Days.Sum(d => d.Report.OperatingProfitCents), ended.Report.OperatingProfitCents);
            Assert.AreEqual(business.Funds.BalanceCents, ended.Report.ClosingCashCents);
            Assert.AreEqual(10_000_00, ended.DebtCents);
            Assert.AreEqual(0, business.Funds.Ledger.DeferredPassCents, "every pass is earned to the cent");
            Assert.IsFalse(business.OpenDay());

            var ledger = business.Funds.Ledger;
            var (cash, entries, fame) = (ledger.CashCents, ledger.Entries.Count, business.Reputation.Score);
            Assert.IsTrue(business.ContinueToNextSeason());
            Assert.IsNull(business.SeasonEnded);
            Assert.AreEqual((cash, entries, fame), (ledger.CashCents, ledger.Entries.Count, business.Reputation.Score), "the summer costs nothing");
            Assert.AreEqual(new System.DateTime(2027, 11, 25), business.Calendar.DateOf(business.Day));
            int before = business.Passes.Holders;
            Assert.IsTrue(business.OpenDay());
            Assert.AreEqual(business.Passes.SoldToday, business.Passes.Holders, "last winter's passes have run out");
            Assert.Less(business.Passes.Holders, before);
            Assert.IsNull(ledger.Check());
        }
    }
}
