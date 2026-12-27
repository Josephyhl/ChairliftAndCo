using System;
using System.Collections.Generic;
using ChairliftCo.Core.Lifts;
using ChairliftCo.Core.Spatial;
using ChairliftCo.Core.Terrain;
using NUnit.Framework;

namespace ChairliftCo.Tests.EditMode
{
    /// <summary>Step 4.8 acceptance: derive dispatch and capacity — reproduce the three preset values.</summary>
    public class LiftCapacityTests
    {
        static readonly MapFrame Frame = MapFrame.Default;

        static TerrainQuery Ramp(double degrees)
        {
            double tan = Math.Tan(degrees * Math.PI / 180);
            var field = new HeightField(Frame, 0f);
            int n = Frame.SamplesPerSide;
            for (int row = 0; row < n; row++)
            for (int col = 0; col < n; col++)
                field[new GridCoord(col, row)] = (float)(row * Frame.SampleSpacingMeters * tan);
            return new TerrainQuery(field);
        }

        /// <summary>Lines of different lengths, slopes and bearings, each with stations.</summary>
        static IEnumerable<LiftPlacementReport> Lines()
        {
            var q20 = Ramp(20);
            yield return LiftPlacementCheck.Check(new MapPoint(1000, 500), new MapPoint(1000, 1000), q20);
            yield return LiftPlacementCheck.Check(new MapPoint(900, 450), new MapPoint(1150, 1000), q20);
            yield return LiftPlacementCheck.Check(new MapPoint(1000, 600), new MapPoint(1010, 777), q20);
            var q12 = Ramp(12);
            yield return LiftPlacementCheck.Check(new MapPoint(800, 300), new MapPoint(1100, 1100), q12);
        }

        static readonly LiftPreset[] Table = { LiftPreset.Double, LiftPreset.FixedQuad, LiftPreset.ExpressQuad };
        static readonly double[] TableRidersPerHour = { 1200, 2400, 2400 };

        [Test]
        public void Presets_IdealThroughput_IsTheDesignTable()
        {
            for (int i = 0; i < Table.Length; i++)
            {
                Assert.AreEqual(600.0, Table[i].DispatchesPerHour, 1e-9, Table[i].Name);
                Assert.AreEqual(TableRidersPerHour[i], Table[i].IdealRidersPerHour, 1e-9, Table[i].Name);
            }

            Assert.AreEqual(3600.0, LiftPreset.ExpressSix.IdealRidersPerHour, 1e-9, "six seats every 6 s");
            Assert.AreEqual(2880.0, LiftPreset.Gondola.IdealRidersPerHour, 1e-9, "eight seats every 10 s");
        }

