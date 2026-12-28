using System;
using System.Collections.Generic;
using ChairliftCo.Core.Lifts;
using ChairliftCo.Core.Spatial;
using ChairliftCo.Core.Terrain;
using NUnit.Framework;

namespace ChairliftCo.Tests.EditMode
{
    /// <summary>Step 4.10 acceptance: add controls and status — test stop, resume and removal with simulated occupancy.</summary>
    public class LiftOperationTests
    {
        static readonly MapFrame Frame = MapFrame.Default;
        static LiftCapacity _double;

        internal static LiftCapacity Double()
        {
            if (_double != null) return _double;
            double tan = Math.Tan(20 * Math.PI / 180);
            var field = new HeightField(Frame, 0f);
            int n = Frame.SamplesPerSide;
            for (int row = 0; row < n; row++)
            for (int col = 0; col < n; col++)
                field[new GridCoord(col, row)] = (float)(row * Frame.SampleSpacingMeters * tan);
            var report = LiftPlacementCheck.Check(new MapPoint(1000, 500), new MapPoint(1000, 1000), new TerrainQuery(field));
            return _double = LiftCapacity.For(LiftChairSet.Place(report.Cable, LiftPreset.Double), report.LowerStation, report.UpperStation);
        }

        static void Run(LiftOperation op, double until, double dt = 0.1)
        {
            double t = op.Seconds;
            while (t < until - 1e-9)
            {
                t = Math.Min(until, t + dt);
                op.AdvanceTo(t);
            }
        }

        static void AssertConsistent(LiftOperation op, string at)
        {
            int sum = 0;
            foreach (int r in op.RidersOnChair) sum += r;
            Assert.AreEqual(op.RidersAboard, sum, at + ": aboard = riders on chairs");
            Assert.AreEqual(op.TotalBoarded - op.TotalUnloaded, op.RidersAboard, at + ": boarded − unloaded = aboard");
        }

        [Test]
        public void Open_BoardsAtTheLoadPoint_AndUnloadsAtTheTop()
        {
            var cap = Double();
            var full = new LiftOperation(cap, 0.0, 1.0);
            Run(full, 3600);
            Assert.AreEqual(LiftState.Open, full.State);
            Assert.AreEqual(1200.0, full.Boardings.RidersPerHour(3600), 1e-9, "full chairs: the ideal throughput");
            AssertConsistent(full, "after an hour");
            // Riders sit only on chairs between the load and the unload point; every chair there is full.
            var set = cap.Chairs;
            for (int k = 0; k < set.Count; k++)
            {
                double d = set.DistanceAtTravel(k, full.TravelMeters);
                int r = full.RidersOnChair[k];
                if (r > 0) Assert.IsTrue(d >= cap.LoadDistanceMeters - 1e-6 && d <= cap.UnloadDistanceMeters + 1e-6, $"chair {k} at {d:0.0} m carries riders");
                if (d > cap.LoadDistanceMeters + 1 && d < cap.UnloadDistanceMeters - 1) Assert.AreEqual(2, r, $"chair {k} at {d:0.0} m is full");
            }

            Assert.AreEqual(cap.RidersAboardWhenFull, full.RidersAboard, 2.0, "about the riders a full line holds");

            // The default fixture fills three of every four seats: a double carries 1, 2, 1, 2, …
            var usual = new LiftOperation(cap);
            Assert.AreEqual(0.75, usual.SimulatedOccupancy);
            Assert.AreEqual(3, usual.SimulatedRiders(0) + usual.SimulatedRiders(1));
            Run(usual, 3600);
            Assert.AreEqual(900.0, usual.Boardings.RidersPerHour(3600), 1e-9);
            AssertConsistent(usual, "75 %");
        }

        [Test]
        public void Close_StopsBoarding_DrainsTheLine_ThenStopsTheRope()
        {
            var cap = Double();
            var op = new LiftOperation(cap);
            Run(op, 600);
            int aboard = op.RidersAboard;
            Assert.Greater(aboard, 0);
            Assert.IsTrue(op.Close());
            Assert.AreEqual(LiftState.Closing, op.State);
            Assert.AreEqual("closing — draining " + aboard + " riders", op.Describe());
            Assert.IsFalse(op.Close(), "already closing");
            int boarded = op.TotalBoarded;
            int last = aboard;
            double drainedBy = 600 + cap.RideSeconds + cap.DispatchIntervalSeconds;
            while (op.State == LiftState.Closing)
            {
                Run(op, op.Seconds + 0.1);
                Assert.AreEqual(boarded, op.TotalBoarded, "nobody boards a closing lift");
                Assert.LessOrEqual(op.RidersAboard, last, "the line only empties");
                last = op.RidersAboard;
                AssertConsistent(op, $"draining at {op.Seconds:0.0} s");
                Assert.Less(op.Seconds, drainedBy + 1, "drains within one ride");
            }

            Assert.AreEqual(LiftState.Closed, op.State);
            Assert.AreEqual(0, op.RidersAboard);
            Assert.AreEqual(op.TotalBoarded, op.TotalUnloaded, "everyone who boarded unloaded at the top");
            Assert.AreEqual("closed", op.Describe());
            double stoppedAt = op.TravelMeters;
            Run(op, op.Seconds + 600);
            Assert.AreEqual(stoppedAt, op.TravelMeters, "a closed lift's rope stands still");

            // Reopening boards again; closing an empty lift closes it at once.
            Assert.IsTrue(op.Open());
            Run(op, op.Seconds + 60);
            Assert.Greater(op.TotalBoarded, boarded);
            var empty = new LiftOperation(cap);
            Assert.IsTrue(empty.Close());
            Assert.AreEqual(LiftState.Closed, empty.State);
        }

