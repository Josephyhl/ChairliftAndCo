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
    /// Step 8.8: depreciation of what the player built, exact to the cent, and buildings the owner closes: upkeep only, nobody
    /// served. Lifts, trails and overhead are checked against a whole simulated day in <see cref="ResortBusinessTests"/>.
    /// </summary>
    public sealed class OperatingExpenseTests
    {
        static readonly FacilityOperationsSettings Ops = new FacilityOperationsSettings();
        static readonly RestaurantSettings Food = new RestaurantSettings();

        static FacilityFootprint F(FacilityKind kind, double east) => new FacilityFootprint(FacilityCatalog.Get(kind), new MapPoint(east, 1000), 0.0);

        [Test]
        public void WhatIsBuilt_LosesItsPriceOverItsLife_ToTheCent_AndNoCashMoves()
        {
            var economy = new EconomySettings { LiftLifeDays = 7, TrailLifeDays = 3 };
            var funds = new Funds(200_000, false, economy);
            var ledger = funds.Ledger;
            var register = new AssetRegister();
            LedgerSource lift = LedgerSource.Lift(1, "Lift 1"), trail = LedgerSource.Trail(4, "Fox Run");
            Assert.IsTrue(funds.TrySpend(58_001, "Lift 1", LedgerCategory.Construction, lift, "build:lift:1"));
            Assert.IsTrue(funds.TrySpend(10_000, "Fox Run", LedgerCategory.Construction, trail, "build:trail:4"));
            long cash = ledger.CashCents;
            var charged = new List<long>();
            for (int day = 1; day <= 9; day++)
            {
                if (day > 1) ledger.StartDay(day);
                register.CloseDay(ledger, economy, s => true, 100.0);
                register.CloseDay(ledger, economy, s => true, 200.0);
                charged.Add(ledger.Entries.Where(e => e.Day == day && e.Category == LedgerCategory.Depreciation && e.Source.Equals(lift)).Sum(e => e.Cents));
                Assert.AreEqual(ledger.AssetsCents, register.BookCents, "day " + day);
            }

            Assert.AreEqual(58_001_00, charged.Sum(), "all of it, no cent more or less");
            Assert.LessOrEqual(charged.Take(7).Max() - charged.Take(7).Min(), 1, "in equal parts");
            CollectionAssert.AreEqual(new long[] { 0, 0 }, charged.Skip(7).ToArray(), "and nothing after its life");
            Assert.AreEqual((0, 0L, 0L), (register.Count, register.BookCents, ledger.AssetsCents));
            Assert.AreEqual(cash, ledger.CashCents, "the cash went out when they were built");
            Assert.AreEqual(-68_001_00, ledger.ProfitCents);
            Assert.AreEqual(0, ledger.DuplicatesRefused);
            Assert.IsNull(ledger.Check());
        }

        [Test]
        public void AnUpgradeWearsLikeItsBuilding_AndADemolishedOneIsWrittenOffAtOnce()
        {
            var economy = new EconomySettings();
            var funds = new Funds(200_000, false, economy);
            var ledger = funds.Ledger;
            var register = new AssetRegister();
            var plan = new FacilityPlan();
            var inherited = plan.PlaceStarter(F(FacilityKind.Lodge, 1000), "Base Lodge");
            var built = plan.Place(F(FacilityKind.Restaurant, 1300));
            Assert.IsTrue(funds.TrySpend(60_000, "Restaurant 1", LedgerCategory.Construction, LedgerSource.Of(built), "build:facility:2"));
            Assert.IsTrue(FacilityUpgrades.TryUpgrade(plan, built, funds));
            bool Stands(LedgerSource s) => plan.Find(s.Id) != null;

            register.CloseDay(ledger, economy, Stands, 0.0);
            var worn = ledger.Entries.Single(e => e.Category == LedgerCategory.Depreciation);
            Assert.AreEqual((60_000_00 / 900 + 25_000_00 / 900, built.Id), ((int)worn.Cents, worn.Source.Id), "one entry for the building and its extension");
            Assert.AreEqual(0, register.BookOf(LedgerSource.Of(inherited)), "what came with the resort cost nothing and loses nothing");
            long book = register.BookOf(LedgerSource.Of(built));
            Assert.AreEqual(85_000_00 - worn.Cents, book);

            ledger.StartDay(2);
            plan.Remove(built.Id);
            register.CloseDay(ledger, economy, Stands, 0.0);
            Assert.AreEqual(book, ledger.Entries.Last().Cents, "the rest of its worth in one amount");
            Assert.AreEqual((0, 0L), (register.Count, ledger.AssetsCents));

            // An investment taken back is no asset either.
            Assert.IsTrue(funds.TrySpend(5_000, "Trail", LedgerCategory.Construction, LedgerSource.Trail(9, "Trail 9"), "build:trail:9"));
            register.Read(ledger, economy);
            Assert.AreEqual(1, register.Count);
            ledger.Reverse("build:trail:9", "test");
            register.Read(ledger, economy);
            Assert.AreEqual((0, 0L, 0L), (register.Count, register.BookCents, ledger.AssetsCents));
            Assert.IsNull(ledger.Check());
        }

        [Test]
        public void AClosedBuilding_ServesNobody_AndCostsOnlyItsUpkeep_FromTheNextOpeningOn()
        {
            var plan = new FacilityPlan();
            var lodge = plan.PlaceStarter(F(FacilityKind.Lodge, 1000), "Base Lodge");
            var lot = plan.PlaceStarter(F(FacilityKind.ParkingLot, 1300), "Base Lot");
            var shop = plan.Place(F(FacilityKind.RentalShop, 1600));
            var restaurant = plan.Place(F(FacilityKind.Restaurant, 1900));
            var funds = new Funds(1_000_000);
            var tickets = new TicketWindows();
            var rentals = new Rentals();
            var parking = new Parking();
            var restaurants = new Restaurants();
            void Sync()
            {
                tickets.Sync(plan);
                rentals.Sync(plan);
                parking.Sync(plan);
                restaurants.Sync(plan);
            }

            long Day(int day) => funds.Ledger.Entries.Where(e => e.Day == day && e.Category == LedgerCategory.FacilityOperations).Sum(e => e.Cents) / 100;
            long Cost(FacilitySite s, bool open) => open ? FacilityUpgrades.DayCost(s, funds.Settings, Ops, Food).Open : FacilityUpgrades.DayCost(s, funds.Settings, Ops, Food).Closed;

            Assert.IsFalse(plan.SetOpen(lodge, false));
            StringAssert.Contains("only place that sells tickets", plan.ClosingBlocker(lodge));
            Assert.IsFalse(plan.SetOpen(lot, false));
            StringAssert.Contains("only parking lot", plan.ClosingBlocker(lot));
            Assert.IsTrue(plan.SetOpen(shop, false) && plan.SetOpen(restaurant, false));
            Sync();
            Assert.IsTrue(shop.IsOpen && restaurant.IsOpen, "still open today");
            Assert.AreEqual(2, rentals.Desks.Count);
            OperatingExpenses.ChargeFacilities(plan, funds, Ops, Food, 0.0);
            Assert.AreEqual(plan.Sites.Sum(s => Cost(s, true)), Day(1));

            funds.Ledger.StartDay(2);
            restaurants.Of(restaurant.Id).MealsPerDay = 70;
            plan.OpenDay();
            Sync();
            restaurants.OpenDay(funds);
            OperatingExpenses.ChargeFacilities(plan, funds, Ops, Food, 0.0);
            Assert.AreEqual(Cost(lodge, true) + Cost(lot, true) + Cost(shop, false) + Cost(restaurant, false), Day(2), "the closed ones cost their upkeep only");
            Assert.AreEqual((60, 1), (rentals.Sets, rentals.Desks.Count));
            Assert.IsNull(rentals.Of(shop.Id));
            Assert.AreEqual((false, 0), (restaurants.Of(restaurant.Id).IsOpen, restaurants.Of(restaurant.Id).Prepared), "no food bought for it");
            Assert.AreEqual(100 * 7_00, funds.Ledger.FoodStockCents);

            // Enlarged while closed, then opened again: the owner's settings kept, the new size in use.
            Assert.IsTrue(FacilityUpgrades.TryUpgrade(plan, shop, funds));
            Assert.IsTrue(plan.SetOpen(shop, true) && plan.SetOpen(restaurant, true));
            OperatingExpenses.ChargeFacilities(plan, funds, Ops, Food, 25_000.0);
            Assert.AreEqual(Cost(lodge, true) + Cost(lot, true) + Cost(shop, false) + Cost(restaurant, false), Day(2), "still closed today: its larger upkeep only");
            restaurants.CloseDay(25_200.0);
            restaurants.StartDay();
            funds.Ledger.StartDay(3);
            plan.OpenDay();
            Sync();
            restaurants.OpenDay(funds);
            Assert.AreEqual((260, 200, 200), (rentals.Sets, rentals.Of(shop.Id).Sets, rentals.Of(shop.Id).Available));
            Assert.AreEqual((true, 70), (restaurants.Of(restaurant.Id).IsOpen, restaurants.Of(restaurant.Id).Prepared));
            Assert.IsNull(funds.Ledger.Check());
        }

        [Test]
        public void TheLastOpenLot_CannotClose()
        {
            var plan = new FacilityPlan();
            var a = plan.Place(F(FacilityKind.ParkingLot, 1000));
            var b = plan.Place(F(FacilityKind.ParkingLot, 1300));
            Assert.IsTrue(plan.SetOpen(a, false));
            Assert.IsFalse(plan.SetOpen(b, false), "one of them has to stay open");
            Assert.IsTrue(plan.SetOpen(a, true) && plan.SetOpen(b, false));
            Assert.IsFalse(plan.SetOpen(new FacilitySite(9, "Elsewhere", F(FacilityKind.ParkingLot, 0)), false));
        }
    }
}
