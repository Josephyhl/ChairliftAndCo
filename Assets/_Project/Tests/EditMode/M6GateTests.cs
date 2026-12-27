using System.Collections.Generic;
using System.Linq;
using ChairliftCo.Core.Guests;
using ChairliftCo.Core.Lifts;
using NUnit.Framework;

namespace ChairliftCo.Tests.EditMode
{
    /// <summary>
    /// M6 gate: "Close a popular route mid-day and account for every affected visitor." On the demo resort with a timed day
    /// (9:00–16:00, 250 potential visitors arriving in the morning bands), the lift that has carried the most riders is
    /// closed at 11:30. Every visitor it affects — queued for it, riding it, or on the way to its line — is followed for an
    /// hour: each ends up somewhere else (another line, another lift, a run, a walk) or gone home with a recorded reason,
    /// nobody boards the closed lift, nobody is lost or counted twice, and each knows why its plans changed.
    /// </summary>
    public class M6GateTests
    {
        DemoResortFixture _demo;

        [TearDown]
        public void TearDown()
        {
            _demo?.Dispose();
            _demo = null;
        }

        [Test]
        public void ClosingThePopularLiftAtMidday_AccountsForEveryAffectedVisitor()
        {
            _demo = new DemoResortFixture(guests: 250, timed: true);
            var traffic = _demo.Traffic;
            var roster = _demo.Guests.Roster;
            var lifts = _demo.Lifts.Lifts.Lifts;
            traffic.AdvanceTicks(90000); // 9:00 → 11:30
            var day = traffic.Day;
            Assert.AreEqual("11:30", day.TimeOfDay(traffic.LiftSeconds));

            // The popular route: the lift that has carried the most riders this morning.
            var popular = lifts.OrderByDescending(l => l.Operation.Queue.TotalBoarded).First();
            var op = popular.Operation;
            int boardedBefore = op.Queue.TotalBoarded;
            int allBoarded = lifts.Sum(l => l.Operation.Queue.TotalBoarded);
            TestContext.WriteLine($"11:30 {traffic.DayLine()}");
            foreach (var l in lifts) TestContext.WriteLine($"  {l.Name}: {l.Operation.Queue.TotalBoarded} boarded, {l.Operation.Queue.Count} in line, {l.Operation.RidersAboard} aboard");

            // Who it affects at the moment of closing.
            var queued = Enumerable.Range(0, op.Queue.Count).Select(i => op.Queue[i].GuestId).ToList();
            var aboard = new List<int>();
            for (int c = 0; c < op.Chairs.Count; c++)
            for (int s = 0; s < op.SeatsPerChair; s++)
                if (op.GuestOnSeat(c, s) > 0) aboard.Add(op.GuestOnSeat(c, s));
            var onTheWay = traffic.Movement.Moving.Where(p => traffic.TripTo(p.Route) == popular).Select(p => p.GuestId).ToList();
            var affected = queued.Concat(aboard).Concat(onTheWay).ToList();
            Assert.AreEqual(affected.Count, affected.Distinct().Count(), "nobody is affected twice over");
            Assert.Greater(affected.Count, 5, "a popular lift at mid-day affects visitors");
            int closuresBefore = roster.Guests.Sum(g => g.Satisfaction.Count(SatisfactionDriver.Closures));

            StringAssert.StartsWith(popular.Name + " closing", _demo.Lifts.CloseLift(popular.Id));
            var unloaded = new HashSet<int>();
            for (int t = 1; t <= 36000; t++) // an hour after the closure
            {
                traffic.AdvanceTicks(1);
                foreach (int id in aboard)
                    if (!unloaded.Contains(id) && roster.Find(id).State != GuestState.Riding) unloaded.Add(id);
                Assert.AreEqual(0, op.Queue.Count, $"tick {t}: nobody lines up for the closed lift");
                Assert.AreEqual(boardedBefore, op.Queue.TotalBoarded, $"tick {t}: nobody boards it");
                if (t % 100 != 0) continue;
                var account = traffic.Account();
                Assert.AreEqual(roster.Count, account.Total, $"tick {t}: every visitor counted once");
                Assert.AreEqual(roster.CountIn(GuestState.Departed), traffic.Departures.Count, $"tick {t}: every departure recorded");
                Assert.AreEqual(roster.CountIn(GuestState.Queueing), lifts.Sum(l => l.Operation.Queue.Count), $"tick {t}");
                Assert.AreEqual(roster.CountIn(GuestState.Riding), lifts.Sum(l => l.Operation.RidersAboard), $"tick {t}");
                Assert.AreEqual(roster.CountIn(GuestState.Skiing) + roster.CountIn(GuestState.Walking), traffic.Movement.MovingCount, $"tick {t}");
            }

            Assert.AreEqual(LiftState.Closed, op.State, "its chairs emptied: closed");
            CollectionAssert.AreEquivalent(aboard, unloaded, "everyone aboard rode to the top and got off");

            // Every affected visitor, one by one: where they are an hour later, and why their plans changed.
            TestContext.WriteLine($"closed {popular.Name} at 11:30 ({boardedBefore} of {allBoarded} morning boardings): {queued.Count} in line, {aboard.Count} aboard, {onTheWay.Count} on the way");
            var outcomes = new Dictionary<string, int>();
            foreach (int id in affected)
            {
                var g = roster.Find(id);
                string how = queued.Contains(id) ? "in line" : aboard.Contains(id) ? "aboard" : "on the way";
                var (now, heading) = traffic.Whereabouts(g);
                Assert.AreNotEqual(GuestState.Expected, g.State, $"guest {id} is not lost");
                Assert.AreNotEqual(heading, popular.Name + " queue", $"guest {id} no longer heads for the closed lift");
                if (g.State == GuestState.Queueing) Assert.AreEqual(-1, op.Queue.PositionOf(id));
                if (g.State == GuestState.Departed) Assert.AreEqual(1, traffic.Departures.Count(d => d.GuestId == id), $"guest {id} left once, with a record");
                if (how == "in line")
                    Assert.IsTrue(g.Satisfaction.Events.Any(e => e.Driver == SatisfactionDriver.Closures && e.Reason.StartsWith(popular.Name + " closed while it queued")), $"guest {id} knows why it left the line");
                if (how == "on the way")
                    Assert.IsTrue(g.Satisfaction.Events.Any(e => e.Driver == SatisfactionDriver.Closures && e.Reason == popular.Name + " closed while it was on its way")
                        || g.State == GuestState.Departed, $"guest {id} found it closed and chose again");
                string where = g.State switch
                {
                    GuestState.Departed => "gone home",
                    GuestState.Queueing => "in another line",
                    GuestState.Riding => "on another lift",
                    GuestState.Skiing => "skiing",
                    GuestState.Walking => "walking",
                    _ => g.State.ToString(),
                };
                string key = how + " → " + where;
                outcomes[key] = outcomes.TryGetValue(key, out int n) ? n + 1 : 1;
                TestContext.WriteLine($"  guest {id} ({how}): {now} → {heading}");
            }

            foreach (var pair in outcomes.OrderBy(p => p.Key)) TestContext.WriteLine($"  {pair.Key}: {pair.Value}");
            int closures = roster.Guests.Sum(g => g.Satisfaction.Count(SatisfactionDriver.Closures)) - closuresBefore;
            TestContext.WriteLine($"12:30 {traffic.DayLine()}; {closures} closure deductions; {traffic.ClosureReroutes} rerouted from the line");
            Assert.AreEqual(queued.Count, traffic.ClosureReroutes, "each visitor in line was taken out once");
            Assert.GreaterOrEqual(closures, queued.Count, "a deduction for each, and for each who found it closed on arrival");
            Assert.IsTrue(lifts.Where(l => l != popular).Any(l => l.Operation.Queue.TotalBoarded > 0), "the other lifts carry the guests");
        }
    }
}
