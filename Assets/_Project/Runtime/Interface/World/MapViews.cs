using System;
using System.Collections.Generic;
using ChairliftCo.Core.Guests;
using ChairliftCo.Core.Lifts;
using ChairliftCo.Core.Overview;
using ChairliftCo.Core.Snow;
using ChairliftCo.Core.Spatial;
using ChairliftCo.Core.Trails;
using UnityEngine;

namespace ChairliftCo.Runtime.Interface
{
    public enum MapView
    {
        None,
        Steepness,
        Difficulty,
        Connections,
        Crowding,
        Waits,

        /// <summary>What the snow is like, stretch by stretch, and how deep it lies (Step 10.3).</summary>
        Snow,
        SnowDepth,

        /// <summary>Where snow guns stand and run, and what the snowcats have done and will do (Step 10.11).</summary>
        Snowmaking,
        Grooming,
    }

    /// <summary>What the map views show (Steps 11.5–11.7, D96): the color of every trail and lift and the signs over them. It only reads.</summary>
    public sealed class MapViews
    {
        public sealed class Sign
        {
            public Vector3 At;
            public string Icon, Text, Small;
            public DifficultyLevel? Level;
            public Color Color = Color.white;

            /// <summary>Shown even where another sign is.</summary>
            public bool Always;
        }

        public static readonly Color Fine = Palette.Hex(0x3FC380), Careful = Palette.Hex(0xFFB02E), Trouble = Palette.Hex(0xEF4F4F), Nothing = Palette.Hex(0x9DB2CB);

        /// <summary>Waits up to these are short, bearable, and from there on long.</summary>
        public const double ShortWaitSeconds = 180.0, LongWaitSeconds = ResortWatch.LongWaitSeconds;

        readonly UiContext _ui;
        readonly List<(Places.Shape, Color, bool)> _colored = new List<(Places.Shape, Color, bool)>();
        readonly List<Sign> _signs = new List<Sign>();

        public MapViews(UiContext ui) => _ui = ui;

        public MapView Current { get; private set; }

        /// <summary>Ribbons (trails) and lines (lifts) with their colors.</summary>
        public IReadOnlyList<(Places.Shape Shape, Color Color, bool Line)> Colored => _colored;

        public IReadOnlyList<Sign> Signs => _signs;

        public bool Draws => _colored.Count > 0 || _signs.Count > 0;

        public void Show(MapView view)
        {
            if (Current == MapView.Steepness || view == MapView.Steepness) _ui.Terrain.SetSlopeOverlayVisible(view == MapView.Steepness);
            Current = view;
            Refresh();
        }

        /// <summary>Skiers on each trail now, by trail id.</summary>
        public static Dictionary<int, int> Skiers(UiContext ui)
        {
            var at = new List<MapPoint>();
            foreach (var guest in ui.Guests.Roster.Guests)
                if (guest.State == GuestState.Skiing && ui.Traffic.PositionOf(guest.Id) is MapPoint p)
                    at.Add(p);
            return TrailCrowds.Count(ui.Trails.Network, at);
        }

        public static Color ColorOf(CrowdLevel level) => level == CrowdLevel.Empty ? Nothing : level == CrowdLevel.Quiet ? Fine : level == CrowdLevel.Busy ? Careful : Trouble;

        public static Color ColorOfWait(double seconds) => seconds < ShortWaitSeconds ? Fine : seconds < LongWaitSeconds ? Careful : Trouble;

        /// <summary>What is wrong with where a trail leads; null when guests ski it and get on from its end.</summary>
        public static string Problem(UiContext ui, BuiltTrail trail, HashSet<int> skied)
        {
            if (trail.End.Kind == TrailEndKind.Open) return "ends in the open";
            var snow = ui.Operations?.Snow.Of(trail.Id);
            if (snow != null && !snow.IsOpen) return snow.Care.Closed ? "you keep it closed" : "too little snow";
            if (!skied.Contains(trail.Id)) return "nobody gets here";
            return null;
        }

        public void Refresh()
        {
            _colored.Clear();
            _signs.Clear();
            // The readouts for development switch the steepness on the terrain itself.
            if (Current == MapView.Steepness && !_ui.Terrain.SlopeOverlayVisible) Current = MapView.None;
            else if (Current == MapView.None && _ui.Terrain.SlopeOverlayVisible) Current = MapView.Steepness;
            switch (Current)
            {
                case MapView.Difficulty: Difficulty(); break;
                case MapView.Connections: Connections(); break;
                case MapView.Crowding: Crowding(); break;
                case MapView.Waits: Waits(); break;
                case MapView.Snow: Snow(s => ColorOf(s.Condition), t => (Words.Condition(t.MainCondition(_ui.Operations.Snow.Settings)), ColorOf(t.MainCondition(_ui.Operations.Snow.Settings)))); break;
                case MapView.SnowDepth: Snow(s => ColorOfDepth(s.DepthCm, _ui.Operations.Snow.Of(s.TrailId).Need), t => (Kit.Of("{0:0} cm at its thinnest", t.ThinnestCm), ColorOfDepth(t.ThinnestCm, t.Need))); break;
                case MapView.Snowmaking: Snowmaking(); break;
                case MapView.Grooming: Grooming(); break;
            }

            // The longest and worst first: they keep their place when signs meet.
            _signs.Sort((a, b) => b.Always.CompareTo(a.Always));
        }

