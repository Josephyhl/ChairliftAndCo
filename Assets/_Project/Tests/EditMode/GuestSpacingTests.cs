using System;
using System.Collections.Generic;
using System.Linq;
using ChairliftCo.Core.Guests;
using ChairliftCo.Core.Spatial;
using NUnit.Framework;

namespace ChairliftCo.Tests.EditMode
{
    /// <summary>Step 5.6: guests keep their distance to whoever is in their way, give way at merges and never block one for long.</summary>
    public class GuestSpacingTests
    {
        const double Tick = 0.1;

        /// <summary>A route through <paramref name="points"/> whose ground drops at <paramref name="pitchDegrees"/> along it from <paramref name="topElevation"/>.</summary>
        static GuestRoute Sloped(IReadOnlyList<MapPoint> points, double widthMeters, double pitchDegrees, double topElevation = 2000.0)
        {
            var heights = new double[points.Count];
            double s = 0.0, grade = Math.Tan(pitchDegrees * Math.PI / 180.0);
            for (int i = 0; i < points.Count; i++)
            {
                if (i > 0) s += Math.Sqrt(Math.Pow(points[i].East - points[i - 1].East, 2) + Math.Pow(points[i].North - points[i - 1].North, 2));
                heights[i] = topElevation - grade * s;
            }

            return new GuestRoute(points, 1, widthMeters, heights);
        }

        static List<MapPoint> Line(MapPoint from, MapPoint to, double step = 2.0)
        {
            double length = Math.Sqrt(Math.Pow(to.East - from.East, 2) + Math.Pow(to.North - from.North, 2));
            int n = Math.Max(1, (int)Math.Ceiling(length / step));
            return Enumerable.Range(0, n + 1).Select(i => new MapPoint(from.East + (to.East - from.East) * i / n, from.North + (to.North - from.North) * i / n)).ToList();
        }

        /// <summary>
        /// A branch from <paramref name="start"/> curving into a merge at (0, 0) (a quadratic curve arriving heading
        /// south), then the shared trunk 300 m south: two of these meet at the merge and share the trunk.
        /// </summary>
        static GuestRoute Branch(MapPoint start, double widthMeters, double pitchDegrees)
        {
            var control = new MapPoint(0, 60);
            var points = new List<MapPoint>();
            for (int i = 0; i <= 80; i++)
            {
                double t = i / 80.0, u = 1.0 - t;
                points.Add(new MapPoint(u * u * start.East + 2 * u * t * control.East, u * u * start.North + 2 * u * t * control.North));
            }

            points.AddRange(Line(new MapPoint(0, 0), new MapPoint(0, -300)).Skip(1));
            return Sloped(points, widthMeters, pitchDegrees);
        }

        static double Distance(MapPoint a, MapPoint b) => Math.Sqrt(Math.Pow(a.East - b.East, 2) + Math.Pow(a.North - b.North, 2));

