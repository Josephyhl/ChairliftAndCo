using System;
using System.Collections.Generic;
using System.Linq;
using ChairliftCo.Core.Guests;
using ChairliftCo.Core.Simulation;
using ChairliftCo.Core.Spatial;
using NUnit.Framework;

namespace ChairliftCo.Tests.EditMode
{
    /// <summary>Step 5.3 acceptance: move by path distance — reach endpoints at different frame rates.</summary>
    public class GuestMovementTests
    {
        /// <summary>A 4-segment zigzag down the map: 100 + 141.42 + 100 + 141.42 = 482.84 m.</summary>
        static GuestRoute Zigzag() => new GuestRoute(new[]
        {
            new MapPoint(500, 900), new MapPoint(500, 800), new MapPoint(600, 700), new MapPoint(600, 600), new MapPoint(500, 500),
        }, 7);

        // Route

        [Test]
        public void Route_MeasuresDistance_AndSamplesPositionAndHeading()
        {
            var route = Zigzag();
            Assert.AreEqual(7, route.TrailId);
            Assert.AreEqual(200 + 2 * 100 * Math.Sqrt(2), route.LengthMeters, 1e-9);
            Assert.AreEqual(new MapPoint(500, 900), route.PointAt(-5));
            Assert.AreEqual(new MapPoint(500, 500), route.PointAt(1e6));

            var s = route.Sample(50);
            Assert.AreEqual(500, s.Point.East, 1e-9);
            Assert.AreEqual(850, s.Point.North, 1e-9);
            Assert.AreEqual(180, s.HeadingDegrees, 1e-9, "heading south");
            var diagonal = route.Sample(100 + 50 * Math.Sqrt(2));
            Assert.AreEqual(550, diagonal.Point.East, 1e-9);
            Assert.AreEqual(750, diagonal.Point.North, 1e-9);
            Assert.AreEqual(135, diagonal.HeadingDegrees, 1e-9, "south-east");
            Assert.AreEqual(225, route.Sample(route.LengthMeters - 1).HeadingDegrees, 1e-9, "south-west on the last leg");

            // Repeated points are dropped; a route needs length.
            var repeated = new GuestRoute(new[] { new MapPoint(0, 0), new MapPoint(0, 0), new MapPoint(3, 4), new MapPoint(3, 4) });
            Assert.AreEqual(2, repeated.Points.Count);
            Assert.AreEqual(5, repeated.LengthMeters, 1e-12);
            Assert.Throws<ArgumentException>(() => new GuestRoute(new[] { new MapPoint(1, 1), new MapPoint(1, 1) }));
            Assert.Throws<ArgumentException>(() => new GuestRoute(new[] { new MapPoint(1, 1), new MapPoint(double.NaN, 1) }));
            Assert.Throws<ArgumentNullException>(() => new GuestRoute(null));
        }

        [Test]
        public void Route_TurnRadius_IsSignedByDirection_AndMatchesACircle()
        {
            // Quarter circles of radius 30 m: clockwise (right turn) and counter-clockwise (left).
            const double r = 30;
            var right = new List<MapPoint>();
            var left = new List<MapPoint>();
            for (int i = 0; i <= 90; i++)
            {
                double a = i * Math.PI / 180;
                right.Add(new MapPoint(r - r * Math.Cos(a), r * Math.Sin(a)));   // starts north, bends east
                left.Add(new MapPoint(-r + r * Math.Cos(a), r * Math.Sin(a)));   // starts north, bends west
            }

            var cw = new GuestRoute(right);
            var ccw = new GuestRoute(left);
            // Within 3 %: the 1° polyline's segment directions are measured over ± 4 m.
            Assert.AreEqual(r, cw.TurnRadiusAt(cw.LengthMeters / 2), 0.03 * r, "right turns positive");
            Assert.AreEqual(-r, ccw.TurnRadiusAt(ccw.LengthMeters / 2), 0.03 * r, "left turns negative");
            Assert.AreEqual(double.PositiveInfinity, Zigzag().TurnRadiusAt(30), "straight");
        }

        // Movement

