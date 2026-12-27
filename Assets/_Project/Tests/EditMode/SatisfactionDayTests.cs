using System;
using System.Linq;
using System.Text.RegularExpressions;
using ChairliftCo.Core.Guests;
using NUnit.Framework;

namespace ChairliftCo.Tests.EditMode
{
    /// <summary>
    /// Step 6.7 acceptance in the game, on the demo resort: a busy hour moves every guest's satisfaction by runs, waits,
    /// walks and needs, and each deduction is explained — its driver, its points by the rule, and a reason naming what
    /// happened — with the score always the start plus the events.
    /// </summary>
    public class SatisfactionDayTests
    {
        DemoResortFixture _demo;

        [TearDown]
        public void TearDown()
        {
            _demo?.Dispose();
            _demo = null;
        }

        [Test]
        public void BusyHour_EveryDeductionIsExplained_AndTheScoreIsTheStartPlusTheEvents()
        {
            _demo = new DemoResortFixture(guests: 240);
            var roster = _demo.Guests.Roster;
            var needs = roster.Settings.Needs;
            needs.HungerPerHour = 0.8; // a fast-forwarded day: hunger within the hour
            var s = roster.Settings.Satisfaction;
            s.ComfortShare = 0.1; // touchy guests: the hour's short lines already count
            var traffic = _demo.Traffic;
            traffic.AdvanceTicks(36000);
            foreach (var lift in _demo.Lifts.Lifts.Lifts)
                TestContext.WriteLine($"{lift.Name}: {lift.Operation.Queue.TotalBoarded} boarded, mean wait {lift.Operation.Queue.MeanWaitSeconds:0} s, longest {lift.Operation.Queue.LongestWaitSeconds:0} s");

            var arrived = roster.Guests.Where(g => g.Needs.Arrived).ToList();
            var events = arrived.SelectMany(g => g.Satisfaction.Events.Select(e => (guest: g, e))).ToList();
            TestContext.WriteLine(traffic.MoodLine());
            foreach (var group in events.GroupBy(x => x.e.Driver))
                TestContext.WriteLine($"  {GuestSatisfaction.Label(group.Key)}: {group.Count()} events, {group.Sum(x => x.e.Points):+0.0;−0.0}, e.g. guest {group.First().guest.Id} {group.First().e.Describe()}");
            var worst = arrived.OrderBy(g => g.Satisfaction.Score).First();
            TestContext.WriteLine($"lowest: guest {worst.Id} ({worst.Profile}, {worst.Skill}, patience {worst.PatienceSeconds / 60:0} min) {worst.Satisfaction.Explain()}");

            Assert.Greater(arrived.Count, 200);
            foreach (var g in arrived)
            {
                var mood = g.Satisfaction;
                Assert.AreEqual(Math.Clamp(mood.Start + mood.Events.Sum(e => e.Points), 0.0, 100.0), mood.Score, 1e-9, g.ToString());
                for (int d = 0; d < GuestSatisfaction.DriverCount; d++)
                    Assert.AreEqual(mood.Events.Where(e => (int)e.Driver == d).Sum(e => e.Points), mood.Total((SatisfactionDriver)d), 1e-9);
                foreach (var e in mood.Events.Where(e => e.Points < 0.0))
                    StringAssert.Contains(" · " + GuestSatisfaction.Label(e.Driver) + " −", mood.Explain(), "the explanation lists every driver that deducted");
            }

            // Each deduction by its rule, with a reason that says what happened.
            var waits = events.Where(x => x.e.Driver == SatisfactionDriver.Waits).ToList();
            Assert.Greater(waits.Count, 10, "touchy guests mind the waits");
            int boarded = _demo.Lifts.Lifts.Lifts.Sum(l => l.Operation.Queue.TotalBoarded);
            Assert.LessOrEqual(waits.Count, boarded, "at most one wait deduction per boarding");
            var wait = new Regex(@"^waited (\d+ s|\d+ min|\d+ h \d\d min) for (.+) \(comfortable up to (.+)\)$");
            foreach (var (g, e) in waits)
            {
                var m = wait.Match(e.Reason);
                Assert.IsTrue(m.Success, e.Reason);
                Assert.IsTrue(_demo.Lifts.Lifts.Lifts.Any(l => l.Name == m.Groups[2].Value), "names a lift: " + e.Reason);
                Assert.AreEqual(GuestSatisfaction.Duration(s.ComfortShare * g.PatienceSeconds), m.Groups[3].Value, "the guest's own comfort");
                Assert.That(-e.Points, Is.InRange(1e-9, s.MaxWaitPoints));
            }

            var hunger = events.Where(x => x.e.Driver == SatisfactionDriver.Hunger).ToList();
            Assert.Greater(hunger.Count, 10, "fast-forwarded hunger with nowhere to eat");
            Assert.IsTrue(hunger.All(x => x.e.Points == -s.HungerPoints && x.e.Reason.EndsWith("with nowhere to eat") && x.guest.Needs.Hungry));
            Assert.IsTrue(events.Where(x => x.e.Driver == SatisfactionDriver.Walks).All(x => x.e.Reason.StartsWith("walked ") && -x.e.Points <= s.MaxWalkPoints));
            Assert.IsTrue(events.Where(x => x.e.Driver == SatisfactionDriver.OverBudget).All(x => x.e.Reason.StartsWith("could not afford a ")));
            Assert.AreEqual(traffic.Requests.Count(r => r.Status == GuestRequestStatus.OverBudget), events.Count(x => x.e.Driver == SatisfactionDriver.OverBudget),
                "one deduction per unaffordable want");
            Assert.AreEqual(traffic.ImpatientChoices, events.Count(x => x.e.Driver == SatisfactionDriver.Impatience), "one deduction per impatient choice");
            Assert.AreEqual(0, events.Count(x => x.e.Driver == SatisfactionDriver.ForcedRuns || x.e.Driver == SatisfactionDriver.NoWayDown), "the demo always has a suitable way down");

            // Runs add, by the runs finished.
            var runs = events.Where(x => x.e.Driver == SatisfactionDriver.Runs).ToList();
            Assert.Greater(runs.Count, arrived.Count, "most guests finished more than one run");
            Assert.IsTrue(runs.All(x => x.e.Points > 0.0 && x.e.Reason.StartsWith("skied ")));
            Assert.AreEqual(arrived.Sum(g => g.Satisfaction.RunsEnjoyed), runs.Count);
            StringAssert.StartsWith("Mood      mean ", traffic.MoodLine());
        }
    }
}
