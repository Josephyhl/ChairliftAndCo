using System;
using System.Collections.Generic;
using ChairliftCo.Core.Buildings;
using ChairliftCo.Core.Economy;
using ChairliftCo.Core.Lifts;
using ChairliftCo.Core.Overview;
using ChairliftCo.Core.Trails;
using UnityEngine;
using UnityEngine.UIElements;
using static ChairliftCo.Core.Languages.Speech;

namespace ChairliftCo.Runtime.Interface
{
    /// <summary>Everything that was built, in three lists: how it does, what it costs, and its switch. A click goes there.</summary>
    public sealed class ResortWindow : Window
    {
        public const int Lifts = 0, Trails = 1, Buildings = 2;

        public ResortWindow(UiContext ui, Action close) : base("resort", T("Resort"), Palette.Teal, 1080f, 700f, close,
            (T("Lifts"), new LiftsPage(ui)), (T("Trails"), new TrailsPage(ui)), (T("Buildings"), new BuildingsPage(ui)))
        {
        }
    }

    /// <summary>Four headline figures, a list with a row for each thing, and a button to build another one.</summary>
    public abstract class BuiltPage<T> : Page where T : class
    {
        /// <summary>A row of the list: what it shows about one thing.</summary>
        protected abstract class Row
        {
            public T Of;
            public ListRow Line;
            public abstract void Refresh();
        }

        readonly List<Row> _rows = new List<Row>();
        readonly ScrollView _list = List();
        readonly VisualElement _head = Kit.Row().Class("list__head");
        readonly EmptyNote _empty;

        protected BuiltPage(UiContext ui, Tone tone, string icon, string build, MainPanel panel, string empty, string emptyText) : base(ui)
        {
            for (int i = 0; i < Tiles.Length; i++) Tiles[i] = new Tile(icon, tone, "");
            _empty = new EmptyNote(icon, tone, empty, emptyText);
            this.With(Kit.Row(Tiles[0].Grow(), Kit.Gap(12f), Tiles[1].Grow(), Kit.Gap(12f), Tiles[2].Grow(), Kit.Gap(12f), Tiles[3].Grow()).Margin(bottom: 14f), _head, _list.Grow(), _empty,
                Kit.Row(Kit.Spring(), Kit.Push(tone, "plus", build, () => ui.Open(panel), 46f)).Margin(top: 12f));
        }

        protected Tile[] Tiles { get; } = new Tile[4];

        /// <summary>The headings over the columns; 0 takes the room that is left.</summary>
        protected void Heads(params (string Name, float Width)[] heads)
        {
            foreach (var (name, width) in heads)
            {
                var label = Kit.Text(name, "soft small");
                _head.Add(width > 0f ? label.Wide(width) : label.Grow());
            }
        }

        protected abstract IReadOnlyList<T> All { get; }

        protected abstract Row Make(T thing);

        protected abstract void Sum();

        public override void Refresh()
        {
            var all = All;
            bool same = all.Count == _rows.Count;
            for (int i = 0; same && i < all.Count; i++) same = ReferenceEquals(_rows[i].Of, all[i]);
            if (!same)
            {
                _rows.Clear();
                _list.Clear();
                foreach (var thing in all)
                {
                    var row = Make(thing);
                    row.Of = thing;
                    _rows.Add(row);
                    _list.Add(row.Line);
                }
            }

            foreach (var row in _rows) row.Refresh();
            _head.Show(all.Count > 0);
            _list.Show(all.Count > 0);
            _empty.Show(all.Count == 0);
            Sum();
        }
    }

    public sealed class LiftsPage : BuiltPage<BuiltLift>
    {
        public LiftsPage(UiContext ui) : base(ui, Palette.Amber, "lift", T("Build a lift"), MainPanel.Lifts, T("No lifts yet"), T("Without one, nobody gets up the mountain."))
        {
            Tiles[0].Named(T("Lifts guests can use"));
            Tiles[1].Named(T("Together they carry")).Badged("riders", Palette.Amber);
            Tiles[2].Named(T("Longest wait now")).Badged("wait", Palette.Amber);
            Tiles[3].Named(T("Cost a day")).Badged("money", Palette.Amber);
            Heads(("", 92f), (T("Lift"), 0f), (T("In line"), 86f), (T("Wait"), 150f), (T("How full it runs"), 214f), (T("Cost a day"), 110f), (T("Open"), 78f), ("", 30f));
        }

