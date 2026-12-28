using System.Collections.Generic;
using System.Linq;
using ChairliftCo.Core.Buildings;
using ChairliftCo.Core.Guests;
using ChairliftCo.Core.Spatial;
using NUnit.Framework;

namespace ChairliftCo.Tests.EditMode
{
    /// <summary>
    /// The M7 acceptance gate (Step 7.8: "observe an arrival, a lift ride, lunch and departure in one visit"): over a timed demo
    /// day a guest arrives, parks, buys its ticket in line, rents gear at a counter, rides, skis, eats at a restaurant, brings
    /// the gear back and drives home; every guest leaves, every space, set and line is free at the end, every completed service
    /// is recorded once for M8 with what was paid; a long ticket line makes guests give up unserved and unhappy.
    /// </summary>
    public class M7GateTests
    {
        static readonly GuestVisitStage[] FullVisit =
        {
            GuestVisitStage.Arrived, GuestVisitStage.Parked, GuestVisitStage.Ticket, GuestVisitStage.Rental, GuestVisitStage.Boarded,
            GuestVisitStage.Run, GuestVisitStage.Meal, GuestVisitStage.Returned, GuestVisitStage.Departed,
        };

        DemoResortFixture _demo;

        [TearDown]
        public void TearDown()
        {
            _demo?.Dispose();
            _demo = null;
        }

        static bool Follows(GuestVisit visit, IReadOnlyList<GuestVisitStage> stages)
        {
            int k = 0;
            foreach (var step in visit.Steps)
                if (k < stages.Count && step.Stage == stages[k])
                    k++;
            return k == stages.Count;
        }

        void RunTheDay()
        {
            var traffic = _demo.Traffic;
            double end = traffic.Day.CloseSeconds + 3600.0;
            for (long t = 0; t < (long)(end / 0.1); t += 3000) traffic.AdvanceTicks(3000);
        }

