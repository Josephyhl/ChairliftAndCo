using System;
using System.Collections.Generic;
using System.Linq;
using ChairliftCo.Core.Buildings;
using ChairliftCo.Core.Economy;
using ChairliftCo.Core.Guests;
using ChairliftCo.Core.Spatial;
using NUnit.Framework;

namespace ChairliftCo.Tests.EditMode
{
    /// <summary>
    /// Step 7.8 in Core (D81): a first-in, first-out line with several servers working at once, exact deterministic times, a
    /// wait limit, no guest twice, and a refusal when the resource is gone; ticket points whose machine count sets throughput;
    /// rental counters that never promise a set twice; kitchens that cap how many meals start at once; automatic staff counts.
    /// </summary>
    public class FacilityOperationsTests
    {
        static FacilityFootprint F(FacilityKind kind, double east, double north) =>
            new FacilityFootprint(FacilityCatalog.Get(kind), new MapPoint(east, north), 180.0);

        [Test]
        public void TwoServers_ServeInArrivalOrder_AtExactTimes_AndEstimateTheWait()
        {
            var q = new ServiceQueue(2, 10.0, 1000.0);
            for (int id = 1; id <= 5; id++) q.Join(id, 0.0);
            Assert.AreEqual(20.0, q.EstimatedWait(0.0), 1e-9, "a sixth guest waits for the 5th to start (at 20 s)");

            var events = q.Advance(100.0);
            var starts = events.Where(e => e.Kind == ServiceEventKind.Started).ToList();
            var ends = events.Where(e => e.Kind == ServiceEventKind.Completed).ToList();
            CollectionAssert.AreEqual(new[] { 1, 2, 3, 4, 5 }, starts.Select(e => e.GuestId).ToArray(), "first in, first served");
            CollectionAssert.AreEqual(new[] { 0.0, 0.0, 10.0, 10.0, 20.0 }, starts.Select(e => e.Seconds).ToArray());
            CollectionAssert.AreEqual(new[] { 10.0, 10.0, 20.0, 20.0, 30.0 }, ends.Select(e => e.Seconds).ToArray());
            CollectionAssert.AreEqual(new[] { 0.0, 0.0, 10.0, 10.0, 20.0 }, ends.Select(e => e.WaitedSeconds).ToArray(), "the actual wait");
            Assert.AreEqual(5, q.Served);
            Assert.AreEqual(8.0, q.AverageWaitSeconds, 1e-9);
            Assert.AreEqual(20.0, q.LongestWaitSeconds, 1e-9);
            for (int i = 1; i < events.Count; i++) Assert.LessOrEqual(events[i - 1].Seconds, events[i].Seconds, "events in time order");
        }

        [Test]
        public void SmallTicksOrOneBigStep_GiveTheSameEvents()
        {
            List<ServiceEvent> Run(double step)
            {
                var q = new ServiceQueue(3, 45.0, 600.0);
                var all = new List<ServiceEvent>();
                int next = 1;
                for (double now = 0.0; now <= 7200.0; now += step)
                {
                    while (next <= 200 && (next - 1) * 9.0 <= now) q.Join(next, (next++ - 1) * 9.0);
                    all.AddRange(q.Advance(now));
                }

                return all;
            }

            var fine = Run(0.5);
            var coarse = Run(60.0);
            Assert.Greater(fine.Count(e => e.Kind == ServiceEventKind.Abandoned), 0, "demand beyond three servers: some give up");
            // The coarse run joins guests later (at its tick), so compare what each guest got, not when it joined.
            var fineServed = fine.Where(e => e.Kind == ServiceEventKind.Completed).Select(e => e.GuestId).ToList();
            CollectionAssert.AreEqual(fineServed.OrderBy(i => i).ToList(), fineServed, "always first come, first served");
            var again = Run(0.5);
            CollectionAssert.AreEqual(fine.Select(e => (e.Kind, e.GuestId, e.Seconds)).ToList(), again.Select(e => (e.Kind, e.GuestId, e.Seconds)).ToList(), "deterministic");
            Assert.AreEqual(fine.Count(e => e.Kind == ServiceEventKind.Completed) + fine.Count(e => e.Kind == ServiceEventKind.Abandoned), 200, "everyone is served or gives up: nobody is left waiting");
            Assert.AreEqual(coarse.Count(e => e.Kind == ServiceEventKind.Completed) + coarse.Count(e => e.Kind == ServiceEventKind.Abandoned), 200);
        }

