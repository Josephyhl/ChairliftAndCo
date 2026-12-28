using System;
using System.Collections.Generic;
using System.Linq;
using ChairliftCo.Core.Buildings;
using ChairliftCo.Core.Economy;
using ChairliftCo.Core.Guests;
using ChairliftCo.Core.Spatial;
using NUnit.Framework;

namespace ChairliftCo.Tests.EditMode
{
    /// <summary>
    /// Step 8.5: the money of a restaurant's day. Lunch is played through with real guests (their own lunchtimes, hunger,
    /// budgets and limits) and the real restaurants, without the mountain, so that whole days over several seeds take moments.
    /// </summary>
    public sealed class RestaurantFinanceTests
    {
        const double Close = 7.0 * 3600.0;

        sealed class Lunch
        {
            public Restaurants Restaurants;
            public Funds Funds;
            public GuestRoster Roster;
            public int Eaten, TooDear;
            public long Costs;

            /// <summary>What the food earned less the buildings' day, wages included.</summary>
            public long Profit => Restaurants.FoodResult - Costs;
            public int Hungry => Restaurants.LeftHungry;
        }

        static readonly int[] Seeds = { 11, 222, 3_333, 44_444, 555_555 };

        static FacilityFootprint F(FacilityKind kind, double east) => new FacilityFootprint(FacilityCatalog.Get(kind), new MapPoint(east, 1000), 0.0);

        /// <summary>One day: <paramref name="guests"/> skiers get hungry and look for a meal at <paramref name="price"/>.</summary>
        /// <param name="second">A small restaurant beside the lodge, each preparing half.</param>
        /// <param name="size">A restaurant of this size (1–3) beside the lodge, food shared by seats; 0 for none.</param>
        static Lunch Day(int seed, int guests, int meals, long price = 20, bool second = false, int size = 0)
        {
            var settings = new GuestRosterSettings();
            settings.Needs.Prices.MealDollars = price;
            var day = new Lunch { Funds = new Funds(1_000_000), Roster = new GuestRoster(seed, settings), Restaurants = new Restaurants() };
            var plan = new FacilityPlan();
            plan.Place(F(FacilityKind.Lodge, 1000));
            if (second || size > 0) plan.Place(F(FacilityKind.Restaurant, 1200));
            for (int level = 1; level < size; level++) Assert.IsTrue(FacilityUpgrades.TryUpgrade(plan, plan.Sites[1], new Funds(1_000_000)));
            day.Restaurants.Sync(plan);
            foreach (var r in day.Restaurants.All) r.MealsPerDay = second ? meals / 2 : meals * r.Seats / day.Restaurants.Seats;
            day.Restaurants.OpenDay(day.Funds);
            var ops = new FacilityOperationsSettings();
            OperatingExpenses.ChargeFacilities(plan, day.Funds, ops, day.Restaurants.Settings, 0.0);
            day.Costs = plan.Sites.Sum(s => FacilityUpgrades.DayCost(s, day.Funds.Settings, ops, day.Restaurants.Settings).Open);
            day.Roster.Generate(new VisitorDay(guests, 0, 75, 40, 75, day.Funds.Settings.LunchMoneyDollars));
            var choices = day.Restaurants.All.Select((r, i) => new RestaurantChoice(r, 30.0 + 40.0 * i)).ToList();
            var asked = new HashSet<int>();
            var made = new List<GuestRequest>();
            for (double now = 0.0; now < Close; now += 20.0)
            {
                foreach (var guest in day.Roster.Guests)
                {
                    if (guest.State == GuestState.Expected && guest.ArrivalSeconds <= now) day.Roster.SetState(guest.Id, GuestState.Skiing);
                    guest.Needs.Advance(now, 20.0, settings.Needs, made);
                    var meal = guest.Needs.Latest(GuestRequestKind.Meal);
                    if (meal == null || meal.Status != GuestRequestStatus.Pending || !asked.Add(guest.Id)) continue;
                    if (day.Restaurants.Visit(guest.Id, choices, now, 600.0, meal.Dollars).Outcome == MealOutcome.SoldOut) guest.Needs.Unserved(meal);
                }

                Take(day, day.Restaurants.Advance(now));
            }

            Take(day, day.Restaurants.CloseDay(Close));
            Take(day, day.Restaurants.Advance(Close + 3600.0));
            day.TooDear = made.Count(r => r.Status == GuestRequestStatus.TooDear);
            Assert.AreEqual(day.Eaten, day.Restaurants.Sold);
            Assert.AreEqual(day.Restaurants.Prepared, day.Restaurants.Sold + day.Restaurants.Wasted);
            Assert.AreEqual(0, day.Funds.Ledger.FoodStockCents, "all of the day's food is eaten or wasted");
            Assert.IsNull(day.Funds.Ledger.Check());
            Assert.AreEqual(Money.Cents(day.Profit), day.Funds.Ledger.ProfitCents, "the restaurants' own figures are the ledger's");
            return day;
        }

