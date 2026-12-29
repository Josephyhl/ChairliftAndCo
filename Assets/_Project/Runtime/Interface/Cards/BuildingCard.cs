using System;
using System.Collections.Generic;
using ChairliftCo.Core.Buildings;
using ChairliftCo.Core.Economy;
using ChairliftCo.Runtime.Construction;
using UnityEngine;
using UnityEngine.UIElements;

namespace ChairliftCo.Runtime.Interface
{
    /// <summary>One building: what it offers and how busy each service is, its size, its meals, its costs, and opening, enlarging and selling it.</summary>
    public sealed class BuildingCard : InspectorCard
    {
        readonly VisualElement _picture = Kit.Box("side__picture");
        readonly Label _state, _switchText, _mealCost, _size, _adds, _cost;
        readonly Service _tickets, _rental, _kitchen, _seats, _spaces;
        readonly VisualElement _mealBox, _sizeBox;
        readonly Stepper _mealStep;
        readonly Switch _open;
        readonly PuffButton _enlarge, _sell;
        readonly SizePips _pips = new SizePips();
        readonly Notes _notes = new Notes();
        FacilitySite _site;

        public BuildingCard(UiContext ui) : base(ui, Palette.Coral)
        {
            _state = Kit.Text("", "night bold");
            _picture.Add(new Plate(PlateLook.Night, 14f).Class("side__state").With(_state));
            _switchText = Kit.Text("", "bold");
            _open = new Switch(SetOpen);
            _tickets = new Service("ticket", "Tickets");
            _rental = new Service("rental", "Rental gear");
            _kitchen = new Service("meal", "Meals");
            _seats = new Service("seat", "Seats");
            _spaces = new Service("parking", "Parking spaces");
            _mealCost = Kit.Text("", "soft small");
            _mealStep = new Stepper(d =>
            {
                ui.Buildings.AdjustMeals(ui.Buildings.Restaurants.Of(_site.Id), d * FacilityPlacementTool.MealsStep);
                Refresh();
            }, 70f, 34f);
            _mealBox = new Plate(PlateLook.Ice, 13f).Class("row switchrow").With(Kit.Column(Kit.Text("Meals a day", "bold"), _mealCost), Kit.Spring(), _mealStep);
            ui.Tips.On(_mealBox, () => ("Meals to prepare", "From the next morning on, " + Funds.Format(ui.Funds.Settings.IngredientDollars) + " of food each, paid when the day opens. Too few and guests stay hungry; what is left over at night is thrown away."));
            _size = Kit.Text("", "bold");
            _adds = Kit.Text("", "wrap soft small");
            _enlarge = Kit.Push(Palette.Green, "enlarge", "Enlarge", Enlarge, 46f);
            _sizeBox = Kit.Column(Kit.Row(_pips, _size.Margin(left: 10f), Kit.Spring(), _enlarge), _adds.Margin(top: 6f));
            ui.Tips.On(_enlarge, "Enlarge it", "It grows at once; nobody has to leave.");
            _cost = Kit.Text("", "wrap");
            Body.With(_picture, _notes, _kitchen, _mealBox, _seats, _tickets, _rental, _spaces, SwitchRow(_switchText, _open), Heading("SIZE"), _sizeBox, Heading("COSTS"), _cost);
            ui.Tips.On(_open, "Open or closed", "Counts from the next morning on. A closed building costs only its upkeep.");
            _sell = Kit.Push(Palette.Red, "money", "Sell", () => AskToSell(ui, _site), 42f);
            Footer.With(Kit.Push(Palette.Snow, "tag", "Prices", () => ui.OpenAt(MainPanel.Money, MoneyWindow.Prices), 42f), Kit.Spring(), ui.Tips.On(_sell, "Sell it", "For part of what it is still worth."));
        }

        protected override object Subject => _site;

        public override bool Take(Selection selection)
        {
            _site = selection.Building;
            if (_site == null) return false;
            Refresh();
            return true;
        }