        protected override IReadOnlyList<BuiltLift> All => Ui.Lifts.Lifts.Lifts;

        protected override Row Make(BuiltLift lift) => new LiftRow(Ui, lift);

        protected override void Sum()
        {
            var used = Ui.Planning ? Ui.Traffic.LiftsInUse() : Ui.Traffic.LiftsRunning();
            double riders = 0.0, cost = 0.0, longest = -1.0;
            BuiltLift slowest = null;
            foreach (var lift in All)
            {
                cost += LiftCard.DayCost(Ui, lift);
                if (used.Contains(lift)) riders += lift.Operation.RidersPerHourNow;
                double wait = lift.Operation.State == LiftState.Open ? ResortWatch.WaitOf(lift) : -1.0;
                if (wait <= longest) continue;
                longest = wait;
                slowest = lift;
            }

            Tiles[0].Set(T("{0} of {1}", Kit.Number(used.Count), Kit.Number(All.Count)), null, used.Count < All.Count ? Palette.Warn : (Color?)null);
            Tiles[1].Set(Kit.Number(riders), T("guests an hour"));
            bool waits = !Ui.Planning && slowest != null;
            Tiles[2].Set(!waits ? "—" : longest < 5.0 ? T("None|a wait") : Kit.Span(longest), waits ? longest < 5.0 ? T("at any lift") : T("at {0}", Named(slowest.Name)) : Ui.Planning ? T("the lifts stand still") : null, waits && longest >= ResortWatch.LongWaitSeconds ? Palette.Bad : waits && longest >= MapViews.ShortWaitSeconds ? Palette.Warn : (Color?)null);
            Tiles[3].Set(Funds.Format((long)Math.Round(cost)), T("upkeep and power"));
        }

        sealed class LiftRow : Row
        {
            readonly UiContext _ui;
            readonly VisualElement _picture = Kit.Box("list__picture");
            readonly Label _name, _kind, _line, _wait, _measured, _load, _cost;
            readonly Meter _full = new Meter(11f);
            readonly Switch _open;

            public LiftRow(UiContext ui, BuiltLift lift)
            {
                _ui = ui;
                _name = Kit.Text("", "bold list__name");
                _kind = Kit.Text("", "soft small");
                _line = Kit.Text("", "bold").Wide(86f);
                _wait = Kit.Text("", "bold");
                _measured = Kit.Text("", "soft small");
                _load = Kit.Text("", "soft small").Margin(top: 4f);
                _cost = Kit.Text("").Wide(110f);
                _open = new Switch(on =>
                {
                    LiftCard.Keep(ui, lift, on);
                    Refresh();
                });
                Line = new ListRow(() => ui.Visit(lift), _picture, Kit.Column(_name, _kind).Grow(), _line, Kit.Column(_wait, _measured).Wide(150f), Kit.Column(_full.Wide(176f), _load).Wide(214f), _cost, Kit.Box(null, _open).Wide(78f), new Icon("right", 24f, Palette.FaintInk).Margin(right: 6f));
            }

