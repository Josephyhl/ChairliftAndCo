using System;
using System.Collections.Generic;
using System.Linq;
using ChairliftCo.Core.Buildings;
using ChairliftCo.Core.Economy;
using ChairliftCo.Core.Spatial;
using NUnit.Framework;

namespace ChairliftCo.Tests.EditMode
{
    /// <summary>
    /// Step 8.7: three sizes of every facility, what the next one changes and costs, paid once, with everyone and everything
    /// inside left as it was; and the daily cost that has the wages in it.
    /// </summary>
    public sealed class FacilityUpgradeTests
    {
        static readonly FacilityOperationsSettings Ops = new FacilityOperationsSettings();
        static readonly RestaurantSettings Food = new RestaurantSettings();

        static FacilityPlan Everything()
        {
            var plan = new FacilityPlan();
            for (int i = 0; i < FacilityCatalog.Count; i++) plan.Place(new FacilityFootprint(FacilityCatalog.Get((FacilityKind)i), new MapPoint(1000 + 300 * i, 1000), 0.0));
            return plan;
        }

        static FacilitySite Site(FacilityPlan plan, FacilityKind kind) => plan.Sites.Single(s => s.Kind == kind);

        [Test]
        public void EveryFacilityHasThreeSizes_EachLargerAndDearerThanTheLast_AsItsPreviewSays()
        {
            var plan = Everything();
            var funds = new Funds(1_000_000);
            var e = funds.Settings;
            foreach (var site in plan.Sites)
            {
                TestContext.WriteLine($"{site.Name} small: {FacilityLevels.Of(site, Ops, Food).Describe(site.Kind)} · {FacilityUpgrades.DayCost(site, e, Ops, Food).Open} a day, {FacilityUpgrades.DayCost(site, e, Ops, Food).Closed} closed");
                for (int level = 2; level <= 3; level++)
                {
                    var quote = FacilityUpgrades.Preview(site, e, Ops, Food);
                    TestContext.WriteLine("    " + quote.Describe());
                    Assert.AreEqual(FacilityLevels.Of(site, Ops, Food), quote.CapacityNow);
                    Assert.AreNotEqual(quote.CapacityNow, quote.CapacityNext);
                    Assert.Greater(quote.CostDollars, 0);
                    Assert.Less(quote.CostDollars, e.Of(site.Kind).BuildDollars, "enlarging is cheaper than building another");
                    Assert.Greater(quote.MoreADay, 0);
                    Assert.Greater(quote.DayNext.Closed, quote.DayNow.Closed);

                    long before = funds.Balance;
                    Assert.IsTrue(FacilityUpgrades.TryUpgrade(plan, site, funds));
                    Assert.AreEqual(quote.CostDollars, before - funds.Balance);
                    Assert.AreEqual(level, site.Level);
                    Assert.AreEqual(quote.CapacityNext, FacilityLevels.Of(site, Ops, Food), "what the preview promised");
                    Assert.AreEqual(quote.DayNext.Open, FacilityUpgrades.DayCost(site, e, Ops, Food).Open);
                    Assert.AreEqual(quote.StaffNext.Total, FacilityStaffing.Of(site, Ops, Food).Total);
                    if (site.Kind == FacilityKind.TicketOffice) Assert.AreEqual((1, 1, 4 * level), (quote.StaffNext.Administrators, quote.StaffNext.Total, quote.CapacityNext.TicketServers), "always one administrator");
                }

                Assert.IsNull(FacilityUpgrades.Preview(site, e, Ops, Food), "no larger size");
                Assert.IsFalse(FacilityUpgrades.TryUpgrade(plan, site, funds));
            }

            // Ten upgrades, each an investment paid once, none an expense.
            var paid = funds.Ledger.Entries.Where(x => x.Category == LedgerCategory.Upgrades).ToList();
            Assert.AreEqual(10, paid.Count);
            Assert.AreEqual(paid.Sum(x => x.Cents), funds.Ledger.AssetsCents);
            Assert.AreEqual(0, funds.Ledger.ProfitCents);
            Assert.IsNull(funds.Ledger.Check());
        }

