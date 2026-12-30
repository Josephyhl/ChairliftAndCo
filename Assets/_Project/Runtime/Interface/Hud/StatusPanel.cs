using System;
using ChairliftCo.Core.Economy;
using ChairliftCo.Core.Guests;
using ChairliftCo.Core.Simulation;
using ChairliftCo.Runtime.Audio;
using ChairliftCo.Runtime.Guests;
using ChairliftCo.Runtime.Simulation;
using UnityEngine;
using UnityEngine.UIElements;

namespace ChairliftCo.Runtime.Interface
{
    /// <summary>The resort at a glance, at the bottom right: cash, guests, mood and reputation, the time of day and how fast it runs.</summary>
    public sealed class StatusPanel : VisualElement
    {
        readonly UiContext _ui;
        readonly Label _cash, _today, _guests, _mood, _reputation, _date, _season, _day, _clock, _openTitle, _openText;
        readonly Icon _todayIcon, _openIcon = new Icon("sun", 46f);
        readonly VisualElement _todayPill, _running, _planning;
        readonly MoodFace _face;
        readonly DayTrack _track;
        readonly WeatherStrip _weather;
        readonly PuffButton _pause, _open, _skip, _toEvening, _toMorning;
        readonly VisualElement _skips;
        readonly PuffButton[] _speeds = new PuffButton[GameSpeeds.All.Count];
        MoodSummary _summary;
        bool _morning;
        float _morningCame;

        /// <summary>The large button that goes on: to the next morning while the resort gets ready, else to the open day.</summary>
        public VisualElement OpenButton => _open;

        /// <summary>The first of the faster speeds, and the way straight to the evening.</summary>
        public VisualElement FasterButton => _speeds[GameSpeeds.Start];

        public VisualElement EveningButton => _toEvening;

        /// <summary>The player has set the clock going or stopped it.</summary>
        public event Action TimeChosen;

