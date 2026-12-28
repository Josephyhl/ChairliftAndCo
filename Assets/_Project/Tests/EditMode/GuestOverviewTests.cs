using System;
using System.Collections.Generic;
using System.Linq;
using ChairliftCo.Core.Economy;
using ChairliftCo.Core.Guests;
using ChairliftCo.Core.Overview;
using ChairliftCo.Core.Spatial;
using ChairliftCo.Core.Terrain;
using ChairliftCo.Runtime.Demo;
using ChairliftCo.Runtime.Simulation;
using NUnit.Framework;

namespace ChairliftCo.Tests.EditMode
{
    /// <summary>
    /// What the interface says about the guests (Steps 11.1 and 11.4, D96) is what the simulation holds: by hand on a few guests, and
    /// through a whole day at the starting resort.
    /// </summary>
    public class GuestOverviewTests
    {
        DemoResortFixture _resort;

        [TearDown]
        public void TearDown()
        {
            _resort?.Dispose();
            _resort = null;
        }

        static GuestRoster Roster(int guests)
        {
            var roster = new GuestRoster(MountainSettings.DefaultSeed);
            roster.Generate(guests);
            return roster;
        }

        [Test]
        public void Mood_CountsThoseHere_AndNamesWhatCostTheMost()
        {
            var roster = Roster(5);
            var nobody = MoodSummary.Of(roster.Guests);
            Assert.AreEqual((0, 0), (nobody.Guests, nobody.Content));
            Assert.IsNull(nobody.Complaint);
            Assert.IsTrue(double.IsNaN(nobody.Average));

            // Four here with 90, 70, 45 and 70; one still on the way with a bad temper that does not count.
            for (int id = 1; id <= 4; id++) roster.SetState(id, GuestState.Walking);
            roster.Find(1).Satisfaction.Add(SatisfactionDriver.Runs, 20.0, 1.0, "skied A");
            roster.Find(3).Satisfaction.Add(SatisfactionDriver.Waits, -15.0, 1.0, "waited");
            roster.Find(3).Satisfaction.Add(SatisfactionDriver.Hunger, -10.0, 2.0, "hungry");
            roster.Find(5).Satisfaction.Add(SatisfactionDriver.Parking, -60.0, 1.0, "no space");
            var mood = MoodSummary.Of(roster.Guests);
            Assert.AreEqual((4, 1, 2, 1), (mood.Guests, mood.Happy, mood.Content, mood.Unhappy));
            Assert.AreEqual((90.0 + 70.0 + 45.0 + 70.0) / 4.0, mood.Average, 1e-9);
            Assert.AreEqual(SatisfactionDriver.Waits, mood.Complaint);

            var drivers = MoodDrivers.Of(roster.Guests);
            CollectionAssert.AreEqual(new[] { SatisfactionDriver.Runs, SatisfactionDriver.Waits, SatisfactionDriver.Hunger }, drivers.Select(d => d.Driver), "the strongest first");
            CollectionAssert.AreEqual(new[] { 5.0, -3.75, -2.5 }, drivers.Select(d => Math.Round(d.Points, 9)));
            Assert.IsTrue(drivers.All(d => d.Guests == 1));
            Assert.AreEqual(mood.Average, 70.0 + drivers.Sum(d => d.Points), 1e-9, "they lead from the mood on arrival to the one now");
            Assert.AreEqual(-60.0, MoodDrivers.Of(roster.Guests, g => g.Id == 5).Single().Points, 1e-9);
        }

        [Test]
        public void EveryGuest_CountsInOnePlace_AndThoseTurnedAwayHaveNoSayInTheMood()
        {
            var roster = Roster(6);
            var gone = new List<GuestDeparture>();
            void Leave(int id, DepartureKind kind)
            {
                roster.SetState(id, GuestState.Walking);
                roster.SetState(id, GuestState.Departed);
                gone.Add(new GuestDeparture(roster.Find(id), 100.0, kind, "because"));
            }

            roster.SetState(2, GuestState.Skiing);
            roster.Find(2).Satisfaction.Add(SatisfactionDriver.Runs, 10.0, 1.0, "skied A");
            Leave(3, DepartureKind.Left);
            Leave(4, DepartureKind.TurnedAway);
            Leave(5, DepartureKind.Recovered);
            roster.Find(4).Satisfaction.Add(SatisfactionDriver.Parking, -50.0, 1.0, "no space");
            roster.Find(5).Satisfaction.Add(SatisfactionDriver.Recovery, -40.0, 1.0, "stranded");
            var all = GuestSegments.Of(roster.Guests, gone).Everyone;
            Assert.AreEqual((2, 1, 1, 1, 1, 6), (all.Expected, all.Here, all.GoneHome, all.TurnedAway, all.BroughtDown, all.All));
            Assert.AreEqual((80.0 + 70.0 + 30.0) / 3.0, all.Mood, 1e-9);
            Check(GuestSegments.Of(roster.Guests, gone), GuestAccount.Of(roster, gone));
        }