        [Test]
        public void AnUpgradeTheCashDoesNotCover_ChangesNothing_AndASandboxPaysAnyway()
        {
            var plan = Everything();
            var lodge = Site(plan, FacilityKind.Lodge);
            var poor = new Funds(29_999);
            int version = plan.Version;
            Assert.IsFalse(FacilityUpgrades.TryUpgrade(plan, lodge, poor));
            Assert.AreEqual((1, 29_999L, 0, version), (lodge.Level, poor.Balance, poor.Entries.Count, plan.Version));
            Assert.IsFalse(FacilityUpgrades.TryUpgrade(new FacilityPlan(), lodge, new Funds(1_000_000)), "not in that plan");
            Assert.IsFalse(FacilityUpgrades.TryUpgrade(plan, null, poor));

            poor.Unlimited = true;
            Assert.IsTrue(FacilityUpgrades.TryUpgrade(plan, lodge, poor));
            Assert.AreEqual((2, -1L), (lodge.Level, poor.Balance));
        }

        [Test]
        public void EnlargingABusyLodge_KeepsItsGuestsLinesSetsAndSales_AndTheNewRoomIsUsedAtOnce()
        {
            var plan = new FacilityPlan();
            var lodge = plan.PlaceStarter(new FacilityFootprint(FacilityCatalog.Get(FacilityKind.Lodge), new MapPoint(1000, 1000), 0.0), "Base Lodge");
            var lot = plan.PlaceStarter(new FacilityFootprint(FacilityCatalog.Get(FacilityKind.ParkingLot), new MapPoint(1300, 1000), 0.0), "Base Lot");
            var funds = new Funds(100_000);
            var restaurants = new Restaurants();
            var tickets = new TicketWindows();
            var rentals = new Rentals();
            var parking = new Parking();
            void Sync()
            {
                restaurants.Sync(plan);
                tickets.Sync(plan);
                rentals.Sync(plan);
                parking.Sync(plan);
            }

            Sync();
            restaurants.OpenDay(funds);
            var food = restaurants.All.Single();
            var window = tickets.Points.Single();
            var desk = rentals.Desks.Single();
            var spaces = parking.Lots.Single();
            var here = new List<RestaurantChoice> { new RestaurantChoice(food, 0.0) };
            for (int id = 1; id <= 100; id++) restaurants.Visit(id, here, 0.0, 9_000.0, 20); // 4 at the stations, the rest in line
            for (int id = 201; id <= 210; id++) tickets.Join(id, 0.0, 75);
            for (int id = 301; id <= 310; id++) rentals.Join(id, 0.0, 40);
            for (int id = 401; id <= 600; id++) parking.Park(id);
            tickets.Advance(50.0, funds);
            rentals.Advance(130.0, funds);
            restaurants.Advance(130.0);
            Assert.IsTrue(spaces.IsFull);
            Assert.IsNull(parking.Park(601));

            object[] Now() => new object[]
            {
                food.Sold, food.Served, food.Left, food.Waiting, food.Room.InUse, string.Join(" ", Enumerable.Range(0, 96).Select(food.Room.GuestAt)),
                window.Queue.InService, window.Queue.Waiting, window.Queue.Served, desk.Out, desk.RentedToday, desk.Queue.InService, desk.Queue.Waiting, spaces.Used,
                funds.Received,
            };
            var before = Now();
            int racks = desk.Available;
            Assert.IsTrue(FacilityUpgrades.TryUpgrade(plan, lodge, funds));
            Assert.IsTrue(FacilityUpgrades.TryUpgrade(plan, lot, funds));
            Sync();
            CollectionAssert.AreEqual(before, Now(), "guests, lines, sets and sales as they were");
            Assert.AreSame(food, restaurants.All.Single());
            Assert.AreSame(window, tickets.Points.Single());
            Assert.AreSame(desk, rentals.Desks.Single());
            Assert.AreSame(spaces, parking.Lots.Single());
            Assert.AreEqual((144, 6, 2, 3, 90, racks + 30, 300), (food.Seats, food.Stations, window.Machines, desk.Counters, desk.Sets, desk.Available, spaces.Spaces));
            Sync();
            Assert.AreEqual((6, 2, 3, 90), (food.Stations, window.Machines, desk.Counters, desk.Sets), "once");

            // The new windows, counters, stations and spaces work from now on.
            tickets.Advance(130.0, funds);
            rentals.Advance(131.0, funds);
            restaurants.Advance(200.0);
            Assert.AreEqual((2, 3), (window.Queue.InService, desk.Queue.InService));
            Assert.AreEqual(6, food.StationsBusy(200.0));
            Assert.IsNotNull(parking.Park(601));
            Assert.AreEqual((100, 140), (food.Prepared, food.MealsPerDay), "today's food is cooked; from tomorrow about a meal for each seat");

            // Everyone still gets what they came for, once.
            for (double now = 200.0; now <= 9_000.0; now += 10.0)
            {
                tickets.Advance(now, funds);
                rentals.Advance(now, funds);
                restaurants.Advance(now);
            }

            Assert.AreEqual((10, 10, 100), (tickets.PaidVisits, rentals.RentedToday, food.Served));
            Assert.AreEqual(10 * 75 + 10 * 40 + 100 * 20, funds.Received);
            Assert.AreEqual(0, funds.Ledger.DuplicatesRefused);
        }

