using System;
using System.Collections.Generic;
using System.Globalization;

namespace ChairliftCo.Core.Guests
{
    /// <summary>
    /// Who sets out for the resort on one day (Step 8.3): how many day visitors and passholders, and what day visitors bring to
    /// spend. They know the prices before they come, so whoever comes can pay it: a ticket above the reference price adds the
    /// difference to their budget, and nobody comes without enough for the ticket (and gear, if they need it). The price
    /// itself decides how many come (<c>DemandModel</c>), not how many are turned away at the window.
    /// </summary>
    public sealed class VisitorDay
    {
        public VisitorDay(int dayGuests, int passholders, long ticketDollars, long rentalDollars, long referenceTicketDollars, long lunchMoneyDollars = 0, double renterFactor = 1.0)
        {
            if (dayGuests < 0 || passholders < 0) throw new ArgumentOutOfRangeException(nameof(dayGuests), "Visitors cannot be fewer than none.");
            if (ticketDollars < 0 || rentalDollars < 0 || referenceTicketDollars < 0 || lunchMoneyDollars < 0) throw new ArgumentOutOfRangeException(nameof(ticketDollars), "Prices cannot be negative.");
            DayGuests = dayGuests;
            Passholders = passholders;
            TicketDollars = ticketDollars;
            RentalDollars = rentalDollars;
            ReferenceTicketDollars = referenceTicketDollars;
            LunchMoneyDollars = lunchMoneyDollars;
            if (!(renterFactor >= 0.0) || double.IsInfinity(renterFactor)) throw new ArgumentOutOfRangeException(nameof(renterFactor), renterFactor, "Must be finite and not negative.");
            RenterFactor = renterFactor;
        }

        public int DayGuests { get; }
        public int Passholders { get; }
        public long TicketDollars { get; }
        public long RentalDollars { get; }
        public long ReferenceTicketDollars { get; }

        /// <summary>What everyone puts in their pocket for lunch, on top of their profile's budget (Step 8.5).</summary>
        public long LunchMoneyDollars { get; }

        /// <summary>How many of those who need rental gear come at its price, against those who own theirs (Step 8.6): 1 at the reference price.</summary>
        public double RenterFactor { get; }

        /// <summary>The share of <paramref name="admission"/> guests with their own gear among those who come, from their profile's <paramref name="ownShare"/>.</summary>
        public double OwnGearShare(GuestAdmission admission, double ownShare) =>
            admission == GuestAdmission.SeasonPass || RenterFactor == 1.0 || ownShare <= 0.0 ? ownShare : ownShare / (ownShare + (1.0 - ownShare) * RenterFactor);

        /// <summary>How many visitors of a profile come at the rental price, against the reference price: fewer the more of them rent.</summary>
        public double Turnout(double ownShare) => RenterFactor == 1.0 ? 1.0 : ownShare + (1.0 - ownShare) * RenterFactor;

        /// <summary>What a guest brings, from the <paramref name="budget"/> its profile gives it.</summary>
        public long BudgetFor(GuestAdmission admission, bool needsRental, long budget)
        {
            long ticket = admission == GuestAdmission.DayTicket ? TicketDollars : 0;
            if (admission == GuestAdmission.DayTicket) budget += Math.Max(0, TicketDollars - ReferenceTicketDollars);
            return Math.Max(budget, ticket + (needsRental ? RentalDollars : 0)) + LunchMoneyDollars;
        }
    }

    /// <summary>One day's guests in numbers (Step 8.3): who came, who got in, why others did not, and what they thought.</summary>
    public sealed partial class VisitorStats
    {
        /// <summary>Everyone who set out.</summary>
        public int Visitors { get; private set; }

        /// <summary>Admitted: bought a ticket or had a pass scanned.</summary>
        public int Admitted { get; private set; }

        public int DayTickets { get; private set; }
        public int PassVisits { get; private set; }

        /// <summary>Never got in, by reason ("every parking lot was full" 3, …), most frequent first.</summary>
        public IReadOnlyList<KeyValuePair<string, int>> Lost { get; private set; }

        public int LostTotal { get; private set; }

        /// <summary>Brought back by staff.</summary>
        public int Recovered { get; private set; }

        /// <summary>Mean satisfaction of the admitted guests on leaving, or NaN without any.</summary>
        public double AverageSatisfaction { get; private set; } = double.NaN;

        /// <summary>What everyone with something to say thought on leaving: admitted guests, and those turned away with a bad review.</summary>
        public IReadOnlyList<double> Opinions { get; private set; }

        public int Runs { get; private set; }

        /// <summary>Meals eaten.</summary>
        public int Meals { get; private set; }

