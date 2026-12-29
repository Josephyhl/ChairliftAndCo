using System;
using System.Collections.Generic;
using System.Linq;

namespace ChairliftCo.Core.Snow
{
    /// <summary>
    /// Everything about the mountain that cannot be worked out again: what a saved game (M12) has to keep of M10. Public fields of numbers, arrays and
    /// structs only, so that any serializer can write it. Trails, snowcats and guns are named by their stable ids. What follows from the settings, the
    /// map, the trails, the weather or the date is left out. See <see cref="MountainOperations.Capture"/> and <see cref="MountainOperations.Restore"/>.
    /// </summary>
    [Serializable]
    public sealed class MountainState
    {
        /// <summary>The time in hours since the midnight before operating day 1, and the full hours whose work is done.</summary>
        public double Hours;

        public int WorkedHours;
        public bool GuestsHere;

        /// <summary>Open ground: for each band of height from the lowest, its exposures from north to south.</summary>
        public SnowPack[] Ground;

        public TrailState[] Trails;
        public double MeltedCubicMeters, WornCubicMeters, FallenCubicMeters;

        // Snowmaking
        public int ReservoirLevel;
        public long DailyLimitDollars;
        public double WaterCubicMeters, SpentCents, MadeCubicMeters, UsedWaterCubicMeters;
        public SnowmakingLimit Limit;
        public TrailBill[] Unpaid;

        // Grooming
        public SnowcatState[] Fleet;

        /// <summary>The hour at which the snowcats with jobs went out; their ways follow from it.</summary>
        public double WentOutAt;

        public int[] LeftOver;
        public double LeftOverSquareMeters, GroomingOwedCents;
        public int GroomingOwedNights;

        /// <summary>The figures of the night, as in <see cref="NightLog"/>.</summary>
        public double SnowfallCm, NightWaterCubicMeters, NightGroomingCents;

        public int[] LimitedHours, Groomed, Lost, Gained;
        public TrailBill[] NightSnow;

        /// <summary>The snow of a trail and what the player wants for it; the arrays have an entry for each stretch from the top.</summary>
        [Serializable]
        public struct TrailState
        {
            public int TrailId;
            public SnowPack[] Snow;
            public int[] RunsWaiting;
            public double[] GroomedAt, Making;
            public bool[] GroomedTonight;
            public bool HasSnowToOpen;
            public TrailCare Care;
        }

        [Serializable]
        public struct TrailBill
        {
            public int TrailId;
            public SnowBill Bill;
        }

        [Serializable]
        public struct SnowcatState
        {
            public int Id;
            public GroomerKind Kind;
            public GroomingJob[] Jobs;
        }

        internal static TrailBill[] Of(IEnumerable<KeyValuePair<int, SnowBill>> bills) => bills.Select(b => new TrailBill { TrailId = b.Key, Bill = b.Value }).ToArray();
    }

