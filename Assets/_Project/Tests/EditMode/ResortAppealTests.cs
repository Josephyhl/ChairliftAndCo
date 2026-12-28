using System;
using System.Linq;
using ChairliftCo.Core.Economy;
using ChairliftCo.Core.Lifts;
using ChairliftCo.Core.Seasons;
using ChairliftCo.Core.Spatial;
using ChairliftCo.Core.Trails;
using NUnit.Framework;

namespace ChairliftCo.Tests.EditMode
{
    /// <summary>Step 9.6: what makes a resort attractive, that more of the same brings less and less, and how the region gets to know of it.</summary>
    public sealed class ResortAppealTests
    {
        static readonly AppealSettings S = new ResortRegion().Appeal;
        static readonly RegionalMarket Market = new ResortRegion().Market;

        static ResortAppeal Of(Action<ResortMeasures> change = null)
        {
            var m = S.Reference.Copy();
            change?.Invoke(m);
            return ResortAppeal.Of(m, S, Market);
        }

        /// <summary>A resort <paramref name="k"/> times the inherited one, its base included.</summary>
        static void Times(ResortMeasures m, double k)
        {
            m.Lifts = (int)Math.Round(k);
            m.Hectares *= k;
            m.Kilometers *= k;
            m.Network *= k;
            m.RidersPerHour *= k;
            for (int i = 0; i < 4; i++) m.LevelHectares[i] *= k;
            m.TicketServers = (int)Math.Ceiling(m.TicketServers * k);
            m.Seats = (int)(m.Seats * k);
            m.RentalSets = (int)(m.RentalSets * 2 * k);
            m.ParkingSpaces = (int)(m.ParkingSpaces * k);
        }

        [Test]
        public void TheInheritedResort_IsWorthTheRegionsStartingDemand()
        {
            var a = Of();
            Assert.AreEqual((1.0, 250.0), (a.Strength, Math.Round(a.Target, 9)));
            Assert.AreEqual(a.Target, a.Parts.Sum(p => p.Guests), 1e-9, "the parts make the whole");
            Assert.AreEqual(100.0, a.Parts.Take(ResortAppeal.MountainFactors).Sum(p => p.Points), 1e-9);
            Assert.AreEqual(0.0, Of(m => m.Lifts = 0).Target, "nothing to ski");
            Assert.AreEqual(0.0, Of(m => m.Runs = 0).Target);
        }

        [Test]
        public void EveryMeasure_BringsMore_AndLessTheMoreThereIs()
        {
            foreach (var (name, change) in new (string, Action<ResortMeasures, double>)[]
            {
                ("ground", (m, k) => m.Hectares += 3.0 * k), ("length", (m, k) => m.Kilometers += 1.5 * k), ("vertical", (m, k) => m.VerticalMeters += 100.0 * k),
                ("network", (m, k) => m.Network += k), ("riders", (m, k) => { m.Hectares = 60.0; m.RidersPerHour += 1_500.0 * k; }), ("everything", (m, k) => Times(m, 1.0 + k)),
            })
            {
                double last = Of(m => change(m, 0.0)).Target, step = double.PositiveInfinity;
                for (int k = 1; k <= 12; k++)
                {
                    double target = Of(m => change(m, k)).Target;
                    Assert.Greater(target, last, name + " " + k);
                    if (k > 1) Assert.Less(target - last, step + 1.5, name + " " + k + " brings no more than the one before"); // 1.5: whole sets, seats and windows
                    (step, last) = (target - last, target);
                }

                Assert.Less(last, Market.MatureDemand, name);
            }

            // Something for experts too: what counts is that there is a real run, not how many.
            double two = Of().Target, three = Of(m => m.LevelHectares[2] = 1.0).Target;
            Assert.Greater(three, two);
            Assert.AreEqual(three, Of(m => m.LevelHectares[2] = 9.0).Target, 1e-9);
        }