            public override void Refresh()
            {
                var lift = Of;
                var op = lift.Operation;
                var picture = _ui.Pictures.Of(lift.Preset);
                if (picture != null && _picture.style.backgroundImage.value.texture != picture) _picture.style.backgroundImage = new StyleBackground(picture);
                _name.text = Named(lift.Name);
                bool loop = LiftLoops.Find(lift, _ui.Trails.Network, _ui.Traffic.Graph) != null, idle = _ui.Planning;
                string wind = !loop || !op.IsOpen ? null : idle ? Ahead(lift) : op.State == LiftState.WindHold ? T("On wind hold") : op.Wind == LiftWindState.Reduced ? T("Reduced speed: wind") : null;
                _kind.text = !loop ? T("No run back down") : op.State == LiftState.Stopped ? T("Stopped") : op.State == LiftState.Closing ? T("Closing") : wind ?? T(lift.Preset.Name);
                _kind.style.color = !loop ? Palette.Bad : op.State == LiftState.Stopped || wind != null ? Palette.Warn : Palette.SoftInk;
                _line.text = idle ? "–" : Kit.Number(op.Queue.Count);
                double wait = ResortWatch.WaitOf(lift);
                bool runs = !idle && op.State == LiftState.Open;
                _wait.text = runs ? Words.Sentence(Kit.Wait(wait)) : "–";
                _wait.style.color = runs && wait >= ResortWatch.LongWaitSeconds ? Palette.Bad : runs && wait >= MapViews.ShortWaitSeconds ? Palette.Warn : Palette.Ink;
                _measured.text = op.Queue.TotalBoarded > 0 ? T("measured {0}", Kit.Span(op.Queue.MeanWaitSeconds)) : "";
                _measured.Show(_measured.text.Length > 0);
                double ideal = op.State == LiftState.Open ? op.RidersPerHourNow : lift.Capacity.IdealRidersPerHour, window = Math.Max(60.0, Math.Min(1800.0, _ui.Now)), now = idle || _ui.Now < 60.0 ? 0.0 : op.Boardings.RidersPerHour(op.Seconds, window), share = now / ideal;
                _full.Set(share, share > 0.92 ? Palette.Red.Main : share > 0.7 ? Palette.Amber.Main : Palette.Green.Main);
                _load.text = T("{0} of {1} an hour", Kit.Number(now), Kit.Number(ideal));
                _cost.text = Funds.Format((long)Math.Round(LiftCard.DayCost(_ui, lift)));
                _open.Set(op.KeptOpen);
            }

            /// <summary>What the wind of the day that is planned will do to it, or null.</summary>
            string Ahead(BuiltLift lift)
            {
                if (_ui.Business.SeasonEnded != null || WindWords.Shut(_ui) != null) return null;
                var wind = _ui.Business.WindOn(_ui.Business.Day, lift);
                string hours = WindWords.Hours(_ui, wind);
                return wind.Worst == LiftWindState.Normal ? null : wind.Worst == LiftWindState.Hold ? T("Wind hold {0}", hours) : T("Slower {0}", hours);
            }
        }
    }

    public sealed class TrailsPage : BuiltPage<BuiltTrail>
    {
        Dictionary<int, int> _skiers;
        HashSet<int> _skied;

        public TrailsPage(UiContext ui) : base(ui, Palette.Blue, "trail", T("Draw a trail"), MainPanel.Trails, T("No trails yet"), T("Draw one from the top of a lift back to its bottom."))
        {
            Tiles[0].Named(T("Trails guests can ski"));
            Tiles[1].Named(T("To ski")).Badged("length", Palette.Blue);
            Tiles[2].Named(T("On them now")).Badged("ski", Palette.Blue);
            Tiles[3].Named(T("Cost a day")).Badged("money", Palette.Blue);
            Heads(("", 56f), (T("Trail"), 0f), (T("Length"), 92f), (T("Drop"), 82f), (T("On it"), 62f), (T("How crowded"), 170f), (T("Where it ends"), 212f), (T("Cost a day"), 92f), ("", 30f));
        }

        protected override IReadOnlyList<BuiltTrail> All => Ui.Trails.Network.Trails;

        protected override Row Make(BuiltTrail trail) => new TrailRow(this, trail);

        public override void Refresh()
        {
            _skiers = MapViews.Skiers(Ui);
            _skied = Ui.Traffic.OpenTrails();
            base.Refresh();
        }

