using System;
using System.Collections.Generic;
using System.Globalization;
using ChairliftCo.Core.Economy;

namespace ChairliftCo.Core.Guests
{
    /// <summary>What a guest asks the resort for (Step 6.6): admission and rental on arrival, a meal when hungry, a rest when tired.</summary>
    public enum GuestRequestKind
    {
        Ticket,
        Rental,
        Meal,
        Rest,
    }

    /// <summary>Where a request stands. Services fulfil requests in M7 and charge once, then (meals from Step 7.4).</summary>
    public enum GuestRequestStatus
    {
        /// <summary>Waiting for a service that can fulfil it; counted in the guest's intended spend, nothing charged.</summary>
        Pending,

        /// <summary>Wanted, but the rest of the guest's budget does not cover the price: not counted, nothing charged.</summary>
        OverBudget,

        /// <summary>Fulfilled and paid for (Step 7.4): still counted in the intended spend, and now in the spend.</summary>
        Served,

        /// <summary>A service was sought but could not fulfil it (Step 7.4: sold out, waited too long): not counted, nothing charged.</summary>
        Unserved,

        /// <summary>Wanted and within the budget, but more than the guest is ready to pay for it (Step 8.5): not counted, nothing charged.</summary>
        TooDear,
    }

    /// <summary>One request a guest made (Step 6.6): what, when (simulation seconds), the price it intends to pay, and its status.</summary>
    public sealed class GuestRequest
    {
        internal GuestRequest(int guestId, GuestRequestKind kind, double seconds, long dollars, GuestRequestStatus status)
        {
            GuestId = guestId;
            Kind = kind;
            Seconds = seconds;
            Dollars = dollars;
            Status = status;
        }

        public int GuestId { get; }
        public GuestRequestKind Kind { get; }

        /// <summary>Simulation time the request was made.</summary>
        public double Seconds { get; }

        /// <summary>The price the guest intends to pay, whole dollars (0 for a rest).</summary>
        public long Dollars { get; }

        public GuestRequestStatus Status { get; internal set; }

        /// <summary>Whether it counts in the guest's intended spend (pending or served).</summary>
        public bool Intended => Status == GuestRequestStatus.Pending || Status == GuestRequestStatus.Served;

        /// <summary>"meal $20 at 3 h 12 min" or "rental $40 at 0 h 02 min (over budget)".</summary>
        public string Describe() => string.Format(CultureInfo.InvariantCulture, "{0}{1} at {2}{3}", Kind.ToString().ToLowerInvariant(),
            Dollars > 0 ? " $" + Dollars.ToString(CultureInfo.InvariantCulture) : "", GuestNeeds.Clock(Seconds),
            Status == GuestRequestStatus.OverBudget ? " (over budget)" : Status == GuestRequestStatus.Served ? " (served)" : Status == GuestRequestStatus.Unserved ? " (not served)" : Status == GuestRequestStatus.TooDear ? " (too dear)" : "");

        public override string ToString() => "guest " + GuestId.ToString(CultureInfo.InvariantCulture) + " " + Describe();
    }

    /// <summary>
    /// How guests' needs start and change (Step 6.6, D68), and the prices they plan with. Rates are per hour on a 0–1 scale.
    /// A starting set, not tuned figures; the prices are those of <see cref="Prices"/>.
    /// </summary>
    public sealed class GuestNeedsSettings
    {
        /// <summary>Hunger on arrival is drawn evenly between these (breakfast was a while ago for some).</summary>
        public double MinStartHunger { get; set; } = 0.0;

        public double MaxStartHunger { get; set; } = 0.3;

        /// <summary>Energy on arrival is drawn evenly between these.</summary>
        public double MinStartEnergy { get; set; } = 0.85;

        public double MaxStartEnergy { get; set; } = 1.0;

        /// <summary>Hunger every present guest gains per hour, whatever it does.</summary>
        public double HungerPerHour { get; set; } = 0.10;

        /// <summary>Extra hunger per hour while skiing or walking.</summary>
        public double ActiveHungerPerHour { get; set; } = 0.08;

