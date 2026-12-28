using System.Linq;
using ChairliftCo.Core.Buildings;
using ChairliftCo.Core.Guests;
using ChairliftCo.Core.Spatial;
using NUnit.Framework;

namespace ChairliftCo.Tests.EditMode
{
    /// <summary>
    /// Step 7.4 acceptance in the game, on the demo resort with timed arrivals: the Base Lodge opens with the day, hungry guests
    /// walk in, sit down and pay, the food not sold is wasted at closing (prepared = sold + wasted) and seats never run over;
    /// with a slow lunch the lodge fills and guests go on to a second restaurant, and with too little food they leave hungry
    /// with a bad review.
    /// </summary>
    public class RestaurantDayTests
    {
        DemoResortFixture _demo;

        [TearDown]
        public void TearDown()
        {
            _demo?.Dispose();
            _demo = null;
        }

        /// <summary>Runs the whole operating day and an hour past closing; returns the most seats in use at once at each restaurant.</summary>
        int[] RunDay()
        {
            var traffic = _demo.Traffic;
            var restaurants = traffic.Restaurants;
            var most = new int[restaurants.All.Count];
            double close = traffic.Day.CloseSeconds + 3600.0;
            long ticks = (long)(close / 0.1);
            for (long t = 0; t < ticks; t += 600)
            {
                traffic.AdvanceTicks(600);
                for (int i = 0; i < most.Length; i++)
                {
                    var room = restaurants.All[i].Room;
                    Assert.LessOrEqual(room.InUse, room.Seats, restaurants.All[i].Name);
                    most[i] = System.Math.Max(most[i], room.InUse);
                }
            }

            TestContext.WriteLine(traffic.MealsLine());
            TestContext.WriteLine(traffic.NeedsLine());
            foreach (var r in restaurants.All) TestContext.WriteLine(r.Name + ": " + r.Describe() + " · food earned " + r.FoodResult);
            return most;
        }

        [Test]
        public void DemoDay_HungryGuestsEatAtTheLodge_MealsArePaid_TheRestIsWastedAtClosing()
        {
            _demo = new DemoResortFixture(guests: 100, timed: true, restaurants: true);
            var traffic = _demo.Traffic;
            var funds = _demo.Facilities.Funds;
            var lodge = traffic.Restaurants.All.Single();
            Assert.AreEqual(StarterFacilities.LodgeName, lodge.Name);
            var most = RunDay();

            var roster = _demo.Guests.Roster;
            var served = traffic.Requests.Where(r => r.Kind == GuestRequestKind.Meal && r.Status == GuestRequestStatus.Served).ToList();
            Assert.AreEqual(lodge.MealsPerDay, lodge.Prepared);
            Assert.Greater(lodge.Sold, 10, "hungry guests eat at the lodge");
            Assert.AreEqual(lodge.Prepared, lodge.Sold + lodge.Wasted, "prepared = sold + wasted");
            Assert.IsFalse(lodge.IsOpen, "closed with the day");
            Assert.AreEqual(lodge.Sold, served.Count, "one served request per meal sold");
            Assert.AreEqual(lodge.Sold, traffic.MealsServed);
            Assert.AreEqual(lodge.Sold * _demo.Guests.Roster.Settings.Needs.MealDollars, funds.Entries.Where(e => e.Description.EndsWith(": meal")).Sum(e => e.CashCents) / 100, "each meal is paid once");
            Assert.Greater(most[0], 0);
            foreach (var g in roster.Guests)
            {
                Assert.AreEqual(g.Needs.Requests.Where(r => r.Status == GuestRequestStatus.Served).Sum(r => r.Dollars), g.Needs.Spent, g.ToString());
                Assert.LessOrEqual(g.Needs.IntendedSpend, g.Budget, g.ToString());
                Assert.AreNotEqual(GuestState.InService, g.State, "nobody is left inside after the day");
            }

            int complaints = roster.Guests.Sum(g => g.Satisfaction.Count(SatisfactionDriver.Service));
            Assert.AreEqual(traffic.LeftHungry, complaints, "every guest sent away hungry complains");
        }

        [Test]
        public void DemoDay_AFullLodgeSendsGuestsToAnotherRestaurant_AndTooLittleFoodLeavesThemHungry()
        {
            _demo = new DemoResortFixture(guests: 100, timed: true, restaurants: true);
            var traffic = _demo.Traffic;
            // A second restaurant on the base pad, where the parking lot used to be reserved. A private party has taken every
            // seat in the lodge all day, so hungry guests go on to the second one until its few meals are gone, then wait in
            // the lodge's line and give up.
            var second = _demo.Facilities.Plan.Place(new FacilityFootprint(FacilityCatalog.Get(FacilityKind.Restaurant), new MapPoint(1150, 395), 90.0));
            var restaurants = traffic.Restaurants;
            Assert.AreEqual(2, restaurants.All.Count);
            var lodge = restaurants.All[0];
            var other = restaurants.Of(second.Id);
            Assert.Greater(traffic.RestaurantsFrom(traffic.Graph.Base).Count, 1, "both are reachable from the base");
            for (int party = 0; party < lodge.Seats; party++) lodge.Room.Take(100_000 + party);
            other.MealsPerDay = 6;
            var most = RunDay();

            Assert.AreEqual(lodge.Seats, most[0]);
            Assert.Greater(lodge.SentElsewhere, 0, "a full lodge sends hungry guests on");
            Assert.Greater(traffic.SentToAnotherRestaurant, 0);
            Assert.AreEqual(other.Prepared, other.Sold, "the second restaurant sells all it prepared");
            Assert.AreEqual(other.Sold, traffic.MealsServed, "nobody got a seat in the full lodge");
            Assert.Greater(traffic.LeftHungry, 0, "with every room full or out of food, guests leave hungry");
            var reviews = _demo.Guests.Roster.Guests.SelectMany(g => g.Satisfaction.Events).Where(e => e.Driver == SatisfactionDriver.Service).ToList();
            Assert.AreEqual(traffic.LeftHungry, reviews.Count);
            Assert.IsTrue(reviews.All(e => e.Points < 0), "a bad review");
            Assert.IsTrue(reviews.Any(e => e.Reason.Contains("waited")), "waiting for a seat too long");
            TestContext.WriteLine(string.Join("\n", reviews.Select(e => e.Describe()).Distinct().Take(6)));
        }
    }
}
