using System;
using System.Collections.Generic;
using ChairliftCo.Core.Buildings;
using ChairliftCo.Core.Guests;
using ChairliftCo.Core.Lifts;
using ChairliftCo.Core.Routing;
using ChairliftCo.Core.Snow;
using ChairliftCo.Core.Spatial;
using ChairliftCo.Core.Trails;
using UnityEngine;

namespace ChairliftCo.Runtime.Interface
{
    /// <summary>Where things are in the world: what the camera goes to, what a click hits and where outlines are drawn.</summary>
    public sealed class Places
    {
        /// <summary>From how far the camera looks at a guest, meters.</summary>
        public const double GuestDistance = 60.0;

        /// <summary>A line or ribbon over the snow; left and right edge are the same for a line.</summary>
        public sealed class Shape
        {
            public Vector3[] Left, Right;
            public Vector3 Middle;
        }

        const double StepMeters = 9.0;
        const float AboveSnow = 0.7f;

        readonly UiContext _ui;
        readonly Dictionary<BuiltTrail, Shape> _trails = new Dictionary<BuiltTrail, Shape>();
        readonly Dictionary<BuiltTrail, Shape[]> _stretches = new Dictionary<BuiltTrail, Shape[]>();
        readonly Dictionary<BuiltLift, Shape> _lifts = new Dictionary<BuiltLift, Shape>();

        public Places(UiContext ui) => _ui = ui;

        public Vector3 OnSnow(MapPoint p, float above = 0f)
        {
            var world = _ui.Terrain.HeightField.Frame.MapToWorld(p, _ui.Terrain.Query.HeightAt(p) + above);
            return new Vector3((float)world.X, (float)world.Y, (float)world.Z);
        }

        /// <summary>Where a guest is seen now, at its feet: on the snow, on a chair or at the building it is in; null when not at the resort.</summary>
        public Vector3? Of(Guest guest)
        {
            if (guest == null) return null;
            switch (guest.State)
            {
                case GuestState.Expected:
                case GuestState.Departed:
                    return null;
                case GuestState.Riding:
                {
                    var lifts = _ui.Lifts.Lifts.Lifts;
                    for (int i = 0; i < lifts.Count; i++)
                    {
                        if (!lifts[i].Operation.TryFindRider(guest.Id, out int chair, out _)) continue;
                        var view = _ui.Lifts.BuiltView(i);
                        if (view == null || chair >= view.ChairsShown) return Of(lifts[i]).Middle;
                        return view.Chair(chair).transform.position + Vector3.down * 2.6f;
                    }

                    return null;
                }
                case GuestState.InService:
                {
                    var site = SiteOf(guest);
                    if (site != null) return OnSnow(site.Footprint.Entrance);
                    break;
                }
            }

            var figure = _ui.Traffic.View?.Figure(guest.Id);
            if (figure != null && figure.activeSelf) return figure.transform.position;
            return _ui.Traffic.PositionOf(guest.Id) is MapPoint at ? OnSnow(at) : (Vector3?)null;
        }

        /// <summary>The building a guest is served in now.</summary>
        public FacilitySite SiteOf(Guest guest) => _ui.Traffic.EatingAt(guest.Id)?.Site ?? _ui.Buildings.TicketWindows.InLineAt(guest.Id)?.Site ?? _ui.Buildings.Rentals.InLineAt(guest.Id)?.Site;

        /// <summary>A trail as a ribbon of its width.</summary>
        public Shape Of(BuiltTrail trail)
        {
            if (_trails.TryGetValue(trail, out var shape)) return shape;
            return _trails[trail] = Ribbon(Thin(trail.Centerline), trail.WidthMeters);
        }

        /// <summary>The same ribbon cut into the stretches its snow is counted in, top first.</summary>
        public Shape[] StretchesOf(BuiltTrail trail, IReadOnlyList<SnowSegmentView> segments)
        {
            if (_stretches.TryGetValue(trail, out var shapes) && shapes.Length == segments.Count) return shapes;
            shapes = new Shape[segments.Count];
            for (int i = 0; i < shapes.Length; i++)
            {
                double from = segments[i].FromMeters, to = segments[i].ToMeters;
                int pieces = Math.Max(1, (int)Math.Ceiling((to - from) / StepMeters));
                var line = new MapPoint[pieces + 1];
                for (int k = 0; k <= pieces; k++) line[k] = ResortGraph.PointAlong(trail.Centerline, from + (to - from) * k / pieces);
                shapes[i] = Ribbon(line, trail.WidthMeters);
            }

            return _stretches[trail] = shapes;
        }

