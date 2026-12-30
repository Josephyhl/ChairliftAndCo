using System;
using System.Collections.Generic;
using System.Globalization;
using ChairliftCo.Core.Guests;
using ChairliftCo.Core.Randomness;
using ChairliftCo.Core.Trails;

namespace ChairliftCo.Core.Routing
{
    /// <summary>Which runs each skill can ski and how much it likes each difficulty (Step 6.4, D64).</summary>
    public static class SkillComfort
    {
        /// <summary>The hardest difficulty a guest of <paramref name="skill"/> will ski: beginners green, intermediates blue, advanced black, experts anything.</summary>
        public static DifficultyLevel Hardest(GuestSkill skill) => skill switch
        {
            GuestSkill.Beginner => DifficultyLevel.Green,
            GuestSkill.Intermediate => DifficultyLevel.Blue,
            GuestSkill.Advanced => DifficultyLevel.Black,
            _ => DifficultyLevel.DoubleBlack,
        };

        public static bool CanSki(GuestSkill skill, DifficultyLevel level) => level <= Hardest(skill);

        // Rows: skill; columns: green, blue, black, double black. 0 where the skill will not ski it.
        static readonly double[,] Liking =
        {
            { 1.00, 0.00, 0.00, 0.00 }, // Beginner
            { 0.60, 1.00, 0.00, 0.00 }, // Intermediate
            { 0.30, 0.80, 1.00, 0.00 }, // Advanced
            { 0.15, 0.50, 0.90, 1.00 }, // Expert
        };

        /// <summary>0–1: how much a guest of <paramref name="skill"/> enjoys a run of <paramref name="level"/> (1 for its own level).</summary>
        public static double Preference(GuestSkill skill, DifficultyLevel level) => Liking[(int)skill, (int)level];
    }

    /// <summary>One way down from a decision point: the trail pieces skied, where it ends, and how hard it gets.</summary>
    public sealed class RunOption
    {
        internal RunOption(IReadOnlyList<ResortEdge> pieces, ResortNode destination, TrailNetwork trails)
        {
            Pieces = pieces;
            Destination = destination;
            var levels = new DifficultyLevel[pieces.Count];
            Levels = levels;
            var ids = new List<int>();
            for (int i = 0; i < pieces.Count; i++)
            {
                var p = pieces[i];
                Meters += p.LengthMeters;
                var trail = trails?.Find(p.TrailId);
                levels[i] = trail != null ? trail.Difficulty.Level : DifficultyLevel.Green;
                if (i == 0 || levels[i] > Hardest)
                {
                    Hardest = levels[i];
                    HardestTrailId = p.TrailId;
                }

                if (ids.Count == 0 || ids[ids.Count - 1] != p.TrailId) ids.Add(p.TrailId);
            }

            TrailIds = ids;
            HardestTrailName = trails?.Find(HardestTrailId)?.Name ?? BuiltTrail.ClearingName(HardestTrailId);
        }

        /// <summary>Trail edges in order, from the decision point to the destination.</summary>
        public IReadOnlyList<ResortEdge> Pieces { get; }

        /// <summary>Difficulty of each piece's trail.</summary>
        public IReadOnlyList<DifficultyLevel> Levels { get; }

        /// <summary>Where the descent ends: a lift's bottom station or the base.</summary>
        public ResortNode Destination { get; }

        public DifficultyLevel Hardest { get; }

        /// <summary>The first trail rated <see cref="Hardest"/>.</summary>
        public int HardestTrailId { get; }

        public string HardestTrailName { get; }

        /// <summary>The trails skied, in order (a trail entered twice, after a shortcut that rejoins it, appears twice).</summary>
        public IReadOnlyList<int> TrailIds { get; }

        public double Meters { get; }

        /// <summary>What the snow on it adds to its appeal, by <see cref="GuestSkill"/> (Step 10.4); null where all snow is alike.</summary>
        public double[] SnowAppeal { get; set; }

