using System;
using System.Collections.Generic;
using System.Linq;
using ChairliftCo.Core.Guests;
using ChairliftCo.Core.Terrain;
using NUnit.Framework;

namespace ChairliftCo.Tests.EditMode
{
    /// <summary>
    /// Step 6.7 acceptance, in the model: satisfaction is the start plus every event, each event has its driver, points and
    /// reason, and each rule deducts only what it should (D69).
    /// </summary>
    public class GuestSatisfactionTests
    {
        const int Seed = MountainSettings.DefaultSeed;
        static readonly SatisfactionSettings S = new SatisfactionSettings();

        static Guest NewGuest(GuestRosterSettings settings = null, int id = 1)
        {
            var roster = new GuestRoster(Seed, settings);
            roster.Generate(id);
            return roster.Find(id);
        }

        [Test]
        public void Score_IsTheStartPlusEveryEvent_KeptWithin0To100_AndEveryEventHasAReason()
        {
            var mood = NewGuest().Satisfaction;
            Assert.AreEqual(70.0, mood.Start);
            Assert.AreEqual(70.0, mood.Score);
            Assert.IsNull(mood.MainDeduction);
            Assert.IsNull(mood.Add(SatisfactionDriver.Waits, 0.0, 10.0, "nothing"), "a zero change is no event");
            Assert.Throws<ArgumentException>(() => mood.Add(SatisfactionDriver.Waits, -1.0, 10.0, ""));

            mood.Add(SatisfactionDriver.Runs, 5.0, 100.0, "skied A");
            mood.Add(SatisfactionDriver.Waits, -3.0, 200.0, "waited 8 min for Lift 2");
            mood.Add(SatisfactionDriver.Hunger, -2.0, 300.0, "hungry for 30 min with nowhere to eat");
            mood.Add(SatisfactionDriver.Waits, -1.0, 400.0, "waited 6 min for Lift 1");
            Assert.AreEqual(70.0 + 5.0 - 3.0 - 2.0 - 1.0, mood.Score, 1e-9);
            Assert.AreEqual(mood.Score, mood.Start + mood.Events.Sum(e => e.Points), 1e-9);
            Assert.AreEqual(-4.0, mood.Total(SatisfactionDriver.Waits), 1e-9);
            Assert.AreEqual(2, mood.Count(SatisfactionDriver.Waits));
            Assert.AreEqual(SatisfactionDriver.Waits, mood.MainDeduction, "the driver that took the most");
            Assert.AreEqual("69 · start 70 · runs +5.0 · waits −4.0 (2) · hunger −2.0 (1)", mood.Explain());
            Assert.AreEqual("−3.0 waited 8 min for Lift 2 at 0 h 03 min", mood.Events[1].Describe());

            mood.Add(SatisfactionDriver.NoWayDown, -500.0, 500.0, "no way down from the top of Lift 3");
            Assert.AreEqual(0.0, mood.Score, "never below 0");
            var happy = NewGuest().Satisfaction;
            happy.Add(SatisfactionDriver.Runs, 500.0, 1.0, "skied everything");
            Assert.AreEqual(100.0, happy.Score, "never above 100");
        }

        [Test]
        public void Runs_AreWorthLessEachTime_MoreWhenLiked_AndNewTrailsAddByVariety()
        {
            var mood = NewGuest().Satisfaction;
            var made = new List<SatisfactionEvent>();
            mood.Run(60.0, "Ridgeline", 1.0, 0.0, 0.9, S, made);
            mood.Run(120.0, "Ridgeline", 1.0, 0.0, 0.9, S, made);
            mood.Run(180.0, "Ridgeline", 0.0, 0.0, 0.9, S, made);
            CollectionAssert.AreEqual(new[] { 2.0, 1.8, 0.5 * 2.0 * 0.81 }, made.Select(e => Math.Round(e.Points, 9)).ToArray(),
                "each further run is worth 0.9 times the one before; a disliked run half");
            Assert.AreEqual("skied Ridgeline", made[0].Reason);
            Assert.AreEqual(3, mood.RunsEnjoyed);

            // A whole day of runs adds less than ten times the first.
            for (int i = 0; i < 200; i++) mood.Run(200.0 + i, "Ridgeline", 1.0, 0.0, 0.9, S);
            Assert.Less(mood.Total(SatisfactionDriver.Runs), 10.0 * S.RunJoy);

            // New trails: by the share that is new and the guest's variety; nothing for a guest who does not care.
            var keen = NewGuest().Satisfaction;
            made.Clear();
            keen.Run(60.0, "Pine Hollow", 1.0, 0.5, 0.8, S, made);
            Assert.AreEqual(2, made.Count);
            Assert.AreEqual(SatisfactionDriver.NewRuns, made[1].Driver);
            Assert.AreEqual(0.4, made[1].Points, 1e-9);
            Assert.AreEqual("new today: 50 % of Pine Hollow", made[1].Reason);
            var loyal = NewGuest().Satisfaction;
            loyal.Run(60.0, "Pine Hollow", 1.0, 1.0, 0.0, S);
            Assert.AreEqual(0, loyal.Count(SatisfactionDriver.NewRuns));
        }