        /// <summary>Energy spent per hour skiing, scaled by <see cref="SkiEffort"/> for the guest's skill.</summary>
        public double SkiEnergyPerHour { get; set; } = 0.30;

        /// <summary>Effort of skiing by skill (beginner, intermediate, advanced, expert): beginners tire fastest.</summary>
        public double[] SkiEffort { get; set; } = { 1.3, 1.1, 1.0, 0.9 };

        /// <summary>Energy spent per hour walking in ski boots.</summary>
        public double WalkEnergyPerHour { get; set; } = 0.25;

        /// <summary>Energy regained per hour sitting on a chair.</summary>
        public double RideRecoveryPerHour { get; set; } = 0.06;

        /// <summary>Energy regained per hour in a service (eating or resting in the lodge, M7).</summary>
        public double ServiceRecoveryPerHour { get; set; } = 0.40;

        /// <summary>Hunger at which a guest wants a meal.</summary>
        public double MealHunger { get; set; } = 0.65;

        /// <summary>
        /// Lunchtime (Step 7.8 balancing): each guest has its own time for lunch, in hours after the lifts open, drawn around
        /// this peak (3 h: noon with a 9:00 opening) with <see cref="LunchSpreadHours"/> spread and kept between
        /// <see cref="LunchEarliestHours"/> and <see cref="LunchLatestHours"/> (11:00–14:00).
        /// </summary>
        public double LunchPeakHours { get; set; } = 3.0;

        /// <summary>Half-width of the lunchtime spread (10:30–13:30 before clamping): the sum of three even draws, so about two in three come within 30 min of the peak.</summary>
        public double LunchSpreadHours { get; set; } = 1.5;

        public double LunchEarliestHours { get; set; } = 2.0;
        public double LunchLatestHours { get; set; } = 5.0;

        /// <summary>From its lunchtime on, a guest that has not had lunch wants a meal once its hunger reaches this (below <see cref="MealHunger"/>).</summary>
        public double LunchHunger { get; set; } = 0.30;

        /// <summary>A guest's lunchtime in seconds after opening from three even draws (deterministic).</summary>
        public double DrawLunchSeconds(double u1, double u2, double u3)
        {
            double hours = LunchPeakHours + LunchSpreadHours * (u1 + u2 + u3 - 1.5) / 1.5;
            return 3600.0 * Math.Clamp(hours, LunchEarliestHours, LunchLatestHours);
        }

        /// <summary>Energy at or below which a guest wants a rest.</summary>
        public double RestEnergy { get; set; } = 0.30;

        /// <summary>A met need wants again only after falling this far back past its threshold (no request every tick).</summary>
        public double Rearm { get; set; } = 0.15;

        /// <summary>The prices guests see and plan with today (Step 8.0: the one price list; the reference prices unless set).</summary>
        public PriceList Prices { get; set; } = new PriceList();

        /// <summary>What guests think is a normal price: they judge today's by it (Step 8.5).</summary>
        public PriceList ReferencePrices { get; set; } = new PriceList();

        /// <summary>
        /// What a guest is ready to pay for a meal, in reference prices: each has its own limit, drawn evenly between these. At
        /// or below the reference price nobody minds; above it some go without, and at the highest limit everyone does.
        /// </summary>
        public double MinMealWorth { get; set; } = 1.0;

        public double MaxMealWorth { get; set; } = 2.5;

        public long TicketDollars { get => Prices.TicketDollars; set => Prices.TicketDollars = value; }
        public long RentalDollars { get => Prices.RentalDollars; set => Prices.RentalDollars = value; }
        public long MealDollars { get => Prices.MealDollars; set => Prices.MealDollars = value; }

