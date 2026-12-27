using System;
using System.Collections.Generic;
using System.Linq;
using ChairliftCo.Core.Lifts;
using NUnit.Framework;

namespace ChairliftCo.Tests.EditMode
{
    /// <summary>
    /// Step 5.7 acceptance: form a boarding queue — confirm first-in order. Step 5.8: board and ride — no
    /// occupied seat has two guests. On the 4.10 test double (2 seats, a chair every 6 s).
    /// </summary>
    public class LiftQueueTests
    {
        /// <summary>Records every boarding and unloading; optionally sends unloaded guests straight back to the queue.</summary>
        sealed class Recorder : ILiftRiders
        {
            public readonly List<LiftRider> Boardings = new List<LiftRider>();
            public readonly List<LiftRider> Unloadings = new List<LiftRider>();
            public readonly Dictionary<(int chair, int seat), int> Seated = new Dictionary<(int, int), int>();
            public readonly HashSet<int> Aboard = new HashSet<int>();
            public double RejoinAfterSeconds = -1; // < 0: unloaded guests leave
            public readonly List<(int guest, double at)> Pending = new List<(int, double)>();
            public int Violations;

            public void Boarded(LiftOperation lift, LiftRider rider)
            {
                if (Seated.ContainsKey((rider.ChairIndex, rider.Seat))) Violations++; // a second guest on an occupied seat
                if (!Aboard.Add(rider.GuestId)) Violations++; // the same guest on two seats
                Seated[(rider.ChairIndex, rider.Seat)] = rider.GuestId;
                Boardings.Add(rider);
            }

            public void Unloaded(LiftOperation lift, LiftRider rider)
            {
                if (!Seated.TryGetValue((rider.ChairIndex, rider.Seat), out int who) || who != rider.GuestId) Violations++;
                Seated.Remove((rider.ChairIndex, rider.Seat));
                Aboard.Remove(rider.GuestId);
                Unloadings.Add(rider);
                if (RejoinAfterSeconds >= 0) Pending.Add((rider.GuestId, rider.Seconds + RejoinAfterSeconds));
            }

            /// <summary>Guests whose descent is over rejoin the queue at that time, in order.</summary>
            public void Rejoin(LiftOperation lift, double upTo)
            {
                Pending.Sort((a, b) => a.at != b.at ? a.at.CompareTo(b.at) : a.guest.CompareTo(b.guest));
                int n = 0;
                while (n < Pending.Count && Pending[n].at <= upTo)
                {
                    lift.Queue.Join(Pending[n].guest, Pending[n].at);
                    n++;
                }

                Pending.RemoveRange(0, n);
            }
        }

        [Test]
        public void Queue_IsFirstInFirstOut_AndCountsWaits()
        {
            var q = new LiftQueue();
            for (int id = 1; id <= 6; id++) Assert.IsTrue(q.Join(id, id * 10.0));
            Assert.IsFalse(q.Join(3, 99.0), "a guest is in the queue once");
            Assert.AreEqual(6, q.Count);
            Assert.AreEqual(0, q.PositionOf(1));
            Assert.AreEqual(5, q.PositionOf(6));
            Assert.AreEqual(-1, q.PositionOf(7));
            Assert.AreEqual(20.0, q.FrontWaitSeconds(30.0), 1e-12);

            var taken = new List<int>();
            Assert.AreEqual(2, q.TakeFront(2, 70.0, taken));
            CollectionAssert.AreEqual(new[] { 1, 2 }, taken, "first in, first out");
            Assert.AreEqual((60.0 + 50.0) / 2, q.MeanWaitSeconds, 1e-12);
            Assert.AreEqual(60.0, q.LongestWaitSeconds, 1e-12);

            Assert.IsTrue(q.Leave(4));
            Assert.IsFalse(q.Leave(4));
            Assert.IsTrue(q.Join(1, 80.0), "back in the queue after boarding");
            taken.Clear();
            Assert.AreEqual(4, q.TakeFront(10, 90.0, taken));
            CollectionAssert.AreEqual(new[] { 3, 5, 6, 1 }, taken, "the guest who left is skipped, the one who rejoined is last");
            Assert.AreEqual(0, q.Count);
            Assert.AreEqual(0, q.TakeFront(2, 100.0, taken));
            Assert.Throws<ArgumentOutOfRangeException>(() => q.Join(0, 0.0));
        }

