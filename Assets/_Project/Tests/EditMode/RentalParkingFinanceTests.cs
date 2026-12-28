using System;
using System.Linq;
using ChairliftCo.Core.Buildings;
using ChairliftCo.Core.Economy;
using ChairliftCo.Core.Guests;
using ChairliftCo.Core.Spatial;
using NUnit.Framework;

namespace ChairliftCo.Tests.EditMode
{
    /// <summary>
    /// Step 8.6: rental gear and parking as sources of income: each paid once, returns free, upkeep per set, and what their
    /// prices do to the number and the kind of visitors.
    /// </summary>
    public sealed class RentalParkingFinanceTests
    {
        static readonly EconomySettings Economy = new EconomySettings();
        static readonly ResortOffer Starter = new ResortOffer(1, 1_200, 3, 2);

        static FacilityPlan Plan(params FacilityKind[] kinds)
        {
            var plan = new FacilityPlan();
            for (int i = 0; i < kinds.Length; i++) plan.Place(new FacilityFootprint(FacilityCatalog.Get(kinds[i]), new MapPoint(1000 + 300 * i, 1000), 0.0));
            return plan;
        }

        static DemandForecast At(long rental = 40, long parking = 0, long ticket = 75) =>
            DemandModel.Forecast(Starter, new PriceList { TicketDollars = ticket, RentalDollars = rental, ParkingDollars = parking }, 75, Economy);

        [Test]
        public void ARental_IsPaidOnce_ItsReturnIsFree_AndCostsTheDeskItsUpkeep()
        {
            var rentals = new Rentals();
            rentals.Sync(Plan(FacilityKind.Lodge, FacilityKind.RentalShop));
            var funds = new Funds(1_000);
            for (int id = 1; id <= 6; id++) Assert.IsNotNull(rentals.Join(id, 0.0, 35));
            rentals.Advance(3_600.0, funds);
            var ledger = funds.Ledger;
            Assert.AreEqual(6 * 35_00, ledger.ProfitCents);
            long cash = ledger.CashCents;
            for (int id = 1; id <= 6; id++) Assert.IsNotNull(rentals.Return(id, funds, 7_000.0));
            Assert.IsNull(rentals.Return(3, funds, 7_100.0), "nothing left to bring back");
            Assert.AreEqual(6, ledger.Entries.Count(e => e.Category == LedgerCategory.Rentals), "a return is no second rental");
            Assert.AreEqual(cash - 6 * 5_00, ledger.CashCents, "but each set is tuned");
            Assert.AreEqual(0, ledger.DuplicatesRefused);
            foreach (var d in rentals.Desks)
            {
                Assert.AreEqual(d.RentedToday * 35, d.Revenue);
                Assert.AreEqual(d.Returned * 5, d.UpkeepCost);
                var own = ledger.Entries.Where(e => e.Source.Equals(LedgerSource.Of(d.Site))).Sum(e => e.ProfitCents);
                Assert.AreEqual(Money.Cents(d.Revenue - d.UpkeepCost), own, "each desk has its own result in the ledger");
            }

            Assert.AreEqual(rentals.Revenue, rentals.Desks.Sum(d => d.Revenue));
            rentals.StartDay();
            Assert.AreEqual((0L, 0L), (rentals.Desks[0].Revenue, rentals.Desks[0].UpkeepCost));
            Assert.IsNull(ledger.Check());
        }