        static void Take(Lunch day, List<MealEvent> events)
        {
            foreach (var e in events)
            {
                var meal = day.Roster.Find(e.GuestId).Needs.Latest(GuestRequestKind.Meal);
                if (e.Kind == MealEventKind.Served)
                {
                    day.Roster.Find(e.GuestId).Needs.Serve(meal);
                    day.Eaten++;
                }
                else if (e.Hungry && meal.Status == GuestRequestStatus.Pending) day.Roster.Find(e.GuestId).Needs.Unserved(meal);
            }
        }

        [Test]
        public void Food_IsCashWhenBought_AndAnExpenseWhenEatenOrWasted_OnceEach()
        {
            var plan = new FacilityPlan();
            var site = plan.Place(F(FacilityKind.Lodge, 1000));
            var funds = new Funds(10_000);
            var restaurants = new Restaurants();
            restaurants.Sync(plan);
            var lodge = restaurants.All.Single();
            lodge.MealsPerDay = 10;
            restaurants.OpenDay(funds);
            var ledger = funds.Ledger;
            Assert.AreEqual(70_00, ledger.FoodStockCents, "ten meals' ingredients are in the larder");
            Assert.AreEqual(0, ledger.ProfitCents, "and not an expense yet");

            var here = new List<RestaurantChoice> { new RestaurantChoice(lodge, 10.0) };
            for (int id = 1; id <= 3; id++) restaurants.Visit(id, here, 100.0, dollars: 24);
            Assert.AreEqual(0, ledger.ProfitCents, "nor when ordered");
            restaurants.Advance(200.0);
            restaurants.Advance(200.0);
            Assert.AreEqual(3 * (24_00 - 7_00), ledger.ProfitCents, "a meal handed over earns its price less its ingredients, once");
            Assert.AreEqual(49_00, ledger.FoodStockCents);

            restaurants.CloseDay(5_000.0);
            restaurants.CloseDay(5_100.0);
            Assert.AreEqual(3 * 24_00 - 70_00, ledger.ProfitCents, "the other seven are wasted at closing, once");
            Assert.AreEqual(0, ledger.FoodStockCents);
            Assert.AreEqual(Money.Cents(lodge.FoodResult), ledger.ProfitCents);
            Assert.AreEqual(ledger.OpeningCents + ledger.ProfitCents, ledger.CashCents, "with nothing in stock, cash moved as much as profit");
            Assert.IsTrue(ledger.Entries.All(e => e.Source.Equals(LedgerSource.Of(site))), "all of it belongs to this restaurant");
            Assert.AreEqual(0, ledger.DuplicatesRefused);
            StringAssert.Contains("3 sold · 7 wasted", lodge.DescribeResult());
            Assert.IsNull(ledger.Check());
        }

        [Test]
        public void TheRightAmountOfFood_EarnsTheMost_OnEverySeed()
        {
            foreach (int seed in Seeds)
            {
                var little = Day(seed, 200, 40);
                var right = Day(seed, 200, 190);
                var much = Day(seed, 200, 420);
                TestContext.WriteLine($"seed {seed}: 40 meals {little.Profit} ({little.Hungry} hungry), 190 meals {right.Profit} ({right.Hungry} hungry, {right.Restaurants.Wasted} wasted), 420 meals {much.Profit} ({much.Restaurants.Wasted} wasted)");
                Assert.Greater(right.Profit, little.Profit, "too little food: sales lost");
                Assert.Greater(right.Profit, much.Profit, "too much: thrown away");
                Assert.Greater(right.Profit, 0);
                Assert.Greater(little.Hungry, right.Hungry);
                Assert.Less(Day(seed, 200, 620).Profit, 0, "enough waste makes a loss");
            }

            // Too few guests cannot carry the running cost, whatever the food.
            Assert.Less(Day(11, 20, 20).Profit, 0);
        }

