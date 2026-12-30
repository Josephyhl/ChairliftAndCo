using System;
using System.Collections.Generic;
using ChairliftCo.Core.Buildings;
using ChairliftCo.Core.Economy;
using ChairliftCo.Core.Lifts;
using ChairliftCo.Core.Trails;
using ChairliftCo.Runtime.Construction;
using UnityEngine;
using UnityEngine.UIElements;
using static ChairliftCo.Core.Languages.Speech;

namespace ChairliftCo.Runtime.Interface
{
    /// <summary>What is about to be built, at the right edge: its figures, what is wrong with it and what it will cost.</summary>
    public sealed class DraftCard : SideCard
    {
        readonly UiContext _ui;
        readonly Fact[] _facts = new Fact[6];
        readonly Notes _notes = new Notes();
        readonly HeightChart _chart = new HeightChart();
        readonly DifficultyMark _mark = new DifficultyMark(52f);
        readonly Label _rating, _why, _costHead;
        readonly VisualElement _ratingBox, _guide = Guide();
        readonly Line _total, _daily;
        readonly List<Line> _costs = new List<Line>();
        readonly VisualElement _costBox;
        (object Draft, int Version, object Model)? _told;

        public DraftCard(UiContext ui) : base(Palette.Amber, null)
        {
            _ui = ui;
            _rating = Kit.Text("", "bold draft__rating");
            _why = Kit.Text("", "wrap soft small");
            _ratingBox = Kit.Row(_mark, Kit.Column(_rating, _why).Grow().Margin(left: 12f)).Margin(bottom: 12f);
            var grid = Kit.Box("facts");
            string[] icons = { "length", "drop", "speed", "guests", "steep", "wait" };
            for (int i = 0; i < _facts.Length; i++) grid.Add(_facts[i] = new Fact(icons[i], ""));
            _costHead = Heading(T("COST"));
            _total = new Line(T("Total"), "", "line--total");
            _daily = new Line(T("Every day after that"));
            _costBox = Kit.Box("draft__costs");
            for (int i = 0; i < 5; i++)
            {
                var line = new Line("");
                _costs.Add(line);
                _costBox.Add(line);
            }

            Body.With(_ratingBox, _chart, grid, _guide, _notes, _costHead, _costBox, _total, _daily);
            Footer.Show(false);
        }

        /// <summary>How steep the largest share of each kind of trail is (D122); also the key to the colors of the steepness on the mountain.</summary>
        static VisualElement Guide()
        {
            var guide = new Plate(PlateLook.Ice, 14f).Class("draft__guide");
            guide.Add(Kit.Text(T("HOW STEEP, MOSTLY?"), "caps"));
            void Row(DifficultyLevel level, string pitch) => guide.Add(Kit.Row(new DifficultyMark(23f, level), Kit.Text(DifficultyMark.NameOf(level), "bold").Margin(left: 9f), Kit.Spring(), Kit.Text(pitch, "soft").Margin(left: 14f)).Margin(top: 5f));
            var s = new DifficultySettings();
            Row(DifficultyLevel.Green, T("under {0:0}°", s.BlueFromDegrees));
            Row(DifficultyLevel.Blue, Kit.Of("{0:0}–{1:0}°", s.BlueFromDegrees, s.BlackFromDegrees));
            Row(DifficultyLevel.Black, Kit.Of("{0:0}–{1:0}°", s.BlackFromDegrees, s.DoubleBlackFromDegrees));
            Row(DifficultyLevel.DoubleBlack, T("over {0:0}°", s.DoubleBlackFromDegrees));
            return guide;
        }

        /// <summary>What is being placed, and in which of its versions.</summary>
        (object Draft, int Version, object Model) Subject =>
            _ui.Lifts.IsActive ? (_ui.Lifts.Proposal, _ui.Lifts.Proposal?.Version ?? 0, _ui.Lifts.Preset) :
            _ui.Trails.IsActive ? (_ui.Trails.Draft, _ui.Trails.Draft?.Version ?? 0, null) : (_ui.Buildings.Draft, _ui.Buildings.Draft.Version, null);

