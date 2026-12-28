using System;
using System.Collections.Generic;
using System.Globalization;
using ChairliftCo.Core.Economy;

namespace ChairliftCo.Core.Buildings
{
    /// <summary>What a facility can take at once (Step 8.7): the figures its size decides. 0 for what it does not have.</summary>
    public readonly struct FacilityCapacity : IEquatable<FacilityCapacity>
    {
        public FacilityCapacity(int seats = 0, int kitchenStations = 0, int ticketServers = 0, int rentalCounters = 0, int rentalSets = 0, int parkingSpaces = 0)
        {
            Seats = seats;
            KitchenStations = kitchenStations;
            TicketServers = ticketServers;
            RentalCounters = rentalCounters;
            RentalSets = rentalSets;
            ParkingSpaces = parkingSpaces;
        }

        public int Seats { get; }
        public int KitchenStations { get; }

        /// <summary>The lodge's staffed ticket windows, or a ticket office's machines.</summary>
        public int TicketServers { get; }

        public int RentalCounters { get; }
        public int RentalSets { get; }
        public int ParkingSpaces { get; }

        public bool IsNegative => Seats < 0 || KitchenStations < 0 || TicketServers < 0 || RentalCounters < 0 || RentalSets < 0 || ParkingSpaces < 0;

        public static FacilityCapacity operator +(FacilityCapacity a, FacilityCapacity b) => new FacilityCapacity(a.Seats + b.Seats, a.KitchenStations + b.KitchenStations,
            a.TicketServers + b.TicketServers, a.RentalCounters + b.RentalCounters, a.RentalSets + b.RentalSets, a.ParkingSpaces + b.ParkingSpaces);

        public bool Equals(FacilityCapacity o) => Seats == o.Seats && KitchenStations == o.KitchenStations && TicketServers == o.TicketServers
            && RentalCounters == o.RentalCounters && RentalSets == o.RentalSets && ParkingSpaces == o.ParkingSpaces;

        public override bool Equals(object obj) => obj is FacilityCapacity c && Equals(c);
        public override int GetHashCode() => Seats ^ (KitchenStations << 6) ^ (TicketServers << 10) ^ (RentalCounters << 14) ^ (RentalSets << 18) ^ (ParkingSpaces << 22);

        /// <summary>"96 seats · 4 kitchen stations · 1 ticket window · …"; with <paramref name="then"/>, what grows as "96 → 144 seats".</summary>
        public string Describe(FacilityKind kind, FacilityCapacity? then = null)
        {
            var parts = new List<string>();
            Add(parts, TicketServers, then?.TicketServers, kind == FacilityKind.TicketOffice ? "ticket machines" : "ticket windows");
            Add(parts, RentalCounters, then?.RentalCounters, "rental counters");
            Add(parts, RentalSets, then?.RentalSets, "rental sets");
            Add(parts, KitchenStations, then?.KitchenStations, "kitchen stations");
            Add(parts, Seats, then?.Seats, "seats");
            Add(parts, ParkingSpaces, then?.ParkingSpaces, "spaces");
            return string.Join(" · ", parts);
        }

        static void Add(List<string> parts, int now, int? then, string what)
        {
            int end = then ?? now;
            if (end == 0 || then.HasValue && end == now) return;
            if (end == 1) what = what.Substring(0, what.Length - 1);
            string n = end.ToString(CultureInfo.InvariantCulture) + " " + what;
            parts.Add(then.HasValue ? now.ToString(CultureInfo.InvariantCulture) + " → " + n : n);
        }
    }

    /// <summary>
    /// What a facility of a given size can take (Step 8.7): its kind's starting figures, kept where they always were
    /// (<see cref="FacilitySpec"/>, <see cref="FacilityOperationsSettings"/>, <see cref="RestaurantSettings"/>, <see cref="Rentals"/>,
    /// <see cref="Parking"/>), plus what its upgrades added (<see cref="FacilitySite.Added"/>).
    /// </summary>
    public static class FacilityLevels
    {
        /// <summary>What a new facility of this kind starts with.</summary>
        public static FacilityCapacity Base(FacilitySpec spec, FacilityOperationsSettings ops = null, RestaurantSettings food = null)
        {
            if (spec == null) throw new ArgumentNullException(nameof(spec));
            ops ??= new FacilityOperationsSettings();
            food ??= new RestaurantSettings();
            bool rents = Rentals.SetsOf(spec) > 0;
            return new FacilityCapacity(spec.Seats, food.KitchenStationsOf(spec),
                spec.Kind == FacilityKind.Lodge ? ops.LodgeTicketWindows : spec.Kind == FacilityKind.TicketOffice ? ops.DefaultTicketMachines : 0,
                rents ? spec.Kind == FacilityKind.Lodge ? ops.LodgeRentalCounters : ops.ShopRentalCounters : 0,
                Rentals.SetsOf(spec), Parking.SpacesOf(spec));
        }

        /// <summary>What it can take at its present size.</summary>
        public static FacilityCapacity Of(FacilitySite site, FacilityOperationsSettings ops = null, RestaurantSettings food = null) =>
            Base((site ?? throw new ArgumentNullException(nameof(site))).Spec, ops, food) + site.Added;
    }

    /// <summary>What a facility costs for one day (Step 8.7), whole dollars: wages are part of it and never a cost of their own.</summary>
    public readonly struct FacilityDayCost
    {
        public FacilityDayCost(long fixedDollars, long wageDollars, long runningDollars)
        {
            Fixed = fixedDollars;
            Wages = wageDollars;
            Running = runningDollars;
        }

        /// <summary>Upkeep, insurance and heating: owed whether it opens or not.</summary>
        public long Fixed { get; }

        /// <summary>The automatic staff's day.</summary>
        public long Wages { get; }

        /// <summary>Energy and supplies of a day open.</summary>
        public long Running { get; }

        /// <summary>A day open.</summary>
        public long Open => Fixed + Wages + Running;

        /// <summary>A day closed: nobody works and nothing runs.</summary>
        public long Closed => Fixed;
    }