        /// <summary>"Ridgeline → Cascade → Pine Hollow to Lift 1 bottom station".</summary>
        public string Describe(TrailNetwork trails)
        {
            var names = new List<string>();
            foreach (int id in TrailIds) names.Add(trails?.Find(id)?.Name ?? BuiltTrail.ClearingName(id));
            return string.Join(" → ", names) + " to " + Destination.Name;
        }
    }

    /// <summary>Lists the ways down from a place (Step 6.4).</summary>
    public static class RunOptions
    {
        /// <summary>At most this many options are listed from one place (the rest are not considered).</summary>
        public const int MaxOptions = 256;

        /// <summary>At most this many trail pieces in one option.</summary>
        public const int MaxPieces = 64;

        /// <summary>
        /// Every way down from <paramref name="start"/> along trail edges the filter allows, each ending where the
        /// guest leaves the trails at a lift's bottom station or the base; ways into open terrain or a station
        /// site without a lift are not options. Runs that begin a few steps from a top station, at the top of another lift or on another trail, count as
        /// well, and so do those that end a few steps from a bottom station (D121). In a stable order (depth first, edges by index).
        /// </summary>
        public static List<RunOption> From(ResortGraph graph, ResortNode start, TrailNetwork trails, Func<ResortEdge, bool> allowed = null)
        {
            if (graph == null) throw new ArgumentNullException(nameof(graph));
            var options = new List<RunOption>();
            if (start == null) return options;
            var path = new List<ResortEdge>();
            var used = new HashSet<int>();
            Walk(graph, start, trails, allowed, path, used, options);
            if (start.Kind == ResortNodeKind.LiftTop)
                foreach (var e in graph.OutOf(start))
                    if (IsStepToRuns(e)) Walk(graph, e.To, trails, allowed, path, used, options);
            return options;
        }

        /// <summary>Whether guests who get off a lift go this way on foot to the start of a run.</summary>
        internal static bool IsStepToRuns(ResortEdge e) =>
            e.Kind == ResortEdgeKind.Walk && e.From.Kind == ResortNodeKind.LiftTop && (e.To.Kind == ResortNodeKind.LiftTop || e.To.Kind == ResortNodeKind.Junction);

        /// <summary>Whether guests who come down to a junction or another lift's top get to a lift's line this way on foot.</summary>
        internal static bool IsStepToLift(ResortEdge e) =>
            e.Kind == ResortEdgeKind.Walk && (e.From.Kind == ResortNodeKind.LiftTop || e.From.Kind == ResortNodeKind.Junction) && e.To.Kind == ResortNodeKind.LiftBottom;

        static void Walk(ResortGraph graph, ResortNode node, TrailNetwork trails, Func<ResortEdge, bool> allowed, List<ResortEdge> path, HashSet<int> used, List<RunOption> options)
        {
            foreach (var e in graph.OutOf(node))
            {
                if (options.Count >= MaxOptions) return;
                if (path.Count > 0 && IsStepToLift(e)) options.Add(new RunOption(path.ToArray(), e.To, trails));
                if (e.Kind != ResortEdgeKind.Trail || used.Contains(e.Index) || (allowed != null && !allowed(e))) continue;
                path.Add(e);
                used.Add(e.Index);
                if (e.To.Kind == ResortNodeKind.LiftBottom || e.To.Kind == ResortNodeKind.Base)
                    options.Add(new RunOption(path.ToArray(), e.To, trails));
                else if (path.Count < MaxPieces)
                    Walk(graph, e.To, trails, allowed, path, used, options);
                used.Remove(e.Index);
                path.RemoveAt(path.Count - 1);
            }
        }
    }

    /// <summary>How one option fared in a choice: rejected (and why) or scored.</summary>
    public sealed class RunOptionScore
    {
        internal RunOptionScore(RunOption option, string rejected, double preference, double novelty, double score)
        {
            Option = option;
            Rejected = rejected;
            Preference = preference;
            Novelty = novelty;
            Score = score;
        }