        [Test]
        public void Follower_SlowsBehindASlowerGuest_KeepsItsGap_AndNeverRunsThrough()
        {
            var route = Sloped(Line(new MapPoint(0, 0), new MapPoint(600, 0)), 0.0, 20.0);
            var settings = new GuestSpacingSettings();
            foreach (bool spaced in new[] { true, false })
            {
                var movement = new GuestMovement(Tick) { Spacing = spaced ? new GuestSpacing() : null };
                var slow = GuestPace.For(1, 1, GuestSkill.Beginner);
                var fast = GuestPace.For(1, 2, GuestSkill.Expert);
                movement.Begin(1, route, slow.MinMetersPerSecond, 30.0, null, slow);
                movement.Begin(2, route, fast.MinMetersPerSecond, 0.0, null, fast);
                double smallestGap = double.MaxValue;
                bool passed = false, gaveWay = false;
                var got = new List<GuestArrival>();
                while (got.Count == 0)
                {
                    movement.Tick(got);
                    if (got.Count > 0) break;
                    movement.TryGetProgress(1, out var leader);
                    movement.TryGetProgress(2, out var follower);
                    double gap = leader.DistanceMeters - follower.DistanceMeters;
                    smallestGap = Math.Min(smallestGap, gap);
                    passed |= gap < 0.0;
                    gaveWay |= follower.IsGivingWay;
                    Assert.IsFalse(leader.IsGivingWay, "nobody is in the leader's way");
                }

                TestContext.WriteLine($"{(spaced ? "spacing" : "no spacing")}: smallest gap {smallestGap:0.00} m; passed {passed}; first arrival guest {got[0].GuestId} at {got[0].ArrivalSeconds:0.0} s");
                if (spaced)
                {
                    Assert.IsFalse(passed, "the follower never runs through the guest ahead");
                    Assert.IsTrue(gaveWay);
                    Assert.GreaterOrEqual(smallestGap, settings.MinGapMeters - 0.05, "keeps the minimum gap");
                    Assert.AreEqual(1, got[0].GuestId);
                    Assert.IsTrue(movement.TryGetProgress(2, out var behind));
                    Assert.AreEqual(GuestPace.For(1, 1, GuestSkill.Beginner).MaxMetersPerSecond, behind.SpeedMetersPerSecond, 0.3, "follows at the leader's speed");
                }
                else
                {
                    Assert.IsTrue(passed, "without spacing the expert skis straight through the beginner");
                }
            }
        }

        [Test]
        public void TwoGuestsReachingAMergeTogether_OneGivesWay_AndBothGoOn()
        {
            var left = Branch(new MapPoint(-100, 160), 0.0, 14.0);
            var right = Branch(new MapPoint(100, 160), 0.0, 14.0);
            Assert.AreEqual(left.LengthMeters, right.LengthMeters, 1e-9);
            var movement = new GuestMovement(Tick) { Spacing = new GuestSpacing() };
            movement.Begin(1, left, 8.0);
            movement.Begin(2, right, 8.0);
            double closest = double.MaxValue;
            var arrivals = new List<GuestArrival>();
            int ticks = 0;
            while (arrivals.Count < 2 && ticks++ < 2000)
            {
                movement.Tick(arrivals);
                if (movement.MovingCount < 2) continue;
                movement.TryGetProgress(1, out var a);
                movement.TryGetProgress(2, out var b);
                Assert.IsFalse(a.IsGivingWay && b.IsGivingWay, $"tick {ticks}: they never hold each other up");
                closest = Math.Min(closest, Distance(a.Route.PointAt(a.DistanceMeters), b.Route.PointAt(b.DistanceMeters)));
            }

            TestContext.WriteLine($"closest {closest:0.00} m; arrivals {string.Join(", ", arrivals.Select(x => $"{x.GuestId} at {x.ArrivalSeconds:0.00} s"))}");
            Assert.AreEqual(2, arrivals.Count, "both get through");
            Assert.AreNotEqual(arrivals[0].GuestId, arrivals[1].GuestId);
            Assert.GreaterOrEqual(closest, 1.2, "never on top of each other");
            Assert.GreaterOrEqual(arrivals[1].ArrivalSeconds - arrivals[0].ArrivalSeconds, 3.0 / 8.0 - 1e-9, "the second follows at least the minimum gap behind");
        }

        sealed class MergeRun
        {
            public readonly Dictionary<int, double> Departed = new Dictionary<int, double>();
            public readonly List<GuestArrival> Arrivals = new List<GuestArrival>();
            public readonly Dictionary<int, double> LongestGivingWay = new Dictionary<int, double>();
            public int Overlaps;
            public double Closest = double.MaxValue;
            public int MostGivingWay;
            public int MostNearMerge;
        }

