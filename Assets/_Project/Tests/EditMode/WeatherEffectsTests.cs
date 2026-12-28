using System;
using System.Linq;
using ChairliftCo.Core.Lifts;
using ChairliftCo.Core.Weather;
using NUnit.Framework;

namespace ChairliftCo.Tests.EditMode
{
    /// <summary>What the weather does to the demand and to each kind of lift (Step 9.8), by the owner's figures.</summary>
    public sealed class WeatherEffectsTests
    {
        static readonly WeatherEffects Effects = new WeatherEffects();

        [Test]
        public void EveryTable_IsTheOwners()
        {
            Assert.DoesNotThrow(Effects.Validate);
            void Table(WeatherStep[] table, params (double Value, double Factor)[] expected)
            {
                foreach (var (value, factor) in expected) Assert.AreEqual(factor, WeatherEffects.FactorOf(table, value), 1e-12, "at {0}", value);
            }

            Table(Effects.Snow, (0, 1.00), (0.1, 1.05), (2.9, 1.05), (3, 1.15), (7.9, 1.15), (8, 1.30), (14.9, 1.30), (15, 0.95), (24.9, 0.95), (25, 0.80), (39.9, 0.80), (40, 0.45), (59.9, 0.45));
            Table(Effects.Rain, (0, 1.00), (0.1, 0.85), (1.9, 0.85), (2, 0.70), (4.9, 0.70), (5, 0.45), (14.9, 0.45), (15, 0.20), (29.9, 0.20));
            Table(Effects.Cold, (-31, 0.50), (-30.1, 0.50), (-30, 0.80), (-20.1, 0.80), (-20, 0.95), (-15.1, 0.95), (-15, 1.05), (-5.1, 1.05), (-5, 1.00), (0, 1.00), (0.1, 0.90), (1.9, 0.90), (2, 0.75), (4.9, 0.75), (5, 0.55), (9.9, 0.55), (10, 0.30), (18, 0.30));
            Table(Effects.Gusts, (0, 1.00), (34.9, 1.00), (35, 0.95), (49.9, 0.95), (50, 0.85), (64.9, 0.85), (65, 0.65), (79.9, 0.65), (80, 0.40), (120, 0.40));
            Table(Effects.Powder, (0, 1.00), (4.9, 1.00), (5, 1.10), (9.9, 1.10), (10, 1.20), (19.9, 1.20), (20, 1.35), (29.9, 1.35), (30, 1.50), (49.9, 1.50), (50, 1.60), (90, 1.60));
            Assert.AreEqual((60.0, 30.0), (Effects.ClosingSnowCm, Effects.ClosingRainMm));
            Assert.Throws<ArgumentException>(() => new WeatherEffects { Snow = new[] { new WeatherStep(0.0, 1.0) } }.Validate());
        }

        [Test]
        public void PartsMultiply_AClosureOverridesThem_AndPowderLastsOneDay()
        {
            var calm = DayWeather.Calm;
            Assert.AreEqual(1.0, Effects.Of(calm, calm).Factor, 1e-12, "calm weather is the neutral one");
            Assert.AreEqual(1.30 * 1.05 * 0.95, Effects.Of(new DayWeather(-8, -2, 10, windKmh: 20, gustKmh: 40), calm).Factor, 1e-12);

            var dump = new DayWeather(-8, -2, 22);
            var powder = Effects.Of(calm, dump);
            Assert.AreEqual((true, 1.35, 1.35), (powder.PowderDay, powder.Powder, powder.Factor));
            Assert.IsFalse(Effects.Of(calm, calm).PowderDay, "one day later it is gone");
            Assert.AreEqual(1.20, Effects.Of(new DayWeather(-8, -2, 12), new DayWeather(-8, -2, 12)).Powder, 1e-12, "two snowy days do not add up");
            Assert.IsFalse(Effects.Of(new DayWeather(-1, 3, 0, 5), dump).PowderDay, "rain spoils it");
            Assert.IsTrue(Effects.Of(new DayWeather(-1, 3, 0, 1), dump).PowderDay, "a few drops do not");
            Assert.IsFalse(Effects.Of(calm, new DayWeather(-1, 2, 10, 6)).PowderDay, "nor is slush powder");
            Assert.IsFalse(Effects.Of(new DayWeather(-1, 6), dump).PowderDay, "nor what a warm day makes of it");

            foreach (var (weather, closure) in new[] { (new DayWeather(-8, -2, 60), WeatherClosure.Snow), (new DayWeather(2, 6, 0, 30), WeatherClosure.Rain) })
            {
                var shut = Effects.Of(weather, dump);
                Assert.AreEqual((closure, true, 0.0, false), (shut.Closure, shut.Closed, shut.Factor, shut.PowderDay), weather.ToString());
            }

            Assert.IsFalse(Effects.Of(new DayWeather(-8, -2, 59), calm).Closed);
            Assert.AreEqual(1.60, Effects.Of(calm, new DayWeather(-8, -2, 64)).Factor, 1e-12, "the day after the great storm");
        }

