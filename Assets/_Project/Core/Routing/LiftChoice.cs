using System;
using System.Collections.Generic;
using System.Globalization;
using ChairliftCo.Core.Guests;
using ChairliftCo.Core.Randomness;
using ChairliftCo.Core.Trails;

namespace ChairliftCo.Core.Routing
{
    /// <summary>Expected waits at a lift's boarding queue (Step 6.5, D65).</summary>
    public static class LiftWaits
    {
        /// <summary>
        /// Seconds a guest who joins the queue <paramref name="arriveInSeconds"/> from now waits there before boarding, with
        /// <paramref name="ahead"/> guests in front of it (in the queue now or arriving first), chairs of
        /// <paramref name="seats"/> seats passing the load point every <paramref name="dispatchSeconds"/> and every seat
        /// filled while anyone waits: standing in line now, the guest would board the (⌊ahead / seats⌋ + 1)-th chair,
        /// the first passing half a headway away on average; chairs passing while the guest is on the way take those in
        /// front. Never less than half a headway.
        /// </summary>
        public static double Seconds(int ahead, int seats, double dispatchSeconds, double arriveInSeconds = 0.0)
        {
            if (seats <= 0) throw new ArgumentOutOfRangeException(nameof(seats), seats, "A chair has at least one seat.");
            if (!(dispatchSeconds > 0.0) || double.IsInfinity(dispatchSeconds))
                throw new ArgumentOutOfRangeException(nameof(dispatchSeconds), dispatchSeconds, "Must be positive and finite.");
            double board = (Math.Max(0, ahead) / seats + 0.5) * dispatchSeconds;
            return Math.Max(0.5 * dispatchSeconds, board - Math.Max(0.0, arriveInSeconds));
        }

        /// <summary>"~5 s", "~45 s", "~3 min", "~1 h 05 min".</summary>
        public static string Label(double seconds)
        {
            if (double.IsInfinity(seconds) || double.IsNaN(seconds)) return "—";
            if (seconds < 90.0) return string.Format(CultureInfo.InvariantCulture, "~{0:0} s", seconds);
            double minutes = Math.Round(seconds / 60.0);
            if (minutes < 60.0) return string.Format(CultureInfo.InvariantCulture, "~{0:0} min", minutes);
            return string.Format(CultureInfo.InvariantCulture, "~{0:0} h {1:00} min", Math.Floor(minutes / 60.0), minutes % 60.0);
        }
    }

    /// <summary>
    /// A lift a guest could queue for next (Step 6.5): how the guest gets there (on foot, and since 6.5a along
    /// connector trails), whether it is boarding, how many are in line and on their way, how fast it boards, how long
    /// the ride takes and the ways down from its top.
    /// </summary>
    public sealed class LiftCandidate
    {
        /// <param name="walkMeters">Meters on foot to its queue (0: the guest is there, or is dropped off there).</param>
        /// <param name="heading">Guests on their way to its queue who will join before this guest gets there.</param>
        /// <param name="rideSeconds">Load to unload.</param>
        /// <param name="path">The walk and trail edges there, when known.</param>
        /// <param name="skiSeconds">Seconds skiing connector trails on the way.</param>
        /// <param name="approachNote">How the guest gets there ("walk 158 m, ski Express Link 125 m"), or null.</param>
        public LiftCandidate(int liftId, string name, double walkMeters, bool open, int queued, int heading, int seatsPerChair, double dispatchSeconds,
            double rideSeconds, IReadOnlyList<RunOption> waysDown, ResortPath path = null, double skiSeconds = 0.0, string approachNote = null)
        {
            if (!(skiSeconds >= 0.0) || double.IsInfinity(skiSeconds)) throw new ArgumentOutOfRangeException(nameof(skiSeconds), skiSeconds, "Must be finite and not negative.");
            if (!(walkMeters >= 0.0) || double.IsInfinity(walkMeters)) throw new ArgumentOutOfRangeException(nameof(walkMeters), walkMeters, "Must be finite and not negative.");
            if (seatsPerChair <= 0) throw new ArgumentOutOfRangeException(nameof(seatsPerChair), seatsPerChair, "A chair has at least one seat.");
            if (!(dispatchSeconds > 0.0) || double.IsInfinity(dispatchSeconds)) throw new ArgumentOutOfRangeException(nameof(dispatchSeconds), dispatchSeconds, "Must be positive and finite.");
            if (!(rideSeconds >= 0.0) || double.IsInfinity(rideSeconds)) throw new ArgumentOutOfRangeException(nameof(rideSeconds), rideSeconds, "Must be finite and not negative.");
            LiftId = liftId;
            Name = name ?? "Lift " + liftId;
            WalkMeters = walkMeters;
            Open = open;
            Queued = Math.Max(0, queued);
            Heading = Math.Max(0, heading);
            SeatsPerChair = seatsPerChair;
            DispatchSeconds = dispatchSeconds;
            RideSeconds = rideSeconds;
            WaysDown = waysDown ?? Array.Empty<RunOption>();
            Path = path;
            SkiSeconds = skiSeconds;
            ApproachNote = approachNote;
        }