        [Test]
        public void TheOwnersOwnMealCount_SurvivesAnUpgrade()
        {
            var plan = Everything();
            var restaurants = new Restaurants();
            restaurants.Sync(plan);
            var site = Site(plan, FacilityKind.Restaurant);
            restaurants.Of(site.Id).MealsPerDay = 45;
            Assert.IsTrue(FacilityUpgrades.TryUpgrade(plan, site, new Funds(100_000)));
            restaurants.Sync(plan);
            Assert.AreEqual((45, 96), (restaurants.Of(site.Id).MealsPerDay, restaurants.Of(site.Id).Seats));
        }

        [Test]
        public void EachFacilitysDay_IsChargedOnce_WagesInside_AndOnlyTheDifferenceAfterAnUpgrade()
        {
            var plan = Everything();
            var funds = new Funds(1_000_000);
            var ledger = funds.Ledger;
            long Day() => plan.Sites.Sum(s => FacilityUpgrades.DayCost(s, funds.Settings, Ops, Food).Open);
            long Charged() => ledger.Entries.Where(e => e.Day == ledger.Day && e.Category == LedgerCategory.FacilityOperations).Sum(e => e.Cents);
            void Charge(double at) => OperatingExpenses.ChargeFacilities(plan, funds, Ops, Food, at);

            long small = Day();
            Assert.AreEqual(small, plan.Sites.Sum(s => funds.Settings.Of(s.Kind).At(1).FixedDollars + funds.Settings.Of(s.Kind).At(1).RunningDollars) + FacilityStaffing.Total(plan, Ops, Food) * funds.Settings.WageDollars,
                "wages are in the facilities' own cost, by head count");
            Charge(0.0);
            Charge(100.0);
            Assert.AreEqual(Money.Cents(small), Charged(), "once a day");
            Assert.AreEqual(FacilityCatalog.Count, ledger.Entries.Count, "one amount for each building, nothing beside it");

            // Enlarged twice and one built during the day: the difference and the new one's day, at closing.
            var lodge = Site(plan, FacilityKind.Lodge);
            Assert.IsTrue(FacilityUpgrades.TryUpgrade(plan, lodge, funds) && FacilityUpgrades.TryUpgrade(plan, lodge, funds));
            var second = plan.Place(new FacilityFootprint(FacilityCatalog.Get(FacilityKind.Restaurant), new MapPoint(4000, 1000), 0.0));
            Charge(25_000.0);
            Charge(25_000.0);
            Assert.AreEqual(Money.Cents(Day()), Charged());
            Assert.AreEqual(1, ledger.Entries.Count(e => e.Source.Equals(LedgerSource.Of(second))));

            // The next day it is all one amount again; a demolished building costs nothing any more.
            ledger.StartDay(2);
            plan.Remove(second.Id);
            Charge(0.0);
            Assert.AreEqual(Money.Cents(Day()), Charged());
            Assert.AreEqual(FacilityCatalog.Count, ledger.Entries.Count(e => e.Day == 2));
            Assert.AreEqual(0, ledger.DuplicatesRefused);
            Assert.IsNull(ledger.Check());
        }
    }
}
