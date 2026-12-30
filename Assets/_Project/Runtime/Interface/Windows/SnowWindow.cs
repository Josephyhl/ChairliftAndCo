using System;
using System.Collections.Generic;
using ChairliftCo.Core.Economy;
using ChairliftCo.Core.Snow;
using ChairliftCo.Runtime.Audio;
using UnityEngine;
using UnityEngine.UIElements;

namespace ChairliftCo.Runtime.Interface
{
    /// <summary>Everything that is done to the snow (Steps 10.5–10.7): where it is made, how much water there is for it and who smooths it.</summary>
    public sealed class SnowWindow : Window
    {
        public const int Overview = 0, Guns = 1, Cats = 2, Water = 3;

        public SnowWindow(UiContext ui, Action close) : this(ui, close, new SnowFocus())
        {
        }

        SnowWindow(UiContext ui, Action close, SnowFocus focus) : base("snow", "Snow", Palette.Ice, 1080f, 756f, close,
            ("Overview", new SnowOverviewPage(ui, focus)), ("Snowmaking", new SnowGunsPage(ui, focus)), ("Snowcats", new SnowcatsPage(ui, focus)), ("Reservoir", new ReservoirPage(ui)))
        {
            Work = focus;
            focus.Turn = Turn;
        }

        /// <summary>The trail its pages are about.</summary>
        public SnowFocus Work { get; }

        /// <summary>Where guns are switched on: how deep the snow of the chosen trail shall get.</summary>
        public VisualElement Depths => this.Q(SnowGunsPage.DepthsName);
    }

    /// <summary>What the player is working on in the snow window: a trail and stretches of it.</summary>
    public sealed class SnowFocus
    {
        public int TrailId;
        public int From = -1, To = -1;

        /// <summary>Shows another page about the same trail.</summary>
        public Action<int> Turn;

        /// <summary>Takes up a trail, all of it.</summary>
        public void On(TrailSnow trail)
        {
            if (TrailId == trail.Trail.Id) return;
            TrailId = trail.Trail.Id;
            From = 0;
            To = trail.Segments.Count - 1;
        }

        /// <summary>Takes up the first trail that has guns, unless the one at hand has some.</summary>
        public void OnGuns(MountainOperations mountain)
        {
            if (mountain == null || Of(mountain)?.Care.HasGuns != false) return;
            foreach (var trail in mountain.Snow.Trails)
            {
                if (!trail.Care.HasGuns) continue;
                On(trail);
                return;
            }
        }

        public TrailSnow Of(MountainOperations mountain)
        {
            var trail = mountain.Snow.Of(TrailId);
            if (trail != null) return trail;
            foreach (var first in mountain.Snow.Trails)
            {
                On(first);
                return first;
            }

            return null;
        }
    }

    /// <summary>A page with all trails in a list on the left and what can be decided about the chosen one on the right.</summary>
    public abstract class TrailCarePage : Page
    {
        /// <summary>A trail's line: its name and what the page says about it.</summary>
        protected abstract class Row
        {
            public TrailSnow Snow;
            public ListRow Line;
            public readonly DifficultyMark Mark = new DifficultyMark(34f);
            public readonly Label Name = Kit.Text("", "bold list__name"), Small = Kit.Text("", "soft small");

            public abstract void Refresh();
        }

        readonly List<Row> _rows = new List<Row>();
        readonly ScrollView _list = List();
        readonly VisualElement _head = Kit.Row().Class("list__head");

        protected TrailCarePage(UiContext ui, SnowFocus focus) : base(ui)
        {
            Work = focus;
            Card = new Plate(PlateLook.Card, 18f).Class("snow__card").Wide(372f);
            Top = Kit.Row().Margin(bottom: 14f);
            Top.style.alignItems = Align.Stretch;
            var row = Kit.Row(Kit.Column(_head, _list.Grow()).Grow(), Card).Grow();
            row.style.alignItems = Align.Stretch;
            this.With(Top, row);
        }

        protected SnowFocus Work { get; }
        protected VisualElement Top { get; }
        protected Plate Card { get; }
        protected MountainOperations Mountain => Ui.Operations;

        protected void Heads(params (string Name, float Width)[] heads)
        {
            foreach (var (name, width) in heads)
            {
                var label = Kit.Text(name, "soft small");
                _head.Add(width > 0f ? label.Wide(width) : label.Grow());
            }
        }

        protected abstract Row Make();

        /// <summary>Brings the headline figures up to date, before the rows.</summary>
        protected abstract void Sum();

        /// <summary>Brings the card of the chosen trail up to date.</summary>
        protected abstract void Show(TrailSnow trail);

        public override void Refresh()
        {
            if (Mountain == null) return;
            var trails = Mountain.Snow.Trails;
            bool same = trails.Count == _rows.Count;
            int at = 0;
            foreach (var trail in trails) same = same && ReferenceEquals(_rows[at++].Snow, trail);
            if (!same)
            {
                _rows.Clear();
                _list.Clear();
                foreach (var trail in trails)
                {
                    var row = Make();
                    row.Snow = trail;
                    row.Mark.Set(trail.Trail.Difficulty.Level);
                    row.Line.clicked += () => Choose(trail);
                    _rows.Add(row);
                    _list.Add(row.Line);
                }
            }

            Sum();
            var chosen = Work.Of(Mountain);
            foreach (var row in _rows)
            {
                row.Name.text = row.Snow.Trail.Name;
                row.Line.EnableInClassList("listrow--on", ReferenceEquals(row.Snow, chosen));
                row.Refresh();
            }

            Card.Show(chosen != null);
            if (chosen != null) Show(chosen);
        }