        public int LiftId { get; }
        public string Name { get; }
        public double WalkMeters { get; }
        public bool Open { get; }
        public int Queued { get; }
        public int Heading { get; }
        public int SeatsPerChair { get; }
        public double DispatchSeconds { get; }
        public double RideSeconds { get; }
        public IReadOnlyList<RunOption> WaysDown { get; }

        /// <summary>The walk and trail edges to its queue, or null (there already, dropped off, or not given).</summary>
        public ResortPath Path { get; }

        public double SkiSeconds { get; }
        public string ApproachNote { get; }

        /// <summary>Seconds on foot at <see cref="LiftChooser.WalkMetersPerSecond"/>.</summary>
        public double WalkSeconds => WalkMeters / LiftChooser.WalkMetersPerSecond;

        /// <summary>Seconds to get to its queue: on foot plus along connectors.</summary>
        public double ApproachSeconds => WalkSeconds + SkiSeconds;

        /// <summary>Expected wait once there (<see cref="LiftWaits.Seconds"/>), or infinity while it is not boarding.</summary>
        public double WaitSeconds => Open ? LiftWaits.Seconds(Queued + Heading, SeatsPerChair, DispatchSeconds, ApproachSeconds) : double.PositiveInfinity;
    }

    /// <summary>How one lift fared in a guest's lift choice: rejected (and why) or scored.</summary>
    public sealed class LiftOptionScore
    {
        internal LiftOptionScore(LiftCandidate candidate, string rejected, bool tooLong, RunOption bestWayDown, double appeal, double cycleSeconds, double rate, double score,
            double liftNovelty = 1.0, bool beginnerLift = false)
        {
            Candidate = candidate;
            Rejected = rejected;
            TooLong = tooLong;
            BestWayDown = bestWayDown;
            Appeal = appeal;
            CycleSeconds = cycleSeconds;
            Rate = rate;
            Score = score;
            LiftNovelty = liftNovelty;
            BeginnerLift = beginnerLift;
        }

        public LiftCandidate Candidate { get; }

        /// <summary>Why the guest would not queue there ("closed", "nothing suitable from the top: …", "too long: …"), or null.</summary>
        public string Rejected { get; }

        public bool Suitable => Rejected == null;

        /// <summary>Rejected only because the expected wait is beyond the guest's patience (it may still be taken when every line is).</summary>
        public bool TooLong { get; }

        /// <summary>The way down from its top the guest can ski that gives the best <see cref="Rate"/>, or null.</summary>
        public RunOption BestWayDown { get; }

        /// <summary>Appeal of <see cref="BestWayDown"/> (<see cref="RunChooser.Appeal"/>: difficulty liking and novelty).</summary>
        public double Appeal { get; }

