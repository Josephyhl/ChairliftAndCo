using System;
using System.Collections.Generic;
using System.Linq;
using ChairliftCo.Core.Guests;
using ChairliftCo.Core.Simulation;
using ChairliftCo.Core.Spatial;
using NUnit.Framework;

namespace ChairliftCo.Tests.EditMode
{
    /// <summary>Step 5.4 acceptance: add varied turns — remain within narrow trail bounds.</summary>
    public class GuestTurnsTests
    {
        static readonly GuestSkill[] Skills = { GuestSkill.Beginner, GuestSkill.Intermediate, GuestSkill.Advanced, GuestSkill.Expert };
        const int Seed = 20261227;

        /// <summary>Shortest distance from <paramref name="p"/> to the route's polyline.</summary>
        public static double DistanceToLine(GuestRoute route, MapPoint p)
        {
            double best = double.MaxValue;
            var pts = route.Points;
            for (int i = 0; i + 1 < pts.Count; i++)
            {
                double ax = pts[i].East, ay = pts[i].North, bx = pts[i + 1].East, by = pts[i + 1].North;
                double dx = bx - ax, dy = by - ay, len2 = dx * dx + dy * dy;
                double t = len2 > 0 ? Math.Max(0, Math.Min(1, ((p.East - ax) * dx + (p.North - ay) * dy) / len2)) : 0;
                double ex = ax + t * dx - p.East, ey = ay + t * dy - p.North;
                best = Math.Min(best, ex * ex + ey * ey);
            }

            return Math.Sqrt(best);
        }

        /// <summary>A meander 600 m down the map: x = 40 sin(2π y / 300), 2 m samples (tightest radius 57 m).</summary>
        static GuestRoute Meander(double width)
        {
            var pts = new List<MapPoint>();
            for (double y = 0; y <= 600; y += 2) pts.Add(new MapPoint(500 + 40 * Math.Sin(2 * Math.PI * y / 300), 1500 - y));
            return new GuestRoute(pts, 1, width);
        }

        /// <summary>Linked 16 m arcs turning left and right in turn (a tight switchback run), 2 m samples.</summary>
        static GuestRoute Switchbacks(double width)
        {
            const double r = 16;
            var pts = new List<MapPoint> { new MapPoint(0, 0) };
            double heading = Math.PI; // south
            double x = 0, y = 0;
            for (int arc = 0; arc < 8; arc++)
            {
                double turn = (arc % 2 == 0 ? 1 : -1) * Math.PI / 2; // quarter turns alternating
                int steps = (int)Math.Ceiling(r * Math.Abs(turn) / 2.0);
                for (int i = 0; i < steps; i++)
                {
                    heading += turn / steps;
                    double step = r * Math.Abs(turn) / steps;
                    x += step * Math.Sin(heading);
                    y += step * Math.Cos(heading);
                    pts.Add(new MapPoint(x, y));
                }

                for (int i = 0; i < 10; i++)
                {
                    x += 2 * Math.Sin(heading);
                    y += 2 * Math.Cos(heading);
                    pts.Add(new MapPoint(x, y));
                }
            }

            return new GuestRoute(pts, 2, width);
        }

        static GuestRoute Straight(double width) => new GuestRoute(new[] { new MapPoint(0, 1000), new MapPoint(0, 0) }, 3, width);