        /// <summary>Guests of every skill leave both branches every <paramref name="interval"/> s for 240 s, with turns and paces, until all are down.</summary>
        static MergeRun RunMerge(bool spaced, double interval)
        {
            var left = Branch(new MapPoint(-100, 160), 16.0, 14.0);
            var right = Branch(new MapPoint(100, 160), 16.0, 14.0);
            var movement = new GuestMovement(Tick) { Spacing = spaced ? new GuestSpacing() : null };
            var run = new MergeRun();
            var skills = new[] { GuestSkill.Beginner, GuestSkill.Intermediate, GuestSkill.Advanced, GuestSkill.Expert };
            var givingSince = new Dictionary<int, double>();
            int next = 1;
            double nextLeft = 0.0, nextRight = interval / 2;
            for (long t = 0; t < 6000; t++)
            {
                double now = t * Tick;
                if (now < 240.0)
                {
                    foreach (var (route, due) in new[] { (left, nextLeft), (right, nextRight) })
                    {
                        if (now + 1e-9 < due) continue;
                        int id = next++;
                        var skill = skills[DeterministicSkill(id)];
                        var pace = GuestPace.For(9, id, skill);
                        movement.Begin(id, route, pace.MinMetersPerSecond, 0.0, GuestTurns.For(9, id, skill, route.WidthMeters), pace);
                        run.Departed[id] = now;
                        if (route == left) nextLeft += interval;
                        else nextRight += interval;
                    }
                }

                movement.Tick(run.Arrivals);
                var moving = movement.Moving.ToList();
                var points = moving.Select(m => m.InterpolatedPoint(1.0)).ToList();
                int giving = 0, nearMerge = 0;
                for (int i = 0; i < moving.Count; i++)
                {
                    var m = moving[i];
                    if (m.IsGivingWay)
                    {
                        giving++;
                        if (!givingSince.ContainsKey(m.GuestId)) givingSince[m.GuestId] = now;
                        double held = now - givingSince[m.GuestId] + Tick;
                        run.LongestGivingWay[m.GuestId] = Math.Max(run.LongestGivingWay.TryGetValue(m.GuestId, out var h) ? h : 0.0, held);
                    }
                    else givingSince.Remove(m.GuestId);

                    if (points[i].North > 0.0 && points[i].North < 40.0) nearMerge++;
                    for (int j = i + 1; j < moving.Count; j++)
                    {
                        double d = Distance(points[i], points[j]);
                        run.Closest = Math.Min(run.Closest, d);
                        if (d < 1.0) run.Overlaps++;
                    }
                }

                run.MostGivingWay = Math.Max(run.MostGivingWay, giving);
                run.MostNearMerge = Math.Max(run.MostNearMerge, nearMerge);
                if (now > 240.0 && movement.MovingCount == 0) break;
            }

            return run;
        }

        static int DeterministicSkill(int id) => (id * 7 + id / 3) % 4;

        [Test]
        public void BusyMerge_NeverBlocksForLong_AndGuestsDoNotSkiThroughEachOther()
        {
            var free = RunMerge(false, 3.0);
            var spaced = RunMerge(true, 3.0);

            double Trip(MergeRun run, int id) => run.Arrivals.First(a => a.GuestId == id).ArrivalSeconds - run.Departed[id];
            var delays = spaced.Departed.Keys.Select(id => Trip(spaced, id) - Trip(free, id)).OrderBy(d => d).ToList();
            double longestHeld = spaced.LongestGivingWay.Count > 0 ? spaced.LongestGivingWay.Values.Max() : 0.0;
            TestContext.WriteLine($"{spaced.Departed.Count} guests; without spacing {free.Overlaps} overlapping guest-ticks (closest {free.Closest:0.00} m); with spacing {spaced.Overlaps} (closest {spaced.Closest:0.00} m)");
            TestContext.WriteLine($"delay from spacing: median {delays[delays.Count / 2]:0.0} s, 95th percentile {delays[(int)(delays.Count * 0.95)]:0.0} s, most {delays.Last():0.0} s; longest giving way {longestHeld:0.0} s; at most {spaced.MostGivingWay} giving way and {spaced.MostNearMerge} within 40 m above the merge at once (without spacing {free.MostNearMerge})");

            Assert.AreEqual(spaced.Departed.Count, spaced.Arrivals.Count, "everyone gets down: the merge never blocks");
            Assert.AreEqual(free.Departed.Count, spaced.Departed.Count);
            Assert.Greater(free.Overlaps, 0, "without spacing guests ski through each other at the merge");
            Assert.Less(spaced.Overlaps, free.Overlaps / 10 + 1, "with spacing they hardly ever overlap");
            Assert.Less(longestHeld, 15.0, "nobody is held back for long at a stretch");
            Assert.Less(delays[(int)(delays.Count * 0.95)], 25.0, "hardly anyone loses much time");
            Assert.Less(delays.Last(), 45.0, "nobody is held up for good");
            Assert.LessOrEqual(spaced.MostNearMerge, free.MostNearMerge + 4, "no queue builds up above the merge");
        }

