using System;
using System.Linq;
using ChairliftCo.Core.Buildings;
using ChairliftCo.Core.Economy;
using ChairliftCo.Core.Randomness;
using ChairliftCo.Core.Saves;
using ChairliftCo.Core.Spatial;
using NUnit.Framework;

namespace ChairliftCo.Tests.EditMode
{
    /// <summary>Step 12.5: a resort's buildings left in the middle of a busy day and gone on with, line for line and meal for meal.</summary>
    public sealed class BuildingsStateTests
    {
        /// <summary>Buildings with guests coming and going by a fixed plan of chance.</summary>
        sealed class Village
        {
            public readonly FacilityPlan Plan = new FacilityPlan();
            public readonly TicketWindows Tickets = new TicketWindows();
            public readonly Rentals Rentals = new Rentals();
            public readonly Parking Parking = new Parking();
            public readonly Restaurants Restaurants = new Restaurants();
            public Funds Funds = new Funds(500_000);
            public string Heard = "";

            static FacilityFootprint At(FacilityKind kind, double east) => new FacilityFootprint(FacilityCatalog.Get(kind), new MapPoint(1_000 + east, 1_000), 180);

            public static Village Built()
            {
                var v = new Village();
                v.Plan.PlaceStarter(At(FacilityKind.Lodge, 0), "Base Lodge");
                foreach (var kind in new[] { FacilityKind.TicketOffice, FacilityKind.RentalShop, FacilityKind.Restaurant, FacilityKind.ParkingLot, FacilityKind.Restaurant }) v.Plan.Place(At(kind, 100 * v.Plan.Count));
                v.Sync();
                v.Restaurants.OpenDay(v.Funds);
                return v;
            }

            public void Sync()
            {
                Tickets.Sync(Plan);
                Rentals.Sync(Plan);
                Parking.Sync(Plan);
                Restaurants.Sync(Plan);
            }

            /// <summary>One step of ten seconds: everybody does what the hour's chance has for them.</summary>
            public void Step(int step)
            {
                double now = step * 10.0;
                Funds.Ledger.At(now);
                var chance = DeterministicRandom.ForItem(7, 99, (ulong)step);
                int guest = step + 1;
                if (step < 700)
                {
                    Parking.Park(guest, 5, Funds, now);
                    Tickets.Join(guest, now, 75, 200.0 + 900.0 * chance.NextDouble());
                }

                if (step == 300) Plan.Remove(3); // the rental shop, with sets out and guests in line
                if (step == 500) Plan.Remove(4); // a restaurant, with guests at its tables
                Sync();
                foreach (var e in Tickets.Advance(now, Funds))
                {
                    Hear(e.Kind + " " + e.GuestId, e.Seconds);
                    if (e.Kind == PointEventKind.Served && e.GuestId % 2 == 0) Rentals.Join(e.GuestId, now, 40, 300.0 + 600.0 * chance.NextDouble());
                }

                foreach (var e in Rentals.Advance(now, Funds)) Hear("set " + e.Kind + " " + e.GuestId, e.Seconds);
                int hungry = guest - 60;
                if (hungry > 0 && step % 2 == 0 && step < 1_200)
                    Hear("meal " + Restaurants.Visit(hungry, Restaurants.All.Select(r => new RestaurantChoice(r, 40.0 + 10.0 * r.Site.Id)).ToList(), now, 600.0 * (1.0 + chance.NextDouble()), 20).Outcome, hungry);
                foreach (var e in Restaurants.Advance(now)) Hear("meal " + e.Kind + " " + e.GuestId + " " + e.Restaurant?.Name, e.Seconds);
                int gone = guest - 250;
                if (gone <= 0) return;
                Rentals.Return(gone, Funds, now);
                Parking.Leave(gone);
            }

            void Hear(string what, double at) => Heard += what + "@" + at.ToString("R") + "\n";

            public BuildingsState Capture() => BuildingsState.Of(Plan, Tickets, Rentals, Parking, Restaurants);

            /// <summary>Another village, from the bytes of this one.</summary>
            public Village Loaded()
            {
                var v = new Village { Funds = new Funds(0), Heard = Heard };
                v.Funds.Ledger.Restore(StateFormat.Read<LedgerState>(StateFormat.Write(Funds.Ledger.Capture().ToState())));
                StateFormat.Read<BuildingsState>(StateFormat.Write(Capture())).Restore(v.Plan, v.Tickets, v.Rentals, v.Parking, v.Restaurants, v.Funds);
                return v;
            }
        }

        [TestCase(0)]
        [TestCase(150)]
        [TestCase(301, TestName = "Just after the rental shop was torn down")]
        [TestCase(501, TestName = "Just after a restaurant was torn down")]
        [TestCase(900)]
        public void LeftAndGoneOnWith_TheDayEndsTheSame(int saved)
        {
            var one = Village.Built();
            for (int step = 0; step < saved; step++) one.Step(step);
            var two = one.Loaded();
            Assert.IsNull(StateDiff.First(one.Capture(), two.Capture()), "what was loaded is what was saved");

            for (int step = saved; step < 1_500; step++)
            {
                one.Step(step);
                two.Step(step);
            }

            Assert.AreEqual(one.Heard, two.Heard);
            Assert.IsNull(StateDiff.First(one.Capture(), two.Capture()));
            Assert.IsNull(StateDiff.First(one.Funds.Ledger.Capture().ToState(), two.Funds.Ledger.Capture().ToState()), "to the cent, and nothing paid twice");
            Assert.Greater(one.Tickets.GaveUp + one.Rentals.GaveUp, 0, "the day had its queues");
            Assert.Greater(one.Restaurants.All.Sum(r => r.Served), 50);
        }

        [Test]
        public void ABuildingUpgradedOrRemovedBetweenTwoTicks_IsNoSurprise()
        {
            var one = Village.Built();
            for (int step = 0; step < 280; step++) one.Step(step);
            one.Plan.Remove(3);
            one.Plan.Remove(6);
            var two = one.Loaded(); // before the services have heard of it
            for (int step = 280; step < 600; step++)
            {
                if (step == 300) continue;
                one.Step(step);
                two.Step(step);
            }

            Assert.AreEqual(one.Heard, two.Heard);
            Assert.IsNull(StateDiff.First(one.Capture(), two.Capture()));
        }

        [Test]
        public void WhatCannotBe_IsRefused()
        {
            void Refused(Action<BuildingsState> change)
            {
                var one = Village.Built();
                for (int step = 0; step < 200; step++) one.Step(step);
                var state = one.Capture();
                change(state);
                var v = new Village();
                Assert.Throws<ArgumentException>(() => state.Restore(v.Plan, v.Tickets, v.Rentals, v.Parking, v.Restaurants, v.Funds));
            }

            Refused(s => s.Sites[1].Id = s.Sites[0].Id);
            Refused(s => s.Tickets.Points[0].Site = 77);
            Refused(s => s.Rentals.RentedFrom[0].Item2 = 5);
            Refused(s => s.NextId = 2);
        }
    }
}