        /// <summary>
        /// Writes the figures again. What it tells about the place under the pointer stays while the pointer is on the card: it could not be read otherwise,
        /// and a card that had grown over the pointer would lose the place, shrink, find it again and grow, over and over.
        /// </summary>
        /// <param name="pointer">Where the pointer is on the screen (pixels, origin bottom left); null without one.</param>
        public void Refresh(Vector2? pointer)
        {
            var subject = Subject;
            if (_told.HasValue && _told.Value.Equals(subject) && pointer.HasValue && panel != null && Holds(_ui.OnInterface(pointer.Value, panel.visualTree))) return;
            if (_ui.Lifts.Candidate.HasValue || _ui.Buildings.Candidate.HasValue) _told = subject;
            else _told = null;
            _guide.Show(_ui.Trails.IsActive && (_ui.Terrain.SlopeOverlayVisible || _ui.Trails.Metrics == null || !_ui.Trails.Metrics.IsValid));
            if (_ui.Lifts.IsActive) Lift();
            else if (_ui.Trails.IsActive) Trail();
            else if (_ui.Buildings.IsActive) Building();
        }

        void Cost(params (string Name, long Dollars)[] parts)
        {
            for (int i = 0; i < _costs.Count; i++)
            {
                bool used = i < parts.Length && parts[i].Dollars > 0;
                _costs[i].Show(used);
                if (used) _costs[i].Set(parts[i].Name, Funds.Format(parts[i].Dollars));
            }
        }

        void ShowCosts(bool show)
        {
            _costHead.Show(show);
            _costBox.Show(show);
            _total.Show(show);
            _daily.Show(show);
        }

        void Total(long dollars, string daily)
        {
            bool enough = _ui.Funds.CanAfford(dollars);
            _total.Set(T("Total"), Funds.Format(dollars), enough ? Palette.Ink : Palette.Bad);
            _daily.Set(T("Every day after that"), daily);
        }

        void Lift()
        {
            var tool = _ui.Lifts;
            var report = tool.Report;
            var preset = tool.Preset;
            Name("lift", Palette.Amber, T(preset.Name), Words.Sentence(T(preset.RoleLabel)));
            _ratingBox.Show(false);
            var a = report?.Alignment;
            _chart.Show(report?.Profile != null);
            if (report?.Profile != null) _chart.Lift(report);
            var capacity = tool.Capacity;
            _facts[0].Named(T("Length"), "length").Set(a.HasValue ? Kit.Meters(a.Value.InclinedMeters) : "—");
            _facts[1].Named(T("Climb"), "up").Set(a.HasValue ? Kit.Meters(a.Value.RiseMeters) : "—");
            _facts[2].Named(T("Ride"), "wait").Set(capacity != null ? Kit.Span(capacity.RideSeconds) : "—");
            _facts[3].Named(T("Guests an hour"), "guests").Set(Kit.Number(capacity?.IdealRidersPerHour ?? preset.IdealRidersPerHour));
            _facts[4].Named(T("Steepness"), "steep").Set(a.HasValue ? Kit.Of("{0:0}°", a.Value.InclinationDegrees) : "—");
            _facts[5].Named(preset.Carrier == LiftCarrier.Cabin ? T("Cabins") : T("Chairs"), "seat").Set(tool.Chairs != null ? Kit.Number(tool.Chairs.Count) : "—");
            _notes.Begin();
            var quote = tool.Quote;
            if (tool.Proposal == null || tool.Proposal.IsEmpty)
            {
                _notes.Say(NoteKind.Info, T("Every lift needs a trail from its top back to its bottom."));
                _notes.Say(NoteKind.Info, T("Start near the base, where the guests are."));
                _notes.Say(NoteKind.Info, WindWords.Limits(_ui, preset));
            }
            else if (report != null)
            {
                foreach (var issue in report.Issues)
                    if (issue.Severity == LiftIssueSeverity.Error) _notes.Say(NoteKind.Error, issue.Message);
                foreach (var issue in report.Issues)
                    if (issue.Severity == LiftIssueSeverity.Warning) _notes.Say(NoteKind.Warning, issue.Message);
                var blocker = tool.Blocker;
                if (blocker.HasValue && blocker.Value.Code == "funds") _notes.Say(NoteKind.Error, blocker.Value.Message);
                Joined(tool, TerminalEnd.Upper);
                Joined(tool, TerminalEnd.Lower);
            }

            _notes.End();
            ShowCosts(quote.HasValue);
            if (!quote.HasValue) return;
            var q = quote.Value;
            Cost((T("Two stations"), q.Terminals), (Kit.Count(q.TowerCount, "tower"), q.Towers), (T("{0} m of rope", Kit.Number(q.RopeMeters)), q.Rope),
                (Kit.Count(q.ChairCount, preset.CarrierName), q.Chairs), (T("Felling {0}", Kit.Count(q.Trees, "tree")), q.Clearing));
            Total(q.Total, T("{0} + {1}/h", Funds.Format(q.DailyUpkeep), Funds.Format((long)Math.Round(q.HourlyRunning))));
        }

