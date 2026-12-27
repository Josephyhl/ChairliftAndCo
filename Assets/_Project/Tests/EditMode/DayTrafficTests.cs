using System.Collections.Generic;
using System.Linq;
using ChairliftCo.Core.Guests;
using ChairliftCo.Core.Lifts;
using NUnit.Framework;

namespace ChairliftCo.Tests.EditMode
{
    /// <summary>
    /// Step 6.8 acceptance in the game, on the demo resort with timed arrivals: closing a lift drains its queue at once without
    /// duplicating anyone (riders aboard unload as usual); guests arrive on time or are turned away with a reason, and by the
    /// end of the day every guest has gone home, each departure recorded with its reason.
    /// </summary>
    public class DayTrafficTests
    {
        DemoResortFixture _demo;

        [TearDown]
        public void TearDown()
        {
            _demo?.Dispose();
            _demo = null;
        }

        /// <summary>A demo day with <paramref name="guests"/> arriving in the first <paramref name="arrivalHours"/> hours.</summary>
        DemoResortFixture Day(int guests, double arrivalHours)
        {
            _demo = new DemoResortFixture(guests, timed: true);
            _demo.Guests.Settings = new GuestRosterSettings { Arrivals = new GuestArrivalSettings { Bands = new[] { new ArrivalBand(0.0, arrivalHours, 1.0) } } };
            _demo.Guests.ResetRoster();
            return _demo;
        }

        /// <summary>Every guest in exactly one place: queues, chairs and moving guests agree with the roster's states.</summary>
        void AssertEveryoneInOnePlace(string when)
        {
            var roster = _demo.Guests.Roster;
            var traffic = _demo.Traffic;
            var queued = new List<int>();
            var aboard = new List<int>();
            foreach (var lift in _demo.Lifts.Lifts.Lifts)
            {
                var op = lift.Operation;
                for (int i = 0; i < op.Queue.Count; i++) queued.Add(op.Queue[i].GuestId);
                for (int c = 0; c < op.Chairs.Count; c++)
                for (int s = 0; s < op.SeatsPerChair; s++)
                    if (op.GuestOnSeat(c, s) > 0) aboard.Add(op.GuestOnSeat(c, s));
            }

            var moving = traffic.Movement.Moving.Select(p => p.GuestId).ToList();
            Assert.AreEqual(queued.Count, queued.Distinct().Count(), when + ": nobody queues twice");
            Assert.AreEqual(aboard.Count, aboard.Distinct().Count(), when + ": nobody sits on two seats");
            Assert.IsEmpty(queued.Intersect(aboard), when + ": nobody queues and rides");
            Assert.IsEmpty(queued.Intersect(moving), when + ": nobody queues and moves");
            Assert.IsEmpty(aboard.Intersect(moving), when + ": nobody rides and moves");
            Assert.IsTrue(queued.All(id => roster.Find(id).State == GuestState.Queueing), when + ": queued guests are queueing");
            Assert.IsTrue(aboard.All(id => roster.Find(id).State == GuestState.Riding), when + ": riders are riding");
            Assert.AreEqual(roster.CountIn(GuestState.Queueing), queued.Count, when);
            Assert.AreEqual(roster.CountIn(GuestState.Riding), aboard.Count, when);
            Assert.AreEqual(roster.CountIn(GuestState.Skiing) + roster.CountIn(GuestState.Walking), moving.Count, when);
            var account = traffic.Account();
            Assert.AreEqual(roster.Count, account.Total, when + ": every guest counted once");
            Assert.AreEqual(roster.CountIn(GuestState.Departed), account.TurnedAway + account.Left + account.Recovered, when + ": every departure recorded");
        }