        [Test]
        public void AParkingFee_IsPaidOncePerCar_WhereItParks_AndFreeParkingPostsNothing()
        {
            var parking = new Parking();
            parking.Sync(Plan(FacilityKind.ParkingLot, FacilityKind.ParkingLot));
            var funds = new Funds(0);
            for (int id = 1; id <= 250; id++) Assert.IsNotNull(parking.Park(id, 8, funds, id));
            Assert.AreEqual((200 * 8L, 50 * 8L), (parking.Lots[0].Revenue, parking.Lots[1].Revenue), "at the lot that took the car");
            Assert.AreEqual(250 * 8_00, funds.Ledger.CashCents);
            Assert.AreEqual(250, funds.Entries.Count(e => e.Category == LedgerCategory.Parking));
            Assert.Throws<InvalidOperationException>(() => parking.Park(7, 8, funds, 500.0));
            for (int id = 1; id <= 250; id++) parking.Leave(id);
            Assert.AreEqual(250 * 8_00, funds.Ledger.CashCents, "driving off is free");

            parking.StartDay();
            Assert.AreEqual(0L, parking.Revenue);
            funds.Ledger.StartDay(2);
            parking.Park(1, 0, funds, 0.0);
            Assert.AreEqual(250, funds.Entries.Count, "free parking leaves no entry");
            parking.Park(2, 8, funds, 0.0);
            Assert.AreEqual(251 * 8_00, funds.Ledger.CashCents, "a car that comes back another day pays again");

            // A full resort: no space, no fee.
            for (int id = 3; id <= 400; id++) parking.Park(id, 8, funds, 0.0);
            long before = funds.Ledger.CashCents;
            Assert.IsNull(parking.Park(401, 8, funds, 0.0));
            Assert.AreEqual(before, funds.Ledger.CashCents);
            Assert.IsNull(funds.Ledger.Check());
        }

        [Test]
        public void TheRentalPrice_KeepsAwayThoseWhoNeedGear_OnlyThem()
        {
            Assert.AreEqual(1.0, At().ExtrasFactor, "neutral at the reference prices");
            Assert.AreEqual(Math.Pow(135.0 / 115.0, -1.3), At(rental: 60).RenterFactor, 1e-12);
            Assert.AreEqual(0.45 + 0.55 * At(rental: 60).RenterFactor, At(rental: 60).ExtrasFactor, 1e-12);
            Assert.Greater(At(rental: 20).Expected, At().Expected);
            Assert.AreEqual(At().Expected - At(rental: 60).Expected, At(rental: 60).PricedOut, 1e-9);

            int Renters(long rental, out int all)
            {
                var f = At(rental);
                all = (int)Math.Round(100 * f.Expected);
                var roster = new GuestRoster(5);
                return roster.Generate(new VisitorDay(all, 0, 75, rental, 75, 30, f.RenterFactor)).Count(g => g.NeedsRental);
            }

            int usual = Renters(40, out int usualAll), dear = Renters(80, out int dearAll);
            TestContext.WriteLine($"of 100 days' visitors: ${40}: {usual} of {usualAll} rent; $80: {dear} of {dearAll}");
            Assert.AreEqual(Economy.Demand.RenterShare, usual / (double)usualAll, 0.02, "the share in the settings is that of the guest profiles");
            Assert.AreEqual(At(rental: 80).RenterFactor, dear / (double)usual, 0.03, "fewer renters come");
            Assert.AreEqual(1.0, (dearAll - dear) / (double)(usualAll - usual), 0.03, "and as many with their own gear");
        }

        [Test]
        public void AParkingFee_IsHardlyNoticedWhenSmall_AndKeepsPeopleAwayWhenLarge()
        {
            double last = 1.0;
            for (long fee = 0; fee <= 50; fee++)
            {
                double f = At(parking: fee).ExtrasFactor;
                Assert.LessOrEqual(f, last);
                last = f;
            }

            Assert.Greater(At(parking: 5).ExtrasFactor, 0.965);
            Assert.Less(At(parking: 30).ExtrasFactor, 0.75);

            // Worth of a fee on a day: the fees of those who come less the tickets, food and gear of those who do not.
            double Gain(long fee) => At(parking: fee).Expected * (75 + 25 + fee) - At().Expected * (75 + 25);
            TestContext.WriteLine("gain by fee: " + string.Join(", ", new long[] { 2, 5, 8, 10, 15, 20, 30 }.Select(f => $"${f} {Gain(f):0}")));
            Assert.Greater(Gain(5), 0);
            Assert.Greater(Gain(5), Gain(20));
            Assert.Less(Gain(30), 0, "a dear lot loses more than it earns");

            // Passholders drive too; the ticket price is nothing to them.
            double Visits(long fee, long ticket) => new SeasonPasses(new SeasonPassSettings { SalesPerDay = 0 }, 1)
                .Forecast(1, Starter, new PriceList { TicketDollars = ticket, ParkingDollars = fee }, 75, Economy).Visits;
            Assert.Less(Visits(30, 75), Visits(0, 75));
            Assert.AreEqual(Visits(0, 75), Visits(0, 150));
        }
    }
}