        public void Validate()
        {
            CheckRange(MinStartHunger, MaxStartHunger, "start hunger");
            CheckRange(MinStartEnergy, MaxStartEnergy, "start energy");
            foreach (double rate in new[] { HungerPerHour, ActiveHungerPerHour, SkiEnergyPerHour, WalkEnergyPerHour, RideRecoveryPerHour, ServiceRecoveryPerHour })
                if (!(rate >= 0.0) || double.IsInfinity(rate)) throw new ArgumentException("Need rates must be finite and not negative.");
            if (SkiEffort == null || SkiEffort.Length != 4) throw new ArgumentException("Four ski efforts are needed, one per skill.");
            foreach (double e in SkiEffort)
                if (!(e >= 0.0) || double.IsInfinity(e)) throw new ArgumentException("Ski efforts must be finite and not negative.");
            if (!(MealHunger > 0.0 && MealHunger <= 1.0)) throw new ArgumentException("The meal hunger must be in (0, 1].");
            if (!(RestEnergy >= 0.0 && RestEnergy < 1.0)) throw new ArgumentException("The rest energy must be in [0, 1).");
            if (!(Rearm >= 0.0 && Rearm < 1.0)) throw new ArgumentException("The rearm margin must be in [0, 1).");
            if (!(LunchEarliestHours >= 0.0) || !(LunchLatestHours >= LunchEarliestHours) || !(LunchSpreadHours >= 0.0) || double.IsInfinity(LunchLatestHours))
                throw new ArgumentException("Lunchtime needs 0 ≤ earliest ≤ latest and a spread ≥ 0.");
            if (!(LunchHunger >= 0.0 && LunchHunger <= MealHunger)) throw new ArgumentException("The lunch hunger must be in [0, meal hunger].");
            if (Prices == null) throw new ArgumentException("A price list is needed.");
            Prices.Validate();
            if (ReferencePrices == null) throw new ArgumentException("Reference prices are needed.");
            ReferencePrices.Validate();
            if (!(MinMealWorth >= 0.0) || !(MaxMealWorth >= MinMealWorth) || double.IsInfinity(MaxMealWorth)) throw new ArgumentException("What a meal is worth needs 0 ≤ least ≤ most.");
        }

        static void CheckRange(double min, double max, string name)
        {
            if (!(min >= 0.0) || !(max >= min) || max > 1.0) throw new ArgumentException("The " + name + " needs 0 ≤ min ≤ max ≤ 1.");
        }
    }

    /// <summary>
    /// A guest's hunger and energy and the requests they lead to (Step 6.6, D68). Both run 0–1 and change by the guest's
    /// state while at the resort: hunger rises all day, faster when skiing or walking; energy drains skiing (more for
    /// beginners) and walking, and comes back a little on the chairs. On arrival a day-ticket guest asks for a ticket and a
    /// guest without gear for a rental; a meal is wanted once hunger reaches <see cref="GuestNeedsSettings.MealHunger"/>, a rest
    /// once energy falls to <see cref="GuestNeedsSettings.RestEnergy"/>. Each request carries the price the guest intends to pay
    /// and only counts if the rest of its budget covers it, so the intended spend never exceeds the budget. Nothing is charged:
    /// requests stay pending until the services of M7 fulfil them (and charge once, then).
    /// </summary>
    public sealed partial class GuestNeeds
    {
        readonly Guest _guest;
        readonly List<GuestRequest> _requests = new List<GuestRequest>();
        bool _wantsMeal, _wantsRest;

        internal GuestNeeds(Guest guest, double hunger, double energy, double lunchSeconds = double.PositiveInfinity, double mealWorth = double.PositiveInfinity)
        {
            MealWorth = mealWorth;
            _guest = guest;
            LunchSeconds = lunchSeconds;
            Hunger = StartHunger = hunger;
            Energy = StartEnergy = energy;
        }

        /// <summary>The guest's own lunchtime, seconds after opening (Step 7.8 balancing); ∞ when it has none.</summary>
        public double LunchSeconds { get; }

        /// <summary>The most it would pay for a meal, in reference prices (Step 8.5); ∞ when it does not mind.</summary>
        public double MealWorth { get; }

        /// <summary>The most it would pay for a meal in whole dollars; the longest number when it does not mind.</summary>
        public long MostForMeal(GuestNeedsSettings s) => double.IsInfinity(MealWorth) ? long.MaxValue : (long)Math.Floor(MealWorth * s.ReferencePrices.MealDollars + 1e-9);

        /// <summary>Whether it has eaten a meal today.</summary>
        public bool HadLunch { get; private set; }

        /// <summary>0 (just ate) to 1 (starving).</summary>
        public double Hunger { get; private set; }

