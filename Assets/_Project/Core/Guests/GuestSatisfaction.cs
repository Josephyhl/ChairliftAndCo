using System;
using System.Collections.Generic;
using System.Globalization;

namespace ChairliftCo.Core.Guests
{
    /// <summary>What moved a guest's satisfaction (Step 6.7): one driver per kind of experience.</summary>
    public enum SatisfactionDriver
    {
        /// <summary>A run enjoyed (positive): less for each further run, more for runs the guest likes.</summary>
        Runs,

        /// <summary>A run on trails not skied today (positive, by the guest's variety).</summary>
        NewRuns,

        /// <summary>A queue wait beyond the guest's comfort.</summary>
        Waits,

        /// <summary>A lift taken although every line was beyond the guest's patience.</summary>
        Impatience,

        /// <summary>A way down above the guest's skill, taken because nothing suitable was left.</summary>
        ForcedRuns,

        /// <summary>A long walk to a lift.</summary>
        Walks,

        /// <summary>Time hungry with nowhere to eat.</summary>
        Hunger,

        /// <summary>Time tired with nowhere to rest.</summary>
        Fatigue,

        /// <summary>Something wanted that the rest of the budget did not cover, or that cost more than the guest would pay (Step 8.5).</summary>
        OverBudget,

        /// <summary>Unloaded at a top station with no way down.</summary>
        NoWayDown,

        /// <summary>A lift closed while the guest queued for it or was on its way there (Step 6.8).</summary>
        Closures,

        /// <summary>No way back to the base: brought back by staff (Step 6.8).</summary>
        Recovery,

        /// <summary>A service sought but not given (Step 7.4: a meal sold out or a wait for a seat too long).</summary>
        Service,

        /// <summary>Came by car and found every parking lot full (Step 7.7): not admitted.</summary>
        Parking,

        /// <summary>A run on snow better or worse than a groomed trail's (Step 10.4).</summary>
        Snow,
    }

    /// <summary>One change to a guest's satisfaction: its driver, the points (negative for a deduction), when, and why.</summary>
    public sealed class SatisfactionEvent
    {
        internal SatisfactionEvent(SatisfactionDriver driver, double points, double seconds, string reason)
        {
            Driver = driver;
            Points = points;
            Seconds = seconds;
            Reason = reason;
        }

        public SatisfactionDriver Driver { get; }

        /// <summary>Points added (negative: a deduction).</summary>
        public double Points { get; }

        public double Seconds { get; }

        /// <summary>What happened, in words: "waited 9 min for Lift 2 (comfortable up to 3 min)".</summary>
        public string Reason { get; }

        /// <summary>"−2.0 waited 9 min for Lift 2 (comfortable up to 3 min) at 1 h 05 min".</summary>
        public string Describe() => GuestSatisfaction.Points(Points) + " " + Reason + " at " + GuestNeeds.Clock(Seconds);

        public override string ToString() => Describe();
    }

    /// <summary>
    /// How satisfaction starts and what each experience is worth (Step 6.7, D69). Points on a 0–100 scale. A starting set,
    /// not tuned figures; the design's objective is an average departing satisfaction of at least 75.
    /// </summary>
    public sealed class SatisfactionSettings
    {
        /// <summary>Satisfaction on arrival.</summary>
        public double Start { get; set; } = 70.0;

        /// <summary>The first run's enjoyment; each further run is worth <see cref="RunDecay"/> times the one before (at most 10 × this in a day).</summary>
        public double RunJoy { get; set; } = 2.0;

        public double RunDecay { get; set; } = 0.9;

        /// <summary>Extra for a run wholly on trails not skied today, times the guest's variety.</summary>
        public double NewRunJoy { get; set; } = 1.0;

        /// <summary>Waits up to this share of the guest's patience cost nothing.</summary>
        public double ComfortShare { get; set; } = 0.5;