        [Test]
        public void Waits_DeductOnlyBeyondComfort_PerMinute_UpToTheCap()
        {
            const double patience = 600.0; // comfortable up to 5 min
            Assert.AreEqual(0.0, GuestSatisfaction.WaitDeduction(240.0, patience, S));
            Assert.AreEqual(0.0, GuestSatisfaction.WaitDeduction(300.0, patience, S));
            Assert.AreEqual(3.0, GuestSatisfaction.WaitDeduction(480.0, patience, S), 1e-9);
            Assert.AreEqual(S.MaxWaitPoints, GuestSatisfaction.WaitDeduction(3000.0, patience, S));
            Assert.Less(GuestSatisfaction.WaitDeduction(480.0, 900.0, S), GuestSatisfaction.WaitDeduction(480.0, 300.0, S), "patient guests mind less");

            var mood = NewGuest().Satisfaction;
            Assert.IsNull(mood.Waited(100.0, 240.0, patience, "Lift 2", S), "a comfortable wait is no event");
            var e = mood.Waited(500.0, 480.0, patience, "Lift 2", S);
            Assert.AreEqual(-3.0, e.Points, 1e-9);
            Assert.AreEqual("waited 8 min for Lift 2 (comfortable up to 5 min)", e.Reason);
        }

        [Test]
        public void WalksAndChoices_DeductWithTheirReasons()
        {
            Assert.AreEqual(0.0, GuestSatisfaction.WalkDeduction(200.0, S));
            Assert.AreEqual(2.0, GuestSatisfaction.WalkDeduction(450.0, S), 1e-9);
            Assert.AreEqual(S.MaxWalkPoints, GuestSatisfaction.WalkDeduction(2000.0, S));

            var mood = NewGuest().Satisfaction;
            Assert.IsNull(mood.Walked(10.0, 120.0, "Lift 4", S));
            Assert.AreEqual("walked 450 m to Lift 3 (fine up to 250 m)", mood.Walked(20.0, 450.0, "Lift 3", S).Reason);
            var impatient = mood.Impatient(30.0, "Lift 2", 720.0, 300.0, S);
            Assert.AreEqual(-S.ImpatiencePoints, impatient.Points);
            Assert.AreEqual("every line beyond its patience (5 min): queued ~12 min for Lift 2", impatient.Reason);
            var forced = mood.ForcedRun(40.0, "Headwall to the base", GuestSkill.Intermediate, S);
            Assert.AreEqual(-S.ForcedRunPoints, forced.Points);
            Assert.AreEqual("forced down Headwall to the base: too hard for an intermediate, nothing suitable", forced.Reason);
            Assert.AreEqual("no way down from the top of Lift 3", mood.NoWayDown(50.0, "Lift 3", S).Reason);
            Assert.AreEqual(-S.NoWayDownPoints, mood.Total(SatisfactionDriver.NoWayDown));
            Assert.AreEqual(SatisfactionDriver.NoWayDown, mood.MainDeduction);
            Assert.AreEqual(4, mood.Events.Count, "the short walk made no event");
            Assert.IsTrue(mood.Events.All(x => x.Points < 0.0 && !string.IsNullOrEmpty(x.Reason)));
        }

