using System.Linq;
using ChairliftCo.Core.Buildings;
using ChairliftCo.Core.Guests;
using ChairliftCo.Core.Spatial;
using NUnit.Framework;

namespace ChairliftCo.Tests.EditMode
{
    /// <summary>
    /// Step 7.7 acceptance in the game ("record arrivals rejected by a full lot"; owner: guests use the resort's other lots when
    /// one is full, and are refused with a bad review when all are full): over a timed demo day every admitted guest parks at
    /// the Base Lot and frees its space when it leaves; with the Base Lot nearly full, guests go on to a second lot, and once
    /// both are full arrivals are turned away, each recorded with the reason and a bad review.
    /// </summary>
    public class ParkingDayTests
    {
        DemoResortFixture _demo;

        [TearDown]
        public void TearDown()
        {
            _demo?.Dispose();
            _demo = null;
        }

        void RunDay(int chunk = 1200, System.Action check = null)
        {
            var traffic = _demo.Traffic;
            double end = traffic.Day.CloseSeconds + 3600.0;
            for (long t = 0; t < (long)(end / 0.1); t += chunk)
            {
                traffic.AdvanceTicks(chunk);
                check?.Invoke();
            }

            TestContext.WriteLine(traffic.ParkingLine());
        }

        [Test]
        public void DemoDay_EveryAdmittedGuestParksAtTheBaseLot_AndFreesItsSpaceOnLeaving()
        {
            _demo = new DemoResortFixture(guests: 100, timed: true, restaurants: true);
            var traffic = _demo.Traffic;
            var parking = traffic.Parking;
            var baseLot = parking.Lots.Single();
            Assert.AreEqual(StarterFacilities.LotName, baseLot.Name);
            Assert.AreEqual(200, baseLot.Spaces);
            int most = 0;
            RunDay(check: () =>
            {
                int present = _demo.Guests.Roster.Guests.Count(g => GuestNeeds.Present(g.State));
                Assert.AreEqual(present, parking.Used, "one car in the lot for every guest at the resort");
                most = System.Math.Max(most, parking.Used);
            });

            Assert.AreEqual(traffic.TicketWindows.Records.Count, parking.ParkedToday, "every admitted guest parked");
            Assert.AreEqual(0, parking.Used, "and drove off");
            Assert.AreEqual(0, parking.TurnedAwayFull);
            Assert.Greater(most, 20);
        }

        [Test]
        public void DemoDay_AFullLotSendsGuestsToAnotherLot_AndWhenAllAreFullArrivalsAreTurnedAwayWithABadReview()
        {
            _demo = new DemoResortFixture(guests: 100, timed: true, restaurants: true);
            var traffic = _demo.Traffic;
            var parking = traffic.Parking;
            var baseLot = parking.Lots.Single();
            // An event fills the Base Lot; a second lot was built east of the base; it too is mostly taken.
            int fake = 100_000;
            while (!baseLot.IsFull) parking.Park(fake++);
            var site = _demo.Facilities.Plan.Place(new FacilityFootprint(FacilityCatalog.Get(FacilityKind.ParkingLot), new MapPoint(1500, 300), 90.0));
            var second = traffic.Parking.Of(site.Id);
            Assert.AreSame(second, parking.Lots[1], "farther from the base than the Base Lot");
            while (second.Free > 12) parking.Park(fake++);
            for (int k = 0; k < 6; k++) parking.Leave(100_000 + k); // six cars leave the Base Lot early
            Assert.AreEqual(6, baseLot.Free);

            RunDay(chunk: 600);

            Assert.GreaterOrEqual(baseLot.ParkedToday - baseLot.Spaces, 6, "the Base Lot took the six freed spaces first");
            Assert.Greater(second.ParkedToday - (second.Spaces - 12), 0, "guests went on to the second lot");
            Assert.Greater(parking.SentToAnotherLot, 0);
            Assert.Greater(baseLot.SentElsewhere, 0);

            var refused = traffic.Departures.Where(d => d.Kind == DepartureKind.TurnedAway && d.Reason == "every parking lot was full").ToList();
            Assert.Greater(refused.Count, 0, "with every lot full, arrivals are turned away");
            Assert.AreEqual(refused.Count, parking.TurnedAwayFull, "each one recorded");
            foreach (var d in refused)
            {
                var guest = _demo.Guests.Roster.Find(d.GuestId);
                var review = guest.Satisfaction.Events.Single(e => e.Driver == SatisfactionDriver.Parking);
                Assert.Less(review.Points, 0, "a bad review");
                Assert.AreEqual(SatisfactionDriver.Parking, d.MainDeduction, d.Describe(traffic.Day));
                Assert.IsNull(traffic.TicketWindows.Of(d.GuestId), "it bought nothing");
                Assert.IsNull(parking.CarOf(d.GuestId));
            }

            TestContext.WriteLine(refused.Count + " turned away; e.g. " + refused[0].Describe(traffic.Day));
        }
    }
}