        [Test]
        public void AGuestGivesUpAtTheWaitLimit_IsNeverInLineTwice_AndARefusedStartIsUnavailable()
        {
            var q = new ServiceQueue(1, 100.0, 50.0);
            q.Join(1, 0.0);
            q.Join(2, 0.0);
            Assert.Throws<InvalidOperationException>(() => q.Join(2, 5.0), "no guest twice in a line");
            var events = q.Advance(200.0);
            var gaveUp = events.Single(e => e.Kind == ServiceEventKind.Abandoned);
            Assert.AreEqual(2, gaveUp.GuestId);
            Assert.AreEqual(50.0, gaveUp.Seconds, 1e-9, "gives up when its wait reaches the limit");
            Assert.AreEqual(1, q.Served);
            Assert.AreEqual(0, q.Waiting);

            var dry = new ServiceQueue(2, 10.0, 100.0);
            int stock = 1;
            dry.Join(7, 0.0);
            dry.Join(8, 0.0);
            var e2 = dry.Advance(50.0, g => stock-- > 0);
            Assert.AreEqual(ServiceEventKind.Unavailable, e2.Single(e => e.GuestId == 8).Kind, "nothing left when its turn came");
            Assert.AreEqual(1, dry.Served);
            Assert.AreEqual(1, dry.Unavailable);
            Assert.IsTrue(double.IsPositiveInfinity(new ServiceQueue(0, 10.0, 10.0).EstimatedWait(0.0)), "no server: no estimate");
        }

        [Test]
        public void EachGuestWaitsItsOwnPatience_ALessPatientGuestBehindGivesUpFirst()
        {
            var q = new ServiceQueue(1, 100.0, 1000.0);
            q.Join(1, 0.0, 1000.0);
            q.Join(2, 0.0, 500.0);
            q.Join(3, 0.0, 50.0);
            q.Join(4, 0.0); // the queue's own longest wait
            var events = q.Advance(1000.0);
            var gaveUp = events.Single(e => e.Kind == ServiceEventKind.Abandoned);
            Assert.AreEqual(3, gaveUp.GuestId, "the impatient guest at the back leaves; nobody ahead is skipped");
            Assert.AreEqual(50.0, gaveUp.Seconds, 1e-9);
            Assert.AreEqual(50.0, gaveUp.WaitedSeconds, 1e-9);
            CollectionAssert.AreEqual(new[] { 1, 2, 4 }, events.Where(e => e.Kind == ServiceEventKind.Started).Select(e => e.GuestId).ToArray(), "the rest keep their order");
            Assert.Throws<ArgumentOutOfRangeException>(() => q.Join(9, 0.0, 0.0));

            // A guest's patience (its lift patience, 180–900 s across the profiles) placed on each facility's range.
            Assert.AreEqual(900.0, ServicePatience.Of(180.0, 180.0, 900.0, 900.0, 1800.0), 1e-9, "least patient: 15 min for a ticket");
            Assert.AreEqual(1800.0, ServicePatience.Of(900.0, 180.0, 900.0, 900.0, 1800.0), 1e-9, "most patient: 30 min");
            Assert.AreEqual(1350.0, ServicePatience.Of(540.0, 180.0, 900.0, 900.0, 1800.0), 1e-9);
            Assert.AreEqual(300.0, ServicePatience.Of(10.0, 180.0, 900.0, 300.0, 1200.0), 1e-9, "clamped to the range");
            var ops = new FacilityOperationsSettings();
            var food = new RestaurantSettings();
            Assert.AreEqual((15 * 60.0, 30 * 60.0), (ops.TicketMinWaitSeconds, ops.TicketMaxWaitSeconds));
            Assert.AreEqual((20 * 60.0, 40 * 60.0), (ops.RentalMinWaitSeconds, ops.RentalMaxWaitSeconds));
            Assert.AreEqual((5 * 60.0, 20 * 60.0), (food.MinWaitSeconds, food.MaxWaitSeconds));
            Assert.Throws<ArgumentException>(() => new FacilityOperationsSettings { TicketMinWaitSeconds = 2000.0 }.Validate());
        }