        [Test]
        public void AGuestsWholeVisit_ArrivalParkingTicketRentalLiftRunMealReturnDeparture_AndEverythingIsFreeAtTheEnd()
        {
            _demo = new DemoResortFixture(guests: 100, timed: true, restaurants: true);
            var traffic = _demo.Traffic;
            RunTheDay();
            var roster = _demo.Guests.Roster;
            var day = traffic.Day;

            var full = roster.Guests.Where(g => traffic.VisitOf(g.Id) != null && Follows(traffic.VisitOf(g.Id), FullVisit)).ToList();
            Assert.Greater(full.Count, 0, "at least one guest went through the whole visit");
            foreach (string line in new[] { traffic.ParkingLine(), traffic.TicketsLine(), traffic.RentalsLine(), traffic.MealsLine(), traffic.NeedsLine(), _demo.Facilities.StaffLine() })
                TestContext.WriteLine(line);
            var visits = roster.Guests.Select(g => traffic.VisitOf(g.Id)).Where(v => v != null).ToList();
            TestContext.WriteLine(full.Count + " guests had the whole visit · " + visits.Count(v => v.Count(GuestVisitStage.Meal) > 0) + " ate · "
                + visits.Count(v => v.Count(GuestVisitStage.Rental) > 0) + " rented · meals by hour: "
                + string.Join(" ", visits.SelectMany(v => v.Steps).Where(s => s.Stage == GuestVisitStage.Meal).GroupBy(s => day.TimeOfDay(s.Seconds).Substring(0, 2)).OrderBy(g => g.Key).Select(g => g.Key + "h:" + g.Count())));
            var guest = full[0];
            TestContext.WriteLine("Guest " + guest.Id + " (" + guest.Skill + ", " + guest.Admission + ", rents gear): " + traffic.VisitOf(guest.Id).Describe());
            // The trace: every stage, with only the first and last ride and run of the day.
            var steps = traffic.VisitOf(guest.Id).Steps;
            for (int i = 0; i < steps.Count; i++)
            {
                var step = steps[i];
                bool ride = step.Stage == GuestVisitStage.Boarded || step.Stage == GuestVisitStage.Run;
                bool edge = steps.Take(i).All(x => x.Stage != step.Stage) || steps.Skip(i + 1).All(x => x.Stage != step.Stage);
                if (!ride || edge) TestContext.WriteLine("  " + day.TimeOfDay(step.Seconds) + "  " + step);
            }

            var visit = traffic.VisitOf(guest.Id);
            for (int i = 1; i < visit.Steps.Count; i++) Assert.LessOrEqual(visit.Steps[i - 1].Seconds, visit.Steps[i].Seconds, "a visit runs forward in time");
            var ticket = visit.Steps.First(s => s.Stage == GuestVisitStage.Ticket);
            var rental = visit.Steps.First(s => s.Stage == GuestVisitStage.Rental);
            var boarded = visit.Steps.First(s => s.Stage == GuestVisitStage.Boarded);
            Assert.GreaterOrEqual(ticket.Seconds - visit.Steps[0].Seconds, traffic.TicketWindows.Operations.TicketSeconds - 1e-6, "a sale takes 45 s");
            Assert.GreaterOrEqual(rental.Seconds - ticket.Seconds, traffic.Rentals.Operations.RentalSeconds - 1e-6, "then the fitting");
            Assert.Greater(boarded.Seconds, rental.Seconds, "and only then the lift");
            Assert.AreEqual(GuestState.Departed, guest.State);

            // Nobody stranded: every guest who came is gone, and nothing is left in use or in a line.
            Assert.IsTrue(roster.Guests.Where(g => g.Needs.Arrived).All(g => g.State == GuestState.Departed), "every guest who came left");
            Assert.IsTrue(roster.Guests.Where(g => traffic.VisitOf(g.Id) != null).All(g => traffic.VisitOf(g.Id).Steps.Last().Stage == GuestVisitStage.Departed));
            Assert.AreEqual(0, traffic.Parking.Used, "every car drove off");
            Assert.AreEqual(0, traffic.Rentals.Out, "every set came back");
            Assert.AreEqual(0, traffic.TicketWindows.Waiting);
            Assert.AreEqual(0, traffic.Rentals.Waiting);
            Assert.AreEqual(0, traffic.Restaurants.Waiting);

            // Every completed service once, with what it paid (for M8).
            var done = traffic.CompletedServices;
            Assert.AreEqual(traffic.TicketWindows.TicketRevenue, done.Where(c => c.Kind == ServiceKind.DayTicket).Sum(c => c.Dollars));
            Assert.AreEqual(traffic.TicketWindows.PaidVisits, done.Count(c => c.Kind == ServiceKind.DayTicket));
            Assert.AreEqual(traffic.TicketWindows.PassesScanned, done.Count(c => c.Kind == ServiceKind.PassScan));
            Assert.AreEqual(traffic.Rentals.Revenue, done.Where(c => c.Kind == ServiceKind.Rental).Sum(c => c.Dollars));
            Assert.AreEqual(traffic.Rentals.RentedToday, done.Count(c => c.Kind == ServiceKind.Rental));
            Assert.AreEqual(traffic.Rentals.Returned, done.Count(c => c.Kind == ServiceKind.RentalReturn));
            Assert.AreEqual(traffic.Restaurants.All.Sum(r => r.Served), done.Count(c => c.Kind == ServiceKind.Meal));
            Assert.AreEqual(traffic.Restaurants.All.Sum(r => r.Sold), traffic.Restaurants.All.Sum(r => r.Served), "every meal sold was handed over");
            foreach (var kind in new[] { ServiceKind.DayTicket, ServiceKind.PassScan, ServiceKind.Rental, ServiceKind.RentalReturn, ServiceKind.Meal })
                if (kind != ServiceKind.Meal)
                    Assert.AreEqual(done.Count(c => c.Kind == kind), done.Where(c => c.Kind == kind).Select(c => c.GuestId).Distinct().Count(), kind + " at most once per guest");
            Assert.Greater(FacilityStaffing.Total(_demo.Facilities.Plan, traffic.TicketWindows.Operations, traffic.Restaurants.Settings), 0, "automatic staff counted for M8");
        }

