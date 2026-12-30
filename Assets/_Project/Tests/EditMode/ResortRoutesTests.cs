using System;
using System.Linq;
using ChairliftCo.Core.Lifts;
using ChairliftCo.Core.Routing;
using ChairliftCo.Core.Spatial;
using ChairliftCo.Core.Terrain;
using ChairliftCo.Core.Trails;
using NUnit.Framework;

namespace ChairliftCo.Tests.EditMode
{
    /// <summary>Step 6.3 acceptance: find reachable paths — flag disconnected exits.</summary>
    public class ResortRoutesTests
    {
        static MapPoint P(double e, double n) => new MapPoint(e, n);

        static BuiltTrail Trail(TrailNetwork net, string name, TrailEnd? start, TrailEnd? end, params MapPoint[] line)
        {
            int id = net.TakeId();
            var t = new BuiltTrail(id, line, line, 16, ExclusionZone.Path(BuiltTrail.ClearingName(id), ExclusionKind.Clearing, line, 16, 0), 0, name: name, start: start, end: end);
            net.Add(t);
            return t;
        }

        static TrailEnd Top(MapPoint p) => TrailEnd.AtStation(StarterSites.TopStationZone, p);
        static TrailEnd BasePad(MapPoint p) => TrailEnd.AtStation(StarterSites.BasePadZone, p);

        [Test]
        public void DeadEnds_AreFlagged_WithTheExitWhereGuestsWouldBeStranded()
        {
            var net = new TrailNetwork();
            var main = Trail(net, "Main", Top(P(500, 900)), BasePad(P(500, 300)), P(500, 900), P(500, 300));
            var alt = Trail(net, "Long Way", Top(P(500, 900)), BasePad(P(500, 300)), P(500, 900), P(300, 600), P(500, 300));
            var lost = Trail(net, "Lost", Top(P(500, 900)), null, P(500, 900), P(800, 700));
            var spur = Trail(net, "Spur", TrailEnd.OnTrail(main.Id, 200, P(500, 700)), null, P(500, 700), P(650, 600));
            var into = Trail(net, "Into Lost", TrailEnd.OnTrail(main.Id, 100, P(500, 800)), TrailEnd.OnTrail(lost.Id, 150, P(625, 817)), P(500, 800), P(625, 817));
            var stray = Trail(net, "Stray", null, BasePad(P(520, 300)), P(900, 500), P(520, 300));
            var shortcut = Trail(net, "Shortcut", TrailEnd.OnTrail(main.Id, 300, P(500, 600)), TrailEnd.OnTrail(main.Id, 500, P(500, 400)), P(500, 600), P(450, 500), P(500, 400));

            var g = ResortGraph.Build(net, null);
            var top = g.PiecesOf(main.Id)[0].From;
            var reach = ResortReach.Of(g, top, g.Base);
            var issues = reach.Issues(net, null);
            foreach (var i in issues) TestContext.WriteLine(i.Kind + ": " + i + " (at " + (i.Place?.Name ?? "-") + ")");

            Assert.AreEqual(4, issues.Count);
            Assert.AreEqual("Lost ends on open terrain", issues.Single(i => i.TrailId == lost.Id).ToString());
            Assert.AreEqual(ResortNodeKind.Open, issues.Single(i => i.TrailId == lost.Id).Place.Kind);
            Assert.AreEqual("Spur ends on open terrain", issues.Single(i => i.TrailId == spur.Id).ToString());
            Assert.AreEqual("Into Lost joins Lost, which leads nowhere back", issues.Single(i => i.TrailId == into.Id).ToString());
            Assert.AreEqual(RouteIssueKind.NoWayBack, issues.Single(i => i.TrailId == into.Id).Kind);
            var strayIssue = issues.Single(i => i.TrailId == stray.Id);
            Assert.AreEqual(RouteIssueKind.Unreachable, strayIssue.Kind);
            Assert.IsNull(strayIssue.Place);
            Assert.IsFalse(issues.Any(i => i.TrailId == main.Id || i.TrailId == alt.Id || i.TrailId == shortcut.Id), "routes that lead back are fine");

            // Stranded places: the dead ends and the junction on Lost (nothing from there reaches the base).
            var stranded = reach.Stranded().Select(n => n.Name).ToArray();
            TestContext.WriteLine("stranded: " + string.Join(", ", stranded));
            CollectionAssert.AreEquivalent(new[] { "Lost at 150 m", "Lost end", "Spur end" }, stranded);
            Assert.IsTrue(reach.Returns(top) && reach.Reaches(g.Base));

            // The shortest way down is Main; it avoids the curved shortcut and the long way.
            var path = ResortPaths.Shortest(g, top, g.Base);
            Assert.AreEqual("ski Main", path.Describe(net));
            Assert.AreEqual(600.0, path.Meters, 1e-9);
            Assert.AreEqual(5, path.Edges.Count, "Main's five pieces (split at 100, 200, 300 and 500 m)");
            Assert.IsNull(ResortPaths.Shortest(g, top, g.PiecesOf(stray.Id)[0].From), "nothing leads up to Stray's start");
            Assert.IsNull(ResortPaths.Shortest(g, g.PiecesOf(lost.Id).Last().To, g.Base));

            // Main blocked: the shortcut alone does not help; the long way does.
            Func<ResortEdge, bool> noMain = e => e.TrailId != main.Id;
            var around = ResortPaths.Shortest(g, top, g.Base, noMain);
            Assert.AreEqual("ski Long Way", around.Describe(net));
            Assert.Greater(around.Meters, 700);
            var blocked = ResortReach.Of(g, top, g.Base, noMain);
            Assert.IsFalse(blocked.Issues(net, null).Any(i => i.TrailId == main.Id), "a filtered trail is not reported itself");
            Assert.IsTrue(blocked.Issues(net, null).Any(i => i.TrailId == spur.Id && i.Kind == RouteIssueKind.Unreachable), "what only Main led to is cut off");

            // A cost function changes the choice: make Main very slow.
            var slow = ResortPaths.Shortest(g, top, g.Base, null, e => e.TrailId == main.Id ? 10 * e.LengthMeters : e.LengthMeters);
            Assert.AreEqual("ski Long Way", slow.Describe(net));
            Assert.Throws<ArgumentException>(() => ResortPaths.Shortest(g, top, g.Base, null, e => -1));
            Assert.AreEqual("stay", ResortPaths.Shortest(g, top, top).Describe(net));
        }