        [Test]
        public void ClosingALift_DrainsItsQueueAtOnce_WithoutDuplicatingRiders()
        {
            var demo = Day(guests: 600, arrivalHours: 0.05); // a rush: 600 guests in three minutes
            var traffic = demo.Traffic;
            var lifts = demo.Lifts.Lifts.Lifts;
            for (int t = 0; t < 12000 && lifts.Max(l => l.Operation.Queue.Count) < 20; t += 100) traffic.AdvanceTicks(100);
            var lift = lifts.OrderByDescending(l => l.Operation.Queue.Count).First();
            var op = lift.Operation;
            var line = Enumerable.Range(0, op.Queue.Count).Select(i => op.Queue[i].GuestId).ToList();
            int riders = op.RidersAboard, boarded = op.Queue.TotalBoarded;
            TestContext.WriteLine($"closing {lift.Name}: {line.Count} in line, {riders} aboard");
            Assert.GreaterOrEqual(line.Count, 20, "a line to drain");
            Assert.Greater(riders, 0, "riders aboard to unload");
            AssertEveryoneInOnePlace("before the closure");

            StringAssert.StartsWith(lift.Name + " closing — draining", demo.Lifts.CloseLift(lift.Id));
            Assert.AreEqual(LiftState.Closing, op.State);
            traffic.AdvanceTicks(1);
            Assert.AreEqual(0, op.Queue.Count, "the queue drains in the next tick");
            Assert.AreEqual(line.Count, traffic.ClosureReroutes);
            AssertEveryoneInOnePlace("just after the closure");
            var roster = demo.Guests.Roster;
            foreach (int id in line)
            {
                var g = roster.Find(id);
                Assert.AreNotEqual(GuestState.Expected, g.State, $"guest {id} is somewhere");
                Assert.IsTrue(g.Satisfaction.Events.Any(e => e.Driver == SatisfactionDriver.Closures && e.Reason.StartsWith(lift.Name + " closed while it queued")), $"guest {id} knows why");
                bool elsewhere = lifts.Where(l => l != lift).Any(l => l.Operation.Queue.PositionOf(id) >= 0);
                bool onTheWay = traffic.Movement.IsMoving(id) && traffic.TripTo(traffic.Movement.Moving.First(p => p.GuestId == id).Route) != lift;
                bool gone = g.State == GuestState.Departed && traffic.Departures.Any(d => d.GuestId == id);
                Assert.AreEqual(1, (elsewhere ? 1 : 0) + (onTheWay ? 1 : 0) + (gone ? 1 : 0), $"guest {id}: in another line, on the way to another lift, or gone home");
            }

            // Riders aboard ride on and unload; nobody boards the closed lift; then it is closed.
            for (int t = 0; t < 6000 && op.State != LiftState.Closed; t++)
            {
                traffic.AdvanceTicks(1);
                Assert.AreEqual(0, op.Queue.Count, "nobody joins a closed lift's line");
                if (t % 50 == 0) AssertEveryoneInOnePlace($"tick {t} after the closure");
            }

            Assert.AreEqual(LiftState.Closed, op.State, "empty chairs: closed");
            Assert.AreEqual(boarded, op.Queue.TotalBoarded, "nobody boarded after the closure");
            Assert.AreEqual(0, op.RidersAboard);
            AssertEveryoneInOnePlace("once the lift is closed");
            TestContext.WriteLine(traffic.DayLine());
        }

