using System;
using System.Collections.Generic;
using ChairliftCo.Core.Lifts;
using ChairliftCo.Core.Spatial;
using ChairliftCo.Core.Trails;

namespace ChairliftCo.Core.Demo
{
    /// <summary>A lift of the demo resort: its preset and terminal centers.</summary>
    public sealed class DemoLift
    {
        public DemoLift(string name, LiftPreset preset, MapPoint lower, MapPoint upper)
        {
            Name = name ?? throw new ArgumentNullException(nameof(name));
            Preset = preset ?? throw new ArgumentNullException(nameof(preset));
            Lower = lower;
            Upper = upper;
        }

        /// <summary>The plan's name (built lifts are numbered by the game: Lift 1, Lift 2, … in plan order).</summary>
        public string Name { get; }

        public LiftPreset Preset { get; }
        public MapPoint Lower { get; }
        public MapPoint Upper { get; }
    }

    /// <summary>
    /// Where a demo trail starts or ends: a lift's station (its top at a start, its bottom at an end; a connector
    /// starts at a bottom station) or a junction on another trail.
    /// </summary>
    public readonly struct DemoEnd
    {
        DemoEnd(string name, bool isTrail, bool atBottom = false)
        {
            Name = name;
            IsTrail = isTrail;
            AtBottom = atBottom;
        }

        /// <summary>The lift's or trail's plan name.</summary>
        public string Name { get; }

        /// <summary>True for a junction on the trail <see cref="Name"/>; false for the lift <see cref="Name"/>.</summary>
        public bool IsTrail { get; }

        /// <summary>True for a start at the lift's bottom station: the trail is a connector to another lift (Step 6.5a).</summary>
        public bool AtBottom { get; }

        public static DemoEnd Lift(string name) => new DemoEnd(name, false);
        public static DemoEnd Trail(string name) => new DemoEnd(name, true);

        /// <summary>A connector's start: the bottom station of the lift <paramref name="name"/>.</summary>
        public static DemoEnd LiftBottom(string name) => new DemoEnd(name, false, true);

        public override string ToString() => (IsTrail ? "trail " : AtBottom ? "lift bottom " : "lift ") + Name;
    }

    /// <summary>A trail of the demo resort: the points a player would click, its width and the rating it is meant to get.</summary>
    public sealed class DemoTrail
    {
        public DemoTrail(string name, DifficultyLevel level, double widthMeters, DemoEnd start, DemoEnd end, IReadOnlyList<MapPoint> points, int snowGuns = 0)
        {
            SnowGuns = snowGuns;
            Name = name ?? throw new ArgumentNullException(nameof(name));
            Level = level;
            WidthMeters = widthMeters;
            Start = start;
            End = end;
            Points = points ?? throw new ArgumentNullException(nameof(points));
        }

        public string Name { get; }

        /// <summary>The rating the trail gets from the terrain (the plan was drawn to give it; tests check it).</summary>
        public DifficultyLevel Level { get; }

        public double WidthMeters { get; }

        /// <summary>The level of the snow guns that come with it from top to bottom, 0 for none (Step 10.5).</summary>
        public int SnowGuns { get; }

        public DemoTrail WithSnowGuns(int level) => new DemoTrail(Name, Level, WidthMeters, Start, End, Points, level);
        public DemoEnd Start { get; }
        public DemoEnd End { get; }

        /// <summary>A connector from one lift's bottom station to another's rather than a run down from a top (Step 6.5a).</summary>
        public bool IsConnector => !Start.IsTrail && Start.AtBottom;

        /// <summary>Clicked points, first to last. An end on a trail is snapped to that trail's centerline when built.</summary>
        public IReadOnlyList<MapPoint> Points { get; }
    }