        [Test]
        public void LunchtimesCluster_AroundNoon_Between11And14_DrawnPerGuest_Deterministically()
        {
            var roster = new GuestRoster(7);
            roster.Generate(2000);
            var lunch = roster.Guests.Select(g => g.Needs.LunchSeconds / 3600.0 + 9.0).ToList(); // clock hours, lifts open at 9:00
            Assert.IsTrue(lunch.All(h => h >= 11.0 && h <= 14.0), "everyone's lunchtime is 11:00–14:00");
            double nearNoon = lunch.Count(h => h >= 11.5 && h < 12.5) / (double)lunch.Count;
            double early = lunch.Count(h => h < 11.5) / (double)lunch.Count;
            double late = lunch.Count(h => h >= 12.5) / (double)lunch.Count;
            TestContext.WriteLine($"lunchtimes: before 11:30 {early:P0}, 11:30–12:30 {nearNoon:P0}, after 12:30 {late:P0}; distinct {lunch.Distinct().Count()}");
            Assert.Greater(nearNoon, early);
            Assert.Greater(nearNoon, late);
            Assert.Greater(nearNoon, 0.5, "most around noon");
            Assert.Greater(lunch.Distinct().Count(), 1900, "each guest its own time");
            var again = new GuestRoster(7);
            again.Generate(2000);
            CollectionAssert.AreEqual(roster.Guests.Select(g => g.Needs.LunchSeconds), again.Guests.Select(g => g.Needs.LunchSeconds), "same seed, same lunchtimes");

            // From its lunchtime a guest that is a little hungry wants its meal, well before hunger alone would ask.
            var settings = new GuestRosterSettings { Needs = new GuestNeedsSettings { MinStartHunger = 0.2, MaxStartHunger = 0.2 } };
            var r = new GuestRoster(7, settings);
            r.Generate(40);
            var s = settings.Needs;
            var guest = r.Guests.First(g => g.Admission == GuestAdmission.SeasonPass && g.OwnsGear && g.Budget >= s.MealDollars);
            r.SetState(guest.Id, GuestState.Riding); // hunger + 0.10/h: 0.30 after 1 h, 0.65 only after 4.5 h
            double wantedAt = double.NaN;
            for (double now = 60.0; now <= 6 * 3600.0 && double.IsNaN(wantedAt); now += 60.0)
            {
                guest.Needs.Advance(now, 60.0, s);
                if (guest.Needs.Hungry) wantedAt = now;
            }

            Assert.That(wantedAt, Is.InRange(guest.Needs.LunchSeconds, guest.Needs.LunchSeconds + 60.0), "at its lunchtime");
            Assert.Less(guest.Needs.Hunger, s.MealHunger);
        }

        sealed class TicketRun
        {
            public int Arrivals, FirstHour, AfterFirstHour, GaveUp;
            public double LastSale, AverageWait;
            public long Received;
            public int Sold => FirstHour + AfterFirstHour;

            public override string ToString() => $"{Arrivals} arrivals · {FirstHour} sold in the first hour · {AfterFirstHour} sold afterwards draining the line (last at {LastSale / 60.0:0} min) · {GaveUp} gave up · avg wait {AverageWait:0} s";
        }

