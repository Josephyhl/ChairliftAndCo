using System;
using System.Linq;
using ChairliftCo.Core.Buildings;
using ChairliftCo.Core.Economy;
using ChairliftCo.Core.Spatial;
using NUnit.Framework;

namespace ChairliftCo.Tests.EditMode
{
    /// <summary>
    /// Step 7.5 in Core: the lodge and every ticket office have a ticket window; each admitted guest gets exactly one admission
    /// record, a day guest paying for its ticket once and a passholder scanned for free, at the least busy window.
    /// </summary>
    public class TicketWindowTests
    {
        static FacilityFootprint F(FacilityKind kind, double east, double north) =>
            new FacilityFootprint(FacilityCatalog.Get(kind), new MapPoint(east, north), 180.0);

        [Test]
        public void TheLodgeAndTicketOfficesHaveWindows_OthersDoNot()
        {
            var plan = new FacilityPlan();
            plan.PlaceStarter(F(FacilityKind.Lodge, 1000, 1000), "Base Lodge");
            plan.Place(F(FacilityKind.Restaurant, 1100, 1000));
            plan.Place(F(FacilityKind.RentalShop, 1200, 1000));
            var office = plan.Place(F(FacilityKind.TicketOffice, 1300, 1000));
            var windows = new TicketWindows();
            windows.Sync(plan);
            CollectionAssert.AreEqual(new[] { "Base Lodge", office.Name }, windows.Windows.Select(w => w.Name).ToArray());
            Assert.IsTrue(TicketWindows.SellsTickets(FacilityCatalog.Get(FacilityKind.Lodge)));
            Assert.IsFalse(TicketWindows.SellsTickets(FacilityCatalog.Get(FacilityKind.ParkingLot)));
        }

        [Test]
        public void EachGuestGetsOneRecord_DayGuestsPayOnce_PassesAreScannedFree_AtTheLeastBusyWindow()
        {
            var plan = new FacilityPlan();
            var lodge = plan.PlaceStarter(F(FacilityKind.Lodge, 1000, 1000), "Base Lodge");
            var windows = new TicketWindows();
            windows.Sync(plan);
            var funds = new Funds(1000);

            var first = windows.Admit(1, AdmissionKind.DayTicket, 75, 10.0, funds);
            Assert.AreEqual(1, first.Number);
            Assert.AreSame(lodge, first.Window);
            Assert.IsTrue(first.Paid);
            Assert.AreEqual(1075, funds.Balance, "the ticket is paid at the window");
            Assert.AreEqual("#1 guest 1 day ticket $75 at Base Lodge", first.Describe());

            var pass = windows.Admit(2, AdmissionKind.SeasonPass, 75, 11.0, funds);
            Assert.IsFalse(pass.Paid);
            Assert.AreEqual(0, pass.Dollars);
            Assert.AreEqual(1075, funds.Balance, "a pass is scanned without a sale");
            Assert.Throws<InvalidOperationException>(() => windows.Admit(1, AdmissionKind.DayTicket, 75, 12.0, funds), "one record per visit");
            Assert.AreEqual(1075, funds.Balance);

            // A ticket office opens: it takes admissions until it is as busy as the lodge.
            var office = plan.Place(F(FacilityKind.TicketOffice, 1100, 1000));
            windows.Sync(plan);
            Assert.AreSame(office, windows.Admit(3, AdmissionKind.DayTicket, 75, 13.0, funds).Window);
            Assert.AreSame(office, windows.Admit(4, AdmissionKind.DayTicket, 75, 14.0, funds).Window);
            Assert.AreSame(lodge, windows.Admit(5, AdmissionKind.DayTicket, 75, 15.0, funds).Window, "the lodge first on a tie");

            Assert.AreEqual(4, windows.PaidVisits);
            Assert.AreEqual(1, windows.PassesScanned);
            Assert.AreEqual(300, windows.TicketRevenue);
            Assert.AreEqual(windows.Records.Count, windows.Records.Select(r => r.GuestId).Distinct().Count());
            Assert.AreSame(pass, windows.Of(2));
            StringAssert.StartsWith("4 tickets sold $300 · 1 pass scanned · Base Lodge 3 · " + office.Name + " 2", windows.Describe());

            // Records survive a demolished window; with no window left nobody is admitted.
            Assert.IsTrue(plan.Remove(office.Id));
            windows.Sync(plan);
            Assert.AreEqual(5, windows.Records.Count);
            Assert.IsNull(new TicketWindows().Admit(9, AdmissionKind.DayTicket, 75, 0.0, funds), "no window, no admission");
        }
    }
}