        [Test]
        public void ADearerMeal_EarnsMoreEach_AndSellsFewer()
        {
            var sold = new Dictionary<long, int>();
            var profit = new Dictionary<long, long>();
            foreach (long price in new long[] { 0, 10, 20, 24, 28, 32, 44, 60 })
            {
                var days = Seeds.Select(s => Day(s, 200, 190, price)).ToList();
                sold[price] = days.Sum(d => d.Eaten);
                profit[price] = days.Sum(d => d.Profit);
                TestContext.WriteLine($"${price}: {sold[price]} sold, {days.Sum(d => d.TooDear)} too dear, profit {profit[price]} over {Seeds.Length} days");
                Assert.AreEqual(price > 20, days.Sum(d => d.TooDear) > 0, "at or below the usual price nobody finds it dear");
            }

            Assert.Greater(sold[20], sold[28]);
            Assert.Greater(sold[28], sold[44]);
            Assert.AreEqual(0, sold[60], "three times the usual price: nobody");
            Assert.Greater(profit[28], profit[20], "a fair markup pays");
            Assert.Greater(profit[20], profit[44], "a steep one does not");
            Assert.Greater(profit[20], profit[10]);
            Assert.Less(profit[0], 0);
        }

        [Test]
        public void OnACrowdedDay_ASecondRestaurantPays_OnAQuietOneItDoesNot()
        {
            foreach (int seed in Seeds)
            {
                var one = Day(seed, 550, 560);
                var two = Day(seed, 550, 560, second: true);
                TestContext.WriteLine($"seed {seed}: 550 guests, one restaurant {one.Eaten} meals {one.Profit} ({one.Hungry} hungry), two {two.Eaten} meals {two.Profit} ({two.Hungry} hungry)");
                Assert.Greater(two.Eaten, one.Eaten, "seats were the limit");
                Assert.Less(two.Hungry, one.Hungry);
                Assert.Greater(two.Profit, one.Profit, "the extra meals carry its running cost");
                Assert.Less(Day(seed, 120, 120, second: true).Profit, Day(seed, 120, 120).Profit, "with seats to spare it only costs");
            }
        }

        /// <summary>M8 gate, "small versus upgraded restaurant": which size is right depends on how many come to lunch.</summary>
        [Test]
        public void TheRightRestaurant_DependsOnTheSizeOfTheResort()
        {
            var best = new Dictionary<int, int>();
            var names = new[] { "lodge only", "small", "medium", "large" };
            foreach (int guests in new[] { 200, 400, 600, 800, 1000 })
            {
                var profit = new double[4];
                for (int size = 0; size <= 3; size++)
                {
                    var days = Seeds.Select(s => Day(s, guests, guests, size: size)).ToList();
                    profit[size] = days.Average(d => d.Profit);
                    TestContext.WriteLine($"ROW|{guests} guests|{names[size]}|{days.Average(d => d.Eaten):0} meals|{days.Average(d => d.Hungry):0} hungry|profit {profit[size]:0}");
                }

                best[guests] = System.Array.IndexOf(profit, profit.Max());
            }

            TestContext.WriteLine(string.Join(", ", best.Select(b => b.Key + ": " + names[b.Value])));
            Assert.AreEqual(0, best[200], "a small resort eats in the lodge");
            Assert.Greater(best[1000], best[400] , "a larger resort fills a larger restaurant");
        }

        [Test]
        public void EachGuest_HasItsOwnLimitForAMeal_WhateverElseIsDrawn()
        {
            var roster = new GuestRoster(7);
            roster.Generate(400);
            var worth = roster.Guests.Select(g => g.Needs.MealWorth).ToList();
            Assert.IsTrue(worth.All(w => w >= 1.0 && w <= 2.5));
            Assert.AreEqual(1.75, worth.Average(), 0.06);
            Assert.AreEqual(worth[9], GuestRoster.Create(7, 10).Needs.MealWorth);
            var s = roster.Settings.Needs;
            Assert.IsTrue(roster.Guests.All(g => g.Needs.MostForMeal(s) >= 20 && g.Needs.MostForMeal(s) <= 50));
            s.ReferencePrices.MealDollars = 10;
            Assert.IsTrue(roster.Guests.All(g => g.Needs.MostForMeal(s) <= 25), "judged by the usual price");
            Assert.Throws<ArgumentException>(() => new GuestNeedsSettings { MinMealWorth = 2.0, MaxMealWorth = 1.0 }.Validate());
        }
    }
}