        IEnumerable<BuiltTrail> LongestFirst()
        {
            var trails = new List<BuiltTrail>(_ui.Trails.Network.Trails);
            trails.Sort((a, b) => b.Profile.SurfaceLengthMeters.CompareTo(a.Profile.SurfaceLengthMeters));
            return trails;
        }

        void Difficulty()
        {
            foreach (var trail in LongestFirst())
            {
                var shape = _ui.Places.Of(trail);
                _colored.Add((shape, DifficultyMark.ColorOf(trail.Difficulty.Level).Fade(0.72f), false));
                _signs.Add(new Sign { At = shape.Middle, Level = trail.Difficulty.Level, Text = trail.Name });
            }
        }

        public static Color ColorOf(SnowCondition condition) => condition switch
        {
            SnowCondition.Powder => Palette.Hex(0xA77BFF),
            SnowCondition.Groomed => Palette.Hex(0x3FC380),
            SnowCondition.Hardpack => Palette.Hex(0x9AA7B8),
            SnowCondition.Icy => Palette.Hex(0x3AA0FF),
            SnowCondition.Slush => Palette.Hex(0xF5D547),
            SnowCondition.ThinCover => Palette.Hex(0xEF4F4F),
            _ => Palette.Hex(0xFF9838),
        };

        /// <summary>By what the trail's difficulty asks for: too little to open, thin, fair, good.</summary>
        public static Color ColorOfDepth(double centimeters, SnowNeed need) =>
            centimeters < need.MinimumCm ? Trouble : centimeters < need.FairCm ? ColorOf(SnowCondition.Moguls) : centimeters < need.GoodCm ? ColorOf(SnowCondition.Slush) : Fine;

        /// <summary>The level of a stretch's snow gun: the better, the darker; 0 for none.</summary>
        public static Color ColorOfGun(int level) => level == 0 ? Nothing : Palette.Hex(level == 1 ? 0x8ED1FF : level == 2 ? 0x3AA0FF : 0x2459C9);

        void Snowmaking()
        {
            var mountain = _ui.Operations;
            if (mountain == null) return;
            var running = new Dictionary<int, int>();
            foreach (var gun in mountain.Snowmakers)
                if (gun.IsRunning) running[gun.TrailId] = running.TryGetValue(gun.TrailId, out int n) ? n + 1 : 1;
            string idle = SnowGunsPage.Why(mountain.Snowmaking.Limit);
            Snow(s => ColorOfGun(mountain.Snow.Of(s.TrailId).Care.Guns[s.Index]), t =>
            {
                if (!t.Care.HasGuns) return ("No snow guns", Nothing);
                if (running.TryGetValue(t.Trail.Id, out int n)) return (Kit.Count(n, "gun runs", "guns run"), Fine);
                if (t.Care.Target == SnowTarget.Off) return ("Snow guns switched off", Nothing);
                bool deep = t.ThinnestCm >= mountain.Snowmaking.Settings.TargetCm(t.Care);
                return (deep ? "Deep enough" : idle != null ? "Standing still: " + idle : "Standing still", deep || idle == null ? ColorOfGun(1) : Careful);
            }, "snowgun");
        }

        /// <summary>A stretch groomed this night or the last is green, a trail that is due amber, one no snowcat has time for red.</summary>
        void Grooming()
        {
            var mountain = _ui.Operations;
            if (mountain == null) return;
            var ahead = mountain.GroomingAhead();
            Color Due(TrailSnow t) => SnowcatsPage.Has(ahead.LeftOver, t) ? Trouble : SnowcatsPage.Has(ahead.Trails, t) ? Careful : Nothing;
            bool Fresh(TrailSnow t, int i) => t.LastGroomed(i) >= 0.0 && mountain.Hours - t.LastGroomed(i) < 24.0;
            Snow(s =>
            {
                var trail = mountain.Snow.Of(s.TrailId);
                return s.GroomedTonight >= 1.0 || Fresh(trail, s.Index) ? Fine : Due(trail);
            }, t =>
            {
                int fresh = 0;
                for (int i = 0; i < t.Segments.Count; i++) if (Fresh(t, i)) fresh++;
                if (fresh == t.Segments.Count) return ("Groomed", Fine);
                return fresh > 0 ? (Kit.Percent(fresh / (double)t.Segments.Count) + " groomed", Fine)
                    : Due(t) == Trouble ? ("No time for it next night", Trouble) : Due(t) == Careful ? ("Due next night", Careful) : (t.Care.Grooming == GroomingPolicy.Never ? "Never groomed" : "Not due", Nothing);
            }, "snowcat");
        }