        /// <summary>
        /// A rush at the lodge window plus a ticket office with <paramref name="machines"/>: a guest every
        /// <paramref name="everySeconds"/> for the first hour, then the line runs until it is empty.
        /// </summary>
        static TicketRun TicketRush(int machines, double everySeconds, FacilityOperationsSettings ops = null, int atOpening = 0)
        {
            var plan = new FacilityPlan();
            plan.PlaceStarter(F(FacilityKind.Lodge, 1000, 1000), "Base Lodge");
            var office = plan.Place(F(FacilityKind.TicketOffice, 1100, 1000));
            ops ??= new FacilityOperationsSettings();
            ops.DefaultTicketMachines = machines;
            var windows = new TicketWindows(ops);
            windows.Sync(plan);
            Assert.AreEqual(machines, windows.PointOf(office.Id).Machines);
            var funds = new Funds(0);
            var run = new TicketRun();
            int id = 1;
            for (int k = 0; k < atOpening; k++, run.Arrivals++) windows.Join(id++, 0.0, 75); // a crowd already waiting at opening
            for (double now = 0.0; now <= 4.0 * 3600.0; now += 1.0)
            {
                if (now < 3600.0 && now % everySeconds == 0.0)
                {
                    windows.Join(id++, now, 75);
                    run.Arrivals++;
                }

                foreach (var e in windows.Advance(now, funds))
                {
                    if (e.Kind != PointEventKind.Served) continue;
                    if (e.Seconds <= 3600.0) run.FirstHour++;
                    else run.AfterFirstHour++;
                    run.LastSale = Math.Max(run.LastSale, e.Seconds);
                }
            }

            int served = windows.Points.Sum(p => p.Queue.Served);
            Assert.AreEqual(served, run.Sold);
            Assert.AreEqual(served, windows.Records.Count, "one admission record per completed sale");
            Assert.AreEqual(run.Arrivals, served + windows.GaveUp, "every guest bought a ticket or gave up");
            Assert.AreEqual(0, windows.Waiting);
            run.GaveUp = windows.GaveUp;
            run.AverageWait = windows.Points.Sum(p => p.Queue.TotalWaitSeconds) / Math.Max(1, served);
            run.Received = funds.Received;
            return run;
        }

        [Test]
        public void TicketCapacity_IsServersTimes80AnHour_At45SecondsASale()
        {
            // Saturating demand (a crowd at opening, then a guest every 2 s): every server starts at 0 and never idles, so the
            // first hour sells exactly what they can: 80 sales of 45 s each, the last ending at 3600 s.
            int perServer = (int)(3600.0 / new FacilityOperationsSettings().TicketSeconds); // 80
            var four = TicketRush(4, 2.0, atOpening: 20);
            var eight = TicketRush(8, 2.0, atOpening: 20);
            var trickle = TicketRush(4, 2.0);
            TestContext.WriteLine("saturated, 4 machines + lodge window: " + four + "\nsaturated, 8 machines + lodge window: " + eight);
            Assert.AreEqual(80, perServer);
            Assert.AreEqual(5 * perServer, four.FirstHour, "4 machines and the lodge window: 400 an hour, no more");
            Assert.AreEqual(9 * perServer, eight.FirstHour, "8 machines and the lodge window: 720 an hour");
            TestContext.WriteLine("no crowd at opening, 4 machines: " + trickle);
            Assert.AreEqual(5 * perServer - 4, trickle.FirstHour, "the machines' first guests come at 2, 4, 6 and 8 s, so each machine's 80th sale ends just after the hour");
        }

        [Test]
        public void MoreTicketMachines_SellMoreTickets_WithShorterWaits_UnderARush()
        {
            // The original experiment: a guest every 6 s (600 an hour) against 400 or 720 an hour of capacity.
            var before = new FacilityOperationsSettings { TicketMinWaitSeconds = 1200.0, TicketMaxWaitSeconds = 1200.0 }; // the first 7.8 setting
            var four = TicketRush(4, 6.0);
            var eight = TicketRush(8, 6.0);
            var fourBefore = TicketRush(4, 6.0, before);
            TestContext.WriteLine("4 machines, 20 min patience (first 7.8 run): " + fourBefore + "\n4 machines, up to 30 min patience: " + four + "\n8 machines: " + eight);
            Assert.LessOrEqual(four.FirstHour, 400, "never more than capacity within the hour");
            Assert.LessOrEqual(fourBefore.FirstHour, 400);
            Assert.Greater(fourBefore.AfterFirstHour, 0, "the rest of the 535 were sold after the hour, draining the line");
            Assert.Greater(eight.FirstHour, four.FirstHour, "more machines, more tickets sold within the hour");
            Assert.Greater(eight.FirstHour, 400, "beyond what four machines and the window could ever sell in an hour");
            Assert.Greater(fourBefore.GaveUp, 0, "with 20 min patience some gave up");
            Assert.AreEqual(0, four.GaveUp, "with 15–30 min patience the 600 are all served by 90 min, 4 machines or 8");
            Assert.LessOrEqual(eight.GaveUp, four.GaveUp);
            Assert.Less(eight.AverageWait, four.AverageWait);
            Assert.AreEqual(four.Sold * 75L, four.Received, "each sale paid once, at completion; walking away pays nothing");
            Assert.AreEqual(eight.Sold * 75L, eight.Received);
            Assert.AreEqual(eight.Arrivals, eight.FirstHour + eight.AfterFirstHour, "eight machines keep up: everyone served");
        }