        /// <summary>Points off per minute waited beyond comfort, at most <see cref="MaxWaitPoints"/> per wait.</summary>
        public double WaitPointsPerMinute { get; set; } = 1.0;

        public double MaxWaitPoints { get; set; } = 8.0;

        /// <summary>Off for queueing although every line was beyond patience.</summary>
        public double ImpatiencePoints { get; set; } = 2.0;

        /// <summary>Off for a way down above the guest's skill.</summary>
        public double ForcedRunPoints { get; set; } = 6.0;

        /// <summary>Walks up to this long cost nothing.</summary>
        public double LongWalkMeters { get; set; } = 250.0;

        /// <summary>Points off per 100 m walked beyond <see cref="LongWalkMeters"/>, at most <see cref="MaxWalkPoints"/> per walk.</summary>
        public double WalkPointsPer100Meters { get; set; } = 1.0;

        public double MaxWalkPoints { get; set; } = 3.0;

        /// <summary>Off for each <see cref="NeedPeriodSeconds"/> hungry with nowhere to eat.</summary>
        public double HungerPoints { get; set; } = 2.0;

        /// <summary>Off for each <see cref="NeedPeriodSeconds"/> tired with nowhere to rest.</summary>
        public double FatiguePoints { get; set; } = 2.0;

        public double NeedPeriodSeconds { get; set; } = 1800.0;

        /// <summary>Off for each thing wanted that the budget did not cover.</summary>
        public double OverBudgetPoints { get; set; } = 3.0;

        /// <summary>Off for unloading with no way down.</summary>
        public double NoWayDownPoints { get; set; } = 10.0;

        /// <summary>Off for a service sought but not given (Step 7.4: a meal sold out, a wait for a seat too long): a bad review.</summary>
        public double UnservedPoints { get; set; } = 5.0;

        /// <summary>Off for finding every parking lot full and having to drive home (Step 7.7): a bad review.</summary>
        public double FullParkingPoints { get; set; } = 15.0;

        public void Validate()
        {
            if (!(Start >= 0.0 && Start <= 100.0)) throw new ArgumentException("The start satisfaction must be in 0–100.");
            if (!(RunDecay >= 0.0 && RunDecay < 1.0)) throw new ArgumentException("The run decay must be in [0, 1).");
            if (!(ComfortShare >= 0.0) || double.IsInfinity(ComfortShare)) throw new ArgumentException("The comfort share must be finite and not negative.");
            if (!(NeedPeriodSeconds > 0.0) || double.IsInfinity(NeedPeriodSeconds)) throw new ArgumentException("The need period must be positive.");
            foreach (double p in new[] { RunJoy, NewRunJoy, WaitPointsPerMinute, MaxWaitPoints, ImpatiencePoints, ForcedRunPoints, LongWalkMeters,
                         WalkPointsPer100Meters, MaxWalkPoints, HungerPoints, FatiguePoints, OverBudgetPoints, NoWayDownPoints, UnservedPoints, FullParkingPoints })
                if (!(p >= 0.0) || double.IsInfinity(p)) throw new ArgumentException("Satisfaction points must be finite and not negative.");
        }
    }

    /// <summary>
    /// A guest's satisfaction and every event that moved it (Step 6.7, D69): it starts at <see cref="SatisfactionSettings.Start"/>
    /// and each experience adds or deducts points with a reason, so the score is always the start plus the events (kept
    /// within 0–100) and every deduction can be explained. Enjoyed runs add (less for each further run, more for liked
    /// difficulties and new trails); waits beyond comfort, impatient choices, forced descents, long walks, time hungry or tired
    /// with nowhere to go, unaffordable wants and stranding at a top station deduct.
    /// </summary>
    public sealed partial class GuestSatisfaction
    {
        readonly List<SatisfactionEvent> _events = new List<SatisfactionEvent>();
        readonly double[] _totals = new double[DriverCount];
        readonly int[] _counts = new int[DriverCount];
        double _sum, _hungrySeconds, _tiredSeconds;

