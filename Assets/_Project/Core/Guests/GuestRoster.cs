using System;
using System.Collections.Generic;
using System.Globalization;
using ChairliftCo.Core.Randomness;

namespace ChairliftCo.Core.Guests
{
    /// <summary>How well a guest skis or rides; maps to the run difficulties they are comfortable on (M6).</summary>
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

    /// <summary>One guest: a stable id and the attributes drawn for it from the seed.</summary>
    public sealed class Guest
    {
        internal Guest(int id, GuestSkill skill, GuestEquipment equipment, int jacket)
        {
            Id = id;
            Skill = skill;
            Equipment = equipment;
            Jacket = jacket;
        }

        /// <summary>Unique within the roster, from 1, never reused.</summary>
        public int Id { get; }

        public GuestSkill Skill { get; }
        public GuestEquipment Equipment { get; }

        /// <summary>Jacket color index into <see cref="GuestRosterSettings.JacketCount"/> colors (cosmetic stream).</summary>
        public int Jacket { get; }

        /// <summary>Change it through <see cref="GuestRoster.SetState"/>, which keeps the counts.</summary>
        public GuestState State { get; internal set; } = GuestState.Expected;

        public override string ToString() => string.Format(CultureInfo.InvariantCulture, "Guest {0} ({1}, {2})", Id, Skill, Equipment);
    }

    /// <summary>
    /// Shares the roster draws from. Development fixture until guest profiles (Step 6.1) replace it: a
    /// plausible mix to give later steps varied guests, not tuned figures.
    /// </summary>
    public sealed class GuestRosterSettings
    {
        /// <summary>Relative weights of beginner, intermediate, advanced and expert guests.</summary>
        public double[] SkillWeights { get; set; } = { 0.25, 0.40, 0.25, 0.10 };

        /// <summary>Share of guests on snowboards.</summary>
        public double SnowboardShare { get; set; } = 0.30;

        /// <summary>Number of jacket colors to pick from.</summary>
        public int JacketCount { get; set; } = 8;
    }

    /// <summary>
    /// The guests of a game (Step 5.1), generated from the game seed on the guest stream. Each guest's
    /// attributes come from its own sequence keyed by its id (<see cref="DeterministicRandom.ForItem"/>), so a
    /// guest is the same however the roster was grown; looks come from a separate cosmetic stream so they can
    /// never shift simulation results. Ids start at 1 and are never reused. The roster keeps a count per
    /// state, and every guest is in exactly one state.
    /// </summary>
    public sealed class GuestRoster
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
        public IReadOnlyList<Guest> Generate(int count)
        {
            if (count < 0) throw new ArgumentOutOfRangeException(nameof(count), "Count must not be negative.");
            var added = new List<Guest>(count);
            for (int i = 0; i < count; i++)
            {
                var guest = Create(Seed, NextId, Settings);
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

        /// <summary>The guest with <paramref name="id"/> as any roster with this seed and settings generates it.</summary>
        public static Guest Create(int seed, int id, GuestRosterSettings settings = null)
        {
            if (id < 1) throw new ArgumentOutOfRangeException(nameof(id), "Guest ids start at 1.");
            settings ??= new GuestRosterSettings();
            var random = DeterministicRandom.ForItem(seed, RandomStreams.Guests, (ulong)id);
            var skill = (GuestSkill)Pick(settings.SkillWeights, random.NextDouble());
            var equipment = random.NextDouble() < settings.SnowboardShare ? GuestEquipment.Snowboard : GuestEquipment.Skis;
            int jacket = DeterministicRandom.ForItem(seed, RandomStreams.GuestLooks, (ulong)id).Range(0, settings.JacketCount);
            return new Guest(id, skill, equipment, jacket);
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

            return weights.Length - 1;
        }

        static void Validate(GuestRosterSettings s)
        {
            if (s.SkillWeights == null || s.SkillWeights.Length != 4) throw new ArgumentException("Four skill weights are needed.", nameof(s));
            double total = 0.0;
            foreach (double w in s.SkillWeights)
            {
                if (w < 0.0 || double.IsNaN(w)) throw new ArgumentException("Skill weights must not be negative.", nameof(s));
                total += w;
            }

            if (total <= 0.0) throw new ArgumentException("At least one skill weight must be positive.", nameof(s));
            if (!(s.SnowboardShare >= 0.0 && s.SnowboardShare <= 1.0)) throw new ArgumentException("The snowboard share is between 0 and 1.", nameof(s));
            if (s.JacketCount < 1) throw new ArgumentException("At least one jacket color is needed.", nameof(s));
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
                    h = DeterministicRandom.Mix(h ^ ((ulong)g.Skill << 8 | (ulong)g.Equipment << 4 | (ulong)g.Jacket << 16));
                }
            }

            return h;
        }

        /// <summary>"Guests    100 · 100 expected · 0 at the resort · 0 departed".</summary>
        public string SummaryLine() => string.Format(CultureInfo.InvariantCulture, "Guests    {0} · {1} expected · {2} at the resort · {3} departed",
            Count, CountIn(GuestState.Expected), Present, CountIn(GuestState.Departed));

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
