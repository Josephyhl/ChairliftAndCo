using System.Collections.Generic;
using System.Linq;
using ChairliftCo.Core.Buildings;
using ChairliftCo.Core.Demo;
using ChairliftCo.Core.Economy;
using ChairliftCo.Core.Guests;
using ChairliftCo.Core.Lifts;
using ChairliftCo.Runtime.Simulation;
using NUnit.Framework;

namespace ChairliftCo.Tests.EditMode
{
    /// <summary>
    /// The M8 acceptance gate: seven operating days in a row on the starting resort, run the way a player might: a loan, a second
    /// lift, a larger lodge, new prices, a building closed and one sold. Every day is reconciled from the services to the ledger to
    /// the reports. The controlled comparisons are in <c>M8Experiments.cs</c>.
    /// </summary>
    [Timeout(900_000)]
    public sealed class M8GateTests
    {
        /// <summary>Quiet days keep the test short and start at a loss; ordinary weeks run by name (<see cref="M8WeekOfTheGate"/>).</summary>
        [Test]
        public void SevenDays_WithALoanBuildingAndNewPrices_ReconcileToTheCent() => Week(8, 0.18, 100_000); // 45 guests a day, as many as 0.35 brought before the regional market (9.4); they do not pay the overhead of D106, so it takes more cash

        /// <summary>A lift counts for demand once guests can get to it, not when it merely stands and has a run.</summary>
        [Test]
        public void ALiftNobodyCanGetTo_DrawsNobody_UntilAWayLeadsThere()
        {
            using var lab = new EconomyLab(seed: 8, cash: 250_000);
            var traffic = lab.Resort.Traffic;
            double before = lab.Business.Appeal.Target;
            var all = EconomyLab.WestRidge;
            lab.Build(new ResortPlan("cut off", all.Lifts, all.Trails.Where(t => t.Name != "Westside").ToArray()));
            Assert.AreEqual((1, 3), (traffic.Offer().Lifts, traffic.Offer().Runs), "the quad and its runs are out of reach");
            Assert.AreEqual(before, lab.Business.Appeal.Target, 1e-9);
            Assert.AreEqual(3, traffic.OpenTrails().Count, "and nobody grooms them");

            lab.Build(new ResortPlan("the way there", new DemoLift[0], all.Trails.Where(t => t.Name == "Westside").ToArray()));
            var after = lab.Business.Forecast();
            Assert.AreEqual((2, 6), (after.Offer.Lifts, after.Offer.Runs));
            Assert.Greater(lab.Business.Appeal.Target, before * 1.5, "word of it gets around from now on (Step 9.6)");

            // With the starter chair closed there is no way there either.
            lab.Resort.Lifts.Lifts.Lifts.First().Operation.Close();
            Assert.IsFalse(traffic.Offer().Skiable);
            Assert.AreEqual(0.0, lab.Business.Forecast().Expected);
        }

        /// <summary>A restaurant that is a walk from the base but not beside the lift serves guests who come back from a run.</summary>
        [Test]
        public void ARestaurantAtTheBase_ServesSkiersBackFromARun()
        {
            using var lab = new EconomyLab(seed: 8, visitors: 0.5, cash: 250_000);
            var traffic = lab.Resort.Traffic;
            var site = lab.Build(FacilityKind.Restaurant);
            var paths = lab.Resort.Facilities.PathsOf(site);
            Assert.IsTrue(paths.Any(p => p.ToBase) && !paths.Any(p => p.LiftId == 1 && !p.Upper), "by the base, not by the lift: " + FacilityPaths.Describe(paths));
            var there = traffic.RestaurantsFrom(traffic.Graph.LiftBottom(lab.Resort.Lifts.Lifts.Lifts.First().Id)).Single(c => c.Restaurant.Site == site);
            Assert.That(there.WalkMeters, Is.InRange(80.0, 250.0));
            Assert.AreEqual(1, traffic.RestaurantsFrom(traffic.Graph.Base).Count(c => c.Restaurant.Site == site));

            traffic.Restaurants.All[0].MealsPerDay = 10; // the lodge sells out
            var day = lab.Run("a second restaurant", 1).Days[0];
            var restaurant = traffic.Restaurants.Of(site.Id);
            Assert.Greater(restaurant.Sold, 10);
            Assert.AreEqual(day.Visitors.Meals, 10 + restaurant.Sold);
        }