        protected override void Sum()
        {
            double meters = 0.0;
            long cost = 0;
            int skied = 0, skiers = 0;
            foreach (var trail in All)
            {
                meters += trail.Profile.SurfaceLengthMeters;
                bool open = _skied.Contains(trail.Id);
                if (open) skied++;
                cost += TrailCard.DayCost(Ui, trail, open);
            }

            foreach (int n in _skiers.Values) skiers += n;
            Tiles[0].Set(T("{0} of {1}", Kit.Number(skied), Kit.Number(All.Count)), null, skied < All.Count ? Palette.Warn : (Color?)null);
            Tiles[1].Set(Kit.Meters(meters), Ui.Operations == null ? T("of groomed snow") : T("of trails"));
            Tiles[2].Set(Ui.Planning ? "—" : Kit.Number(skiers), Ui.Planning ? T("the mountain sleeps") : skiers == 1 ? T("guest") : T("guests"));
            Tiles[3].Set(Funds.Format(cost), Ui.Operations == null ? T("upkeep and grooming") : T("upkeep, without the snow"));
        }

        sealed class TrailRow : Row
        {
            readonly TrailsPage _page;
            readonly DifficultyMark _mark = new DifficultyMark(38f);
            readonly Label _name, _kind, _length, _drop, _on, _crowd, _end, _cost;
            readonly Icon _endIcon = new Icon("check", 21f);
            readonly Meter _full = new Meter(11f);

            public TrailRow(TrailsPage page, BuiltTrail trail)
            {
                _page = page;
                _name = Kit.Text("", "bold list__name");
                _kind = Kit.Text("", "soft small");
                _length = Kit.Text("").Wide(92f);
                _drop = Kit.Text("").Wide(82f);
                _on = Kit.Text("", "bold").Wide(62f);
                _crowd = Kit.Text("", "soft small").Margin(top: 4f);
                _end = Kit.Text("", "wrap small").Grow().Margin(left: 8f, right: 10f);
                _cost = Kit.Text("").Wide(92f);
                Line = new ListRow(() => page.Ui.Visit(trail), Kit.Box(null, _mark).Wide(56f), Kit.Column(_name, _kind).Grow(), _length, _drop, _on, Kit.Column(_full.Wide(140f), _crowd).Wide(170f), Kit.Row(_endIcon, _end).Wide(212f), _cost, new Icon("right", 24f, Palette.FaintInk).Margin(right: 6f));
            }

            public override void Refresh()
            {
                var t = Of;
                var ui = _page.Ui;
                _mark.Set(t.Difficulty.Level);
                _name.text = t.Name;
                _kind.text = DifficultyMark.NameOf(t.Difficulty.Level);
                _length.text = Kit.Meters(t.Profile.SurfaceLengthMeters);
                _drop.text = Kit.Meters(t.Profile.VerticalDropMeters);
                _page._skiers.TryGetValue(t.Id, out int skiers);
                double hectares = TrailCrowds.Hectares(t);
                var level = TrailCrowds.Level(skiers, hectares);
                _on.text = ui.Planning ? "–" : Kit.Number(skiers);
                _full.Set(TrailCrowds.PerHectare(skiers, hectares) / (1.25 * TrailCrowds.CrowdedPerHectare), MapViews.ColorOf(level));
                _crowd.text = level == CrowdLevel.Empty ? T("Nobody") : level == CrowdLevel.Quiet ? T("Plenty of room") : level == CrowdLevel.Busy ? T("Busy") : T("Crowded");
                _crowd.style.color = level == CrowdLevel.Crowded ? Palette.Bad : level == CrowdLevel.Busy ? Palette.Warn : Palette.SoftInk;
                string problem = MapViews.Problem(ui, t, _page._skied);
                _endIcon.Show(problem == null ? "check" : "warning").Tint(problem == null ? Palette.Good : Palette.Amber.Dark);
                _end.text = problem != null ? Words.Sentence(problem) : t.End.Kind == TrailEndKind.Trail ? ui.Trails.Network.Find(t.End.TrailId)?.Name ?? T("Another trail") : Retell(t.End.StationName);
                _end.style.color = problem == null ? Palette.Ink : Palette.Warn;
                _cost.text = Funds.Format(TrailCard.DayCost(ui, t, _page._skied.Contains(t.Id)));
            }
        }
    }

    public sealed class BuildingsPage : BuiltPage<FacilitySite>
    {
        readonly Dictionary<int, SegmentResult> _results = new Dictionary<int, SegmentResult>();

