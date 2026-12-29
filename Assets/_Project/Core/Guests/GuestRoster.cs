using System;
using System.Collections.Generic;
using System.Globalization;
using ChairliftCo.Core.Randomness;

namespace ChairliftCo.Core.Guests
{
    /// <summary>How well a guest skis or rides; maps to the run difficulties they are comfortable on (Step 6.4).</summary>
    public enum GuestSkill
    {
        Beginner,
        Intermediate,
        Advanced,
        Expert,
    }

    /// <summary>What the guest slides on (Step 5.2 draws skiers and snowboarders differently).</summary>
    public enum GuestEquipment
    {
        Skis,
        Snowboard,
    }

    /// <summary>
    /// Where a guest is. Exactly one at a time, so no guest is ever counted in two places (design: queue,
    /// riding, skiing, walking, service and departed are mutually exclusive). Expected guests have not
    /// arrived yet.
    /// </summary>
    public enum GuestState
    {
        Expected,
        Walking,
        Queueing,
        Riding,
        Skiing,
        InService,
        Departed,
    }

    /// <summary>
    /// One guest: a stable id and the attributes drawn for it from the seed and its profile (Step 6.1), and its
    /// history of the day (6.4), its hunger, energy and requests (6.6) and its satisfaction with what moved it (6.7).
    /// </summary>
    public sealed partial class Guest
    {
        internal Guest(int id, GuestProfileKind profile, GuestSkill skill, GuestEquipment equipment, GuestAdmission admission,
            bool ownsGear, long budget, double patienceSeconds, double variety, int jacket, double hunger = 0.0, double energy = 1.0,
            double satisfaction = 70.0, double arrivalSeconds = 0.0, double lunchSeconds = double.PositiveInfinity, double mealWorth = double.PositiveInfinity)
        {
            Id = id;
            Profile = profile;
            Skill = skill;
            Equipment = equipment;
            Admission = admission;
            OwnsGear = ownsGear;
            Budget = budget;
            PatienceSeconds = patienceSeconds;
            Variety = variety;
            Jacket = jacket;
            Needs = new GuestNeeds(this, hunger, energy, lunchSeconds, mealWorth);
            Satisfaction = new GuestSatisfaction(satisfaction);
            ArrivalSeconds = arrivalSeconds;
        }

        /// <summary>Unique within the roster, from 1, never reused.</summary>
        public int Id { get; }

        /// <summary>The kind of visitor (<see cref="GuestProfile"/>) the other attributes were drawn for.</summary>
        public GuestProfileKind Profile { get; }

        public GuestSkill Skill { get; }
        public GuestEquipment Equipment { get; }

        /// <summary>Day ticket or season pass.</summary>
        public GuestAdmission Admission { get; }

        /// <summary>Brought their own skis or board; otherwise they need to rent (Step 7.6).</summary>
        public bool OwnsGear { get; }

        public bool NeedsRental => !OwnsGear;

        /// <summary>Spending money for the day in whole dollars (see <see cref="GuestProfile.MinBudget"/>).</summary>
        public long Budget { get; }

        /// <summary>Longest queue wait in seconds they accept before looking for another lift (Step 6.5).</summary>
        public double PatienceSeconds { get; }

        /// <summary>0–1: how much they value runs not yet done today over favourites (Step 6.4).</summary>
        public double Variety { get; }

        /// <summary>When the guest arrives at the base, seconds after the lifts open (Step 6.8; from the arrivals stream).</summary>
        public double ArrivalSeconds { get; }

        /// <summary>Jacket color index into <see cref="GuestRosterSettings.JacketCount"/> colors (cosmetic stream).</summary>
        public int Jacket { get; }

        /// <summary>What the guest has done today: trails skied and the last run choice (Step 6.4).</summary>
        public GuestHistory History { get; } = new GuestHistory();

        /// <summary>Hunger, energy and the requests they lead to (Step 6.6); start values from the needs stream.</summary>
        public GuestNeeds Needs { get; }

        /// <summary>0–100 and every event that moved it, each with its reason (Step 6.7).</summary>
        public GuestSatisfaction Satisfaction { get; }