        [Test]
        public void DemoResort_EveryLiftAndTrailIsReachableAndLeadsBack_AndSkillGroupsAndClosuresAreChecked()
        {
            using var demo = new DemoResortFixture(guests: 0);
            var trails = demo.Trails.Network;
            var lifts = demo.Lifts.Lifts;
            var pad = demo.View.GetComponent<Runtime.Vegetation.ForestView>().StarterSites.Base.Pad;
            var g = ResortGraph.Build(trails, lifts, pad);
            var open = ResortPaths.OpenLifts(lifts);
            Assert.IsTrue(lifts.Lifts.All(l => l.Operation.State == LiftState.Open), "the demo opens its lifts");

            // Everyone: every lift and trail can be reached from the base and leads back; nobody is stranded.
            var all = ResortReach.FromBase(g, open);
            CollectionAssert.IsEmpty(all.Issues(trails, lifts));
            CollectionAssert.IsEmpty(all.Stranded());
            Assert.AreEqual("Routes    from the base: 5 lifts and 24 trails, all lead back", all.SummaryLine(trails, lifts));
            foreach (var t in trails.Trails)
            {
                var pieces = g.PiecesOf(t.Id);
                var there = ResortPaths.Shortest(g, g.Base, pieces[0].From, open);
                var back = ResortPaths.Shortest(g, pieces.Last().To, g.Base, open);
                Assert.IsNotNull(there, t.Name);
                Assert.IsNotNull(back, t.Name);
                TestContext.WriteLine($"{t.Name}: {there.Describe(trails)} | ski {t.Name} | {back.Describe(trails)}");
            }

            var up = ResortPaths.Shortest(g, g.Base, g.LiftTop(2), open);
            // The Summit Express stands too far from the base to walk to: guests walk to the Schoolhouse Double and
            // glide down the Express Link connector (Step 6.5a).
            Assert.AreEqual("walk to Lift 4 bottom station → ski Express Link → ride Lift 2", up.Describe(trails));
            var down = ResortPaths.Shortest(g, g.LiftTop(2), g.Base, open);
            StringAssert.EndsWith("walk to Base", down.Describe(trails));
            Assert.AreEqual(down.Edges.Select(e => e.Index), ResortPaths.Shortest(g, g.LiftTop(2), g.Base, open).Edges.Select(e => e.Index), "the same route every time");

            // Beginners (green runs only): Lifts 4 and 5 serve them; the other tops have no green way back to the base
            // (the long green runs from the summit and the west shoulder end at Lift 3 or on a blue run).
            var beginners = ResortReach.FromBase(g, ResortPaths.Both(open, ResortPaths.TrailsUpTo(trails, DifficultyLevel.Green)));
            var issues = beginners.Issues(trails, lifts);
            foreach (var i in issues) TestContext.WriteLine("beginners: " + i.Kind + ": " + i);
            Assert.IsFalse(issues.Any(i => i.LiftId == 4 || i.LiftId == 5), "the beginner lifts work for beginners");
            Assert.AreEqual(lifts.Find(1).Name + " has no run from its top station", issues.Single(i => i.LiftId == 1).ToString());
            foreach (int id in new[] { 2, 3 })
                Assert.AreEqual(lifts.Find(id).Name + " has no way back to the base from its top", issues.Single(i => i.LiftId == id).ToString());
            Assert.AreEqual("Ridgeline joins Pine Hollow, which leads nowhere back", issues.Single(i => i.Subject == "Ridgeline").ToString());
            Assert.AreEqual("Upper Traverse joins Birch Run, which leads nowhere back", issues.Single(i => i.Subject == "Upper Traverse").ToString());
            foreach (string green in new[] { "Easy Street", "Schoolhouse Loop", "Meadow", "Meadow Loop" })
                Assert.IsFalse(issues.Any(i => i.Subject == green), green);
            Assert.IsFalse(issues.Any(i => trails.FindByName(i.Subject)?.Difficulty.Level > DifficultyLevel.Green), "runs too hard for the group are not reported");

            // The Summit Express closed: it is not reported, but the summit runs are now out of reach.
            Func<ResortEdge, bool> noSummit = e => e.Kind != ResortEdgeKind.Lift || e.LiftId != 2;
            var closed = ResortReach.FromBase(g, noSummit).Issues(trails, lifts);
            foreach (var i in closed) TestContext.WriteLine("summit closed: " + i.Kind + ": " + i);
            Assert.IsFalse(closed.Any(i => i.LiftId == 2));
            foreach (var t in trails.Trails.Where(t => t.Start.Kind == TrailEndKind.Lift && t.Start.IsUpperStation && t.Start.LiftId == 2))
                Assert.AreEqual(RouteIssueKind.Unreachable, closed.Single(i => i.TrailId == t.Id).Kind, t.Name);
            Assert.IsTrue(closed.All(i => i.Kind == RouteIssueKind.Unreachable), "closing a lift strands nobody already below it");

            // Both runs from the Meadow Double removed: its top becomes a disconnected exit.
            Assert.IsTrue(trails.Remove(trails.FindByName("Meadow").Id));
            Assert.IsTrue(trails.Remove(trails.FindByName("Meadow Loop").Id));
            var cut = ResortReach.FromBase(ResortGraph.Build(trails, lifts, pad), open);
            var meadow = cut.Issues(trails, lifts).Single();
            Assert.AreEqual(lifts.Find(5).Name + " has no run from its top station", meadow.ToString());
            Assert.AreEqual(ResortNodeKind.LiftTop, meadow.Place.Kind);
            Assert.AreEqual(5, meadow.Place.LiftId);
            CollectionAssert.AreEqual(new[] { meadow.Place.Index }, cut.Stranded().Select(n => n.Index).ToArray());
            Assert.AreEqual("Routes    1 cut off: " + lifts.Find(5).Name + " has no run from its top station", cut.SummaryLine(trails, lifts));
        }
    }
}