        [Test]
        public void Turns_StayInsideTheTrail_EvenOnNarrowAndTightTrails()
        {
            var cases = new List<(string name, GuestRoute route)>();
            foreach (double w in new[] { 8.0, 12.0, 24.0, 40.0, 60.0 }) cases.Add(($"meander {w} m", Meander(w)));
            foreach (double w in new[] { 8.0, 12.0, 24.0 }) cases.Add(($"switchbacks {w} m", Switchbacks(w)));

            foreach (var (name, route) in cases)
            {
                double limit = GuestTurns.MaxOffsetMeters(route.WidthMeters);
                double worst = 0, widest = 0;
                var perGuest = new List<double>();
                for (int id = 1; id <= 200; id++)
                {
                    var turns = GuestTurns.For(Seed, id, Skills[id % 4], route.WidthMeters);
                    Assert.LessOrEqual(turns.ReachMeters, limit + 1e-9);
                    double guestMax = 0;
                    for (double s = 0; s <= route.LengthMeters; s += 0.5)
                    {
                        double offset = Math.Abs(turns.OffsetAt(s, route.LengthMeters));
                        if (offset > limit + 1e-9) Assert.Fail($"{name}: guest {id} offset {offset:0.000} m at {s} m, limit {limit} m");
                        double d = DistanceToLine(route, turns.PointOn(route, s));
                        worst = Math.Max(worst, d);
                        guestMax = Math.Max(guestMax, offset);
                    }

                    perGuest.Add(guestMax);
                    widest = Math.Max(widest, guestMax);
                }

                perGuest.Sort();
                double median = perGuest[perGuest.Count / 2];
                TestContext.WriteLine($"{name}: limit {limit:0.0} m (edge at {route.WidthMeters / 2:0.0} m); farthest from the centerline {worst:0.00} m; widest swing {widest:0.00} m; median swing {median:0.00} m");
                Assert.LessOrEqual(worst, limit + 0.05, name + ": every point at least the margin inside the edge");
                Assert.Less(worst, route.WidthMeters / 2, name + ": inside the trail");
                Assert.Greater(widest, 0.75 * limit, name + ": the widest swingers use most of the trail");
            }
        }

        [Test]
        public void Turns_AreVaried_BySeedGuestAndSkill_AndReproducible()
        {
            var a = Enumerable.Range(1, 300).Select(id => GuestTurns.For(Seed, id, Skills[id % 4], 30)).ToList();
            var again = Enumerable.Range(1, 300).Select(id => GuestTurns.For(Seed, id, Skills[id % 4], 30)).ToList();
            for (int i = 0; i < a.Count; i++)
            {
                Assert.AreEqual(a[i].AmplitudeMeters, again[i].AmplitudeMeters);
                Assert.AreEqual(a[i].WavelengthMeters, again[i].WavelengthMeters);
                Assert.AreEqual(a[i].OffsetAt(123.4, 500), again[i].OffsetAt(123.4, 500));
            }

            Assert.Greater(a.Select(t => Math.Round(t.WavelengthMeters, 4)).Distinct().Count(), 295, "every guest turns its own way");
            Assert.Greater(a.Select(t => Math.Round(t.AmplitudeMeters, 4)).Distinct().Count(), 250);
            Assert.Greater(a.Count(t => t.LaneMeters > 0.5), 60, "some keep right");
            Assert.Greater(a.Count(t => t.LaneMeters < -0.5), 60, "some keep left");
            var other = GuestTurns.For(Seed + 1, 1, Skills[1], 30);
            Assert.AreNotEqual(a[0].WavelengthMeters, other.WavelengthMeters, "another seed, other turns");

            double Mean(GuestSkill skill) => a.Where((t, i) => Skills[(i + 1) % 4] == skill).Average(t => t.WavelengthMeters);
            TestContext.WriteLine($"mean wavelength: beginner {Mean(GuestSkill.Beginner):0.0} m, intermediate {Mean(GuestSkill.Intermediate):0.0}, advanced {Mean(GuestSkill.Advanced):0.0}, expert {Mean(GuestSkill.Expert):0.0}");
            Assert.Greater(Mean(GuestSkill.Beginner), Mean(GuestSkill.Intermediate));
            Assert.Greater(Mean(GuestSkill.Intermediate), Mean(GuestSkill.Advanced));
            Assert.Greater(Mean(GuestSkill.Advanced), Mean(GuestSkill.Expert));

            // Width only scales the swing: the same draws on any trail.
            var narrow = GuestTurns.For(Seed, 5, GuestSkill.Advanced, 8);
            var wide = GuestTurns.For(Seed, 5, GuestSkill.Advanced, 60);
            Assert.AreEqual(narrow.WavelengthMeters, wide.WavelengthMeters);
            Assert.LessOrEqual(narrow.ReachMeters, wide.ReachMeters);
            Assert.AreEqual(0.0, GuestTurns.For(Seed, 5, GuestSkill.Advanced, 2).ReachMeters, "narrower than the margins: straight");
        }