        void SetOpen(bool open)
        {
            bool done = Ui.Buildings.SetOpen(_site, open);
            Ui.Say(Words.Sentence(Ui.Buildings.LastMessage) + ".", done ? ToastKind.Info : ToastKind.Bad);
            Refresh();
        }

        void Enlarge()
        {
            bool done = Ui.Buildings.TryUpgrade(_site);
            Ui.Say(Words.Sentence(Ui.Buildings.LastMessage) + ".", done ? ToastKind.Good : ToastKind.Bad);
            Refresh();
        }

        /// <summary>Asks whether a building is to be sold, and sells it on yes.</summary>
        public static void AskToSell(UiContext ui, FacilitySite site) => ui.Ask(new Question
        {
            Icon = "money", Title = "Sell " + site.Name + "?", Yes = "Sell for " + Funds.Format(ui.Buildings.SaleDollars(site)), Text = "Everything it offers is gone at once, and the forest takes its place back.",
            Do = () =>
            {
                bool done = ui.Buildings.Sell(site);
                ui.Say(Words.Sentence(ui.Buildings.LastMessage) + ".", done ? ToastKind.Good : ToastKind.Bad);
                if (done) ui.Selection.Clear();
            },
        });

        public override void Refresh()
        {
            if (_site == null) return;
            var tool = Ui.Buildings;
            var level = Ui.Funds.Settings.Of(_site.Kind).At(_site.Level);
            Name(FacilityBuildPanel.IconOf(_site.Kind), Palette.Coral, _site.Name, level.Name + " " + _site.Spec.Name.ToLowerInvariant());
            var picture = Ui.Pictures.Of(_site.Kind);
            if (picture != null && _picture.style.backgroundImage.value.texture != picture) _picture.style.backgroundImage = new StyleBackground(picture);
            _state.text = _site.IsOpen ? "Open" : "Closed";
            _state.style.color = _site.IsOpen ? Palette.GoodOnNight : Palette.NightText;
            _open.Set(_site.OpensNext);
            _switchText.text = Ui.Planning ? _site.OpensNext ? "Opens in the morning" : "Stays closed" : _site.OpensNext ? "Open tomorrow" : "Closed from tomorrow";
            Services(Ui.Now);

            var quote = tool.UpgradeOf(_site);
            _pips.Set(_site.Level, Ui.Funds.Settings.Of(_site.Kind).Levels.Length);
            _size.text = level.Name;
            _enlarge.Show(quote != null);
            if (quote != null)
            {
                _enlarge.Say(Funds.Format(quote.CostDollars));
                _enlarge.Blocked = Ui.Funds.CanAfford(quote.CostDollars) ? null : "You need " + Funds.Format(quote.CostDollars) + " and have " + Kit.Dollars(Ui.Funds.BalanceCents) + ".";
                _adds.text = quote.Next.Name + ": " + Adds(quote.CapacityNow, quote.CapacityNext) + ", for " + Funds.Format(quote.MoreADay) + " more a day.";
            }
            else _adds.text = "As large as it gets.";

            var day = tool.DayCostOf(_site);
            _cost.text = Funds.Format(day.Open) + " a day open, " + Funds.Format(day.Closed) + " closed.";
            string blocker = tool.SaleBlocker(_site);
            _sell.Blocked = blocker == null ? null : Words.Sentence(blocker) + ".";
            _sell.Say(blocker == null ? "Sell for " + Funds.Format(tool.SaleDollars(_site)) : "Sell");
        }