        /// <summary>Which trails a station of the lift will be joined to (D121).</summary>
        void Joined(LiftPlacementTool tool, TerminalEnd end)
        {
            var report = tool.Report;
            if (report == null || !(end == TerminalEnd.Lower ? report.Lower : report.Upper).HasValue) return;
            bool upper = end == TerminalEnd.Upper;
            var names = new List<string>();
            foreach (var trail in tool.TrailsAt(end)) names.Add(trail.Name);
            if (names.Count > 0) _notes.Say(NoteKind.Good, upper ? T("Joins the top of {0}.", InARow(names)) : T("Joins the bottom of {0}.", InARow(names)));
            else if (upper) _notes.Say(NoteKind.Info, T("No trail starts here yet: draw one from the top station."));
        }

        void Trail()
        {
            var tool = _ui.Trails;
            var m = tool.Metrics;
            bool valid = m != null && m.IsValid;
            Name("trail", Palette.Blue, tool.EffectiveDraftName, valid ? null : T("Not drawn yet"));
            var rating = tool.Rating;
            _ratingBox.Show(rating.HasValue);
            if (rating.HasValue)
            {
                _mark.Set(rating.Value.Level);
                _rating.text = DifficultyMark.NameOf(rating.Value.Level);
                _why.text = TrailCard.Why(rating.Value);
            }

            _chart.Show(valid);
            if (valid) _chart.Trail(tool.Draft, tool.Path, m.Pitches, _ui.Terrain.Query);
            _facts[0].Named(T("Length"), "length").Set(valid ? Kit.Meters(m.SurfaceLengthMeters) : "—");
            _facts[1].Named(T("Drop"), "drop").Set(valid ? Kit.Meters(m.VerticalDropMeters) : "—");
            _facts[2].Named(T("Width"), "width").Set(T("{0} m", Kit.Number(tool.Draft?.WidthMeters ?? 0.0)));
            _facts[3].Named(T("Trees to fell"), "tree").Set(valid ? Kit.Number(tool.ClearingPreview.Count) : "—");
            _facts[4].Named(T("Steepest"), "steep").Set(valid ? Kit.Of("{0:0}°", m.SteepestSustainedDegrees) : "—");
            _facts[5].Named(T("Average|a slope"), "ski").Set(valid ? Kit.Of("{0:0}°", m.AverageAngleDegrees) : "—");
            _notes.Begin();
            TrailEnd? start = tool.DraftStart, end = tool.DraftFinish;
            if (!valid)
            {
                _notes.Say(NoteKind.Info, T("Lift stations and trails are magnets: end a trail on them and they connect."));
                _notes.Say(NoteKind.Info, T("Drag a point to bend the trail."));
            }
            else
            {
                string blocker = tool.ConfirmBlocker();
                if (blocker != null) _notes.Say(NoteKind.Error, blocker);
                Connection(start, true);
                Connection(end, false);
                if (m.HasSustainedUphill) _notes.Say(NoteKind.Warning, T("Guests have to push uphill in {0}.", Kit.Count(m.UphillStretchCount, "place")));
            }

            _notes.End();
            var quote = tool.Quote;
            ShowCosts(quote.HasValue);
            if (!quote.HasValue) return;
            var q = quote.Value;
            Cost((T("Survey and signs"), q.BaseCost), (T("Shaping the snow"), q.Grading), (T("Felling {0}", Kit.Count(q.Trees, "tree")), q.Clearing));
            Total(q.Total, Funds.Format(q.DailyMaintenance + (_ui.Operations == null ? q.NightlyGrooming : 0)));
        }