        [Test]
        public void Guests_AdvanceSpeedTimesTick_AndArriveExactlyAtTheEnd()
        {
            var route = Zigzag();
            var movement = new GuestMovement(0.1);
            movement.Begin(3, route, 8.0);
            movement.Begin(1, route, 10.0, 400.0);
            Assert.AreEqual(2, movement.MovingCount);
            Assert.Throws<InvalidOperationException>(() => movement.Begin(3, route, 5.0), "one route at a time");
            Assert.Throws<ArgumentOutOfRangeException>(() => movement.Begin(9, route, 0.0));
            Assert.Throws<ArgumentOutOfRangeException>(() => movement.Begin(9, route, 5.0, route.LengthMeters + 1));

            movement.Tick();
            Assert.IsTrue(movement.TryGetProgress(3, out var p3));
            Assert.AreEqual(0.8, p3.DistanceMeters, 1e-12);
            Assert.AreEqual(0.0, p3.PreviousDistanceMeters);
            Assert.AreEqual(0.4, p3.InterpolatedDistance(0.5), 1e-12);
            CollectionAssert.AreEqual(new[] { 1, 3 }, movement.Moving.Select(p => p.GuestId).ToArray(), "id order");

            // Guest 1: 82.84 m left at 10 m/s → arrives 8.284 s after start, in tick 83.
            var arrivals = new List<GuestArrival>();
            movement.Tick(200, arrivals);
            Assert.AreEqual(1, arrivals.Count);
            Assert.AreEqual(1, arrivals[0].GuestId);
            Assert.AreEqual((route.LengthMeters - 400.0) / 10.0, arrivals[0].ArrivalSeconds, 1e-9);
            Assert.AreEqual(83, arrivals[0].Tick);
            Assert.IsFalse(movement.IsMoving(1), "arrived guests leave the movement");

            // Guest 3 at 8 m/s: 482.84 m → 60.355 s, tick 604.
            arrivals.Clear();
            movement.Tick(500, arrivals);
            Assert.AreEqual(3, arrivals.Single().GuestId);
            Assert.AreEqual(route.LengthMeters / 8.0, arrivals[0].ArrivalSeconds, 1e-9);
            Assert.AreEqual(604, arrivals[0].Tick);
            Assert.AreEqual(0, movement.MovingCount);
            Assert.AreEqual(701, movement.TickCount);
            Assert.AreEqual(70.1, movement.ElapsedSeconds, 1e-9);
        }

        [Test]
        public void Stop_SetSpeed_AndStopWhere_ChangeOnlyTheGuestsNamed()
        {
            var a = Zigzag();
            var b = new GuestRoute(new[] { new MapPoint(0, 0), new MapPoint(0, 1000) }, 2);
            var movement = new GuestMovement(0.5);
            for (int id = 1; id <= 6; id++) movement.Begin(id, id % 2 == 0 ? b : a, 4.0);

            movement.SetSpeed(2, 8.0);
            movement.Tick();
            movement.TryGetProgress(2, out var fast);
            movement.TryGetProgress(4, out var normal);
            Assert.AreEqual(4.0, fast.DistanceMeters, 1e-12);
            Assert.AreEqual(2.0, normal.DistanceMeters, 1e-12);

            Assert.IsTrue(movement.Stop(5));
            Assert.IsFalse(movement.Stop(5));
            CollectionAssert.AreEqual(new[] { 2, 4, 6 }, movement.StopWhere(r => r == b));
            CollectionAssert.AreEqual(new[] { 1, 3 }, movement.Moving.Select(p => p.GuestId).ToArray());
            Assert.Throws<InvalidOperationException>(() => movement.SetSpeed(2, 3.0));
        }

        /// <summary>Frame schedules: real seconds per frame, cycling.</summary>
        static IEnumerable<(string name, Func<int, double> frame)> Schedules()
        {
            yield return ("24 fps", _ => 1.0 / 24);
            yield return ("30 fps", _ => 1.0 / 30);
            yield return ("60 fps", _ => 1.0 / 60);
            yield return ("144 fps", _ => 1.0 / 144);
            yield return ("240 fps", _ => 1.0 / 240);
            var random = new Random(53);
            var jitter = Enumerable.Range(0, 100000).Select(_ => 0.001 + random.NextDouble() * 0.249).ToArray();
            yield return ("jittery 1–250 ms", i => jitter[i % jitter.Length]);
            yield return ("10 fps with 3 s hitches", i => i % 50 == 49 ? 3.0 : 0.1);
        }

