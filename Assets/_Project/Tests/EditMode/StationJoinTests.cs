using System.Linq;
using ChairliftCo.Core.Lifts;
using ChairliftCo.Core.Routing;
using ChairliftCo.Core.Spatial;
using ChairliftCo.Core.Terrain;
using ChairliftCo.Core.Trails;
using NUnit.Framework;

namespace ChairliftCo.Tests.EditMode
{
    /// <summary>D121: trail ends near a lift's stations are joined to it, whichever was built first and however many lifts stand there.</summary>
    public class StationJoinTests
    {
        static MapPoint P(double e, double n) => new MapPoint(e, n);

        static BuiltTrail Trail(TrailNetwork net, string name, TrailEnd? start, TrailEnd? end, params MapPoint[] line)
        {
            int id = net.TakeId();
            var t = new BuiltTrail(id, line, line, 20, ExclusionZone.Path(BuiltTrail.ClearingName(id), ExclusionKind.Clearing, line, 20, 0), 0,
                difficulty: new DifficultyRating(DifficultyLevel.Green, DifficultyLevel.Green, DifficultyFactor.Pitch, 2, 3, 10, 0, 0, 0), name: name, start: start, end: end);
            net.Add(t);
            return t;
        }

        // The stations of a lift from (1000, 500) to (1000, 1000) are 16 m wide and 12 m long.
        static BuiltLift Lift(LiftNetwork lifts, double east = 1000) => LiftLoopTests.BuildLift(lifts, P(east, 500), P(east, 1000));

        static (TrailEndKind, int, bool) Of(TrailEnd e) => (e.Kind, e.LiftId, e.IsUpperStation);

        [Test]
        public void ALiftBuiltAfterTheTrails_TakesTheEndsInReach_AndNoOthers()
        {
            var net = new TrailNetwork();
            var near = Trail(net, "Near", null, null, P(1045, 1000), P(1100, 750), P(1045, 500)); // 37 m from both stations
            var far = Trail(net, "Far", null, null, P(1055, 1000), P(1150, 750), P(1055, 500)); // 47 m
            var site = Trail(net, "Site", TrailEnd.AtStation("Starter top station", P(980, 1000)), TrailEnd.AtStation(StarterSites.BasePadZone, P(980, 500)), P(980, 1000), P(900, 750), P(980, 500));
            var lifts = new LiftNetwork();
            int changes = 0;
            net.Changed += _ => changes++;
            Assert.IsFalse(net.JoinLifts(lifts), "no lifts, nothing to join");
            var lift = Lift(lifts);
            Assert.IsNull(LiftLoops.Find(lift, net));

            Assert.IsTrue(net.JoinLifts(lifts));
            Assert.AreEqual(1, changes);
            Assert.AreEqual((TrailEndKind.Lift, lift.Id, true), Of(near.Start));
            Assert.AreEqual((TrailEndKind.Lift, lift.Id, false), Of(near.End));
            Assert.AreEqual("Lift 1 top station", near.Start.StationName);
            Assert.AreEqual((1045.0, 1000.0), (near.Start.Point.East, near.Start.Point.North), "the trail itself stays where it is");
            Assert.IsFalse(near.IsConnector);
            Assert.AreEqual((TrailEndKind.Open, TrailEndKind.Open), (far.Start.Kind, far.End.Kind), "out of reach");
            Assert.AreEqual((TrailEndKind.Lift, lift.Id, true), Of(site.Start), "a station site had no lift yet");
            Assert.AreEqual(TrailEndKind.Station, site.End.Kind, "the base stays the base");

            Assert.AreEqual("Near", LiftLoops.Find(lift, net).Runs.Single().Name);
            Assert.IsFalse(net.JoinLifts(lifts), "all joined already");
            Assert.AreEqual(1, changes);
        }

        [Test]
        public void AConnector_BecomesARun_WhenALiftArrivesAtItsTop_AndNoTrailLiesAtOneStationWithBothEnds()
        {
            var lifts = new LiftNetwork();
            var upper = Lift(lifts);
            var net = new TrailNetwork();
            var link = Trail(net, "Link", TrailEnd.AtLift(upper.Id, false, "Lift 1 bottom station", P(1010, 500)), null, P(1010, 500), P(1010, 100));
            Assert.IsTrue(link.IsConnector);
            Assert.IsFalse(net.JoinLifts(lifts));
            var lower = LiftLoopTests.BuildLift(lifts, P(1040, 90), P(1040, 480));
            Assert.IsTrue(net.JoinLifts(lifts));
            Assert.AreEqual((TrailEndKind.Lift, lower.Id, true), Of(link.Start), "guests get off here now");
            Assert.AreEqual((TrailEndKind.Lift, lower.Id, false), Of(link.End));
            Assert.IsFalse(link.IsConnector);

            var small = Trail(net, "Small", null, null, P(980, 520), P(980, 490));
            net.JoinLifts(lifts);
            Assert.AreEqual((TrailEndKind.Lift, upper.Id, false), Of(small.End));
            Assert.IsFalse(small.Start.IsSameStation(small.End), "it leads from nowhere to the lift, not from the lift to itself");
        }