        void Choose(TrailSnow trail)
        {
            Work.On(trail);
            Refresh();
        }
    }

    /// <summary>How the whole mountain is: every trail's snow and whether it opens, what the night will do and what the last one did (Step 10.11).</summary>
    public sealed class SnowOverviewPage : TrailCarePage
    {
        readonly Tile _open = new Tile("trail", Palette.Green, "Trails open"), _depth = new Tile("snow-depth", Palette.Ice, "Snow on the trails"), _ahead = new Tile("money", Palette.Gold, "In the next 24 hours"), _last = new Tile("moon", Palette.Slate, "Since last evening");
        readonly DifficultyMark _mark = new DifficultyMark(38f);
        readonly Label _name = Kit.Text("", "snow__name"), _why = Kit.Text("", "soft small wrap");
        readonly StretchStrip _strip = new StretchStrip(40f);
        readonly Line _minimum = new Line("Opens with"), _good = new Line("Nobody minds from"), _thinnest = new Line("Thinnest stretch"), _average = new Line("On average"), _made = new Line("Of it from snow guns"), _guns = new Line("Guns, next 24 hours"), _cats = new Line("Snowcats, next night");
        readonly Notes _notes = new Notes();
        readonly PuffButton _toGuns, _toCats, _close;
        readonly Dictionary<int, SnowBill> _bills = new Dictionary<int, SnowBill>();
        GroomingOutlook _grooming;

        public SnowOverviewPage(UiContext ui, SnowFocus focus) : base(ui, focus)
        {
            Top.With(_open.Grow(0.95f), Kit.Gap(12f), _depth.Grow(), Kit.Gap(12f), _ahead.Grow(1.1f), Kit.Gap(12f), ui.Tips.On(_last.Solid().Grow(1.05f), () => ("Since last evening", SnowWords.Night(ui.Business))));
            Heads(("", 50f), ("Trail", 0f), ("Surface, top to bottom", 206f), ("Thinnest", 84f), ("Average", 80f));
            _toGuns = Kit.Push(Palette.Ice, "snowgun", "Snow guns", () => Work.Turn(SnowWindow.Guns), 44f);
            _toCats = Kit.Push(Palette.Ice, "snowcat", "Snowcats", () => Work.Turn(SnowWindow.Cats), 44f);
            _close = Kit.Push(Palette.Blue, "lock", "Keep closed", () =>
            {
                var care = Work.Of(Mountain).Care;
                care.Closed = !care.Closed;
                Refresh();
            }, 44f);
            Card.With(Kit.Row(_mark, Kit.Column(_name, _why).Grow().Margin(left: 12f)), ui.Tips.On(_strip.Margin(top: 12f, bottom: 10f).Solid(), "The trail from top to bottom", "Color shows the surface, height the depth of the snow."),
                _notes, Kit.Box("table__divider").Margin(top: 8f, bottom: 8f), _minimum, _good, _thinnest, _average, _made,
                Kit.Box("table__divider").Margin(top: 8f, bottom: 8f), _guns, _cats, Kit.Spring(),
                Kit.Row(_toGuns.Grow(), Kit.Gap(10f), _toCats.Grow()), ui.Tips.On(_close.Margin(top: 8f), () => SnowWords.Closing(Work.Of(Mountain))));
        }

        protected override Row Make() => new OverviewRow(this);

        /// <summary>"Open", "Needs 4 cm more", "Kept closed".</summary>
        public static string Standing(MountainOperations mountain, TrailSnow trail) =>
            trail.Care.Closed ? "Kept closed" : !trail.HasSnowToOpen ? "Needs " + Kit.Number(Math.Max(1.0, Math.Ceiling(mountain.LeastToOpenCm(trail) - trail.ThinnestCm))) + " cm more" : trail.ThinnestCm < trail.Need.FairCm ? "Open, thin cover" : "Open";

        protected override void Sum()
        {
            int all = 0, open = 0, kept = 0;
            double area = 0.0, volume = 0.0;
            TrailSnow least = null;
            foreach (var trail in Mountain.Snow.Trails)
            {
                all++;
                if (trail.IsOpen) open++;
                else if (trail.Care.Closed) kept++;
                area += trail.AreaSquareMeters;
                volume += trail.AverageCm * trail.AreaSquareMeters;
                if (least == null || trail.ThinnestCm < least.ThinnestCm) least = trail;
            }

            int thin = all - open - kept;
            _open.Set(Kit.Number(open) + " of " + Kit.Number(all), all == 0 ? "none is built yet" : thin > 0 ? Kit.Number(thin) + (thin == 1 ? " has" : " have") + " too little snow" : kept > 0 ? "you keep " + Kit.Number(kept) + " closed" : "all have enough snow", open == 0 && all > 0 ? Palette.Bad : thin > 0 ? Palette.Warn : (Color?)null);
            _depth.Set(area > 0.0 ? Kit.Number(volume / area) + " cm" : "–", least == null ? null : Kit.Number(least.ThinnestCm) + " cm at the thinnest");
            _bills.Clear();
            var ahead = SnowGunsPage.Ahead(Ui, _bills);
            _grooming = Mountain.GroomingAhead();
            string Money(double cents) => Kit.Dollars((long)Math.Round(cents));
            _ahead.Set("About " + Money(ahead.Cents + 100.0 * _grooming.Dollars), Money(ahead.Cents) + " guns, " + Funds.Format(_grooming.Dollars) + " cats");
            var night = Mountain.Night;
            double made = night.Cents(Mountain.Snowmaking.Settings);
            _last.Set(Money(made + night.GroomingCents), Kit.Number(night.CubicMeters) + " m³, " + Kit.Number(night.Groomed.Count) + " groomed");
        }