        /// <summary>Change it through <see cref="GuestRoster.SetState"/>, which keeps the counts.</summary>
        public GuestState State { get; internal set; } = GuestState.Expected;

        public override string ToString() => string.Format(CultureInfo.InvariantCulture, "Guest {0} ({1}, {2}, {3})", Id, Profile, Skill, Equipment);
    }

    /// <summary>What the roster draws guests from: the guest profiles (Step 6.1) and the jacket colors.</summary>
    public sealed class GuestRosterSettings
    {
        /// <summary>The kinds of visitor and their shares; <see cref="GuestProfile.Defaults"/> unless set.</summary>
        public GuestProfile[] Profiles { get; set; } = GuestProfile.Defaults();

        /// <summary>Number of jacket colors to pick from.</summary>
        public int JacketCount { get; set; } = 8;

        /// <summary>How hunger and energy start and change, and the prices guests plan with (Step 6.6).</summary>
        public GuestNeedsSettings Needs { get; set; } = new GuestNeedsSettings();

        /// <summary>Where satisfaction starts and what each experience is worth (Step 6.7).</summary>
        public SatisfactionSettings Satisfaction { get; set; } = new SatisfactionSettings();

        /// <summary>When in the operating day guests arrive (Step 6.8).</summary>
        public GuestArrivalSettings Arrivals { get; set; } = new GuestArrivalSettings();
    }

    /// <summary>
    /// The guests of a game (Step 5.1), generated from the game seed on the guest stream. Each guest's
    /// attributes come from its own sequence keyed by its id (<see cref="DeterministicRandom.ForItem"/>), so a
    /// guest is the same however the roster was grown: first its profile, then skill, equipment, admission,
    /// gear, budget, patience and variety from that profile (Step 6.1). Starting hunger and energy come from the needs stream
    /// (6.6), the arrival time from the arrivals stream (6.8) and looks from a separate cosmetic stream, so none can shift the
    /// other attributes. Ids start at 1 and are never reused. The roster keeps a count per
    /// state, and every guest is in exactly one state.
    /// </summary>
    public sealed partial class GuestRoster
    {
        readonly List<Guest> _guests = new List<Guest>();
        readonly Dictionary<int, Guest> _byId = new Dictionary<int, Guest>();
        readonly int[] _counts = new int[StateCount];

        public const int StateCount = (int)GuestState.Departed + 1;

        public GuestRoster(int seed, GuestRosterSettings settings = null)
        {
            Seed = seed;
            Settings = settings ?? new GuestRosterSettings();
            Validate(Settings);
        }

        public int Seed { get; }
        public GuestRosterSettings Settings { get; }

        /// <summary>Every guest generated so far, in id order (departed guests stay listed).</summary>
        public IReadOnlyList<Guest> Guests => _guests;

        public int Count => _guests.Count;

        /// <summary>The id the next generated guest gets.</summary>
        public int NextId { get; private set; } = 1;

        /// <summary>Guests in <paramref name="state"/>.</summary>
        public int CountIn(GuestState state) => _counts[(int)state];

        /// <summary>Guests at the resort now (arrived and not departed).</summary>
        public int Present => Count - CountIn(GuestState.Expected) - CountIn(GuestState.Departed);

        /// <summary>Adds <paramref name="count"/> new guests with the next ids; returns them.</summary>
        public IReadOnlyList<Guest> Generate(int count) => Generate(count, null, null);

        /// <summary>Adds the visitors of a day (Step 8.3): its day visitors, then its passholders, with the budgets they bring.</summary>
        public IReadOnlyList<Guest> Generate(VisitorDay day)
        {
            if (day == null) throw new ArgumentNullException(nameof(day));
            var all = new List<Guest>(Generate(day.DayGuests, GuestAdmission.DayTicket, day));
            all.AddRange(Generate(day.Passholders, GuestAdmission.SeasonPass, day));
            return all;
        }

        IReadOnlyList<Guest> Generate(int count, GuestAdmission? admission, VisitorDay day)
        {
            if (count < 0) throw new ArgumentOutOfRangeException(nameof(count), "Count must not be negative.");
            var added = new List<Guest>(count);
            for (int i = 0; i < count; i++)
            {
                var guest = Create(Seed, NextId, Settings, admission, day);
                NextId++;
                _guests.Add(guest);
                _byId.Add(guest.Id, guest);
                _counts[(int)guest.State]++;
                added.Add(guest);
            }

            return added;
        }