        void Connection(TrailEnd? end, bool start)
        {
            if (!end.HasValue) return;
            var e = end.Value;
            string onTrail = e.Kind == TrailEndKind.Trail ? _ui.Trails.Network.Find(e.TrailId)?.Name ?? T("another trail") : null;
            if (e.Kind == TrailEndKind.Trail) _notes.Say(NoteKind.Good, start ? T("Starts on {0}.", onTrail) : T("Ends on {0}.", onTrail));
            else if (e.Kind == TrailEndKind.Open) _notes.Say(NoteKind.Warning, start ? T("Starts in the open: no lift brings guests here.") : T("Ends in the open: guests need a lift or a trail from here."));
            else _notes.Say(NoteKind.Good, start ? T("Starts at {0}.", Retell(e.StationName)) : T("Ends at {0}.", Retell(e.StationName)));
        }

        void Building()
        {
            var tool = _ui.Buildings;
            var spec = tool.Draft.Spec;
            var ops = tool.TicketWindows.Operations;
            var food = tool.Restaurants.Settings;
            Name(FacilityBuildPanel.IconOf(spec.Kind), Palette.Coral, T(spec.Name), T("Size {0:0} × {1:0} m", spec.WidthMeters, spec.DepthMeters));
            _ratingBox.Show(false);
            _chart.Show(false);
            var c = FacilityLevels.Base(spec, ops, food);
            var day = FacilityUpgrades.DayCost(spec, _ui.Funds.Settings, ops, food);
            var figures = new List<(string Icon, string Name, string Value)>();
            if (c.Seats > 0) figures.Add(("seat", T("Seats"), Kit.Number(c.Seats)));
            if (c.KitchenStations > 0) figures.Add(("meal", T("Kitchen"), Kit.Count(c.KitchenStations, "station")));
            if (c.TicketServers > 0) figures.Add(("ticket", spec.Kind == FacilityKind.Lodge ? T("Ticket windows") : T("Ticket machines"), Kit.Number(c.TicketServers)));
            if (c.RentalSets > 0) figures.Add(("rental", T("Rental sets"), Kit.Number(c.RentalSets)));
            if (c.RentalCounters > 0) figures.Add(("riders", T("Counters"), Kit.Number(c.RentalCounters)));
            if (c.ParkingSpaces > 0) figures.Add(("parking", T("Spaces"), Kit.Number(c.ParkingSpaces)));
            for (int i = 0; i < _facts.Length; i++)
            {
                _facts[i].Show(i < figures.Count);
                if (i < figures.Count) _facts[i].Named(figures[i].Name, figures[i].Icon).Set(figures[i].Value);
            }

            _notes.Begin();
            var report = tool.Report;
            if (report == null) _notes.Say(NoteKind.Info, T("Guests walk from the base: the closer, the better."));
            else
            {
                foreach (var issue in report.Issues) _notes.Say(issue.Severity == FacilityIssueSeverity.Error ? NoteKind.Error : issue.Severity == FacilityIssueSeverity.Warning ? NoteKind.Warning : NoteKind.Info, issue.Message);
                if (!report.HasErrors && report.Issues.Count == 0) _notes.Say(NoteKind.Good, T("A good place."));
            }

            if (!tool.DraftAffordable) _notes.Say(NoteKind.Error, T("Not enough cash: you have {0}.", Kit.Dollars(_ui.Funds.BalanceCents)));
            _notes.End();
            ShowCosts(true);
            Cost();
            Total(tool.BuildDollars(spec.Kind), Funds.Format(day.Open));
        }