        void Services(double now)
        {
            var tool = Ui.Buildings;
            bool running = !Ui.Planning && _site.IsOpen;
            // Before the day opens the figures are still those of the day before; on the first morning there are none.
            bool some = !Ui.Planning || Ui.Business.LastDay != null;
            string when = Ui.Planning ? " yesterday" : " today";
            string Past(int count, string what) => some ? " · " + Kit.Number(count) + " " + what + when : "";
            _notes.Begin();
            var point = tool.TicketWindows.PointOf(_site.Id);
            _tickets.Show(point != null);
            if (point != null)
            {
                int waiting = point.Queue.Waiting;
                double wait = point.Queue.EstimatedWait(now);
                _tickets.Set(running ? waiting == 0 ? "No line" : Kit.Number(waiting) + " in line" : "Closed", Kit.Count(point.Machines, point.IsOffice ? "machine" : "window") + Past(tool.TicketWindows.AdmittedAt(_site.Id), "served")
                    + (running && waiting > 0 ? " · about " + Kit.Span(wait) : ""), waiting / Math.Max(1.0, 12.0), waiting >= 12 ? Palette.Red.Main : waiting >= 5 ? Palette.Amber.Main : Palette.Green.Main);
                if (running && waiting >= 12) _notes.Say(NoteKind.Warning, "The ticket line is long. A ticket office or a larger building would help.");
            }

            var desk = tool.Rentals.Of(_site.Id);
            _rental.Show(desk != null);
            if (desk != null)
            {
                double free = desk.Available / (double)Math.Max(1, desk.Sets);
                _rental.Set(Kit.Number(desk.Available) + " of " + Kit.Number(desk.Sets) + " left", Kit.Count(desk.Counters, "counter") + Past(desk.RentedToday, "rented")
                    + (running && desk.Queue.Waiting > 0 ? " · " + Kit.Number(desk.Queue.Waiting) + " in line" : ""), free, free <= 0.0 ? Palette.Red.Main : free < 0.2 ? Palette.Amber.Main : Palette.Green.Main);
                if (running && tool.Rentals.Available == 0) _notes.Say(NoteKind.Warning, "No gear left. A rental shop or a larger building would help.");
            }

            var food = tool.Restaurants.Of(_site.Id);
            _kitchen.Show(food != null);
            _seats.Show(food != null);
            _mealBox.Show(food != null);
            if (food != null)
            {
                double left = food.Prepared > 0 ? food.Left / (double)food.Prepared : 0.0;
                _kitchen.Set(running ? Kit.Number(food.Left) + " of " + Kit.Number(food.Prepared) + " left" : "Closed", Kit.Count(food.Stations, "cook") + Past(food.Sold, "sold") + (food.LeftHungry > 0 ? " · " + Kit.Number(food.LeftHungry) + " left hungry" : ""),
                    left, left <= 0.0 && running ? Palette.Red.Main : left < 0.2 ? Palette.Amber.Main : Palette.Green.Main);
                int taken = food.Room.InUse;
                double full = taken / (double)Math.Max(1, food.Seats);
                _seats.Set(Kit.Number(taken) + " of " + Kit.Number(food.Seats) + " taken", running && food.Waiting > 0 ? Kit.Number(food.Waiting) + " wait for a meal" : "Nobody waits", full, full > 0.92 ? Palette.Red.Main : full > 0.7 ? Palette.Amber.Main : Palette.Green.Main);
                _mealCost.text = _site.OpensNext ? Funds.Format(food.MealsPerDay * Ui.Funds.Settings.IngredientDollars) + " each morning" : "None while it is closed";
                _mealStep.Set(Kit.Number(food.MealsPerDay));
                _mealStep.Less.Blocked = food.MealsPerDay <= 0 ? "None is none." : null;
                _mealStep.More.Blocked = tool.MealsBlocker(food) is string dear ? Words.Sentence(dear) + "." : null;
                if (Ui.Planning && tool.FoodBlocker is string blocker && food.MealsPerDay > food.UsualMeals) _notes.Say(NoteKind.Error, blocker + ".");
                if (running && food.Prepared > 0 && food.Left == 0) _notes.Say(NoteKind.Warning, tool.Restaurants.OrderedEnough ? "Sold out. There will be more tomorrow." : "Sold out. Prepare more meals for tomorrow.");
                if (Ui.Planning && food.LeftHungry > 0) _notes.Say(NoteKind.Warning, Kit.Count(food.LeftHungry, "guest") + (food.Sold >= food.Prepared ? " got no meal yesterday: sold out." + (tool.Restaurants.OrderedEnough ? "" : " Prepare more.") : " gave up on the line for a meal yesterday. A larger kitchen would help."));
            }

            var lot = tool.Parking.Of(_site.Id);
            _spaces.Show(lot != null);
            if (lot != null)
            {
                double full = lot.Used / (double)Math.Max(1, lot.Spaces);
                _spaces.Set(Kit.Number(lot.Used) + " of " + Kit.Number(lot.Spaces) + " taken", (some ? Kit.Number(lot.ParkedToday) + " parked" + when : "Free all day long"), full, full > 0.98 ? Palette.Red.Main : full > 0.85 ? Palette.Amber.Main : Palette.Green.Main);
                if (lot.IsFull) _notes.Say(NoteKind.Warning, "Full. Guests without a space turn around.");
            }

            _notes.End();
        }

