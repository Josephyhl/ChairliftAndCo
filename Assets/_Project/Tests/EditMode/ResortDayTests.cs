using System;
using System.Linq;
using ChairliftCo.Core.Guests;
using ChairliftCo.Core.Terrain;
using NUnit.Framework;

namespace ChairliftCo.Tests.EditMode
{
    /// <summary>
    /// Step 6.8, in the model: arrival times follow the day's bands, admission needs the money for a ticket and rental, and
    /// guests head home when the day is over, they are exhausted or unhappy; departures carry their reason (D70).
    /// </summary>
    public class ResortDayTests
    {
        const int Seed = MountainSettings.DefaultSeed;

        [Test]
        public void ArrivalTimes_FollowTheBands_SeededPerGuest_WithoutShiftingOtherAttributes()
        {
            var roster = new GuestRoster(Seed);
            roster.Generate(4000);
            var bands = roster.Settings.Arrivals.Bands;
            foreach (var band in bands)
            {
                double share = roster.Guests.Count(g => g.ArrivalSeconds >= band.FromHours * 3600.0 && g.ArrivalSeconds < band.ToHours * 3600.0) / 4000.0;
                Assert.AreEqual(band.Weight, share, 0.03, $"{band.FromHours}–{band.ToHours} h");
            }

            Assert.IsTrue(roster.Guests.All(g => g.ArrivalSeconds >= 0.0 && g.ArrivalSeconds <= 4.5 * 3600.0));
            Assert.AreEqual(roster.Find(321).ArrivalSeconds, GuestRoster.Create(Seed, 321).ArrivalSeconds, "the same however the roster grew");

            var early = new GuestRoster(Seed, new GuestRosterSettings { Arrivals = new GuestArrivalSettings { Bands = new[] { new ArrivalBand(0.0, 0.25, 1.0) } } });
            early.Generate(4000);
            Assert.IsTrue(early.Guests.All(g => g.ArrivalSeconds <= 900.0));
            Assert.AreEqual(roster.Checksum(), early.Checksum(), "arrival bands change no other attribute");
            Assert.Throws<ArgumentException>(() => new GuestArrivalSettings { Bands = new ArrivalBand[0] }.Validate());
            Assert.Throws<ArgumentException>(() => new GuestArrivalSettings { Bands = new[] { new ArrivalBand(2, 1, 1) } }.Validate());
        }

        [Test]
        public void Admission_NeedsTheMoneyForTicketAndRental()
        {
            var roster = new GuestRoster(Seed);
            roster.Generate(600);
            var prices = roster.Settings.Needs;
            foreach (var g in roster.Guests)
            {
                long need = (g.Admission == GuestAdmission.DayTicket ? 75 : 0) + (g.NeedsRental ? 40 : 0);
                string refusal = ResortDaySettings.Unaffordable(g, prices);
                Assert.AreEqual(need > g.Budget, refusal != null, g.ToString());
            }

            var both = roster.Guests.First(g => g.Admission == GuestAdmission.DayTicket && g.NeedsRental && g.Budget < 115);
            Assert.AreEqual($"cannot afford a ticket and a rental ($115; budget ${both.Budget})", ResortDaySettings.Unaffordable(both, prices));
            var pass = roster.Guests.First(g => g.Admission == GuestAdmission.SeasonPass && g.OwnsGear);
            Assert.IsNull(ResortDaySettings.Unaffordable(pass, prices), "a passholder with gear needs nothing");
        }

        [Test]
        public void GuestsLeave_WhenTheDayIsOver_Exhausted_OrUnhappy()
        {
            var day = new ResortDaySettings();
            Assert.AreEqual(7 * 3600.0, day.CloseSeconds);
            Assert.AreEqual("9:00", day.TimeOfDay(0.0));
            Assert.AreEqual("11:42", day.TimeOfDay(2 * 3600.0 + 42 * 60.0));
            Assert.AreEqual("16:00", day.TimeOfDay(day.CloseSeconds));

            var roster = new GuestRoster(Seed, new GuestRosterSettings { Needs = new GuestNeedsSettings { MinStartEnergy = 0.5, MaxStartEnergy = 0.5 } });
            roster.Generate(3);
            var fresh = roster.Find(1);
            Assert.IsNull(day.LeavingReason(fresh, 3600.0), "a fresh, content guest stays");
            Assert.AreEqual("the day is over (16:00)", day.LeavingReason(fresh, day.CloseSeconds));

            var tired = roster.Find(2);
            roster.SetState(2, GuestState.Skiing);
            for (int h = 1; h <= 2; h++) tired.Needs.Advance(h * 3600.0, 3600.0, roster.Settings.Needs);
            Assert.LessOrEqual(tired.Needs.Energy, day.ExhaustedEnergy);
            StringAssert.StartsWith("exhausted (energy ", day.LeavingReason(tired, 7200.0));

            var unhappy = roster.Find(3);
            unhappy.Satisfaction.Add(SatisfactionDriver.Waits, -20.0, 100.0, "waited 28 min for Lift 2 (comfortable up to 4 min)");
            unhappy.Satisfaction.Add(SatisfactionDriver.Hunger, -12.0, 200.0, "hungry for 3 h 00 min with nowhere to eat");
            Assert.AreEqual("unhappy (38, mostly waits)", day.LeavingReason(unhappy, 3600.0));
            Assert.Throws<ArgumentException>(() => new ResortDaySettings { ClosesAtHour = 8 }.Validate());
        }

