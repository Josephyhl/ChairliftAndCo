using System;
using System.Collections.Generic;

namespace ChairliftCo.Core.Guests
{
    /// <summary>Tuning for <see cref="GuestSpacing"/> (Step 5.6).</summary>
    public sealed class GuestSpacingSettings
    {
        /// <summary>Distance kept to the guest ahead, center to center (a figure with skis is about 1.7 m long).</summary>
        public double MinGapMeters { get; set; } = 3.0;

        /// <summary>Guests whose lines pass closer than this sideways are in each other's way; farther apart they ski past.</summary>
        public double ClearanceMeters { get; set; } = 2.0;

        /// <summary>Time gap kept behind a guest ahead: a follower closes the extra distance over this long.</summary>
        public double HeadwaySeconds { get; set; } = 1.2;

        /// <summary>Slowest a guest is held while giving way: nobody ever stops, so a queue always drains.</summary>
        public double FloorMetersPerSecond { get; set; } = 1.0;

        /// <summary>Farthest ahead a guest looks; also the size of the grid cells used to find neighbors.</summary>
        public double MaxLookaheadMeters { get; set; } = 24.0;

        /// <summary>A guest held behind one slower than it wants to go by more than this steps aside to pass.</summary>
        public double PassMarginMetersPerSecond { get; set; } = 0.5;

        /// <summary>How quickly a guest steps aside to pass (sideways m/s).</summary>
        public double SideStepMetersPerSecond { get; set; } = 1.2;

        /// <summary>How quickly it drifts back to its own line once clear (sideways m/s).</summary>
        public double ReturnMetersPerSecond { get; set; } = 0.4;

        public void Validate()
        {
            if (!(MinGapMeters > 0.0) || double.IsInfinity(MinGapMeters)) throw new ArgumentException("Minimum gap must be positive.");
            if (!(ClearanceMeters > 0.0) || double.IsInfinity(ClearanceMeters)) throw new ArgumentException("Clearance must be positive.");
            if (!(HeadwaySeconds > 0.0) || double.IsInfinity(HeadwaySeconds)) throw new ArgumentException("Headway must be positive.");
            if (!(FloorMetersPerSecond > 0.0) || double.IsInfinity(FloorMetersPerSecond)) throw new ArgumentException("Floor speed must be positive.");
            if (!(MaxLookaheadMeters > MinGapMeters) || double.IsInfinity(MaxLookaheadMeters)) throw new ArgumentException("Lookahead must exceed the minimum gap.");
            if (!(PassMarginMetersPerSecond >= 0.0) || double.IsInfinity(PassMarginMetersPerSecond)) throw new ArgumentException("Pass margin must not be negative.");
            if (!(SideStepMetersPerSecond > 0.0) || double.IsInfinity(SideStepMetersPerSecond)) throw new ArgumentException("Side step must be positive.");
            if (!(ReturnMetersPerSecond > 0.0) || double.IsInfinity(ReturnMetersPerSecond)) throw new ArgumentException("Return speed must be positive.");
        }
    }

    /// <summary>
    /// One guest as spacing sees it: where it is on the map, which way it skis (unit vector), how fast it goes
    /// and would like to go, and how far right (+) or left (−) of its route's centerline it is.
    /// </summary>
    public struct SpacingAgent
    {
        public int Id;
        public double East, North;
        public double DirectionEast, DirectionNorth;
        public double Speed;
        public double DesiredSpeed;
        public double OffsetMeters;
    }

    /// <summary>
    /// Local spacing between guests (Step 5.6). Works on map positions, not routes, so guests on different
    /// trails that meet at a merge (or share any snow) keep apart too. A guest is in the way of another when it
    /// is ahead along that guest's direction of travel, within its lookahead (minimum gap + speed × headway,
    /// at most <see cref="GuestSpacingSettings.MaxLookaheadMeters"/>) and closer than the clearance sideways.
    /// The follower's speed is then held to the leader's speed plus the spare distance over the headway, so it
    /// settles at the minimum gap behind and never runs through. When two guests are each in the other's way
    /// (converging at a merge), only the one further behind gives way (ties: the higher id), so they never
    /// hold each other up. Nobody is held below the floor speed, so a queue at a merge always drains. A guest
    /// held behind one slower than it would like to go steps aside, away from that guest (toward the middle of
    /// the trail when exactly behind), until it has the clearance to pass; guests whose turns carry them apart
    /// ski past anyway. Limits are computed from the state at the start of the tick, so they do not depend on
    /// the order guests are processed in.
    /// </summary>
    public sealed class GuestSpacing
    {
        readonly Dictionary<long, List<int>> _cells = new Dictionary<long, List<int>>();
        readonly List<List<int>> _spare = new List<List<int>>();

