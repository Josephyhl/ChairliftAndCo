using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using ChairliftCo.Core.Economy;

namespace ChairliftCo.Core.Snow
{
    /// <summary>What held the snow guns back in the last hour.</summary>
    public enum SnowmakingLimit
    {
        None,

        /// <summary>It does not freeze where guns would have to run.</summary>
        Warm,
        Water,
        Budget,

        /// <summary>No cash: guns do not run on credit.</summary>
        Cash,
    }

    /// <summary>Snow made on a trail and what it costs, until it is paid and as figures of a night.</summary>
    [Serializable]
    public struct SnowBill
    {
        /// <summary>And the same weighed with the unit cost of the guns that made it.</summary>
        public double CubicMeters, Units;

        public void Add(double cubicMeters, double unitCost)
        {
            CubicMeters += cubicMeters;
            Units += cubicMeters * unitCost;
        }

        public double Cents(SnowmakingSettings s) => Units * s.CentsPerCubicMeter;
    }

    /// <summary>What making snow through the coming hours would come to.</summary>
    public readonly struct SnowmakingEstimate
    {
        public SnowmakingEstimate(double cubicMeters, double waterCubicMeters, double cents, double missingCubicMeters, SnowmakingLimit limit)
        {
            CubicMeters = cubicMeters;
            WaterCubicMeters = waterCubicMeters;
            Cents = cents;
            MissingCubicMeters = missingCubicMeters;
            Limit = limit;
        }

        public double CubicMeters { get; }
        public double WaterCubicMeters { get; }
        public double Cents { get; }

        /// <summary>Snow still missing to every target afterwards.</summary>
        public double MissingCubicMeters { get; }

        /// <summary>What holds it back most.</summary>
        public SnowmakingLimit Limit { get; }
    }

    /// <summary>
    /// Snow guns and the reservoir that feeds them (Steps 10.5 and 10.6). The player chooses where guns stand, how deep each trail shall be and who comes
    /// first; until then the guns are off. Everything else runs by itself, hour by hour: where it freezes and snow is missing the guns run, as far as the water, the daily limit
    /// and the cash go. What is used comes out of the reservoir, what lies on the trail is what was paid for.
    /// </summary>
    public sealed class Snowmaking
    {
        /// <summary>The hour of the evening from which the daily limit counts anew.</summary>
        public const int EveningHour = 16;

        /// <summary>Written into the books instead of the name of a trail that is gone when its snow is paid for.</summary>
        public const string GivenUp = "A trail given up";

        readonly MountainSnow _snow;
        readonly SortedDictionary<int, SnowBill> _bills = new SortedDictionary<int, SnowBill>();
        readonly List<Gun> _guns = new List<Gun>();

        internal Snowmaking(SnowmakingSettings settings, MountainSnow snow)
        {
            Settings = settings ?? throw new ArgumentNullException(nameof(settings));
            _snow = snow;
            DailyLimitDollars = settings.DailyLimitDollars;
            WaterCubicMeters = settings.FullAtStart * Size.CubicMeters;
        }

        public SnowmakingSettings Settings { get; }

        /// <summary>Which size of reservoir there is, from 0.</summary>
        public int ReservoirLevel { get; internal set; }

        public ReservoirSize Size => Settings.Reservoirs[ReservoirLevel];
        public ReservoirSize NextSize => ReservoirLevel + 1 < Settings.Reservoirs.Length ? Settings.Reservoirs[ReservoirLevel + 1] : null;

        /// <summary>Water in the reservoir now.</summary>
        public double WaterCubicMeters { get; internal set; }

        /// <summary>The most that snowmaking spends from one evening to the next.</summary>
        public long DailyLimitDollars { get; set; }

        /// <summary>Spent since the last evening, cents.</summary>
        public double SpentCents { get; internal set; }

        /// <summary>What held the guns back in the last hour.</summary>
        public SnowmakingLimit Limit { get; private set; }

        /// <summary>Snow made and not yet paid for, by trail id.</summary>
        public IReadOnlyDictionary<int, SnowBill> Bills => _bills;

        /// <summary>Everything made this winter, cubic meters, and the water it took.</summary>
        public double MadeCubicMeters { get; internal set; }

        public double UsedWaterCubicMeters { get; internal set; }

        /// <summary>A gun where snow is missing.</summary>
        readonly struct Gun
        {
            public Gun(TrailSnow trail, int segment, double cubicMeters, double unitCost, double missing, bool waits)
            {
                Waits = waits;
                Trail = trail;
                Segment = segment;
                CubicMeters = cubicMeters;
                UnitCost = unitCost;
                Missing = missing;
            }

            public readonly TrailSnow Trail;
            public readonly int Segment;

            /// <summary>It stands ready for the evening: guests ski there now.</summary>
            public readonly bool Waits;

            /// <summary>The most it makes in an hour, and what is missing to the target.</summary>
            public readonly double CubicMeters;

            public readonly double UnitCost, Missing;

            /// <summary>What it makes this hour if water and money suffice.</summary>
            public double Wanted => Waits ? 0.0 : Math.Min(CubicMeters, Missing);
        }