        [Test]
        public void EveryLine_KeepsTheDispatchInterval_SoCapacityIsThePresets()
        {
            foreach (var report in Lines())
            {
                Assert.IsNotNull(report.Cable, "test line has a cable");
                for (int i = 0; i < Table.Length; i++)
                {
                    var preset = Table[i];
                    var set = LiftChairSet.Place(report.Cable, preset);
                    var cap = LiftCapacity.For(set, report.LowerStation, report.UpperStation);
                    string at = $"{preset.Name} on a {report.Cable.LengthMeters:0} m loop";
                    Assert.AreEqual(6.0, cap.DispatchIntervalSeconds, 1e-12, at);
                    Assert.AreEqual(TableRidersPerHour[i], cap.IdealRidersPerHour, 1e-9, at);
                    // Whole chairs fit by running a touch below the rated speed, never above it.
                    Assert.LessOrEqual(set.LineSpeedMetersPerSecond, preset.LineSpeedMetersPerSecond + 1e-12, at);
                    Assert.Greater(set.LineSpeedMetersPerSecond, preset.LineSpeedMetersPerSecond * (set.Count - 1) / set.Count, at);
                    // Riders board at the lower load anchor and leave at the upper unload anchor, on the up strand.
                    Assert.AreEqual(CablePart.UpStrand, report.Cable.Sample(cap.LoadDistanceMeters + 1e-6).Part, at);
                    Assert.AreEqual(CablePart.UpStrand, report.Cable.Sample(cap.UnloadDistanceMeters - 1e-6).Part, at);
                    Assert.Less(cap.LoadDistanceMeters, 10.0, at + ": load near the bottom");
                    Assert.Greater(cap.UnloadDistanceMeters, report.Cable.UpStrandMeters - 10.0, at + ": unload near the top");
                    Assert.AreEqual(cap.RideMeters / set.LineSpeedMetersPerSecond, cap.RideSeconds, 1e-9);
                    Assert.AreEqual(cap.RideSeconds / 6.0 * preset.Seats, cap.RidersAboardWhenFull, 1e-9);
                }

                // Faster travel shortens the ride, not the capacity.
                var fixedQuad = LiftCapacity.For(LiftChairSet.Place(report.Cable, LiftPreset.FixedQuad), report.LowerStation, report.UpperStation);
                var express = LiftCapacity.For(LiftChairSet.Place(report.Cable, LiftPreset.ExpressQuad), report.LowerStation, report.UpperStation);
                Assert.AreEqual(fixedQuad.IdealRidersPerHour, express.IdealRidersPerHour, 1e-9);
                Assert.AreEqual(0.5, express.RideSeconds / fixedQuad.RideSeconds, 0.02, "the express ride takes about half as long");
                Assert.Less(express.RidersAboardWhenFull, fixedQuad.RidersAboardWhenFull, "fewer riders hang on the line at once");
            }
        }

        /// <summary>Runs an hour of 0.1 s ticks, boarding <paramref name="ridersPerChair"/> on every chair that passes the load point.</summary>
        static ThroughputMeter RunAnHour(LiftCapacity cap, Func<ChairDispatch, int> ridersPerChair, List<ChairDispatch> all = null)
        {
            var meter = new ThroughputMeter();
            var tick = new List<ChairDispatch>();
            const double dt = 0.1;
            for (int t = 0; t < 36000; t++)
            {
                cap.DispatchesBetween(t * dt, (t + 1) * dt, tick);
                foreach (var d in tick)
                {
                    meter.Record(d.TimeSeconds, ridersPerChair(d));
                    all?.Add(d);
                }
            }

            return meter;
        }

        [Test]
        public void AnHourOfFullChairs_BoardsExactlyThePresetValues()
        {
            foreach (var report in Lines())
            for (int i = 0; i < Table.Length; i++)
            {
                var preset = Table[i];
                var set = LiftChairSet.Place(report.Cable, preset);
                var cap = LiftCapacity.For(set, report.LowerStation, report.UpperStation);
                var dispatches = new List<ChairDispatch>();
                var meter = RunAnHour(cap, d => preset.Seats, dispatches);
                string at = $"{preset.Name} on a {report.Cable.LengthMeters:0} m loop";
                Assert.AreEqual(600, meter.Boardings, at + ": one chair every 6 s");
                Assert.AreEqual(TableRidersPerHour[i], meter.RidersPerHour(3600.0), 1e-9, at);
                Assert.AreEqual((int)TableRidersPerHour[i], meter.TotalRiders, at);
                for (int k = 0; k < dispatches.Count; k++)
                {
                    var d = dispatches[k];
                    // The dispatched chair really is at the load point then, and chairs come round in order.
                    Assert.AreEqual(cap.LoadDistanceMeters, set.DistanceAt(d.ChairIndex, d.TimeSeconds), 1e-6, $"{at}: dispatch {d.Number}");
                    if (k > 0)
                    {
                        Assert.AreEqual(6.0, d.TimeSeconds - dispatches[k - 1].TimeSeconds, 1e-6, at);
                        Assert.AreEqual((dispatches[k - 1].ChairIndex - 1 + set.Count) % set.Count, d.ChairIndex, at + ": the chair behind comes next");
                        Assert.AreEqual(dispatches[k - 1].Number + 1, d.Number);
                    }
                }
            }
        }