    public sealed partial class MountainOperations
    {
        /// <summary>All of it as it is now; nothing in it changes with the mountain afterwards. Possible at any time, also in the night or with guests on the snow.</summary>
        public MountainState Capture()
        {
            var fleet = Grooming.Fleet;
            return new MountainState
            {
                Hours = Hours, WorkedHours = _worked, GuestsHere = GuestsHere,
                Ground = Snow.Table.Cast<SnowPack>().ToArray(),
                Trails = Snow.Trails.Select(t => new MountainState.TrailState
                {
                    TrailId = t.Trail.Id, Snow = (SnowPack[])t.Packs.Clone(), RunsWaiting = (int[])t.Runs.Clone(), GroomedAt = (double[])t.GroomedAt.Clone(), Making = (double[])t.Making.Clone(),
                    GroomedTonight = (bool[])t.Groomed.Clone(), HasSnowToOpen = t.HasSnowToOpen, Care = t.Care.Copy(),
                }).ToArray(),
                MeltedCubicMeters = Snow.MeltedCubicMeters, WornCubicMeters = Snow.WornCubicMeters, FallenCubicMeters = Snow.FallenCubicMeters,
                ReservoirLevel = Snowmaking.ReservoirLevel, DailyLimitDollars = Snowmaking.DailyLimitDollars, WaterCubicMeters = Snowmaking.WaterCubicMeters, SpentCents = Snowmaking.SpentCents,
                MadeCubicMeters = Snowmaking.MadeCubicMeters, UsedWaterCubicMeters = Snowmaking.UsedWaterCubicMeters, Limit = Snowmaking.Limit, Unpaid = MountainState.Of(Snowmaking.Bills),
                Fleet = fleet.Select(cat => new MountainState.SnowcatState { Id = cat.Id, Kind = cat.Kind, Jobs = cat.Jobs.ToArray() }).ToArray(),
                WentOutAt = fleet.FirstOrDefault(cat => cat.Route != null)?.Route.StartsAt ?? 0.0,
                LeftOver = Grooming.LeftOver.ToArray(), LeftOverSquareMeters = Grooming.LeftOverSquareMeters, GroomingOwedCents = Grooming.Owed.Cents, GroomingOwedNights = Grooming.Owed.Nights,
                SnowfallCm = Night.SnowfallCm, NightWaterCubicMeters = Night.WaterCubicMeters, NightGroomingCents = Night.GroomingCents, LimitedHours = (int[])Night.LimitedHours.Clone(),
                Groomed = Night.Groomed.ToArray(), Lost = Night.Lost.ToArray(), Gained = Night.Gained.ToArray(), NightSnow = MountainState.Of(Night.Snow),
            };
        }

        /// <summary>
        /// Puts the mountain back to a captured state, in place of <see cref="StartSeason"/>. The map, the settings and the trails (with their ids) have to be
        /// those of that time. A trail the state does not know keeps the natural snow of its ground.
        /// </summary>
        public void Restore(MountainState state)
        {
            if (state == null) throw new ArgumentNullException(nameof(state));
            if (state.Ground.Length != Snow.Table.Length) throw new ArgumentException("The snow belongs to another mountain.");
            (Hours, _worked, GuestsHere) = (state.Hours, state.WorkedHours, state.GuestsHere);
            Snow.Follow(_trails.Trails);
            int row = Snow.Table.GetLength(1);
            for (int i = 0; i < state.Ground.Length; i++) Snow.Table[i / row, i % row] = state.Ground[i];
            foreach (var saved in state.Trails)
            {
                var trail = Snow.Of(saved.TrailId);
                if (trail == null) continue;
                if (saved.Snow.Length != trail.Packs.Length) throw new ArgumentException("Trail " + saved.TrailId + " is not the one this snow lay on.");
                saved.Snow.CopyTo(trail.Packs, 0);
                saved.RunsWaiting.CopyTo(trail.Runs, 0);
                saved.GroomedAt.CopyTo(trail.GroomedAt, 0);
                saved.Making.CopyTo(trail.Making, 0);
                saved.GroomedTonight.CopyTo(trail.Groomed, 0);
                trail.HasSnowToOpen = saved.HasSnowToOpen;
                trail.Care = saved.Care.Copy();
            }

            (Snow.MeltedCubicMeters, Snow.WornCubicMeters, Snow.FallenCubicMeters) = (state.MeltedCubicMeters, state.WornCubicMeters, state.FallenCubicMeters);
            Snowmaking.Restore(state);
            Grooming.Restore(state);
            Grooming.Route(state.WentOutAt, _graph(), _trails, _garage);
            Night = new NightLog
            {
                SnowfallCm = state.SnowfallCm, WaterCubicMeters = state.NightWaterCubicMeters, GroomingCents = state.NightGroomingCents, LimitedHours = (int[])state.LimitedHours.Clone(),
                Groomed = state.Groomed.ToList(), Lost = state.Lost.ToList(), Gained = state.Gained.ToList(),
            };
            foreach (var bill in state.NightSnow) Night.Snow[bill.TrailId] = bill.Bill;
            Snow.Touch();
        }
    }
}