        /// <summary>Times a guest wanted a meal and found it too dear (Step 8.5).</summary>
        public int MealsTooDear { get; private set; }

        /// <summary>Times a guest wanted a meal it could not pay for with what was left of its budget.</summary>
        public int MealsOverBudget { get; private set; }

        /// <summary>Times a guest wanted a meal and could pay, but none came: sold out, too long a line, or closing time.</summary>
        public int MealsMissed { get; private set; }

        /// <summary>Mean time a guest waited for lifts all day, seconds.</summary>
        public double AverageLiftWaitSeconds { get; private set; }

        /// <summary>
        /// Counts a finished day: <paramref name="admitted"/> tells whether a guest got its admission and whether it paid for it
        /// (null: it never did).
        /// </summary>
        public static VisitorStats Of(GuestRoster roster, IReadOnlyList<GuestDeparture> departures, Func<int, bool?> admitted)
        {
            if (roster == null) throw new ArgumentNullException(nameof(roster));
            var s = new VisitorStats { Visitors = roster.Count };
            var lost = new SortedDictionary<string, int>(StringComparer.Ordinal);
            var opinions = new List<double>();
            double sum = 0.0, waited = 0.0;
            foreach (var d in departures)
            {
                bool? paid = admitted(d.GuestId);
                if (paid.HasValue)
                {
                    s.Admitted++;
                    if (paid.Value) s.DayTickets++;
                    else s.PassVisits++;
                    sum += d.Satisfaction;
                    waited += d.WaitedSeconds;
                    s.Runs += d.Runs;
                    opinions.Add(d.Satisfaction);
                }
                else
                {
                    string why = Cause(d.Reason);
                    lost[why] = lost.TryGetValue(why, out int n) ? n + 1 : 1;
                    s.LostTotal++;
                    var guest = roster.Find(d.GuestId);
                    if (guest != null && guest.Satisfaction.Events.Count > 0) opinions.Add(d.Satisfaction);
                }

                if (d.Kind == DepartureKind.Recovered) s.Recovered++;
            }

            foreach (var guest in roster.Guests)
                foreach (var r in guest.Needs.Requests)
                {
                    if (r.Kind != GuestRequestKind.Meal) continue;
                    if (r.Status == GuestRequestStatus.Served) s.Meals++;
                    else if (r.Status == GuestRequestStatus.TooDear) s.MealsTooDear++;
                    else if (r.Status == GuestRequestStatus.OverBudget) s.MealsOverBudget++;
                    else if (r.Status == GuestRequestStatus.Unserved) s.MealsMissed++;
                }

            if (s.Admitted > 0)
            {
                s.AverageSatisfaction = sum / s.Admitted;
                s.AverageLiftWaitSeconds = waited / s.Admitted;
            }

            var causes = new List<KeyValuePair<string, int>>(lost);
            causes.Sort((a, b) => a.Value != b.Value ? b.Value.CompareTo(a.Value) : string.CompareOrdinal(a.Key, b.Key));
            s.Lost = causes;
            s.Opinions = opinions;
            return s;
        }

        /// <summary>The kind of reason, without its figures: "cannot afford a ticket ($75; budget $70)" and "gave up waiting 18 min for a ticket at Base Lodge" each count once.</summary>
        static string Cause(string reason)
        {
            if (string.IsNullOrEmpty(reason)) return "unknown";
            if (reason.StartsWith("gave up waiting", StringComparison.Ordinal))
                return reason.Contains("rental") ? "gave up waiting for rental gear" : "gave up waiting for a ticket";
            if (reason.StartsWith("no rental sets left", StringComparison.Ordinal)) return "no rental sets left";
            if (reason.StartsWith("the day is over", StringComparison.Ordinal)) return "the day was over";
            int cut = reason.IndexOf(" (", StringComparison.Ordinal);
            return cut > 0 ? reason.Substring(0, cut) : reason;
        }

        /// <summary>"118 came · 109 admitted (92 tickets, 17 passes) · 9 lost (no rental sets left 6, …) · satisfaction 78".</summary>
        public string Describe()
        {
            string line = string.Format(CultureInfo.InvariantCulture, "{0} came · {1} admitted ({2} tickets, {3} passes)", Visitors, Admitted, DayTickets, PassVisits);
            if (LostTotal > 0)
            {
                var parts = new List<string>();
                foreach (var c in Lost) parts.Add(c.Key + " " + c.Value.ToString(CultureInfo.InvariantCulture));
                line += " · " + LostTotal.ToString(CultureInfo.InvariantCulture) + " lost (" + string.Join(", ", parts) + ")";
            }

            return Admitted > 0 ? line + string.Format(CultureInfo.InvariantCulture, " · satisfaction {0:0}", AverageSatisfaction) : line;
        }
    }
}
