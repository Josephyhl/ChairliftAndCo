using System;
using System.Collections.Generic;
using ChairliftCo.Core.Buildings;
using ChairliftCo.Core.Economy;
using ChairliftCo.Core.Lifts;
using ChairliftCo.Core.Trails;
using ChairliftCo.Runtime.Audio;
using UnityEngine;
using UnityEngine.UIElements;
using static ChairliftCo.Core.Languages.Speech;

namespace ChairliftCo.Runtime.Interface
{
    /// <summary>
    /// The panel over the main bar while something is being built: the choices with their pictures and prices, what to do next, and
    /// buttons for everything the keys do.
    /// </summary>
    public abstract class BuildPanel : VisualElement
    {
        readonly Label _step, _hint, _buildText;
        readonly VisualElement _stepBox;

        protected BuildPanel(UiContext ui, Tone tone, string icon, string title, Action close)
        {
            Ui = ui;
            this.Class("build pop");
            var plate = new Plate(PlateLook.Snow, 22f, true, title.Length + 50).Header(tone, 58f).Class("build__plate").Solid();
            _step = Kit.Text("1", "build__step");
            _stepBox = Kit.Box("build__stepbox", _step);
            _hint = Kit.Text("", "build__hint");
            Actions = Kit.Row();
            _buildText = Kit.Text("", "puff__text").Margin(left: 6f);
            Build = new PuffButton(Palette.Green, () => Confirm(), 13f, 4f).Class("build__go").Holding(new Icon("check", 26f), _buildText);
            var head = Kit.Box("build__head", new Icon(icon, 38f, tone.On), Kit.Text(title, "build__title"), _stepBox, _hint, Actions, Build,
                new PuffButton(Palette.Red, close, 12f, 4f).Size(38f, 40f).Margin(left: 8f).Holding(new Icon("cross", 23f)));
            Cards = Kit.Box("build__cards");
            plate.With(head, Cards);
            Add(plate);
            this.Show(false);
        }

        protected UiContext Ui { get; }

        /// <summary>Undo, clear and turn buttons.</summary>
        protected VisualElement Actions { get; }

        protected PuffButton Build { get; }
        protected VisualElement Cards { get; }

        public bool IsOpen { get; private set; }

        public void Open(bool open)
        {
            if (IsOpen == open) return;
            IsOpen = open;
            this.Sound(open ? Cue.Open : Cue.Close);
            this.Show(open);
            if (open)
            {
                Refresh();
                schedule.Execute(() => AddToClassList("pop--in"));
            }
            else
            {
                RemoveFromClassList("pop--in");
                Closed();
            }
        }

        public abstract void Refresh();

        /// <summary>Puts back what the panel changed for as long as it was open.</summary>
        protected virtual void Closed()
        {
        }

        /// <summary>Builds what is drawn.</summary>
        protected abstract void Confirm();

        protected void Step(int number, string hint)
        {
            _step.text = number.ToString();
            _stepBox.Show(number > 0);
            _hint.text = hint;
        }

        protected void Offer(string blocker, long? dollars, string verb = null)
        {
            verb ??= T("Build");
            Build.Blocked = blocker == null ? null : T("{0}.", Words.Sentence(blocker));
            _buildText.text = dollars.HasValue ? verb + "  " + Funds.Format(dollars.Value) : verb;
        }

        protected PuffButton Action(string icon, string name, string key, Action click, string tip = null)
        {
            var button = new PuffButton(Palette.Snow, click, 12f, 4f).Size(44f, 40f).Margin(right: 6f).Holding(new Icon(icon, 24f, Palette.Ink));
            Actions.Add(Ui.Tips.On(button, name, tip, key));
            return button;
        }
    }

    /// <summary>Five kinds of lift to choose from, then two clicks on the mountain.</summary>
    public sealed class LiftBuildPanel : BuildPanel
    {
        readonly Dictionary<LiftPreset, BuildCard> _cards = new Dictionary<LiftPreset, BuildCard>();
        readonly PuffButton _undo, _clear;