        protected override void Show(TrailSnow trail)
        {
            _mark.Set(trail.Trail.Difficulty.Level);
            _name.text = trail.Trail.Name;
            _why.text = Words.About(trail.MainCondition(Mountain.Snow.Settings));
            _strip.Set(trail.Segments.Count, i => FieldOf(trail, i));
            _notes.Begin();
            SnowWords.Opening(_notes, Mountain, trail);
            if (Mountain.Night.Lost.Contains(trail.Trail.Id)) _notes.Say(NoteKind.Warning, "It has lost the snow to open since last evening.");
            else if (Mountain.Night.Gained.Contains(trail.Trail.Id)) _notes.Say(NoteKind.Good, "It has got the snow to open since last evening.");
            _notes.End();
            _minimum.Set(Kit.Number(Mountain.LeastToOpenCm(trail)) + " cm");
            _good.Set(Kit.Number(trail.Need.GoodCm) + " cm");
            _thinnest.Set(Kit.Number(trail.ThinnestCm) + " cm", MapViews.ColorOfDepth(trail.ThinnestCm, trail.Need) == MapViews.Trouble ? Palette.Bad : (Color?)null);
            _average.Set(Kit.Number(trail.AverageCm) + " cm");
            double made = 0.0;
            for (int i = 0; i < trail.Segments.Count; i++) made += trail[i].MadeCm * trail.Segments[i].AreaSquareMeters / trail.AreaSquareMeters;
            _made.Set(Kit.Number(made) + " cm");
            _guns.Set(!trail.Care.HasGuns ? "None stand here" : trail.Care.GunsAreOff ? "Switched off" : _bills.TryGetValue(trail.Trail.Id, out var bill) && bill.CubicMeters >= 1.0 ? Kit.Number(bill.CubicMeters) + " m³, " + Kit.Dollars((long)Math.Round(bill.Cents(Mountain.Snowmaking.Settings))) : "Nothing to make");
            _cats.Set(SnowcatsPage.Has(_grooming.LeftOver, trail) ? "No time" : SnowcatsPage.Has(_grooming.Trails, trail) ? "Will groom it" : "Not due");
            _close.Say(trail.Care.Closed ? "Let it open" : "Keep closed");
        }

        /// <summary>Its surface as the color, its depth up to twice the good one as the height.</summary>
        StretchStrip.Field FieldOf(TrailSnow trail, int i) => new StretchStrip.Field { Color = MapViews.ColorOf(trail.ConditionOf(i, Mountain.Snow.Settings)), Share = (float)Math.Max(0.08, trail[i].DepthCm / (2.0 * trail.Need.GoodCm)) };

        sealed class OverviewRow : Row
        {
            readonly SnowOverviewPage _page;
            readonly StretchStrip _strip = new StretchStrip(24f);
            readonly Label _surface = Kit.Text("", "soft small").Margin(top: 2f), _thinnest = Kit.Text("").Wide(84f), _average = Kit.Text("").Wide(80f);

            public OverviewRow(SnowOverviewPage page)
            {
                _page = page;
                Line = new ListRow(null, Kit.Box(null, Mark).Wide(50f), Kit.Column(Name, Small).Grow(), Kit.Column(_strip, _surface).Wide(190f).Margin(right: 16f), _thinnest, _average);
            }

            public override void Refresh()
            {
                Small.text = Standing(_page.Mountain, Snow);
                Small.style.color = Snow.Care.Closed ? Palette.SoftInk : !Snow.HasSnowToOpen ? Palette.Bad : Snow.ThinnestCm < Snow.Need.FairCm ? Palette.Warn : Palette.Good;
                _strip.Set(Snow.Segments.Count, i => _page.FieldOf(Snow, i));
                _surface.text = Words.Condition(Snow.MainCondition(_page.Mountain.Snow.Settings));
                _thinnest.text = Kit.Number(Snow.ThinnestCm) + " cm";
                _average.text = Kit.Number(Snow.AverageCm) + " cm";
            }
        }
    }

    /// <summary>Where snow guns stand, how deep they make the snow and who comes first (Step 10.5).</summary>
    public sealed class SnowGunsPage : TrailCarePage
    {
        public const string DepthsName = "snow-depths";
        const int LimitStep = 250;

        readonly Tile _running = new Tile("snowgun", Palette.Ice, "Snow guns running"), _next = new Tile("money", Palette.Gold, "In the next 24 hours"), _water = new Tile("water", Palette.Teal, "In the reservoir");
        readonly Stepper _limit;
        readonly Label _limitSmall = Kit.Text("", "tile__small");
        readonly DifficultyMark _mark = new DifficultyMark(38f);
        readonly Label _name = Kit.Text("", "snow__name"), _why = Kit.Text("", "soft small wrap"), _place = Kit.Text("", "soft small");
        readonly Pills _target, _priority, _part, _level;
        readonly Stepper _own;
        readonly StretchStrip _strip;
        readonly Line _output = new Line("Makes in full frost"), _price = new Line("A cubic meter costs"), _missing = new Line("Still missing");
        readonly PuffButton _install;
        readonly Dictionary<int, SnowBill> _bills = new Dictionary<int, SnowBill>();
        int _wanted = 1;