        [Test]
        public void HungerAndFatigue_DeductEveryHalfHour_WithNowhereToGo_AndUnaffordableWantsOnce()
        {
            var settings = new GuestRosterSettings { Needs = new GuestNeedsSettings { MinStartHunger = 0.7, MaxStartHunger = 0.7, MinStartEnergy = 0.2, MaxStartEnergy = 0.2 } };
            var roster = new GuestRoster(Seed, settings);
            roster.Generate(400);
            var guest = roster.Guests.First(g => g.Admission == GuestAdmission.SeasonPass && g.OwnsGear && g.Budget >= 20);
            roster.SetState(guest.Id, GuestState.Riding);
            var made = new List<SatisfactionEvent>();
            for (int minute = 1; minute <= 120; minute++)
            {
                guest.Needs.Advance(minute * 60.0, 60.0, settings.Needs);
                guest.Satisfaction.Needs(guest.Needs, minute * 60.0, 60.0, S, made);
            }

            Assert.IsTrue(guest.Needs.Hungry && guest.Needs.Tired);
            CollectionAssert.AreEqual(new[]
            {
                "hungry for 30 min with nowhere to eat", "tired for 30 min with nowhere to rest",
                "hungry for 1 h 00 min with nowhere to eat", "tired for 1 h 00 min with nowhere to rest",
                "hungry for 1 h 30 min with nowhere to eat", "tired for 1 h 30 min with nowhere to rest",
                "hungry for 2 h 00 min with nowhere to eat", "tired for 2 h 00 min with nowhere to rest",
            }, made.Select(e => e.Reason).ToArray());
            Assert.AreEqual(-4 * S.HungerPoints, guest.Satisfaction.Total(SatisfactionDriver.Hunger), 1e-9);
            Assert.AreEqual(1800.0, made[0].Seconds, 1e-6);

            // A fresh, fed guest loses nothing.
            var fine = NewGuest(new GuestRosterSettings { Needs = new GuestNeedsSettings { MinStartHunger = 0.0, MaxStartHunger = 0.0 } });
            fine.Satisfaction.Needs(fine.Needs, 3600.0, 3600.0, S);
            Assert.IsEmpty(fine.Satisfaction.Events);

            // Wanted but not affordable: one deduction naming the price and what was left.
            var poor = roster.Guests.First(g => g.Admission == GuestAdmission.SeasonPass && g.Budget < 20);
            roster.SetState(poor.Id, GuestState.Skiing);
            var requests = new List<GuestRequest>();
            poor.Needs.Advance(60.0, 60.0, settings.Needs, requests);
            var meal = requests.Single(r => r.Kind == GuestRequestKind.Meal);
            Assert.AreEqual(GuestRequestStatus.OverBudget, meal.Status);
            var e = poor.Satisfaction.OverBudget(meal, poor.Needs.BudgetLeft, S);
            Assert.AreEqual(-S.OverBudgetPoints, e.Points);
            Assert.AreEqual($"could not afford a meal ($20; ${poor.Budget} left)", e.Reason);
            Assert.IsNull(poor.Satisfaction.OverBudget(requests.FirstOrDefault(r => r.Status == GuestRequestStatus.Pending), 0, S), "pending requests cost nothing");
        }

        [Test]
        public void Settings_RejectNonsense()
        {
            Assert.Throws<ArgumentException>(() => new GuestRoster(Seed, new GuestRosterSettings { Satisfaction = null }));
            Assert.Throws<ArgumentException>(() => new SatisfactionSettings { Start = 120 }.Validate());
            Assert.Throws<ArgumentException>(() => new SatisfactionSettings { RunDecay = 1.0 }.Validate());
            Assert.Throws<ArgumentException>(() => new SatisfactionSettings { NeedPeriodSeconds = 0 }.Validate());
            Assert.Throws<ArgumentException>(() => new SatisfactionSettings { HungerPoints = -1 }.Validate());
            Assert.DoesNotThrow(() => new SatisfactionSettings().Validate());
            Assert.AreEqual(55.0, NewGuest(new GuestRosterSettings { Satisfaction = new SatisfactionSettings { Start = 55 } }).Satisfaction.Score);
        }
    }
}