        /// <summary>Every stretch of every trail in its own color, and what the trail comes to on a sign.</summary>
        void Snow(Func<SnowSegmentView, Color> colorOf, Func<TrailSnow, (string Text, Color Color)> tell, string icon = "snow")
        {
            if (_ui.Operations == null) return;
            foreach (var trail in LongestFirst())
            {
                var stretches = _ui.Places.StretchesOf(trail, _ui.Operations.SegmentsOf(trail.Id));
                foreach (var segment in _ui.Operations.SegmentsOf(trail.Id)) _colored.Add((stretches[segment.Index], colorOf(segment).Fade(0.78f), false));
                var (text, color) = tell(_ui.Operations.Snow.Of(trail.Id));
                _signs.Add(new Sign { At = _ui.Places.Of(trail).Middle, Icon = icon, Color = color, Text = trail.Name, Small = text });
            }
        }

        void Connections()
        {
            var skied = _ui.Traffic.OpenTrails();
            foreach (var trail in LongestFirst())
            {
                string problem = Problem(_ui, trail, skied);
                var shape = _ui.Places.Of(trail);
                var color = problem == null ? Fine : trail.End.Kind == TrailEndKind.Open ? Trouble : Careful;
                _colored.Add((shape, color.Fade(0.6f), false));
                if (problem != null) _signs.Add(new Sign { At = shape.Middle, Icon = "warning", Color = color, Text = trail.Name, Small = Words.Sentence(problem), Always = true });
            }

            var used = _ui.Traffic.LiftsInUse();
            foreach (var lift in _ui.Lifts.Lifts.Lifts)
            {
                bool good = used.Contains(lift);
                _colored.Add((_ui.Places.Of(lift), good ? Fine : Trouble, true));
                string why = good ? lift.Operation.State == LiftState.WindHold ? "On wind hold" : null : !lift.Operation.IsOpen ? "Not open" : LiftLoops.Find(lift, _ui.Trails.Network) == null ? "No run back down" : "Guests cannot get to it";
                _signs.Add(new Sign { At = _ui.Places.StationOf(lift, true).center, Icon = "lift", Color = !good ? Trouble : why != null ? Careful : Palette.Hex(0xFFCF5A), Text = lift.Name, Small = why, Always = why != null });
            }
        }

        void Crowding()
        {
            var skiers = Skiers(_ui);
            foreach (var trail in LongestFirst())
            {
                skiers.TryGetValue(trail.Id, out int n);
                double hectares = TrailCrowds.Hectares(trail);
                var level = TrailCrowds.Level(n, hectares);
                var shape = _ui.Places.Of(trail);
                _colored.Add((shape, ColorOf(level).Fade(level == CrowdLevel.Empty ? 0.4f : 0.7f), false));
                if (n > 0) _signs.Add(new Sign { At = shape.Middle, Icon = "guests", Color = ColorOf(level), Text = Kit.Count(n, "guest"), Small = Kit.Of("{0:0} per hectare", TrailCrowds.PerHectare(n, hectares)), Always = level == CrowdLevel.Crowded });
            }
        }

        void Waits()
        {
            foreach (var lift in _ui.Lifts.Lifts.Lifts)
            {
                var op = lift.Operation;
                bool open = op.State == LiftState.Open;
                double wait = ResortWatch.WaitOf(lift);
                var color = open ? ColorOfWait(wait) : Nothing;
                _colored.Add((_ui.Places.Of(lift), color, true));
                _signs.Add(new Sign
                {
                    At = _ui.Places.StationOf(lift, false).max, Icon = open ? "wait" : op.State == LiftState.WindHold ? "wind" : "pause", Color = color, Always = open && wait >= LongWaitSeconds,
                    Text = op.State == LiftState.WindHold ? lift.Name + " is on wind hold" : !open ? lift.Name + " is not running" : lift.Name + ": " + Kit.Wait(wait),
                    Small = op.Queue.TotalBoarded > 0 ? Kit.Number(op.Queue.Count) + " in line · measured today " + Kit.Span(op.Queue.MeanWaitSeconds) : Kit.Number(op.Queue.Count) + " in line",
                });
            }

            void Counter(Core.Buildings.FacilitySite site, string icon, int waiting, double wait, double measured, bool any)
            {
                var (center, _, size) = _ui.Places.BoxOf(site);
                _signs.Add(new Sign
                {
                    At = center + Vector3.up * size.y * 0.5f, Icon = icon, Color = ColorOfWait(wait), Always = wait >= LongWaitSeconds,
                    Text = site.Name + ": " + Kit.Wait(wait), Small = Kit.Number(waiting) + " in line" + (any ? " · measured today " + Kit.Span(measured) : ""),
                });
            }

            double now = _ui.Now;
            foreach (var point in _ui.Buildings.TicketWindows.Points)
                if (point.IsOpen && point.Queue.Waiting > 0) Counter(point.Site, "ticket", point.Queue.Waiting, point.Queue.EstimatedWait(now), point.Queue.AverageWaitSeconds, point.Queue.Started > 0);
            foreach (var desk in _ui.Buildings.Rentals.Desks)
                if (desk.IsOpen && desk.Queue.Waiting > 0) Counter(desk.Site, "rental", desk.Queue.Waiting, desk.Queue.EstimatedWait(now), desk.Queue.AverageWaitSeconds, desk.Queue.Started > 0);
        }
    }
}