        [Test]
        public void Spacing_IsDeterministic_AndOrderIndependent()
        {
            var a = RunMerge(true, 2.5);
            var b = RunMerge(true, 2.5);
            CollectionAssert.AreEqual(a.Arrivals.Select(x => (x.GuestId, x.Tick, x.ArrivalSeconds)).ToList(), b.Arrivals.Select(x => (x.GuestId, x.Tick, x.ArrivalSeconds)).ToList());

            // The limits depend only on the agents, not their order.
            var spacing = new GuestSpacing();
            var agents = new List<SpacingAgent>();
            for (int i = 0; i < 40; i++)
            {
                double h = (i * 37 % 60 - 30) * Math.PI / 180.0;
                agents.Add(new SpacingAgent { Id = i + 1, East = i * 37 % 13 * 1.1, North = -(i * 53 % 29) * 1.3, DirectionEast = Math.Sin(h), DirectionNorth = -Math.Cos(h), Speed = 2 + i % 7 });
            }

            var forward = new double[agents.Count];
            spacing.Limits(agents, forward);
            var reversed = Enumerable.Reverse(agents).ToList();
            var backward = new double[agents.Count];
            spacing.Limits(reversed, backward);
            for (int i = 0; i < agents.Count; i++) Assert.AreEqual(forward[i], backward[agents.Count - 1 - i], $"agent {agents[i].Id}");
            Assert.Greater(forward.Count(l => !double.IsInfinity(l)), 5, "the crowd does hold some back");
            Assert.IsTrue(forward.All(l => l >= new GuestSpacingSettings().FloorMetersPerSecond), "never below the floor");
        }

        [Test]
        public void Spacing_KeepingLastTicksOrder_ComesToTheSameAsStartingAfresh()
        {
            // The same crowd tick after tick, wandering, now and then jumping about, some leaving and others coming (Step 13.6).
            var random = new Random(7);
            var kept = new GuestSpacing();
            var agents = new List<SpacingAgent>();
            int id = 0, held = 0;
            for (int tick = 0; tick < 400; tick++)
            {
                if (tick % 9 == 0 && agents.Count > 30) agents.RemoveAt(random.Next(agents.Count));
                while (agents.Count < 60 + tick % 5) agents.Add(new SpacingAgent { Id = ++id, East = random.Next(60), North = random.Next(200), Speed = 2 + random.Next(9), DesiredSpeed = 9 });
                for (int i = 0; i < agents.Count; i++)
                {
                    var a = agents[i];
                    double heading = random.NextDouble() - 0.5;
                    a.DirectionEast = Math.Sin(heading);
                    a.DirectionNorth = -Math.Cos(heading);
                    a.East += a.DirectionEast * a.Speed * 0.1;
                    a.North = tick % 50 == 49 ? random.Next(200) : a.North + a.DirectionNorth * a.Speed * 0.1;
                    a.OffsetMeters = random.NextDouble() - 0.5;
                    agents[i] = a;
                }

                double[] limits = new double[agents.Count], fresh = new double[agents.Count];
                int[] sides = new int[agents.Count], freshSides = new int[agents.Count];
                kept.Limits(agents, limits, sides);
                new GuestSpacing().Limits(agents, fresh, freshSides);
                CollectionAssert.AreEqual(fresh, limits, "tick " + tick);
                CollectionAssert.AreEqual(freshSides, sides, "tick " + tick);
                held += limits.Count(l => !double.IsInfinity(l));
            }

            Assert.Greater(held, 1000, "the crowd does hold some back");
        }
    }
}
