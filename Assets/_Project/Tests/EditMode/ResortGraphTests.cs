using System;
using System.Collections.Generic;
using System.Linq;
using ChairliftCo.Core.Routing;
using ChairliftCo.Core.Spatial;
using ChairliftCo.Core.Terrain;
using ChairliftCo.Core.Trails;
using NUnit.Framework;

namespace ChairliftCo.Tests.EditMode
{
    /// <summary>Step 6.2 acceptance: build directed connections — crossing lines stay separate without a junction.</summary>
    public class ResortGraphTests
    {
        static MapPoint P(double e, double n) => new MapPoint(e, n);

        static double Dist(MapPoint a, MapPoint b) => Math.Sqrt((a.East - b.East) * (a.East - b.East) + (a.North - b.North) * (a.North - b.North));

        static BuiltTrail Trail(TrailNetwork net, string name, TrailEnd? start, TrailEnd? end, params MapPoint[] line)
        {
            int id = net.TakeId();
            var t = new BuiltTrail(id, line, line, 16, ExclusionZone.Path(BuiltTrail.ClearingName(id), ExclusionKind.Clearing, line, 16, 0), 0, name: name, start: start, end: end);
            net.Add(t);
            return t;
        }

        /// <summary>Trails whose pieces can be skied from <paramref name="from"/> by following edges.</summary>
        static HashSet<int> TrailsReachable(ResortGraph g, ResortNode from)
        {
            var seen = new HashSet<int> { from.Index };
            var trails = new HashSet<int>();
            var todo = new Queue<ResortNode>();
            todo.Enqueue(from);
            while (todo.Count > 0)
            {
                foreach (var e in g.OutOf(todo.Dequeue()))
                {
                    if (e.Kind == ResortEdgeKind.Trail) trails.Add(e.TrailId);
                    if (seen.Add(e.To.Index)) todo.Enqueue(e.To);
                }
            }

            return trails;
        }

        /// <summary>Trails with an edge touching the node.</summary>
        static HashSet<int> TrailsAt(ResortGraph g, ResortNode node) =>
            new HashSet<int>(g.OutOf(node).Concat(g.Into(node)).Where(e => e.Kind == ResortEdgeKind.Trail).Select(e => e.TrailId));

        static bool SegmentsCross(MapPoint a, MapPoint b, MapPoint c, MapPoint d)
        {
            double Cross(MapPoint o, MapPoint p, MapPoint q) => (p.East - o.East) * (q.North - o.North) - (p.North - o.North) * (q.East - o.East);
            double d1 = Cross(c, d, a), d2 = Cross(c, d, b), d3 = Cross(a, b, c), d4 = Cross(a, b, d);
            return (d1 > 0) != (d2 > 0) && (d3 > 0) != (d4 > 0) && d1 != 0 && d2 != 0 && d3 != 0 && d4 != 0;
        }

        static bool LinesCross(IReadOnlyList<MapPoint> a, IReadOnlyList<MapPoint> b)
        {
            for (int i = 0; i + 1 < a.Count; i++)
            for (int j = 0; j + 1 < b.Count; j++)
                if (SegmentsCross(a[i], a[i + 1], b[j], b[j + 1])) return true;
            return false;
        }

        static bool Joined(BuiltTrail a, BuiltTrail b) =>
            a.Start.IsJunction && a.Start.TrailId == b.Id || a.End.IsJunction && a.End.TrailId == b.Id ||
            b.Start.IsJunction && b.Start.TrailId == a.Id || b.End.IsJunction && b.End.TrailId == a.Id;