        public SnowGunsPage(UiContext ui, SnowFocus focus) : base(ui, focus)
        {
            _limit = new Stepper(d =>
            {
                Mountain.Snowmaking.DailyLimitDollars = Math.Clamp(Mountain.Snowmaking.DailyLimitDollars + d * LimitStep, 0, 50_000);
                Refresh();
            }, 84f, 32f);
            var limit = new Plate(PlateLook.Card, 15f).Class("tile").With(Kit.Column(Kit.Text("Spend at most a day", "tile__label"), _limit.Margin(top: 3f), _limitSmall).Grow());
            Top.With(_running.Grow(), Kit.Gap(12f), _next.Grow(), Kit.Gap(12f), _water.Grow(0.86f), Kit.Gap(12f), ui.Tips.On(limit.Solid().Grow(0.86f), "The daily limit", "Counts from the evening, when the lifts have closed, to the next. Guns never run on credit."));
            Heads(("", 50f), ("Trail", 0f), ("Snow, top to bottom", 178f), ("Up to", 72f), ("In line", 74f), ("24 hours", 70f));

            _target = new Pills(i => Care(c => c.Target = (SnowTarget)i), "Off", "30", "50", "80", "Own") { name = DepthsName };
            _own = new Stepper(d => Care(c => c.CustomCm = Math.Clamp(c.CustomCm + 5 * d, 10.0, Mountain.Snowmaking.Settings.DeepestCustomCm)), 62f, 32f);
            _priority = new Pills(i => Care(c => c.Snowmaking = (CarePriority)i), "First", "Normal", "Last");
            _strip = new StretchStrip(40f, (from, to) =>
            {
                (Work.From, Work.To) = (from, to);
                Refresh();
            });
            _part = new Pills(Part, "All of it", "Upper half", "Lower half");
            _level = new Pills(i =>
            {
                _wanted = i + 1;
                Refresh();
            }, "Level 1", "Level 2", "Level 3");
            _install = Kit.Push(Palette.Green, "snowgun", "", Install, 48f);
            Card.With(Kit.Row(_mark, Kit.Column(_name, _why).Grow().Margin(left: 12f)),
                Heading("MAKE SNOW UP TO, CENTIMETERS").Margin(top: 14f, bottom: 5f), Kit.Row(_target, _own.Margin(left: 6f)),
                Heading("WHEN WATER OR MONEY IS SHORT").Margin(top: 12f, bottom: 5f), Kit.Row(_priority),
                Kit.Box("table__divider").Margin(top: 14f, bottom: 12f),
                Kit.Row(Heading("NEW SNOW GUNS"), Kit.Spring(), _place), ui.Tips.On(_strip.Margin(top: 2f, bottom: 8f), "The trail from top to bottom", "Color and height show its snow, dots the level of the guns, rings what the new ones would add. Click or drag to choose stretches."),
                Kit.Row(_part), Kit.Row(_level).Margin(top: 7f, bottom: 10f), _output, _price, _missing, Kit.Spring(), _install.Margin(top: 8f));
        }

        void Care(Action<TrailCare> change)
        {
            change(Work.Of(Mountain).Care);
            Refresh();
        }

        void Part(int part)
        {
            int n = Work.Of(Mountain).Segments.Count, half = n / 2;
            (Work.From, Work.To) = part == 1 ? (0, Math.Max(0, half - 1)) : part == 2 ? (Math.Min(half, n - 1), n - 1) : (0, n - 1);
            Refresh();
        }

        List<int> Chosen(TrailSnow trail)
        {
            var list = new List<int>();
            for (int i = Math.Max(0, Work.From); i <= Math.Min(Work.To, trail.Segments.Count - 1); i++) list.Add(i);
            return list;
        }

        void Install()
        {
            var trail = Work.Of(Mountain);
            if (Mountain.Snowmaking.Install(trail, Chosen(trail), _wanted, Ui.Funds))
            {
                this.Sound(Cue.Equip);
                Ui.Say("Snow guns stand on " + trail.Trail.Name + "." + (trail.Care.GunsAreOff ? " They are off: choose how deep the snow should get." : ""), ToastKind.Good);
            }

            Refresh();
        }

        protected override Row Make() => new GunsRow(this);

        /// <summary>"too warm", "no water left": what holds guns back.</summary>
        public static string Why(SnowmakingLimit limit) => limit switch
        {
            SnowmakingLimit.Warm => "too warm",
            SnowmakingLimit.Water => "short of water",
            SnowmakingLimit.Budget => "daily limit reached",
            SnowmakingLimit.Cash => "short of cash",
            _ => null,
        };

        /// <summary>What the guns are expected to do in the next 24 hours, by the forecast.</summary>
        public static SnowmakingEstimate Ahead(UiContext ui, IDictionary<int, SnowBill> byTrail = null) => ui.Operations.SnowmakingAhead(day =>
        {
            var weather = ui.Business.LikelyOn(day);
            return (weather.MinC, weather.MaxC);
        }, byTrail);