        /// <summary>Getting there + wait + ride + the descent of <see cref="BestWayDown"/> at the guest's planning speed, seconds.</summary>
        public double CycleSeconds { get; }

        /// <summary>Appeal × meters of <see cref="BestWayDown"/> / <see cref="CycleSeconds"/>: enjoyed meters per second of the round.</summary>
        public double Rate { get; }

        /// <summary>
        /// <see cref="Rate"/> × (1 + lift variety weight × the guest's variety × <see cref="LiftNovelty"/>) × (1 + draw
        /// weight × a seeded draw); the highest wins.
        /// </summary>
        public double Score { get; }

        /// <summary>How new this lift is to the guest today (<see cref="LiftChooser.LiftNovelty"/>: 1 not yet chosen, 0 the only one chosen).</summary>
        public double LiftNovelty { get; }

        /// <summary>Every way down from the top is green: a beginner lift, left to beginners while another lift suits the guest (Step 6.5b).</summary>
        public bool BeginnerLift { get; }

        /// <summary>Getting there plus expected wait, seconds.</summary>
        public double TimeSeconds => Candidate.ApproachSeconds + Candidate.WaitSeconds;
    }

    /// <summary>A guest's choice of the lift to queue for next: every lift with its score or rejection, and the one taken.</summary>
    public sealed class LiftChoice
    {
        internal LiftChoice(int guestId, ResortNode from, IReadOnlyList<LiftOptionScore> options, LiftOptionScore chosen)
        {
            GuestId = guestId;
            From = from;
            Options = options;
            Chosen = chosen;
        }

        public int GuestId { get; }

        /// <summary>Where the guest decided (the base or a lift's bottom station), or null for a drop-off arrival.</summary>
        public ResortNode From { get; }

        public IReadOnlyList<LiftOptionScore> Options { get; }

        /// <summary>The lift taken, or null when no lift has a way down the guest can ski (it has nowhere to go).</summary>
        public LiftOptionScore Chosen { get; }

        /// <summary>Every line the guest could ski from was beyond its patience, so it took the best of them anyway (a deduction for 6.7).</summary>
        public bool Impatient => Chosen != null && Chosen.TooLong;

        /// <summary>The guest walks away from the lift it stood at to queue elsewhere.</summary>
        public bool LeftTheLiftHere
        {
            get
            {
                if (Chosen == null || From == null || From.Kind != ResortNodeKind.LiftBottom) return false;
                return Chosen.Candidate.LiftId != From.LiftId;
            }
        }

        /// <summary>The option for the lift at the decision point, or null (at the base, or that lift is not listed).</summary>
        public LiftOptionScore Here
        {
            get
            {
                if (From == null || From.Kind != ResortNodeKind.LiftBottom) return null;
                foreach (var o in Options)
                    if (o.Candidate.LiftId == From.LiftId) return o;
                return null;
            }
        }

        public int SuitableCount
        {
            get
            {
                int n = 0;
                foreach (var o in Options) if (o.Suitable) n++;
                return n;
            }
        }

