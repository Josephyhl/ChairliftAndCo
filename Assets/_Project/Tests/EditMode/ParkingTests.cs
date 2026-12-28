using System;
using System.Linq;
using ChairliftCo.Core.Buildings;
using ChairliftCo.Core.Spatial;
using NUnit.Framework;

namespace ChairliftCo.Tests.EditMode
{
    /// <summary>
    /// Step 7.7 in Core: a new parking lot has 200 spaces; a car parks at the lot nearest the base with a free space, goes on to
    /// another lot when that one is full, and finds no place when all are full; leaving frees the space.
    /// </summary>
    public class ParkingTests
    {
        static FacilityFootprint Lot(double east, double north) =>
            new FacilityFootprint(FacilityCatalog.Get(FacilityKind.ParkingLot), new MapPoint(east, north), 90.0);

        static readonly MapPoint Base = new MapPoint(1000, 1000);

        [Test]
        public void CarsParkNearestTheBase_GoOnToAnotherLotWhenFull_AndFindNoPlaceWhenAllAreFull()
        {
            var plan = new FacilityPlan();
            var far = plan.Place(Lot(1600, 1000));
            var near = plan.PlaceStarter(Lot(800, 1000), "Base Lot");
            plan.Place(new FacilityFootprint(FacilityCatalog.Get(FacilityKind.Restaurant), new MapPoint(1000, 1200), 0.0));
            var parking = new Parking();
            parking.Sync(plan, Base);
            CollectionAssert.AreEqual(new[] { "Base Lot", far.Name }, parking.Lots.Select(l => l.Name).ToArray(), "nearest the base first; only lots park cars");
            Assert.AreEqual(400, parking.Spaces);
            var baseLot = parking.Of(near.Id);
            var other = parking.Of(far.Id);

            for (int id = 1; id <= 200; id++) Assert.AreSame(baseLot, parking.Park(id));
            Assert.IsTrue(baseLot.IsFull);
            Assert.AreEqual(0, parking.SentToAnotherLot);
            Assert.Throws<InvalidOperationException>(() => parking.Park(5), "one car per guest");

            Assert.AreSame(other, parking.Park(201), "the Base Lot is full: on to the other lot");
            Assert.AreEqual(1, parking.SentToAnotherLot);
            Assert.AreEqual(1, baseLot.SentElsewhere);
            for (int id = 202; id <= 400; id++) parking.Park(id);
            Assert.IsFalse(parking.HasSpace);
            Assert.IsNull(parking.Park(401), "every lot is full");
            Assert.AreEqual(400, parking.ParkedToday, "a car that found no place did not park");
            Assert.IsNull(parking.CarOf(401));

            Assert.AreSame(baseLot, parking.Leave(17), "leaving frees the space");
            Assert.IsNull(parking.Leave(17));
            Assert.AreEqual(1, parking.Free);
            Assert.AreSame(baseLot, parking.Park(402), "and the next car takes it");
            Assert.AreEqual(parking.Used, parking.Lots.Sum(l => l.Used));
            foreach (var l in parking.Lots) Assert.AreEqual(l.Spaces, l.Used + l.Free);
            StringAssert.StartsWith("401 parked · 200 to another lot · 0 turned away (full) · 0 of 400 spaces free · Base Lot 0/200", parking.Describe());
        }

        [Test]
        public void ARemovedLotTakesNoNewCars_ButItsCarsDriveOut()
        {
            var plan = new FacilityPlan();
            var site = plan.Place(Lot(800, 1000));
            var parking = new Parking();
            parking.Sync(plan, Base);
            parking.Park(1);
            Assert.IsTrue(plan.Remove(site.Id));
            parking.Sync(plan, Base);
            Assert.IsFalse(parking.HasOpenLot);
            Assert.IsFalse(parking.HasSpace);
            Assert.IsNull(parking.Park(2));
            StringAssert.Contains("(removed)", parking.Describe());
            Assert.IsNotNull(parking.Leave(1));
            Assert.AreEqual(0, parking.Lots.Count);
            Assert.AreEqual("no parking lot", parking.Describe());
            Assert.AreEqual(200, Parking.SpacesOf(FacilityCatalog.Get(FacilityKind.ParkingLot)));
        }
    }
}