        protected override void Sum()
        {
            var guns = Mountain.Snowmaking;
            int all = 0, running = 0;
            double hourly = 0.0;
            foreach (var trail in Mountain.Snow.Trails) for (int i = 0; i < trail.Care.Guns.Length; i++) if (trail.Care.Guns[i] > 0) all++;
            foreach (var gun in Mountain.Snowmakers)
            {
                if (!gun.IsRunning) continue;
                running++;
                hourly += gun.Output * guns.FullOutput(Mountain.Snow.Of(gun.TrailId), gun.SegmentIndex);
            }

            _running.Set(Kit.Number(running) + " of " + Kit.Number(all), running > 0 ? Kit.Number(hourly) + " m³ of snow an hour" : all == 0 ? "none stand yet" : SnowWords.GunsAreOff(Mountain) ? "all switched off" : Why(guns.Limit) ?? "nothing to do");
            _bills.Clear();
            var ahead = Ahead(Ui, _bills);
            _next.Set(Kit.Dollars((long)Math.Round(ahead.Cents)), ahead.CubicMeters >= 1.0 && ahead.Limit <= SnowmakingLimit.Warm ? Kit.Number(ahead.CubicMeters) + " m³ of snow" : Words.Sentence(SnowWords.GunsAreOff(Mountain) ? "all switched off" : Why(ahead.Limit) ?? "no snow to make"),
                ahead.Limit > SnowmakingLimit.Warm ? Palette.Warn : (Color?)null);
            _water.Set(Kit.Number(guns.WaterCubicMeters) + " m³", "of " + Kit.Number(guns.Size.CubicMeters) + " m³", guns.WaterCubicMeters < 0.1 * guns.Size.CubicMeters ? Palette.Warn : (Color?)null);
            _limit.Set(Funds.Format(guns.DailyLimitDollars));
            _limitSmall.text = Kit.Dollars((long)guns.SpentCents) + " spent so far";
        }

        protected override void Show(TrailSnow trail)
        {
            var guns = Mountain.Snowmaking;
            var s = guns.Settings;
            var care = trail.Care;
            _mark.Set(trail.Trail.Difficulty.Level);
            _name.text = trail.Trail.Name;
            _why.text = Kit.Of("Needs {0:0} cm, good at {1:0}, has {2:0} cm", trail.Need.MinimumCm, trail.Need.GoodCm, trail.ThinnestCm);
            _target.Set((int)care.Target);
            _own.Show(care.Target == SnowTarget.Custom);
            _own.Set(Kit.Number(care.CustomCm) + " cm");
            _priority.Set((int)care.Snowmaking);
            int n = trail.Segments.Count, half = n / 2;
            if (Work.To >= n || Work.From < 0) (Work.From, Work.To) = (0, n - 1);
            _strip.Set(n, i =>
            {
                var field = FieldOf(trail, i);
                field.Planned = i >= Work.From && i <= Work.To ? Math.Max(0, _wanted - field.Dots) : 0;
                return field;
            });
            _strip.Mark(Work.From, Work.To);
            _part.Set(Work.From == 0 && Work.To == n - 1 ? 0 : Work.From == 0 && Work.To == half - 1 ? 1 : Work.From == half && Work.To == n - 1 ? 2 : -1);
            _level.Set(_wanted - 1);
            var level = s.At(_wanted);
            var chosen = Chosen(trail);
            double meters = 0.0, now = 0.0, output = 0.0, missing = 0.0;
            foreach (int i in chosen)
            {
                double length = trail.Segments[i].LengthMeters;
                meters += length;
                double has = care.Guns[i] > 0 ? s.At(care.Guns[i]).Output : 0.0;
                now += s.CubicMetersPerHour * length / 100.0 * has;
                output += s.CubicMetersPerHour * length / 100.0 * Math.Max(level.Output, has);
                missing += Math.Max(0.0, s.TargetCm(care) - trail[i].DepthCm) * trail.Segments[i].AreaSquareMeters / 100.0;
            }

            _place.text = Kit.Meters(meters);
            _output.Set((now > 0.0 && output > now + 0.5 ? Kit.Number(now) + " now, then " : "") + Kit.Number(output) + " m³ an hour");
            _price.Set("$" + Kit.Of("{0:0.00}", level.UnitCost * s.CentsPerCubicMeter / 100.0));
            _missing.Set(care.Target == SnowTarget.Off ? "Switched off" : missing < 1.0 ? "Nothing" : Kit.Number(missing) + " m³, " + Kit.Dollars((long)Math.Round(missing * level.UnitCost * s.CentsPerCubicMeter)));
            long price = guns.Quote(trail, chosen, _wanted);
            bool any = care.HasGuns && chosen.Exists(i => care.Guns[i] > 0);
            _install.Say(price == 0 ? "They stand already" : (any ? "Exchange and add for " : "Set up for ") + Funds.Format(price));
            _install.Blocked = price == 0 ? "Guns of this level or better stand on these stretches." : !Ui.Funds.CanAfford(price) ? "You have " + Funds.Format(Ui.Funds.Balance) + "." : null;
        }

        /// <summary>A stretch's snow: green when good, red when too thin to open, filled up to twice the good depth.</summary>
        public static StretchStrip.Field FieldOf(TrailSnow trail, int i) => new StretchStrip.Field
        {
            Color = MapViews.ColorOfDepth(trail[i].DepthCm, trail.Need), Share = (float)(trail[i].DepthCm / (2.0 * trail.Need.GoodCm)), Dots = trail.Care.Guns[i],
        };

        sealed class GunsRow : Row
        {
            readonly SnowGunsPage _page;
            readonly StretchStrip _strip = new StretchStrip(24f);
            readonly Label _depth = Kit.Text("", "soft small").Margin(top: 2f), _target, _first, _cost;