        [Test]
        public void EveryKindOfLift_StandsItsOwnWind()
        {
            var settings = new LiftWindSettings();
            Assert.DoesNotThrow(settings.Validate);
            foreach (var (id, slow, hold) in new[]
                     {
                         ("magic-carpet", 70, 90), ("t-bar", 65, 85), ("double", 45, 65), ("triple", 45, 65), ("fixed-quad", 50, 70), ("express-quad", 55, 75),
                         ("express-six", 60, 80), ("express-eight", 60, 80), ("gondola", 50, 70), ("3s-gondola", 80, 100),
                     })
            {
                var limits = settings.Limits[id];
                Assert.AreEqual((LiftWindState.Normal, LiftWindState.Reduced, LiftWindState.Reduced, LiftWindState.Hold), (limits.At(slow - 0.1), limits.At(slow), limits.At(hold - 0.1), limits.At(hold)), id);
            }

            foreach (var preset in LiftPreset.All) Assert.IsTrue(settings.Limits.ContainsKey(preset.Id), preset.Name + " has its limits");
            CollectionAssert.AreEqual(new[] { LiftWindState.Hold, LiftWindState.Reduced, LiftWindState.Reduced, LiftWindState.Reduced, LiftWindState.Reduced }, LiftPreset.All.Select(p => settings.Of(p).At(68.0)).ToArray(), "68 km/h: double, fixed quad, express quad, express six, gondola");
            Assert.AreEqual(settings.Other.HoldKmh, settings.Of(new LiftPreset("rope-tow", "Rope tow", 1, 2.0, 6.0, false)).HoldKmh, "a model nobody gave limits is treated with care");
        }

        static void Run(LiftOperation op, LiftWindSettings settings, Func<double, double> gust, double until, double dt = 0.5)
        {
            while (op.Seconds < until - 1e-9)
            {
                op.FeelWind(settings, gust(op.Seconds), op.Seconds, dt);
                op.AdvanceTo(Math.Min(until, op.Seconds + dt));
            }
        }

        [Test]
        public void Reduced_CarriesSixtyPercent_NotLess()
        {
            var settings = new LiftWindSettings();
            var capacity = LiftOperationTests.Double();
            var calm = new LiftOperation(capacity, 0.0, 1.0);
            var windy = new LiftOperation(capacity, 0.0, 1.0);
            Run(calm, settings, t => 44.0, 7200.0);
            Run(windy, settings, t => 50.0, 7200.0);
            Assert.AreEqual((LiftWindState.Normal, LiftWindState.Reduced, LiftState.Open), (calm.Wind, windy.Wind, windy.State));
            Assert.AreEqual(1200.0, calm.Boardings.RidersPerHour(7200.0), 1e-9);
            Assert.AreEqual(720.0, windy.Boardings.RidersPerHour(7200.0), 2.0, "sixty percent of the riders, counted at the load point");
            Assert.AreEqual(720.0, windy.RidersPerHourNow, 1e-9);
            Assert.AreEqual(capacity.DispatchIntervalSeconds / 0.6, windy.IntervalSeconds, 1e-9);
            Assert.AreEqual(capacity.RideSeconds / 0.6, windy.RideSeconds, 1e-9);
            Assert.AreEqual(calm.RidersAboard, windy.RidersAboard, 2.0, "as many chairs on the line, only slower");
            Assert.AreEqual((7200.0, 0.0), (windy.SlowSeconds, windy.HeldSeconds));
        }

