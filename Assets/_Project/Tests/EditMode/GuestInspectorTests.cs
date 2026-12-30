using System.Collections.Generic;
using System.Linq;
using ChairliftCo.Core.Guests;
using ChairliftCo.Core.Routing;
using ChairliftCo.Runtime.Inspection;
using NUnit.Framework;
using Object = UnityEngine.Object;

namespace ChairliftCo.Tests.EditMode
{
    /// <summary>
    /// Step 6.9 acceptance, on the demo resort: inspecting a guest shows where it is and where it is heading, its last decision
    /// with every alternative it weighed (the one taken marked, the others scored or rejected with the reason), its needs and
    /// satisfaction; the panel selects guests near the pointer or one after another.
    /// </summary>
    public class GuestInspectorTests
    {
        DemoResortFixture _demo;

        [TearDown]
        public void TearDown()
        {
            _demo?.Dispose();
            _demo = null;
        }

        static string Line(List<string> lines, string label) => lines.FirstOrDefault(l => l.StartsWith(label));

        static void AssertLiftAlternatives(List<string> lines, LiftChoice choice)
        {
            int at = lines.FindIndex(l => l.StartsWith("Decided   Lift pick "));
            Assert.GreaterOrEqual(at, 0, string.Join("\n", lines));
            Assert.AreEqual("Decided   Lift pick " + choice.Describe(), lines[at]);
            int shown = System.Math.Min(choice.Options.Count, GuestInspection.MaxAlternatives);
            var alternatives = lines.Skip(at + 1).Take(shown).ToList();
            StringAssert.StartsWith("  ✓ " + choice.Chosen.Candidate.Name + "  score ", alternatives[0], "the lift taken comes first");
            foreach (var o in choice.Options.Take(shown))
            {
                string line = alternatives.SingleOrDefault(l => l.Substring(4).StartsWith(o.Candidate.Name + "  "));
                if (line == null) continue; // beyond the shown alternatives
                if (o.Suitable || o.TooLong) StringAssert.Contains($"score {o.Score:0.00}", line, "scored alternatives show their score");
                else Assert.AreEqual("  ✗ " + o.Candidate.Name + "  " + o.Rejected, line, "rejected alternatives show why");
            }

            Assert.AreEqual(shown, alternatives.Count(l => l.StartsWith("  ✓ ") || l.StartsWith("  · ") || l.StartsWith("  ✗ ")));
        }

        [Test]
        public void Inspector_ShowsWhereEachGuestIsHeading_ItsLastDecision_AndTheAlternatives()
        {
            _demo = new DemoResortFixture(guests: 120);
            var traffic = _demo.Traffic;
            var roster = _demo.Guests.Roster;
            var lifts = _demo.Lifts.Lifts.Lifts;
            var trails = _demo.Trails.Network;
            var graph = traffic.Graph;
            traffic.AdvanceTicks(7200); // 12 minutes: guests in every state

            // Queueing: the lift whose line it is in, heading for that lift's top.
            var queued = roster.Guests.First(g => g.State == GuestState.Queueing);
            var line = lifts.Single(l => l.Operation.Queue.PositionOf(queued.Id) >= 0);
            var lines = traffic.InspectGuest(queued.Id);
            TestContext.WriteLine(string.Join("\n", lines));
            StringAssert.StartsWith($"Guest {queued.Id} · ", lines[0]);
            StringAssert.StartsWith($"Now       queueing for {line.Name} (", Line(lines, "Now"));
            Assert.AreEqual("Heading   " + graph.LiftTop(line.Id).Name, Line(lines, "Heading"));
            Assert.AreEqual(GuestDecision.Lift, queued.History.LastDecision);
            AssertLiftAlternatives(lines, queued.History.LastLiftChoice);
            Assert.AreEqual(line.Id, queued.History.LastLiftChoice.Chosen.Candidate.LiftId, "the decision led to this line");
            StringAssert.StartsWith("Needs     hunger ", Line(lines, "Needs"));
            StringAssert.StartsWith("Mood      ", Line(lines, "Mood"));

            // Riding: up to the lift's top.
            var rider = roster.Guests.First(g => g.State == GuestState.Riding);
            var ride = lifts.Single(l => Enumerable.Range(0, l.Operation.Chairs.Count).Any(c => Enumerable.Range(0, l.Operation.SeatsPerChair).Any(s => l.Operation.GuestOnSeat(c, s) == rider.Id)));
            lines = traffic.InspectGuest(rider.Id);
            StringAssert.StartsWith($"Now       riding {ride.Name} (chair ", Line(lines, "Now"));
            Assert.AreEqual("Heading   " + graph.LiftTop(ride.Id).Name, Line(lines, "Heading"));

            // Skiing a descent: heading where the run ends; the last decision is that run, every way down listed.
            var skier = roster.Guests.First(g => g.State == GuestState.Skiing && traffic.Movement.TryGetProgress(g.Id, out var p) && traffic.DescentOf(p.Route) != null);
            traffic.Movement.TryGetProgress(skier.Id, out var progress);
            var descent = traffic.DescentOf(progress.Route);
            lines = traffic.InspectGuest(skier.Id);
            TestContext.WriteLine(string.Join("\n", lines));
            StringAssert.StartsWith("Now       skiing a run (", Line(lines, "Now"));
            Assert.AreEqual("Heading   " + (descent.ToLift == null ? "the base" : graph.LiftBottom(descent.ToLift.Id).Name), Line(lines, "Heading"));
            var run = skier.History.LastChoice;
            Assert.AreEqual(GuestDecision.Run, skier.History.LastDecision);
            Assert.AreEqual("Decided   Run pick  " + run.Describe(trails), Line(lines, "Decided"));
            int at = lines.FindIndex(l => l.StartsWith("Decided"));
            Assert.AreEqual($"  ✓ {run.Chosen.Option.Describe(trails)}  score {run.Chosen.Score:0.00} · {100.0 * run.Chosen.Novelty:0} % new", lines[at + 1]);
            int shown = System.Math.Min(run.Options.Count, GuestInspection.MaxAlternatives);
            foreach (var o in run.Options.Where(o => !o.Suitable))
            {
                string rejected = "  ✗ " + o.Option.Describe(trails) + "  " + o.Rejected;
                if (lines.Contains(rejected)) StringAssert.StartsWith("too hard", o.Rejected);
            }

            Assert.AreEqual(shown, lines.Skip(at + 1).Take(shown + 1).Count(l => l.StartsWith("  ✓ ") || l.StartsWith("  · ") || l.StartsWith("  ✗ ")));
            if (skier.History.LastLiftChoice != null) StringAssert.StartsWith("Before    Lift pick ", Line(lines, "Before"), "the earlier lift choice, briefly");

            // Walking to a lift: the lift it chose.
            var walker = roster.Guests.FirstOrDefault(g => g.State == GuestState.Walking);
            if (walker != null)
            {
                traffic.Movement.TryGetProgress(walker.Id, out var w);
                var to = traffic.TripTo(w.Route);
                lines = traffic.InspectGuest(walker.Id);
                StringAssert.StartsWith($"Now       walking to {to.Name} (", Line(lines, "Now"));
                Assert.AreEqual($"Heading   {to.Name} queue", Line(lines, "Heading"));
            }

            Assert.IsEmpty(traffic.InspectGuest(99999), "no such guest");
        }