            public GunsRow(SnowGunsPage page)
            {
                _page = page;
                _target = Kit.Text("").Wide(72f);
                _first = Kit.Text("", "small").Wide(74f);
                _cost = Kit.Text("").Wide(70f);
                Line = new ListRow(null, Kit.Box(null, Mark).Wide(50f), Kit.Column(Name, Small).Grow(), Kit.Column(_strip, _depth).Wide(162f).Margin(right: 16f), _target, _first, _cost);
            }

            public override void Refresh()
            {
                var care = Snow.Care;
                int with = 0;
                foreach (int level in care.Guns) if (level > 0) with++;
                Small.text = with == 0 ? "No snow guns" : with == care.Guns.Length ? "Guns all along" : Kit.Percent(with / (double)care.Guns.Length) + " has guns";
                _strip.Set(Snow.Segments.Count, i => FieldOf(Snow, i));
                _depth.text = Kit.Of("{0:0}–{1:0} cm", Snow.ThinnestCm, Snow.DeepestCm);
                bool off = with == 0 || care.Target == SnowTarget.Off;
                _target.text = with == 0 ? "–" : off ? "Off" : Kit.Number(_page.Mountain.Snowmaking.Settings.TargetCm(care)) + " cm";
                _first.text = off ? "" : care.Snowmaking == CarePriority.High ? "First" : care.Snowmaking == CarePriority.Low ? "Last" : "Normal";
                _cost.text = off ? "–" : Kit.Dollars(_page._bills.TryGetValue(Snow.Trail.Id, out var bill) ? (long)Math.Round(bill.Cents(_page.Mountain.Snowmaking.Settings)) : 0L);
            }
        }
    }

    /// <summary>How often each trail is groomed and who comes first, the next night's work, and the garage (Step 10.7).</summary>
    public sealed class SnowcatsPage : TrailCarePage
    {
        static readonly string[] Often = { "Nightly", "Every 2nd", "Every 3rd", "When it helps", "Never" };

        readonly Tile _fleet = new Tile("snowcat", Palette.Ice, "Snowcats"), _due = new Tile("trail", Palette.Blue, "Due next night"), _cost = new Tile("money", Palette.Gold, "Next night costs"), _now = new Tile("moon", Palette.Slate, "Right now");
        readonly DifficultyMark _mark = new DifficultyMark(38f);
        readonly Label _name = Kit.Text("", "snow__name"), _why = Kit.Text("", "soft small wrap");
        readonly Pills _often, _rarely, _priority;
        readonly StretchStrip _strip = new StretchStrip(30f);
        readonly List<(Label Facts, Label Count, PuffButton Buy)> _kinds = new List<(Label, Label, PuffButton)>();
        GroomingOutlook _ahead;

        public SnowcatsPage(UiContext ui, SnowFocus focus) : base(ui, focus)
        {
            Top.With(_fleet.Grow(), Kit.Gap(12f), _due.Grow(), Kit.Gap(12f), _cost.Grow(0.86f), Kit.Gap(12f), _now.Grow(1.1f));
            Heads(("", 50f), ("Trail", 0f), ("Surface, top to bottom", 178f), ("Groomed", 112f), ("In line", 74f), ("Next", 66f));
            _often = new Pills(i => Care(c => c.Grooming = (GroomingPolicy)i), "Nightly", "Every 2nd", "Every 3rd");
            _rarely = new Pills(i => Care(c => c.Grooming = (GroomingPolicy)(i + 3)), "When it helps", "Never");
            _priority = new Pills(i => Care(c => c.Groomers = (CarePriority)i), "First", "Normal", "Last");
            Card.With(Kit.Row(_mark, Kit.Column(_name, _why).Grow().Margin(left: 12f)), _strip.Margin(top: 12f),
                Heading("GROOM IT").Margin(top: 12f, bottom: 5f), Kit.Row(_often), Kit.Row(_rarely).Margin(top: 6f),
                Heading("WHEN THE NIGHT IS TOO SHORT").Margin(top: 12f, bottom: 5f), Kit.Row(_priority),
                Kit.Box("table__divider").Margin(top: 14f, bottom: 10f), Heading("THE GARAGE"));
            for (int k = 0; k < 3; k++)
            {
                var kind = (GroomerKind)k;
                var name = Kit.Text("", "bold");
                var facts = Kit.Text("", "soft small");
                var buy = Kit.Push(Palette.Green, null, "", () => Buy(kind), 38f);
                name.text = NameOf(kind);
                var count = Kit.Text("", "bold").Margin(right: 10f);
                _kinds.Add((facts, count, buy));
                Card.With(Kit.Row(Kit.Column(name, facts).Grow(), count, ui.Tips.On(buy.Wide(120f), () => ("Buy a " + NameOf(kind).ToLowerInvariant(), Kit.Of("The fleet would groom {0:N0} m² a night. {1:N0} m² are due next night.", Mountain.Grooming.SquareMetersPerNight + Mountain.Grooming.Settings.Of(kind).SquareMetersPerNight, _ahead.SquareMeters)))).Margin(bottom: 7f));
            }
        }

        static string NameOf(GroomerKind kind) => kind == GroomerKind.Used ? "Used snowcat" : kind == GroomerKind.Standard ? "Standard snowcat" : "Advanced snowcat";

        void Care(Action<TrailCare> change)
        {
            change(Work.Of(Mountain).Care);
            Refresh();
        }

        void Buy(GroomerKind kind)
        {
            if (Mountain.Grooming.Buy(kind, Ui.Funds))
            {
                this.Sound(Cue.Equip);
                Ui.Say("Another snowcat is in the garage. It goes out next night if it is needed.", ToastKind.Good);
            }

            Refresh();
        }