        /// <summary>
        /// "Lift 2: walk 211 m · ~3 s wait · 1850 m run (best of 4 lifts; here ~6 min)", "Lift 1: here · ~45 s wait ·
        /// 600 m run (best of 2 lifts)" or "nowhere to go: Lift 1 closed; Lift 2 nothing suitable from the top: black on Headwall".
        /// </summary>
        public string Describe()
        {
            if (Chosen == null)
            {
                var why = new List<string>();
                foreach (var o in Options) why.Add(o.Candidate.Name + " " + o.Rejected);
                return why.Count == 0 ? "nowhere to go: no lift within walking distance" : "nowhere to go: " + string.Join("; ", why);
            }

            var c = Chosen.Candidate;
            string where = c.ApproachNote ?? (c.WalkMeters >= 0.5
                ? string.Format(CultureInfo.InvariantCulture, "walk {0:0} m", c.WalkMeters)
                : From != null && From.Kind == ResortNodeKind.LiftBottom ? "here" : "dropped off");
            string line = string.Format(CultureInfo.InvariantCulture, "{0}: {1} · {2} wait · {3:0} m run", c.Name, where, LiftWaits.Label(c.WaitSeconds), Chosen.BestWayDown.Meters);
            int suitable = SuitableCount;
            string also = Impatient ? "every line beyond its patience" : "best of " + suitable + " lift" + (suitable == 1 ? "" : "s");
            var here = Here;
            if (here != null && !ReferenceEquals(here, Chosen))
                also += "; here " + (here.Suitable || here.TooLong ? LiftWaits.Label(here.Candidate.WaitSeconds) : here.Rejected);
            return line + " (" + also + ")";
        }
    }

    /// <summary>
    /// Picks the lift a guest queues for next (Step 6.5, D65), at the base or where a descent ends. Lifts that are not
    /// boarding or have no way down the guest can ski are rejected, and so are lines longer than the guest's patience
    /// unless every line is. The rest are compared by how much skiing a round gives for the time it takes: for each
    /// way down from the top the guest can ski, appeal (<see cref="RunChooser.Appeal"/>: difficulty liking and novelty)
    /// × its meters, over walk + expected wait + ride + the descent itself; the best way down sets the lift's rate,
    /// raised for lifts the guest has not ridden much today by as much as it likes variety, and a small seeded draw.
    /// So a guest walks from a crowded lift to an empty one nearby, walks further for a long run on a fast lift, and
    /// leaves a lift whose runs it has skied for one with new runs, when the walk is worth it; with no lines anywhere,
    /// guests who like variety still go round the lifts (Step 6.5b), and guests above beginner leave lifts with only
    /// green runs to beginners while another lift suits them.
    /// </summary>
    public static class LiftChooser
    {
        /// <summary>Walking speed in ski boots, meters per second.</summary>
        public const double WalkMetersPerSecond = 1.3;

        /// <summary>Guests plan a descent at this share of their skill's fastest speed (<see cref="GuestSpeedSettings"/>).</summary>
        public const double PlanningSpeedShare = 0.6;

        /// <summary>
        /// Weight of the seeded draw (0–1), as a share of the rate, that spreads guests over lifts about as good; small,
        /// because waits already spread them (a crowded lift rates worse), so a short line is rarely left for a walk.
        /// </summary>
        public const double DrawWeight = 0.1;

        /// <summary>
        /// Pull of lifts new to the guest today (Step 6.5b): the score is raised by this × the guest's variety (6.1) ×
        /// <see cref="LiftNovelty"/>, so a guest who likes variety (up to 1) rates a lift it has not ridden today up
        /// to 2.5 times one it has ridden every time, and a loyal guest (near 0) keeps to its best lift. Without it
        /// every guest would keep taking the same best lift while lines are short.
        /// </summary>
        public const double LiftVarietyWeight = 1.5;

        /// <summary>1 − the share of the guest's lift choices today that took <paramref name="liftId"/> (1 before the first).</summary>
        public static double LiftNovelty(Guest guest, int liftId)
        {
            var history = guest?.History;
            if (history == null || history.LiftChoices == 0) return 1.0;
            return 1.0 - (double)history.ChoicesOf(liftId) / history.LiftChoices;
        }

        /// <summary>Why a guest above beginner passes a lift whose every way down is green while another lift suits it.</summary>
        public const string BeginnerLiftReason = "a beginner lift (green runs only)";

        /// <summary>True when the lift has ways down and every one is green.</summary>
        public static bool IsBeginnerLift(IReadOnlyList<RunOption> waysDown)
        {
            if (waysDown == null || waysDown.Count == 0) return false;
            foreach (var way in waysDown)
                if (way.Hardest != DifficultyLevel.Green) return false;
            return true;
        }