        public BuildingsPage(UiContext ui) : base(ui, Palette.Coral, "building", T("Build a building"), MainPanel.Buildings, T("No buildings yet"), T("Guests need tickets, gear, something warm to eat and a place to park."))
        {
            Tiles[0].Named(T("Buildings open"));
            Tiles[1].Named(T("In line at counters")).Badged("wait", Palette.Coral);
            Tiles[2].Named(T("Sold")).Badged("money", Palette.Coral);
            Tiles[3].Named(T("Cost a day")).Badged("wrench", Palette.Coral);
            Heads(("", 62f), (T("Building"), 0f), (T("How it is doing"), 344f), (T("Sold"), 92f), (T("Cost a day"), 98f), (T("Open"), 78f), (T("Larger"), 128f), ("", 30f));
        }

        protected override IReadOnlyList<FacilitySite> All => Ui.Buildings.Plan.Sites;

        protected override Row Make(FacilitySite site) => new BuildingRow(this, site);

        public override void Refresh()
        {
            _results.Clear();
            var report = Ui.Planning ? Ui.Business.LastDay?.Report : Ui.Business.Report(Simulation.ReportPeriod.Today);
            if (report != null)
                foreach (var part in report.Segments)
                    if (part.Facility.HasValue) _results[part.Facility.Value.Id] = part;
            base.Refresh();
        }

        long SoldBy(FacilitySite site) => _results.TryGetValue(site.Id, out var r) ? r.RevenueCents + r.TicketCents : 0;

        protected override void Sum()
        {
            var tool = Ui.Buildings;
            int open = 0, waiting = 0;
            long sold = 0, cost = 0;
            foreach (var site in All)
            {
                if (site.OpensNext) open++;
                sold += SoldBy(site);
                var day = tool.DayCostOf(site);
                cost += site.OpensNext ? day.Open : day.Closed;
            }

            foreach (var point in tool.TicketWindows.Points) waiting += point.Queue.Waiting;
            foreach (var desk in tool.Rentals.Desks) waiting += desk.Queue.Waiting;
            foreach (var r in tool.Restaurants.All) waiting += r.Waiting;
            Tiles[0].Set(T("{0} of {1}", Kit.Number(open), Kit.Number(All.Count)));
            Tiles[1].Set(Ui.Planning ? "—" : Kit.Number(waiting), Ui.Planning ? T("nobody is here yet") : T("tickets, gear, meals"), waiting >= 25 ? Palette.Warn : (Color?)null);
            Tiles[2].Named(Ui.Planning ? T("Sold on the last day") : T("Sold today")).Set(Kit.Dollars(sold), T("by all of them"));
            Tiles[3].Set(Funds.Format(cost), T("wages, energy, upkeep"));
        }

        sealed class BuildingRow : Row
        {
            readonly BuildingsPage _page;
            readonly Label _name, _size, _doing, _sold, _cost, _largest;
            readonly Icon _sign = new Icon("check", 21f);
            readonly Switch _open;
            readonly PuffButton _enlarge;

            public BuildingRow(BuildingsPage page, FacilitySite site)
            {
                _page = page;
                var ui = page.Ui;
                _name = Kit.Text("", "bold list__name");
                _size = Kit.Text("", "soft small");
                _doing = Kit.Text("", "wrap small").Grow().Margin(left: 8f, right: 14f);
                _sold = Kit.Text("", "bold").Wide(92f);
                _cost = Kit.Text("").Wide(98f);
                _open = new Switch(on =>
                {
                    bool done = ui.Buildings.SetOpen(site, on);
                    ui.Say(T("{0}.", Words.Sentence(ui.Buildings.LastMessage)), done ? ToastKind.Info : ToastKind.Bad);
                    Refresh();
                });
                ui.Tips.On(_open, T("Open or closed"), T("Counts from the next morning on."));
                _largest = Kit.Text(T("Largest size"), "soft small");
                _enlarge = Kit.Push(Palette.Green, "enlarge", "", () =>
                {
                    bool done = ui.Buildings.TryUpgrade(site);
                    ui.Say(T("{0}.", Words.Sentence(ui.Buildings.LastMessage)), done ? ToastKind.Good : ToastKind.Bad);
                    Refresh();
                }, 38f);
                ui.Tips.On(_enlarge, T("Enlarge it"), T("To the next of three sizes. It grows at once."));
                Line = new ListRow(() => ui.Visit(site), new Badge(FacilityBuildPanel.IconOf(site.Kind), Palette.Coral, 44f, 13f).Margin(right: 18f), Kit.Column(_name, _size).Grow(), Kit.Row(_sign, _doing).Wide(344f), _sold, _cost,
                    Kit.Box(null, _open).Wide(78f), Kit.Box("start", _enlarge, _largest).Wide(128f), new Icon("right", 24f, Palette.FaintInk).Margin(right: 6f));
            }