        internal static void Week(int seed, double visitors, long start = Funds.DefaultStartingCash)
        {
            using var lab = new EconomyLab(seed, visitors, start);
            var business = lab.Business;
            var ledger = lab.Funds.Ledger;
            var tool = lab.Resort.Facilities;
            var bank = business.Bank;
            long drawn = 0, repaid = 0, invested = 0, sold = 0;
            TestContext.WriteLine(LabRow.Heads);

            void Day(string what)
            {
                var row = lab.Run(what, 1);
                TestContext.WriteLine(row);
                CheckDay(lab, row.Days[0]);
            }

            Day("1 as inherited");

            // A second area on credit, before the second day.
            drawn += bank.Borrow(40_000);
            long cash = ledger.CashCents;
            lab.Build(EconomyLab.Meadow);
            invested += cash - ledger.CashCents;
            Assert.AreEqual(2, business.Forecast().Offer.Lifts);
            Day("2 a second lift");

            business.SetParkingFee(5);
            Day("3 paid parking");

            cash = ledger.CashCents;
            var office = lab.Build(FacilityKind.TicketOffice);
            invested += cash - ledger.CashCents;
            Day("4 a ticket office");

            // It was not needed: closed for a day, then sold.
            Assert.IsTrue(tool.SetOpen(office, false));
            Day("5 it is closed");
            Assert.AreEqual(Money.Cents(tool.DayCostOf(office).Closed), ledger.Entries.Single(e => e.Day == 5 && e.Category == LedgerCategory.FacilityOperations && e.Source.Id == office.Id).Cents);
            cash = ledger.CashCents;
            Assert.IsTrue(tool.Sell(office), tool.LastMessage);
            sold += ledger.CashCents - cash;
            Assert.Greater(sold, 0);

            long cost = tool.UpgradeOf(lab.Site(FacilityKind.Lodge)).CostDollars;
            if (!lab.Funds.CanAfford(cost)) drawn += bank.Borrow(cost - lab.Funds.Balance);
            cash = ledger.CashCents;
            lab.Enlarge(lab.Site(FacilityKind.Lodge));
            Assert.AreEqual(Money.Cents(cost), cash - ledger.CashCents, "paid once");
            invested += cash - ledger.CashCents;
            Day("6 a larger lodge");
            repaid += bank.Repay(10_000);
            Day("7 part of the loan repaid");

            // Seven days together: the reports, the ledger and what the player did say the same.
            var week = business.Report(ReportPeriod.Week);
            var days = business.Days;
            Assert.AreEqual((1, 7, 7), (week.FromDay, week.ToDay, days.Count));
            Assert.IsNull(week.Check());
            Assert.AreEqual(Money.Cents(start) + days.Sum(d => d.Report.NetCashCents), ledger.CashCents);
            Assert.AreEqual(ledger.ProfitCents, days.Sum(d => d.Report.NetResultCents));
            Assert.AreEqual(week.OperatingProfitCents, days.Sum(d => d.Report.OperatingProfitCents));
            Assert.AreEqual(invested, week.CapitalCents, "construction and upgrades, nothing else");
            Assert.AreEqual((sold, Money.Cents(drawn), Money.Cents(repaid)), (week.Of(LedgerCategory.AssetSales), week.Of(LedgerCategory.LoanDrawn), week.Of(LedgerCategory.LoanRepaid)));
            Assert.AreEqual(Money.Cents(drawn - repaid), ledger.DebtCents);
            Assert.AreEqual(invested - sold - week.Of(LedgerCategory.Depreciation), ledger.AssetsCents, "what is built, less what was sold and what has worn");
            Assert.AreEqual(ledger.AssetsCents, business.Assets.BookCents);
            Assert.AreEqual(week.Of(LedgerCategory.PassSales) - week.Of(LedgerCategory.PassRevenue), ledger.DeferredPassCents, "passes sold are earned or still owed");
            Assert.AreEqual(days.Sum(d => d.PassesSold), ledger.Entries.Count(e => e.Category == LedgerCategory.PassSales));
            Assert.AreEqual(0, ledger.FoodStockCents);

            foreach (string line in business.Goal.Describe()) TestContext.WriteLine(line);
            foreach (var row in week.ProfitRows().Concat(week.CashRows())) TestContext.WriteLine("  " + row);
            Assert.AreEqual((SolvencyState.Sound, 8), (business.Solvency.State, business.Day));
            if (visitors >= 1.0) Assert.Greater(week.OperatingProfitCents, 0, "a profit on ordinary days");
            else Assert.Less(days[0].Report.OperatingProfitCents, 0, "the inherited resort loses money on quiet days");
            Assert.AreEqual((week.OperatingProfitCents, ledger.CashCents - ledger.DebtCents), (business.Goal.ProfitCents, business.Goal.OwnCashCents));
            Assert.GreaterOrEqual(business.Goal.Satisfaction, 75.0);
            Assert.IsTrue(business.OpenDay(), "the game goes on");
        }