    /// <summary>
    /// The demo resort on <see cref="ChairliftCo.Core.Terrain.DemoMountain"/>: five lifts, 21 runs and three short
    /// connectors between the western lifts' bottom stations, laid out after a small New England ski area's trail map
    /// (Crotched Mountain, NH) with original names, for testing and demos.
    /// </summary>
    /// <remarks>
    /// Lifts, west to east: West Ridge Quad (fixed quad to the west shoulder), Summit Express (gondola to the
    /// summit, D73; the real area has a detachable quad there), Schoolhouse Double (short beginner lift), Starter
    /// Double (the inherited starter double on its reservations, to the upper bench on the east side) and Meadow
    /// Double (beginner lift east of the base; it stands in for the real area's surface lift, which the game does not
    /// have). The summit has two long green ridge runs (the easiest ways down, round the east and west perimeters) and
    /// short, steep black runs that end on the green Upper Traverse; the blacks lower down are short, narrow shortcuts from
    /// one run to another. A trail has the level with the largest share of its length (D122): the Ledges, blue for four fifths of their
    /// length with a short black stretch, are blue. Trails are listed in build
    /// order: a junction's trail is always built first. The connectors (Step 6.5a) are short green trails across the
    /// gently sloping base area that link Schoolhouse Double, Summit Express and West Ridge Quad, which stand too far
    /// from the base pad to walk to; each starts on the uphill side of one station and ends below the next. The link to
    /// West Ridge Quad runs one way: skiers who finish there ride it again (or ski Upper Traverse out) rather than all
    /// gliding back to the summit express. The points were planned on the terrain (a pitch-aware path search) and
    /// checked by building them with the real tools (DemoResortTests).
    /// </remarks>
    public static class DemoResortPlan
    {
        /// <summary>The whole demo resort, to build.</summary>
        public static ResortPlan Plan => new ResortPlan("Demo resort", LiftTable, TrailTable);

        /// <summary>Lifts in build order (the starter double first).</summary>
        public static IReadOnlyList<DemoLift> Lifts => LiftTable;

        /// <summary>Trails in build order.</summary>
        public static IReadOnlyList<DemoTrail> Trails => TrailTable;

        /// <summary>The plan's lift with this name, or null.</summary>
        public static DemoLift FindLift(string name) => Array.Find(LiftTable, l => l.Name == name);

        /// <summary>The plan's trail with this name, or null.</summary>
        public static DemoTrail FindTrail(string name) => Array.Find(TrailTable, t => t.Name == name);

        static MapPoint[] Points(params double[] eastNorth)
        {
            var points = new MapPoint[eastNorth.Length / 2];
            for (int i = 0; i < points.Length; i++) points[i] = new MapPoint(eastNorth[2 * i], eastNorth[2 * i + 1]);
            return points;
        }

        static readonly DemoLift[] LiftTable =
        {
            new DemoLift("Starter Double", LiftPreset.Double, new MapPoint(1240, 406), new MapPoint(1240, 1006)),
            new DemoLift("Summit Express", LiftPreset.Gondola, new MapPoint(905, 405), new MapPoint(778, 1624)),
            new DemoLift("West Ridge Quad", LiftPreset.FixedQuad, new MapPoint(770, 405), new MapPoint(615, 1228)),
            new DemoLift("Schoolhouse Double", LiftPreset.Double, new MapPoint(1030, 420), new MapPoint(1045, 650)),
            new DemoLift("Meadow Double", LiftPreset.Double, new MapPoint(1310, 410), new MapPoint(1400, 640)),
        };

