using System.Collections.Generic;
using System.Globalization;
using ChairliftCo.Core.Economy;

namespace ChairliftCo.Core.Buildings
{
    /// <summary>
    /// Posts completed services to the ledger (Step 8.1): one entry per ticket, rental and meal, under a key made of what it is,
    /// for whom and (meals, which can repeat in a day) when. The service point posts it as it completes; posting the same
    /// <see cref="CompletedService"/> again is refused, and <see cref="Check"/> compares the two lists.
    /// </summary>
    public static class ServiceLedger
    {
        /// <summary>The service's key within its day: "ticket:17", "rental:17", "meal:17:10860.5".</summary>
        public static string KeyOf(ServiceKind kind, int guestId, double seconds)
        {
            string id = guestId.ToString(CultureInfo.InvariantCulture);
            return kind switch
            {
                ServiceKind.DayTicket => "ticket:" + id,
                ServiceKind.PassScan => "pass scan:" + id,
                ServiceKind.Rental => "rental:" + id,
                ServiceKind.RentalReturn => "rental return:" + id,
                ServiceKind.Parking => "parking:" + id,
                _ => "meal:" + id + ":" + seconds.ToString("R", CultureInfo.InvariantCulture),
            };
        }

        /// <summary>The income a service brings, or null for one that is never paid (a pass scan, a return).</summary>
        public static LedgerCategory? CategoryOf(ServiceKind kind) => kind switch
        {
            ServiceKind.DayTicket => LedgerCategory.Tickets,
            ServiceKind.Rental => LedgerCategory.Rentals,
            ServiceKind.Meal => LedgerCategory.Food,
            ServiceKind.Parking => LedgerCategory.Parking,
            _ => (LedgerCategory?)null,
        };

        /// <summary>Receives the service's price once; false when it was already received today. Without funds nothing is posted (true).</summary>
        public static bool Post(Funds funds, ServiceKind kind, int guestId, FacilitySite site, long dollars, double seconds)
        {
            var category = CategoryOf(kind);
            if (funds == null || category == null) return true;
            string name = site != null ? site.Name : "Resort";
            string description = kind == ServiceKind.Meal ? name + ": meal" : (kind == ServiceKind.Rental ? "Rental: " : kind == ServiceKind.Parking ? "Parking: " : "Ticket: ") + name;
            return funds.Receive(category.Value, dollars, LedgerSource.Of(site), description, funds.Ledger.Today(KeyOf(kind, guestId, seconds)), seconds);
        }

        /// <summary>Posts a completed service from its record; false when it is in the ledger already.</summary>
        public static bool Post(Funds funds, CompletedService service) => Post(funds, service.Kind, service.GuestId, service.Site, service.Dollars, service.Seconds);

        /// <summary>
        /// Compares the completed services of a day (today, or <paramref name="day"/>) with the ledger: every paid one has its entry with the same amount and category, and
        /// the ledger has no ticket, rental, meal or parking fee beyond them. Null when they agree, else the first difference.
        /// </summary>
        public static string Check(Ledger ledger, IReadOnlyList<CompletedService> services, int? day = null)
        {
            int on = day ?? ledger.Day;
            int paid = 0;
            foreach (var s in services)
            {
                var category = CategoryOf(s.Kind);
                if (category == null || s.Dollars == 0) continue;
                paid++;
                var entry = ledger.Find(Ledger.OnDay(on, KeyOf(s.Kind, s.GuestId, s.Seconds)));
                if (entry == null) return s.Kind + " of guest " + s.GuestId + " is not in the ledger";
                if (entry.Category != category || entry.Cents != Money.Cents(s.Dollars)) return s.Kind + " of guest " + s.GuestId + " is posted as " + entry;
            }

            int posted = 0;
            foreach (var e in ledger.Entries)
                if (e.Day == on && e.Reverses == 0 && (e.Category == LedgerCategory.Tickets || e.Category == LedgerCategory.Rentals || e.Category == LedgerCategory.Food || e.Category == LedgerCategory.Parking)) posted++;
            return posted == paid ? null : posted + " sales in the ledger, " + paid + " services completed";
        }
    }
}