        public StatusPanel(UiContext ui, Action openMoney, Action openGuests, Action openPrices, Action openSeason, Action seasonOver)
        {
            _ui = ui;
            this.Class("status-place");
            var plate = new Plate(PlateLook.Night, 22f, true, 5).Class("status").Solid();
            Add(plate);

            // Cash and what the day has made of it.
            _cash = Kit.Text("", "night status__cash");
            _today = Kit.Text("", "status__today");
            _todayIcon = new Icon("trend-up", 22f);
            _todayPill = Kit.Box("status__pill", _todayIcon, _today);
            var money = Kit.Row(new Badge("money", Palette.Gold, 48f, 24f), _cash.Margin(left: 12f), Kit.Spring(), _todayPill);
            money.Class("status__money");
            ui.Tips.On(money, () => ("Cash", CashTip()));
            money.OnClick(e => openMoney());

            // Guests, mood, reputation.
            _guests = Kit.Text("", "night status__value");
            _mood = Kit.Text("", "night status__value");
            _reputation = Kit.Text("", "night status__value");
            _face = new MoodFace(36f);
            var guests = Well(new Icon("guests", 34f, Palette.Hex(0x7FE0AE)), _guests);
            var mood = Well(_face, _mood);
            var reputation = Well(new Icon("star", 34f, Palette.Hex(0xFFCF5A)), _reputation);
            ui.Tips.On(guests, () => ("Guests at the resort", GuestsTip()));
            ui.Tips.On(mood, () => ("Mood", MoodTip()));
            ui.Tips.On(reputation, () => ("Reputation", ReputationTip()));
            guests.OnClick(e => openGuests());
            mood.OnClick(e => openGuests());
            reputation.OnClick(e => openPrices());
            var wells = Kit.Row(guests.Grow(), Kit.Gap(10f), mood.Grow(), Kit.Gap(10f), reputation.Grow()).Margin(top: 12f);

            // The date and how much of the winter is left.
            _date = Kit.Text("", "night status__date");
            _season = Kit.Text("", "night-soft status__season");
            var date = new Plate(PlateLook.Well, 14f).Class("row status__datewell").With(new Icon("calendar", 28f, Palette.Hex(0x8FC7FF)), _date.Margin(left: 11f), Kit.Spring(), _season);
            ui.Tips.On(date, () => ("Winter " + _ui.Business.Calendar.NameOf(_ui.Business.SeasonEnded?.Season ?? _ui.Business.Season), SeasonTip()), "K");
            date.OnClick(e => openSeason());

            // The day while it runs.
            _day = Kit.Text("", "night-soft status__day");
            _clock = Kit.Text("", "night status__clock");
            _pause = ui.Tips.On(Speed("pause", TogglePause), () => _ui.Business.TimePasses ? ("Pause", "Time stands still; you can still build and look around.") : ("Go on", _ui.Planning ? "Watch the night go by, " + Kit.Number(ResortBusiness.NightPace) + " times as fast as a day." : "The day goes on."), "Space");
            var speeds = Kit.Row(_pause.Margin(right: 12f));
            string[] icons = { "play", "fast2", "fast3", "fast4" };
            for (int i = 0; i < _speeds.Length; i++)
            {
                int index = i;
                _speeds[i] = ui.Tips.On(Speed(icons[i], () => SetSpeed(index)), () => (GameSpeeds.Name(index), GameSpeeds.Describe(index, _ui.Traffic.Day.CloseSeconds) + (_ui.Business.SimulateSnow ? ", the night " + Kit.Span((24.0 * 3600.0 - _ui.Traffic.Day.CloseSeconds) / GameSpeeds.All[index] / ResortBusiness.NightPace) : "")), (i + 1).ToString());
                speeds.Add(_speeds[i].Margin(right: i + 1 < _speeds.Length ? 6f : 0f));
            }

            _track = new DayTrack().Margin(top: 12f);
            var hours = Kit.Column(_day, _clock);
            hours.pickingMode = PickingMode.Position;
            ui.Tips.On(hours, () => _ui.Planning ? ("Before the resort opens", "The snow guns and the snowcats work, and the weather goes on. You can build and change everything meanwhile.") : ("Opening hours", DayTip()));
            _toEvening = ui.Tips.On(Kit.Push(Palette.Night, "skip", "To the evening", () => Skip(SkipTo.Evening), 46f), () => ("Skip to the evening", "The rest of the day runs as fast as the computer can, up to the evening's accounts. " + SameAsWatched), "5");
            _toMorning = ui.Tips.On(Kit.Push(Palette.Night, "sunrise", "To the morning", SkipToMorning, 46f), () => ("Skip to tomorrow morning", "The rest of the day runs as fast as the computer can, and then the night with its snow guns and snowcats. " + SameAsWatched), "P");
            (_toEvening.name, _toMorning.name) = ("skip-to-evening", "skip-to-morning");
            _skips = Kit.Row(_toEvening.Grow(), _toMorning.Margin(left: 10f).Grow()).Margin(top: 12f);
            _running = Kit.Column(Kit.Row(hours, Kit.Spring(), speeds), _track, _skips).Class("status__time");

            // Between days.
            _openTitle = Kit.Text("", "puff__text status__open");
            _openText = Kit.Text("", "puff__text status__opentext");
            _open = new PuffButton(Palette.Green, () =>
            {
                if (_ui.Business.SeasonEnded != null) seasonOver();
                else OpenDay();
            }, 18f, 6f).Tall(78f);
            _open.Holding(_openIcon, Kit.Column(_openTitle, _openText).Margin(left: 12f));
            ui.Tips.On(_open, () => _ui.Business.SeasonEnded != null ? ("The winter is over", "Look back on it, then go on to the next one.") : (OpenTitle(), OpenTip()), "N");
            _skip = ui.Tips.On(new PuffButton(Palette.Night, SkipNight, 18f, 6f).Size(84f, 78f).Holding(new Icon("moon", 40f)), () => !_ui.Business.IsNight ? ("Wait a day", "Stay closed today and look again tomorrow. " + WaitCosts()) : ("Skip to morning", "The night's work is done at once and paid for, just as if you had watched it. The resort stays closed until you open it."), "P");
            _skip.name = "skip-night";
            _planning = Kit.Row(_open.Grow(), _skip.Margin(left: 10f)).Class("status__time");

            _weather = new WeatherStrip(ui);
            plate.With(money, wells, date.Margin(top: 10f), _weather.Margin(top: 10f), _running, _planning);
        }

        static VisualElement Well(VisualElement icon, Label value) => new Plate(PlateLook.Well, 14f).Class("row status__well").With(icon, Kit.Spring(), value, Kit.Spring());