        public RunOption Option { get; }

        /// <summary>Why the guest would not take it ("too hard: black on Headwall"), or null when it was suitable.</summary>
        public string Rejected { get; }

        public bool Suitable => Rejected == null;

        /// <summary>0–1: length-weighted liking of the option's difficulties for the guest's skill.</summary>
        public double Preference { get; }

        /// <summary>0–1: share of the option's meters on trails the guest has not skied today.</summary>
        public double Novelty { get; }

        /// <summary>Preference + variety × novelty weight + a small seeded draw; the highest suitable score wins.</summary>
        public double Score { get; }
    }

    /// <summary>A guest's decision at a place: every option with its score or rejection, and the one taken.</summary>
    public sealed partial class RunChoice
    {
        internal RunChoice(int guestId, ResortNode from, IReadOnlyList<RunOptionScore> options, RunOptionScore chosen, bool forced)
        {
            GuestId = guestId;
            From = from;
            Options = options;
            Chosen = chosen;
            Forced = forced;
            foreach (var o in options) if (o.Suitable) SuitableCount++;
            RejectedCount = options.Count - SuitableCount;
        }

        public int GuestId { get; }

        /// <summary>The decision point (a lift's top station).</summary>
        public ResortNode From { get; }

        public IReadOnlyList<RunOptionScore> Options { get; }
        public RunOptionScore Chosen { get; }

        /// <summary>No option was suitable, so the guest took the easiest way down (a deduction for 6.7).</summary>
        public bool Forced { get; }

        /// <summary>How many of the options would have done.</summary>
        public int SuitableCount { get; private set; }

        /// <summary>How many were too hard.</summary>
        public int RejectedCount { get; private set; }

        /// <summary>"Ridgeline → Pine Hollow to Lift 1 bottom station (best of 12 suitable; 5 too hard)".</summary>
        public string Describe(TrailNetwork trails)
        {
            int suitable = SuitableCount, rejected = RejectedCount;
            return string.Format(CultureInfo.InvariantCulture, "{0} ({1}{2})", Chosen.Option.Describe(trails),
                Forced ? "forced: nothing suitable, easiest taken" : "best of " + suitable + " suitable",
                rejected > 0 && !Forced ? "; " + rejected + " too hard" : "");
        }
    }

    /// <summary>
    /// Picks a way down for a guest (Step 6.4, D64): options with a run harder than the guest's skill allows are
    /// rejected; the rest are scored by how much the guest likes their difficulties, how much of them is new
    /// today (weighted by the guest's variety) and a small seeded draw, so guests of one kind still spread out.
    /// When nothing is suitable the guest takes the easiest way down and the choice is marked forced.
    /// </summary>
    public static class RunChooser
    {
        /// <summary>Weight of novelty (times the guest's variety, 0–1) against preference (0–1).</summary>
        public const double NoveltyWeight = 0.6;

        /// <summary>However bad the snow, a way down keeps this much appeal: guests still ski it rather than stand about.</summary>
        public const double LeastAppeal = 0.05;

        /// <summary>Weight of the seeded draw (0–1) that spreads guests over similar options.</summary>
        public const double DrawWeight = 0.3;