        public GuestSpacing(GuestSpacingSettings settings = null)
        {
            Settings = settings ?? new GuestSpacingSettings();
            Settings.Validate();
        }

        public GuestSpacingSettings Settings { get; }

        /// <summary>How far ahead a guest at <paramref name="speed"/> looks.</summary>
        public double LookaheadMeters(double speed) => Math.Min(Settings.MaxLookaheadMeters, Settings.MinGapMeters + Math.Max(0.0, speed) * Settings.HeadwaySeconds);

        /// <summary>
        /// Fills <paramref name="limits"/> (one per agent) with the fastest each guest may go this tick to keep its
        /// spacing, or positive infinity when nobody is in its way; and, if given, <paramref name="passSides"/> with
        /// the side each should step to in order to pass (+1 right, −1 left, 0 none).
        /// </summary>
        public void Limits(IReadOnlyList<SpacingAgent> agents, double[] limits, int[] passSides = null)
        {
            if (agents == null) throw new ArgumentNullException(nameof(agents));
            if (limits == null || limits.Length < agents.Count) throw new ArgumentException("Need one limit per agent.", nameof(limits));
            if (passSides != null && passSides.Length < agents.Count) throw new ArgumentException("Need one side per agent.", nameof(passSides));
            for (int i = 0; i < agents.Count; i++)
            {
                limits[i] = double.PositiveInfinity;
                if (passSides != null) passSides[i] = 0;
            }

            if (agents.Count < 2) return;

            double cell = Settings.MaxLookaheadMeters;
            Recycle();
            for (int i = 0; i < agents.Count; i++)
            {
                long key = Key(Cell(agents[i].East, cell), Cell(agents[i].North, cell));
                if (!_cells.TryGetValue(key, out var list))
                {
                    list = Rent();
                    _cells[key] = list;
                }

                list.Add(i);
            }

            double clearance = Settings.ClearanceMeters;
            for (int i = 0; i < agents.Count; i++)
            {
                var a = agents[i];
                double look = LookaheadMeters(a.Speed);
                int binding = -1;
                double bindingRight = 0.0;
                long cx = Cell(a.East, cell), cy = Cell(a.North, cell);
                for (long x = cx - 1; x <= cx + 1; x++)
                for (long y = cy - 1; y <= cy + 1; y++)
                {
                    if (!_cells.TryGetValue(Key(x, y), out var list)) continue;
                    foreach (int j in list)
                    {
                        if (j == i) continue;
                        var b = agents[j];
                        double dx = b.East - a.East, dn = b.North - a.North;
                        double ahead = dx * a.DirectionEast + dn * a.DirectionNorth;
                        if (!(ahead > 0.0) || ahead > look) continue;
                        double right = dx * a.DirectionNorth - dn * a.DirectionEast; // b's distance to a's right
                        double side = Math.Abs(right);
                        if (side >= clearance) continue;

                        // Each in the other's way: only the one further behind gives way.
                        double back = -dx * b.DirectionEast - dn * b.DirectionNorth;
                        if (back > 0.0 && Math.Abs(dx * b.DirectionNorth - dn * b.DirectionEast) < clearance && back <= LookaheadMeters(b.Speed))
                        {
                            bool yields = ahead > back || (ahead == back && a.Id > b.Id);
                            if (!yields) continue;
                        }

                        double limit = b.Speed + (ahead - Settings.MinGapMeters) / Settings.HeadwaySeconds;
                        limit = Math.Max(Settings.FloorMetersPerSecond, limit);
                        if (limit < limits[i])
                        {
                            limits[i] = limit;
                            binding = j;
                            bindingRight = right;
                        }
                    }
                }

                // Held behind someone slower than it would like to go: step away from them to pass.
                if (passSides != null && binding >= 0 && agents[binding].Speed < a.DesiredSpeed - Settings.PassMarginMetersPerSecond)
                    passSides[i] = bindingRight > 0.0 ? -1 : bindingRight < 0.0 ? 1 : a.OffsetMeters > 0.0 ? -1 : 1;
            }
        }

        static long Cell(double v, double size) => (long)Math.Floor(v / size);

        static long Key(long x, long y) => (x << 32) ^ (y & 0xFFFFFFFFL);

        List<int> Rent()
        {
            if (_spare.Count == 0) return new List<int>(8);
            var list = _spare[_spare.Count - 1];
            _spare.RemoveAt(_spare.Count - 1);
            return list;
        }

        void Recycle()
        {
            foreach (var list in _cells.Values)
            {
                list.Clear();
                _spare.Add(list);
            }

            _cells.Clear();
        }
    }
}