        [Test]
        public void Throughput_ChangesWithDispatchOrOccupancy_NotWithSpeed()
        {
            var report = LiftPlacementCheck.Check(new MapPoint(1000, 500), new MapPoint(1000, 1000), Ramp(20));
            LiftCapacity Cap(LiftPreset p) => LiftCapacity.For(LiftChairSet.Place(report.Cable, p), report.LowerStation, report.UpperStation);

            // Half-full chairs: half the riders.
            var quad = Cap(LiftPreset.FixedQuad);
            Assert.AreEqual(1200.0, RunAnHour(quad, d => 2).RidersPerHour(3600.0), 1e-9, "two of four seats filled");
            Assert.AreEqual(1800.0, RunAnHour(quad, d => d.Number % 4 == 0 ? 0 : 4).RidersPerHour(3600.0), 1e-9, "every fourth chair empty");

            // Twice the dispatch interval: half the capacity.
            var slow = Cap(new LiftPreset("test-slow", "Slow quad", 4, 2.5, 12.0, false));
            Assert.AreEqual(1200.0, slow.IdealRidersPerHour, 1e-9);
            Assert.AreEqual(1200.0, RunAnHour(slow, d => 4).RidersPerHour(3600.0), 1e-9);

            // Twice the speed at the same interval: the same capacity, half the ride.
            var fast = Cap(new LiftPreset("test-fast", "Fast quad", 4, 5.0, 6.0, false));
            Assert.AreEqual(2400.0, RunAnHour(fast, d => 4).RidersPerHour(3600.0), 1e-9);
            Assert.AreEqual(0.5, fast.RideSeconds / quad.RideSeconds, 0.02);

            // Another seat count and interval follow the same formula.
            var six = Cap(new LiftPreset("test-six", "Six pack", 6, 5.0, 7.2, true));
            Assert.AreEqual(3000.0, six.IdealRidersPerHour, 1e-9);
            Assert.AreEqual(3000.0, RunAnHour(six, d => 6).RidersPerHour(3600.0), 1e-9);
        }

        [Test]
        public void Dispatches_AreSeenOnce_HoweverTheTimeIsSliced()
        {
            var report = LiftPlacementCheck.Check(new MapPoint(1000, 500), new MapPoint(1000, 1000), Ramp(20));
            var cap = LiftCapacity.For(LiftChairSet.Place(report.Cable, LiftPreset.Double), report.LowerStation, report.UpperStation);
            var whole = new List<ChairDispatch>();
            cap.DispatchesBetween(0, 600, whole);
            Assert.AreEqual(100, whole.Count);
            var sliced = new List<ChairDispatch>();
            var part = new List<ChairDispatch>();
            var rng = new Random(7);
            double t = 0;
            while (t < 600)
            {
                double next = Math.Min(600, t + rng.NextDouble() * 9);
                cap.DispatchesBetween(t, next, part);
                sliced.AddRange(part);
                t = next;
            }

            Assert.AreEqual(whole.Count, sliced.Count);
            for (int i = 0; i < whole.Count; i++) Assert.AreEqual(whole[i].Number, sliced[i].Number);
            cap.DispatchesBetween(5, 5, part);
            Assert.AreEqual(0, part.Count, "an empty window has no dispatches");
        }

        [Test]
        public void ThroughputMeter_CountsRidersInTheWindow()
        {
            var meter = new ThroughputMeter();
            meter.Record(10, 4);
            meter.Record(1800, 2);
            meter.Record(3600, 4);
            meter.Record(3601, 4);
            Assert.AreEqual(14, meter.TotalRiders);
            Assert.AreEqual(10.0, meter.RidersPerHour(3600.0), 1e-9, "(0, 3600]");
            Assert.AreEqual(14, meter.RidersBetween(1, 3601), "(1, 3601]: all four");
            Assert.AreEqual(16.0, meter.RidersPerHour(3601, 1800), 1e-9, "(1801, 3601]: 8 riders in half an hour");
            Assert.Throws<ArgumentException>(() => meter.Record(5, 1));
            Assert.Throws<ArgumentOutOfRangeException>(() => meter.Record(4000, -1));
        }
    }
}