        [Test]
        public void Guests_BoardInTheOrderTheyJoined_UpToTheSeatsOfEachChair()
        {
            var cap = LiftOperationTests.Double();
            var op = new LiftOperation(cap);
            var rec = new Recorder();
            op.Riders = rec;
            var joined = new List<int>();
            for (int i = 0; i < 25; i++)
            {
                int id = 101 + (i * 37) % 50; // ids not in numeric order
                op.Queue.Join(id, i * 0.5);
                joined.Add(id);
            }

            Run(op, cap.Chairs.LapSeconds * 1.5, rec);

            CollectionAssert.AreEqual(joined, rec.Boardings.Select(b => b.GuestId).ToList(), "boarding order is queue order");
            CollectionAssert.AreEqual(joined, rec.Unloadings.Select(u => u.GuestId).ToList(), "chairs unload in the order they loaded");
            Assert.AreEqual(0, rec.Violations);
            Assert.AreEqual(0, op.Queue.Count);
            Assert.AreEqual(0, op.RidersAboard);
            Assert.AreEqual(25, op.TotalBoarded);

            // Two per chair from the front (the last chair takes the odd one), seats filled from seat 0.
            var byChair = rec.Boardings.GroupBy(b => (b.ChairIndex, b.Seconds)).ToList();
            Assert.AreEqual(13, byChair.Count);
            Assert.IsTrue(byChair.Take(12).All(g => g.Count() == 2 && g.Select(b => b.Seat).SequenceEqual(new[] { 0, 1 })));
            Assert.AreEqual(1, byChair.Last().Count());
            var times = byChair.Select(g => g.Key.Seconds).ToList();
            for (int i = 1; i < times.Count; i++)
                Assert.AreEqual(cap.Chairs.HeadwaySeconds, times[i] - times[i - 1], 1e-6, "one chair per dispatch interval");
        }

        [Test]
        public void ManyLaps_NoOccupiedSeatHoldsTwoGuests_AndEveryGuestIsInOnePlace()
        {
            var cap = LiftOperationTests.Double();
            var op = new LiftOperation(cap);
            var rec = new Recorder { RejoinAfterSeconds = 95.0 };
            op.Riders = rec;
            const int guests = 120;
            for (int id = 1; id <= guests; id++) op.Queue.Join(id, 0.0);

            var random = new Random(5);
            double t = 0.0, until = 3 * 3600.0;
            int maxQueue = 0;
            while (t < until)
            {
                t = Math.Min(until, t + 0.02 + random.NextDouble() * 0.6);
                op.AdvanceTo(t);
                rec.Rejoin(op, t);
                maxQueue = Math.Max(maxQueue, op.Queue.Count);

                // One place each: queue, chair or skiing (pending rejoin); seats agree with the counts.
                Assert.AreEqual(guests, op.Queue.Count + op.RidersAboard + rec.Pending.Count, $"t {t:0.0}: everyone accounted for");
                int seated = 0;
                for (int c = 0; c < cap.Chairs.Count; c++)
                {
                    int onChair = 0;
                    for (int s = 0; s < op.SeatsPerChair; s++)
                        if (op.GuestOnSeat(c, s) > 0) onChair++;
                    Assert.AreEqual(op.RidersOnChair[c], onChair, $"t {t:0.0}: chair {c} riders = occupied seats");
                    seated += onChair;
                }

                Assert.AreEqual(op.RidersAboard, seated);
            }

            int laps = rec.Boardings.Count;
            TestContext.WriteLine($"{laps} boardings in 3 h, {laps * 3600.0 / until:0} riders/h (ideal {cap.Chairs.Preset.IdealRidersPerHour:0}); longest queue {maxQueue}; mean wait {op.Queue.MeanWaitSeconds:0} s, longest {op.Queue.LongestWaitSeconds:0} s");
            Assert.AreEqual(0, rec.Violations, "no seat ever held two guests and no guest sat on two seats");
            Assert.Greater(laps, 10 * guests / 2, "every guest rode many times");
            Assert.That(laps * 3600.0 / until, Is.EqualTo(cap.Chairs.Preset.IdealRidersPerHour).Within(2).Percent, "a busy queue fills every seat");
            foreach (var group in rec.Boardings.GroupBy(b => b.GuestId))
                Assert.GreaterOrEqual(group.Count(), 10, $"guest {group.Key} rode its share");
        }

