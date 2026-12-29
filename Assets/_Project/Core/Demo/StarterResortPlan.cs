using System;
using System.Collections.Generic;
using ChairliftCo.Core.Spatial;
using ChairliftCo.Core.Trails;

namespace ChairliftCo.Core.Demo
{
    /// <summary>What a <c>DemoResortBuilder</c> builds: lifts, then trails, in order.</summary>
    public sealed class ResortPlan
    {
        public ResortPlan(string name, IReadOnlyList<DemoLift> lifts, IReadOnlyList<DemoTrail> trails)
        {
            Name = name ?? throw new ArgumentNullException(nameof(name));
            Lifts = lifts ?? throw new ArgumentNullException(nameof(lifts));
            Trails = trails ?? throw new ArgumentNullException(nameof(trails));
        }

        public string Name { get; }
        public IReadOnlyList<DemoLift> Lifts { get; }
        public IReadOnlyList<DemoTrail> Trails { get; }
    }

    /// <summary>
    /// The resort a new game inherits (Step 8.2, D85): the starter double chair on its reserved line and three runs down from
    /// it, one green round the west side and two blues, on the hand-modeled map (the Base Lodge and the Base Lot stand there
    /// already). The green and one of the blues have snow guns of level 1 (Step 10.5). They come with the resort: nothing is charged for them. The rest of the mountain is open to build on; the
    /// demo resort (<see cref="DemoResortPlan"/>) shows one way to fill it.
    /// </summary>
    /// <remarks>
    /// The seeded default mountain drops too steeply from the reserved top station for any run a beginner can ski (nothing under
    /// 13 degrees leaves it), so the game starts on the hand-modeled one, where the same reserved line has a green way down.
    /// </remarks>
    public static class StarterResortPlan
    {
        public const string LiftName = "Starter Double";

        public static readonly DemoTrail FirstTracks = new DemoTrail("First Tracks", DifficultyLevel.Green, 24, DemoEnd.Lift(LiftName), DemoEnd.Lift(LiftName), new[]
        {
            new MapPoint(1226, 1006), new MapPoint(1200, 966), new MapPoint(1160, 936), new MapPoint(1120, 916), new MapPoint(1070, 886), new MapPoint(1030, 876),
            new MapPoint(990, 876), new MapPoint(950, 876), new MapPoint(910, 876), new MapPoint(860, 866), new MapPoint(800, 846), new MapPoint(760, 806),
            new MapPoint(750, 766), new MapPoint(780, 706), new MapPoint(810, 676), new MapPoint(870, 636), new MapPoint(930, 596), new MapPoint(990, 556),
            new MapPoint(1050, 516), new MapPoint(1090, 496), new MapPoint(1130, 478), new MapPoint(1170, 464), new MapPoint(1208, 448), new MapPoint(1236, 424),
        }, snowGuns: 1);

        /// <summary>One double chair and three runs, two of them with snow guns.</summary>
        public static readonly ResortPlan Plan = new ResortPlan("Starter resort", new[] { DemoResortPlan.FindLift(LiftName) },
            new[] { FirstTracks, DemoResortPlan.FindTrail("Birch Run").WithSnowGuns(1), DemoResortPlan.FindTrail("Pine Hollow") });
    }
}