        /// <summary>How well guns run at a height on a day of these temperatures at the base: fully in lasting frost, less on a day that thaws, not at all without frost.</summary>
        public double OutputAt(double minC, double maxC, double metersAboveBase)
        {
            double colder = _snow.Settings.CoolingPerMeter * metersAboveBase;
            return maxC - colder < 0.0 ? 1.0 : minC - colder <= 0.0 ? Settings.MarginalOutput : 0.0;
        }

        /// <summary>What a gun of a stretch makes in an hour of full cold, cubic meters.</summary>
        public double FullOutput(TrailSnow trail, int segment)
        {
            int level = trail.Care.Guns[segment];
            return level == 0 ? 0.0 : Settings.CubicMetersPerHour * trail.Segments[segment].LengthMeters / 100.0 * Settings.At(level).Output;
        }

        /// <summary>An hour of work: the streams fill the reservoir, then the guns run, the first in line first.</summary>
        /// <param name="guests">Whether guests ski a trail at this hour: its guns wait for the night.</param>
        /// <param name="cashCents">Cash that is left; infinite without limits.</param>
        internal void Work(int hour, double minC, double maxC, Func<TrailSnow, bool> guests, double cashCents, NightLog night)
        {
            if (hour % 24 == EveningHour) SpentCents = 0.0;
            WaterCubicMeters = Math.Min(Size.CubicMeters, WaterCubicMeters + Size.RefillPerDay / 24.0);
            foreach (var trail in _snow.Trails) Array.Clear(trail.Making, 0, trail.Making.Length);
            Limit = Run(minC, maxC, guests, (trail, i) => trail[i].DepthCm, WaterCubicMeters, DailyLimitDollars * 100.0 - SpentCents, cashCents, (gun, made, water, cents) =>
            {
                int id = gun.Trail.Trail.Id;
                gun.Trail.Packs[gun.Segment].Make(made / gun.Trail.Segments[gun.Segment].AreaSquareMeters * 100.0, _snow.Settings);
                gun.Trail.Making[gun.Segment] = Math.Min(1.0, made / FullOutput(gun.Trail, gun.Segment));
                WaterCubicMeters = Math.Max(0.0, WaterCubicMeters - water);
                UsedWaterCubicMeters += water;
                MadeCubicMeters += made;
                SpentCents += cents;
                _bills.TryGetValue(id, out var bill);
                bill.Add(made, gun.UnitCost);
                _bills[id] = bill;
                night?.Made(id, made, gun.UnitCost, water);
            });
            night?.Limited(Limit);
        }

        /// <summary>Water in a cubic meter of machine-made snow: what comes out of the reservoir lies on the trail.</summary>
        public double WaterPerSnow => _snow.Settings.MadeMmPerCm / 10.0;

        /// <summary>
        /// One hour of all guns: each priority gets what the ones before it leave, and they leave nothing they will still need in the hours to come: first in
        /// line is first all night, not hour by hour. Returns what held them back most.
        /// </summary>
        /// <param name="depthOf">The snow on a stretch now, centimeters.</param>
        /// <param name="make">Told what each gun makes: snow and water in cubic meters, cents.</param>
        SnowmakingLimit Run(double minC, double maxC, Func<TrailSnow, bool> guests, Func<TrailSnow, int, double> depthOf, double water, double budget, double cash, Action<Gun, double, double, double> make)
        {
            var limit = SnowmakingLimit.None;
            bool warm = false;
            double cents = Settings.CentsPerCubicMeter;
            for (int p = 0; p < 3; p++)
            {
                _guns.Clear();
                double snow = 0.0, units = 0.0;
                foreach (var trail in _snow.Trails)
                {
                    if (trail.Care.Snowmaking != (CarePriority)p || trail.Care.Target == SnowTarget.Off || !trail.Care.HasGuns) continue;
                    double target = Settings.TargetCm(trail.Care);
                    bool waits = guests(trail);
                    for (int i = 0; i < trail.Care.Guns.Length; i++)
                    {
                        double missing = trail.Care.Guns[i] == 0 ? 0.0 : (target - depthOf(trail, i)) * trail.Segments[i].AreaSquareMeters / 100.0;
                        if (!(missing > 1e-9)) continue;
                        double output = FullOutput(trail, i) * OutputAt(minC, maxC, trail.Segments[i].ElevationMeters - _snow.BaseMeters);
                        warm |= output <= 0.0;
                        if (output <= 0.0) continue;
                        var gun = new Gun(trail, i, output, Settings.At(trail.Care.Guns[i]).UnitCost, missing, waits);
                        _guns.Add(gun);
                        snow += gun.Wanted;
                        units += gun.Wanted * gun.UnitCost;
                    }
                }

                double share = 1.0;
                foreach (var (have, need, by) in new[] { (water, snow * WaterPerSnow, SnowmakingLimit.Water), (budget, units * cents, SnowmakingLimit.Budget), (cash, units * cents, SnowmakingLimit.Cash) })
                {
                    if (!(need > 0.0) || have >= need * share) continue;
                    share = Math.Max(0.0, have / need);
                    limit = by;
                }

                foreach (var gun in _guns)
                {
                    double made = gun.Wanted * share, takes = made + Math.Min(gun.Missing - made, gun.CubicMeters * Settings.HoldsHours);
                    if (made > 0.0) make(gun, made, made * WaterPerSnow, made * gun.UnitCost * cents);
                    water -= takes * WaterPerSnow;
                    budget -= takes * gun.UnitCost * cents;
                    cash -= takes * gun.UnitCost * cents;
                }
            }

            return limit == SnowmakingLimit.None && warm ? SnowmakingLimit.Warm : limit;
        }