        /// <summary>1 (fresh) to 0 (exhausted).</summary>
        public double Energy { get; private set; }

        public double StartHunger { get; }
        public double StartEnergy { get; }

        /// <summary>Whether the guest has arrived today (admission and rental were asked for then).</summary>
        public bool Arrived { get; private set; }

        /// <summary>Simulation time of arrival, or NaN before it.</summary>
        public double ArrivedSeconds { get; private set; } = double.NaN;

        /// <summary>Every request the guest made today, in order.</summary>
        public IReadOnlyList<GuestRequest> Requests => _requests;

        /// <summary>Dollars the guest plans to spend on its pending requests; never more than its budget.</summary>
        public long IntendedSpend { get; private set; }

        /// <summary>Budget not yet planned for.</summary>
        public long BudgetLeft => _guest.Budget - IntendedSpend;

        /// <summary>Dollars paid for served requests (Step 7.4); part of <see cref="IntendedSpend"/>.</summary>
        public long Spent { get; private set; }

        /// <summary>
        /// A service fulfilled <paramref name="request"/> (Step 7.4) and charged its price: it stays in the intended spend and
        /// counts as spent. A served meal also ends the hunger (the guest sits down to eat). Only a pending request can be served.
        /// </summary>
        public void Serve(GuestRequest request)
        {
            if (request == null || request.GuestId != _guest.Id) throw new ArgumentException("Not one of this guest's requests.", nameof(request));
            if (request.Status != GuestRequestStatus.Pending) throw new InvalidOperationException("Only a pending request can be served (" + request.Describe() + ").");
            request.Status = GuestRequestStatus.Served;
            Spent += request.Dollars;
            if (request.Kind == GuestRequestKind.Meal)
            {
                Hunger = 0.0;
                _wantsMeal = false;
                HadLunch = true;
            }
        }

        /// <summary>
        /// A service was sought for <paramref name="request"/> but could not fulfil it (Step 7.4): its price leaves the intended
        /// spend and the need stays (a guest who found no meal stays hungry). Only a pending request can go unserved.
        /// </summary>
        public void Unserved(GuestRequest request)
        {
            if (request == null || request.GuestId != _guest.Id) throw new ArgumentException("Not one of this guest's requests.", nameof(request));
            if (request.Status != GuestRequestStatus.Pending) throw new InvalidOperationException("Only a pending request can go unserved (" + request.Describe() + ").");
            request.Status = GuestRequestStatus.Unserved;
            IntendedSpend -= request.Dollars;
        }

        /// <summary>Hunger reached the meal threshold and has not been met.</summary>
        public bool Hungry => _wantsMeal;

        /// <summary>Energy fell to the rest threshold and has not come back.</summary>
        public bool Tired => _wantsRest;

        /// <summary>The latest request of <paramref name="kind"/>, or null.</summary>
        public GuestRequest Latest(GuestRequestKind kind)
        {
            for (int i = _requests.Count - 1; i >= 0; i--)
                if (_requests[i].Kind == kind) return _requests[i];
            return null;
        }

        /// <summary>Hunger gained per hour in <paramref name="state"/> (0 when not at the resort).</summary>
        public static double HungerRate(GuestState state, GuestNeedsSettings s)
        {
            if (!Present(state)) return 0.0;
            bool active = state == GuestState.Skiing || state == GuestState.Walking;
            return s.HungerPerHour + (active ? s.ActiveHungerPerHour : 0.0);
        }

        /// <summary>Energy change per hour in <paramref name="state"/> for a guest of <paramref name="skill"/>: negative when tiring.</summary>
        public static double EnergyRate(GuestState state, GuestSkill skill, GuestNeedsSettings s) => state switch
        {
            GuestState.Skiing => -s.SkiEnergyPerHour * s.SkiEffort[(int)skill],
            GuestState.Walking => -s.WalkEnergyPerHour,
            GuestState.Riding => s.RideRecoveryPerHour,
            GuestState.InService => s.ServiceRecoveryPerHour,
            _ => 0.0,
        };

        public static bool Present(GuestState state) => state != GuestState.Expected && state != GuestState.Departed;