        [Test]
        public void TheStagesOfAResort_LieWhereTheOwnerWantsThem()
        {
            foreach (var (times, vertical, levels, least, most) in new[] { (2.0, 140.0, 2, 400.0, 600.0), (3.2, 250.0, 3, 650.0, 900.0), (5.0, 350.0, 3, 900.0, 1_200.0), (9.0, 540.0, 4, 1_200.0, 1_500.0) })
            {
                var a = Of(m =>
                {
                    Times(m, times);
                    m.VerticalMeters = vertical;
                    for (int i = 0; i < levels; i++) m.LevelHectares[i] = Math.Max(1.0, m.LevelHectares[i]);
                });
                TestContext.WriteLine(times + " times the inherited resort: " + a.Describe());
                Assert.That(a.Target, Is.InRange(least, most));
            }
        }

        [Test]
        public void WhatNobodyNeeds_BringsNobody()
        {
            // A third and a fourth lift on the same runs: the ground cannot take more riders.
            Assert.Greater(Of(m => m.RidersPerHour = 2_400).Target, Of().Target);
            Assert.AreEqual(Of(m => m.RidersPerHour = 3_600).Target, Of(m => m.RidersPerHour = 9_600).Target, 1e-9);

            // The base helps until it can serve everybody the mountain draws.
            Assert.Greater(Of(m => m.RentalSets = 120).Target, Of().Target);
            Assert.AreEqual(Of(m => m.RentalSets = 120).Target, Of(m => m.RentalSets = 5_000).Target, 1e-9);
            Assert.AreEqual(Of().Target, Of(m => { m.ParkingSpaces = 9_000; m.Seats = 4_000; m.TicketServers = 60; }).Target, 1e-9);
            Assert.Less(Of(m => m.ParkingSpaces = 0).Target, Of().Target);
        }

        [Test]
        public void Changes_AreToldByTheirCause_AndAddUp()
        {
            var before = Of();
            var after = Of(m =>
            {
                m.Hectares += 2.0;
                m.Kilometers += 0.8;
                m.LevelHectares[2] += 2.0;
                m.RentalSets = 0;
            });
            var changes = after.ChangesSince(before);
            Assert.AreEqual(after.Target - before.Target, changes.Sum(c => c.Guests), 2.0);
            Assert.Greater(changes.Single(c => c.Factor == AppealFactor.Terrain).Guests, 0.0);
            Assert.Greater(changes.Single(c => c.Factor == AppealFactor.Variety).Guests, 0.0);
            Assert.Less(changes.Single(c => c.Factor == AppealFactor.Rental).Guests, 0.0);
            CollectionAssert.IsEmpty(before.ChangesSince(Of()));
        }

        [Test]
        public void Advice_SaysWhatWouldBringMost_AndHowMuchOfIt()
        {
            var advice = AppealAdvice.For(Of(), S, Market);
            Assert.AreEqual(AppealStep.Lift, advice[0].Step);
            CollectionAssert.IsOrdered(advice.Select(a => -a.Guests));
            Assert.AreEqual(DifficultyLevel.Black, advice.Single(a => a.Step == AppealStep.NewDifficulty).Level);
            var sets = advice.Single(a => a.Step == AppealStep.Rental);
            Assert.AreEqual(Of(m => m.RentalSets += (int)sets.Amount).Target - 250.0, sets.Guests, 1e-9);
            Assert.AreEqual(1.0, Of(m => m.RentalSets += (int)sets.Amount)[AppealFactor.Rental].Amount, "that many are enough");
            Assert.IsFalse(advice.Any(a => a.Step == AppealStep.Parking || a.Step == AppealStep.Food), "there is enough of those");
            CollectionAssert.IsEmpty(AppealAdvice.For(Of(m => m.Lifts = 0), S, Market));
        }

