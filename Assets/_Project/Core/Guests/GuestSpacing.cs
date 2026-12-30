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

        /// <summary>Farthest ahead a guest looks.</summary>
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
        // Scratch space, one entry per agent, reused every tick.
        double[] _north = new double[0]; // sorted
        double[] _east = new double[0];  // of each sorted entry
        int[] _order = new int[0];       // the agent each sorted entry belongs to
        int _sorted;                     // how many it was sorted for last
        bool[] _company = new bool[0];
        int[] _binding = new int[0];     // whom it is held behind (−1 nobody)
        double[] _bindingRight = new double[0];
        readonly List<int> _pairs = new List<int>(); // two agents close enough to matter to each other, i then j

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
            var all = new SpacingAgent[agents.Count];
            for (int i = 0; i < all.Length; i++) all[i] = agents[i];
            Place(all, all.Length);
            Hold(all, all.Length, limits, passSides);
        }

        /// <summary>Finds every pair of guests close enough to matter to each other, whichever way they ski: sorted by north, so nobody is compared with the whole mountain.</summary>
        internal void Place(SpacingAgent[] agents, int count)
        {
            if (_order.Length < count)
            {
                int size = Math.Max(count, 2 * _order.Length);
                _north = new double[size];
                _east = new double[size];
                _order = new int[size];
                _company = new bool[size];
                _binding = new int[size];
                _sorted = 0;
                _bindingRight = new double[size];
            }

            Array.Clear(_company, 0, count);
            Sort(agents, count);
            for (int p = 0; p < count; p++) _east[p] = agents[_order[p]].East;
            _pairs.Clear();
            double reach = Settings.MaxLookaheadMeters + Settings.ClearanceMeters;
            for (int p = 0; p < count; p++)
            {
                int i = _order[p];
                double north = _north[p], east = _east[p];
                for (int q = p + 1; q < count; q++)
                {
                    double dn = _north[q] - north;
                    if (dn > reach) break;
                    double dx = _east[q] - east;
                    if (dx * dx + dn * dn > reach * reach) continue;
                    int j = _order[q];
                    _company[i] = _company[j] = true;
                    _pairs.Add(i);
                    _pairs.Add(j);
                }
            }
        }

        /// <summary>
        /// Sorts by north. As long as the same guests ski, they hardly change places in a tick, so the last order is put right one step at a
        /// time (Step 13.6); when it is too far off, all is sorted anew. The order of equals does not matter: see <see cref="ComesFirst"/>.
        /// </summary>
        void Sort(SpacingAgent[] agents, int count)
        {
            if (count == _sorted)
            {
                int left = 4 * count; // steps
                int p = 0;
                for (; p < count && left > 0; p++)
                {
                    int agent = _order[p];
                    double north = agents[agent].North;
                    int q = p;
                    for (; q > 0 && _north[q - 1] > north; q--, left--)
                    {
                        _north[q] = _north[q - 1];
                        _order[q] = _order[q - 1];
                    }

                    _north[q] = north;
                    _order[q] = agent;
                }

                if (p == count) return;
            }

            for (int i = 0; i < count; i++)
            {
                _north[i] = agents[i].North;
                _order[i] = i;
            }

            Array.Sort(_north, _order, 0, count);
            _sorted = count;
        }

        /// <summary>Whether anyone is close enough to placed guest <paramref name="i"/> to matter; if not, which way it skis makes no difference.</summary>
        internal bool HasCompany(int i) => _company[i];

        /// <summary><see cref="Limits"/> for guests already placed; <paramref name="limits"/> and <paramref name="passSides"/> start clear.</summary>
        internal void Hold(SpacingAgent[] agents, int count, double[] limits, int[] passSides)
        {
            for (int i = 0; i < count; i++) _binding[i] = -1;
            for (int p = 0; p < _pairs.Count; p += 2)
            {
                int i = _pairs[p], j = _pairs[p + 1];
                Consider(agents[i], i, agents[j], j, agents, limits);
                Consider(agents[j], j, agents[i], i, agents, limits);
            }

            if (passSides == null) return;
            for (int i = 0; i < count; i++)
            {
                // Held behind someone slower than it would like to go: step away from them to pass.
                int binding = _binding[i];
                if (binding < 0) continue;
                ref readonly var a = ref agents[i];
                double right = _bindingRight[i];
                if (agents[binding].Speed < a.DesiredSpeed - Settings.PassMarginMetersPerSecond)
                    passSides[i] = right > 0.0 ? -1 : right < 0.0 ? 1 : a.OffsetMeters > 0.0 ? -1 : 1;
            }
        }

        /// <summary>Holds <paramref name="a"/> (agent i) back if <paramref name="b"/> (agent j) is in its way.</summary>
        void Consider(in SpacingAgent a, int i, in SpacingAgent b, int j, SpacingAgent[] agents, double[] limits)
        {
            double clearance = Settings.ClearanceMeters;
            double dx = b.East - a.East, dn = b.North - a.North;
            double ahead = dx * a.DirectionEast + dn * a.DirectionNorth;
            if (!(ahead > 0.0) || ahead > LookaheadMeters(a.Speed)) return;
            double right = dx * a.DirectionNorth - dn * a.DirectionEast; // b's distance to a's right
            if (Math.Abs(right) >= clearance) return;

            // Each in the other's way: only the one further behind gives way.
            double back = -dx * b.DirectionEast - dn * b.DirectionNorth;
            if (back > 0.0 && Math.Abs(dx * b.DirectionNorth - dn * b.DirectionEast) < clearance && back <= LookaheadMeters(b.Speed))
            {
                bool yields = ahead > back || (ahead == back && a.Id > b.Id);
                if (!yields) return;
            }

            double limit = b.Speed + (ahead - Settings.MinGapMeters) / Settings.HeadwaySeconds;
            limit = Math.Max(Settings.FloorMetersPerSecond, limit);
            if (limit > limits[i] || double.IsPositiveInfinity(limit)) return;
            // Several hold it equally (at the floor speed, say): always the same one of them, so the side it passes on does not flicker.
            if (limit == limits[i] && _binding[i] >= 0 && !ComesFirst(b, j, agents[_binding[i]], _binding[i])) return;
            limits[i] = limit;
            _binding[i] = j;
            _bindingRight[i] = right;
        }

        bool ComesFirst(in SpacingAgent a, int i, in SpacingAgent b, int j)
        {
            double size = Settings.MaxLookaheadMeters;
            int east = Math.Floor(a.East / size).CompareTo(Math.Floor(b.East / size));
            if (east != 0) return east < 0;
            int north = Math.Floor(a.North / size).CompareTo(Math.Floor(b.North / size));
            return north != 0 ? north < 0 : i < j;
        }
    }
}
