using System;
using ChairliftCo.Core.Spatial;
using ChairliftCo.Core.Terrain;

namespace ChairliftCo.Core.Viewing
{
    /// <summary>Why a <see cref="TerrainPick"/> has no terrain point.</summary>
    public enum PickFailure
    {
        /// <summary>The pick is valid.</summary>
        None,
        /// <summary>No terrain or no camera to pick with.</summary>
        NoTerrain,
        /// <summary>The ray missed the map: sky, off the map edge, or beyond the far distance.</summary>
        Miss,
        /// <summary>The pointer is over user interface, which takes precedence over the terrain.</summary>
        BlockedByUi,
    }

    /// <summary>How the land at a picked point is set aside (Step 2.5 exclusion zones).</summary>
    public enum LandUse
    {
        Open,
        /// <summary>A protected starter site (base pad, starter lift line, top station).</summary>
        Protected,
        /// <summary>A clearing cut for a trail or lift; trees are kept out but construction is allowed.</summary>
        Cleared,
    }

    /// <summary>
    /// The terrain under a pointer: an explicit invalid result on a miss, otherwise the exact hit with
    /// its map point, elevation, rendered surface normal, slope and land use.
    /// </summary>
    /// <remarks>
    /// <see cref="IsValid"/> only says the ray met the terrain. Whether something may be built there is a
    /// separate question (<see cref="IsOnProtectedLand"/> now; construction rules decide it later), so
    /// protected land can still be picked and inspected.
    /// </remarks>
    public readonly struct TerrainPick
    {
        TerrainPick(PickFailure failure)
        {
            Failure = failure;
            World = default;
            Point = default;
            Elevation = double.NaN;
            Normal = default;
            Inspection = default;
            Land = LandUse.Open;
            ZoneName = null;
        }

        internal TerrainPick(Vector3d world, MapPoint point, double elevation, Vector3d normal,
            TerrainInspection inspection, LandUse land, string zoneName)
        {
            Failure = PickFailure.None;
            World = world;
            Point = point;
            Elevation = elevation;
            Normal = normal;
            Inspection = inspection;
            Land = land;
            ZoneName = zoneName;
        }

        public static TerrainPick Invalid(PickFailure reason)
        {
            if (reason == PickFailure.None) throw new ArgumentOutOfRangeException(nameof(reason), reason, "An invalid pick needs a reason.");
            return new TerrainPick(reason);
        }

        public bool IsValid => Failure == PickFailure.None;
        public PickFailure Failure { get; }

        /// <summary>Hit position in world meters (X east, Y up, Z north; origin at the map center).</summary>
        public Vector3d World { get; }

        /// <summary>Hit position in map meters (origin at the south-west corner).</summary>
        public MapPoint Point { get; }

        /// <summary>Terrain height at <see cref="Point"/> (the rendered surface), meters.</summary>
        public double Elevation { get; }

        /// <summary>Upward unit normal of the rendered triangle under the hit.</summary>
        public Vector3d Normal { get; }

        /// <summary>The same inspection the panel shows: nearest sample, its slope, grade, aspect and band.</summary>
        public TerrainInspection Inspection { get; }

        /// <summary>Slope at the nearest sample over the terrain's slope window, degrees.</summary>
        public double SlopeDegrees => Inspection.Slope.InclinationDegrees;

        /// <summary>Downhill bearing at the nearest sample, degrees clockwise from north; NaN where flat.</summary>
        public double AspectDegrees => Inspection.Slope.HasAspect ? Inspection.Slope.AspectDegrees : double.NaN;

        /// <summary>Inclination of the rendered triangle under the hit, degrees.</summary>
        public double SurfaceSlopeDegrees => IsValid ? Math.Acos(Math.Min(1.0, Normal.Y)) * (180.0 / Math.PI) : double.NaN;

        public LandUse Land { get; }

        /// <summary>Name of the exclusion zone at the point; null on open land.</summary>
        public string ZoneName { get; }

        public bool IsOnProtectedLand => IsValid && Land == LandUse.Protected;
    }

    /// <summary>
    /// The one terrain picking path (D30): a ray against the displayed terrain, turned into a
    /// <see cref="TerrainPick"/>. Used by the inspection panel, camera zoom and construction input.
    /// </summary>
    /// <remarks>Allocation-free per pick: the ground-height callback is created once.</remarks>
    public sealed class TerrainPicker
    {
        readonly MapFrame _frame;
        readonly Func<double, double, double> _groundHeight;

        /// <param name="query">The displayed terrain.</param>
        /// <param name="slopeWindowMeters">Window over which slope is measured (as the overlay and panel do).</param>
        /// <param name="stepMeters">Ray march step; ridges thinner than this can be skipped.</param>
        public TerrainPicker(TerrainQuery query, double slopeWindowMeters, double stepMeters = 2.0)
        {
            Query = query ?? throw new ArgumentNullException(nameof(query));
            if (!(slopeWindowMeters > 0.0)) throw new ArgumentOutOfRangeException(nameof(slopeWindowMeters), slopeWindowMeters, "Window must be positive.");
            if (!(stepMeters > 0.0)) throw new ArgumentOutOfRangeException(nameof(stepMeters), stepMeters, "Step must be positive.");
            _frame = query.Field.Frame;
            SlopeWindowMeters = slopeWindowMeters;
            StepMeters = stepMeters;
            _groundHeight = GroundHeight;
        }

        public TerrainQuery Query { get; }
        public double SlopeWindowMeters { get; }
        public double StepMeters { get; }

        /// <summary>Terrain height under world (x, z); NaN off the map.</summary>
        public double GroundHeight(double worldX, double worldZ)
        {
            var map = _frame.WorldToMap(new WorldPosition(worldX, 0.0, worldZ));
            return Query.TryGetHeight(map, out double h) ? h : double.NaN;
        }

        /// <summary>First point where the ray meets the terrain, within <paramref name="maxDistance"/>.</summary>
        public bool TryRaycast(Vector3d origin, Vector3d direction, double maxDistance, out Vector3d hit) =>
            TerrainRaycast.TryCast(origin, direction, _groundHeight, maxDistance, out hit, StepMeters);

        /// <summary>Picks along a world ray; <paramref name="exclusions"/> (optional) gives the land use.</summary>
        public TerrainPick Pick(Vector3d origin, Vector3d direction, double maxDistance, ExclusionMask exclusions = null)
        {
            if (!TryRaycast(origin, direction, maxDistance, out var hit)) return TerrainPick.Invalid(PickFailure.Miss);
            var map = _frame.WorldToMap(new WorldPosition(hit.X, hit.Y, hit.Z));
            return _frame.Contains(map) ? PickAt(map, exclusions) : TerrainPick.Invalid(PickFailure.Miss);
        }

        /// <summary>Picks a map point directly (its world position sits on the rendered surface).</summary>
        public TerrainPick PickAt(MapPoint point, ExclusionMask exclusions = null)
        {
            if (!Query.TryGetHeight(point, out double elevation)) return TerrainPick.Invalid(PickFailure.Miss);
            var world = _frame.MapToWorld(point, elevation);
            var land = LandUse.Open;
            string zoneName = null;
            if (exclusions != null && exclusions.TryFindZone(point, out var zone))
            {
                land = zone.Kind == ExclusionKind.Protected ? LandUse.Protected : LandUse.Cleared;
                zoneName = zone.Name;
            }

            return new TerrainPick(new Vector3d(world.X, world.Y, world.Z), point, elevation, Query.SurfaceNormalAt(point),
                TerrainInspector.Inspect(Query, point, SlopeWindowMeters), land, zoneName);
        }
    }
}