        /// <summary>Everyone, and each way of cutting the crowd, against the day's account.</summary>
        static void Check(GuestSegments segments, GuestAccount account)
        {
            (int, int, int, int, int) Places(IEnumerable<GuestSegment> parts)
            {
                var list = parts.ToList();
                return (list.Sum(s => s.Expected), list.Sum(s => s.Here), list.Sum(s => s.GoneHome), list.Sum(s => s.TurnedAway), list.Sum(s => s.BroughtDown));
            }

            var right = (account.Expected, account.Present, account.Left, account.TurnedAway, account.Recovered);
            Assert.AreEqual(right, Places(new[] { segments.Everyone }));
            Assert.AreEqual(right, Places(Enumerable.Range(0, GuestMix.ProfileCount).Select(p => segments[(GuestProfileKind)p])), "by kind");
            Assert.AreEqual(right, Places(Enumerable.Range(0, GuestMix.SkillCount).Select(k => segments[(GuestSkill)k])), "by skill");
            Assert.AreEqual(account.Total, segments.Everyone.All);
        }

        [Test]
        public void ThroughAWholeDay_TheOverviewsHoldWhatTheSimulationHolds()
        {
            _resort = new DemoResortFixture(guests: 0, timed: true, restaurants: true, layout: ResortLayout.Starter);
            var business = _resort.NewBusiness();
            var traffic = _resort.Traffic;
            var roster = _resort.Guests.Roster;
            Assert.IsTrue(business.OpenDay());
            int busiest = 0, skiersSeen = 0, half = 0;
            do
            {
                traffic.AdvanceTicks(18_000); // half an hour
                roster = _resort.Guests.Roster;
                Check(GuestSegments.Of(roster.Guests, traffic.Departures), traffic.Account());

                var here = roster.Guests.Where(g => GuestNeeds.Present(g.State)).ToList();
                var mood = MoodSummary.Of(roster.Guests);
                Assert.AreEqual(roster.Present, mood.Guests);
                Assert.AreEqual(here.Count, mood.Happy + mood.Content + mood.Unhappy);
                if (here.Count > 0)
                {
                    Assert.AreEqual(here.Average(g => g.Satisfaction.Score), mood.Average, 1e-9);
                    if (here.All(g => g.Satisfaction.Score > 0.0 && g.Satisfaction.Score < 100.0))
                        Assert.AreEqual(mood.Average, here.Average(g => g.Satisfaction.Start) + MoodDrivers.Of(roster.Guests).Sum(d => d.Points), 1e-6, "the drivers explain the mood");
                }

                var skiing = here.Where(g => g.State == GuestState.Skiing).Select(g => traffic.PositionOf(g.Id)).Where(p => p.HasValue).Select(p => p.Value).ToList();
                var crowds = TrailCrowds.Count(_resort.Trails.Network, skiing);
                Assert.LessOrEqual(crowds.Values.Sum(), skiing.Count);
                Assert.IsTrue(crowds.All(c => c.Value > 0 && _resort.Trails.Network.Find(c.Key) != null));
                skiersSeen += crowds.Values.Sum();
                busiest = Math.Max(busiest, here.Count);
                TestContext.WriteLine($"{traffic.Day.TimeOfDay(traffic.LiftSeconds)}: {here.Count} here, mood {mood.Average:0.0}, {crowds.Values.Sum()} of {skiing.Count} skiers on {crowds.Count} trails");
            }
            while (!traffic.DayOver && ++half < 24);

            Assert.IsTrue(traffic.DayOver, "the day came to its end");
            Assert.Greater(busiest, 40);
            Assert.Greater(skiersSeen, 20);
            Check(GuestSegments.Of(roster.Guests, traffic.Departures), traffic.Account());
            Assert.AreEqual(DayPhase.Open, business.Phase);
            Assert.IsTrue(business.CloseDay());
        }
    }
}
