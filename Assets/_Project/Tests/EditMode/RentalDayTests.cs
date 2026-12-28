using System.Linq;
using ChairliftCo.Core.Guests;
using NUnit.Framework;

namespace ChairliftCo.Tests.EditMode
{
    /// <summary>
    /// Step 7.6 acceptance in the game ("conserve available, rented and returned sets"): over a timed demo day every guest without
    /// gear rents a set at the Base Lodge on admission and brings it back when it leaves, available + out = sets throughout and
    /// rented = out + returned; returns are no second sale; with the racks nearly empty, guests who need a set are turned away.
    /// </summary>
    public class RentalDayTests
    {
        DemoResortFixture _demo;

        [TearDown]
        public void TearDown()
        {
            _demo?.Dispose();
            _demo = null;
        }

        [Test]
        public void DemoDay_RentersTakeASetOnArrival_AndBringItBack_SetsAreConservedThroughout()
        {
            _demo = new DemoResortFixture(guests: 100, timed: true, restaurants: true);
            var traffic = _demo.Traffic;
            var rentals = traffic.Rentals;
            var lodge = rentals.Desks.Single();
            int mostOut = 0;
            double end = traffic.Day.CloseSeconds + 3600.0;
            for (long t = 0; t < (long)(end / 0.1); t += 1200)
            {
                traffic.AdvanceTicks(1200);
                Assert.AreEqual(lodge.Sets, lodge.Available + lodge.Out);
                Assert.AreEqual(rentals.RentedToday, rentals.Out + rentals.Returned);
                int renting = _demo.Guests.Roster.Guests.Count(g => GuestNeeds.Present(g.State) && rentals.RentedFrom(g.Id) != null);
                Assert.AreEqual(rentals.Out, renting, "every set out is with a guest at the resort");
                mostOut = System.Math.Max(mostOut, rentals.Out);
            }

            TestContext.WriteLine(traffic.RentalsLine());
            var renters = _demo.Guests.Roster.Guests.Where(g => g.NeedsRental && traffic.TicketWindows.Of(g.Id) != null).ToList();
            Assert.Greater(renters.Count, 5);
            Assert.AreEqual(renters.Count, rentals.RentedToday, "one set per admitted guest without gear");
            Assert.AreEqual(rentals.RentedToday, rentals.Returned, "every set came back by the end of the day");
            Assert.AreEqual(0, rentals.Out);
            Assert.AreEqual(lodge.Sets, lodge.Available);
            Assert.Greater(mostOut, 0);
            Assert.IsTrue(renters.All(g => g.Needs.Latest(GuestRequestKind.Rental).Status == GuestRequestStatus.Served));
            long sales = _demo.Facilities.Funds.Entries.Where(e => e.Description.StartsWith("Rental: ")).Sum(e => e.CashCents) / 100;
            Assert.AreEqual(renters.Count * _demo.Guests.Roster.Settings.Needs.RentalDollars, sales, "one sale per set rented; returns are free");
        }

        [Test]
        public void DemoDay_WithTheRacksNearlyEmpty_GuestsWhoNeedASetAreTurnedAway()
        {
            _demo = new DemoResortFixture(guests: 100, timed: true, restaurants: true);
            var traffic = _demo.Traffic;
            var rentals = traffic.Rentals;
            // A school group has the lodge's sets for the day, all but three.
            for (int k = 0; rentals.Available > 3; k++) rentals.Rent(100_000 + k, 0, null);
            double end = traffic.Day.CloseSeconds + 3600.0;
            for (long t = 0; t < (long)(end / 0.1); t += 3000) traffic.AdvanceTicks(3000);

            var noSet = traffic.Departures.Where(d => d.Kind == DepartureKind.TurnedAway && d.Reason == "no rental sets left").ToList();
            TestContext.WriteLine(traffic.RentalsLine() + "\n" + noSet.Count + " turned away for want of a set");
            Assert.Greater(noSet.Count, 0, "guests who need a set are turned away when none is left");
            Assert.IsTrue(noSet.All(d => _demo.Guests.Roster.Find(d.GuestId).NeedsRental));
            Assert.IsTrue(noSet.All(d => traffic.TicketWindows.Of(d.GuestId) == null), "and buy no ticket");
            Assert.AreEqual(rentals.RentedToday, rentals.Out + rentals.Returned);
        }
    }
}