        [Test]
        public void Boardings_DoNotDependOnHowTimeIsSliced()
        {
            var cap = LiftOperationTests.Double();
            // Guests rejoin between 0.1 s ticks (as arrivals do in the game); the lift is advanced once per tick
            // or in seven slices per tick.
            List<(int, int, int, double)> Record(int slices)
            {
                const double start = 3.3, tick = 0.1;
                var op = new LiftOperation(cap, start);
                var rec = new Recorder { RejoinAfterSeconds = 40.0 };
                op.Riders = rec;
                for (int id = 1; id <= 30; id++) op.Queue.Join(id, start + id);
                for (int k = 1; k <= 18000; k++)
                {
                    double end = start + k * tick;
                    for (int s = 1; s <= slices; s++) op.AdvanceTo(s == slices ? end : start + (k - 1) * tick + s * tick / slices);
                    rec.Rejoin(op, end);
                }

                return rec.Boardings.Select(b => (b.GuestId, b.ChairIndex, b.Seat, Math.Round(b.Seconds, 6))).ToList();
            }

            var coarse = Record(1);
            var fine = Record(7);
            Assert.Greater(coarse.Count, 200);
            CollectionAssert.AreEqual(coarse, fine, "same guests on the same chairs and seats at the same times");
        }

        [Test]
        public void Closing_StopsBoarding_DrainsTheGuestsAboard_AndTheQueueWaitsForTheReopening()
        {
            var cap = LiftOperationTests.Double();
            var op = new LiftOperation(cap);
            var rec = new Recorder();
            op.Riders = rec;
            for (int id = 1; id <= 40; id++) op.Queue.Join(id, 0.0);
            Run(op, 60.0, rec);
            int aboard = op.RidersAboard, boarded = rec.Boardings.Count;
            Assert.Greater(aboard, 10);

            Assert.IsTrue(op.Close());
            Run(op, 60.0 + cap.Chairs.LapSeconds, rec);
            Assert.AreEqual(LiftState.Closed, op.State);
            Assert.AreEqual(boarded, rec.Boardings.Count, "nobody boards a closing lift");
            Assert.AreEqual(boarded, rec.Unloadings.Count, "everyone aboard unloads at the top");
            Assert.AreEqual(40 - boarded, op.Queue.Count, "the queue waits");
            Assert.IsFalse(op.TryFindRider(rec.Boardings[0].GuestId, out _, out _));

            Assert.IsTrue(op.Open());
            Run(op, op.Seconds + 30.0, rec);
            Assert.Greater(rec.Boardings.Count, boarded);
            Assert.AreEqual(boarded + 1, rec.Boardings[boarded].GuestId, "boarding resumes from the front");
            Assert.IsTrue(op.TryFindRider(boarded + 1, out int chair, out int seat));
            Assert.AreEqual(boarded + 1, op.GuestOnSeat(chair, seat));
            Assert.AreEqual(0, rec.Violations);
        }

        static void Run(LiftOperation op, double until, Recorder rec, double dt = 0.1)
        {
            double t = op.Seconds;
            while (t < until - 1e-9)
            {
                t = Math.Min(until, t + dt);
                op.AdvanceTo(t);
                rec.Rejoin(op, t);
            }
        }
    }
}