        public LiftBuildPanel(UiContext ui) : base(ui, Palette.Amber, "lift", T("Build a lift"), () => ui.Lifts.Deactivate())
        {
            _undo = Action("undo", T("Undo"), "⌫", () => ui.Lifts.Undo(), T("Take back the last station."));
            _clear = Action("trash", T("Start over"), T("Esc"), () => ui.Lifts.CancelProposal());
            ui.Tips.On(Build, T("Build this lift"), T("It opens at once."), T("Enter"));
            for (int i = 0; i < LiftPreset.All.Count; i++)
            {
                var preset = LiftPreset.All[i];
                var details = Kit.Box("card__facts", new Icon("guests", 19f, Palette.SoftInk), Kit.Text(T("{0}/h", Kit.Number(preset.IdealRidersPerHour)), "card__fact"),
                    new Icon("speed", 19f, Palette.SoftInk).Margin(left: 8f), Kit.Text(T("{0:0.0} m/s", preset.LineSpeedMetersPerSecond), "card__fact"));
                var card = new BuildCard(Palette.Amber, T(preset.Name), details, () => ui.Lifts.Preset = preset);
                ui.Tips.On(card, T(preset.Name), About(preset) + "\n" + WindWords.Limits(ui, preset), "C");
                _cards[preset] = card;
                Cards.Add(card);
            }
        }

        static string About(LiftPreset p)
        {
            string text = p == LiftPreset.Double ? T("Two seats, no hurry. Cheap, cheerful and just right for a short green run.")
                : p == LiftPreset.FixedQuad ? T("Four seats at a gentle pace: moves twice the crowd of a double up the lower mountain.")
                : p == LiftPreset.ExpressQuad ? T("Slows down to load, then flies. The workhorse of the middle of the mountain.")
                : p == LiftPreset.ExpressSix ? T("Six across with a bubble of bragging rights. From the base straight to the top.")
                : T("Warm cabins for eight, skis in the rack outside. The long way up, in comfort.");
            return p.Carrier == LiftCarrier.Cabin ? T("{0}\n{1} · {2} in a cabin.", text, Words.Sentence(T(p.RoleLabel)), p.Seats) : T("{0}\n{1} · {2} in a chair.", text, Words.Sentence(T(p.RoleLabel)), p.Seats);
        }

        static string Coins(LiftPreset preset)
        {
            for (int i = 0; i < LiftPreset.All.Count; i++) if (LiftPreset.All[i] == preset) return new string('$', i + 1);
            return "";
        }

        public override void Refresh()
        {
            var tool = Ui.Lifts;
            foreach (var pair in _cards)
            {
                pair.Value.Selected = pair.Key == tool.Preset;
                pair.Value.Show(Ui.Pictures.Of(pair.Key));
                var quote = tool.QuoteFor(pair.Key);
                pair.Value.Price(quote.HasValue ? Funds.Format(quote.Value.Total) : Coins(pair.Key), !quote.HasValue || Ui.Funds.CanAfford(quote.Value.Total));
            }

            var proposal = tool.Proposal;
            bool empty = proposal == null || proposal.IsEmpty;
            _undo.Blocked = empty ? T("Nothing to take back yet.") : null;
            _clear.Blocked = empty ? T("Nothing is placed yet.") : null;
            var blocker = tool.Blocker;
            Offer(blocker.HasValue ? blocker.Value.Message : null, tool.Quote?.Total);
            if (empty) Step(1, T("Click where guests get on."));
            else if (!proposal.IsComplete) Step(2, T("Click where they get off, higher up."));
            else Step(3, blocker == null ? T("Looks good: build it, or drag a station.") : T("Drag a station to fix it."));
        }

        protected override void Confirm()
        {
            var lift = Ui.Lifts.TryBuild();
            if (lift == null) Ui.Say(Words.Sentence(Ui.Lifts.LastBuildMessage), ToastKind.Bad);
            Refresh();
        }
    }

