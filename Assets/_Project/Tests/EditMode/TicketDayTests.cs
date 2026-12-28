using System.Linq;
using ChairliftCo.Core.Buildings;
using ChairliftCo.Core.Guests;
using NUnit.Framework;

namespace ChairliftCo.Tests.EditMode
{
    /// <summary>
    /// Step 7.5 acceptance in the game ("one admission record per paid visit"): over a timed demo day every admitted guest gets
    /// one record at the Base Lodge's window, every day guest's ticket is served and paid once, passholders pay nothing, guests
    /// turned away get none, and leaving early refunds nothing.
    /// </summary>
    public class TicketDayTests
    {
        DemoResortFixture _demo;

        [TearDown]
        public void TearDown()
        {
            _demo?.Dispose();
            _demo = null;
        }

        [Test]
        public void DemoDay_OneAdmissionRecordPerPaidVisit_PassesScanned_NoRefundForLeavingEarly()
        {
            _demo = new DemoResortFixture(guests: 100, timed: true, restaurants: true);
            var traffic = _demo.Traffic;
            var funds = _demo.Facilities.Funds;
            long received = funds.Received;
            var windows = traffic.TicketWindows;
            Assert.AreEqual(StarterFacilities.LodgeName, windows.Windows.Single().Name);

            double end = traffic.Day.CloseSeconds + 3600.0;
            for (long t = 0; t < (long)(end / 0.1); t += 3000) traffic.AdvanceTicks(3000);
            TestContext.WriteLine(traffic.TicketsLine());

            var roster = _demo.Guests.Roster;
            var turnedAway = traffic.Departures.Where(d => d.Kind == DepartureKind.TurnedAway).Select(d => d.GuestId).ToHashSet();
            var admitted = roster.Guests.Where(g => g.Needs.Arrived && !turnedAway.Contains(g.Id)).ToList();
            Assert.Greater(admitted.Count, 50);
            Assert.Greater(turnedAway.Count, 0, "some could not afford a ticket");
            Assert.AreEqual(admitted.Count - windows.GaveUp, windows.Records.Count, "one record per admitted guest served at a window (Step 7.8: a guest who gave up in line has none)");
            Assert.AreEqual(windows.Records.Count, windows.Records.Select(r => r.GuestId).Distinct().Count(), "never two for one visit");
            Assert.IsTrue(turnedAway.All(id => windows.Of(id) == null), "turned away: no record");

            var dayGuests = admitted.Where(g => g.Admission == GuestAdmission.DayTicket && windows.Of(g.Id) != null).ToList();
            Assert.AreEqual(dayGuests.Count, windows.PaidVisits, "one paid record per day guest");
            Assert.AreEqual(admitted.Count - dayGuests.Count, windows.PassesScanned);
            foreach (var g in dayGuests)
            {
                var ticket = g.Needs.Requests.Single(r => r.Kind == GuestRequestKind.Ticket);
                Assert.AreEqual(GuestRequestStatus.Served, ticket.Status, g.ToString());
                Assert.AreEqual(ticket.Dollars, windows.Of(g.Id).Dollars);
                // Step 7.8: the sale is recorded when it completes, a ticket-time after the guest reached a window.
                Assert.GreaterOrEqual(windows.Of(g.Id).Seconds, g.Needs.ArrivedSeconds + windows.Operations.TicketSeconds - 1e-6);
            }

            Assert.IsTrue(admitted.Where(g => g.Admission == GuestAdmission.SeasonPass).All(g => windows.Of(g.Id).Dollars == 0));
            long meals = traffic.Restaurants.Sold * _demo.Guests.Roster.Settings.Needs.MealDollars;
            Assert.AreEqual(received + windows.TicketRevenue + meals + traffic.Rentals.Revenue, funds.Received, "tickets, meals and rentals are the only takings");
            Assert.IsNull(ServiceLedger.Check(funds.Ledger, traffic.CompletedServices), "every completed service is in the ledger once (Step 8.1)");
            Assert.IsNull(funds.Ledger.Check());
            Assert.AreEqual(0, funds.Ledger.DuplicatesRefused);
            Assert.IsTrue(traffic.CompletedServices.Where(s => s.Dollars > 0).All(s => !ServiceLedger.Post(funds, s)), "posting a completed service again is refused");
            Assert.IsTrue(funds.Entries.All(e => e.Day == 1 && e.Seconds >= 0.0 && e.Seconds <= end));
            var early = traffic.Departures.Where(d => d.Kind == DepartureKind.Left && d.Seconds < traffic.Day.CloseSeconds && windows.Of(d.GuestId)?.Paid == true).ToList();
            Assert.Greater(early.Count, 0, "some day guests leave before closing");
            Assert.IsFalse(funds.Entries.Any(e => e.Description.Contains("efund")), "leaving early refunds nothing");
        }
    }
}
