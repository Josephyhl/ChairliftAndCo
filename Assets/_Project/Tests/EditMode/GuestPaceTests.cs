using System;
using System.Collections.Generic;
using System.Linq;
using ChairliftCo.Core.Guests;
using ChairliftCo.Core.Simulation;
using ChairliftCo.Core.Spatial;
using NUnit.Framework;

namespace ChairliftCo.Tests.EditMode
{
    /// <summary>Step 5.5: speed follows the pitch of each guest's line and its skill, always within the skill's minimum and maximum.</summary>
    public class GuestPaceTests
    {
        static readonly GuestSkill[] Skills = { GuestSkill.Beginner, GuestSkill.Intermediate, GuestSkill.Advanced, GuestSkill.Expert };

        /// <summary>A straight run east with the given (length m, pitch °) sections, points every 2 m, with ground elevation.</summary>
        static GuestRoute Profile(double widthMeters, params (double length, double pitch)[] sections)
        {
            var points = new List<MapPoint>();
            var heights = new List<double>();
            double east = 0.0, height = 1000.0;
            points.Add(new MapPoint(east, 0.0));
            heights.Add(height);
            foreach (var (length, pitch) in sections)
            {
                double drop = Math.Tan(pitch * Math.PI / 180.0) * 2.0;
                for (int i = 0; i < (int)(length / 2.0); i++)
                {
                    east += 2.0;
                    height -= drop;
                    points.Add(new MapPoint(east, 0.0));
                    heights.Add(height);
                }
            }

            return new GuestRoute(points, 1, widthMeters, heights);
        }

        [Test]
        public void Route_ReadsItsPitch_OnAKnownRamp()
        {
            var ramp = Profile(20.0, (100.0, 20.0));
            Assert.IsTrue(ramp.HasElevation);
            foreach (double s in new[] { 0.0, 3.0, 50.0, 97.0, 100.0 })
                Assert.AreEqual(20.0, ramp.PitchAt(s), 1e-9, $"20° ramp at {s} m");
            Assert.AreEqual(1000.0 - Math.Tan(20.0 * Math.PI / 180.0) * 50.0, ramp.ElevationAt(50.0), 1e-9);

            var up = Profile(20.0, (60.0, -6.0));
            Assert.AreEqual(-6.0, up.PitchAt(30.0), 1e-9, "uphill reads negative");

            var flat = new GuestRoute(new[] { new MapPoint(0, 0), new MapPoint(100, 0) });
            Assert.IsFalse(flat.HasElevation);
            Assert.AreEqual(0.0, flat.PitchAt(50.0), "no elevation reads flat");

            // Repeated points are dropped with their elevation; counts must match.
            var repeated = new GuestRoute(new[] { new MapPoint(0, 0), new MapPoint(0, 0), new MapPoint(10, 0) }, 0, 0.0, new[] { 10.0, 99.0, 0.0 });
            Assert.AreEqual(10.0, repeated.ElevationAt(0.0), 1e-12);
            Assert.AreEqual(5.0, repeated.ElevationAt(5.0), 1e-12);
            Assert.Throws<ArgumentException>(() => new GuestRoute(new[] { new MapPoint(0, 0), new MapPoint(10, 0) }, 0, 0.0, new[] { 1.0 }));
            Assert.Throws<ArgumentException>(() => new GuestRoute(new[] { new MapPoint(0, 0), new MapPoint(10, 0) }, 0, 0.0, new[] { 1.0, double.NaN }));
        }