        static PuffButton Speed(string icon, Action click) => new PuffButton(Palette.Night, click, 12f, 4f).Size(48f, 46f).Holding(new Icon(icon, 26f));

        public void TogglePause()
        {
            if (_ui.Planning && !_ui.Business.IsNight && !_ui.Business.Preparing) return;
            LetPass(!_ui.Business.TimePasses);
            this.Sound(_ui.Business.TimePasses ? Cue.Resume : Cue.Pause);
            TimeChosen?.Invoke();
            Refresh();
        }

        public void SetSpeed(int index)
        {
            _ui.Business.Skip(SkipTo.Nowhere);
            _ui.Clock.SetSpeed(GameSpeeds.All[index]);
            this.Sound(Cue.Speed1 + index);
            LetPass(true);
            TimeChosen?.Invoke();
            Refresh();
        }

        const string SameAsWatched = "Everything comes out just as if you had watched it. A speed or the pause ends it on the way.";

        /// <summary>Hurries through what is left of the open day (D120).</summary>
        public void Skip(SkipTo target)
        {
            if (!_ui.Business.Skip(target)) return;
            this.Sound(Cue.Speed4);
            TimeChosen?.Invoke();
            Refresh();
        }

        /// <summary>On to the next morning, wherever in the day or the night it is now; from the morning on that is a day with the resort closed.</summary>
        public void SkipToMorning()
        {
            if (_ui.Planning) SkipNight();
            else Skip(SkipTo.Morning);
        }

        void LetPass(bool on)
        {
            if (on && _ui.Business.Preparing && !_ui.Business.IsNight) _ui.Business.OpenDay(); // this morning is used up
            _ui.Business.TimePasses = on;
            if (on && _ui.Business.IsNight && !_ui.Business.TimePasses) _ui.Say(_ui.Business.CashWarning(), ToastKind.Bad); // first the bills
        }

        /// <summary>To the next morning with the resort closed: through the night, or in the morning a day of waiting.</summary>
        public void SkipNight()
        {
            var business = _ui.Business;
            if (business.SeasonEnded != null) return;
            if (_morning && !business.Preparing && Time.unscaledTime - _morningCame < SecondClick) return;
            if (!business.WaitADay()) _ui.Say(OpenBlocker(_ui) ?? business.CashWarning(), ToastKind.Bad);
            Refresh();
        }

        /// <summary>For so long after the night a click or a key is still meant for the night: a day of an open winter must not be lost by it.</summary>
        const float SecondClick = 0.8f;

        public void OpenDay()
        {
            if (WindWords.WaitsForMorning(_ui))
            {
                SkipNight(); // then it shows whether there is snow enough
                return;
            }

            string blocker = OpenBlocker(_ui), shut = WindWords.Shut(_ui), day = _ui.DateName(_ui.Business.Day);
            if (_ui.Business.Preparing)
            {
                if (blocker != null) _ui.Say(blocker, ToastKind.Bad);
                else if (!_ui.Business.CanOpenSeason) SkipNight();
                else if (_ui.Business.OpenSeason()) _ui.Say("Open for the season: " + day + ". Good morning!", ToastKind.Good);
                Refresh();
                return;
            }

            if (blocker == null && !_ui.Business.OpenDay()) blocker = OpenBlocker(_ui) ?? "The day cannot open now."; // the bills were looked at once more
            if (blocker != null) _ui.Say(blocker, ToastKind.Bad);
            else if (_ui.Planning) _ui.Say("Closed on " + day + ": " + (shut ?? "no trail was open in the morning") + ".", ToastKind.Info);
            else _ui.Say("Open: " + day + ". Good morning!", ToastKind.Good);
            Refresh();
        }

        /// <summary>Why the next day cannot be opened yet, or null.</summary>
        public static string OpenBlocker(UiContext ui)
        {
            var business = ui.Business;
            if (business.SeasonEnded != null) return "The winter is over: go on to the next one first.";
            if (!ui.Funds.Unlimited)
            {
                if (business.Bankrupt) return "The resort is bankrupt: go on in the sandbox or start over from the menu.";
                if (MustPay(ui) && ui.Funds.BalanceCents + Money.Cents(business.WithinReach) >= 0) return business.CashWarning();
            }

            if (business.Preparing && !business.CanOpenSeason) return null;
            if (WindWords.Shut(ui) == null && ui.Buildings.FoodBlocker is string food) return Words.Sentence(food) + ".";
            if (business.NoTrailOpen) return null;
            var offer = ui.Traffic.Offer();
            return offer.Lifts == 0 ? "Build a lift first: nobody comes to a mountain without one."
                : offer.Runs == 0 ? "Draw a trail from the top of a lift back to its bottom first."
                : null;
        }

