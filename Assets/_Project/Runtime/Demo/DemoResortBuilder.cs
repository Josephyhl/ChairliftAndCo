using System.Collections.Generic;
using ChairliftCo.Core.Demo;
using ChairliftCo.Core.Economy;
using ChairliftCo.Core.Lifts;
using ChairliftCo.Core.Trails;
using ChairliftCo.Runtime.Construction;
using ChairliftCo.Runtime.Terrain;
using UnityEngine;

namespace ChairliftCo.Runtime.Demo
{
    /// <summary>Which resort a <see cref="DemoResortBuilder"/> builds.</summary>
    public enum ResortLayout
    {
        /// <summary>Everything of <see cref="DemoResortPlan"/>: five lifts and all their runs.</summary>
        Demo,

        /// <summary>What a new game inherits (Step 8.2, <see cref="StarterResortPlan"/>): one double chair and three runs.</summary>
        Starter,
    }

    /// <summary>What a <see cref="DemoResortBuilder"/> run built, and why anything was not.</summary>
    public sealed class DemoBuildReport
    {
        public DemoBuildReport(ResortPlan plan = null)
        {
            Plan = plan ?? DemoResortPlan.Plan;
        }

        public ResortPlan Plan { get; }

        public readonly List<string> Lines = new List<string>();
        public readonly Dictionary<string, BuiltLift> Lifts = new Dictionary<string, BuiltLift>();
        public readonly Dictionary<string, BuiltTrail> Trails = new Dictionary<string, BuiltTrail>();
        public readonly List<string> Failures = new List<string>();

        /// <summary>Every lift and trail of the plan was built.</summary>
        public bool Complete => Failures.Count == 0 && Lifts.Count == Plan.Lifts.Count && Trails.Count == Plan.Trails.Count;

        public override string ToString() => string.Join("\n", Lines);
    }

    /// <summary>
    /// Builds the demo resort (<see cref="DemoResortPlan"/>) or the starting resort of a new game (<see cref="StarterResortPlan"/>)
    /// on the demo map with the lift and trail tools, the way a player would place terminals and click trail points, so everything
    /// built is checked by the same rules. Building uses sandbox money: the player's cash is not touched and the ledger has no
    /// entry for it, so what comes with the resort is inherited and paid for.
    /// </summary>
    [DisallowMultipleComponent]
    [AddComponentMenu("Chairlift & Co./Demo Resort Builder")]
    public sealed class DemoResortBuilder : MonoBehaviour
    {
        [SerializeField] TerrainView terrain;
        [SerializeField] LiftPlacementTool lifts;
        [SerializeField] TrailDrawingTool trails;

        [Tooltip("Build the demo resort once the terrain shows the demo map (Terrain View preset: Demo resort).")]
        [SerializeField] bool buildOnStart = true;

        [Tooltip("The whole demo resort, or what a new game starts with (one double chair, three runs).")]
        [SerializeField] ResortLayout layout = ResortLayout.Demo;

        /// <summary>Which resort to build.</summary>
        public ResortLayout Layout { get => layout; set => layout = value; }

        public TerrainView Terrain { get => terrain; set => terrain = value; }
        public LiftPlacementTool LiftTool { get => lifts; set => lifts = value; }
        public TrailDrawingTool TrailTool { get => trails; set => trails = value; }
        public bool BuildOnStart { get => buildOnStart; set => buildOnStart = value; }

        /// <summary>The last build's report, or null before the first.</summary>
        public DemoBuildReport LastReport { get; private set; }

        bool _done;

        // Built on the first frame after the terrain (and with it the forest and starter sites) exists.
        void Update()
        {
            if (_done || !buildOnStart || terrain == null || terrain.Mountain == null) return;
            _done = true;
            if (!terrain.Mountain.IsDemo) return;
            var report = Build();
            Debug.Log("[" + report.Plan.Name + "] " + (report.Complete ? "built" : "built with problems") + "\n" + report);
        }