        /// <summary>Two lifts up the same slope and runs beside, on top of and shorter than each other: what counts is what is really there.</summary>
        [Test]
        public void Measures_CountGroundOnce_StubsHardly_AndLiftsByWhatTheyOpen()
        {
            var lifts = new LiftNetwork();
            var first = LiftLoopTests.BuildLift(lifts, new MapPoint(1000, 400), new MapPoint(1000, 1000));
            var second = LiftLoopTests.BuildLift(lifts, new MapPoint(1100, 400), new MapPoint(1100, 1000));
            var trails = new TrailNetwork();
            int Run(double east, double meters, DifficultyLevel level = DifficultyLevel.Blue, TrailEnd? start = null)
            {
                int id = trails.TakeId();
                var line = new[] { new MapPoint(east, 990), new MapPoint(east, 990 - meters) };
                trails.Add(new BuiltTrail(id, line, line, 25, ExclusionZone.Path(BuiltTrail.ClearingName(id), ExclusionKind.Clearing, line, 25, 0), 0,
                    new TrailProfile(meters, meters, 100, 100, 0, 12, 15, 0, 30, false), new DifficultyRating(level, level, default, 12, 30, 25, 0, 0, 0), start: start));
                return id;
            }

            ResortMeasures Of(params (BuiltLift Lift, int[] Runs)[] all) => ResortMeasures.Of(all.Select(a => new LiftTerrain(a.Lift, a.Runs)), trails, null);
            int run = Run(900, 560), beside = Run(850, 560), over = Run(900, 560), partly = Run(910, 560), stub = Run(700, 90), shortRun = Run(650, 250);
            int link = Run(600, 560, start: TrailEnd.AtLift(first.Id, false, "Lift 1 bottom station", new MapPoint(600, 990)));

            var one = Of((first, new[] { run }));
            Assert.AreEqual(1.4, one.Hectares, 0.12, "560 m by 25 m");
            Assert.AreEqual(0.56, one.Kilometers, 1e-9);
            Assert.AreEqual(600.0 * Math.Tan(20.0 * Math.PI / 180.0), one.VerticalMeters, 8.0);
            Assert.AreEqual((1, 1, 1.0, 1.0), (one.Lifts, one.Runs, one.Network, one.Levels));

            var two = Of((first, new[] { run, beside }));
            Assert.AreEqual(2.0 * one.Hectares, two.Hectares, 0.1);
            Assert.AreEqual(one.Hectares, Of((first, new[] { run, over })).Hectares, 1e-9, "the same ground twice is there once");
            Assert.AreEqual(one.Kilometers, Of((first, new[] { run, over })).Kilometers, 1e-9);
            Assert.That(Of((first, new[] { run, partly })).Hectares, Is.InRange(1.25 * one.Hectares, 1.6 * one.Hectares), "a run ten meters to the side has that much new");
            Assert.AreEqual(one.Hectares, Of((first, new[] { run, stub })).Hectares, 1e-9, "90 m are no run");
            Assert.AreEqual(0.5 * 0.250, Of((first, new[] { run, shortRun })).Kilometers - one.Kilometers, 1e-9, "250 m count half");
            Assert.AreEqual((one.Hectares, 1), (Of((first, new[] { run, link })).Hectares, Of((first, new[] { run, link })).Runs), "a connector is a way, not a run");

            // A second lift to the same run brings riders, not a network; with a run of its own it is one.
            var same = Of((first, new[] { run }), (second, new[] { run }));
            Assert.AreEqual((2, 1.0, 2.0 * one.RidersPerHour), (same.Lifts, same.Network, same.RidersPerHour));
            Assert.AreEqual(2.0, Of((first, new[] { run }), (second, new[] { run, beside })).Network, 1e-9);
            Assert.IsFalse(Of().Skiable);
        }

        [Test]
        public void WordGetsAround_AFifthOfTheWayEachDay()
        {
            var known = new Awareness(250.0, 0.20);
            var days = Enumerable.Range(1, 6).Select(_ => known.EndDay(650.0)).ToArray();
            CollectionAssert.AreEqual(new[] { 330.0, 394.0, 445.2 }, days.Take(3).Select(d => Math.Round(d, 6)));
            Assert.IsTrue(days.All(d => d < 650.0));
            Assert.AreEqual(1.0, Math.Round(days[5] / 650.0 + 400.0 * Math.Pow(0.8, 6) / 650.0, 9));
            double before = known.Demand;
            Assert.AreEqual(before - 0.2 * (before - 100.0), known.EndDay(100.0), 1e-9, "and after tearing down they stop coming as gradually");
            Assert.AreEqual(known.Demand / 100.0, known.Of(100.0), 1e-12);
        }
    }
}
