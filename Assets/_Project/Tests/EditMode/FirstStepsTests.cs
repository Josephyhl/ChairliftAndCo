using System;
using ChairliftCo.Core.Overview;
using NUnit.Framework;

namespace ChairliftCo.Tests.EditMode
{
    /// <summary>The first session's steps (Step 14.7): each is done by doing it, none can hold the player up.</summary>
    public class FirstStepsTests
    {
        [Test]
        public void Steps_FollowEachOther_AsTheyAreDone()
        {
            var steps = new FirstSteps();
            var f = new FirstStepFacts();
            void Then(FirstStep next)
            {
                Assert.IsTrue(steps.Look(f), "nothing happened before " + next);
                Assert.AreEqual(next, steps.Current);
                Assert.IsFalse(steps.Look(f), "went on by itself after " + next);
            }

            Assert.IsFalse(steps.Look(f));
            Assert.AreEqual(1, steps.Number);
            f.Moved = true;
            Assert.IsFalse(steps.Look(f), "moving alone is half of it");
            f.Zoomed = true;
            Then(FirstStep.MeetTheLift);
            f.LiftSeen = true;
            Then(FirstStep.LookAtLifts);
            foreach (var place in new[] { FirstStep.LookAtLifts, FirstStep.LookAtTrails, FirstStep.LookAtBuildings, FirstStep.LookAtMoney, FirstStep.LookAtTheTrailsSnow, FirstStep.LookAtSnowGuns, FirstStep.LookAtSnowcats, FirstStep.LookAtTheReservoir })
            {
                if (place == FirstStep.LookAtSnowcats)
                {
                    Assert.AreEqual(FirstStep.TurnOnTheSnowGuns, steps.Current);
                    Assert.IsTrue(FirstSteps.IsInWindow(steps.Current) && !FirstSteps.IsPlace(steps.Current), "something to do, not to read");
                    f.GunsOn = true;
                    Then(place);
                }

                Assert.IsTrue(FirstSteps.IsPlace(place));
                Assert.IsFalse(f.HasRead(place));
                f.Read(place);
                Assert.IsTrue(f.HasRead(place));
                Then(place + 1);
            }

            Assert.AreEqual(FirstStep.WaitForSnow, steps.Current, "everything the game is played with was gone through");
            Assert.IsFalse(FirstSteps.IsPlace(FirstStep.MeetTheLift) || FirstSteps.IsPlace(FirstStep.WaitForSnow));
            f.SnowReady = true;
            Then(FirstStep.OpenTheSeason);
            f.SeasonOpen = true;
            Then(FirstStep.SetThePace);
            f.PaceSet = true;
            Then(FirstStep.MeetAGuest);
            f.GuestSeen = true;
            Then(FirstStep.ReadTheEvening);
            f.DayOver = f.ReportSeen = true;
            Then(FirstStep.MakeItBetter);
            Assert.AreEqual(FirstSteps.Count, steps.Number);
            f.Improved = true;
            Then(FirstStep.Finished);
            Assert.IsTrue(steps.IsFinished);
        }

        [Test]
        public void WhatIsSettledAlready_IsPassedOver()
        {
            var steps = new FirstSteps();
            Assert.IsTrue(steps.Look(new FirstStepFacts { SnowReady = true, SeasonOpen = true }));
            Assert.AreEqual(FirstStep.LookAtLifts, steps.Current, "whoever opens first is not sent back to the camera, but still shown what there is");
            var read = new FirstStepFacts { SnowReady = true, SeasonOpen = true };
            for (var place = FirstStep.LookAtLifts; place <= FirstStep.LookAtTheReservoir; place++) read.Read(place);
            Assert.IsTrue(steps.Look(read));
            Assert.AreEqual(FirstStep.TurnOnTheSnowGuns, steps.Current, "guns that are off are worth a word at any time");
            read.GunsOn = true;
            Assert.IsTrue(steps.Look(read));
            Assert.AreEqual(FirstStep.SetThePace, steps.Current);
            Assert.IsTrue(steps.Look(new FirstStepFacts { SnowReady = true, SeasonOpen = true, DayOver = true }));
            Assert.AreEqual(FirstStep.ReadTheEvening, steps.Current, "after the day there is no guest left to meet");
        }

        [Test]
        public void EveryStep_CanBePassed_AndAllOfThemLeft([Values] FirstStep from)
        {
            var steps = new FirstSteps(from);
            for (int i = 0; i <= FirstSteps.Count; i++) steps.Pass();
            Assert.IsTrue(steps.IsFinished);
            Assert.IsFalse(steps.Look(new FirstStepFacts()));
            steps = new FirstSteps(from);
            steps.End();
            Assert.IsTrue(steps.IsFinished);
        }

        [Test]
        public void AStepThatIsNone_IsRefused() => Assert.Throws<ArgumentOutOfRangeException>(() => new FirstSteps((FirstStep)99));
    }
}