        public void Opened()
        {
            _told = null;
            foreach (var fact in _facts) fact.Show(true);
        }
    }

    /// <summary>
    /// The ground along a line from the side: a lift with its towers and rope, or a trail colored by how hard it is piece by piece. The colors come from
    /// the same pieces as the rating (D122): the color there is most of on the chart is the color of the trail.
    /// </summary>
    public sealed class HeightChart : VisualElement
    {
        LiftPlacementReport _lift;
        readonly List<Vector2> _ground = new List<Vector2>();
        readonly List<(int To, DifficultyLevel Level)> _stretches = new List<(int, DifficultyLevel)>();
        TrailDraft _draft;
        int _version;
        static readonly DifficultySettings Bands = new DifficultySettings();

        public HeightChart()
        {
            pickingMode = PickingMode.Ignore;
            this.Class("chart-height");
            generateVisualContent += Draw;
        }

        public void Lift(LiftPlacementReport report)
        {
            if (ReferenceEquals(report, _lift)) return;
            _lift = report;
            _draft = null;
            _ground.Clear();
            foreach (var s in report.Profile.Samples) _ground.Add(new Vector2((float)s.DistanceMeters, (float)s.GroundMeters));
            MarkDirtyRepaint();
        }

        /// <summary>The trail being drawn. The tool has one path for all drafts, so it is the draft that tells one trail from the next.</summary>
        public void Trail(TrailDraft draft, TrailPath path, IReadOnlyList<TrailPitch> pitches, Core.Terrain.TerrainQuery query)
        {
            if (ReferenceEquals(draft, _draft) && draft.Version == _version) return;
            Trail(path.Points, pitches, query);
            _draft = draft;
            _version = draft.Version;
        }

        /// <param name="pitches">How steep the trail is between each two of the points.</param>
        public void Trail(IReadOnlyList<Core.Spatial.MapPoint> points, IReadOnlyList<TrailPitch> pitches, Core.Terrain.TerrainQuery query)
        {
            _lift = null;
            _draft = null;
            _ground.Clear();
            _stretches.Clear();
            double along = 0.0;
            for (int i = 0; i < points.Count; i++)
            {
                if (i > 0) along += Math.Sqrt(Math.Pow(points[i].East - points[i - 1].East, 2) + Math.Pow(points[i].North - points[i - 1].North, 2));
                if (!query.TryGetHeight(points[i], out double h)) continue;
                _ground.Add(new Vector2((float)along, (float)h));
                if (_ground.Count < 2) continue;
                var level = TrailDifficulty.LevelForPitch(pitches[Mathf.Min(i, pitches.Count) - 1].Degrees, Bands);
                int last = _stretches.Count - 1;
                if (last >= 0 && _stretches[last].Level == level) _stretches[last] = (_ground.Count - 1, level);
                else _stretches.Add((_ground.Count - 1, level));
            }

            MarkDirtyRepaint();
        }