        [Test]
        public void CrossingTrails_ShareNoPlace_UntilAJunctionJoinsThem()
        {
            var net = new TrailNetwork();
            var north = Trail(net, "North Face", null, null, P(500, 900), P(500, 500));      // straight down
            var cross = Trail(net, "Cross Cut", null, null, P(300, 760), P(700, 640));       // crosses it at about (500, 700)
            Assert.IsTrue(LinesCross(north.Centerline, cross.Centerline));

            var g = ResortGraph.Build(net, null);
            Assert.AreEqual(1 + 4, g.Nodes.Count, "the base and four open ends: no node where they cross");
            Assert.AreEqual(2, g.CountOf(ResortEdgeKind.Trail));
            Assert.IsTrue(g.Nodes.All(n => TrailsAt(g, n).Count <= 1), "no place has pieces of both trails");
            CollectionAssert.AreEquivalent(new[] { north.Id }, TrailsReachable(g, g.PiecesOf(north.Id)[0].From));
            CollectionAssert.AreEquivalent(new[] { cross.Id }, TrailsReachable(g, g.PiecesOf(cross.Id)[0].From));

            // A deliberate link: forks from North Face at 100 m, merges into Cross Cut at 300 m.
            var link = Trail(net, "Link", TrailEnd.OnTrail(north.Id, 100, P(500, 800)), TrailEnd.OnTrail(cross.Id, 300, P(587.4, 673.8)), P(500, 800), P(587.4, 673.8));
            // A merge into North Face lower down, and one that crosses the link without touching it.
            var merge = Trail(net, "Merge", null, TrailEnd.OnTrail(north.Id, 300, P(500, 600)), P(400, 650), P(500, 600));
            var stray = Trail(net, "Stray", null, null, P(520, 760), P(600, 820));
            Assert.IsTrue(LinesCross(link.Centerline, stray.Centerline));

            g = ResortGraph.Build(net, null);
            TestContext.WriteLine(g.SummaryLine());
            foreach (var e in g.Edges) TestContext.WriteLine(e);

            // North Face is now three pieces: top → fork at 100 m → merge at 300 m → bottom.
            var pieces = g.PiecesOf(north.Id);
            Assert.AreEqual(3, pieces.Count);
            Assert.AreEqual(new[] { 0.0, 100.0, 300.0 }, pieces.Select(p => p.FromMeters).ToArray());
            Assert.AreEqual(new[] { 100.0, 300.0, 400.0 }, pieces.Select(p => p.ToMeters).ToArray());
            Assert.AreEqual(400.0, pieces.Sum(p => p.LengthMeters), 1e-9);
            for (int i = 0; i + 1 < pieces.Count; i++) Assert.AreSame(pieces[i].To, pieces[i + 1].From, "pieces chain");
            Assert.AreSame(pieces[0].To, g.PiecesOf(link.Id)[0].From, "the link starts at the fork");
            Assert.AreSame(pieces[1].To, g.PiecesOf(merge.Id).Last().To, "the merge ends at the junction");
            Assert.AreEqual(ResortNodeKind.Junction, pieces[0].To.Kind);
            Assert.AreEqual("North Face at 100 m", pieces[0].To.Name);

            // Cross Cut gets its junction at 300 m; the link reaches it, so from the top of North Face both are skiable.
            Assert.AreEqual(2, g.PiecesOf(cross.Id).Count);
            Assert.AreSame(g.PiecesOf(link.Id).Last().To, g.PiecesOf(cross.Id)[0].To);
            CollectionAssert.AreEquivalent(new[] { north.Id, link.Id, cross.Id }, TrailsReachable(g, pieces[0].From));

            // Directed: from the bottom of Cross Cut nothing leads back up; the stray stays alone.
            Assert.AreEqual(0, g.OutOf(g.PiecesOf(cross.Id).Last().To).Count);
            CollectionAssert.AreEquivalent(new[] { stray.Id }, TrailsReachable(g, g.PiecesOf(stray.Id)[0].From));
            Assert.IsFalse(TrailsReachable(g, pieces[0].From).Contains(stray.Id), "crossing the link does not join it");
            Assert.IsTrue(g.Nodes.Where(n => TrailsAt(g, n).Contains(stray.Id)).All(n => TrailsAt(g, n).Count == 1));
        }

        [Test]
        public void JunctionsAtATrailsEnds_AreItsOwnEnds_AndStationSitesAreShared()
        {
            var net = new TrailNetwork();
            var main = Trail(net, "Main", TrailEnd.AtStation(StarterSites.TopStationZone, P(500, 900)), TrailEnd.AtStation(StarterSites.BasePadZone, P(500, 300)), P(500, 900), P(500, 300));
            // Forks at Main's very start, merges at its very end, and a trail that leaves the starter top station too.
            var early = Trail(net, "Early", TrailEnd.OnTrail(main.Id, 0, P(500, 900)), TrailEnd.OnTrail(main.Id, 600, P(500, 300)), P(500, 900), P(400, 600), P(500, 300));
            var other = Trail(net, "Other", TrailEnd.AtStation(StarterSites.TopStationZone, P(505, 900)), null, P(505, 900), P(700, 600));
            // A chain of forks at starts: it resolves to the same place.
            var chained = Trail(net, "Chained", TrailEnd.OnTrail(early.Id, 0, P(500, 900)), TrailEnd.OnTrail(early.Id, 200, P(450, 750)), P(500, 900), P(450, 750));

            var g = ResortGraph.Build(net, null);
            foreach (var e in g.Edges) TestContext.WriteLine(e);
            var top = g.PiecesOf(main.Id)[0].From;
            Assert.AreEqual(ResortNodeKind.Station, top.Kind);
            Assert.AreEqual(StarterSites.TopStationZone, top.Name);
            Assert.AreSame(top, g.PiecesOf(early.Id)[0].From, "a fork at the very start leaves from the start itself");
            Assert.AreSame(top, g.PiecesOf(other.Id)[0].From, "one station site is one place");
            Assert.AreSame(top, g.PiecesOf(chained.Id)[0].From);
            Assert.AreSame(g.Base, g.PiecesOf(main.Id).Last().To, "the base pad is the base");
            Assert.AreSame(g.Base, g.PiecesOf(early.Id).Last().To, "a merge at the very end arrives where the trail ends");
            Assert.AreEqual(1, g.PiecesOf(main.Id).Count, "no zero-length pieces at the ends");
            Assert.AreEqual(2, g.PiecesOf(early.Id).Count, "Early splits where Chained merges");
            Assert.AreEqual(ResortNodeKind.Open, g.PiecesOf(other.Id)[0].To.Kind);
            Assert.AreEqual("Other end", g.PiecesOf(other.Id)[0].To.Name);
            Assert.AreEqual(1, g.CountOf(ResortNodeKind.Open));
            Assert.IsTrue(g.Edges.All(e => e.From != e.To));
            Assert.AreEqual("Network   4 places · 0 lifts up · 5 trail pieces · 0 walks · 1 open end", g.SummaryLine());

            var empty = ResortGraph.Build(null, null);
            Assert.AreEqual(1, empty.Nodes.Count);
            Assert.AreEqual(ResortNodeKind.Base, empty.Base.Kind);
            Assert.AreEqual(0, empty.PiecesOf(42).Count);
            Assert.Throws<ArgumentOutOfRangeException>(() => ResortGraph.Build(net, null, null, new ResortGraphSettings { StationWalkMeters = -1 }));
        }