    /// <summary>Three widths and a name, then clicks down the mountain.</summary>
    public sealed class TrailBuildPanel : BuildPanel
    {
        static (string Name, double Meters, string About)[] Widths => new[]
        {
            (T("Narrow"), 14.0, T("A path between the trees. Few trees fall, few skiers fit.")),
            (T("Classic"), 24.0, T("Room to turn, room to pass.")),
            (T("Boulevard"), 40.0, T("Wide as a motorway. Beginners love it, the budget less so.")),
        };

        readonly BuildCard[] _cards = new BuildCard[Widths.Length];
        readonly PuffButton _undo, _clear;
        readonly Stepper _width;
        readonly TextField _name;
        readonly Switch _slopes;
        MapView? _before;

        public TrailBuildPanel(UiContext ui) : base(ui, Palette.Blue, "trail", T("Draw a trail"), () => ui.Trails.Deactivate())
        {
            _undo = Action("undo", T("Undo"), "⌫", () => ui.Trails.Undo(), T("Take back the last point."));
            _clear = Action("trash", T("Start over"), T("Esc"), () => ui.Trails.CancelDraft());
            ui.Tips.On(Build, T("Build this trail"), T("Trees make way, snow gets groomed."), T("Enter"));
            for (int i = 0; i < Widths.Length; i++)
            {
                var (name, meters, about) = Widths[i];
                var details = Kit.Box("card__facts", new Icon("width", 19f, Palette.SoftInk), Kit.Text(T("{0} m wide", Kit.Number(meters)), "card__fact"));
                _cards[i] = new BuildCard(Palette.Blue, name, details, () => ui.Trails.SetWidth(meters));
                _cards[i].Picture.Add(new TrailArt((float)meters, i));
                ui.Tips.On(_cards[i], name, about);
                Cards.Add(_cards[i]);
            }

            _width = new Stepper(d => ui.Trails.SetWidth((ui.Trails.Draft?.WidthMeters ?? TrailDraft.DefaultWidthMeters) + 2 * d), 76f, 34f);
            ui.Tips.On(_width, T("Width"), T("Two meters at a time."), "[ ]");
            _name = new TextField { maxLength = 24, tripleClickSelectsLine = true }.Class("field").Wide(228f);
            _name.RegisterValueChangedCallback(e => ui.Trails.DraftName = e.newValue);
            Typing.Watch(_name);
            _slopes = new Switch(ShowSlopes);
            var form = Kit.Column(
                Kit.Row(Kit.Text(T("Name"), "soft").Wide(66f), _name),
                Kit.Row(Kit.Text(T("Width"), "soft").Wide(66f), _width).Margin(top: 10f),
                Kit.Row(_slopes, Kit.Text(T("Show steepness")).Margin(left: 10f)).Margin(top: 14f)).Margin(left: 12f, right: 20f);
            ui.Tips.On(_slopes, T("Steepness on the mountain"), T("Colors the slopes by how hard they ski."));
            Cards.Add(form);
        }

        /// <summary>The steepness takes the place of the map view that was on, until it is switched off here or the panel closes.</summary>
        void ShowSlopes(bool on)
        {
            _before ??= Ui.Views.Current;
            Ui.Views.Show(on ? MapView.Steepness : _before == MapView.Steepness ? MapView.None : _before.Value);
        }

        protected override void Closed()
        {
            if (_before.HasValue) Ui.Views.Show(_before.Value);
            _before = null;
        }

        public override void Refresh()
        {
            var tool = Ui.Trails;
            double width = tool.Draft?.WidthMeters ?? TrailDraft.DefaultWidthMeters;
            var widths = Widths;
            for (int i = 0; i < _cards.Length; i++) _cards[i].Selected = Math.Abs(width - widths[i].Meters) < 0.5;
            _width.Set(T("{0} m", Kit.Number(width)));
            _width.Less.Blocked = width <= TrailDraft.MinWidthMeters ? T("This is as narrow as it gets.") : null;
            _width.More.Blocked = width >= TrailDraft.MaxWidthMeters ? T("This is as wide as it gets.") : null;
            _slopes.Set(Ui.Terrain.SlopeOverlayVisible);
            if (!Inspection.UiFocus.IsTyping) _name.SetValueWithoutNotify(tool.DraftName);
            _name.textEdition.placeholder = tool.EffectiveDraftName;
            bool empty = tool.Draft == null || tool.Draft.IsEmpty;
            _undo.Blocked = empty ? T("Nothing to take back yet.") : null;
            _clear.Blocked = empty ? T("Nothing is drawn yet.") : null;
            string blocker = tool.ConfirmBlocker();
            Offer(blocker, tool.Quote?.Total);
            if (empty) Step(1, T("Start it at the top of a lift."));
            else if (tool.Draft.Count == 1) Step(2, T("Click your way down the slope."));
            else Step(3, blocker == null ? T("Go on down to a lift, or build.") : T("{0}.", Words.Sentence(blocker)));
        }