        static string Adds(FacilityCapacity now, FacilityCapacity next)
        {
            var parts = new List<string>();
            void Part(int more, string one, string many = null) { if (more > 0) parts.Add("+" + Kit.Count(more, one, many)); }
            Part(next.Seats - now.Seats, "seat");
            Part(next.KitchenStations - now.KitchenStations, "cook");
            Part(next.TicketServers - now.TicketServers, "ticket machine");
            Part(next.RentalCounters - now.RentalCounters, "counter");
            Part(next.RentalSets - now.RentalSets, "rental set");
            Part(next.ParkingSpaces - now.ParkingSpaces, "space");
            return string.Join(", ", parts);
        }

        /// <summary>One thing a building offers and how much of it is in use.</summary>
        sealed class Service : VisualElement
        {
            readonly Label _value, _small;
            readonly Meter _meter = new Meter(12f);

            public Service(string icon, string name)
            {
                this.Class("row service").pickingMode = PickingMode.Ignore;
                _value = Kit.Text("", "bold");
                _small = Kit.Text("", "wrap soft small").Margin(top: 4f);
                this.With(new Badge(icon, Palette.Coral, 40f, 12f), Kit.Column(Kit.Row(Kit.Text(name), Kit.Spring(), _value), _meter.Margin(top: 5f), _small).Grow().Margin(left: 12f));
            }

            public void Set(string value, string small, double share, Color color)
            {
                _value.text = value;
                _small.text = small;
                _meter.Set(share, color);
            }
        }

        /// <summary>Three houses growing in size; those reached are filled.</summary>
        sealed class SizePips : VisualElement
        {
            int _level, _of;

            public SizePips()
            {
                pickingMode = PickingMode.Ignore;
                this.Size(84f, 34f);
                generateVisualContent += c =>
                {
                    var p = c.painter2D;
                    float x = 0f;
                    for (int i = 1; i <= _of; i++)
                    {
                        float size = 14f + 6f * i, low = layout.height - 2f;
                        var color = i <= _level ? Palette.Coral.Main : Palette.Hex(0xC9D7E6);
                        Paint.Fill(p, new Rect(x + size * 0.12f, low - size * 0.62f, size * 0.76f, size * 0.62f), 2f, color);
                        Paint.Polygon(p, i <= _level ? Palette.Coral.Dark : Palette.Hex(0xAFC2D6), new Vector2(x, low - size * 0.56f), new Vector2(x + size * 0.5f, low - size * 1.05f), new Vector2(x + size, low - size * 0.56f));
                        x += size + 4f;
                    }
                };
            }

            public void Set(int level, int of)
            {
                if (level == _level && of == _of) return;
                _level = level;
                _of = of;
                MarkDirtyRepaint();
            }
        }
    }
}