        [Test]
        public void ALiftTakenDown_LeavesItsEndsToTheLiftBesideIt_OrToTheStationSite()
        {
            var lifts = new LiftNetwork();
            Lift(lifts);
            Lift(lifts, 1030);
            var net = new TrailNetwork();
            var run = Trail(net, "Run", null, null, P(1010, 990), P(1080, 750), P(1010, 510));
            net.JoinLifts(lifts);
            Assert.AreEqual((TrailEndKind.Lift, 1, true), Of(run.Start), "the nearer one");

            lifts.Remove(1);
            net.LiftRemoved(1);
            net.JoinLifts(lifts);
            Assert.AreEqual((TrailEndKind.Lift, 2, true), Of(run.Start));
            Assert.AreEqual((TrailEndKind.Lift, 2, false), Of(run.End));

            lifts.Remove(2);
            net.LiftRemoved(2, _ => ("Starter top station", null));
            Assert.IsFalse(net.JoinLifts(lifts));
            Assert.AreEqual((TrailEndKind.Station, "Starter top station"), (run.Start.Kind, run.Start.StationName));
            Assert.AreEqual(TrailEndKind.Open, run.End.Kind);
            Assert.IsTrue(run.Start.IsFree && run.End.IsFree);
        }

        [Test]
        public void TwoLiftsSideBySide_ShareTheSameRun()
        {
            var lifts = new LiftNetwork();
            var one = Lift(lifts);
            var two = Lift(lifts, 1035);
            var away = Lift(lifts, 1200);
            var net = new TrailNetwork();
            var run = Trail(net, "Run", null, null, P(1005, 990), P(920, 750), P(1005, 510));
            net.JoinLifts(lifts);
            Assert.AreEqual(one.Id, run.Start.LiftId);
            var graph = ResortGraph.Build(net, lifts);
            foreach (var lift in new[] { one, two })
            {
                Assert.AreEqual("Run", LiftLoops.Find(lift, net, graph)?.Runs.Single().Name, lift.Name);
                StringAssert.StartsWith("Loop      " + lift.Name + " up, ski Run back down", LiftLoops.Describe(lift, net, graph));
                CollectionAssert.AreEqual(new[] { run.Id }, RunOptions.From(graph, graph.LiftTop(lift.Id), net).SelectMany(o => o.Pieces).Select(e => e.TrailId).Distinct().ToArray(), "guests of " + lift.Name + " ski it");
            }

            Assert.IsNull(LiftLoops.Find(away, net, graph));
            CollectionAssert.IsEmpty(RunOptions.From(graph, graph.LiftTop(away.Id), net));
            StringAssert.Contains("none yet", LiftLoops.Describe(away, net, graph));
        }

        [Test]
        public void EndsOnAnotherTrail_AreJoinedToTheStationBesideThemToo()
        {
            // "Old" passes both stations and has its ends elsewhere; "New" forks from it at the top and runs back into it at the bottom.
            var net = new TrailNetwork();
            var old = Trail(net, "Old", null, null, P(1030, 1100), P(1030, 400));
            Trail(net, "New", TrailEnd.OnTrail(old.Id, 110, P(1030, 990)), TrailEnd.OnTrail(old.Id, 590, P(1030, 510)), P(1030, 990), P(1130, 750), P(1030, 510));
            var lifts = new LiftNetwork();
            var lift = Lift(lifts);
            Assert.IsFalse(net.JoinLifts(lifts), "they stay on the trail they are on");
            var graph = ResortGraph.Build(net, lifts);
            var loop = LiftLoops.Find(lift, net, graph);
            Assert.IsNotNull(loop);
            Assert.AreEqual("Old", loop.Runs.Single().Name, "straight down from the one place to the other");
            Assert.AreEqual(480.0, loop.SkiMeters, 1e-6);
            var ways = RunOptions.From(graph, graph.LiftTop(lift.Id), net);
            CollectionAssert.AreEquivalent(new[] { "Old", "New" }, ways.SelectMany(o => o.Pieces).Select(e => net.Find(e.TrailId).Name).Distinct().ToArray(), "guests choose between the two");
            Assert.IsTrue(ways.All(o => o.Destination == graph.LiftBottom(lift.Id)));
        }
    }
}