        /// <summary>Whether bills are overdue that have to be paid before another day opens.</summary>
        public static bool MustPay(UiContext ui) => ui.Business.Solvency.State == SolvencyState.MustSettle && ui.Funds.BalanceCents < 0;

        public void Refresh()
        {
            var business = _ui.Business;
            var funds = _ui.Funds;
            _cash.text = Kit.Dollars(funds.BalanceCents);
            _cash.style.color = funds.BalanceCents < 0 && !funds.Unlimited ? Palette.BadOnNight : Color.white;
            var today = business.Report(ReportPeriod.Today);
            long change = today?.NetCashCents ?? 0;
            _today.text = funds.Unlimited ? "Sandbox" : Kit.Change(change);
            var tint = funds.Unlimited || Math.Abs(change) < 50 ? Palette.NightText : change > 0 ? Palette.GoodOnNight : Palette.BadOnNight;
            _today.style.color = tint;
            _todayPill.Show(funds.Unlimited || !_ui.Planning || Math.Abs(change) >= 50);
            _todayIcon.Show(change < 0 ? "trend-down" : "trend-up").Tint(tint).Show(!funds.Unlimited && Math.Abs(change) >= 50);

            _summary = MoodSummary.Of(_ui.Guests.Roster.Guests);
            bool planning = _ui.Planning;
            double mood = _summary.Average;
            if (double.IsNaN(mood) && business.LastDay != null) mood = business.LastDay.Visitors.AverageSatisfaction;
            _guests.text = Kit.Number(_ui.Guests.Roster.Present);
            _mood.text = double.IsNaN(mood) ? "—" : Kit.Number(mood);
            _face.Set(mood / 100.0);
            _reputation.text = Kit.Number(business.Reputation.Score);

            var calendar = business.Calendar;
            bool over = business.SeasonEnded != null;
            int shown = business.Today;
            _date.text = calendar.Describe(shown);
            var holiday = over ? null : business.BusyDay(shown).Holiday;
            _season.style.color = holiday != null ? Palette.Hex(0xFFCF5A) : new StyleColor(StyleKeyword.Null);
            _season.text = over ? "Winter " + business.SeasonEnded.Name + " is over" : business.Preparing ? "Not open yet" : holiday != null ? holiday.Name : "Day " + calendar.DayOfSeason(shown) + " of " + calendar.DaysIn(calendar.SeasonOf(shown));
            _weather.Refresh();
            bool night = business.IsNight;
            bool preparing = business.Preparing, ready = preparing && business.CanOpenSeason;
            _running.Show(!planning || night || preparing);
            _track.Show(!planning);
            _planning.Show(planning);
            _skip.Show(preparing ? ready : !over);
            bool morning = planning && !night && !over;
            if (morning && !_morning) _morningCame = Time.unscaledTime;
            _morning = morning;
            _skips.Show(!planning);
            Choose(_toEvening, business.Skipping == SkipTo.Evening);
            Choose(_toMorning, business.Skipping == SkipTo.Morning);
            if (night || preparing) (_day.text, _clock.text) = (NightText(business), Kit.TimeOfDay(business.Hour));
            if (planning)
            {
                string blocker = over ? null : OpenBlocker(_ui), shut = WindWords.Shut(_ui);
                _openTitle.text = over ? "The winter is over" : OpenTitle();
                bool snow = business.NoTrailOpen, waits = WindWords.WaitsForMorning(_ui);
                if (preparing && !waits) snow = false;
                _open.Tone = waits || preparing && !ready ? Palette.Blue : shut != null ? Palette.Amber : Palette.Green;
                _openIcon.Show(waits ? "moon" : snow ? "snow" : shut != null ? Words.IconOf(business.WeatherOn(business.Day).Kind) : "sun");
                _open.Blocked = blocker;
                _openText.text = !over && preparing && blocker == null && !ready ? waits ? "Getting ready for the winter" : business.OpeningChecks().Find(c => c.Missing != null).Missing : over ? "See how it went" : blocker != null ? MustPay(_ui) ? "Pay the bills first" : "Not ready yet" : snow && !business.ImpactOn(business.Day).Closed ? waits ? "No trail is open yet" : "No trail is open" : shut != null ? shut + ": too much to open" : "About " + Kit.Count((long)Math.Round(business.Forecast().Total), "guest") + " will come";
            }
            else
            {
                double now = _ui.Now;
                var stage = _ui.Traffic.Stage;
                bool held = _ui.Traffic.AdmissionsSuspended && stage != OperatingStage.Closing;
                _day.text = business.Skipping != SkipTo.Nowhere ? "Skipping ahead" : held ? _ui.Traffic.SuspendedForSnow ? "Every trail is closed" : "Lifts on wind hold" : StageText(_ui.Traffic, stage);
                _day.style.color = held || stage == OperatingStage.LastChair ? Palette.Hex(0xFFC75A) : stage == OperatingStage.Closing ? Palette.Hex(0xFF9E8A) : new StyleColor(StyleKeyword.Null);
                _clock.text = _ui.Traffic.Day.TimeOfDay(now);
                _track.Set(now / _ui.Traffic.Day.CloseSeconds, _ui.Traffic.Day.LastChairSeconds / _ui.Traffic.Day.CloseSeconds);
            }

            if (night || preparing) _day.style.color = new StyleColor(StyleKeyword.Null);
            bool paused = !business.TimePasses;
            _pause.Selected = paused;
            int speed = GameSpeeds.IndexOf(_ui.Clock.Speed);
            for (int i = 0; i < _speeds.Length; i++)
                Choose(_speeds[i], !paused && i == speed && business.Skipping == SkipTo.Nowhere);

            _pause.Tone = paused ? Palette.Amber : Palette.Night;
        }