        [Test]
        public void TimedDay_AdmitsOnTime_TurnsAwayWithReasons_AndEveryoneGoesHome()
        {
            var demo = Day(guests: 100, arrivalHours: 1.5);
            var traffic = demo.Traffic;
            traffic.Day = new ResortDaySettings { ClosesAtHour = 12.0 }; // a short day: 9:00–12:00
            var roster = demo.Guests.Roster;
            roster.Settings.Needs.SkiEnergyPerHour = 0.9; // and a hard one: some tire out before noon
            int ticks = 0;
            while (ticks < 5 * 36000 && (roster.Present > 0 || roster.CountIn(GuestState.Expected) > 0))
            {
                traffic.AdvanceTicks(600);
                ticks += 600;
                AssertEveryoneInOnePlace($"{ticks / 36000.0:0.00} h");
            }

            var day = traffic.Day;
            var departures = traffic.Departures;
            TestContext.WriteLine($"{ticks / 36000.0:0.00} h: {traffic.DayLine()}");
            foreach (var group in departures.GroupBy(d => d.Kind + ": " + d.Reason.Split(' ')[0]))
                TestContext.WriteLine($"  {group.Key} {group.Count()} — e.g. {group.First().Describe(day)}");
            var stayed = departures.Where(d => d.Kind != DepartureKind.TurnedAway).ToList();
            if (stayed.Count > 0) TestContext.WriteLine($"mean departing satisfaction {stayed.Average(d => d.Satisfaction):0.0}");

            // Everyone accounted for: nobody expected, nobody left at the resort, one record per guest.
            Assert.AreEqual(0, roster.CountIn(GuestState.Expected));
            Assert.AreEqual(0, roster.Present, "by the end of the day everyone has gone home");
            Assert.AreEqual(roster.Count, departures.Count);
            CollectionAssert.AreEquivalent(roster.Guests.Select(g => g.Id), departures.Select(d => d.GuestId), "one departure per guest");

            foreach (var d in departures)
            {
                var g = roster.Find(d.GuestId);
                Assert.GreaterOrEqual(d.Seconds, g.ArrivalSeconds, "nobody leaves before arriving");
                Assert.IsFalse(string.IsNullOrEmpty(d.Reason));
                if (d.Kind == DepartureKind.TurnedAway)
                {
                    Assert.IsFalse(g.Needs.Arrived, "turned away guests were never admitted");
                    Assert.IsEmpty(g.Needs.Requests);
                    Assert.AreEqual(g.ArrivalSeconds, d.Seconds, 0.11, "turned away on arrival");
                    StringAssert.StartsWith("cannot afford ", d.Reason, "the demo has lifts for every skill: only money turns guests away");
                    Assert.IsNotNull(ResortDaySettings.Unaffordable(g, roster.Settings.Needs));
                    continue;
                }

                Assert.AreEqual(g.ArrivalSeconds, g.Needs.ArrivedSeconds, 0.11, "admitted at its arrival time");
                Assert.IsNull(ResortDaySettings.Unaffordable(g, roster.Settings.Needs), "admitted guests can pay");
                Assert.AreEqual(g.Satisfaction.Score, d.Satisfaction, 1e-9, "the record keeps the day's satisfaction");
                Assert.AreEqual(g.History.Descents, d.Runs);
                Assert.AreEqual(g.History.WaitedSeconds, d.WaitedSeconds, 1e-9);
                Assert.AreEqual(g.Needs.IntendedSpend, d.IntendedSpend);
                bool early = d.Reason.StartsWith("exhausted") || d.Reason.StartsWith("unhappy");
                Assert.IsTrue(early || d.Reason == "the day is over (12:00)" || d.Reason.StartsWith("nothing to ski"), d.Describe(day));
                if (d.Reason == "the day is over (12:00)") Assert.GreaterOrEqual(d.Seconds, day.CloseSeconds - 1e-6, "the day's end sends guests home only after it");
                if (d.Kind == DepartureKind.Recovered)
                    Assert.IsTrue(g.Satisfaction.Events.Any(e => e.Driver == SatisfactionDriver.Recovery && e.Reason.Contains(d.Where)), "a recovery says where");
            }

            Assert.Greater(departures.Count(d => d.Kind == DepartureKind.TurnedAway), 0, "some cannot afford ticket and rental");
            Assert.Greater(departures.Count(d => d.Reason.StartsWith("exhausted")), 0, "some tire out and go home early");
            Assert.Greater(departures.Count(d => d.Reason == "the day is over (12:00)"), 20, "most stay until the end");
            Assert.LessOrEqual(departures.Max(d => d.Seconds), day.CloseSeconds + 2 * 3600.0, "everyone is home within two hours of the end");
        }
    }
}