        [Test]
        public void Turns_StartAndEndInTheMiddle_AndAreSmoothAndRoundEnough()
        {
            var route = Straight(40);
            var settings = new GuestTurnSettings();
            double tightest = double.PositiveInfinity, tightestInside = double.PositiveInfinity;
            for (int id = 1; id <= 100; id++)
            {
                var turns = GuestTurns.For(Seed, id, Skills[id % 4], route.WidthMeters);
                Assert.AreEqual(0.0, turns.OffsetAt(0, route.LengthMeters), 1e-12, "starts on the centerline (where it joined the trail)");
                Assert.AreEqual(0.0, turns.OffsetAt(route.LengthMeters, route.LengthMeters), 1e-12, "ends on the centerline");
                Assert.Less(Math.Abs(turns.OffsetAt(1, route.LengthMeters)), 0.05);

                double previous = turns.OffsetAt(0, route.LengthMeters);
                for (double s = 0.5; s < route.LengthMeters; s += 0.5)
                {
                    double offset = turns.OffsetAt(s, route.LengthMeters);
                    Assert.Less(Math.Abs(offset - previous), 1.0, "no jumps sideways: never more than about 63° across the fall line");
                    previous = offset;
                    double r = Math.Abs(turns.TurnRadiusOn(route, s));
                    tightest = Math.Min(tightest, r);
                    if (s > turns.EaseMeters && s < route.LengthMeters - turns.EaseMeters) tightestInside = Math.Min(tightestInside, r);
                }
            }

            TestContext.WriteLine($"tightest radius {tightest:0.0} m overall, {tightestInside:0.0} m away from the ends (limit {settings.MinRadiusMeters} m)");
            Assert.GreaterOrEqual(tightestInside, 0.97 * settings.MinRadiusMeters, "turns no tighter than the minimum radius");
            Assert.GreaterOrEqual(tightest, 0.6 * settings.MinRadiusMeters, "easing in and out stays round");
        }

        [Test]
        public void TurningGuests_CoverGroundAtTheirSpeed_AndArriveTheSameAtAnyFrameRate()
        {
            var route = Meander(24);
            var turns = GuestTurns.For(Seed, 11, GuestSkill.Intermediate, route.WidthMeters);
            Assert.Greater(turns.AmplitudeMeters, 3.0);

            // Ground covered per tick ≈ speed × tick, although the centerline advances less.
            var movement = new GuestMovement(0.1);
            movement.Begin(1, route, 8.0, 0.0, turns);
            double pathLength = 0;
            var last = turns.PointOn(route, 0);
            double worstRatio = 1;
            var arrivals = new List<GuestArrival>();
            while (movement.IsMoving(1))
            {
                movement.Tick(arrivals);
                double s = movement.TryGetProgress(1, out var p) ? p.DistanceMeters : route.LengthMeters;
                var at = turns.PointOn(route, s);
                double step = Math.Sqrt((at.East - last.East) * (at.East - last.East) + (at.North - last.North) * (at.North - last.North));
                pathLength += step;
                if (movement.IsMoving(1)) worstRatio = Math.Max(worstRatio, Math.Abs(step / 0.8 - 1) + 1);
                last = at;
            }

            double arrival = arrivals.Single().ArrivalSeconds;
            TestContext.WriteLine($"centerline {route.LengthMeters:0.0} m, own line {pathLength:0.0} m; arrival {arrival:0.00} s (line / speed {pathLength / 8:0.00} s); worst step error {100 * (worstRatio - 1):0.0} %");
            Assert.Greater(pathLength, route.LengthMeters * 1.01, "the turning line is longer");
            Assert.Less(worstRatio, 1.03, "each tick covers speed × tick of ground within 3 %");
            Assert.AreEqual(pathLength / 8.0, arrival, 0.5, "arrival = own line / speed");

            // Frame rate still does not matter.
            long Arrive(double frame)
            {
                var clock = new SimulationClock(0.1);
                var m = new GuestMovement(0.1);
                m.Begin(1, route, 8.0, 0.0, turns);
                var got = new List<GuestArrival>();
                while (got.Count == 0) m.Tick(clock.Advance(frame), got);
                return got[0].Tick;
            }

            Assert.AreEqual(Arrive(1.0 / 30), Arrive(1.0 / 144));
            Assert.AreEqual(Arrive(1.0 / 30), Arrive(0.37));
        }
    }
}