        [Test]
        public void Stop_HoldsTheRopeAndItsRiders_AndResumeCarriesOn()
        {
            var cap = Double();
            var op = new LiftOperation(cap);
            Run(op, 300);
            Assert.IsTrue(op.Stop());
            Assert.AreEqual(LiftState.Stopped, op.State);
            Assert.IsFalse(op.RopeRunning);
            var riders = new List<int>(op.RidersOnChair);
            double travel = op.TravelMeters;
            int boarded = op.TotalBoarded, unloaded = op.TotalUnloaded;
            Run(op, 900);
            Assert.AreEqual(travel, op.TravelMeters, "the rope is held");
            CollectionAssert.AreEqual(riders, op.RidersOnChair, "riders stay where they are");
            Assert.AreEqual(boarded, op.TotalBoarded);
            Assert.AreEqual(unloaded, op.TotalUnloaded);
            Assert.AreEqual("stopped (rope held, " + op.RidersAboard + " aboard)", op.Describe());
            Assert.IsFalse(op.Stop(), "already stopped");
            Assert.IsFalse(op.Open(), "it was open before the stop: nothing to change");

            Assert.IsTrue(op.Resume());
            Assert.AreEqual(LiftState.Open, op.State);
            Run(op, 960);
            Assert.Greater(op.TravelMeters, travel);
            Assert.Greater(op.TotalBoarded, boarded, "boarding carries on");
            Assert.IsFalse(op.Resume(), "not stopped");

            // A stop while closing resumes the closing, which then completes.
            Assert.IsTrue(op.Close());
            Run(op, op.Seconds + 30);
            Assert.IsTrue(op.Stop());
            Assert.IsTrue(op.Resume());
            Assert.AreEqual(LiftState.Closing, op.State);
            Run(op, op.Seconds + cap.RideSeconds + 10);
            Assert.AreEqual(LiftState.Closed, op.State);
            AssertConsistent(op, "closed");

            // Closing or opening while stopped takes effect on resume.
            var held = new LiftOperation(cap);
            Run(held, 300);
            held.Stop();
            Assert.IsTrue(held.KeptOpen, "it opens again when it goes on");
            Assert.IsTrue(held.Close());
            Assert.AreEqual((LiftState.Stopped, false), (held.State, held.KeptOpen));
            held.Resume();
            Assert.AreEqual((LiftState.Closing, false), (held.State, held.KeptOpen));
        }

        [Test]
        public void Removal_IsRefusedWhileAnyoneIsAboard()
        {
            var cap = Double();
            var op = new LiftOperation(cap);
            Assert.IsTrue(op.CanRemove, "a new lift is empty");
            Run(op, 200);
            Assert.IsFalse(op.CanRemove);
            Assert.AreEqual(op.RidersAboard + " riders aboard — close it and let it drain", op.RemoveBlocker);
            op.Stop();
            Assert.IsFalse(op.CanRemove, "stopping does not empty it");
            op.Resume();
            op.Close();
            Run(op, op.Seconds + cap.RideSeconds + 10);
            Assert.AreEqual(LiftState.Closed, op.State);
            Assert.IsTrue(op.CanRemove);
            Assert.IsNull(op.RemoveBlocker);
        }

        [Test]
        public void Operation_DoesNotDependOnHowTimeIsSliced()
        {
            var cap = Double();
            var ticks = new LiftOperation(cap, 12.5);
            var slices = new LiftOperation(cap, 12.5);
            Assert.AreEqual(cap.Chairs.LineSpeedMetersPerSecond * 12.5, ticks.TravelMeters, 1e-9, "starts where the clock is");
            Run(ticks, 400);
            var rng = new Random(11);
            while (slices.Seconds < 400) slices.AdvanceTo(Math.Min(400, slices.Seconds + rng.NextDouble() * 20));
            ticks.Close();
            slices.Close();
            Run(ticks, 1200);
            while (slices.Seconds < 1200) slices.AdvanceTo(Math.Min(1200, slices.Seconds + rng.NextDouble() * 20));
            Assert.AreEqual(ticks.TotalBoarded, slices.TotalBoarded);
            Assert.AreEqual(ticks.TotalUnloaded, slices.TotalUnloaded);
            Assert.AreEqual(ticks.TravelMeters, slices.TravelMeters, 1e-6, "the rope stopped at the same place");
            CollectionAssert.AreEqual(ticks.RidersOnChair, slices.RidersOnChair);
            Assert.AreEqual(LiftState.Closed, slices.State);
        }
    }
}
