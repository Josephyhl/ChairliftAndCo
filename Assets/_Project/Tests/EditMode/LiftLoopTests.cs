using System;
using System.Linq;
using ChairliftCo.Core.Lifts;
using ChairliftCo.Core.Spatial;
using ChairliftCo.Core.Terrain;
using ChairliftCo.Core.Trails;
using NUnit.Framework;

namespace ChairliftCo.Tests.EditMode
{
    /// <summary>M4 gate, in Core: lift-station trail ends and loops through merges and forks.</summary>
    public class LiftLoopTests
    {
        static readonly MapFrame Frame = MapFrame.Default;

        internal static TerrainQuery Ramp()
        {
            double tan = Math.Tan(20 * Math.PI / 180);
            var field = new HeightField(Frame, 0f);
            int n = Frame.SamplesPerSide;
            for (int row = 0; row < n; row++)
            for (int col = 0; col < n; col++)
                field[new GridCoord(col, row)] = (float)(row * Frame.SampleSpacingMeters * tan);
            return new TerrainQuery(field);
        }

        internal static BuiltLift BuildLift(LiftNetwork lifts, MapPoint lower, MapPoint upper)
        {
            var report = LiftPlacementCheck.Check(lower, upper, Ramp());
            Assert.IsFalse(report.HasErrors, string.Join("; ", report.Issues));
            int id = lifts.TakeId();
            var chairs = LiftChairSet.Place(report.Cable, LiftPreset.Double);
            var quote = LiftCost.Quote(report, chairs, 0).Value;
            var zone = ExclusionZone.Corridor(BuiltLift.ClearingName(id), ExclusionKind.Clearing, report.Lower.Value.Center, report.Upper.Value.Center, 16, 0);
            var lift = new BuiltLift(id, LiftNetwork.DefaultName(id), report, chairs, LiftCapacity.For(chairs, report.LowerStation, report.UpperStation), quote, zone, 0);
            lifts.Add(lift);
            return lift;
        }

        static MapPoint P(double e, double n) => new MapPoint(e, n);

        static TrailEnd Top(BuiltLift lift, MapPoint p) => TrailEnd.AtLift(lift.Id, true, LiftStationReach.StationName(lift, true), p);
        static TrailEnd Bottom(BuiltLift lift, MapPoint p) => TrailEnd.AtLift(lift.Id, false, LiftStationReach.StationName(lift, false), p);

        static BuiltTrail Add(TrailNetwork net, string name, MapPoint from, MapPoint to, TrailEnd? start, TrailEnd? end)
        {
            int id = net.TakeId();
            var line = new[] { from, to };
            var t = new BuiltTrail(id, line, line, 20, ExclusionZone.Path(BuiltTrail.ClearingName(id), ExclusionKind.Clearing, line, 20, 0), 0,
                name: name, start: start, end: end);
            net.Add(t);
            return t;
        }

        static double Len(MapPoint a, MapPoint b) => Math.Sqrt((a.East - b.East) * (a.East - b.East) + (a.North - b.North) * (a.North - b.North));

        [Test]
        public void StationReach_FindsTheNearestTerminal_OnlyWithinReach()
        {
            var lifts = new LiftNetwork();
            var lift = BuildLift(lifts, P(1000, 500), P(1000, 1000));
            var top = lift.Upper;
            Assert.AreSame(lift, LiftStationReach.Find(lifts, top.Center, upper: true));
            Assert.IsNull(LiftStationReach.Find(lifts, top.Center, upper: false), "the bottom station is 500 m away");
            var beside = P(top.Center.East + top.WidthMeters / 2 + LiftStationReach.ReachMeters - 1, top.Center.North);
            var away = P(top.Center.East + top.WidthMeters / 2 + LiftStationReach.ReachMeters + 1, top.Center.North);
            Assert.AreSame(lift, LiftStationReach.Find(lifts, beside, upper: true), "within reach");
            Assert.IsNull(LiftStationReach.Find(lifts, away, upper: true), "out of reach");
            Assert.IsNull(LiftStationReach.Find(null, top.Center, upper: true));

            // Two lifts: the nearer terminal wins.
            var second = BuildLift(lifts, P(1060, 500), P(1060, 1000));
            Assert.AreSame(second, LiftStationReach.Find(lifts, P(1050, 1000), upper: true));
            Assert.AreSame(lift, LiftStationReach.Find(lifts, P(1010, 1000), upper: true));
            Assert.AreEqual("Lift 2 bottom station", LiftStationReach.StationName(second, false));
        }

