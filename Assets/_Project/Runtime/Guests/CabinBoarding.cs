using ChairliftCo.Core.Lifts;
using ChairliftCo.Core.Spatial;
using ChairliftCo.Core.Terrain;
using ChairliftCo.Runtime.Construction;
using UnityEngine;

namespace ChairliftCo.Runtime.Guests
{
    /// <summary>
    /// How guests get into a gondola's cabins (D73, owner A11). The next cabinful does not wait in the lanes: as soon as a
    /// cabin has left they walk round the turning cabins onto the deck beside the doors, wait there two by two, and step in
    /// one after the other while the next cabin creeps past with its doors open. Drawing only: who boards and when stays
    /// with <see cref="LiftQueue"/> and <see cref="LiftOperation"/>; at the moment the simulation boards them they stand
    /// inside the cabin and show behind its glass from then on. Everything follows from the rope's travel, so a stopped
    /// lift holds them where they are.
    /// </summary>
    public static class CabinBoarding
    {
        const double WalkMetersPerSecond = 2.3;

        /// <summary>One guest leaves the lane, and one steps through the doors, this long after the one before.</summary>
        const double FileSeconds = 0.2;
        const double StepInSeconds = 0.8;

        /// <summary>The first steps in this long before the cabin reaches the load point.</summary>
        const double DoorsSeconds = 2.4;

        /// <summary>Top of the deck and floor of a cabin over the snow, meters.</summary>
        const float DeckMeters = 0.10f;
        const float FloorMeters = (float)(LiftDisplayLine.BoardingRopeMeters + CabinMeshFactory.RopeRaiseMeters) - CabinMeshFactory.FloorMeters;

        /// <summary>Whether the guest at this place in the queue waits on the deck rather than in the lanes.</summary>
        public static bool OnDeck(BuiltLift lift, int place) => place < DeckPlaces(lift);

        /// <summary>Guests the deck holds: one cabinful; none at lifts with chairs.</summary>
        public static int DeckPlaces(BuiltLift lift) => lift.Preset.Carrier == LiftCarrier.Cabin && lift.Report.LowerStation.HasValue ? lift.Preset.Seats : 0;

        /// <summary>Where on the deck the guest at this place waits: two by two, the first at the load point.</summary>
        public static MapPoint DeckSpot(BuiltLift lift, int place) => At(lift, 3.2 - 0.75 * (place / 2), Doors(lift) + 0.45 + 0.6 * (place % 2));

        /// <summary>Seconds until the next cabin is at the load point.</summary>
        public static double SecondsToCabin(LiftOperation op)
        {
            double passes = (op.TravelMeters - op.Capacity.LoadDistanceMeters) / op.Chairs.SpacingMeters;
            return (1.0 - (passes - System.Math.Floor(passes))) * op.Chairs.HeadwaySeconds;
        }

        /// <summary>
        /// Where the guest at a place on the deck is drawn now: on the way there from its place in the lane
        /// (<paramref name="lane"/>), waiting, or stepping in. <paramref name="joinedSeconds"/> is when it joined the queue.
        /// </summary>
        public static GuestPose Pose(BuiltLift lift, int place, MapPoint lane, double joinedSeconds, TerrainQuery query)
        {
            var op = lift.Operation;
            double until = SecondsToCabin(op), since = op.Chairs.HeadwaySeconds - until;
            var spot = DeckSpot(lift, place);
            var corner = At(lift, -4.8, Doors(lift) + 0.75);
            double first = Distance(lane, corner), whole = first + Distance(corner, spot);
            double walked = System.Math.Max(0.0, System.Math.Min(since, op.Seconds - joinedSeconds) - place * FileSeconds) * WalkMetersPerSecond;
            var station = lift.Report.LowerStation.Value;
            var toDoors = new Vector2(-(float)station.UpSideEast, -(float)station.UpSideNorth);
            if (walked < whole)
            {
                bool leaving = walked < first;
                var from = leaving ? lane : corner;
                var to = leaving ? corner : spot;
                double length = leaving ? first : whole - first, t = (leaving ? walked : walked - first) / System.Math.Max(1e-6, length);
                var way = new Vector2((float)(to.East - from.East), (float)(to.North - from.North));
                return Stand(query, Between(from, to, t), way, leaving ? 0f : DeckMeters * Mathf.Clamp01((float)(3.0 * t)));
            }

            double step = op.State == LiftState.Open ? (DoorsSeconds - place * FileSeconds - until) / StepInSeconds : 0.0;
            if (step <= 0.0) return Stand(query, spot, toDoors, DeckMeters);
            float s = Mathf.SmoothStep(0f, 1f, (float)System.Math.Min(1.0, step));
            var load = station.Find(StationAnchorKind.Load).Value.Point;
            double behind = until * LiftDisplayPace.StationMetersPerSecond;
            var cabin = new MapPoint(load.East - station.UphillEast * behind, load.North - station.UphillNorth * behind);
            return Stand(query, Between(spot, cabin, s), toDoors, Mathf.Lerp(DeckMeters, FloorMeters, s));
        }

        /// <summary>Distance from the line's axis to the doors of a cabin on the up strand.</summary>
        static double Doors(BuiltLift lift) => lift.Report.LowerStation.Value.BullwheelRadiusMeters + CabinMeshFactory.HalfWidth + 0.1;

        static MapPoint At(BuiltLift lift, double uphill, double right)
        {
            var s = lift.Report.LowerStation.Value;
            return new MapPoint(s.Center.East + s.UphillEast * uphill + s.UpSideEast * right, s.Center.North + s.UphillNorth * uphill + s.UpSideNorth * right);
        }

        static MapPoint Between(MapPoint a, MapPoint b, double t) => new MapPoint(a.East + (b.East - a.East) * t, a.North + (b.North - a.North) * t);

        static double Distance(MapPoint a, MapPoint b) => System.Math.Sqrt((a.East - b.East) * (a.East - b.East) + (a.North - b.North) * (a.North - b.North));

        static GuestPose Stand(TerrainQuery query, MapPoint p, Vector2 facing, float up)
        {
            var world = query.Field.Frame.MapToWorld(p, query.HeightAt(p) + GuestTraffic.SurfaceLiftMeters + up);
            return new GuestPose(new Vector3((float)world.X, (float)world.Y, (float)world.Z), Mathf.Atan2(facing.x, facing.y) * Mathf.Rad2Deg);
        }
    }
}