        public Guest Find(int id) => _byId.TryGetValue(id, out var g) ? g : null;

        /// <summary>Moves a guest to another state, keeping the per-state counts. A departed guest stays departed.</summary>
        public void SetState(int id, GuestState state)
        {
            var guest = Find(id) ?? throw new ArgumentException("No guest " + id + ".", nameof(id));
            if (guest.State == state) return;
            if (guest.State == GuestState.Departed) throw new InvalidOperationException(guest + " has departed.");
            _counts[(int)guest.State]--;
            guest.State = state;
            _counts[(int)state]++;
        }

        /// <summary>
        /// The guest with <paramref name="id"/> as any roster with this seed and settings generates it. With an
        /// <paramref name="admission"/> (Step 8.3) it is a guest of that kind: profiles count by how many of theirs come that way.
        /// </summary>
        public static Guest Create(int seed, int id, GuestRosterSettings settings = null, GuestAdmission? admission = null, VisitorDay day = null)
        {
            if (id < 1) throw new ArgumentOutOfRangeException(nameof(id), "Guest ids start at 1.");
            settings ??= new GuestRosterSettings();
            var random = DeterministicRandom.ForItem(seed, RandomStreams.Guests, (ulong)id);
            var profiles = settings.Profiles;
            var weights = new double[profiles.Length];
            for (int i = 0; i < weights.Length; i++)
            {
                weights[i] = profiles[i].Weight * (admission == null ? 1.0 : admission == GuestAdmission.SeasonPass ? profiles[i].SeasonPassShare : 1.0 - profiles[i].SeasonPassShare);
                if (day != null && admission == GuestAdmission.DayTicket) weights[i] *= day.Turnout(profiles[i].OwnGearShare);
            }

            var profile = profiles[Pick(weights, random.NextDouble())];
            var skill = (GuestSkill)Pick(profile.SkillWeights, random.NextDouble());
            var equipment = random.NextDouble() < profile.SnowboardShare ? GuestEquipment.Snowboard : GuestEquipment.Skis;
            var drawn = random.NextDouble() < profile.SeasonPassShare ? GuestAdmission.SeasonPass : GuestAdmission.DayTicket; // always drawn, so the rest keeps its values
            bool ownsGear = random.NextDouble() < (day != null ? day.OwnGearShare(admission ?? drawn, profile.OwnGearShare) : profile.OwnGearShare);
            double triangle = 0.5 * (random.NextDouble() + random.NextDouble());
            long budget = RoundBudget(profile.MinBudget + triangle * (profile.MaxBudget - profile.MinBudget), profile);
            if (day != null) budget = day.BudgetFor(admission ?? drawn, !ownsGear, budget);
            double patience = Math.Round(profile.MinPatienceSeconds + random.NextDouble() * (profile.MaxPatienceSeconds - profile.MinPatienceSeconds));
            double variety = profile.MinVariety + random.NextDouble() * (profile.MaxVariety - profile.MinVariety);
            int jacket = DeterministicRandom.ForItem(seed, RandomStreams.GuestLooks, (ulong)id).Range(0, settings.JacketCount);
            var needs = DeterministicRandom.ForItem(seed, RandomStreams.GuestNeeds, (ulong)id);
            var n = settings.Needs;
            double hunger = n.MinStartHunger + needs.NextDouble() * (n.MaxStartHunger - n.MinStartHunger);
            double energy = n.MinStartEnergy + needs.NextDouble() * (n.MaxStartEnergy - n.MinStartEnergy);
            double lunch = n.DrawLunchSeconds(needs.NextDouble(), needs.NextDouble(), needs.NextDouble()); // drawn after, so hunger and energy keep their values
            double mealWorth = DeterministicRandom.ForItem(seed, RandomStreams.MealPrices, (ulong)id).Range(n.MinMealWorth, n.MaxMealWorth);
            var arrivals = DeterministicRandom.ForItem(seed, RandomStreams.GuestArrivals, (ulong)id);
            double arrival = settings.Arrivals.Draw(arrivals.NextDouble(), arrivals.NextDouble());
            return new Guest(id, profile.Kind, skill, equipment, admission ?? drawn, ownsGear, budget, patience, variety, jacket, hunger, energy,
                settings.Satisfaction.Start, arrival, lunch, mealWorth);
        }