            public override void Refresh()
            {
                var ui = _page.Ui;
                var tool = ui.Buildings;
                _name.text = Named(Of.Name);
                _size.text = Words.Size(ui.Funds.Settings.Of(Of.Kind).At(Of.Level));
                var (text, trouble) = Doing(ui, Of);
                _doing.text = text;
                _doing.style.color = trouble ? Palette.Warn : Palette.Ink;
                _sign.Show(trouble ? "warning" : Of.IsOpen ? "check" : "lock").Tint(trouble ? Palette.Amber.Dark : Of.IsOpen ? Palette.Good : Palette.FaintInk);
                long sold = _page.SoldBy(Of);
                _sold.text = sold > 0 ? Kit.Dollars(sold) : "–";
                var day = tool.DayCostOf(Of);
                _cost.text = Funds.Format(Of.OpensNext ? day.Open : day.Closed);
                _open.Set(Of.OpensNext);
                var quote = tool.UpgradeOf(Of);
                _enlarge.Show(quote != null);
                _largest.Show(quote == null);
                if (quote == null) return;
                _enlarge.Say(Kit.Brief(Money.Cents(quote.CostDollars)));
                _enlarge.Blocked = ui.Funds.CanAfford(quote.CostDollars) ? null : T("You need {0}.", Funds.Format(quote.CostDollars));
            }

            /// <summary>What matters about a building now, in a few words, and whether something is wrong.</summary>
            static (string Text, bool Trouble) Doing(UiContext ui, FacilitySite site)
            {
                var tool = ui.Buildings;
                if (!site.IsOpen) return (site.OpensNext ? T("Closed; opens in the morning.") : T("Closed."), false);
                var parts = new List<string>();
                bool trouble = false, idle = ui.Planning;
                var point = tool.TicketWindows.PointOf(site.Id);
                var desk = tool.Rentals.Of(site.Id);
                var food = tool.Restaurants.Of(site.Id);
                var lot = tool.Parking.Of(site.Id);
                if (point != null && !idle)
                {
                    parts.Add(point.Queue.Waiting == 0 ? T("no line for tickets") : T("{0} in line for tickets", Kit.Number(point.Queue.Waiting)));
                    trouble |= point.Queue.Waiting >= 12;
                }

                if (desk != null)
                {
                    parts.Add(!idle && desk.Available == 0 ? T("no gear left") : T("{0} of {1} sets free", Kit.Number(idle ? desk.Sets : desk.Available), Kit.Number(desk.Sets)));
                    trouble |= !idle && desk.Available == 0;
                }

                if (food != null)
                {
                    parts.Add(idle ? T("{0} planned", Kit.Count(food.MealsPerDay, "meal")) : food.Prepared > 0 && food.Left == 0 ? T("sold out") : T("{0} left", Kit.Count(food.Left, "meal")));
                    trouble |= !idle && food.Prepared > 0 && food.Left == 0;
                }

                if (lot != null)
                {
                    parts.Add(T("{0} of {1} spaces taken", Kit.Number(idle ? 0 : lot.Used), Kit.Number(lot.Spaces)));
                    trouble |= !idle && lot.IsFull;
                }

                return (T("{0}.", Words.Sentence(Clauses(parts))), trouble);
            }
        }
    }
}
