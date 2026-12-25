using System;
using System.Globalization;

namespace ChairliftCo.Core.Spatial
{
    /// <summary>
    /// A point in world space, in meters. X points east, Y up (elevation above sea level), Z north.
    /// Matches Unity's axes (+X right, +Y up, +Z forward).
    /// </summary>
    public readonly struct WorldPosition : IEquatable<WorldPosition>
    {
        public readonly double X;
        public readonly double Y;
        public readonly double Z;

        public WorldPosition(double x, double y, double z)
        {
            X = x;
            Y = y;
            Z = z;
        }

        public bool Equals(WorldPosition other) => X.Equals(other.X) && Y.Equals(other.Y) && Z.Equals(other.Z);
        public override bool Equals(object obj) => obj is WorldPosition other && Equals(other);
        public override int GetHashCode() => (X, Y, Z).GetHashCode();
        public static bool operator ==(WorldPosition a, WorldPosition b) => a.Equals(b);
        public static bool operator !=(WorldPosition a, WorldPosition b) => !a.Equals(b);

        public override string ToString() =>
            string.Format(CultureInfo.InvariantCulture, "World(x {0:0.###} m, y {1:0.###} m, z {2:0.###} m)", X, Y, Z);
    }

    /// <summary>
    /// A horizontal point in map space, in meters east and north of the map's south-west corner.
    /// Inside the map both values lie in [0, <see cref="MapFrame.SizeMeters"/>].
    /// </summary>
    public readonly struct MapPoint : IEquatable<MapPoint>
    {
        public readonly double East;
        public readonly double North;

        public MapPoint(double east, double north)
        {
            East = east;
            North = north;
        }

        public bool Equals(MapPoint other) => East.Equals(other.East) && North.Equals(other.North);
        public override bool Equals(object obj) => obj is MapPoint other && Equals(other);
        public override int GetHashCode() => (East, North).GetHashCode();
        public static bool operator ==(MapPoint a, MapPoint b) => a.Equals(b);
        public static bool operator !=(MapPoint a, MapPoint b) => !a.Equals(b);

        public override string ToString() =>
            string.Format(CultureInfo.InvariantCulture, "Map(east {0:0.###} m, north {1:0.###} m)", East, North);
    }

    /// <summary>
    /// A fractional position in sample-grid units. Column counts samples eastward, row northward;
    /// integer values land exactly on samples.
    /// </summary>
    public readonly struct GridPoint : IEquatable<GridPoint>
    {
        public readonly double Column;
        public readonly double Row;

        public GridPoint(double column, double row)
        {
            Column = column;
            Row = row;
        }

        public bool Equals(GridPoint other) => Column.Equals(other.Column) && Row.Equals(other.Row);
        public override bool Equals(object obj) => obj is GridPoint other && Equals(other);
        public override int GetHashCode() => (Column, Row).GetHashCode();
        public static bool operator ==(GridPoint a, GridPoint b) => a.Equals(b);
        public static bool operator !=(GridPoint a, GridPoint b) => !a.Equals(b);

        public override string ToString() =>
            string.Format(CultureInfo.InvariantCulture, "Grid(column {0:0.####}, row {1:0.####})", Column, Row);
    }

    /// <summary>
    /// Integer index of one terrain sample. Column 0 is the west edge, row 0 the south edge.
    /// </summary>
    public readonly struct GridCoord : IEquatable<GridCoord>
    {
        public readonly int Column;
        public readonly int Row;

        public GridCoord(int column, int row)
        {
            Column = column;
            Row = row;
        }

        public bool Equals(GridCoord other) => Column == other.Column && Row == other.Row;
        public override bool Equals(object obj) => obj is GridCoord other && Equals(other);
        public override int GetHashCode() => (Column, Row).GetHashCode();
        public static bool operator ==(GridCoord a, GridCoord b) => a.Equals(b);
        public static bool operator !=(GridCoord a, GridCoord b) => !a.Equals(b);

        public override string ToString() => $"Sample(column {Column}, row {Row})";
    }
}
