using System;
using System.Collections.Generic;
using System.Globalization;
using ChairliftCo.Core.Economy;

namespace ChairliftCo.Core.Buildings
{
    /// <summary>How a guest was admitted (Step 7.5).</summary>
    public enum AdmissionKind
    {
        /// <summary>Bought a day ticket at a window.</summary>
        DayTicket,

        /// <summary>Season pass scanned at a window: admitted without a sale.</summary>
        SeasonPass,
    }

    /// <summary>One guest's admission for the day (Step 7.5): who, how, what it paid, when and at which window.</summary>
    public sealed class AdmissionRecord
    {
        internal AdmissionRecord(int number, int guestId, AdmissionKind kind, long dollars, double seconds, FacilitySite window)
        {
            Number = number;
            GuestId = guestId;
            Kind = kind;
            Dollars = dollars;
            Seconds = seconds;
            Window = window;
        }

        /// <summary>From 1, in the order guests were admitted.</summary>
        public int Number { get; }

        public int GuestId { get; }
        public AdmissionKind Kind { get; }

        /// <summary>What it paid: the ticket price, 0 for a pass.</summary>
        public long Dollars { get; }

        /// <summary>When (simulation seconds after opening).</summary>
        public double Seconds { get; }

        /// <summary>The ticket window's building.</summary>
        public FacilitySite Window { get; }

        /// <summary>A paid visit: a day ticket sold (it stays paid if the guest leaves early; nothing is refunded).</summary>
        public bool Paid => Kind == AdmissionKind.DayTicket;

        /// <summary>"#12 guest 31 day ticket $75 at Base Lodge" or "#13 guest 7 season pass at Ticket office 2".</summary>
        public string Describe() => string.Format(CultureInfo.InvariantCulture, "#{0} guest {1} {2} at {3}", Number, GuestId,
            Kind == AdmissionKind.DayTicket ? "day ticket $" + Dollars.ToString(CultureInfo.InvariantCulture) : "season pass", Window.Name);

        public override string ToString() => Describe();
    }

    /// <summary>
    /// The resort's ticket windows (Step 7.5, D78): one in the base lodge and one in each ticket office, kept in step with the
    /// plan. Every admitted guest gets exactly one admission record for its visit, at the window that has admitted the fewest
    /// so far (the lodge first on a tie): a day guest buys its ticket there (paid once, never refunded), a passholder has its
    /// pass scanned without a sale. Service is immediate; lines and staff at the windows come with Step 7.8.
    /// </summary>
    public sealed class TicketWindows
    {
        readonly List<FacilitySite> _windows = new List<FacilitySite>();
        readonly List<AdmissionRecord> _records = new List<AdmissionRecord>();
        readonly Dictionary<int, AdmissionRecord> _byGuest = new Dictionary<int, AdmissionRecord>();
        readonly Dictionary<int, int> _admittedAt = new Dictionary<int, int>();
        FacilityPlan _plan;
        int _planVersion = -1;

        /// <summary>Buildings with a ticket window, in plan order.</summary>
        public IReadOnlyList<FacilitySite> Windows => _windows;

        /// <summary>Every admission today, in order.</summary>
        public IReadOnlyList<AdmissionRecord> Records => _records;

        /// <summary>Day tickets sold today (paid visits).</summary>
        public int PaidVisits { get; private set; }

        /// <summary>Season passes scanned today.</summary>
        public int PassesScanned { get; private set; }

        /// <summary>Ticket sales today, whole dollars.</summary>
        public long TicketRevenue { get; private set; }

        /// <summary>Whether <paramref name="spec"/> has a ticket window (the lodge and ticket offices).</summary>
        public static bool SellsTickets(FacilitySpec spec) => spec.Kind == FacilityKind.Lodge || spec.Kind == FacilityKind.TicketOffice;

        /// <summary>The guest's admission today, or null.</summary>
        public AdmissionRecord Of(int guestId) => _byGuest.TryGetValue(guestId, out var r) ? r : null;

        /// <summary>Admissions at the window of building <paramref name="siteId"/> today.</summary>
        public int AdmittedAt(int siteId) => _admittedAt.TryGetValue(siteId, out int n) ? n : 0;

        /// <summary>Keeps one window per lodge and ticket office in the plan; records stay (a demolished window's sales were made).</summary>
        public void Sync(FacilityPlan plan)
        {
            if (ReferenceEquals(plan, _plan) && plan != null && plan.Version == _planVersion) return;
            _plan = plan;
            _planVersion = plan != null ? plan.Version : -1;
            _windows.Clear();
            if (plan == null) return;
            foreach (var site in plan.Sites)
                if (SellsTickets(site.Spec))
                    _windows.Add(site);
        }

        /// <summary>
        /// Admits a guest (Step 7.5): one record per visit at the least busy window; a day ticket sells for
        /// <paramref name="ticketDollars"/> (received into <paramref name="funds"/>), a pass is scanned for free. Returns the
        /// record, or null when there is no ticket window. A second admission of the same guest is refused.
        /// </summary>
        public AdmissionRecord Admit(int guestId, AdmissionKind kind, long ticketDollars, double seconds, Funds funds)
        {
            if (guestId <= 0) throw new ArgumentOutOfRangeException(nameof(guestId), guestId, "Guest ids start at 1.");
            if (ticketDollars < 0) throw new ArgumentOutOfRangeException(nameof(ticketDollars), ticketDollars, "A price cannot be negative.");
            if (_byGuest.ContainsKey(guestId)) throw new InvalidOperationException("Guest " + guestId + " was already admitted today (" + _byGuest[guestId].Describe() + ").");
            if (_windows.Count == 0) return null;
            FacilitySite window = null;
            foreach (var w in _windows)
                if (window == null || AdmittedAt(w.Id) < AdmittedAt(window.Id))
                    window = w;
            long dollars = kind == AdmissionKind.DayTicket ? ticketDollars : 0;
            var record = new AdmissionRecord(_records.Count + 1, guestId, kind, dollars, seconds, window);
            _records.Add(record);
            _byGuest[guestId] = record;
            _admittedAt[window.Id] = AdmittedAt(window.Id) + 1;
            if (record.Paid)
            {
                PaidVisits++;
                TicketRevenue += dollars;
                funds?.Receive(dollars, "Ticket: " + window.Name);
            }
            else PassesScanned++;

            return record;
        }

        /// <summary>"46 tickets sold $3,450 · 38 passes scanned · Base Lodge 50 · Ticket office 1 34"; "no ticket window" without one.</summary>
        public string Describe()
        {
            if (_windows.Count == 0 && _records.Count == 0) return "no ticket window";
            var parts = new List<string>
            {
                string.Format(CultureInfo.InvariantCulture, "{0} ticket{1} sold {2} · {3} pass{4} scanned", PaidVisits, PaidVisits == 1 ? "" : "s",
                    Funds.Format(TicketRevenue), PassesScanned, PassesScanned == 1 ? "" : "es"),
            };
            foreach (var w in _windows) parts.Add(w.Name + " " + AdmittedAt(w.Id).ToString(CultureInfo.InvariantCulture));
            return string.Join(" · ", parts);
        }
    }
}