        [Test]
        public void DemoResort_LiftsGoUp_TrailsGoDown_WalksPair_AndCrossingsStaySeparate()
        {
            using var demo = new DemoResortFixture(guests: 0);
            var trails = demo.Trails.Network;
            var lifts = demo.Lifts.Lifts;
            var pad = demo.View.GetComponent<Runtime.Vegetation.ForestView>().StarterSites.Base.Pad;
            var g = ResortGraph.Build(trails, lifts, pad);
            var query = demo.View.Query;
            TestContext.WriteLine(g.SummaryLine());
            foreach (var e in g.Edges.Where(e => e.Kind != ResortEdgeKind.Trail)) TestContext.WriteLine(e);
            foreach (var lift in lifts.Lifts)
                TestContext.WriteLine($"{lift.Name}: bottom {pad.DistanceTo(lift.Lower.Center):0} m from the base pad, top at {query.HeightAt(lift.Upper.Center):0} m"
                    + string.Concat(lifts.Lifts.Where(o => o != lift).Select(o => $"; to {o.Name} bottom {Dist(lift.Lower.Center, o.Lower.Center):0} m, top {Dist(lift.Upper.Center, o.Upper.Center):0} m")));

            // Lifts: one ride each, bottom station up to top station.
            Assert.AreEqual(lifts.Count, g.CountOf(ResortEdgeKind.Lift));
            foreach (var e in g.Edges.Where(e => e.Kind == ResortEdgeKind.Lift))
            {
                Assert.AreEqual(ResortNodeKind.LiftBottom, e.From.Kind);
                Assert.AreEqual(ResortNodeKind.LiftTop, e.To.Kind);
                Assert.AreEqual(e.LiftId, e.From.LiftId);
                Assert.AreEqual(e.LiftId, e.To.LiftId);
                Assert.Greater(query.HeightAt(e.To.Point) - query.HeightAt(e.From.Point), 20.0, e.ToString());
            }

            // Trails: each one a chain of pieces from 0 to its length, going down overall; no piece climbs much.
            Assert.AreEqual(trails.Count, trails.Trails.Count(t => g.PiecesOf(t.Id).Count > 0));
            double maxRise = double.NegativeInfinity;
            foreach (var t in trails.Trails)
            {
                var pieces = g.PiecesOf(t.Id);
                double length = ResortGraph.Length(t.Centerline);
                Assert.AreEqual(0.0, pieces[0].FromMeters, t.Name);
                Assert.AreEqual(length, pieces.Last().ToMeters, 1e-9, t.Name);
                for (int i = 0; i + 1 < pieces.Count; i++)
                {
                    Assert.AreSame(pieces[i].To, pieces[i + 1].From, t.Name);
                    Assert.AreEqual(pieces[i].ToMeters, pieces[i + 1].FromMeters, 1e-9, t.Name);
                }

                foreach (var p in pieces)
                {
                    double rise = query.HeightAt(ResortGraph.PointAlong(t.Centerline, p.ToMeters)) - query.HeightAt(ResortGraph.PointAlong(t.Centerline, p.FromMeters));
                    maxRise = Math.Max(maxRise, rise);
                    Assert.Less(rise, 3.0, p.ToString());
                }

                // Runs come down the mountain; connectors only glide across the base area.
                Assert.Greater(query.HeightAt(t.Centerline[0]) - query.HeightAt(t.Centerline[t.Centerline.Count - 1]), t.IsConnector ? 0.5 : 10.0, t.Name + " goes down");
            }

            TestContext.WriteLine($"largest rise over one trail piece: {maxRise:0.00} m");

            // Direction at the stations: nothing skis into a top station; only connectors ski out of a bottom station.
            var byId = trails.Trails.ToDictionary(t => t.Id);
            foreach (var n in g.Nodes)
            {
                if (n.Kind == ResortNodeKind.LiftTop)
                    Assert.IsTrue(g.Into(n).All(e => e.Kind != ResortEdgeKind.Trail), n.Name);
                if (n.Kind == ResortNodeKind.LiftBottom)
                    Assert.IsTrue(g.OutOf(n).All(e => e.Kind != ResortEdgeKind.Trail || byId[e.TrailId].IsConnector), n.Name);
                if (n.Kind != ResortNodeKind.LiftBottom)
                    Assert.IsTrue(g.OutOf(n).All(e => e.Kind != ResortEdgeKind.Lift), n.Name);
            }

            // Every junction is one a trail end made deliberately, and every junction end has its node.
            foreach (var n in g.Nodes.Where(n => n.Kind == ResortNodeKind.Junction))
                Assert.IsTrue(trails.Trails.Any(t => t.Start.IsJunction && t.Start.TrailId == n.TrailId && Math.Abs(t.Start.DistanceMeters - n.DistanceMeters) < 1e-6
                                                  || t.End.IsJunction && t.End.TrailId == n.TrailId && Math.Abs(t.End.DistanceMeters - n.DistanceMeters) < 1e-6), n.Name);
            int junctionEnds = trails.Trails.Count(t => t.Start.IsJunction) + trails.Trails.Count(t => t.End.IsJunction);
            Assert.Greater(junctionEnds, 10);
            Assert.AreEqual(0, g.CountOf(ResortNodeKind.Open), "every demo trail end joins something");

            // Connectors: three, each from one lift's bottom station to another's.
            var connectors = trails.Trails.Where(t => t.IsConnector).ToArray();
            Assert.AreEqual(3, connectors.Length);
            foreach (var c in connectors)
            {
                Assert.AreSame(g.LiftBottom(c.Start.LiftId), g.PiecesOf(c.Id)[0].From, c.Name);
                Assert.AreSame(g.LiftBottom(c.End.LiftId), g.PiecesOf(c.Id).Last().To, c.Name);
                Assert.AreNotEqual(c.Start.LiftId, c.End.LiftId, c.Name);
            }

            // Walks come in pairs, and the base reaches only the lift bottoms right beside it (Step 6.5a): the lifts
            // farther west are reached by connectors.
            var walks = g.Edges.Where(e => e.Kind == ResortEdgeKind.Walk).ToArray();
            foreach (var w in walks) Assert.IsTrue(walks.Any(b => b.From == w.To && b.To == w.From), w.ToString());
            int near = 0;
            foreach (var lift in lifts.Lifts)
            {
                bool beside = pad.DistanceTo(lift.Lower.Center) <= new ResortGraphSettings().BaseWalkMeters;
                if (beside) near++;
                Assert.AreEqual(beside, g.OutOf(g.Base).Any(e => e.Kind == ResortEdgeKind.Walk && e.To == g.LiftBottom(lift.Id)), lift.Name + (beside ? " is a walk from the base" : " is too far to walk to"));
            }

            Assert.AreEqual(3, near, "Starter, Schoolhouse and Meadow Doubles stand beside the base");
            Assert.AreEqual(2 * near, walks.Length, "no other walks: the stations are far apart");

            // Crossings: trails whose centerlines cross with no junction between them share no place.
            int crossings = 0;
            var list = trails.Trails.ToArray();
            for (int i = 0; i < list.Length; i++)
            for (int j = i + 1; j < list.Length; j++)
            {
                if (Joined(list[i], list[j]) || !LinesCross(list[i].Centerline, list[j].Centerline)) continue;
                crossings++;
                TestContext.WriteLine("crossing without a junction: " + list[i].Name + " × " + list[j].Name);
                foreach (var n in g.Nodes.Where(n => n.Kind == ResortNodeKind.Junction))
                {
                    var at = TrailsAt(g, n);
                    Assert.IsFalse(at.Contains(list[i].Id) && at.Contains(list[j].Id), list[i].Name + " and " + list[j].Name + " meet at " + n.Name);
                }
            }

            TestContext.WriteLine(crossings + " crossings without a junction in the demo");

            // The same resort gives the same graph.
            var again = ResortGraph.Build(trails, lifts, pad);
            CollectionAssert.AreEqual(g.Edges.Select(e => e.ToString()).ToArray(), again.Edges.Select(e => e.ToString()).ToArray());
        }
    }
}