        protected override Row Make() => new CatsRow(this);

        protected override void Sum()
        {
            var grooming = Mountain.Grooming;
            _ahead = Mountain.GroomingAhead();
            int trails = _ahead.Trails.Count;
            _fleet.Set(Kit.Number(grooming.Fleet.Count), Kit.Number(grooming.SquareMetersPerNight) + " m² a night");
            _due.Set(Kit.Count(trails, "trail"), trails == 0 ? "all are good as they are" : _ahead.LeftOver.Count > 0 ? "no time for all of " + Kit.Count(_ahead.LeftOver.Count, "trail") : Kit.Number(_ahead.SquareMeters) + " m² of snow", _ahead.LeftOver.Count > 0 ? Palette.Warn : (Color?)null);
            _cost.Set(Funds.Format(_ahead.Dollars), Kit.Number(_ahead.Crew.Count) + " of " + Kit.Number(grooming.Fleet.Count) + " go out");
            int busy = 0;
            double progress = 0.0;
            string on = null;
            foreach (var cat in Mountain.Groomers)
            {
                if (cat.Activity == GroomerActivity.Parked) continue;
                busy++;
                progress += cat.Progress;
                on ??= Mountain.Snow.Of(cat.TrailId)?.Trail.Name;
            }

            _now.Set(busy == 0 ? "In the garage" : Kit.Number(busy) + " at work", busy == 0 ? "they go out at " + Mountain.Grooming.Settings.StartsAtHour + ":00" : (on ?? "on the way home") + ", " + Kit.Percent(progress / busy) + " done");
        }

        protected override void Show(TrailSnow trail)
        {
            var s = Mountain.Snow.Settings;
            var care = trail.Care;
            _mark.Set(trail.Trail.Difficulty.Level);
            _name.text = trail.Trail.Name;
            _why.text = Words.About(trail.MainCondition(s));
            _strip.Set(trail.Segments.Count, i => FieldOf(trail, i));
            _often.Set((int)care.Grooming < 3 ? (int)care.Grooming : -1);
            _rarely.Set((int)care.Grooming - 3);
            _priority.Set((int)care.Groomers);
            var grooming = Mountain.Grooming;
            for (int k = 0; k < _kinds.Count; k++)
            {
                var spec = grooming.Settings.Kinds[k];
                int have = 0;
                foreach (var cat in grooming.Fleet) if ((int)cat.Kind == k) have++;
                _kinds[k].Facts.text = Kit.Number(spec.SquareMetersPerNight) + " m², " + Funds.Format(spec.NightDollars) + " a night";
                _kinds[k].Count.text = have > 0 ? "×" + have : "";
                _kinds[k].Buy.Say(Funds.Format(spec.Dollars));
                _kinds[k].Buy.Blocked = grooming.Fleet.Count >= grooming.Settings.MostSnowcats ? "The garage is full." : !Ui.Funds.CanAfford(spec.Dollars) ? "You have " + Funds.Format(Ui.Funds.Balance) + "." : null;
            }
        }

        StretchStrip.Field FieldOf(TrailSnow trail, int i) => new StretchStrip.Field { Color = MapViews.ColorOf(trail.ConditionOf(i, Mountain.Snow.Settings)), Share = 1f };

        sealed class CatsRow : Row
        {
            readonly SnowcatsPage _page;
            readonly StretchStrip _strip = new StretchStrip(16f);
            readonly Label _surface = Kit.Text("", "soft small").Margin(top: 3f), _often, _first, _next;

            public CatsRow(SnowcatsPage page)
            {
                _page = page;
                _often = Kit.Text("", "small").Wide(112f);
                _first = Kit.Text("", "small").Wide(74f);
                _next = Kit.Text("", "small bold").Wide(66f);
                Line = new ListRow(null, Kit.Box(null, Mark).Wide(50f), Kit.Column(Name, Small).Grow(), Kit.Column(_strip, _surface).Wide(162f).Margin(right: 16f), _often, _first, _next);
            }

            public override void Refresh()
            {
                var mountain = _page.Mountain;
                double last = TrailSnow.Never;
                foreach (var segment in Snow.Segments) last = Math.Max(last, Snow.LastGroomed(segment.Index));
                double hours = mountain.Hours - last;
                Small.text = last < 0.0 ? "Not groomed yet" : hours < 20.0 ? "Groomed last night" : "Groomed " + Kit.Count((long)Math.Max(1.0, Math.Round(hours / 24.0)), "day") + " ago";
                _strip.Set(Snow.Segments.Count, i => _page.FieldOf(Snow, i));
                _surface.text = Words.Condition(Snow.MainCondition(mountain.Snow.Settings));
                _often.text = Often[(int)Snow.Care.Grooming];
                bool never = Snow.Care.Grooming == GroomingPolicy.Never;
                _first.text = never ? "" : Snow.Care.Groomers == CarePriority.High ? "First" : Snow.Care.Groomers == CarePriority.Low ? "Last" : "Normal";
                bool due = Has(_page._ahead.Trails, Snow), late = Has(_page._ahead.LeftOver, Snow);
                _next.text = late ? "No time" : due ? "Yes" : "No";
                _next.style.color = late ? Palette.Warn : due ? Palette.Good : Palette.SoftInk;
            }
        }

        internal static bool Has(IReadOnlyList<TrailSnow> list, TrailSnow trail)
        {
            foreach (var one in list) if (ReferenceEquals(one, trail)) return true;
            return false;
        }
    }