        static readonly GuestSpeedSettings Speeds = new GuestSpeedSettings();

        /// <summary>The speed a guest of <paramref name="skill"/> expects to ski a run at, meters per second.</summary>
        public static double PlanningSpeed(GuestSkill skill) => PlanningSpeedShare * Speeds.For(skill).MaxMetersPerSecond;

        /// <summary>Share of its skill's top speed a typical guest reaches (between the slowest pace share and 1).</summary>
        public const double TypicalPaceShare = 0.9;

        /// <summary>
        /// The speed a guest of <paramref name="skill"/> expects on <paramref name="trail"/> by its average pitch (Step 6.5a):
        /// the slowest speed (skating) on a flat connector, rising like <see cref="GuestPace.TargetSpeed"/> with the pitch;
        /// <see cref="PlanningSpeed"/> when the trail has no profile.
        /// </summary>
        public static double SkiSpeed(GuestSkill skill, BuiltTrail trail)
        {
            var profile = trail != null ? trail.Profile : default;
            if (!(profile.HorizontalLengthMeters > 0.0)) return PlanningSpeed(skill);
            var limits = Speeds.For(skill);
            double pitch = Math.Atan2(Math.Max(0.0, profile.VerticalDropMeters), profile.HorizontalLengthMeters) * 180.0 / Math.PI;
            double x = (pitch - Speeds.FlatPitchDegrees) / (limits.FullSpeedPitchDegrees - Speeds.FlatPitchDegrees);
            double max = Math.Max(limits.MinMetersPerSecond, TypicalPaceShare * limits.MaxMetersPerSecond);
            if (!(x > 0.0)) return limits.MinMetersPerSecond;
            if (x >= 1.0) return max;
            return limits.MinMetersPerSecond + (max - limits.MinMetersPerSecond) * Math.Pow(x, Speeds.PitchResponse);
        }

        /// <summary>
        /// The choice of <paramref name="guest"/> at its <paramref name="decision"/>-th lift choice among
        /// <paramref name="candidates"/> (in a stable order, such as by lift id); null when there are none.
        /// </summary>
        public static LiftChoice Choose(Guest guest, IReadOnlyList<LiftCandidate> candidates, int seed, int decision, ResortNode from = null)
        {
            if (guest == null) throw new ArgumentNullException(nameof(guest));
            if (candidates == null || candidates.Count == 0) return null;
            ulong item = ((ulong)(uint)guest.Id << 32) | (uint)decision;
            var random = DeterministicRandom.ForItem(seed, RandomStreams.GuestLiftChoices, item);
            double speed = PlanningSpeed(guest.Skill);
            var scores = new List<LiftOptionScore>(candidates.Count);
            foreach (var c in candidates)
            {
                double draw = random.NextDouble(); // one per candidate, so draws never depend on which are suitable
                double wait = c.WaitSeconds;
                double before = c.ApproachSeconds + wait + c.RideSeconds;
                RunOption bestWay = null;
                double appeal = 0.0, rate = 0.0, cycle = 0.0;
                if (c.Open)
                {
                    foreach (var way in c.WaysDown)
                    {
                        if (RunChooser.Rejection(guest, way) != null) continue;
                        double a = RunChooser.Appeal(guest, way, out _, out _);
                        double t = before + way.Meters / speed;
                        double r = t > 0.0 ? a * way.Meters / t : 0.0;
                        if (bestWay != null && r <= rate) continue;
                        bestWay = way;
                        appeal = a;
                        rate = r;
                        cycle = t;
                    }
                }

                string rejected = null;
                bool tooLong = false;
                if (!c.Open) rejected = "closed";
                else if (c.WaysDown.Count == 0) rejected = "no way down from the top";
                else if (bestWay == null)
                {
                    var easiest = RunChooser.Easiest(c.WaysDown);
                    rejected = "nothing suitable from the top: " + RunChooser.Label(easiest.Hardest) + " on " + easiest.HardestTrailName;
                }
                else if (wait > guest.PatienceSeconds)
                {
                    tooLong = true;
                    rejected = string.Format(CultureInfo.InvariantCulture, "too long: {0} wait (patience {1})", LiftWaits.Label(wait), LiftWaits.Label(guest.PatienceSeconds));
                }

                double novelty = LiftNovelty(guest, c.LiftId);
                double score = bestWay != null ? rate * (1.0 + LiftVarietyWeight * guest.Variety * novelty) * (1.0 + DrawWeight * draw) : double.NegativeInfinity;
                scores.Add(new LiftOptionScore(c, rejected, tooLong, bestWay, appeal, cycle, rate, score, novelty, IsBeginnerLift(c.WaysDown)));
            }

            // Guests above beginner leave the green-only lifts to beginners while another lift suits them (Step 6.5b).
            if (guest.Skill != GuestSkill.Beginner)
            {
                bool other = false;
                foreach (var s in scores) other |= s.Suitable && !s.BeginnerLift;
                if (other)
                {
                    for (int i = 0; i < scores.Count; i++)
                    {
                        var s = scores[i];
                        if (!s.BeginnerLift || !(s.Suitable || s.TooLong)) continue;
                        scores[i] = new LiftOptionScore(s.Candidate, BeginnerLiftReason, false, s.BestWayDown, s.Appeal, s.CycleSeconds, s.Rate, s.Score, s.LiftNovelty, true);
                    }
                }
            }

            LiftOptionScore best = null, bestTooLong = null;
            foreach (var s in scores)
            {
                if (s.Suitable && (best == null || s.Score > best.Score)) best = s;
                if (s.TooLong && (bestTooLong == null || s.Score > bestTooLong.Score)) bestTooLong = s;
            }

            return new LiftChoice(guest.Id, from, scores, best ?? bestTooLong);
        }
    }