        [Test]
        public void Loop_FollowsAForkDownhill_AndAMerge()
        {
            var lifts = new LiftNetwork();
            var lift = BuildLift(lifts, P(1000, 500), P(1000, 1000));
            var net = new TrailNetwork();

            // A run from the top to open snow: no loop yet.
            var a = Add(net, "Upper", P(1020, 990), P(1080, 750), Top(lift, P(1020, 990)), null);
            Assert.IsNull(LiftLoops.Find(lift, net));

            // A fork 100 m down it, back to the bottom station: a loop of two runs.
            double along = 100;
            double t = along / Len(a.Centerline[0], a.Centerline[1]);
            var forkAt = P(1020 + 60 * t, 990 - 240 * t);
            var b = Add(net, "Lower", forkAt, P(1020, 510), TrailEnd.OnTrail(a.Id, along, forkAt), Bottom(lift, P(1020, 510)));
            var loop = LiftLoops.Find(lift, net);
            Assert.IsNotNull(loop);
            CollectionAssert.AreEqual(new[] { a, b }, loop.Runs.ToArray());
            Assert.AreEqual(along + Len(forkAt, P(1020, 510)), loop.SkiMeters, 1e-6, "skied: down the first run to the fork, then all of the second");
            Assert.IsTrue(loop.Working);
            Assert.AreEqual("on Lift 1's loop", LiftLoops.ServiceOf(a, lifts, net));

            // A merge: a second top run joins a run that ends at the bottom station.
            var net2 = new TrailNetwork();
            var e = Add(net2, "Valley", P(1060, 800), P(1020, 510), null, Bottom(lift, P(1020, 510)));
            var joinAt = P(1060 - 40 * 50 / Len(e.Centerline[0], e.Centerline[1]), 800 - 290 * 50 / Len(e.Centerline[0], e.Centerline[1]));
            var d = Add(net2, "Ridge", P(990, 990), joinAt, Top(lift, P(990, 990)), TrailEnd.OnTrail(e.Id, 50, joinAt));
            var merged = LiftLoops.Find(lift, net2);
            Assert.IsNotNull(merged);
            CollectionAssert.AreEqual(new[] { d, e }, merged.Runs.ToArray());
            Assert.AreEqual(Len(P(990, 990), joinAt) + Len(e.Centerline[0], e.Centerline[1]) - 50, merged.SkiMeters, 1e-6);
            StringAssert.StartsWith("Loop      Lift 1 up, ski Ridge → Valley back down (", LiftLoops.Describe(lift, net2));
        }

        [Test]
        public void Loop_NeverClimbs_ToAForkAboveWhereTheSkierCameIn()
        {
            var lifts = new LiftNetwork();
            var lift = BuildLift(lifts, P(1000, 500), P(1000, 1000));
            var net = new TrailNetwork();
            var g = Add(net, "Traverse", P(1100, 900), P(1100, 600), null, null);
            Assert.AreEqual(300, Len(g.Centerline[0], g.Centerline[1]), 1e-6);
            Add(net, "Top run", P(1010, 990), P(1100, 700), Top(lift, P(1010, 990)), TrailEnd.OnTrail(g.Id, 200, P(1100, 700)));

            // A fork 100 m along: above where the top run comes in (200 m), so out of reach.
            Add(net, "Upper exit", P(1100, 800), P(1015, 505), TrailEnd.OnTrail(g.Id, 100, P(1100, 800)), Bottom(lift, P(1015, 505)));
            Assert.IsNull(LiftLoops.Find(lift, net), "the skier would have to climb 100 m back up the traverse");

            // A fork 250 m along, below the entry: a loop through all three.
            var low = Add(net, "Lower exit", P(1100, 650), P(1018, 506), TrailEnd.OnTrail(g.Id, 250, P(1100, 650)), Bottom(lift, P(1018, 506)));
            var loop = LiftLoops.Find(lift, net);
            Assert.IsNotNull(loop);
            CollectionAssert.AreEqual(new[] { "Top run", "Traverse", "Lower exit" }, loop.Runs.Select(r => r.Name).ToArray());
            Assert.AreSame(low, loop.Runs[2]);
        }

        [Test]
        public void Loop_NeedsTheSameLift_AndItsBottomStation()
        {
            var lifts = new LiftNetwork();
            var one = BuildLift(lifts, P(1000, 500), P(1000, 1000));
            var two = BuildLift(lifts, P(1200, 500), P(1200, 1000));
            var net = new TrailNetwork();

            // From Lift 1's top to Lift 2's bottom: a way across the resort, not a loop on either lift.
            var across = Add(net, "Crossover", P(1010, 990), P(1190, 510), Top(one, P(1010, 990)), Bottom(two, P(1190, 510)));
            Assert.IsNull(LiftLoops.Find(one, net));
            Assert.IsNull(LiftLoops.Find(two, net));
            Assert.AreEqual("served by Lift 1 (no way back to a lift yet)", LiftLoops.ServiceOf(across, lifts, net));

            // Ending at a top station is not a way back to the bottom.
            Add(net, "Wrong way", P(1005, 980), P(1195, 995), Top(one, P(1005, 980)), Top(two, P(1195, 995)));
            Assert.IsNull(LiftLoops.Find(one, net));

            // A trail no lift serves.
            var open = Add(net, "Lonely", P(1500, 900), P(1500, 600), null, null);
            Assert.IsNull(LiftLoops.ServiceOf(open, lifts, net));
            Assert.IsNull(LiftLoops.ServiceOf(open, null, net));
        }
    }
}