        sealed class Run
        {
            public readonly Dictionary<int, (long tick, double seconds)> Arrivals = new Dictionary<int, (long, double)>();
            public readonly Dictionary<long, double[]> Snapshots = new Dictionary<long, double[]>();
            public int Frames;
            public double MaxDrawnStep;
            public bool DrawnWentBack;
        }

        static readonly long[] SnapshotTicks = { 1, 77, 300, 512 };

        /// <summary>Six guests on the zigzag with different speeds and starts, driven by a clock fed <paramref name="frame"/>.</summary>
        static Run Drive(Func<int, double> frame, double clockSpeed, double totalRealSeconds)
        {
            var route = Zigzag();
            var clock = new SimulationClock(0.1, clockSpeed);
            var movement = new GuestMovement(clock.TickDurationSeconds);
            double[] speeds = { 4.0, 6.5, 8.0, 9.75, 11.3, 14.0 };
            double[] starts = { 0.0, 0.0, 120.0, 37.5, 300.0, 482.0 };
            for (int i = 0; i < speeds.Length; i++) movement.Begin(i + 1, route, speeds[i], starts[i]);

            var run = new Run();
            var arrivals = new List<GuestArrival>();
            var lastDrawn = new double[speeds.Length];
            double fed = 0;
            while (fed < totalRealSeconds)
            {
                double dt = Math.Min(frame(run.Frames), totalRealSeconds - fed);
                fed += dt;
                run.Frames++;
                long ticks = clock.Advance(dt);
                for (long t = 0; t < ticks; t++)
                {
                    arrivals.Clear();
                    movement.Tick(arrivals);
                    foreach (var a in arrivals) run.Arrivals[a.GuestId] = (a.Tick, a.ArrivalSeconds);
                    if (Array.IndexOf(SnapshotTicks, movement.TickCount) >= 0)
                        run.Snapshots[movement.TickCount] = Enumerable.Range(1, speeds.Length)
                            .Select(id => movement.TryGetProgress(id, out var p) ? p.DistanceMeters : route.LengthMeters).ToArray();
                }

                // What a frame would draw: between the last two ticks, never backwards, never past the end.
                for (int id = 1; id <= speeds.Length; id++)
                {
                    double drawn = movement.TryGetProgress(id, out var p) ? p.InterpolatedDistance(clock.InterpolationAlpha) : route.LengthMeters;
                    if (drawn < lastDrawn[id - 1] - 1e-9) run.DrawnWentBack = true;
                    if (drawn > route.LengthMeters + 1e-9) run.DrawnWentBack = true;
                    lastDrawn[id - 1] = Math.Max(lastDrawn[id - 1], drawn);
                }
            }

            return run;
        }

        [Test]
        public void Guests_ReachTheirEndpoints_AtTheSameTicksAndTimes_AtAnyFrameRate()
        {
            var route = Zigzag();
            double[] speeds = { 4.0, 6.5, 8.0, 9.75, 11.3, 14.0 };
            double[] starts = { 0.0, 0.0, 120.0, 37.5, 300.0, 482.0 };
            Run reference = null;
            foreach (var (name, frame) in Schedules())
            {
                var run = Drive(frame, 1.0, 130.0);
                TestContext.WriteLine($"{name}: {run.Frames} frames, arrivals " + string.Join(", ", run.Arrivals.OrderBy(a => a.Key).Select(a => $"#{a.Key} tick {a.Value.tick} ({a.Value.seconds:0.000} s)")));
                Assert.AreEqual(6, run.Arrivals.Count, name + ": everyone reached the end");
                Assert.IsFalse(run.DrawnWentBack, name + ": drawn positions only move forward and stop at the end");
                for (int i = 0; i < speeds.Length; i++)
                {
                    double expected = (route.LengthMeters - starts[i]) / speeds[i];
                    Assert.AreEqual(expected, run.Arrivals[i + 1].seconds, 1e-9, $"{name}: guest {i + 1} arrival time");
                    Assert.AreEqual((long)Math.Ceiling(expected / 0.1 - 1e-9), run.Arrivals[i + 1].tick, $"{name}: guest {i + 1} arrival tick");
                }

                if (reference == null)
                {
                    reference = run;
                    continue;
                }

                foreach (var pair in reference.Arrivals) Assert.AreEqual(pair.Value, run.Arrivals[pair.Key], $"{name}: guest {pair.Key} same as {Schedules().First().name}");
                foreach (long tick in SnapshotTicks) CollectionAssert.AreEqual(reference.Snapshots[tick], run.Snapshots[tick], $"{name}: positions at tick {tick}");
            }
        }