        /// <summary>
        /// Builds every lift, then every trail, of the plan; returns what was built. Needs the demo map shown and the
        /// tools wired to the same terrain. Anything the tools refuse is listed in <see cref="DemoBuildReport.Failures"/>.
        /// </summary>
        public DemoBuildReport Build() =>
            Build(layout == ResortLayout.Starter ? StarterResortPlan.Plan : DemoResortPlan.Plan, new Funds(Funds.DefaultStartingCash, unlimited: true));

        /// <summary>Builds <paramref name="plan"/> beside what stands already, paid from <paramref name="funds"/>: the player's own cash builds as the player would.</summary>
        public DemoBuildReport Build(ResortPlan plan, Funds funds)
        {
            var report = new DemoBuildReport(plan);
            LastReport = report;
            if (terrain == null || lifts == null || trails == null)
            {
                report.Failures.Add("the builder needs the terrain, lift tool and trail tool");
                report.Lines.Add(report.Failures[0]);
                return report;
            }

            if (terrain.Mountain == null || !terrain.Mountain.IsDemo)
            {
                report.Failures.Add("the terrain does not show the demo map");
                report.Lines.Add(report.Failures[0]);
                return report;
            }

            long spent = funds.Spent;
            var liftFunds = lifts.Funds;
            var trailFunds = trails.Funds;
            lifts.Funds = funds;
            trails.Funds = funds;
            try
            {
                BuildLifts(report);
                BuildTrails(report);
            }
            finally
            {
                lifts.Funds = liftFunds;
                trails.Funds = trailFunds;
            }

            report.Lines.Add(string.Format(System.Globalization.CultureInfo.InvariantCulture,
                "{0}/{1} lifts, {2}/{3} trails, {4} worth of construction{5}",
                report.Lifts.Count, plan.Lifts.Count, report.Trails.Count, plan.Trails.Count, Funds.Format(funds.Spent - spent), funds.Unlimited ? " (sandbox money)" : ""));
            return report;
        }

        void BuildLifts(DemoBuildReport report)
        {
            var preset = lifts.Preset;
            lifts.Activate();
            lifts.Step(default);
            try
            {
                foreach (var plan in report.Plan.Lifts)
                {
                    lifts.Preset = plan.Preset;
                    lifts.Proposal.Clear();
                    lifts.Proposal.Place(plan.Lower);
                    lifts.Proposal.Place(plan.Upper);
                    var lift = lifts.TryBuild();
                    if (lift != null) report.Lifts[plan.Name] = lift;
                    else
                    {
                        report.Failures.Add(plan.Name + ": " + lifts.LastBuildMessage);
                        lifts.Proposal.Clear();
                    }

                    report.Lines.Add(plan.Name + " — " + lifts.LastBuildMessage);
                }
            }
            finally
            {
                lifts.Deactivate();
                lifts.Preset = preset;
            }
        }

        void BuildTrails(DemoBuildReport report)
        {
            trails.Activate();
            trails.Step(default);
            try
            {
                foreach (var plan in report.Plan.Trails)
                {
                    trails.Draft.Clear();
                    trails.Draft.SetWidth(plan.WidthMeters);
                    int last = plan.Points.Count - 1;
                    for (int i = 0; i <= last; i++)
                    {
                        var point = plan.Points[i];
                        if (i == 0 && plan.Start.IsTrail || i == last && plan.End.IsTrail) point = trails.SnapToJunction(point);
                        trails.Draft.Add(point);
                    }

                    trails.DraftName = plan.Name;
                    trails.DraftSnowGuns = plan.SnowGuns;
                    var trail = trails.TryConfirm();
                    if (trail != null) report.Trails[plan.Name] = trail;
                    else
                    {
                        report.Failures.Add(plan.Name + ": " + trails.LastConfirmMessage);
                        trails.Draft.Clear();
                    }

                    report.Lines.Add(plan.Name + " — " + trails.LastConfirmMessage);
                }
            }
            finally
            {
                trails.Deactivate();
            }
        }
    }
}