    /// <summary>The water snow is made of: how much there is, how much runs in, and a larger reservoir (Step 10.6).</summary>
    public sealed class ReservoirPage : Page
    {
        readonly Label _volume = Kit.Text("", "accounts__profit"), _of = Kit.Text("", "soft");
        readonly Meter _full = new Meter(20f);
        readonly Line _in = new Line("Runs in from the streams"), _out = new Line("Snow guns will take, next 24 hours"), _after = new Line("In the reservoir then"), _night = new Line("Taken since last evening"), _winter = new Line("Taken this winter");
        readonly Notes _notes = new Notes();
        readonly List<(VisualElement Row, Label Name, Label Facts, PuffButton Buy, Icon Check)> _sizes = new List<(VisualElement, Label, Label, PuffButton, Icon)>();
        readonly VisualElement _right;

        public ReservoirPage(UiContext ui) : base(ui)
        {
            var left = new Plate(PlateLook.Card, 18f).Class("bank__card").With(
                Kit.Row(new Badge("reservoir", Palette.Teal, 66f, 20f), Kit.Column(Kit.Text("In the reservoir", "soft"), _volume).Margin(left: 18f)),
                _full.Margin(top: 22f), Kit.Row(_of).Margin(top: 7f),
                Kit.Box("table__divider").Margin(top: 18f, bottom: 14f), _in, _out, _after,
                Kit.Box("table__divider").Margin(top: 14f, bottom: 14f), _night, _winter, _notes.Margin(top: 18f)).Wide(540f);
            _right = Kit.Column(Heading("A LARGER RESERVOIR"), Kit.Text("All snow guns share it. When it is empty they stand still, however cold it is. Trails that come first keep what they still need before others get any.", "wrap soft").Margin(bottom: 14f)).Grow().Margin(left: 30f);
            var row = Kit.Row(left, _right);
            row.style.alignItems = Align.FlexStart;
            Add(row);
        }

        public override void Refresh()
        {
            if (Ui.Operations == null) return;
            var guns = Ui.Operations.Snowmaking;
            var size = guns.Size;
            double water = guns.WaterCubicMeters, share = water / size.CubicMeters;
            _volume.text = Kit.Number(water) + " m³";
            _full.Set(share, share < 0.1 ? Palette.Red.Main : share < 0.3 ? Palette.Amber.Main : Palette.Teal.Main);
            _of.text = Kit.Percent(share) + " of " + Kit.Number(size.CubicMeters) + " m³";
            var ahead = SnowGunsPage.Ahead(Ui);
            _in.Set(Kit.Number(size.RefillPerDay) + " m³ a day");
            _out.Set(Kit.Number(ahead.WaterCubicMeters) + " m³");
            _after.Set(Kit.Number(Math.Clamp(water + size.RefillPerDay - ahead.WaterCubicMeters, 0.0, size.CubicMeters)) + " m³");
            _night.Set(Kit.Number(Ui.Operations.Night.WaterCubicMeters) + " m³");
            _winter.Set(Kit.Number(guns.UsedWaterCubicMeters) + " m³");
            _notes.Begin();
            if (ahead.Limit == SnowmakingLimit.Water) _notes.Say(NoteKind.Warning, "There is not enough water for the snow you want: the guns will stand still part of the time.");
            else if (ahead.CubicMeters > 0.0) _notes.Say(NoteKind.Good, "The water will do for the next 24 hours.");
            else _notes.Say(NoteKind.Info, "No snow will be made in the next 24 hours" + (ahead.Limit == SnowmakingLimit.Warm ? ": it stays too warm." : "."));
            _notes.End();
            var all = guns.Settings.Reservoirs;
            while (_sizes.Count < all.Length)
            {
                var name = Kit.Text("", "bold");
                var facts = Kit.Text("", "soft small");
                var buy = Kit.Push(Palette.Teal, "enlarge", "", Enlarge, 44f);
                var check = new Icon("check", 26f, Palette.Good);
                var row = new Plate(PlateLook.Card, 15f).Class("row snow__size").With(Kit.Column(name, facts).Grow(), buy, check).Margin(bottom: 10f);
                _sizes.Add((row, name, facts, buy, check));
                _right.Add(row);
            }

            for (int i = 0; i < all.Length; i++)
            {
                var (_, name, facts, buy, check) = _sizes[i];
                name.text = all[i].Name;
                facts.text = Kit.Number(all[i].CubicMeters) + " m³, " + Kit.Number(all[i].RefillPerDay) + " m³ run in a day";
                buy.Show(i > guns.ReservoirLevel);
                check.Show(i <= guns.ReservoirLevel);
                check.Tint(i == guns.ReservoirLevel ? Palette.Good : Palette.FaintInk);
                buy.Say(Funds.Format(all[i].UpgradeDollars));
                buy.Blocked = i > guns.ReservoirLevel + 1 ? "It grows one size at a time." : !Ui.Funds.CanAfford(all[i].UpgradeDollars) ? "You have " + Funds.Format(Ui.Funds.Balance) + "." : null;
            }
        }

        void Enlarge()
        {
            if (Ui.Operations.Snowmaking.Enlarge(Ui.Funds))
            {
                this.Sound(Cue.Upgrade);
                Ui.Say("The reservoir holds " + Kit.Number(Ui.Operations.Snowmaking.Size.CubicMeters) + " m³ now.", ToastKind.Good);
            }

            Refresh();
        }
    }
}