        [Test]
        public void Panel_SelectsTheGuestNearThePointer_OrOneAfterAnother()
        {
            _demo = new DemoResortFixture(guests: 60);
            var traffic = _demo.Traffic;
            var roster = _demo.Guests.Roster;
            traffic.AdvanceTicks(6000);
            var panel = _demo.Traffic.gameObject.AddComponent<TerrainInspectionPanel>();
            panel.Guests = _demo.Guests;
            panel.Traffic = traffic;
            try
            {
                Assert.IsEmpty(panel.GuestLines(), "nobody selected");
                var skier = roster.Guests.First(g => g.State == GuestState.Skiing);
                var at = traffic.PositionOf(skier.Id).Value;
                Assert.IsTrue(panel.SelectNearestGuest(at));
                Assert.AreEqual(skier.Id, panel.SelectedGuestId, "the guest at the pointer");
                CollectionAssert.AreEqual(traffic.InspectGuest(skier.Id), panel.GuestLines());
                Assert.IsFalse(panel.SelectNearestGuest(new Core.Spatial.MapPoint(-5000, -5000)), "nobody near");
                Assert.AreEqual(skier.Id, panel.SelectedGuestId, "the selection stays");

                var here = roster.Guests.Where(g => GuestNeeds.Present(g.State)).Select(g => g.Id).ToList();
                panel.SelectedGuestId = here[0];
                Assert.IsTrue(panel.SelectNextGuest(1));
                Assert.AreEqual(here[1], panel.SelectedGuestId);
                panel.SelectNextGuest(-1);
                panel.SelectNextGuest(-1);
                Assert.AreEqual(here[here.Count - 1], panel.SelectedGuestId, "wraps around");
            }
            finally
            {
                Object.DestroyImmediate(panel);
            }
        }

        [Test]
        public void TimedDay_InspectorShowsExpected_Leaving_AndGoneGuests()
        {
            _demo = new DemoResortFixture(guests: 80, timed: true);
            var traffic = _demo.Traffic;
            var roster = _demo.Guests.Roster;
            traffic.AdvanceTicks(1);
            var expected = roster.Guests.First(g => g.State == GuestState.Expected && g.ArrivalSeconds > 3600.0);
            var lines = traffic.InspectGuest(expected.Id);
            Assert.AreEqual("Now       expected at " + traffic.Day.TimeOfDay(expected.ArrivalSeconds), Line(lines, "Now"));
            Assert.AreEqual("Heading   the base", Line(lines, "Heading"));
            Assert.AreEqual("Decided   nothing yet", Line(lines, "Decided"));

            for (int t = 0; t < 3 * 36000 && !traffic.Departures.Any(d => d.Kind == DepartureKind.TurnedAway); t += 600) traffic.AdvanceTicks(600);
            var away = traffic.Departures.FirstOrDefault(d => d.Kind == DepartureKind.TurnedAway);
            Assert.IsNotNull(away, "someone could not afford it");
            lines = traffic.InspectGuest(away.GuestId);
            Assert.AreEqual("Now       gone: " + away.Describe(traffic.Day), Line(lines, "Now"));
            Assert.AreEqual("Heading   home", Line(lines, "Heading"));

            // End the day now: guests reaching a decision point head home and say why.
            traffic.Day = new ResortDaySettings { ClosesAtHour = 9.0 + traffic.LiftSeconds / 3600.0 };
            string reason = "the day is over (" + traffic.Day.TimeOfDay(traffic.Day.CloseSeconds) + ")";
            Guest leaving = null;
            for (int t = 0; t < 36000 && leaving == null; t += 100)
            {
                traffic.AdvanceTicks(100);
                leaving = roster.Guests.FirstOrDefault(g => GuestNeeds.Present(g.State) && traffic.LeavingReason(g.Id) != null);
            }

            Assert.IsNotNull(leaving, "someone heads home");
            Assert.AreEqual("Leaving   " + reason, Line(traffic.InspectGuest(leaving.Id), "Leaving"));
        }
    }
}