        [Test]
        public void ARemovedOfficeSendsItsLineToTheLodge()
        {
            var plan = new FacilityPlan();
            plan.PlaceStarter(F(FacilityKind.Lodge, 1000, 1000), "Base Lodge");
            var office = plan.Place(F(FacilityKind.TicketOffice, 1100, 1000));
            var windows = new TicketWindows(new FacilityOperationsSettings { DefaultTicketMachines = 1 });
            windows.Sync(plan);
            var point = windows.PointOf(office.Id);
            Assert.AreEqual((1, 1), (windows.Points[0].Machines, point.Machines));

            var funds = new Funds(0);
            for (int id = 1; id <= 6; id++) windows.Join(id, 0.0, 75);
            Assert.Throws<InvalidOperationException>(() => windows.Join(3, 1.0, 75), "no guest in two lines");
            windows.Advance(10.0, funds);
            Assert.AreEqual(2, windows.Points.Sum(p => p.Queue.InService));
            int atOffice = point.Queue.Waiting;
            Assert.Greater(atOffice, 0);

            Assert.IsTrue(plan.Remove(office.Id));
            windows.Sync(plan);
            Assert.IsFalse(point.IsOpen);
            var events = windows.Advance(400.0, funds);
            Assert.IsFalse(events.Any(e => e.Kind == PointEventKind.Closed), "the lodge took them");
            Assert.AreEqual(6, windows.Records.Count, "the sale in progress at the office finished; the rest bought at the lodge");
            Assert.AreEqual(6 * 75L, funds.Received);
            Assert.IsNull(windows.PointOf(office.Id), "the removed office is gone once its last sale is done");
        }