        [Test]
        public void AGuestWhoGivesUpOnARestaurantLine_TriesAnotherOrSkisOn_NeverGoesHomeForIt()
        {
            _demo = new DemoResortFixture(guests: 100, timed: true, restaurants: true);
            var traffic = _demo.Traffic;
            // A second restaurant on the base pad (as in RestaurantDayTests). Private parties hold every seat in both until
            // noon, when the second one's party leaves: lunch lines form and the guests' own patience runs out.
            var second = _demo.Facilities.Plan.Place(new FacilityFootprint(FacilityCatalog.Get(FacilityKind.Restaurant), new MapPoint(1150, 395), 90.0));
            var restaurants = traffic.Restaurants;
            var lodge = restaurants.All.First(r => r.Site.Kind == FacilityKind.Lodge);
            var other = restaurants.Of(second.Id);
            Assert.Greater(traffic.RestaurantsFrom(traffic.Graph.Base).Count, 1, "both are reachable from the base");
            for (int k = 0; k < lodge.Seats; k++) lodge.Room.Take(100_000 + k);
            for (int k = 0; k < other.Seats; k++) other.Room.Take(200_000 + k);
            double noon = 3 * 3600.0;
            double end = traffic.Day.CloseSeconds + 3600.0;
            bool released = false;
            for (long t = 0; t < (long)(end / 0.1); t += 600)
            {
                traffic.AdvanceTicks(600);
                if (!released && traffic.ServiceSeconds >= noon)
                {
                    released = true;
                    for (int k = 0; k < other.Seats; k++) other.Room.Release(200_000 + k);
                }
            }

            var roster = _demo.Guests.Roster;
            var day = traffic.Day;
            var gaveUp = new List<(Guest guest, int at)>();
            foreach (var g in roster.Guests)
            {
                var v = traffic.VisitOf(g.Id);
                if (v == null) continue;
                for (int i = 0; i < v.Steps.Count; i++)
                    if (v.Steps[i].Stage == GuestVisitStage.GaveUp && v.Steps[i].Detail.Contains("for a seat at"))
                        gaveUp.Add((g, i));
            }

            var movedOn = gaveUp.Where(x => traffic.VisitOf(x.guest.Id).Steps.Skip(x.at + 1).FirstOrDefault().Stage == GuestVisitStage.Meal).ToList();
            TestContext.WriteLine(gaveUp.Count + " gave up on a restaurant line · " + movedOn.Count + " ate at the other one next · " + traffic.MealsLine());
            foreach (var x in gaveUp.Take(3)) TestContext.WriteLine("guest " + x.guest.Id + ": " + traffic.VisitOf(x.guest.Id).Describe());
            Assert.Greater(gaveUp.Count, 0, "lunch lines with every seat taken: some run out of patience");
            Assert.Greater(movedOn.Count, 0, "some go to the other restaurant and eat there");
            foreach (var x in movedOn)
            {
                var steps = traffic.VisitOf(x.guest.Id).Steps;
                string left = steps[x.at].Detail.Substring(steps[x.at].Detail.IndexOf("for a seat at ") + "for a seat at ".Length);
                Assert.AreNotEqual(left, steps[x.at + 1].Detail, "it ate at a different restaurant");
            }

            foreach (var x in gaveUp)
            {
                var steps = traffic.VisitOf(x.guest.Id).Steps;
                if (steps[x.at].Seconds >= day.CloseSeconds) continue;
                var next = steps.Skip(x.at + 1).First(st => st.Stage != GuestVisitStage.GaveUp);
                Assert.IsFalse(next.Stage == GuestVisitStage.Departed && next.Seconds - steps[x.at].Seconds < 1.0,
                    "giving up on a lunch line is not a reason to go home: guest " + x.guest.Id + " " + traffic.VisitOf(x.guest.Id).Describe());
            }

            Assert.IsFalse(traffic.Departures.Any(d => d.Reason != null && d.Reason.Contains("for a seat")), "no departure is for a restaurant line");
            Assert.LessOrEqual(restaurants.All.Max(r => r.LongestWaitSeconds), restaurants.Settings.MaxWaitSeconds + 1.0, "nobody waits more than 20 min for a seat");
            Assert.IsTrue(roster.Guests.Where(g => g.Needs.Arrived).All(g => g.State == GuestState.Departed));
        }

