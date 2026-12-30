using System;
using System.Collections.Generic;

namespace ChairliftCo.Core.Overview
{
    /// <summary>The things a new owner tries once, in the order they come up (Step 14.7).</summary>
    public enum FirstStep
    {
        LookAround,
        MeetTheLift,
        LookAtLifts,
        LookAtTrails,
        LookAtBuildings,
        LookAtMoney,
        LookAtTheTrailsSnow,
        LookAtSnowGuns,
        TurnOnTheSnowGuns,
        LookAtSnowcats,
        LookAtTheReservoir,
        WaitForSnow,
        OpenTheSeason,
        SetThePace,
        MeetAGuest,
        ReadTheEvening,
        MakeItBetter,
        Finished,
    }

    /// <summary>What the player has done and how the resort stands, as far as the first steps ask for it.</summary>
    public struct FirstStepFacts
    {
        /// <summary>The camera was moved, and brought closer or farther away.</summary>
        public bool Moved, Zoomed;

        /// <summary>What was looked at: the card of a lift, the card of a guest, the report of a day with guests.</summary>
        public bool LiftSeen, GuestSeen, ReportSeen;

        int _places;

        /// <summary>The place such a step is about (see <see cref="FirstSteps.IsPlace"/>) was opened and read.</summary>
        public void Read(FirstStep place) => _places |= 1 << (int)place;

        public readonly bool HasRead(FirstStep place) => (_places & (1 << (int)place)) != 0;

        /// <summary>Some snow guns are switched on, or there are none to switch.</summary>
        public bool GunsOn;

        /// <summary>The season can be opened this morning, or is open already.</summary>
        public bool SnowReady;

        public bool SeasonOpen;

        /// <summary>The player chose a speed, or skipped, since the season opened.</summary>
        public bool PaceSet;

        /// <summary>A day with guests is over.</summary>
        public bool DayOver;

        /// <summary>Something was built, enlarged or bought.</summary>
        public bool Improved;
    }

    /// <summary>
    /// The way through the first session, past everything the game is played with: one step at a time, done when the player has really done it, in
    /// whatever order things happen. A step
    /// whose matter is settled already is passed over. It only looks: nothing in the resort depends on it.
    /// </summary>
    public sealed class FirstSteps
    {
        public FirstSteps(FirstStep from = FirstStep.LookAround)
        {
            if (!Enum.IsDefined(typeof(FirstStep), from)) throw new ArgumentOutOfRangeException(nameof(from), from, "There is no such step.");
            Current = from;
        }

        /// <summary>The steps there are to do, without the end.</summary>
        public const int Count = (int)FirstStep.Finished;

        public FirstStep Current { get; private set; }

        public bool IsFinished => Current == FirstStep.Finished;

        /// <summary>1 for the first step.</summary>
        public int Number => Math.Min(Count, (int)Current + 1);

        /// <summary>Goes on past every step that is done; true if the step changed.</summary>
        public bool Look(in FirstStepFacts facts)
        {
            var before = Current;
            while (!IsFinished && IsDone(Current, facts)) Current++;
            return Current != before;
        }

        /// <summary>Leaves this step undone and goes to the next.</summary>
        public void Pass()
        {
            if (!IsFinished) Current++;
        }

        /// <summary>Leaves all of them.</summary>
        public void End() => Current = FirstStep.Finished;

        public static bool IsDone(FirstStep step, in FirstStepFacts f) => step switch
        {
            FirstStep.LookAround => f.Moved && f.Zoomed || f.SeasonOpen,
            FirstStep.MeetTheLift => f.LiftSeen || f.SeasonOpen,
            FirstStep.TurnOnTheSnowGuns => f.GunsOn,
            FirstStep.WaitForSnow => f.SnowReady,
            FirstStep.OpenTheSeason => f.SeasonOpen,
            FirstStep.SetThePace => f.PaceSet || f.DayOver,
            FirstStep.MeetAGuest => f.GuestSeen || f.DayOver,
            FirstStep.ReadTheEvening => f.ReportSeen,
            FirstStep.MakeItBetter => f.Improved,
            _ => IsPlace(step) && f.HasRead(step),
        };

        /// <summary>Whether a step is about a panel or a page to open and read. These are gone through whatever has happened already: they show what there is.</summary>
        public static bool IsPlace(FirstStep step) => IsInWindow(step) && step != FirstStep.TurnOnTheSnowGuns;

        /// <summary>Whether a step happens in a panel or window: a place to read, or something to do there.</summary>
        public static bool IsInWindow(FirstStep step) => step >= FirstStep.LookAtLifts && step <= FirstStep.LookAtTheReservoir;
    }
}