        Shape Ribbon(IReadOnlyList<MapPoint> points, double width)
        {
            var shape = new Shape { Left = new Vector3[points.Count], Right = new Vector3[points.Count] };
            double half = 0.5 * width;
            for (int i = 0; i < points.Count; i++)
            {
                MapPoint a = points[Math.Max(0, i - 1)], b = points[Math.Min(points.Count - 1, i + 1)], p = points[i];
                double east = b.East - a.East, north = b.North - a.North, length = Math.Max(1e-6, Math.Sqrt(east * east + north * north));
                double sideEast = -north / length * half, sideNorth = east / length * half;
                shape.Left[i] = OnSnow(new MapPoint(p.East + sideEast, p.North + sideNorth), AboveSnow);
                shape.Right[i] = OnSnow(new MapPoint(p.East - sideEast, p.North - sideNorth), AboveSnow);
            }

            int middle = points.Count / 2;
            shape.Middle = (shape.Left[middle] + shape.Right[middle]) * 0.5f;
            return shape;
        }

        static List<MapPoint> Thin(IReadOnlyList<MapPoint> line)
        {
            var points = new List<MapPoint>();
            double since = double.PositiveInfinity;
            for (int i = 0; i < line.Count; i++)
            {
                if (i > 0) since += Math.Sqrt((line[i].East - line[i - 1].East) * (line[i].East - line[i - 1].East) + (line[i].North - line[i - 1].North) * (line[i].North - line[i - 1].North));
                if (since < StepMeters && i < line.Count - 1) continue;
                points.Add(line[i]);
                since = 0.0;
            }

            return points;
        }

        /// <summary>A lift's rope from station to station, over its towers.</summary>
        public Shape Of(BuiltLift lift)
        {
            if (_lifts.TryGetValue(lift, out var shape)) return shape;
            var samples = lift.Report.Profile.Samples;
            var towers = lift.Report.Towers;
            var frame = _ui.Terrain.HeightField.Frame;
            var line = new List<Vector3>();
            for (int i = 0; i < samples.Count; i++)
            {
                if (i % 5 != 0 && i != samples.Count - 1) continue;
                var world = frame.MapToWorld(samples[i].Point, towers != null ? towers.LineAt(samples[i].DistanceMeters) : samples[i].LineMeters);
                line.Add(new Vector3((float)world.X, (float)world.Y, (float)world.Z));
            }

            shape = new Shape { Left = line.ToArray(), Middle = line[line.Count / 2] };
            shape.Right = shape.Left;
            return _lifts[lift] = shape;
        }

        /// <summary>The lower or upper station of a lift, at half its height.</summary>
        public Bounds StationOf(BuiltLift lift, bool upper)
        {
            var at = OnSnow((upper ? lift.Upper : lift.Lower).Center, 4f);
            return new Bounds(at, new Vector3(13f, 9f, 13f));
        }

        /// <summary>The box around a building, turned as it stands.</summary>
        public (Vector3 Center, Quaternion Turn, Vector3 Size) BoxOf(FacilitySite site)
        {
            float height = site.Kind switch
            {
                FacilityKind.Lodge => 13f,
                FacilityKind.Restaurant => 10.5f,
                FacilityKind.RentalShop => 8f,
                FacilityKind.TicketOffice => 6f,
                _ => 2.4f,
            };
            var model = _ui.Buildings.Models?.BuildingOf(site);
            Vector3 foot = model != null ? model.transform.position : OnSnow(site.Footprint.Center);
            var turn = Quaternion.Euler(0f, (float)site.Footprint.FacingDegrees, 0f);
            return (foot + Vector3.up * height * 0.5f, turn, new Vector3((float)site.Spec.WidthMeters, height, (float)site.Spec.DepthMeters));
        }

        /// <summary>Where the camera looks when it goes to something, and from how far; null when it is nowhere to be seen.</summary>
        public (Vector3 Place, double Distance)? View(object target)
        {
            switch (target)
            {
                case Guest guest: return Of(guest) is Vector3 at ? (at, GuestDistance) : ((Vector3, double)?)null;
                case BuiltLift lift:
                {
                    var rope = Of(lift).Left;
                    return (Of(lift).Middle, Math.Clamp(1.25 * Vector3.Distance(rope[0], rope[rope.Length - 1]), 220.0, 900.0));
                }
                case BuiltTrail trail:
                {
                    var side = Of(trail).Left;
                    return (Of(trail).Middle, Math.Clamp(1.2 * Vector3.Distance(side[0], side[side.Length - 1]), 200.0, 850.0));
                }
                case FacilitySite site: return (OnSnow(site.Footprint.Center), site.Kind == FacilityKind.ParkingLot ? 230.0 : 110.0);
                default: return null;
            }
        }

        /// <summary>Forgets what no longer stands.</summary>
        public void Forget(object gone)
        {
            if (gone is BuiltTrail trail)
            {
                _trails.Remove(trail);
                _stretches.Remove(trail);
            }

            if (gone is BuiltLift lift) _lifts.Remove(lift);
        }
    }
}