        static void Choose(PuffButton button, bool on) => (button.Tone, button.Selected) = (on ? Palette.Green : Palette.Night, on);

        /// <summary>What part of the hours before the next opening it is.</summary>
        static string NightText(ResortBusiness business) => business.Preparing ? "Getting ready" : business.Hour >= business.Traffic.Day.OpensAtHour ? business.Hour < 16.0 ? "Closed today" : "The evening before" : business.Hour < 5.0 ? "The night before" : "Early morning";

        /// <summary>"Last chair at 16:00": what part of its day the resort is in.</summary>
        static string StageText(GuestTraffic traffic, OperatingStage stage)
        {
            var day = traffic.Day;
            string close = day.TimeOfDay(day.CloseSeconds);
            return stage switch
            {
                OperatingStage.NoMoreAdmissions => "Ticket sales over",
                OperatingStage.LastChair => "Last chair at " + close,
                OperatingStage.Closing => "Closed, " + Kit.Number(traffic.Guests.Roster.Present) + " leaving",
                _ => "Open until " + close,
            };
        }

        string DayTip()
        {
            var day = _ui.Traffic.Day;
            string close = day.TimeOfDay(day.CloseSeconds);
            if (_ui.Traffic.SuspendedForSnow && _ui.Traffic.Stage != OperatingStage.Closing) return "No trail has enough snow or is allowed to open. Nobody new is let in until one opens again; open until " + close + ".";
            if (_ui.Traffic.AdmissionsSuspended && _ui.Traffic.Stage != OperatingStage.Closing) return "The wind is too strong for every lift. Nobody new is let in until one runs again; open until " + close + ".";
            return _ui.Traffic.Stage switch
            {
                OperatingStage.NoMoreAdmissions => "Nobody new has been let in since " + day.TimeOfDay(day.LastAdmissionSeconds) + ". The lifts run until " + close + ".",
                OperatingStage.LastChair => "Whoever stands in line at " + close + " still gets a ride. After that everybody goes home.",
                OperatingStage.Closing => "The lifts take nobody new. The day is settled when the last guest has handed back their gear and gone home; the clock stops by itself.",
                _ => "The lifts run until " + close + ". The last guests are let in at " + day.TimeOfDay(day.LastAdmissionSeconds) + ", and the last chair is called at " + day.TimeOfDay(day.LastChairSeconds) + ".",
            };
        }

