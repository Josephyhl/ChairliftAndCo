using System.Collections.Generic;
using System.Linq;
using ChairliftCo.Core.Guests;
using NUnit.Framework;

namespace ChairliftCo.Tests.EditMode
{
    /// <summary>
    /// Step 6.6 acceptance in the game, on the demo resort: over a long morning guests grow hungry and tired by what they do,
    /// ask for tickets and rentals on arrival and meals and rests later in the day, planning within their budgets — and
    /// nothing is charged (the resort's cash is untouched). The same seed gives the same requests.
    /// </summary>
    public class GuestNeedsDayTests
    {
        DemoResortFixture _demo;

        [TearDown]
        public void TearDown()
        {
            _demo?.Dispose();
            _demo = null;
        }

        [Test]
        public void DemoDay_GuestsAskForMealsAndRestsLaterInTheDay_WithinTheirBudgets_WithoutCharging()
        {
            _demo = new DemoResortFixture(guests: 60);
            var traffic = _demo.Traffic;
            var roster = _demo.Guests.Roster;
            var funds = _demo.Trails.Funds;
            Assert.AreSame(funds, _demo.Lifts.Funds);
            long balance = funds.Balance, spent = funds.Spent;

            const int ticksPerHalfHour = 18000, halfHours = 9; // four and a half hours
            for (int h = 1; h <= halfHours; h++)
            {
                traffic.AdvanceTicks(ticksPerHalfHour);
                var present = roster.Guests.Where(g => GuestNeeds.Present(g.State)).ToList();
                TestContext.WriteLine($"{h * 0.5:0.0} h: {present.Count} at the resort, hunger {present.Average(g => g.Needs.Hunger):P0}, energy {present.Average(g => g.Needs.Energy):P0}, " +
                    $"{traffic.RequestCount(GuestRequestKind.Meal)} meals, {traffic.RequestCount(GuestRequestKind.Rest)} rests asked");
            }

            TestContext.WriteLine(traffic.NeedsLine());
            var requests = traffic.Requests;
            var arrived = roster.Guests.Where(g => g.Needs.Arrived).ToList();
            Assert.Greater(arrived.Count, 50, "the development arrivals bring nearly everyone in");

            // On arrival: one ticket per day guest, one rental per guest without gear, at its arrival time.
            Assert.AreEqual(arrived.Count(g => g.Admission == GuestAdmission.DayTicket), traffic.RequestCount(GuestRequestKind.Ticket));
            Assert.AreEqual(arrived.Count(g => g.NeedsRental), traffic.RequestCount(GuestRequestKind.Rental));
            foreach (var r in requests.Where(r => r.Kind == GuestRequestKind.Ticket || r.Kind == GuestRequestKind.Rental))
                Assert.AreEqual(roster.Find(r.GuestId).Needs.ArrivedSeconds, r.Seconds, r.ToString());

            // Meals and rests come later in the day.
            var meals = requests.Where(r => r.Kind == GuestRequestKind.Meal).Select(r => r.Seconds / 3600.0).OrderBy(t => t).ToList();
            var rests = requests.Where(r => r.Kind == GuestRequestKind.Rest).Select(r => r.Seconds / 3600.0).OrderBy(t => t).ToList();
            TestContext.WriteLine($"meals {meals.Count} from {meals.FirstOrDefault():0.00} h (median {meals.ElementAtOrDefault(meals.Count / 2):0.00} h); rests {rests.Count} from {rests.FirstOrDefault():0.00} h");
            Assert.GreaterOrEqual(meals.Count, arrived.Count / 4, "a good share is hungry by mid-afternoon");
            Assert.Greater(meals.First(), 1.5, "nobody is hungry in the first hour and a half");
            Assert.Greater(meals[meals.Count / 2], 2.5, "most meals are wanted after two and a half hours");
            Assert.IsTrue(rests.All(t => t > 1.5), "nobody tires out in the first hour and a half");
            Assert.Greater(arrived.Average(g => g.Needs.StartEnergy) - arrived.Average(g => g.Needs.Energy), 0.15, "a morning on the slopes tires the guests");
            Assert.Greater(arrived.Average(g => g.Needs.Hunger) - arrived.Average(g => g.Needs.StartHunger), 0.3, "and makes them hungry");

            // Logged in time order; every guest plans within its budget; nothing is charged.
            for (int i = 1; i < requests.Count; i++)
                Assert.LessOrEqual(requests[i - 1].Seconds, requests[i].Seconds, "requests are logged in time order");
            foreach (var g in roster.Guests)
            {
                Assert.LessOrEqual(g.Needs.IntendedSpend, g.Budget, g.ToString());
                Assert.AreEqual(g.Needs.Requests.Where(r => r.Intended).Sum(r => r.Dollars), g.Needs.IntendedSpend);
            }

            Assert.Greater(arrived.Sum(g => g.Needs.IntendedSpend), 0);
            Assert.AreEqual(balance, funds.Balance, "requests charge nothing");
            Assert.AreEqual(spent, funds.Spent);
            StringAssert.EndsWith("nothing charged", traffic.NeedsLine());
        }

        [Test]
        public void DemoNeeds_AreTheSame_FromTheSameSeed()
        {
            List<(int, GuestRequestKind, double, long, GuestRequestStatus)> Run()
            {
                _demo?.Dispose();
                _demo = new DemoResortFixture(guests: 40);
                var s = _demo.Guests.Roster.Settings.Needs;
                s.HungerPerHour = 1.0; // a fast-forwarded day: meals and rests within half an hour
                s.SkiEnergyPerHour = 3.0;
                _demo.Traffic.AdvanceTicks(18000);
                return _demo.Traffic.Requests.Select(r => (r.GuestId, r.Kind, System.Math.Round(r.Seconds, 6), r.Dollars, r.Status)).ToList();
            }

            var first = Run();
            var second = Run();
            TestContext.WriteLine($"{first.Count} requests: {first.Count(r => r.Item2 == GuestRequestKind.Meal)} meals, {first.Count(r => r.Item2 == GuestRequestKind.Rest)} rests");
            Assert.Greater(first.Count(r => r.Item2 == GuestRequestKind.Meal), 10);
            Assert.Greater(first.Count(r => r.Item2 == GuestRequestKind.Rest), 5);
            CollectionAssert.AreEqual(first, second, "same guests ask for the same things at the same times");
        }
    }
}
