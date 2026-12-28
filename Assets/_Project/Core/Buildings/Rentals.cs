using System;
using System.Collections.Generic;
using System.Globalization;
using ChairliftCo.Core.Economy;

namespace ChairliftCo.Core.Buildings
{
    /// <summary>
    /// One rental counter and its stock of ski and board sets (Step 7.6): the base lodge's desk or a rental shop. Every set is
    /// in exactly one place, so available + out = sets at all times, and rented today = out + returned.
    /// </summary>
    public sealed class RentalDesk
    {
        internal RentalDesk(FacilitySite site, int sets)
        {
            Site = site;
            Sets = sets;
            Available = sets;
        }

        public FacilitySite Site { get; }
        public string Name => Site.Name;

        /// <summary>Sets the desk owns.</summary>
        public int Sets { get; }

        /// <summary>Sets on the racks, ready to rent.</summary>
        public int Available { get; private set; }

        /// <summary>Sets out with guests now.</summary>
        public int Out => Sets - Available;

        /// <summary>Sets rented today.</summary>
        public int RentedToday { get; private set; }

        /// <summary>Sets brought back today.</summary>
        public int Returned { get; private set; }

        /// <summary>Whether its building still stands; a demolished desk rents nothing but still takes its sets back.</summary>
        public bool IsOpen { get; internal set; } = true;

        internal void RentOne()
        {
            if (Available <= 0) throw new InvalidOperationException(Name + " has no set left.");
            Available--;
            RentedToday++;
        }

        internal void ReturnOne()
        {
            if (Out <= 0) throw new InvalidOperationException(Name + " has no set out.");
            Available++;
            Returned++;
        }

        /// <summary>"38 of 60 sets available · 22 rented · 4 returned".</summary>
        public string Describe() => string.Format(CultureInfo.InvariantCulture, "{0} of {1} sets available · {2} rented · {3} returned", Available, Sets, RentedToday, Returned);
    }

    /// <summary>
    /// The resort's rental desks (Step 7.6, D79): the base lodge's and one per rental shop, kept in step with the plan. A guest
    /// without its own gear rents a set on arrival at the desk with the most sets left (the lodge first on a tie), paying once,
    /// and brings it back to the same desk when it leaves; a return is never a second sale. When every open desk is out of
    /// sets, guests who need one cannot be admitted.
    /// </summary>
    public sealed class Rentals
    {
        /// <summary>Sets a desk owns by building (provisional: lodge 60, rental shop 120).</summary>
        public static int SetsOf(FacilitySpec spec) => spec.Kind == FacilityKind.Lodge ? 60 : spec.Kind == FacilityKind.RentalShop ? 120 : 0;

        readonly List<RentalDesk> _desks = new List<RentalDesk>();
        readonly Dictionary<int, RentalDesk> _rentedFrom = new Dictionary<int, RentalDesk>();
        readonly HashSet<int> _rentedToday = new HashSet<int>();
        FacilityPlan _plan;
        int _planVersion = -1;

        /// <summary>Every desk that has been built, open ones first in plan order, then demolished ones that still have sets out.</summary>
        public IReadOnlyList<RentalDesk> Desks => _desks;

        public int Sets => Sum(d => d.IsOpen ? d.Sets : 0);

        /// <summary>Sets ready to rent at open desks.</summary>
        public int Available => Sum(d => d.IsOpen ? d.Available : 0);

        /// <summary>Sets out with guests now (at any desk, demolished ones included).</summary>
        public int Out => Sum(d => d.Out);

        /// <summary>Sets rented today; always <see cref="Out"/> + <see cref="Returned"/>.</summary>
        public int RentedToday { get; private set; }

        /// <summary>Sets brought back today.</summary>
        public int Returned { get; private set; }

        /// <summary>Rental sales today, whole dollars (one per set rented; returns are free).</summary>
        public long Revenue { get; private set; }

        int Sum(Func<RentalDesk, int> f)
        {
            int n = 0;
            foreach (var d in _desks) n += f(d);
            return n;
        }

