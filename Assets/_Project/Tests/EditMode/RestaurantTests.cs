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
    /// Step 7.4 in Core: a restaurant prepares the owner's meals for the day (ingredients, staff and energy paid at opening),
    /// sells them to seated guests and wastes the rest at closing; a full room sends a hungry guest to the next restaurant with
    /// a free seat, and only when every room with food is full does it wait in line; food gone or a wait too long sends it away
    /// hungry.
    /// </summary>
    public class RestaurantTests
    {
        static FacilityFootprint F(FacilityKind kind, double east, double north) =>
            new FacilityFootprint(FacilityCatalog.Get(kind), new MapPoint(east, north), 180.0);

        FacilityPlan _plan;
        Restaurants _restaurants;
        Funds _funds;
        Restaurant _lodge, _small;

        [SetUp]
        public void SetUp()
        {
            _plan = new FacilityPlan();
            _plan.PlaceStarter(F(FacilityKind.Lodge, 1000, 1000), "Base Lodge");
            _plan.Place(F(FacilityKind.TicketOffice, 1100, 1000));
            _plan.Place(F(FacilityKind.Restaurant, 1200, 1000));
            // Kitchens big and quick enough never to hold anyone up: seats and food are what these tests are about (Step 7.8
            // kitchens are tested in KitchenTests).
            _restaurants = new Restaurants(new RestaurantSettings { LodgeKitchenStations = 1000, RestaurantKitchenStations = 1000, OrderSeconds = 0.0, MinWaitSeconds = 900.0, MaxWaitSeconds = 900.0 });
            _restaurants.Sync(_plan);
            _funds = new Funds(10_000);
            _lodge = _restaurants.All[0];
            _small = _restaurants.All[1];
        }

        List<RestaurantChoice> Both(double lodgeWalk = 20, double smallWalk = 60) =>
            new List<RestaurantChoice> { new RestaurantChoice(_small, smallWalk), new RestaurantChoice(_lodge, lodgeWalk) };

        [Test]
        public void EveryDiningRoomGetsARestaurant_WithTheOwnersDefaultMeals_AndNegativeMealsAreRefused()
        {
            Assert.AreEqual(2, _restaurants.All.Count, "the ticket office has no dining room");
            Assert.AreEqual("Base Lodge", _lodge.Name);
            Assert.AreEqual(96 + 64, _restaurants.Seats);
            Assert.AreEqual(100, _lodge.MealsPerDay, "about one a seat");
            Assert.AreEqual(60, _small.MealsPerDay);
            Assert.IsFalse(_restaurants.DayOpen);
            Assert.Throws<ArgumentOutOfRangeException>(() => _lodge.MealsPerDay = -1);
            Assert.Greater(_restaurants.Economy.Of(FacilityKind.Lodge).DailyDollars, _restaurants.Economy.Of(FacilityKind.Restaurant).DailyDollars);
        }

        [Test]
        public void OpeningPaysFoodAndStaff_MealsAreSoldToSeatedGuests_TheRestIsWastedAtClosing()
        {
            _lodge.MealsPerDay = 10;
            _small.MealsPerDay = 0;
            var s = _restaurants.Settings;
            _restaurants.OpenDay(_funds);
            var e0 = _restaurants.Economy;
            Assert.AreSame(_funds.Settings, e0, "prices and costs come with the cash (Step 8.0)");
            long mealPrice = e0.ReferencePrices.MealDollars;
            long opening = 10 * e0.IngredientDollars + e0.Of(FacilityKind.Lodge).DailyDollars + e0.Of(FacilityKind.Restaurant).DailyDollars;
            Assert.AreEqual(10_000 - opening, _funds.Balance, "ingredients and a day's staff and energy are paid at opening");
            Assert.AreEqual(10, _lodge.Prepared);
            Assert.AreEqual(10, _lodge.Left);

            for (int id = 1; id <= 4; id++) Assert.AreEqual(MealOutcome.Seated, _restaurants.Visit(id, Both(), 100.0).Outcome);
            Assert.AreEqual(4, _lodge.Sold);
            Assert.AreEqual(6, _lodge.Left);
            Assert.AreEqual(4, _lodge.Room.InUse);
            Assert.AreEqual(10_000 - opening, _funds.Balance, "nothing is paid before the meal is handed over (Step 7.8)");
            var served = _restaurants.Advance(100.0);
            Assert.AreEqual(4, served.Count(e => e.Kind == MealEventKind.Served));
            Assert.AreEqual(10_000 - opening + 4 * mealPrice, _funds.Balance, "each meal is paid once, when it is handed over");
            Assert.AreEqual(4 * mealPrice, _funds.Received);

            // The meal and the walks there and back: 2 × 20 m at 1.2 m/s, plus 30 minutes.
            Assert.AreEqual(100.0 + s.MealSeconds + 40.0 / s.WalkMetersPerSecond, _lodge.EndsAt(1), 1e-9);
            Assert.IsEmpty(_restaurants.Advance(100.0 + s.MealSeconds));
            var done = _restaurants.Advance(_lodge.EndsAt(1));
            CollectionAssert.AreEqual(new[] { 1, 2, 3, 4 }, done.Select(e => e.GuestId).ToArray());
            Assert.IsTrue(done.All(e => e.Kind == MealEventKind.Finished && !e.Hungry));
            Assert.AreEqual(0, _lodge.Room.InUse, "seats are given back");

            _restaurants.CloseDay(5000.0);
            Assert.AreEqual(6, _lodge.Wasted, "what was not sold is wasted at closing");
            Assert.AreEqual(_lodge.Prepared, _lodge.Sold + _lodge.Wasted);
            Assert.AreEqual(4 * mealPrice - 10 * e0.IngredientDollars - e0.Of(FacilityKind.Lodge).DailyDollars, _lodge.Profit);
            Assert.AreEqual(0, _lodge.Left);
            StringAssert.Contains("6 wasted", _lodge.Describe());
        }

        [Test]
        public void AFullRoom_SendsGuestsToTheNextRestaurantWithAFreeSeat_ThenEveryoneWaitsInTheNearestLine()
        {
            _lodge.MealsPerDay = 500;
            _small.MealsPerDay = 500;
            _restaurants.OpenDay(_funds);
            for (int id = 1; id <= _lodge.Seats; id++) Assert.AreEqual(_lodge, _restaurants.Visit(id, Both(), 0.0).Restaurant, "the nearer restaurant first");
            Assert.IsTrue(_lodge.Room.IsFull);

            var next = _restaurants.Visit(200, Both(), 10.0);
            Assert.AreEqual(MealOutcome.Seated, next.Outcome);
            Assert.AreSame(_small, next.Restaurant, "a full room sends the guest on to the next with a free seat");
            CollectionAssert.AreEqual(new[] { _lodge }, next.PassedFull.ToArray());
            Assert.AreEqual(1, _lodge.SentElsewhere);
            StringAssert.Contains("Base Lodge full", next.Describe());

            for (int id = 201; id < 200 + _small.Seats; id++) _restaurants.Visit(id, Both(), 10.0);
            Assert.IsTrue(_small.Room.IsFull);
            Assert.AreEqual(_small.Seats, _lodge.SentElsewhere, "everyone who went on to the small room passed the full lodge");
            var line = _restaurants.Visit(300, Both(), 20.0);
            Assert.AreEqual(MealOutcome.Queued, line.Outcome, "every room with food is full: it waits");
            Assert.AreSame(_lodge, line.Restaurant, "in the line of the nearest");
            Assert.AreEqual(1, _lodge.Waiting);
            CollectionAssert.AreEqual(new[] { _small }, line.PassedFull.ToArray(), "the farther full room counts as sending it elsewhere");
            Assert.AreEqual(1, _small.SentElsewhere);
            Assert.AreEqual(_small.Seats, _lodge.SentElsewhere, "the room it waits for does not count it");

            // A seat frees in the lodge: the line moves in and the meal is sold then.
            int soldBefore = _lodge.Sold;
            double ends = _lodge.EndsAt(1);
            var events = _restaurants.Advance(ends);
            var seated = events.Single(e => e.Kind == MealEventKind.Seated);
            Assert.AreEqual(300, seated.GuestId);
            Assert.AreEqual(ends - 20.0, seated.WaitedSeconds, 1e-9);
            Assert.AreEqual(soldBefore + 1, _lodge.Sold);
            Assert.IsTrue(_lodge.IsSeated(300));
        }

        [Test]
        public void SoldOut_OrAWaitTooLong_OrClosing_SendsGuestsAwayHungry()
        {
            _lodge.MealsPerDay = 1;
            _small.MealsPerDay = 0;
            _restaurants.OpenDay(_funds);
            Assert.AreEqual(MealOutcome.Seated, _restaurants.Visit(1, Both(), 0.0).Outcome);
            var gone = _restaurants.Visit(2, Both(), 1.0);
            Assert.AreEqual(MealOutcome.SoldOut, gone.Outcome, "no food left anywhere in reach");
            Assert.AreSame(_lodge, gone.Restaurant, "blamed on the nearest");
            Assert.AreEqual(1, _lodge.LeftHungry);
            Assert.AreEqual(MealOutcome.NoRestaurant, _restaurants.Visit(3, new List<RestaurantChoice>(), 1.0).Outcome);

            // A long wait: the lodge has food but every seat is taken.
            _restaurants.CloseDay(100.0);
            _lodge.MealsPerDay = 200;
            _restaurants.OpenDay(_funds, 200.0);
            var lodgeOnly = new List<RestaurantChoice> { new RestaurantChoice(_lodge, 10.0) };
            for (int id = 10, free = _lodge.Room.Free; id < 10 + free; id++) _restaurants.Visit(id, lodgeOnly, 200.0); // guest 1 still eats
            Assert.IsTrue(_lodge.Room.IsFull);
            Assert.AreEqual(MealOutcome.Queued, _restaurants.Visit(500, lodgeOnly, 210.0).Outcome);
            Assert.AreEqual(MealOutcome.Queued, _restaurants.Visit(501, lodgeOnly, 900.0).Outcome);
            var waited = _restaurants.Advance(210.0 + _restaurants.Settings.MaxWaitSeconds);
            var tooLong = waited.Single(e => e.Kind != MealEventKind.Served);
            Assert.AreEqual(MealEventKind.WaitedTooLong, tooLong.Kind);
            Assert.AreEqual(500, tooLong.GuestId);
            Assert.IsTrue(tooLong.Hungry);
            StringAssert.Contains("waited 15 min for a seat at Base Lodge", tooLong.Reason);

            var closing = _restaurants.CloseDay(1200.0);
            var closed = closing.Single(e => e.Kind != MealEventKind.Served);
            Assert.AreEqual(MealEventKind.Closed, closed.Kind);
            Assert.AreEqual(501, closed.GuestId);
            Assert.AreEqual(_lodge.Prepared, _lodge.Sold + _lodge.Wasted, "prepared = sold + wasted");
        }

        [Test]
        public void ARestaurantBuiltDuringTheDay_OpensAtOnce_AndADemolishedOneSendsItsGuestsOut()
        {
            _restaurants.OpenDay(_funds);
            long before = _funds.Balance;
            var site = _plan.Place(F(FacilityKind.Restaurant, 1300, 1000));
            _restaurants.Sync(_plan);
            var added = _restaurants.Of(site.Id);
            Assert.IsTrue(added.IsOpen, "built while the day is open: it opens at once");
            Assert.AreEqual(added.MealsPerDay, added.Prepared);
            Assert.AreEqual(before - added.FoodBought - added.OperatingCost, _funds.Balance);
            Assert.AreEqual(0, added.IngredientCost, "nothing eaten or wasted yet");

            var only = new List<RestaurantChoice> { new RestaurantChoice(added, 5.0) };
            _restaurants.Visit(7, only, 50.0);
            Assert.IsTrue(_plan.Remove(site.Id));
            _restaurants.Sync(_plan);
            Assert.IsNull(_restaurants.Of(site.Id));
            var out_ = _restaurants.Advance(60.0);
            Assert.AreEqual(7, out_.Single().GuestId, "its guest leaves");
            Assert.AreEqual(added.Prepared, added.Wasted, "and all its food is thrown away, the plate it was making included");
            Assert.AreEqual(Money.Cents(added.FoodBought), _funds.Ledger.Entries.Where(e => e.Category == LedgerCategory.FoodWaste).Sum(e => e.Cents));
        }

        [Test]
        public void FundsCharge_MayGoBelowZero_ReceiveAddsAndIsRecorded()
        {
            var funds = new Funds(100);
            funds.Charge(LedgerCategory.FacilityOperations, 150, LedgerSource.Resort, "staff");
            Assert.AreEqual(-50, funds.Balance, "running costs are owed whether or not there is cash");
            funds.Receive(LedgerCategory.Food, 20, LedgerSource.Resort, "meal");
            Assert.AreEqual(-30, funds.Balance);
            Assert.AreEqual(20, funds.Received);
            Assert.AreEqual(2_000, funds.Entries.Last().CashCents);
            Assert.Throws<ArgumentOutOfRangeException>(() => funds.Receive(LedgerCategory.Food, -1, LedgerSource.Resort, "x"));
            Assert.Throws<ArgumentOutOfRangeException>(() => funds.Charge(LedgerCategory.FacilityOperations, -1, LedgerSource.Resort, "x"));
        }
    }
}