        [Test]
        public void TargetSpeeds_StayWithinEachSkillsMinimumAndMaximum_OnAnyPitch()
        {
            var settings = new GuestSpeedSettings();
            for (int seed = 1; seed <= 4; seed++)
            {
                for (int id = 1; id <= 100; id++)
                {
                    foreach (var skill in Skills)
                    {
                        var limits = settings.For(skill);
                        var pace = GuestPace.For(seed, id, skill);
                        Assert.AreEqual(limits.MinMetersPerSecond, pace.MinMetersPerSecond);
                        Assert.That(pace.MaxMetersPerSecond, Is.InRange(settings.SlowestPaceShare * limits.MaxMetersPerSecond, limits.MaxMetersPerSecond), "own maximum within the skill's");

                        double previous = 0.0;
                        for (double pitch = -40.0; pitch <= 80.0; pitch += 0.5)
                        {
                            double v = pace.TargetSpeed(pitch);
                            Assert.That(v, Is.InRange(limits.MinMetersPerSecond, limits.MaxMetersPerSecond), $"{skill} at {pitch}°");
                            Assert.GreaterOrEqual(v, previous - 1e-12, "steeper is never slower");
                            previous = v;
                            if (pitch <= settings.FlatPitchDegrees) Assert.AreEqual(pace.MinMetersPerSecond, v, "flat and uphill: the slowest speed, never stopping");
                            if (pitch >= limits.FullSpeedPitchDegrees) Assert.AreEqual(pace.MaxMetersPerSecond, v, "steep: held at the guest's fastest");
                        }

                        Assert.AreEqual(pace.MinMetersPerSecond, pace.TargetSpeed(double.NaN));
                        foreach (double from in new[] { 0.0, -5.0, 100.0, double.NaN })
                        foreach (double to in new[] { 0.0, 3.0, 100.0 })
                            Assert.That(pace.Approach(from, to, 0.1), Is.InRange(pace.MinMetersPerSecond, pace.MaxMetersPerSecond), "approach is clamped too");
                    }
                }
            }
        }

        [Test]
        public void Paces_DifferByGuestAndSkill_AndRepeatForTheSameSeed()
        {
            var settings = new GuestSpeedSettings();
            var bySkill = new Dictionary<GuestSkill, List<GuestPace>>();
            foreach (var skill in Skills) bySkill[skill] = Enumerable.Range(1, 400).Select(id => GuestPace.For(7, id, skill)).ToList();

            double previousMean = 0.0;
            foreach (var skill in Skills)
            {
                var paces = bySkill[skill];
                double meanMax = paces.Average(p => p.MaxMetersPerSecond);
                double at15 = paces.Average(p => p.TargetSpeed(15.0));
                TestContext.WriteLine($"{skill}: {settings.For(skill).MinMetersPerSecond:0.0}–{settings.For(skill).MaxMetersPerSecond:0.0} m/s, own maximum {paces.Min(p => p.MaxMetersPerSecond):0.00}–{paces.Max(p => p.MaxMetersPerSecond):0.00} (mean {meanMax:0.00}); mean speed at 15° {at15:0.00} m/s ({at15 * 3.6:0} km/h)");
                Assert.Greater(paces.Select(p => Math.Round(p.MaxMetersPerSecond, 6)).Distinct().Count(), 390, "every guest has its own pace");
                Assert.Greater(at15, previousMean, "better skiers go faster on the same slope");
                previousMean = at15;
            }

            for (int id = 1; id <= 50; id++)
                Assert.AreEqual(GuestPace.For(7, id, GuestSkill.Advanced).MaxMetersPerSecond, GuestPace.For(7, id, GuestSkill.Advanced).MaxMetersPerSecond, "same seed, same pace");
            Assert.Greater(Enumerable.Range(1, 50).Count(id => GuestPace.For(7, id, GuestSkill.Advanced).MaxMetersPerSecond != GuestPace.For(8, id, GuestSkill.Advanced).MaxMetersPerSecond), 45, "another seed, other paces");
        }