    /// <summary>
    /// How a guest gets from where it stands to a lift's queue without riding (Steps 6.5, 6.5a): the walk and trail
    /// edges, meters on foot and on skis, the time it takes and a note for the inspector.
    /// </summary>
    public sealed class LiftApproach
    {
        internal LiftApproach(ResortPath path, double walkMeters, double skiMeters, double skiSeconds, IReadOnlyList<int> trailIds, string note)
        {
            Path = path;
            WalkMeters = walkMeters;
            SkiMeters = skiMeters;
            SkiSeconds = skiSeconds;
            TrailIds = trailIds;
            Note = note;
        }

        public ResortPath Path { get; }
        public double WalkMeters { get; }
        public double SkiMeters { get; }
        public double SkiSeconds { get; }
        public double WalkSeconds => WalkMeters / LiftChooser.WalkMetersPerSecond;
        public double Seconds => WalkSeconds + SkiSeconds;

        /// <summary>The trails skied on the way, in order.</summary>
        public IReadOnlyList<int> TrailIds { get; }

        /// <summary>"walk 158 m, ski Express Link 125 m", "walk 56 m", or null when the guest is already there.</summary>
        public string Note { get; }
    }

    /// <summary>Ways to a lift's queue, or back to the base, on foot and along trails the guest can ski (Steps 6.5, 6.5a, 6.8).</summary>
    public static class LiftApproaches
    {
        /// <summary>
        /// The quickest way from <paramref name="from"/> to each lift's bottom station reachable without riding, by lift id:
        /// walks at <see cref="LiftChooser.WalkMetersPerSecond"/> and trail pieces the skill may ski (connectors, and any
        /// trail they join) at <see cref="LiftChooser.SkiSpeed"/>. A lift whose bottom station is <paramref name="from"/>
        /// itself has a way of no edges.
        /// </summary>
        public static SortedDictionary<int, LiftApproach> From(ResortGraph graph, ResortNode from, TrailNetwork trails, GuestSkill skill)
        {
            if (graph == null) throw new ArgumentNullException(nameof(graph));
            var ways = new SortedDictionary<int, LiftApproach>();
            if (from == null) return ways;
            var rules = new Rules(trails, skill);
            foreach (var node in graph.Nodes)
            {
                if (node.Kind != ResortNodeKind.LiftBottom) continue;
                var path = ResortPaths.Shortest(graph, from, node, rules.Allowed, rules.Cost);
                if (path != null) ways[node.LiftId] = rules.Approach(path);
            }

            return ways;
        }

