using System;
using System.Linq;
using ChairliftCo.Core.Buildings;
using ChairliftCo.Core.Economy;
using ChairliftCo.Core.Spatial;
using NUnit.Framework;

namespace ChairliftCo.Tests.EditMode
{
    /// <summary>
    /// Step 7.6 in Core: the lodge's desk and every rental shop own sets; renting moves a set from the racks to a guest and
    /// returning moves it back to the same desk, so available + out = sets and rented = out + returned at every step, and a
    /// return is never a second sale.
    /// </summary>
    public class RentalTests
    {
        static FacilityFootprint F(FacilityKind kind, double east, double north) =>
            new FacilityFootprint(FacilityCatalog.Get(kind), new MapPoint(east, north), 180.0);

        static void AssertConserved(Rentals rentals)
        {
            foreach (var d in rentals.Desks)
            {
                Assert.AreEqual(d.Sets, d.Available + d.Out, d.Name);
                Assert.AreEqual(d.RentedToday, d.Out + d.Returned, d.Name);
            }

            Assert.AreEqual(rentals.RentedToday, rentals.Out + rentals.Returned);
        }

        [Test]
        public void SetsAreConserved_RentedAtTheDeskWithMostLeft_ReturnedToTheSameDesk_WithoutASecondSale()
        {
            var plan = new FacilityPlan();
            plan.PlaceStarter(F(FacilityKind.Lodge, 1000, 1000), "Base Lodge");
            plan.Place(F(FacilityKind.Restaurant, 1100, 1000));
            var rentals = new Rentals();
            rentals.Sync(plan);
            var funds = new Funds(0);
            Assert.AreEqual(1, rentals.Desks.Count, "only the lodge rents");
            var lodge = rentals.Desks[0];
            Assert.AreEqual(Rentals.SetsOf(FacilityCatalog.Get(FacilityKind.Lodge)), lodge.Sets);
            Assert.AreEqual(lodge.Sets, rentals.Available);

            for (int id = 1; id <= 10; id++)
            {
                Assert.AreSame(lodge, rentals.Rent(id, 40, funds));
                AssertConserved(rentals);
            }

            Assert.AreEqual(400, funds.Balance);
            Assert.Throws<InvalidOperationException>(() => rentals.Rent(3, 40, funds), "one set a guest a day");

            // A rental shop opens with more sets: it rents until both have as many left.
            var shopSite = plan.Place(F(FacilityKind.RentalShop, 1200, 1000));
            rentals.Sync(plan);
            var shop = rentals.Of(shopSite.Id);
            Assert.AreEqual(120, shop.Sets);
            for (int id = 11; id <= 80; id++) rentals.Rent(id, 40, funds);
            Assert.AreEqual(70, shop.Out);
            Assert.AreEqual(lodge.Available, shop.Available, "the desk with the most sets left rents next");
            AssertConserved(rentals);

            Assert.AreSame(lodge, rentals.Return(4), "back to the desk it came from");
            Assert.AreSame(shop, rentals.Return(50));
            Assert.IsNull(rentals.Return(50), "nothing more to return");
            Assert.IsNull(rentals.Return(999));
            Assert.AreEqual(80 * 40, funds.Balance, "returns are free: no second sale");
            Assert.AreEqual(80 * 40, rentals.Revenue);
            AssertConserved(rentals);
            Assert.AreEqual(2, rentals.Returned);
        }

        [Test]
        public void ADemolishedShopRentsNothing_ButTakesItsSetsBack_AndEmptyRacksRentNothing()
        {
            var plan = new FacilityPlan();
            var shopSite = plan.Place(F(FacilityKind.RentalShop, 1200, 1000));
            var rentals = new Rentals();
            rentals.Sync(plan);
            var shop = rentals.Of(shopSite.Id);
            rentals.Rent(1, 40, null);
            Assert.IsTrue(plan.Remove(shopSite.Id));
            rentals.Sync(plan);
            Assert.IsFalse(shop.IsOpen);
            Assert.AreEqual(0, rentals.Available, "a closed desk rents nothing");
            Assert.IsNull(rentals.Rent(2, 40, null));
            StringAssert.Contains("(closed)", rentals.Describe());
            Assert.AreSame(shop, rentals.Return(1), "its set still comes back");
            Assert.AreEqual(0, rentals.Desks.Count, "and then it is gone");
            Assert.AreEqual(1, rentals.RentedToday);
            Assert.AreEqual(1, rentals.Returned);

            var lodgePlan = new FacilityPlan();
            lodgePlan.PlaceStarter(F(FacilityKind.Lodge, 1000, 1000), "Base Lodge");
            var lodgeOnly = new Rentals();
            lodgeOnly.Sync(lodgePlan);
            for (int id = 1; id <= 60; id++) Assert.IsNotNull(lodgeOnly.Rent(id, 40, null));
            Assert.IsNull(lodgeOnly.Rent(61, 40, null), "out of sets");
            AssertConserved(lodgeOnly);
        }
    }
}
