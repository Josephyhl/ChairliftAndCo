using System.Collections.Generic;
using System.Linq;
using ChairliftCo.Core.Economy;
using ChairliftCo.Core.Guests;
using ChairliftCo.Core.Simulation;
using ChairliftCo.Runtime.Demo;
using ChairliftCo.Runtime.Simulation;
using NUnit.Framework;

namespace ChairliftCo.Tests.EditMode
{
    /// <summary>
    /// Steps 9.2 and 9.3 on the starting resort: a day runs through its stages, ends by itself with everyone home and everything handed
    /// back, is settled once, and comes out the same at every speed the player can choose.
    /// </summary>
    public sealed class OperatingHoursTests
    {
        DemoResortFixture _resort;

        [TearDown]
        public void TearDown()
        {
            _resort?.Dispose();
            _resort = null;
        }

        ResortBusiness Start()
        {
            _resort?.Dispose();
            _resort = new DemoResortFixture(guests: 0, timed: true, restaurants: true, layout: ResortLayout.Starter);
            return _resort.NewBusiness();
        }

        /// <summary>What the frames of a game do: the clock takes the real time that has passed, the resort its ticks, the business the day's end.</summary>
        void Frame(ResortBusiness business, double seconds)
        {
            _resort.Clock.Step(seconds);
            _resort.Traffic.AdvanceTicks(_resort.Clock.LastStepTicks);
            if (_resort.Traffic.DayOver) business.CloseDay();
        }

        [Test]
        public void TheDay_GoesThroughItsStages_AndEndsWithEveryoneHome()
        {
            var business = Start();
            var traffic = _resort.Traffic;
            // Guests keep coming until just before closing, so that some are too late.
            _resort.Guests.Settings.Arrivals = new GuestArrivalSettings { Bands = new[] { new ArrivalBand(0.0, 6.9, 1.0) } };
            Assert.AreEqual(OperatingStage.Planning, traffic.Stage);
            Assert.IsTrue(business.OpenDay());
            var stages = new List<(OperatingStage Stage, string From)>();
            int insideAtClosing = -1, boarded = -1;
            while (!traffic.DayOver)
            {
                if (stages.Count == 0 || stages[stages.Count - 1].Stage != traffic.Stage) stages.Add((traffic.Stage, traffic.Day.TimeOfDay(traffic.LiftSeconds)));
                if (traffic.Stage == OperatingStage.Closing && insideAtClosing < 0)
                {
                    insideAtClosing = _resort.Guests.Roster.Present;
                    boarded = _resort.Lifts.Lifts.Lifts.Sum(l => l.Operation.Queue.Count);
                }

                traffic.AdvanceTicks(10);
            }

            CollectionAssert.AreEqual(new[] { (OperatingStage.Open, "9:00"), (OperatingStage.NoMoreAdmissions, "15:00"), (OperatingStage.LastChair, "15:30"), (OperatingStage.Closing, "16:00") }, stages);
            Assert.Greater(insideAtClosing, 20, "guests inside at 16:00 finish their run");
            Assert.AreEqual(0, _resort.Guests.Roster.Present);
            Assert.AreEqual(0, traffic.Recoveries, "and nobody has to be fetched");
            Assert.Less(traffic.LiftSeconds, traffic.Day.CloseSeconds + 3_600.0, "they are home within the hour");

            var late = traffic.Departures.Where(d => d.Reason.StartsWith("came after the last admission (15:00)")).ToList();
            Assert.Greater(late.Count, 5);
            foreach (var guest in _resort.Guests.Roster.Guests)
            {
                bool admitted = traffic.TicketWindows.Of(guest.Id) != null;
                if (guest.ArrivalSeconds > traffic.Day.LastAdmissionSeconds) Assert.IsFalse(admitted, "guest " + guest.Id + " came too late");
            }

            Assert.IsTrue(business.CloseDay());
            Assert.AreEqual(OperatingStage.Planning, traffic.Stage);
            Assert.AreEqual(late.Count, business.LastDay.Visitors.Lost.Single(l => l.Key == "came after the last admission").Value);
            Assert.IsTrue(traffic.Rentals.Desks.All(d => d.Available == d.Sets), "every set is back");
            Assert.AreEqual(0, traffic.Parking.Lots.Sum(l => l.Used), "every car is gone");
            Assert.IsNull(business.Funds.Ledger.Check());
            Assert.IsFalse(business.CloseDay(), "a day is settled once");
            TestContext.WriteLine($"{insideAtClosing} inside and {boarded} in line at 16:00, {late.Count} too late, the last gone at {traffic.Day.TimeOfDay(business.LastDay.Visitors.Visitors > 0 ? traffic.Departures[traffic.Departures.Count - 1].Seconds : 0)}");
        }

        [Test]
        public void ADay_ComesOutTheSame_AtEverySpeed_WithPausesInBetween()
        {
            string expected = null;
            foreach (double speed in GameSpeeds.All)
            {
                var business = Start();
                _resort.Traffic.Day = new ResortDaySettings { ClosesAtHour = 12.0 }; // half a day, four times over
                Assert.IsTrue(business.OpenDay());
                _resort.Clock.SetSpeed(speed);
                // Uneven frames, about 20 a second at real time and slower ones at speed, with a pause now and then.
                int frame = 0;
                while (business.Phase == DayPhase.Open)
                {
                    double seconds = 0.05 + 0.011 * (frame % 7);
                    if (++frame % 997 == 0)
                    {
                        _resort.Clock.Pause();
                        double at = _resort.Traffic.LiftSeconds;
                        long cash = business.Funds.BalanceCents;
                        for (int i = 0; i < 40; i++) Frame(business, 0.5);
                        Assert.AreEqual((at, cash), (_resort.Traffic.LiftSeconds, business.Funds.BalanceCents), "time and money stand still while paused");
                        _resort.Clock.Resume();
                    }

                    Frame(business, seconds);
                    Assert.Less(frame, 1_000_000);
                }

                Assert.IsTrue(_resort.Clock.IsPaused, "the clock stops at the end of the day");
                Assert.AreEqual((1, 2), (business.Days.Count, business.Day));
                var ledger = business.Funds.Ledger;
                Assert.IsNull(ledger.Check());
                Assert.AreEqual(0, ledger.DuplicatesRefused, "no charge came twice");
                string day = business.LastDay.Visitors.Describe() + " · cash " + ledger.CashCents + " · profit " + ledger.ProfitCents + " · " + ledger.Entries.Count + " entries · satisfaction "
                    + business.LastDay.Visitors.AverageSatisfaction.ToString("R") + " · last gone " + _resort.Traffic.Departures[_resort.Traffic.Departures.Count - 1].Seconds.ToString("R");
                TestContext.WriteLine($"{speed:0}×: {day}");
                expected ??= day;
                Assert.AreEqual(expected, day, speed + "×");
            }
        }
    }
}