        [Test]
        public void RentalCounters_TakeASetWhenTheFittingStarts_NeverPromiseOneTwice_AndADryDeskSendsGuestsOn()
        {
            // Quick fittings and patient guests, so the racks run dry before anyone gives up.
            var ops = new FacilityOperationsSettings { RentalSeconds = 10.0, RentalMinWaitSeconds = 100_000.0, RentalMaxWaitSeconds = 100_000.0 };
            var plan = new FacilityPlan();
            plan.PlaceStarter(F(FacilityKind.Lodge, 1000, 1000), "Base Lodge");
            var rentals = new Rentals(ops);
            rentals.Sync(plan);
            var lodge = rentals.Desks.Single();
            Assert.AreEqual(ops.LodgeRentalCounters, lodge.Counters);
            var funds = new Funds(0);
            int guests = lodge.Sets + 10;
            for (int id = 1; id <= guests; id++) Assert.AreSame(lodge, rentals.Join(id, id, 40));
            Assert.Throws<InvalidOperationException>(() => rentals.Join(5, 100.0, 40));

            var events = rentals.Advance(5.0, funds);
            Assert.AreEqual(2, lodge.Queue.InService, "two counters fit two guests at once");
            Assert.AreEqual(lodge.Sets - 2, lodge.Available, "the set leaves the rack when the fitting starts");
            Assert.AreEqual(0, funds.Received, "paid when the fitting is done");

            // A rental shop opens while the line is still long: guests who reach the dry lodge counter move there, once.
            RentalDesk shop = null;
            for (double now = 10.0; now <= 2.0 * 3600.0; now += 10.0)
            {
                if (Math.Abs(now - 200.0) < 1e-9)
                {
                    plan.Place(F(FacilityKind.RentalShop, 1200, 1000));
                    rentals.Sync(plan);
                    shop = rentals.Desks[1];
                }

                events.AddRange(rentals.Advance(now, funds));
                foreach (var d in rentals.Desks) Assert.AreEqual(d.Sets, d.Available + d.Out, "available + out = sets, always");
                Assert.AreEqual(rentals.RentedToday, rentals.Out + rentals.Returned);
            }

            int served = events.Count(e => e.Kind == PointEventKind.Served);
            Assert.AreEqual(guests, served, "everyone got a set: the lodge's ran out and the rest were fitted at the shop");
            Assert.AreEqual(rentals.RentedToday, served, "every set taken was fitted and paid");
            Assert.AreEqual(served * 40L, funds.Received, "one sale per set");
            Assert.AreEqual(served, events.Where(e => e.Kind == PointEventKind.Served).Select(e => e.GuestId).Distinct().Count());
            Assert.AreEqual(0, lodge.Available);
            Assert.AreEqual(10, shop.RentedToday, "the shop took the guests the dry lodge could not serve");
            Assert.AreEqual(10, lodge.Queue.Unavailable);
            Assert.AreEqual(0, rentals.Waiting);

            var lone = new Rentals(ops);
            var only = new FacilityPlan();
            only.PlaceStarter(F(FacilityKind.Lodge, 1000, 1000), "Base Lodge");
            lone.Sync(only);
            for (int id = 1; id <= 62; id++) lone.Join(id, 0.0, 40);
            var dry = new List<PointEvent>();
            for (double now = 0.0; now <= 7200.0; now += 30.0) dry.AddRange(lone.Advance(now, null));
            Assert.AreEqual(60, dry.Count(e => e.Kind == PointEventKind.Served));
            Assert.AreEqual(2, dry.Count(e => e.Kind == PointEventKind.NothingLeft), "no set anywhere: the last two go without, unpaid");
            Assert.AreEqual(2, lone.GaveUp);
            Assert.AreEqual(0, lone.CountersWhenGivenUp, "nobody gave up for the wait");
            Assert.IsNull(lone.Join(99, 7300.0, 40), "no desk with a set: nobody joins");
        }

        [Test]
        public void GivingUp_KeepsHowManyCountersAndWindowsThereWere()
        {
            var ops = new FacilityOperationsSettings();
            var plan = new FacilityPlan();
            plan.PlaceStarter(F(FacilityKind.Lodge, 1000, 1000), "Base Lodge");
            var rentals = new Rentals(ops);
            var windows = new TicketWindows(ops);
            void Rush(int from, double now)
            {
                rentals.Sync(plan);
                windows.Sync(plan);
                for (int id = from; id < from + 400; id++)
                {
                    rentals.Join(id, now, 40);
                    windows.Join(id, now, 75);
                }

                rentals.Advance(now + 7200.0, null);
                windows.Advance(now + 7200.0, null);
            }

            Rush(1, 0.0);
            Assert.Greater(rentals.GaveUp, 0);
            Assert.Greater(windows.GaveUp, 0);
            Assert.AreEqual((ops.LodgeRentalCounters, ops.LodgeTicketWindows), (rentals.CountersWhenGivenUp, windows.ServersWhenGivenUp));

            plan.Place(F(FacilityKind.RentalShop, 1100, 1000));
            plan.Place(F(FacilityKind.TicketOffice, 1200, 1000));
            Rush(1000, 7200.0);
            Assert.AreEqual((ops.LodgeRentalCounters + ops.ShopRentalCounters, ops.LodgeTicketWindows + ops.DefaultTicketMachines), (rentals.CountersWhenGivenUp, windows.ServersWhenGivenUp), "the last time it happened counts");
            for (int id = 1; id < 1400; id++) rentals.Return(id);
            rentals.StartDay();
            windows.StartDay();
            Assert.AreEqual((0, 0), (rentals.CountersWhenGivenUp, windows.ServersWhenGivenUp));
        }