        protected override void Confirm()
        {
            var trail = Ui.Trails.TryConfirm();
            if (trail == null) Ui.Say(Words.Sentence(Ui.Trails.LastConfirmMessage), ToastKind.Bad);
            Refresh();
        }
    }

    /// <summary>Five buildings, placed with one click.</summary>
    public sealed class FacilityBuildPanel : BuildPanel
    {
        readonly Dictionary<FacilityKind, BuildCard> _cards = new Dictionary<FacilityKind, BuildCard>();

        public FacilityBuildPanel(UiContext ui) : base(ui, Palette.Coral, "building", T("Build a building"), () => ui.Buildings.Deactivate())
        {
            Action("turn-left", T("Turn left"), "[", () => ui.Buildings.Rotate(-1), T("15 degrees at a time."));
            Action("turn-right", T("Turn right"), "]", () => ui.Buildings.Rotate(1), T("15 degrees at a time."));
            Build.Show(false);
            foreach (var spec in FacilityCatalog.All)
            {
                var kind = spec.Kind;
                var details = Kit.Box("card__facts", new Icon(IconOf(kind), 19f, Palette.SoftInk), Kit.Text(Offers(ui, kind), "card__fact"));
                var card = new BuildCard(Palette.Coral, T(spec.Name), details, () => ui.Buildings.Draft.SetKind(kind));
                ui.Tips.On(card, T(spec.Name), About(kind), "C");
                _cards[kind] = card;
                Cards.Add(card);
            }
        }

        public static string IconOf(FacilityKind kind) => kind switch
        {
            FacilityKind.Lodge => "home",
            FacilityKind.TicketOffice => "ticket",
            FacilityKind.RentalShop => "rental",
            FacilityKind.Restaurant => "meal",
            _ => "parking",
        };

        public static string About(FacilityKind kind) => kind switch
        {
            FacilityKind.Lodge => T("A bit of everything under one roof: tickets, rental gear, a kitchen and a warm seat."),
            FacilityKind.TicketOffice => T("Ticket machines that never sleep. Shortens the morning line."),
            FacilityKind.RentalShop => T("Skis, boards and boots for everyone who came without."),
            FacilityKind.Restaurant => T("Hot soup and a view. Hungry guests ski on in a bad mood; fed ones in a good one."),
            _ => T("Two hundred spaces. No space, no guest: full lots send cars home."),
        };

        static string Offers(UiContext ui, FacilityKind kind)
        {
            var c = FacilityLevels.Base(FacilityCatalog.Get(kind), ui.Buildings.TicketWindows.Operations, ui.Buildings.Restaurants.Settings);
            return kind switch
            {
                FacilityKind.Lodge => T("{0}, all services", Kit.Count(c.Seats, "seat")),
                FacilityKind.TicketOffice => Kit.Count(c.TicketServers, "machine"),
                FacilityKind.RentalShop => Kit.Count(c.RentalSets, "set"),
                FacilityKind.Restaurant => Kit.Count(c.Seats, "seat"),
                _ => Kit.Count(c.ParkingSpaces, "space"),
            };
        }

        public override void Refresh()
        {
            var tool = Ui.Buildings;
            foreach (var pair in _cards)
            {
                pair.Value.Selected = pair.Key == tool.Draft.Kind;
                pair.Value.Show(Ui.Pictures.Of(pair.Key));
                long dollars = tool.BuildDollars(pair.Key);
                pair.Value.Price(Funds.Format(dollars), Ui.Funds.CanAfford(dollars));
            }

            Step(0, tool.DraftAffordable ? T("Click a level place near the base.") : T("Not enough cash for this one."));
        }