        [Test]
        public void FasterClock_CoversTheSameTicks_InLessRealTime()
        {
            var normal = Drive(_ => 1.0 / 60, 1.0, 130.0);
            var fast = Drive(_ => 1.0 / 60, 10.0, 13.0); // 10× speed: 13 real seconds = 130 simulated
            foreach (var pair in normal.Arrivals) Assert.AreEqual(pair.Value, fast.Arrivals[pair.Key], $"guest {pair.Key}");
            Assert.Less(fast.Frames, normal.Frames / 5);
        }

        [Test]
        public void LongSlowRoute_StaysExactOverManyTicks()
        {
            // 5 km at 0.7 m/s: 71,429 ticks of 0.1 s; accumulated distance must still end on the route's end.
            var route = new GuestRoute(new[] { new MapPoint(0, 0), new MapPoint(3000, 0), new MapPoint(3000, 2000) });
            var movement = new GuestMovement(0.1);
            movement.Begin(1, route, 0.7);
            var arrivals = new List<GuestArrival>();
            movement.Tick(80000, arrivals);
            Assert.AreEqual(1, arrivals.Count);
            Assert.AreEqual(5000.0 / 0.7, arrivals[0].ArrivalSeconds, 1e-6);
            Assert.AreEqual(71429, arrivals[0].Tick);
        }

        [Test]
        public void ManyGuestsOnOneRoute_SkiAsIfEachHadItToItself()
        {
            // Where a guest was looked up last is its own affair (Step 13.6): neither the others nor a drawing of them may change what it does.
            MapPoint[] line = Enumerable.Range(0, 240).Select(i => new MapPoint(800 + 60 * Math.Sin(i * 0.11), 1800 - 6.5 * i)).ToArray();
            double[] heights = Enumerable.Range(0, 240).Select(i => 1000 - 2.2 * i - 3 * Math.Sin(i * 0.4)).ToArray();
            GuestRoute Make() => new GuestRoute(line, 1, 30.0, heights);
            var shared = Make();
            GuestMovement together = new GuestMovement(0.1), apart = new GuestMovement(0.1);
            for (int id = 1; id <= 60; id++)
            {
                var skill = (GuestSkill)(id % 4);
                double from = id * 23.0 % 1500.0;
                together.Begin(id, shared, 4.0, from, GuestTurns.For(3, id, skill, 30.0), GuestPace.For(3, id, skill));
                apart.Begin(id, Make(), 4.0, from, GuestTurns.For(3, id, skill, 30.0), GuestPace.For(3, id, skill));
            }

            List<GuestArrival> a = new List<GuestArrival>(), b = new List<GuestArrival>();
            for (int tick = 0; tick < 6000 && apart.MovingCount > 0; tick++)
            {
                together.Tick(a);
                apart.Tick(b);
                if (tick % 7 != 0) continue;
                foreach (var p in together.Moving)
                {
                    Assert.IsTrue(apart.TryGetProgress(p.GuestId, out var q));
                    Assert.AreEqual(q.DistanceMeters, p.DistanceMeters);
                    Assert.AreEqual(q.InterpolatedPoint(0.5).East, p.InterpolatedPoint(0.5).East);
                }
            }

            Assert.AreEqual(60, a.Count);
            CollectionAssert.AreEqual(b.Select(x => (x.GuestId, x.Tick, x.ArrivalSeconds)).ToList(), a.Select(x => (x.GuestId, x.Tick, x.ArrivalSeconds)).ToList());
        }
    }
}