        public const int DriverCount = (int)SatisfactionDriver.Snow + 1;

        internal GuestSatisfaction(double start) => Start = start;

        public double Start { get; }

        /// <summary>0–100: the start plus every event, clamped.</summary>
        public double Score => Math.Clamp(Start + _sum, 0.0, 100.0);

        /// <summary>Every event, in order.</summary>
        public IReadOnlyList<SatisfactionEvent> Events => _events;

        /// <summary>Runs enjoyed so far (each counts toward the next run's smaller share).</summary>
        public int RunsEnjoyed { get; private set; }

        /// <summary>Sum of the points of <paramref name="driver"/>.</summary>
        public double Total(SatisfactionDriver driver) => _totals[(int)driver];

        /// <summary>Events of <paramref name="driver"/>.</summary>
        public int Count(SatisfactionDriver driver) => _counts[(int)driver];

        /// <summary>The driver with the largest total deduction, or null when nothing was deducted.</summary>
        public SatisfactionDriver? MainDeduction
        {
            get
            {
                SatisfactionDriver? worst = null;
                double least = 0.0;
                for (int d = 0; d < DriverCount; d++)
                {
                    if (_totals[d] >= least - 1e-12) continue;
                    least = _totals[d];
                    worst = (SatisfactionDriver)d;
                }

                return worst;
            }
        }

        /// <summary>Adds an event (nothing when <paramref name="points"/> is 0); returns it or null.</summary>
        public SatisfactionEvent Add(SatisfactionDriver driver, double points, double seconds, string reason)
        {
            if (points == 0.0 || double.IsNaN(points)) return null;
            if (string.IsNullOrEmpty(reason)) throw new ArgumentException("Every satisfaction event needs a reason.", nameof(reason));
            var e = new SatisfactionEvent(driver, points, seconds, reason);
            _events.Add(e);
            _sum += points;
            _totals[(int)driver] += points;
            _counts[(int)driver]++;
            return e;
        }

        /// <summary>A run finished: enjoyment by how many came before and how much the guest likes it (0–1), and novelty by its new share (0–1) and the guest's variety.</summary>
        public void Run(double seconds, string run, double preference, double novelty, double variety, SatisfactionSettings s, List<SatisfactionEvent> made = null)
        {
            double joy = s.RunJoy * Math.Pow(s.RunDecay, RunsEnjoyed) * (0.5 + 0.5 * Math.Clamp(preference, 0.0, 1.0));
            RunsEnjoyed++;
            Note(made, Add(SatisfactionDriver.Runs, joy, seconds, "skied " + run));
            double fresh = s.NewRunJoy * Math.Clamp(variety, 0.0, 1.0) * Math.Clamp(novelty, 0.0, 1.0);
            Note(made, Add(SatisfactionDriver.NewRuns, fresh, seconds, string.Format(CultureInfo.InvariantCulture, "new today: {0:0} % of {1}", 100.0 * novelty, run)));
        }

        /// <summary>Points off for a wait of <paramref name="waitSeconds"/> by a guest of <paramref name="patienceSeconds"/>: nothing up to comfort, then per minute, capped.</summary>
        public static double WaitDeduction(double waitSeconds, double patienceSeconds, SatisfactionSettings s)
        {
            double comfort = s.ComfortShare * Math.Max(0.0, patienceSeconds);
            if (!(waitSeconds > comfort)) return 0.0;
            return Math.Min(s.MaxWaitPoints, s.WaitPointsPerMinute * (waitSeconds - comfort) / 60.0);
        }