        [Test]
        public void Hold_BringsTheRidersUp_StandsStill_AndGoesOnAfterTheRecovery()
        {
            var settings = new LiftWindSettings();
            var op = new LiftOperation(LiftOperationTests.Double(), 0.0, 1.0);
            double Gust(double t) => t < 1800.0 ? 30.0 : t < 5400.0 ? 70.0 : 30.0;
            Run(op, settings, Gust, 1800.0);
            int boarded = op.TotalBoarded, aboard = op.RidersAboard;
            Assert.Greater(aboard, 0);
            Run(op, settings, Gust, 1860.0);
            Assert.AreEqual((LiftState.WindHold, true, true, boarded), (op.State, op.IsOpen, op.RopeRunning, op.TotalBoarded), "nobody new, but the rope brings the others up");
            Assert.AreEqual(0.0, op.RidersPerHourNow);
            StringAssert.StartsWith("on wind hold — bringing up ", op.Describe());
            Run(op, settings, Gust, 5400.0);
            Assert.AreEqual((0, op.TotalBoarded, boarded, false), (op.RidersAboard, op.TotalUnloaded, op.TotalBoarded, op.RopeRunning), "everybody is up and the rope stands still");
            double running = op.RunningSeconds;
            Run(op, settings, Gust, 5400.0 + 1190.0);
            Assert.AreEqual((LiftState.WindHold, running), (op.State, op.RunningSeconds), "calm for less than twenty minutes is not enough");
            Run(op, settings, Gust, 7200.0);
            Assert.AreEqual((LiftState.Open, LiftWindState.Normal), (op.State, op.Wind));
            Assert.Greater(op.TotalBoarded, boarded);
            Assert.AreEqual(4800.0, op.HeldSeconds, 1.0, "an hour of wind and twenty minutes of waiting");

            // The owner's switch and the wind do not get into each other's way.
            Run(op, settings, t => 70.0, 7260.0);
            Assert.IsTrue(op.Close());
            Assert.AreEqual(LiftState.Closing, op.State);
            Assert.IsTrue(op.Open());
            Assert.AreEqual(LiftState.WindHold, op.State, "open again, but not in this wind");
            op.ClearWind();
            Assert.AreEqual(LiftState.Open, op.State);
        }

        [Test]
        public void AFlickeringWind_DoesNotSwitchALiftOnAndOff_AndTimeSlicesDoNotMatter()
        {
            var settings = new LiftWindSettings();
            double Gust(double t) => 60.0 + 10.0 * Math.Sin(t / 240.0); // above and below 65 every few minutes
            var fine = new LiftOperation(LiftOperationTests.Double(), 0.0, 1.0);
            var whole = new LiftOperation(LiftOperationTests.Double(), 0.0, 1.0);
            int changes = 0;
            var before = fine.State;
            for (double t = 0.0; t < 7200.0; t += 1.0)
            {
                foreach (var op in new[] { fine, whole }) op.FeelWind(settings, Gust(t), t, 1.0);
                for (int i = 1; i <= 10; i++) fine.AdvanceTo(t + i / 10.0);
                whole.AdvanceTo(t + 1.0);
                if (fine.State != before) changes++;
                before = fine.State;
            }

            Assert.AreEqual(1, changes, "it went on hold once and stayed there");
            Assert.AreEqual((whole.TotalBoarded, whole.TotalUnloaded, whole.HeldSeconds), (fine.TotalBoarded, fine.TotalUnloaded, fine.HeldSeconds));
            Assert.AreEqual(whole.TravelMeters, fine.TravelMeters, 1e-6);
        }

        [Test]
        public void ADaysWind_IsWorkedOutAhead_AsTheLiftsWillFollowIt()
        {
            var settings = new LiftWindSettings();
            var weather = new DayWeather(-6, 0, windKmh: 40, gustKmh: 72, gustHour: 12.0, gustHours: 3.0);
            double Gust(double t) => weather.GustAt(9.0 + t / 3600.0);
            const double Day = 7.0 * 3600.0;
            var chair = LiftWindDay.Of(settings, LiftPreset.Double, Gust, Day);
            var quad = LiftWindDay.Of(settings, LiftPreset.FixedQuad, Gust, Day);
            var six = LiftWindDay.Of(settings, LiftPreset.ExpressSix, Gust, Day);
            Assert.AreEqual((LiftWindState.Hold, LiftWindState.Hold, LiftWindState.Reduced), (chair.Worst, quad.Worst, six.Worst), "72 km/h at noon");
            Assert.Greater(chair.HeldSeconds, quad.HeldSeconds);
            Assert.AreEqual(0.0, six.HeldSeconds);
            Assert.Less(chair.FromSeconds, 3.0 * 3600.0);
            Assert.Greater(chair.ToSeconds, 3.0 * 3600.0);
            Assert.IsFalse(chair.AllDay(Day));
            Assert.IsTrue(LiftWindDay.Of(settings, LiftPreset.Double, t => 90.0, Day).AllDay(Day));

            var op = new LiftOperation(LiftOperationTests.Double(), 0.0, 1.0);
            Run(op, settings, Gust, Day, 1.0);
            Assert.AreEqual(chair.HeldSeconds, op.HeldSeconds, 120.0, "the lift itself does as was worked out");
            Assert.AreEqual(chair.SlowSeconds, op.SlowSeconds, 120.0);
        }
    }
}