        [Test]
        public void MovingGuests_FollowThePitch_WithinTheirLimits_AndChangeSpeedSmoothly()
        {
            // Flat start, a 32° wall (steeper than every skill's full-speed pitch), an 8° cruise, a short climb, flat runout.
            var route = Profile(30.0, (60.0, 0.0), (200.0, 32.0), (160.0, 8.0), (60.0, -3.0), (60.0, 0.0));
            const double tick = 0.1;
            var settings = new GuestSpeedSettings();
            var arrivals = new Dictionary<(GuestSkill, bool), double>();

            foreach (var skill in Skills)
            {
                foreach (bool turning in new[] { false, true })
                {
                    var pace = GuestPace.For(3, 11, skill);
                    var turns = turning ? GuestTurns.For(3, 11, skill, route.WidthMeters) : GuestTurns.None;
                    var movement = new GuestMovement(tick);
                    movement.Begin(11, route, pace.MinMetersPerSecond, 0.0, turns, pace);
                    var got = new List<GuestArrival>();
                    double previous = pace.MinMetersPerSecond, fastestOnWall = 0.0, slowestOnClimb = double.MaxValue;
                    while (got.Count == 0)
                    {
                        Assert.IsTrue(movement.TryGetProgress(11, out var before));
                        movement.Tick(got);
                        if (got.Count > 0) break;
                        Assert.IsTrue(movement.TryGetProgress(11, out var p));
                        double v = p.SpeedMetersPerSecond;
                        Assert.That(v, Is.InRange(settings.For(skill).MinMetersPerSecond, settings.For(skill).MaxMetersPerSecond), $"{skill} at {p.DistanceMeters:0} m");
                        Assert.LessOrEqual(v - previous, settings.AccelerationMetersPerSecondSquared * tick + 1e-9, "speeds up gradually");
                        Assert.LessOrEqual(previous - v, settings.BrakingMetersPerSecondSquared * tick + 1e-9, "slows down gradually");
                        Assert.LessOrEqual(Math.Abs(pace.LinePitchDegrees(route, turns, before.DistanceMeters)), Math.Abs(route.PitchAt(before.DistanceMeters)) + 1e-9, "turning flattens the line");
                        if (before.DistanceMeters > 180.0 && before.DistanceMeters < 250.0) fastestOnWall = Math.Max(fastestOnWall, v);
                        if (before.DistanceMeters > 470.0 && before.DistanceMeters < 480.0) slowestOnClimb = Math.Min(slowestOnClimb, v);
                        previous = v;
                    }

                    arrivals[(skill, turning)] = got[0].ArrivalSeconds;
                    TestContext.WriteLine($"{skill}{(turning ? " turning" : "")}: own maximum {pace.MaxMetersPerSecond:0.00} m/s; fastest on the wall {fastestOnWall:0.00}; slowest on the climb {slowestOnClimb:0.00}; arrival {got[0].ArrivalSeconds:0.0} s");
                    if (!turning) Assert.AreEqual(pace.MaxMetersPerSecond, fastestOnWall, 1e-9, "straight down a wall steeper than full-speed pitch: held at its fastest");
                    else Assert.LessOrEqual(fastestOnWall, pace.MaxMetersPerSecond + 1e-9);
                    Assert.Less(slowestOnClimb, pace.TargetSpeed(8.0), "slows on the climb");
                    Assert.GreaterOrEqual(slowestOnClimb, pace.MinMetersPerSecond, "but never below its slowest");
                }
            }

            for (int i = 1; i < Skills.Length; i++)
                Assert.Less(arrivals[(Skills[i], false)], arrivals[(Skills[i - 1], false)], $"{Skills[i]} beats {Skills[i - 1]} down the same run");
            foreach (var skill in Skills)
                Assert.Greater(arrivals[(skill, true)], arrivals[(skill, false)], $"{skill}: turning is slower (longer line, gentler pitch)");
        }

        [Test]
        public void PacedArrivals_AreTheSame_AtAnyFrameRate()
        {
            var route = Profile(24.0, (40.0, 2.0), (240.0, 18.0), (80.0, 5.0));
            var pace = GuestPace.For(5, 2, GuestSkill.Intermediate);
            var turns = GuestTurns.For(5, 2, GuestSkill.Intermediate, route.WidthMeters);

            (long, double) Arrive(double frame)
            {
                var clock = new SimulationClock(0.1);
                var m = new GuestMovement(0.1);
                m.Begin(2, route, pace.MinMetersPerSecond, 0.0, turns, pace);
                var got = new List<GuestArrival>();
                while (got.Count == 0) m.Tick(clock.Advance(frame), got);
                return (got[0].Tick, got[0].ArrivalSeconds);
            }

            var at30 = Arrive(1.0 / 30);
            Assert.AreEqual(at30, Arrive(1.0 / 144));
            Assert.AreEqual(at30, Arrive(0.37));
        }
    }
}