        /// <summary>Boarded <paramref name="lift"/> after <paramref name="waitSeconds"/> in line.</summary>
        public SatisfactionEvent Waited(double seconds, double waitSeconds, double patienceSeconds, string lift, SatisfactionSettings s) =>
            Add(SatisfactionDriver.Waits, -WaitDeduction(waitSeconds, patienceSeconds, s), seconds, string.Format(CultureInfo.InvariantCulture,
                "waited {0} for {1} (comfortable up to {2})", Duration(waitSeconds), lift, Duration(s.ComfortShare * patienceSeconds)));

        /// <summary>Queued for <paramref name="lift"/> although every line was beyond patience.</summary>
        public SatisfactionEvent Impatient(double seconds, string lift, double waitSeconds, double patienceSeconds, SatisfactionSettings s) =>
            Add(SatisfactionDriver.Impatience, -s.ImpatiencePoints, seconds, string.Format(CultureInfo.InvariantCulture,
                "every line beyond its patience ({0}): queued ~{1} for {2}", Duration(patienceSeconds), Duration(waitSeconds), lift));

        /// <summary>Took <paramref name="run"/> although it is above the guest's skill: nothing suitable was left.</summary>
        public SatisfactionEvent ForcedRun(double seconds, string run, GuestSkill skill, SatisfactionSettings s) =>
            Add(SatisfactionDriver.ForcedRuns, -s.ForcedRunPoints, seconds, "forced down " + run + ": too hard for " +
                (skill == GuestSkill.Beginner ? "a " : "an ") + skill.ToString().ToLowerInvariant() + ", nothing suitable");

        /// <summary>Points off for a walk of <paramref name="meters"/>: nothing up to the long-walk length, then per 100 m, capped.</summary>
        public static double WalkDeduction(double meters, SatisfactionSettings s) =>
            meters > s.LongWalkMeters ? Math.Min(s.MaxWalkPoints, s.WalkPointsPer100Meters * (meters - s.LongWalkMeters) / 100.0) : 0.0;

        /// <summary>Set off on a walk of <paramref name="meters"/> to <paramref name="lift"/>.</summary>
        public SatisfactionEvent Walked(double seconds, double meters, string lift, SatisfactionSettings s) =>
            Add(SatisfactionDriver.Walks, -WalkDeduction(meters, s), seconds, string.Format(CultureInfo.InvariantCulture,
                "walked {0:0} m to {1} (fine up to {2:0} m)", meters, lift, s.LongWalkMeters));

        /// <summary>
        /// Spent <paramref name="dtSeconds"/> up to <paramref name="now"/> with <paramref name="needs"/> as they are: every
        /// <see cref="SatisfactionSettings.NeedPeriodSeconds"/> hungry (or tired) deducts, with the total time in the reason.
        /// </summary>
        public void Needs(GuestNeeds needs, double now, double dtSeconds, SatisfactionSettings s, List<SatisfactionEvent> made = null)
        {
            if (needs == null || !(dtSeconds > 0.0)) return;
            if (needs.Hungry && Accrue(ref _hungrySeconds, dtSeconds, s.NeedPeriodSeconds))
                Note(made, Add(SatisfactionDriver.Hunger, -s.HungerPoints, now, "hungry for " + Duration(_hungrySeconds) + " with nowhere to eat"));
            if (needs.Tired && Accrue(ref _tiredSeconds, dtSeconds, s.NeedPeriodSeconds))
                Note(made, Add(SatisfactionDriver.Fatigue, -s.FatiguePoints, now, "tired for " + Duration(_tiredSeconds) + " with nowhere to rest"));
        }

        /// <summary>Wanted <paramref name="request"/> but could not cover it with <paramref name="budgetLeft"/>, or found it too dear.</summary>
        public SatisfactionEvent OverBudget(GuestRequest request, long budgetLeft, SatisfactionSettings s) =>
            request != null && request.Status == GuestRequestStatus.TooDear
                ? Add(SatisfactionDriver.OverBudget, -s.OverBudgetPoints, request.Seconds, string.Format(CultureInfo.InvariantCulture,
                    "found a {0} too dear (${1})", request.Kind.ToString().ToLowerInvariant(), request.Dollars))
            : request == null || request.Status != GuestRequestStatus.OverBudget ? null
                : Add(SatisfactionDriver.OverBudget, -s.OverBudgetPoints, request.Seconds, string.Format(CultureInfo.InvariantCulture,
                    "could not afford a {0} (${1}; ${2} left)", request.Kind.ToString().ToLowerInvariant(), request.Dollars, Math.Max(0, budgetLeft)));