        [Test]
        public void ATicketOffice_HasOneAdministratorAndItsSizesMachines_AndShareTheRush()
        {
            _demo = new DemoResortFixture(guests: 100, timed: true, restaurants: true);
            var tool = _demo.Facilities;
            var lodge = tool.Plan.Sites.First();
            var at = new ChairliftCo.Core.Spatial.MapPoint(lodge.Footprint.Center.East + 60.0, lodge.Footprint.Center.North - 60.0);
            var office = tool.Plan.Place(new FacilityFootprint(FacilityCatalog.Get(FacilityKind.TicketOffice), at, 0.0));
            var windows = _demo.Traffic.TicketWindows;
            var point = windows.PointOf(office.Id);
            Assert.AreEqual(windows.Operations.DefaultTicketMachines, point.Machines, "four machines to start");
            Assert.IsTrue(tool.TryUpgrade(office), tool.LastMessage);
            Assert.AreSame(point, windows.PointOf(office.Id));
            Assert.AreEqual(8, _demo.Traffic.TicketWindows.PointOf(office.Id).Machines, "a larger office has more machines (Step 8.7)");
            StringAssert.Contains("1 administrator", tool.StaffLine());
            Assert.AreEqual(1, FacilityStaffing.Of(office, windows.Operations, _demo.Traffic.Restaurants.Settings).Total, "machines need no staff of their own");

            RunTheDay();
            TestContext.WriteLine(_demo.Traffic.TicketsLine() + "\n" + point.Describe(_demo.Traffic.ServiceSeconds));
            Assert.Greater(point.Queue.Served, 0, "guests use the office's machines too");
            Assert.AreEqual(windows.PaidVisits, windows.Points.Sum(p => p.Queue.Served), "every sale through a line, once");
        }

        [Test]
        public void AWindowThatSellsNothing_MakesGuestsGiveUp_UnservedAndUnpaid_WithABadReview()
        {
            _demo = new DemoResortFixture(guests: 100, timed: true, restaurants: true);
            var traffic = _demo.Traffic;
            var windows = traffic.TicketWindows;
            // The lodge's till is down all day: its line never moves, so day guests wait the longest they will and go home.
            windows.Points.Single().Queue.Servers = 0;
            RunTheDay();
            var roster = _demo.Guests.Roster;

            var gaveUp = traffic.Departures.Where(d => d.Reason != null && d.Reason.StartsWith("gave up waiting") && d.Reason.Contains("for a ticket")).ToList();
            TestContext.WriteLine(gaveUp.Count + " gave up · " + traffic.TicketsLine());
            Assert.Greater(gaveUp.Count, 0);
            Assert.AreEqual(gaveUp.Count, traffic.GaveUpWaiting);
            Assert.AreEqual(0, windows.PaidVisits, "no ticket sold");
            Assert.AreEqual(0, windows.TicketRevenue);
            Assert.Greater(windows.PassesScanned, 0, "passholders scan at the gate and ski");
            foreach (var d in gaveUp)
            {
                var g = roster.Find(d.GuestId);
                Assert.IsNull(windows.Of(g.Id), "no ticket, no record");
                var request = g.Needs.Requests.Single(r => r.Kind == GuestRequestKind.Ticket);
                Assert.AreEqual(GuestRequestStatus.Unserved, request.Status, "unserved: nothing charged");
                Assert.IsTrue(g.Satisfaction.Events.Any(e => e.Driver == SatisfactionDriver.Service && e.Points < 0), "a bad review");
                Assert.IsTrue(g.Satisfaction.Events.Any(e => e.Driver == SatisfactionDriver.Waits && e.Points < 0), "and the wait itself counted");
                double patience = traffic.WaitFor(g, windows.Operations.TicketMinWaitSeconds, windows.Operations.TicketMaxWaitSeconds);
                Assert.AreEqual(patience, d.Seconds - g.Needs.ArrivedSeconds, 1.0, "it gave up after its own patience for a ticket");
                Assert.That(patience, Is.InRange(15 * 60.0, 30 * 60.0), "ticket patience 15–30 min");
                Assert.IsNull(traffic.Rentals.RentedFrom(g.Id));
                Assert.AreEqual(GuestVisitStage.GaveUp, traffic.VisitOf(g.Id).Steps[traffic.VisitOf(g.Id).Steps.Count - 2].Stage);
            }

            Assert.AreEqual(0, windows.Waiting, "the line empties by the end of the day: nobody waits forever");
            Assert.IsTrue(roster.Guests.Where(g => g.Needs.Arrived).All(g => g.State == GuestState.Departed));
        }
    }
}