        static readonly DemoTrail[] TrailTable =
        {
            new DemoTrail("Birch Run", DifficultyLevel.Blue, 24, DemoEnd.Lift("Starter Double"), DemoEnd.Lift("Starter Double"), Points(
                1226, 992, 1225.6, 963.5, 1224, 939.4, 1215.7, 912.3, 1192, 887.7, 1172, 859.8, 1152, 831.9, 1132, 804,
                1122, 784, 1112, 764, 1112, 740, 1125.3, 713.3, 1138.7, 686.7, 1152, 660, 1167, 633, 1184, 616, 1196, 592,
                1208, 568, 1220, 544, 1226, 508, 1232, 472, 1238, 440, 1240, 421)), // Step 7.3: ends clear of the Base Lodge
            new DemoTrail("Pine Hollow", DifficultyLevel.Blue, 20, DemoEnd.Lift("Starter Double"), DemoEnd.Lift("Starter Double"), Points(
                1254, 992, 1260, 960, 1260, 936, 1273.3, 909.3, 1286.7, 882.7, 1300, 856, 1304, 840, 1318.7, 809.3,
                1333.3, 778.7, 1348, 748, 1332, 715.3, 1316, 682.7, 1300, 650, 1300, 616.5, 1300, 583, 1300, 549.5, 1300, 516,
                1284, 484.3, 1268, 452.7, 1252, 421)),
            new DemoTrail("Ridgeline", DifficultyLevel.Green, 20, DemoEnd.Lift("Summit Express"), DemoEnd.Trail("Pine Hollow"), Points(
                791.5, 1629.4, 825.2, 1612.3, 858.9, 1595.2, 892.6, 1578.2, 926.3, 1561.1, 960, 1544, 988, 1515.8, 1016, 1487.6,
                1044, 1459.4, 1072, 1431.2, 1100, 1403, 1128, 1374.8, 1156, 1346.6, 1184, 1318.4, 1212, 1290.2, 1240, 1262,
                1273.3, 1245.8, 1306.7, 1229.7, 1340, 1213.5, 1373.3, 1197.3, 1406.7, 1181.2, 1440, 1165, 1478, 1164.5,
                1516, 1164, 1546, 1149, 1576, 1134, 1606, 1119, 1636, 1104, 1650, 1100, 1683, 1100, 1716, 1100, 1749.3, 1084,
                1782.7, 1068, 1816, 1052, 1842, 1026, 1868, 1000, 1900, 992, 1921.3, 972.9, 1919.6, 946.2, 1905.8, 931.1,
                1892, 916, 1860.6, 900, 1838.3, 884, 1816, 868, 1789, 841, 1762, 814, 1735, 787, 1708, 760, 1666.7, 743.3,
                1633.3, 726.7, 1600, 710, 1566.7, 693.3, 1533.3, 676.7, 1500, 660, 1474.7, 634.7, 1449.3, 609.3, 1424, 584,
                1392, 568, 1356, 568, 1328.2, 554.6, 1300.4, 541.1)),
            new DemoTrail("Westward", DifficultyLevel.Green, 16, DemoEnd.Lift("Summit Express"), DemoEnd.Lift("West Ridge Quad"), Points(
                763.4, 1628.5, 732, 1612, 694, 1612, 656, 1612, 641.9, 1631.3, 623.8, 1644.2, 605.7, 1657.2, 576.6, 1668.9,
                559.3, 1668, 548.9, 1658.2, 542.2, 1637.3, 545.3, 1625.7, 540.7, 1586.9, 536.1, 1548.2, 529.4, 1537.1,
                505.3, 1535.6, 488.2, 1544.6, 475, 1558.5, 449.5, 1576.9, 424, 1595.3, 398.6, 1613.8, 380.5, 1619.2,
                368.5, 1612.9, 359.4, 1584.5, 356.8, 1556.1, 354.2, 1527.7, 351.6, 1499.3, 344, 1468, 344, 1432, 344, 1396,
                344, 1360, 356, 1319, 372, 1288, 392, 1268, 412, 1248, 432, 1228, 436, 1216, 428, 1200, 408, 1180, 388, 1160,
                376, 1144, 361.3, 1114.7, 346.7, 1085.3, 332, 1056, 332, 1024, 332, 992, 332, 960, 332, 928, 345.3, 901.3,
                358.7, 874.7, 372, 848, 396, 824, 420, 800, 437.5, 765, 455, 730, 472.5, 695, 490, 660, 507.5, 625, 525, 590,
                542.5, 555, 560, 520, 580, 500, 600, 480, 630, 465, 660, 450, 690, 435, 720, 420, 758, 420)),
            new DemoTrail("Upper Traverse", DifficultyLevel.Green, 16, DemoEnd.Lift("West Ridge Quad"), DemoEnd.Trail("Birch Run"), Points(
                632, 1238, 648, 1232, 672, 1232, 694.4, 1220.8, 716.8, 1209.6, 739.2, 1198.4, 761.6, 1187.2, 784, 1176,
                800, 1170, 816, 1153, 832, 1136, 856, 1124, 880, 1112, 910, 1112, 940, 1112, 956, 1108, 968, 1096, 980, 1084,
                1004.6, 1070.8, 1029.2, 1057.5, 1049.6, 1042.1, 1052.4, 1005.3, 1060, 984, 1074, 970, 1088, 956, 1112, 944,
                1138, 944, 1164, 944, 1190, 944, 1224.3, 941.4)),
            new DemoTrail("Headwall", DifficultyLevel.Black, 18, DemoEnd.Lift("Summit Express"), DemoEnd.Trail("Upper Traverse"), Points(
                769.1, 1613, 754.5, 1584.5, 740, 1556, 740, 1540, 752, 1516, 764, 1492, 776, 1468, 776, 1432, 776, 1396,
                776, 1360, 776, 1324, 776, 1288, 761.2, 1259.4, 746.5, 1230.7, 731.7, 1202.1)),
            new DemoTrail("Chimney", DifficultyLevel.Black, 18, DemoEnd.Lift("Summit Express"), DemoEnd.Trail("Upper Traverse"), Points(
                789, 1615.1, 804, 1580, 804, 1552, 819.2, 1521.6, 834.4, 1491.2, 849.6, 1460.8, 864.8, 1430.4, 880, 1400,
                880, 1372, 880, 1344, 892, 1320, 904, 1296, 904, 1260.8, 904, 1225.6, 904, 1190.4, 904, 1155.2, 901.9, 1111.7)),
            new DemoTrail("Sidewinder", DifficultyLevel.Black, 16, DemoEnd.Trail("Ridgeline"), DemoEnd.Trail("Upper Traverse"), Points(
                1105.9, 1397.1, 1105.6, 1360.4, 1105.4, 1323.6, 1105.1, 1286.9, 1104.8, 1250.2, 1104.5, 1213.5, 1104.3, 1176.7,
                1104, 1140, 1089.3, 1110.7, 1074.7, 1081.3, 1060, 1052, 1050.3, 1040.5)),
            new DemoTrail("Ledges", DifficultyLevel.Blue, 16, DemoEnd.Trail("Westward"), DemoEnd.Trail("Upper Traverse"), Points(
                537.7, 1554.7, 536.9, 1515.3, 536, 1476, 546, 1456, 556, 1436, 574, 1418, 592, 1400, 612, 1376, 640, 1348,
                668, 1320, 680, 1296, 680, 1266, 683.3, 1227.1)),
            new DemoTrail("Main Street", DifficultyLevel.Blue, 30, DemoEnd.Trail("Upper Traverse"), DemoEnd.Lift("Summit Express"), Points(
                825.7, 1141.8, 808, 1132, 800, 1120, 800, 1085, 800, 1050, 800, 1015, 800, 980, 818.1, 946.3, 836.3, 912.6,
                836, 872, 836, 841, 836, 810, 836, 779, 836, 748, 852, 716, 872, 698, 892, 680, 906, 652, 920, 624, 920, 588.8,
                920, 553.6, 920, 518.4, 920, 483.2, 920, 448, 912, 420)),
            new DemoTrail("Tamarack", DifficultyLevel.Green, 24, DemoEnd.Lift("West Ridge Quad"), DemoEnd.Lift("West Ridge Quad"), Points(
                606, 1214, 589.5, 1181.5, 573, 1149, 556.5, 1116.5, 540, 1084, 540, 1056, 540, 1028, 540, 1000, 550, 980,
                560, 960, 560, 925, 560, 890, 560, 855, 560, 820, 560, 785, 560, 750, 581.3, 729.3, 602.7, 708.7, 624, 688,
                640, 656, 656, 624, 672, 592, 688, 560, 704, 528, 720, 496, 736, 464, 749, 446, 762, 420)),
            new DemoTrail("Hemlock", DifficultyLevel.Green, 20, DemoEnd.Lift("West Ridge Quad"), DemoEnd.Lift("West Ridge Quad"), Points(
                626.7, 1220, 640, 1212, 655, 1182, 670, 1152, 685, 1122, 700, 1092, 700, 1061.3, 700, 1030.7, 700, 1000,
                712, 976, 724, 952, 736, 928, 736, 894.4, 736, 860.8, 736, 827.2, 736, 793.6, 736, 760, 752, 728, 768, 696,
                784, 664, 784, 624.7, 784, 585.3, 784, 546, 784, 506.7, 784, 467.3, 780, 420)),
            new DemoTrail("Cascade", DifficultyLevel.Blue, 20, DemoEnd.Trail("Ridgeline"), DemoEnd.Trail("Pine Hollow"), Points(
                1527.7, 1159.4, 1543.8, 1143.7, 1560, 1128, 1568, 1112, 1568, 1088, 1556, 1072, 1527.2, 1057.6, 1498.4, 1043.2,
                1469.6, 1028.8, 1440.8, 1014.4, 1412, 1000, 1400, 988, 1396, 944, 1396, 908, 1400, 888, 1368, 852, 1352, 820,
                1334.2, 776.9)),
            new DemoTrail("Steeple", DifficultyLevel.Black, 10, DemoEnd.Trail("Main Street"), DemoEnd.Trail("Main Street"), Points(
                800, 1050, 800, 1017.5, 800, 985, 800, 952.5, 800, 920, 816, 888, 832, 856, 832, 832, 836, 799.7)),
            new DemoTrail("Gunbarrel", DifficultyLevel.Black, 10, DemoEnd.Trail("Upper Traverse"), DemoEnd.Trail("Birch Run"), Points(
                1040.6, 1050.8, 1032, 1040, 1032, 1008, 1032, 976, 1047, 946, 1062, 916, 1077, 886, 1092, 856, 1100, 822.7,
                1100, 795.3, 1100, 768, 1111.9, 742.8, 1123.9, 717.6, 1135.8, 692.4)),
            new DemoTrail("Easy Street", DifficultyLevel.Green, 30, DemoEnd.Lift("Schoolhouse Double"), DemoEnd.Lift("Schoolhouse Double"), Points(
                1052, 664, 1023.5, 653.3, 1003, 642.6, 982.5, 631.9, 967, 618.7, 961.5, 602.7, 968, 576, 980, 552, 980, 534,
                980, 516, 983.6, 498.5, 996, 476.7, 1008.8, 460.1, 1021.6, 443.6, 1040, 434)),
            new DemoTrail("Mid Way", DifficultyLevel.Green, 14, DemoEnd.Trail("Main Street"), DemoEnd.Trail("Easy Street"), Points(
                835.8, 772.8, 864, 756, 888, 744, 912, 744.3, 936, 744.7, 960, 745, 970, 724.5, 980, 704, 995.7, 687.6,
                1011.3, 671.2, 1027, 654.8)),
            new DemoTrail("West Way", DifficultyLevel.Green, 14, DemoEnd.Trail("Main Street"), DemoEnd.Lift("West Ridge Quad"), Points(
                836, 789.3, 812, 788.6, 788, 788, 772, 796, 756, 804, 740, 804, 724, 804, 700, 790, 668, 792, 652, 780, 644, 764,
                626.7, 746.7, 609.3, 729.3, 592, 712, 584, 696, 592, 676, 600, 660, 600, 635, 600, 610, 600, 585, 600, 560,
                618.4, 541.6, 636.8, 523.2, 655.2, 504.8, 673.6, 486.4, 692, 468, 700, 450, 720, 440, 748, 440, 763, 430.5,
                778, 421)),
            new DemoTrail("Schoolhouse Loop", DifficultyLevel.Green, 20, DemoEnd.Lift("Schoolhouse Double"), DemoEnd.Lift("Schoolhouse Double"), Points(
                1028, 652, 1000, 652, 972, 648, 955.1, 641.3, 934.3, 614.2, 916.7, 611.6, 892.8, 602.1, 880, 590.9, 878.1, 573.6,
                906.6, 551.7, 924.2, 545.3, 944.2, 523.8, 958.8, 500.8, 973.3, 477.9, 973, 443.5, 992.5, 428.5, 1018, 433)),
            new DemoTrail("Meadow", DifficultyLevel.Green, 30, DemoEnd.Lift("Meadow Double"), DemoEnd.Lift("Meadow Double"), Points(
                1408, 654, 1424.7, 639.8, 1434.7, 628.2, 1445, 605.2, 1446, 587.3, 1439.9, 564.2, 1422.6, 546.8, 1405.3, 529.4,
                1388, 512, 1380, 496, 1372, 480, 1355.9, 459.3, 1339.9, 438.6, 1330.1, 428.5, 1318, 424)),
            new DemoTrail("Meadow Loop", DifficultyLevel.Green, 20, DemoEnd.Lift("Meadow Double"), DemoEnd.Lift("Meadow Double"), Points(
                1386, 656, 1403, 656, 1420, 656, 1436, 664, 1460, 664, 1480, 648, 1492, 636, 1512, 626, 1532, 616, 1552, 596,
                1564, 572, 1564, 556, 1556, 544, 1537.3, 534.7, 1518.7, 525.3, 1500, 516, 1478, 516, 1456, 516, 1433, 504,
                1416, 488, 1404, 464, 1385.3, 445.3, 1366.7, 426.7, 1348, 408, 1323, 404.9)),
            new DemoTrail("Express Link", DifficultyLevel.Green, 10, DemoEnd.LiftBottom("Schoolhouse Double"), DemoEnd.Lift("Summit Express"), Points(
                1015, 430, 990, 418, 960, 405, 930, 396, 910, 391)),
            new DemoTrail("Lodge Link", DifficultyLevel.Green, 10, DemoEnd.LiftBottom("Summit Express"), DemoEnd.Lift("Schoolhouse Double"), Points(
                915, 417, 945, 413, 975, 408, 1003, 404, 1028, 401)),
            new DemoTrail("Ridge Link", DifficultyLevel.Green, 10, DemoEnd.LiftBottom("Summit Express"), DemoEnd.Lift("West Ridge Quad"), Points(
                893, 420, 860, 410, 830, 400, 800, 393, 775, 390)),
        };

    }
}