        /// <summary>A service sought but not given (Step 7.4), with the reason ("Base Lodge sold out").</summary>
        public SatisfactionEvent Unserved(double seconds, string reason, SatisfactionSettings s) =>
            Add(SatisfactionDriver.Service, -s.UnservedPoints, seconds, reason);

        /// <summary>Found every parking lot full and drove home (Step 7.7).</summary>
        public SatisfactionEvent ParkingFull(double seconds, SatisfactionSettings s) =>
            Add(SatisfactionDriver.Parking, -s.FullParkingPoints, seconds, "every parking lot was full");

        /// <summary>Unloaded at <paramref name="lift"/>'s top with no way down.</summary>
        public SatisfactionEvent NoWayDown(double seconds, string lift, SatisfactionSettings s) =>
            Add(SatisfactionDriver.NoWayDown, -s.NoWayDownPoints, seconds, "no way down from the top of " + lift);

        /// <summary>"81 · start 70 · runs +14.2 · new runs +3.1 · waits −2.0 (1) · hungry −4.0 (2)": score, start and each driver's total.</summary>
        public string Explain()
        {
            var parts = new List<string> { Score.ToString("0", CultureInfo.InvariantCulture), "start " + Start.ToString("0", CultureInfo.InvariantCulture) };
            for (int d = 0; d < DriverCount; d++)
            {
                if (_counts[d] == 0) continue;
                var driver = (SatisfactionDriver)d;
                string part = Label(driver) + " " + Points(_totals[d]);
                if (_totals[d] < 0.0) part += " (" + _counts[d].ToString(CultureInfo.InvariantCulture) + ")";
                parts.Add(part);
            }

            return string.Join(" · ", parts);
        }

        /// <summary>"runs", "new runs", "waits", "impatience", "forced runs", "walks", "hunger", "fatigue", "over budget", "no way down".</summary>
        public static string Label(SatisfactionDriver driver) => driver switch
        {
            SatisfactionDriver.NewRuns => "new runs",
            SatisfactionDriver.ForcedRuns => "forced runs",
            SatisfactionDriver.OverBudget => "over budget",
            SatisfactionDriver.NoWayDown => "no way down",
            _ => driver.ToString().ToLowerInvariant(),
        };

        /// <summary>"+1.8" or "−2.0".</summary>
        public static string Points(double points) =>
            (points < 0.0 ? "−" : "+") + Math.Abs(points).ToString("0.0", CultureInfo.InvariantCulture);

        /// <summary>"45 s", "9 min", "1 h 05 min".</summary>
        public static string Duration(double seconds)
        {
            seconds = Math.Max(0.0, seconds);
            if (seconds < 59.5) return Math.Round(seconds).ToString("0", CultureInfo.InvariantCulture) + " s";
            long minutes = (long)Math.Round(seconds / 60.0);
            return minutes < 60 ? minutes.ToString(CultureInfo.InvariantCulture) + " min"
                : string.Format(CultureInfo.InvariantCulture, "{0} h {1:00} min", minutes / 60, minutes % 60);
        }

        static bool Accrue(ref double accrued, double dt, double period)
        {
            long before = (long)Math.Floor(accrued / period + 1e-9);
            accrued += dt;
            return (long)Math.Floor(accrued / period + 1e-9) > before;
        }

        static void Note(List<SatisfactionEvent> made, SatisfactionEvent e)
        {
            if (e != null) made?.Add(e);
        }
    }
}