        /// <summary>Rounds to the nearest <see cref="GuestProfile.BudgetStepDollars"/> inside the profile's bounds.</summary>
        static long RoundBudget(double dollars, GuestProfile profile)
        {
            long step = GuestProfile.BudgetStepDollars;
            long rounded = (long)Math.Round(dollars / step, MidpointRounding.AwayFromZero) * step;
            return Math.Clamp(rounded, profile.MinBudget, profile.MaxBudget);
        }

        static int Pick(double[] weights, double u)
        {
            double total = 0.0;
            foreach (double w in weights) total += w;
            double at = u * total;
            for (int i = 0; i < weights.Length; i++)
            {
                at -= weights[i];
                if (at < 0.0) return i;
            }

            // Rounding left u × total unspent: the last option that can be picked at all.
            for (int i = weights.Length - 1; i > 0; i--)
                if (weights[i] > 0.0) return i;
            return 0;
        }

        static void Validate(GuestRosterSettings s)
        {
            GuestProfile.ValidateSet(s.Profiles);
            if (s.JacketCount < 1) throw new ArgumentException("At least one jacket color is needed.", nameof(s));
            if (s.Needs == null) throw new ArgumentException("Needs settings are needed.", nameof(s));
            s.Needs.Validate();
            if (s.Satisfaction == null) throw new ArgumentException("Satisfaction settings are needed.", nameof(s));
            s.Satisfaction.Validate();
            if (s.Arrivals == null) throw new ArgumentException("Arrival settings are needed.", nameof(s));
            s.Arrivals.Validate();
        }

        /// <summary>Counts recomputed from the guests themselves; equal to <see cref="CountIn"/> for every state.</summary>
        public int[] RecountStates()
        {
            var counts = new int[StateCount];
            foreach (var g in _guests) counts[(int)g.State]++;
            return counts;
        }

        /// <summary>Hash of every guest's id and attributes (not state): equal rosters give equal checksums.</summary>
        public ulong Checksum()
        {
            ulong h = 0xCBF29CE484222325UL;
            unchecked
            {
                foreach (var g in _guests)
                {
                    h = DeterministicRandom.Mix(h ^ (ulong)g.Id);
                    h = DeterministicRandom.Mix(h ^ ((ulong)g.Skill << 8 | (ulong)g.Equipment << 4 | (ulong)g.Jacket << 16
                        | (ulong)g.Profile << 24 | (ulong)g.Admission << 28 | (g.OwnsGear ? 1UL << 30 : 0UL)));
                    h = DeterministicRandom.Mix(h ^ (ulong)g.Budget ^ (ulong)g.PatienceSeconds << 20 ^ (ulong)BitConverter.DoubleToInt64Bits(g.Variety));
                }
            }

            return h;
        }

        /// <summary>"Guests    100 · 100 expected · 0 at the resort · 0 departed".</summary>
        public string SummaryLine() => string.Format(CultureInfo.InvariantCulture, "Guests    {0} · {1} expected · {2} at the resort · {3} departed",
            Count, CountIn(GuestState.Expected), Present, CountIn(GuestState.Departed));

        /// <summary>The profile, skill and budget distributions of every guest generated so far (Step 6.1).</summary>
        public GuestMix Mix() => GuestMix.Of(_guests);

        /// <summary>"Mix       25 beginner · 40 intermediate · 25 advanced · 10 expert · 30 on snowboards".</summary>
        public string MixLine()
        {
            var skills = new int[4];
            int boards = 0;
            foreach (var g in _guests)
            {
                skills[(int)g.Skill]++;
                if (g.Equipment == GuestEquipment.Snowboard) boards++;
            }

            return string.Format(CultureInfo.InvariantCulture, "Mix       {0} beginner · {1} intermediate · {2} advanced · {3} expert · {4} on snowboards",
                skills[0], skills[1], skills[2], skills[3], boards);
        }
    }
}