        /// <summary>
        /// What the guns would do through the next <paramref name="hours"/> hours, by the same rules on what lies there now and without doing it. Snow and
        /// thaw to come are not part of it.
        /// </summary>
        /// <param name="airOf">The lowest and highest temperature at the base of the day an hour belongs to.</param>
        /// <param name="guests">Whether guests will ski a trail at an hour.</param>
        /// <param name="byTrail">Filled with the part of each trail.</param>
        public SnowmakingEstimate Estimate(int from, int hours, Func<int, (double MinC, double MaxC)> airOf, Func<TrailSnow, int, bool> guests, double cashCents = double.PositiveInfinity, IDictionary<int, SnowBill> byTrail = null)
        {
            var made = new Dictionary<(int, int), double>();
            double water = WaterCubicMeters, budget = DailyLimitDollars * 100.0 - SpentCents, snow = 0.0, used = 0.0, spent = 0.0;
            double DepthOf(TrailSnow trail, int i) => trail[i].DepthCm + (made.TryGetValue((trail.Trail.Id, i), out double cm) ? cm : 0.0);
            var limits = new int[5];
            for (int hour = from; hour < from + hours; hour++)
            {
                int now = hour;
                if (hour % 24 == EveningHour) budget = DailyLimitDollars * 100.0;
                water = Math.Min(Size.CubicMeters, water + Size.RefillPerDay / 24.0);
                var (min, max) = airOf(hour);
                limits[(int)Run(min, max, trail => guests(trail, now), DepthOf, water, budget, cashCents - spent, (gun, cubic, takes, cents) =>
                {
                    var key = (gun.Trail.Trail.Id, gun.Segment);
                    made[key] = DepthOf(gun.Trail, gun.Segment) - gun.Trail[gun.Segment].DepthCm + cubic / gun.Trail.Segments[gun.Segment].AreaSquareMeters * 100.0;
                    water = Math.Max(0.0, water - takes);
                    budget -= cents;
                    snow += cubic;
                    used += takes;
                    spent += cents;
                    if (byTrail == null) return;
                    byTrail.TryGetValue(key.Id, out var bill);
                    bill.Add(cubic, gun.UnitCost);
                    byTrail[key.Id] = bill;
                })]++;
            }

            double missing = 0.0;
            foreach (var trail in _snow.Trails)
                for (int i = 0; i < trail.Care.Guns.Length; i++)
                    if (trail.Care.Guns[i] > 0) missing += Math.Max(0.0, Settings.TargetCm(trail.Care) - DepthOf(trail, i)) * trail.Segments[i].AreaSquareMeters / 100.0;
            int most = 1;
            for (int i = 2; i < limits.Length; i++) if (limits[i] > limits[most]) most = i;
            return new SnowmakingEstimate(snow, used, spent, missing, limits[most] > 0 ? (SnowmakingLimit)most : SnowmakingLimit.None);
        }

        // Building

        /// <summary>What it costs to bring stretches of a trail to a level, whole dollars: where guns stand already only the difference.</summary>
        public long Quote(TrailSnow trail, IEnumerable<int> segments, int level)
        {
            double dollars = 0.0;
            foreach (int i in segments)
            {
                int has = trail.Care.Guns[i];
                if (has >= level) continue;
                dollars += trail.Segments[i].LengthMeters / 100.0 * (Settings.At(level).DollarsPer100Meters - (has > 0 ? Settings.At(has).DollarsPer100Meters : 0));
            }

            return (long)Math.Round(dollars, MidpointRounding.AwayFromZero);
        }

