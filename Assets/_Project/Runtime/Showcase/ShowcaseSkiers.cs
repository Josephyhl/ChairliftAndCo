using System;
using System.Collections.Generic;
using ChairliftCo.Core.Buildings;
using ChairliftCo.Core.Guests;
using ChairliftCo.Core.Spatial;
using ChairliftCo.Core.Terrain;
using ChairliftCo.Core.Trails;
using ChairliftCo.Runtime.Guests;
using ChairliftCo.Runtime.Spatial;
using UnityEngine;

namespace ChairliftCo.Runtime.Showcase
{
    /// <summary>
    /// The people behind the main menu (12B.2): each skis down one trail after another, forever, and a few stand about before the lodge.
    /// They move by the game's own rules for turns, speed and keeping apart (<see cref="GuestMovement"/>), but they are nobody's guests: no
    /// tickets, no needs, no lines. The same people ski the same way every time.
    /// </summary>
    public sealed class ShowcaseSkiers
    {
        const int Seed = 20261227;
        const double TickSeconds = 0.1, MetersEach = 45.0;
        const int LeastOnTrail = 2, MostOnTrail = 22, Idle = 14;

        /// <summary>Somebody who stands does not lean and does not move.</summary>
        readonly List<(Guest Who, GuestPose Pose)> _standing = new List<(Guest, GuestPose)>();

        readonly GuestMovement _movement = new GuestMovement(TickSeconds) { Spacing = new GuestSpacing() };
        readonly List<GuestArrival> _arrived = new List<GuestArrival>();
        readonly List<GuestRoute> _runs = new List<GuestRoute>();
        readonly List<Guest> _skiing = new List<Guest>();
        readonly GuestFiguresView _figures;
        readonly TerrainQuery _ground;
        readonly Transform _place;
        double _owed;

        public ShowcaseSkiers(TerrainQuery ground, IReadOnlyList<BuiltTrail> trails, FacilitySite lodge, Material material, Transform place)
        {
            _ground = ground;
            _place = place;
            _figures = new GuestFiguresView(material, place);
            foreach (var trail in trails)
            {
                var run = GuestRoute.FromTrail(trail, ground);
                _runs.Add(run);
                int many = Mathf.Clamp((int)(run.LengthMeters / MetersEach), LeastOnTrail, MostOnTrail);
                for (int i = 0; i < many; i++)
                {
                    var guest = GuestRoster.Create(Seed, _skiing.Count + 1);
                    _skiing.Add(guest);
                    Send(guest, run, run.LengthMeters * (i + 0.5 * Share(guest.Id)) / many);
                }
            }

            if (lodge != null) Gather(lodge.Footprint);
        }

        public int Count => _skiing.Count + _standing.Count;

        /// <summary>Moves everybody on and draws them.</summary>
        public void Step(double seconds)
        {
            _owed += seconds;
            while (_owed >= TickSeconds)
            {
                _owed -= TickSeconds;
                _arrived.Clear();
                _movement.Tick(_arrived);
                foreach (var a in _arrived) Send(_skiing[a.GuestId - 1], _runs[(int)((a.GuestId * 7 + a.Tick) % _runs.Count)], 0.0);
            }

            double part = _owed / TickSeconds;
            _figures.BeginFrame();
            foreach (var guest in _skiing)
                if (_movement.TryGetProgress(guest.Id, out var at))
                    _figures.Show(guest, On(at.Route, at.InterpolatedDistance(part), at.SpeedMetersPerSecond, at.Turns, at.InterpolatedShift(part)));
            foreach (var (who, pose) in _standing) _figures.Show(who, pose);
            _figures.EndFrame();
        }

        public void Destroy() => _figures.Destroy();

        void Send(Guest guest, GuestRoute run, double from)
        {
            var pace = GuestPace.For(Seed, guest.Id, guest.Skill);
            _movement.Begin(guest.Id, run, pace.MinMetersPerSecond, from, GuestTurns.For(Seed, guest.Id, guest.Skill, run.WidthMeters), pace);
        }

        /// <summary>On the snow, along the line of the turns, tipped with the slope and leaning into the turn.</summary>
        GuestPose On(GuestRoute run, double meters, double speed, GuestTurns turns, double shift)
        {
            const double Half = 2.0;
            var at = turns.PointOn(run, meters, shift);
            MapPoint above = turns.PointOn(run, Math.Max(0.0, meters - Half), shift), below = turns.PointOn(run, Math.Min(run.LengthMeters, meters + Half), shift);
            double way = Math.Sqrt((below.East - above.East) * (below.East - above.East) + (below.North - above.North) * (below.North - above.North));
            double pitch = way > 1e-6 ? Math.Atan2(_ground.HeightAt(above) - _ground.HeightAt(below), way) * 180.0 / Math.PI : 0.0;
            return new GuestPose(World(at), (float)turns.HeadingOn(run, meters), (float)pitch, (float)GuestLean.Degrees(speed, turns.TurnRadiusOn(run, meters)));
        }

        /// <summary>Twos and threes on the packed snow before the doors.</summary>
        void Gather(FacilityFootprint lodge)
        {
            double aside = lodge.Spec.WidthMeters * 0.55;
            for (int i = 0; i < Idle; i++)
            {
                var guest = GuestRoster.Create(Seed, _skiing.Count + 1 + i);
                int group = i / 3;
                double angle = i * 2.2, out_ = 0.5 * lodge.Spec.DepthMeters + 9.0 + 12.0 * Share(group * 5 + 1), along = aside * (2.0 * Share(group * 5 + 2) - 1.0);
                double east = out_ + 1.3 * Math.Cos(angle), side = along + 1.3 * Math.Sin(angle);
                var at = new MapPoint(lodge.Center.East + lodge.FacingEast * east - lodge.FacingNorth * side, lodge.Center.North + lodge.FacingNorth * east + lodge.FacingEast * side);
                _standing.Add((guest, new GuestPose(World(at), (float)(360.0 * Share(guest.Id)))));
            }
        }

        Vector3 World(MapPoint at) => _place.TransformPoint(_ground.Field.Frame.MapToWorld(at, _ground.HeightAt(at) + GuestTraffic.SurfaceLiftMeters).ToVector3());

        /// <summary>0–1, always the same for a number.</summary>
        static double Share(int n) => (n * 0.61803398875) % 1.0;
    }
}