    /// <summary>The next size of a facility against the present one (Step 8.7): what the player weighs before paying.</summary>
    public sealed class FacilityUpgradeQuote
    {
        internal FacilityUpgradeQuote(FacilitySite site, FacilityLevel now, FacilityLevel next, FacilityCapacity capacityNow, FacilityCapacity capacityNext,
            FacilityStaff staffNow, FacilityStaff staffNext, FacilityDayCost dayNow, FacilityDayCost dayNext)
        {
            Site = site;
            Now = now;
            Next = next;
            CapacityNow = capacityNow;
            CapacityNext = capacityNext;
            StaffNow = staffNow;
            StaffNext = staffNext;
            DayNow = dayNow;
            DayNext = dayNext;
        }

        public FacilitySite Site { get; }
        public FacilityLevel Now { get; }
        public FacilityLevel Next { get; }
        public FacilityCapacity CapacityNow { get; }
        public FacilityCapacity CapacityNext { get; }
        public FacilityStaff StaffNow { get; }
        public FacilityStaff StaffNext { get; }
        public FacilityDayCost DayNow { get; }
        public FacilityDayCost DayNext { get; }

        /// <summary>Paid once.</summary>
        public long CostDollars => Next.UpgradeDollars;

        /// <summary>What each further day costs more.</summary>
        public long MoreADay => DayNext.Open - DayNow.Open;

        /// <summary>"Medium for $30,000: 1 → 2 ticket windows · … · staff 10 → 16 · a day $1,700 → $2,600".</summary>
        public string Describe() => string.Format(CultureInfo.InvariantCulture, "{0} for {1}: {2}{3} · a day {4} → {5}", Next.Name, Funds.Format(CostDollars),
            CapacityNow.Describe(Site.Kind, CapacityNext), StaffNext.Total != StaffNow.Total ? " · staff " + StaffNow.Total + " → " + StaffNext.Total : "",
            Funds.Format(DayNow.Open), Funds.Format(DayNext.Open));
    }

    /// <summary>
    /// Enlarging a facility (Step 8.7, D90): it keeps its place, its guests, its lines and its stock, gains capacity at once and
    /// costs more each day from then on. Paid once, from the same cash and by the same rule as building.
    /// </summary>
    public static class FacilityUpgrades
    {
        /// <summary>What one day costs at the facility's present size.</summary>
        public static FacilityDayCost DayCost(FacilitySite site, EconomySettings economy, FacilityOperationsSettings ops = null, RestaurantSettings food = null) =>
            DayCost(economy.Of(site.Kind).At(site.Level), FacilityStaffing.Of(site, ops, food), economy);

        /// <summary>What one day of a new facility of this kind costs.</summary>
        public static FacilityDayCost DayCost(FacilitySpec spec, EconomySettings economy, FacilityOperationsSettings ops = null, RestaurantSettings food = null)
        {
            ops ??= new FacilityOperationsSettings();
            return DayCost(economy.Of(spec.Kind).At(1), FacilityStaffing.For(spec.Kind, FacilityLevels.Base(spec, ops, food), ops), economy);
        }

        static FacilityDayCost DayCost(FacilityLevel level, FacilityStaff staff, EconomySettings economy) =>
            new FacilityDayCost(level.FixedDollars, staff.Total * economy.WageDollars, level.RunningDollars);

        /// <summary>The next size and what it changes; null at the largest.</summary>
        public static FacilityUpgradeQuote Preview(FacilitySite site, EconomySettings economy, FacilityOperationsSettings ops = null, RestaurantSettings food = null)
        {
            if (site == null) throw new ArgumentNullException(nameof(site));
            var cost = economy.Of(site.Kind);
            if (site.Level >= cost.Levels.Length) return null;
            ops ??= new FacilityOperationsSettings();
            food ??= new RestaurantSettings();
            FacilityLevel now = cost.At(site.Level), next = cost.At(site.Level + 1);
            var capacity = FacilityLevels.Of(site, ops, food);
            var larger = capacity + next.Adds;
            FacilityStaff staff = FacilityStaffing.For(site.Kind, capacity, ops), more = FacilityStaffing.For(site.Kind, larger, ops);
            return new FacilityUpgradeQuote(site, now, next, capacity, larger, staff, more, DayCost(now, staff, economy), DayCost(next, more, economy));
        }

        /// <summary>Enlarges the facility by one size and pays for it, or does neither: false when it is the largest already or the cash does not cover it.</summary>
        public static bool TryUpgrade(FacilityPlan plan, FacilitySite site, Funds funds)
        {
            if (plan == null) throw new ArgumentNullException(nameof(plan));
            if (funds == null) throw new ArgumentNullException(nameof(funds));
            if (site == null || !ReferenceEquals(plan.Find(site.Id), site)) return false;
            var cost = funds.Settings.Of(site.Kind);
            if (site.Level >= cost.Levels.Length) return false;
            var next = cost.At(site.Level + 1);
            string key = string.Format(CultureInfo.InvariantCulture, "upgrade:facility:{0}:{1}", site.Id, site.Level + 1);
            return funds.TryInvest(next.UpgradeDollars, site.Name + " enlarged to " + next.Name.ToLowerInvariant(), LedgerCategory.Upgrades, LedgerSource.Of(site), key,
                () => plan.Enlarge(site, next.Adds)) != null;
        }
    }
}