        /// <summary>Sets guns along stretches of a trail, or exchanges older ones there, and pays for them; false when there is nothing to do or the cash does not suffice.</summary>
        public bool Install(TrailSnow trail, IReadOnlyCollection<int> segments, int level, Funds funds)
        {
            if (level < 1 || level > Settings.Levels.Length) throw new ArgumentOutOfRangeException(nameof(level));
            if (segments.All(i => trail.Care.Guns[i] >= level)) return false;
            bool first = !trail.Care.HasGuns;
            long price = Quote(trail, segments, level);
            string key = string.Format(CultureInfo.InvariantCulture, "snowmaking:{0}:{1}", trail.Trail.Id, funds.Ledger.Entries.Count);
            if (!funds.TrySpend(price, trail.Trail.Name + ": snow guns, level " + level.ToString(CultureInfo.InvariantCulture), first ? LedgerCategory.Construction : LedgerCategory.Upgrades, SourceOf(trail), key)) return false;
            Put(trail, segments, level);
            return true;
        }

        /// <summary>Guns that stand there already, unpaid: what a resort is taken over with.</summary>
        public void Put(TrailSnow trail, IEnumerable<int> segments, int level)
        {
            foreach (int i in segments) trail.Care.Guns[i] = Math.Max(trail.Care.Guns[i], level);
            _snow.Touch();
        }

        static LedgerSource SourceOf(TrailSnow trail) => new LedgerSource(LedgerSourceKind.Snowmaking, trail.Trail.Id, "Snow guns on " + trail.Trail.Name);

        /// <summary>Enlarges the reservoir by one size; false when it is the largest or the cash does not suffice.</summary>
        public bool Enlarge(Funds funds)
        {
            var next = NextSize;
            if (next == null || !funds.TrySpend(next.UpgradeDollars, next.Name + " reservoir", LedgerCategory.Upgrades, LedgerSource.Reservoir, "reservoir:" + (ReservoirLevel + 1).ToString(CultureInfo.InvariantCulture))) return false;
            ReservoirLevel++;
            return true;
        }

        /// <summary>Pays for the snow made since the last time, a line for each trail; what is less than a dollar stays on the bill.</summary>
        /// <param name="part">Which part of the day it is for: each is paid once.</param>
        internal void Pay(Funds funds, string part, double seconds)
        {
            var s = Settings;
            foreach (int id in new List<int>(_bills.Keys))
            {
                var bill = _bills[id];
                long dollars = (long)Math.Floor(bill.Cents(s) / 100.0 + 1e-6);
                if (dollars <= 0) continue;
                string name = _snow.Of(id)?.Trail.Name ?? GivenUp;
                string Of(double cents) => Funds.Format((long)Math.Round(dollars * cents / s.CentsPerCubicMeter));
                if (!funds.Charge(LedgerCategory.Snowmaking, dollars, LedgerSource.Trail(id, name), string.Format(CultureInfo.InvariantCulture, "{0}: {1:#,0} m³ of snow (electricity {2}, water {3}, maintenance {4}, labour {5})",
                        name, bill.CubicMeters, Of(s.ElectricityCents), Of(s.WaterCents), Of(s.MaintenanceCents), Of(s.LabourCents)), funds.Ledger.Today("snowmaking:" + part + ":" + id.ToString(CultureInfo.InvariantCulture)), seconds)) continue;
                bill.CubicMeters = 0.0;
                bill.Units -= dollars * 100.0 / s.CentsPerCubicMeter;
                _bills[id] = bill;
            }
        }

        internal void Restore(MountainState state)
        {
            (ReservoirLevel, WaterCubicMeters, DailyLimitDollars, SpentCents) = (state.ReservoirLevel, state.WaterCubicMeters, state.DailyLimitDollars, state.SpentCents);
            (MadeCubicMeters, UsedWaterCubicMeters, Limit) = (state.MadeCubicMeters, state.UsedWaterCubicMeters, state.Limit);
            _bills.Clear();
            foreach (var unpaid in state.Unpaid) _bills[unpaid.TrailId] = unpaid.Bill;
        }

        /// <summary>The first morning of a winter: streams have filled the reservoir through the autumn.</summary>
        internal void StartSeason()
        {
            WaterCubicMeters = Settings.FullAtStart * Size.CubicMeters;
            SpentCents = MadeCubicMeters = UsedWaterCubicMeters = 0.0;
            Limit = SnowmakingLimit.None;
            foreach (var trail in _snow.Trails) Array.Clear(trail.Making, 0, trail.Making.Length);
        }
    }
}