        string CashTip()
        {
            var funds = _ui.Funds;
            if (funds.Unlimited) return "The sandbox: you can always pay.";
            var r = _ui.Business.Report(ReportPeriod.Today);
            string text = "";
            if (r != null)
            {
                text = "Today: " + Kit.Dollars(r.RevenueCents) + " earned, " + Kit.Dollars(r.ExpenseCents) + " spent on running the resort";
                if (r.CapitalCents != 0) text += ", " + Kit.Dollars(r.CapitalCents) + " invested in building";
                text += ".";
            }

            long debt = funds.Ledger.DebtCents;
            if (debt > 0) text += "\nYou owe the bank " + Kit.Dollars(debt) + ".";
            string warning = _ui.Business.CashWarning();
            return warning == null ? text : text + "\n" + warning;
        }

        string GuestsTip()
        {
            if (_ui.Planning)
            {
                var f = _ui.Business.Forecast();
                return f.Offer.Skiable ? "Nobody is here before you open. About " + Kit.Number(f.Total) + " are expected." : "Build a lift and a trail, and they will come.";
            }

            var a = _ui.Traffic.Account();
            string text = Kit.Number(a.Expected) + " still to come, " + Kit.Number(a.Left) + " gone home.";
            if (_summary.Hungry > 0) text += "\n" + Kit.Count(_summary.Hungry, "guest is", "guests are") + " hungry.";
            if (_summary.Tired > 0) text += "\n" + Kit.Count(_summary.Tired, "guest is", "guests are") + " tired.";
            return text;
        }

        string MoodTip()
        {
            if (_summary.Guests == 0)
            {
                var last = _ui.Business.LastDay;
                return last == null || double.IsNaN(last.Visitors.AverageSatisfaction) ? "Nobody has told you yet." : "How the guests of " + _ui.DateName(last.Day) + " went home.";
            }

            string text = Kit.Number(_summary.Happy) + " happy, " + Kit.Number(_summary.Content) + " content, " + Kit.Number(_summary.Unhappy) + " unhappy.";
            return _summary.Complaint.HasValue ? text + "\nWhat bothers them most: " + Words.Complaint(_summary.Complaint.Value) + "." : text;
        }

        string ReputationTip()
        {
            var r = _ui.Business.Reputation;
            string text = "What people say about the resort. The better it is, the more of them come.";
            if (Math.Abs(r.LastChange) >= 0.05) text += Kit.Of("\n{0}{1:0.0} after the last day.", r.LastChange > 0 ? "+" : "−", Math.Abs(r.LastChange));
            return text;
        }

        string SeasonTip()
        {
            var b = _ui.Business;
            var calendar = b.Calendar;
            if (b.SeasonEnded != null) return "Over. The next one begins on " + _ui.DateName(b.Day) + ".";
            int left = calendar.DaysLeftAfter(b.Day);
            var kind = b.BusyDay(b.Day);
            if (b.Preparing) return "Day " + calendar.DayOfSeason(b.Day) + " of " + calendar.DaysIn(b.Season) + ". The resort opens when you say so. " + WinterPage.Usual(b);
            return (kind.Holiday != null ? kind.Name + ": " : "") + Kit.Of("×{0:0.00} of an ordinary day's guests. ", kind.Factor) + "Day " + calendar.DayOfSeason(b.Day) + "; " + (left > 0 ? Kit.Count(left, "day") + " to go after it" : "the last one") + ". The lifts close for the summer on " + calendar.ClosingOf(b.Season).ToString("MMMM d", System.Globalization.CultureInfo.InvariantCulture) + ".";
        }

        string OpenTitle() => _ui.Business.Preparing && !WindWords.WaitsForMorning(_ui) ? _ui.Business.CanOpenSeason ? "Open for Season" : "Wait a day" : WindWords.WaitsForMorning(_ui) ? "On to the morning" : WindWords.Shut(_ui) != null ? "Stay closed today" : "Open the resort";