        /// <summary>The desk the guest has a set from now, or null.</summary>
        public RentalDesk RentedFrom(int guestId) => _rentedFrom.TryGetValue(guestId, out var d) ? d : null;

        public RentalDesk Of(int siteId)
        {
            foreach (var d in _desks)
                if (d.Site.Id == siteId)
                    return d;
            return null;
        }

        /// <summary>Adds a desk for each new lodge or rental shop; a demolished one closes (it rents nothing, sets out still come back).</summary>
        public void Sync(FacilityPlan plan)
        {
            if (ReferenceEquals(plan, _plan) && plan != null && plan.Version == _planVersion) return;
            _plan = plan;
            _planVersion = plan != null ? plan.Version : -1;
            var open = new List<RentalDesk>();
            if (plan != null)
            {
                foreach (var site in plan.Sites)
                {
                    int sets = SetsOf(site.Spec);
                    if (sets == 0) continue;
                    RentalDesk desk = null;
                    foreach (var d in _desks)
                        if (ReferenceEquals(d.Site, site))
                            desk = d;
                    open.Add(desk ?? new RentalDesk(site, sets));
                }
            }

            var closed = new List<RentalDesk>();
            foreach (var d in _desks)
                if (!open.Contains(d) && d.Out > 0)
                    closed.Add(d);
            foreach (var d in open) d.IsOpen = true;
            foreach (var d in closed) d.IsOpen = false;
            _desks.Clear();
            _desks.AddRange(open);
            _desks.AddRange(closed);
        }

        /// <summary>
        /// Rents a set to <paramref name="guestId"/> at the open desk with the most sets left (the lodge first on a tie) for
        /// <paramref name="dollars"/>, received into <paramref name="funds"/>. Returns the desk, or null when every open desk is out
        /// of sets. A guest rents at most one set a day.
        /// </summary>
        public RentalDesk Rent(int guestId, long dollars, Funds funds)
        {
            if (guestId <= 0) throw new ArgumentOutOfRangeException(nameof(guestId), guestId, "Guest ids start at 1.");
            if (dollars < 0) throw new ArgumentOutOfRangeException(nameof(dollars), dollars, "A price cannot be negative.");
            if (_rentedToday.Contains(guestId)) throw new InvalidOperationException("Guest " + guestId + " already rented a set today.");
            RentalDesk best = null;
            foreach (var d in _desks)
                if (d.IsOpen && d.Available > 0 && (best == null || d.Available > best.Available))
                    best = d;
            if (best == null) return null;
            best.RentOne();
            RentedToday++;
            _rentedFrom[guestId] = best;
            _rentedToday.Add(guestId);
            Revenue += dollars;
            funds?.Receive(dollars, "Rental: " + best.Name);
            return best;
        }

        /// <summary>The guest brings its set back to the desk it came from (free: no second sale). Returns that desk, or null without a set out.</summary>
        public RentalDesk Return(int guestId)
        {
            if (!_rentedFrom.TryGetValue(guestId, out var desk)) return null;
            _rentedFrom.Remove(guestId);
            desk.ReturnOne();
            Returned++;
            if (!desk.IsOpen && desk.Out == 0) _desks.Remove(desk);
            return desk;
        }

        /// <summary>"22 rented $880 · 18 out · 4 returned · 162 of 180 sets available · Base Lodge 40/60 · Rental shop 2 120/120"; "no rental desk" without one.</summary>
        public string Describe()
        {
            if (_desks.Count == 0) return "no rental desk";
            var parts = new List<string>
            {
                string.Format(CultureInfo.InvariantCulture, "{0} rented {1} · {2} out · {3} returned · {4} of {5} sets available",
                    RentedToday, Funds.Format(Revenue), Out, Returned, Available, Sets),
            };
            foreach (var d in _desks) parts.Add(d.Name + " " + d.Available.ToString(CultureInfo.InvariantCulture) + "/" + d.Sets.ToString(CultureInfo.InvariantCulture) + (d.IsOpen ? "" : " (closed)"));
            return string.Join(" · ", parts);
        }
    }
}