        protected override void Confirm()
        {
        }
    }

    /// <summary>A piece of trail between trees, seen from above, as wide as it says.</summary>
    sealed class TrailArt : VisualElement
    {
        readonly float _meters;
        readonly int _seed;

        public TrailArt(float meters, int seed)
        {
            _meters = meters;
            _seed = seed;
            pickingMode = PickingMode.Ignore;
            this.At(0f, 0f, 0f, 0f);
            generateVisualContent += Draw;
        }

        void Draw(MeshGenerationContext c)
        {
            float w = layout.width, h = layout.height;
            if (w < 10f) return;
            var p = c.painter2D;
            var all = new Rect(0f, 0f, w, h);
            Paint.Fill(p, all, 10f, Palette.Hex(0xDCE9F6), Palette.Hex(0xB7D0EA));
            Paint.Facets(c, all, 10f, 40f, _seed + 3, 0.4f);
            float Middle(float y) => w * 0.5f + Mathf.Sin(y / h * 3.6f + 0.6f) * w * 0.09f - (y / h - 0.5f) * w * 0.12f;
            float half = _meters * 0.95f;

            void Ribbon(float reach, Color color)
            {
                p.fillColor = color;
                p.BeginPath();
                for (int i = 0; i <= 16; i++) { float y = h * i / 16f; var at = new Vector2(Middle(y) - reach, y); if (i == 0) p.MoveTo(at); else p.LineTo(at); }
                for (int i = 16; i >= 0; i--) { float y = h * i / 16f; p.LineTo(new Vector2(Middle(y) + reach, y)); }
                p.ClosePath();
                p.Fill();
            }

            Ribbon(half + 3f, Palette.Hex(0xA9C6E4));
            Ribbon(half, Palette.Hex(0xFBFDFF));
            for (float line = -half + 5f; line < half - 2f; line += 5.5f)
            {
                p.strokeColor = Palette.Hex(0xD3E3F3);
                p.lineWidth = 1.3f;
                p.BeginPath();
                for (int i = 0; i <= 16; i++) { float y = h * i / 16f; var at = new Vector2(Middle(y) + line, y); if (i == 0) p.MoveTo(at); else p.LineTo(at); }
                p.Stroke();
            }

            for (int row = 0; row < 7; row++)
            for (int i = 0; i < 13; i++)
            {
                float y = h * (row + 0.75f) / 7f + (Paint.Noise(_seed, row, i, 1) - 0.5f) * 8f, x = w * (i + Paint.Noise(_seed, row, i, 2)) / 13f, size = 8f + 5f * Paint.Noise(_seed, row, i, 3);
                if (Mathf.Abs(x - Middle(y)) < half + size * 0.75f || x < 7f || x > w - 7f || y < size * 1.5f || y > h - 3f) continue;
                Tree(p, x, y, size, Paint.Noise(_seed, row, i, 4));
            }
        }

        static void Tree(Painter2D p, float x, float y, float size, float shade)
        {
            Vector2 At(float dx, float dy) => new Vector2(x + dx * size, y + dy * size);
            Paint.Polygon(p, new Color(0.1f, 0.22f, 0.42f, 0.22f), At(-0.3f, 0f), At(0.9f, 0.18f), At(0.4f, -0.35f));
            Color dark = Color.Lerp(Palette.Hex(0x1F5A48), Palette.Hex(0x2C6E55), shade), light = Color.Lerp(Palette.Hex(0x37866A), Palette.Hex(0x4B9C7C), shade);
            Paint.Polygon(p, dark, At(0f, -1.5f), At(0.52f, 0f), At(0f, 0.08f));
            Paint.Polygon(p, light, At(0f, -1.5f), At(-0.52f, 0f), At(0f, 0.08f));
            Paint.Polygon(p, Color.white, At(0f, -1.5f), At(0.17f, -0.98f), At(0f, -0.86f), At(-0.2f, -0.98f));
        }
    }
}