        string OpenTip()
        {
            if (OpenBlocker(_ui) != null) return "";
            string shut = WindWords.Shut(_ui);
            var business = _ui.Business;
            if (business.Preparing && !business.CanOpenSeason)
            {
                string missing = "";
                if (!business.IsNight) foreach (var check in business.OpeningChecks()) if (check.Missing != null) missing += check.Missing + ".\n";
                return missing + (SnowWords.GunsAreOff(_ui.Operations) ? "The snow guns are off; the Snow panel turns them on.\n" : "") + WaitCosts();
            }

            if (business.Preparing) return "From today on guests come, and every day costs what an open one does: " + Funds.Format(business.QuietDayDollars(false)) + " even with every trail closed. Trails that are only just covered may close again soon.";
            if (WindWords.WaitsForMorning(_ui)) return "No trail is open now. " + (SnowWords.GunsAreOff(_ui.Operations) ? "The snow guns are off: turn them on in the Snow panel, or see in the morning whether snow has fallen." : "Let the snow guns work through the night, then see whether one can open.");
            if (shut != null) return Words.Sentence(shut) + ": no guests, no tickets and no lifts today. Buildings, lifts and trails still need their upkeep, and the bank its interest. Click to go on to the next day.";
            var f = _ui.Business.Forecast();
            var prices = _ui.Business.Prices;
            var day = _ui.Traffic.Day;
            string text = "The lifts run from " + day.TimeOfDay(0.0) + " to " + day.TimeOfDay(day.CloseSeconds) + ". Day ticket " + Funds.Format(prices.TicketDollars) + ". Prices stay as they are until evening.";
            long food = _ui.Buildings.FoodDollars;
            if (food > 0) text += "\nThe kitchens buy their food for the day at once: " + Funds.Format(food) + ".";
            if (f.PricedOut >= 1.0) text += "\n" + Kit.Count((long)Math.Round(f.PricedOut), "guest stays", "guests stay") + " away because of the prices.";
            if (f.PutOff >= 1.0) text += "\n" + Kit.Count((long)Math.Round(f.PutOff), "guest stays", "guests stay") + " away because of the reputation.";
            if (f.ByWeather <= -1.0) text += "\n" + Kit.Count((long)Math.Round(-f.ByWeather), "guest stays", "guests stay") + " away because of the weather.";
            return text;
        }

        /// <summary>"A day of getting ready costs $345; making snow comes on top."</summary>
        string WaitCosts() => (_ui.Business.Preparing ? "A day of getting ready costs " : "Nobody comes, and a closed day costs ") + Funds.Format(_ui.Business.QuietDayDollars(_ui.Business.Preparing)) + "; making snow comes on top.";

        /// <summary>The sun on its way over the skiing day.</summary>
        sealed class DayTrack : VisualElement
        {
            float _share = -1f, _last = 1f;

            public DayTrack()
            {
                pickingMode = PickingMode.Ignore;
                style.height = 22f;
                generateVisualContent += Draw;
            }

            /// <param name="last">The share of the day after which the last chair is called.</param>
            public void Set(double share, double last)
            {
                _last = Mathf.Clamp01((float)last);
                float s = Mathf.Clamp01((float)share);
                if (Mathf.Abs(s - _share) < 0.001f) return;
                _share = s;
                MarkDirtyRepaint();
            }

            void Draw(MeshGenerationContext c)
            {
                float w = layout.width, h = layout.height;
                if (w < 40f) return;
                var p = c.painter2D;
                var bar = new Rect(11f, h * 0.5f - 4f, w - 22f, 8f);
                Paint.Fill(p, new Rect(0f, bar.y, w, bar.height), 4f, Palette.NightWell);
                float x = bar.x + bar.width * Mathf.Max(0f, _share);
                Paint.Fill(p, new Rect(bar.x + bar.width * _last, bar.y, bar.width * (1f - _last) + 11f, bar.height), 4f, new Color(1f, 0.72f, 0.28f, 0.45f));
                p.fillGradient = FillGradient.MakeLinearGradient(Palette.Hex(0x6FC3FF), Palette.Hex(0xFFB648), new Vector2(0f, 0f), new Vector2(w, 0f));
                Paint.Round(p, new Rect(0f, bar.y, Mathf.Max(8f, x), bar.height), 4f);
                p.Fill();
                for (int hour = 1; hour < 7; hour++)
                {
                    float tick = bar.x + bar.width * hour / 7f;
                    Paint.Disc(p, new Vector2(tick, h * 0.5f), 1.6f, new Color(1f, 1f, 1f, 0.45f));
                }

                var sun = new Vector2(x, h * 0.5f);
                Paint.Disc(p, sun, 13f, new Color(1f, 0.76f, 0.24f, 0.3f));
                Paint.Disc(p, sun, 9f, Palette.Hex(0xFFC23C));
                Paint.Disc(p, sun, 5.5f, Palette.Hex(0xFFE69A));
            }
        }
    }
}