        /// <summary>
        /// Moves the needs on by <paramref name="dtSeconds"/> spent in the guest's current state, ending at simulation time
        /// <paramref name="now"/>, and makes the requests that are due (added to <paramref name="made"/>): admission and rental
        /// on the first call at the resort, then a meal or rest as hunger or energy cross their thresholds. Nothing changes
        /// while the guest is not at the resort. Returns how many requests were made.
        /// </summary>
        public int Advance(double now, double dtSeconds, GuestNeedsSettings s, List<GuestRequest> made = null)
        {
            var state = _guest.State;
            if (!Present(state)) return 0;
            int count = 0;
            if (!Arrived)
            {
                Arrived = true;
                ArrivedSeconds = now;
                if (_guest.Admission == GuestAdmission.DayTicket) count += Request(GuestRequestKind.Ticket, now, s.TicketDollars, made);
                if (_guest.NeedsRental) count += Request(GuestRequestKind.Rental, now, s.RentalDollars, made);
            }

            if (dtSeconds > 0.0)
            {
                Hunger = Math.Clamp(Hunger + HungerRate(state, s) * dtSeconds / 3600.0, 0.0, 1.0);
                Energy = Math.Clamp(Energy + EnergyRate(state, _guest.Skill, s) * dtSeconds / 3600.0, 0.0, 1.0);
            }

            // Hungry enough, or lunchtime and peckish enough (no lunch yet): lunch comes around noon, by guest.
            bool lunch = !HadLunch && now >= LunchSeconds && Hunger >= s.LunchHunger;
            if (!_wantsMeal && (Hunger >= s.MealHunger || lunch))
            {
                _wantsMeal = true;
                count += Request(GuestRequestKind.Meal, now, s.MealDollars, made, MostForMeal(s));
            }
            else if (_wantsMeal && !lunch && Hunger < s.MealHunger - s.Rearm) _wantsMeal = false;

            if (!_wantsRest && Energy <= s.RestEnergy)
            {
                _wantsRest = true;
                count += Request(GuestRequestKind.Rest, now, 0, made);
            }
            else if (_wantsRest && Energy > s.RestEnergy + s.Rearm) _wantsRest = false;

            return count;
        }

        int Request(GuestRequestKind kind, double now, long dollars, List<GuestRequest> made, long most = long.MaxValue)
        {
            var status = dollars > BudgetLeft ? GuestRequestStatus.OverBudget : dollars > most ? GuestRequestStatus.TooDear : GuestRequestStatus.Pending;
            var request = new GuestRequest(_guest.Id, kind, now, dollars, status);
            if (request.Intended) IntendedSpend += dollars;
            _requests.Add(request);
            made?.Add(request);
            return 1;
        }

        /// <summary>"hunger 42 % · energy 71 % · wants ticket $75, meal $20 · $95 of $160 planned".</summary>
        public string Describe()
        {
            var wants = new List<string>();
            foreach (var r in _requests)
                wants.Add(r.Kind.ToString().ToLowerInvariant() + (r.Dollars > 0 ? " $" + r.Dollars.ToString(CultureInfo.InvariantCulture) : "")
                    + (r.Status == GuestRequestStatus.OverBudget ? " (over budget)" : r.Status == GuestRequestStatus.Served ? " (served)" : r.Status == GuestRequestStatus.Unserved ? " (not served)" : r.Status == GuestRequestStatus.TooDear ? " (too dear)" : ""));
            return string.Format(CultureInfo.InvariantCulture, "hunger {0:0} % · energy {1:0} %{2} · ${3} of ${4} planned",
                100.0 * Hunger, 100.0 * Energy, wants.Count > 0 ? " · wants " + string.Join(", ", wants) : "", IntendedSpend, _guest.Budget);
        }

        /// <summary>"3 h 12 min" since the clock started.</summary>
        public static string Clock(double seconds)
        {
            long minutes = (long)Math.Floor(Math.Max(0.0, seconds) / 60.0);
            return string.Format(CultureInfo.InvariantCulture, "{0} h {1:00} min", minutes / 60, minutes % 60);
        }
    }
}