        /// <summary>One day from the guests to the books.</summary>
        static void CheckDay(EconomyLab lab, BusinessDay day)
        {
            var traffic = lab.Resort.Traffic;
            var roster = lab.Resort.Guests.Roster;
            var today = lab.Funds.Ledger.Entries.Where(e => e.Day == day.Day).ToList();
            long Posted(LedgerCategory category) => today.Where(e => e.Category == category).Sum(e => e.Cents);
            int Count(LedgerCategory category) => today.Count(e => e.Category == category);

            // Guests: everyone who set out is counted once, and has gone home.
            Assert.AreEqual(roster.Count, day.Visitors.Visitors);
            Assert.AreEqual(roster.Count, day.Visitors.Admitted + day.Visitors.LostTotal);
            Assert.AreEqual((roster.Count, roster.Count), (roster.CountIn(GuestState.Departed), traffic.Departures.Count));
            foreach (var lift in lab.Resort.Lifts.Lifts.Lifts)
            {
                Assert.AreEqual((0, 0), (lift.Operation.RidersAboard, lift.Operation.Queue.Count), lift.Name);
                Assert.AreEqual(lift.Operation.TotalBoarded, lift.Operation.TotalUnloaded, lift.Name);
            }

            // Food and gear: what came in went out.
            Assert.AreEqual(traffic.Restaurants.Prepared, traffic.Restaurants.Sold + traffic.Restaurants.Wasted);
            Assert.AreEqual(traffic.Rentals.RentedToday, traffic.Rentals.Returned);
            foreach (var desk in traffic.Rentals.Desks) Assert.AreEqual(desk.Sets, desk.Available, desk.Name);

            // Every service paid once, at the posted price, and nobody with a pass at the ticket window.
            Assert.IsNull(ServiceLedger.Check(lab.Funds.Ledger, traffic.CompletedServices, day.Day));
            Assert.AreEqual((day.Visitors.DayTickets, day.Visitors.DayTickets * Money.Cents(day.Prices.TicketDollars)), (Count(LedgerCategory.Tickets), Posted(LedgerCategory.Tickets)));
            Assert.AreEqual((traffic.Rentals.RentedToday, traffic.Rentals.RentedToday * Money.Cents(day.Prices.RentalDollars)), (Count(LedgerCategory.Rentals), Posted(LedgerCategory.Rentals)));
            Assert.AreEqual(traffic.Restaurants.Sold * Money.Cents(day.Prices.MealDollars), Posted(LedgerCategory.Food));
            Assert.AreEqual(traffic.Parking.ParkedToday * Money.Cents(day.Prices.ParkingDollars), Posted(LedgerCategory.Parking));
            var holders = new HashSet<int>(roster.Guests.Where(g => g.Admission == GuestAdmission.SeasonPass).Select(g => g.Id));
            Assert.IsFalse(traffic.CompletedServices.Any(c => c.Kind == ServiceKind.DayTicket && holders.Contains(c.GuestId)), "a passholder bought a ticket");

            // Costs: one entry per building, lift and trail, and the resort's own.
            Assert.AreEqual(lab.Resort.Facilities.Plan.Count, Count(LedgerCategory.FacilityOperations));
            Assert.AreEqual(lab.Resort.Lifts.Lifts.Lifts.Count, Count(LedgerCategory.LiftMaintenance));
            Assert.AreEqual(lab.Resort.Lifts.Lifts.Lifts.Count, Count(LedgerCategory.LiftEnergy));
            Assert.AreEqual(lab.Resort.Trails.Network.Trails.Count, Count(LedgerCategory.TrailMaintenance));
            Assert.AreEqual(1, Count(LedgerCategory.Overhead));
            Assert.AreEqual(today.Count, today.Select(e => e.Key).Distinct().Count());
        }
    }
}