        /// <summary>Step 9.3: let in until 15:00, last chair called at 15:30, closing at 16:00; other hours move them along.</summary>
        [Test]
        public void TheDay_HasItsStages()
        {
            var day = new ResortDaySettings();
            day.Validate();
            Assert.AreEqual(OperatingStage.Open, day.StageAt(0.0));
            Assert.AreEqual(OperatingStage.Open, day.StageAt(6 * 3600.0 - 0.1));
            Assert.AreEqual(OperatingStage.NoMoreAdmissions, day.StageAt(6 * 3600.0));
            Assert.AreEqual(OperatingStage.LastChair, day.StageAt(6.5 * 3600.0));
            Assert.AreEqual(OperatingStage.Closing, day.StageAt(7 * 3600.0));
            Assert.IsNull(day.TooLate(6 * 3600.0 - 0.1));
            Assert.AreEqual("came after the last admission (15:00)", day.TooLate(6 * 3600.0));

            var evening = new ResortDaySettings { ClosesAtHour = 21.0, NightAtHour = 23.0 };
            evening.Validate();
            Assert.AreEqual(("20:00", "20:30"), (evening.TimeOfDay(evening.LastAdmissionSeconds), evening.TimeOfDay(evening.LastChairSeconds)));
            Assert.AreEqual(OperatingStage.Open, evening.StageAt(8 * 3600.0));
            Assert.Throws<ArgumentException>(() => new ResortDaySettings { LastAdmissionMinutes = 10 }.Validate());
            Assert.Throws<ArgumentException>(() => new ResortDaySettings { LastChairMinutes = -1 }.Validate());
        }

        [Test]
        public void Departures_RecordTheDay_AndTheAccountCountsEveryGuestOnce()
        {
            var roster = new GuestRoster(Seed);
            roster.Generate(5);
            var g = roster.Find(4);
            roster.SetState(4, GuestState.Walking);
            g.History.RecordWait(170.0);
            g.Satisfaction.Add(SatisfactionDriver.Hunger, -4.0, 50.0, "hungry for 1 h 00 min with nowhere to eat");
            roster.SetState(4, GuestState.Departed);
            var left = new GuestDeparture(g, 6.5 * 3600.0, DepartureKind.Left, "exhausted (energy 14 %)");
            Assert.AreEqual("guest 4 left at 15:30: exhausted (energy 14 %) · satisfaction 66 · 0 runs · waited 3 min · plans $0 · mostly hunger",
                left.Describe(new ResortDaySettings()));
            var stranded = new GuestDeparture(roster.Find(5), 7.2 * 3600.0, DepartureKind.Recovered, "the day is over (16:00)", "Lift 3 bottom station");
            StringAssert.StartsWith("guest 5 was recovered by staff from Lift 3 bottom station at 16:12: the day is over (16:00)", stranded.ToString());
            roster.SetState(5, GuestState.Departed);
            var away = new GuestDeparture(roster.Find(1), 60.0, DepartureKind.TurnedAway, "cannot afford a ticket ($75; budget $70)");
            roster.SetState(1, GuestState.Departed);
            Assert.AreEqual("guest 1 was turned away at 9:01: cannot afford a ticket ($75; budget $70)", away.ToString());

            roster.SetState(2, GuestState.Queueing);
            var account = GuestAccount.Of(roster, new[] { left, stranded, away });
            Assert.AreEqual((1, 1, 1, 1, 1), (account.Expected, account.Present, account.TurnedAway, account.Left, account.Recovered));
            Assert.AreEqual(roster.Count, account.Total);
        }
    }
}