        /// <summary>
        /// The choice of <paramref name="guest"/> at its <paramref name="decision"/>-th decision among
        /// <paramref name="options"/>, given what it skied today; null when there are no options.
        /// </summary>
        public static RunChoice Choose(Guest guest, IReadOnlyList<RunOption> options, int seed, int decision, ResortNode from = null)
        {
            if (guest == null) throw new ArgumentNullException(nameof(guest));
            if (options == null || options.Count == 0) return null;
            ulong item = ((ulong)(uint)guest.Id << 32) | (uint)decision;
            var random = DeterministicRandom.ForItem(seed, RandomStreams.GuestRoutes, item);
            var scores = new List<RunOptionScore>(options.Count);
            RunOptionScore best = null;
            foreach (var option in options)
            {
                double draw = random.NextDouble(); // drawn for every option, so the draws never depend on which are suitable
                string rejected = Rejection(guest, option);
                double appeal = Appeal(guest, option, out double preference, out double novelty);
                double score = appeal + DrawWeight * draw;
                var s = new RunOptionScore(option, rejected, preference, novelty, score);
                scores.Add(s);
                if (s.Suitable && (best == null || s.Score > best.Score)) best = s;
            }

            bool forced = best == null;
            if (forced)
            {
                // The easiest way down: the lowest hardest difficulty, then the fewest meters at it, then the shortest.
                foreach (var s in scores)
                    if (best == null || Easier(s.Option, best.Option)) best = s;
            }

            return new RunChoice(guest.Id, from ?? options[0].Pieces[0].From, scores, best, forced);
        }

        /// <summary>Why <paramref name="guest"/> would not take <paramref name="option"/> ("too hard: black on Headwall"), or null when it would.</summary>
        public static string Rejection(Guest guest, RunOption option) =>
            SkillComfort.CanSki(guest.Skill, option.Hardest) ? null : "too hard: " + Label(option.Hardest) + " on " + option.HardestTrailName;

        /// <summary>
        /// How much <paramref name="guest"/> wants <paramref name="option"/> without the draw: preference (length-weighted
        /// liking of its difficulties) + <see cref="NoveltyWeight"/> × variety × novelty (share of its meters on trails
        /// not skied today) + what its snow adds.
        /// </summary>
        public static double Appeal(Guest guest, RunOption option, out double preference, out double novelty)
        {
            if (guest == null) throw new ArgumentNullException(nameof(guest));
            if (option == null) throw new ArgumentNullException(nameof(option));
            var history = guest.History;
            double liked = 0.0, fresh = 0.0;
            for (int i = 0; i < option.Pieces.Count; i++)
            {
                double meters = option.Pieces[i].LengthMeters;
                liked += meters * SkillComfort.Preference(guest.Skill, option.Levels[i]);
                if (history.RunsOn(option.Pieces[i].TrailId) == 0) fresh += meters;
            }

            preference = option.Meters > 0.0 ? liked / option.Meters : 0.0;
            novelty = option.Meters > 0.0 ? fresh / option.Meters : 0.0;
            double appeal = preference + NoveltyWeight * guest.Variety * novelty;
            return option.SnowAppeal == null ? appeal : Math.Max(LeastAppeal, appeal + option.SnowAppeal[(int)guest.Skill]);
        }

        /// <summary>The easiest of <paramref name="options"/> (lowest hardest difficulty, then fewest meters at it, then shortest), or null.</summary>
        public static RunOption Easiest(IReadOnlyList<RunOption> options)
        {
            RunOption best = null;
            if (options == null) return null;
            foreach (var o in options)
                if (best == null || Easier(o, best)) best = o;
            return best;
        }

        public static string Label(DifficultyLevel level) => level switch
        {
            DifficultyLevel.Green => "green",
            DifficultyLevel.Blue => "blue",
            DifficultyLevel.Black => "black",
            _ => "double black",
        };

        static bool Easier(RunOption a, RunOption b)
        {
            if (a.Hardest != b.Hardest) return a.Hardest < b.Hardest;
            double atA = MetersAt(a, a.Hardest), atB = MetersAt(b, b.Hardest);
            if (atA != atB) return atA < atB;
            return a.Meters < b.Meters;
        }

        static double MetersAt(RunOption o, DifficultyLevel level)
        {
            double m = 0.0;
            for (int i = 0; i < o.Pieces.Count; i++)
                if (o.Levels[i] == level) m += o.Pieces[i].LengthMeters;
            return m;
        }
    }
}