        void Draw(MeshGenerationContext c)
        {
            float w = layout.width, h = layout.height;
            var p = c.painter2D;
            var all = new Rect(0f, 0f, w, h);
            if (w < 40f) return;
            Paint.Fill(p, all, 14f, Palette.Hex(0xBFDCF7), Palette.Hex(0xEAF4FD));
            if (_ground.Count < 2) return;
            float lo = float.MaxValue, hi = float.MinValue, length = _ground[_ground.Count - 1].x;
            foreach (var g in _ground)
            {
                lo = Mathf.Min(lo, g.y);
                hi = Mathf.Max(hi, g.y);
            }

            var towers = _lift?.Towers;
            if (_lift != null)
                foreach (var s in _lift.Profile.Samples) hi = Mathf.Max(hi, (float)(towers != null ? towers.LineAt(s.DistanceMeters) : s.LineMeters));
            float span = Mathf.Max(20f, hi - lo);
            Vector2 At(float d, float y) => new Vector2(12f + (w - 24f) * d / Mathf.Max(1f, length), h - 16f - (h - 34f) * (y - lo) / span);

            // The mountain, with the snow on it.
            p.fillGradient = FillGradient.MakeLinearGradient(Palette.Hex(0x9DB9D8), Palette.Hex(0x6F90B8), new Vector2(0f, 16f), new Vector2(0f, h));
            p.BeginPath();
            p.MoveTo(new Vector2(12f, h - 5f));
            foreach (var g in _ground) p.LineTo(At(g.x, g.y));
            p.LineTo(new Vector2(w - 12f, h - 5f));
            p.ClosePath();
            p.Fill();
            if (_lift == null)
            {
                p.lineCap = LineCap.Round;
                p.lineJoin = LineJoin.Round;
                p.lineWidth = 6f;
                int from = 0;
                foreach (var (to, level) in _stretches)
                {
                    p.strokeColor = DifficultyMark.ColorOf(level);
                    p.BeginPath();
                    p.MoveTo(At(_ground[from].x, _ground[from].y));
                    for (int k = from + 1; k <= to; k++) p.LineTo(At(_ground[k].x, _ground[k].y));
                    p.Stroke();
                    from = to;
                }

                return;
            }

            p.strokeColor = Color.white;
            p.lineWidth = 4.5f;
            p.lineJoin = LineJoin.Round;
            p.BeginPath();
            p.MoveTo(At(_ground[0].x, _ground[0].y));
            for (int i = 1; i < _ground.Count; i++) p.LineTo(At(_ground[i].x, _ground[i].y));
            p.Stroke();
            if (towers != null)
                foreach (var t in towers.Towers)
                    Paint.Line(p, At((float)t.DistanceMeters, (float)t.BaseMeters), At((float)t.DistanceMeters, (float)t.TopMeters), 3f, Palette.Ink, LineCap.Butt);
            var color = _lift.HasErrors ? Palette.Bad : _lift.HasWarnings ? Palette.Amber.Dark : Palette.Good;
            p.strokeColor = color;
            p.lineWidth = 3f;
            p.BeginPath();
            bool first = true;
            foreach (var s in _lift.Profile.Samples)
            {
                var at = At((float)s.DistanceMeters, (float)(towers != null ? towers.LineAt(s.DistanceMeters) : s.LineMeters));
                if (first) p.MoveTo(at); else p.LineTo(at);
                first = false;
            }

            p.Stroke();
            foreach (var problem in _lift.Profile.Problems)
                if (towers == null || !towers.IsComplete) Paint.Disc(p, At((float)problem.CrestMeters, (float)problem.CrestGroundMeters), 5f, Palette.Bad);
            foreach (float d in new[] { 0f, length })
            {
                var g = d == 0f ? _ground[0] : _ground[_ground.Count - 1];
                var at = At(g.x, g.y);
                Paint.Fill(p, new Rect(Mathf.Clamp(at.x - 8f, 4f, w - 20f), at.y - 13f, 16f, 13f), 3f, Palette.Amber.Main);
            }
        }
    }
}