        /// <summary>
        /// The quickest way from <paramref name="from"/> back to the base without riding (Step 6.8): the same walks and skiable
        /// trails as <see cref="From"/>; null when there is none (the guest would have to ride, or be brought back).
        /// </summary>
        public static LiftApproach ToBase(ResortGraph graph, ResortNode from, TrailNetwork trails, GuestSkill skill)
        {
            if (graph == null) throw new ArgumentNullException(nameof(graph));
            if (from == null) return null;
            var rules = new Rules(trails, skill);
            var path = ResortPaths.Shortest(graph, from, graph.Base, rules.Allowed, rules.Cost);
            return path != null ? rules.Approach(path) : null;
        }

        sealed class Rules
        {
            readonly TrailNetwork _trails;
            readonly GuestSkill _skill;
            readonly Dictionary<int, double> _speeds = new Dictionary<int, double>();

            public Rules(TrailNetwork trails, GuestSkill skill)
            {
                _trails = trails;
                _skill = skill;
            }

            double SpeedOn(int trailId)
            {
                if (!_speeds.TryGetValue(trailId, out double v)) _speeds[trailId] = v = LiftChooser.SkiSpeed(_skill, _trails?.Find(trailId));
                return v;
            }

            public bool Allowed(ResortEdge e) => e.Kind == ResortEdgeKind.Walk
                || e.Kind == ResortEdgeKind.Trail && (_trails?.Find(e.TrailId) is not BuiltTrail t || SkillComfort.CanSki(_skill, t.Difficulty.Level));

            public double Cost(ResortEdge e) => e.Kind == ResortEdgeKind.Walk ? e.LengthMeters / LiftChooser.WalkMetersPerSecond : e.LengthMeters / SpeedOn(e.TrailId);

            public LiftApproach Approach(ResortPath path)
            {
                double walk = 0.0, ski = 0.0, skiSeconds = 0.0;
                var ids = new List<int>();
                var parts = new List<string>();
                int i = 0;
                while (i < path.Edges.Count)
                {
                    var kind = path.Edges[i].Kind;
                    double meters = 0.0;
                    var names = new List<string>();
                    for (; i < path.Edges.Count && path.Edges[i].Kind == kind; i++)
                    {
                        var e = path.Edges[i];
                        meters += e.LengthMeters;
                        if (kind != ResortEdgeKind.Trail) continue;
                        skiSeconds += e.LengthMeters / SpeedOn(e.TrailId);
                        if (ids.Count == 0 || ids[ids.Count - 1] != e.TrailId)
                        {
                            ids.Add(e.TrailId);
                            names.Add(_trails?.Find(e.TrailId)?.Name ?? BuiltTrail.ClearingName(e.TrailId));
                        }
                    }

                    if (kind == ResortEdgeKind.Trail)
                    {
                        ski += meters;
                        parts.Add(string.Format(CultureInfo.InvariantCulture, "ski {0} {1:0} m", string.Join(" → ", names), meters));
                    }
                    else
                    {
                        walk += meters;
                        parts.Add(string.Format(CultureInfo.InvariantCulture, "walk {0:0} m", meters));
                    }
                }

                return new LiftApproach(path, walk, ski, skiSeconds, ids, parts.Count > 0 ? string.Join(", ", parts) : null);
            }
        }
    }
}