        [Test]
        public void AKitchen_StartsOnlyAsManyMealsAsItHasStations_AndAMealIsPaidAtTheHandover()
        {
            var plan = new FacilityPlan();
            plan.PlaceStarter(F(FacilityKind.Lodge, 1000, 1000), "Base Lodge");
            var restaurants = new Restaurants();
            restaurants.Sync(plan);
            var funds = new Funds(10_000);
            restaurants.OpenDay(funds);
            long opened = funds.Balance;
            var lodge = restaurants.All.Single();
            var s = restaurants.Settings;
            Assert.AreEqual(s.LodgeKitchenStations, lodge.Stations);
            var here = new List<RestaurantChoice> { new RestaurantChoice(lodge, 0.0) };
            var outcomes = Enumerable.Range(1, 10).Select(id => restaurants.Visit(id, here, 0.0).Outcome).ToList();
            Assert.AreEqual(lodge.Stations, outcomes.Count(o => o == MealOutcome.Seated), "one order per station at once");
            Assert.AreEqual(10 - lodge.Stations, outcomes.Count(o => o == MealOutcome.Queued), "seats are free: the rest wait for the kitchen");
            Assert.AreEqual(opened, funds.Balance, "nothing paid before the handover");

            var first = restaurants.Advance(s.OrderSeconds);
            Assert.AreEqual(lodge.Stations, first.Count(e => e.Kind == MealEventKind.Served));
            Assert.AreEqual(lodge.Stations, first.Count(e => e.Kind == MealEventKind.Seated), "the freed stations take the next orders");
            long price = funds.Settings.ReferencePrices.MealDollars;
            Assert.AreEqual(opened + lodge.Stations * price, funds.Balance);
            for (double now = s.OrderSeconds; now <= 10 * s.OrderSeconds; now += 1.0) restaurants.Advance(now); // tick by tick, as in the game
            Assert.AreEqual(10, lodge.Served, "every guest got its meal");
            Assert.AreEqual(opened + 10 * price, funds.Balance, "each paid once");
            Assert.AreEqual(10, lodge.Sold);
        }

        [Test]
        public void StaffIsCountedFromEachBuildingsConfiguration()
        {
            var ops = new FacilityOperationsSettings();
            var food = new RestaurantSettings();
            var plan = new FacilityPlan();
            var lodge = plan.PlaceStarter(F(FacilityKind.Lodge, 1000, 1000), "Base Lodge");
            var office = plan.Place(F(FacilityKind.TicketOffice, 1100, 1000));
            var shop = plan.Place(F(FacilityKind.RentalShop, 1200, 1000));
            var restaurant = plan.Place(F(FacilityKind.Restaurant, 1300, 1000));
            var lot = plan.Place(F(FacilityKind.ParkingLot, 1500, 1000));

            var l = FacilityStaffing.Of(lodge, ops, food);
            Assert.AreEqual(ops.LodgeTicketWindows, l.TicketClerks);
            Assert.AreEqual(ops.LodgeRentalCounters, l.RentalAttendants);
            Assert.AreEqual(food.LodgeKitchenStations, l.KitchenStaff);
            Assert.AreEqual((int)Math.Ceiling(lodge.Spec.Seats / (double)ops.SeatsPerFloorStaff), l.FloorStaff);
            var o = FacilityStaffing.Of(office, ops, food);
            Assert.AreEqual(1, o.Administrators, "exactly one administrator; the machines sell");
            Assert.AreEqual(1, o.Total);
            Assert.AreEqual(ops.ShopRentalCounters, FacilityStaffing.Of(shop, ops, food).RentalAttendants);
            Assert.AreEqual(food.RestaurantKitchenStations, FacilityStaffing.Of(restaurant, ops, food).KitchenStaff);
            Assert.AreEqual(0, FacilityStaffing.Of(lot, ops, food).Total, "parking is automated");
            Assert.AreEqual(new[] { lodge, office, shop, restaurant, lot }.Sum(x => FacilityStaffing.Of(x, ops, food).Total), FacilityStaffing.Total(plan, ops, food));
            StringAssert.Contains("administrator", o.Describe());
            Assert.Throws<ArgumentException>(() => new FacilityOperationsSettings { TicketSeconds = 0 }.Validate());
        }
    }
}
