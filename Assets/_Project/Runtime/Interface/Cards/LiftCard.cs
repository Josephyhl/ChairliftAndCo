using System;
using System.Collections.Generic;
using ChairliftCo.Core.Economy;
using ChairliftCo.Core.Lifts;
using ChairliftCo.Core.Trails;
using UnityEngine;
using UnityEngine.UIElements;

namespace ChairliftCo.Runtime.Interface
{
    /// <summary>One lift: how long the line is, how full it runs, where its guests ski down, what it costs, and its switches.</summary>
    public sealed class LiftCard : InspectorCard
    {
        readonly VisualElement _picture = Kit.Box("side__picture");
        readonly Label _state, _load, _loop, _switchText;
        readonly Plate _pill;
        readonly Fact _line, _wait, _measured, _aboard, _length, _climb, _ride, _cost, _slows, _stops;
        readonly Meter _full = new Meter(14f);
        readonly Switch _open;
        readonly PuffButton _stop, _remove;
        readonly Notes _notes = new Notes();
        BuiltLift _lift;

        public LiftCard(UiContext ui) : base(ui, Palette.Amber)
        {
            _state = Kit.Text("", "night bold");
            _pill = new Plate(PlateLook.Night, 14f).Class("side__state");
            _picture.Add(_pill.With(_state));
            _switchText = Kit.Text("", "bold");
            _open = new Switch(on =>
            {
                Keep(ui, _lift, on);
                Refresh();
            });
            var grid = Kit.Box("facts",
                _line = new Fact("guests", "In line now"), _wait = new Fact("wait", "Wait, estimated"),
                _aboard = new Fact("riders", "On their way up"), _measured = new Fact("clock", "Wait, measured"),
                _length = new Fact("length", "Length"), _climb = new Fact("up", "Climb"),
                _ride = new Fact("speed", "Ride"), _cost = new Fact("money", "Costs a day"),
                _slows = new Fact("wind", "Slows down at"), _stops = new Fact("wind", "Stops at")).Margin(top: 14f);
            _load = Kit.Text("", "bold");
            _loop = Kit.Text("", "wrap");
            Body.With(_picture, SwitchRow(_switchText, _open), _notes, grid,
                Kit.Row(Kit.Text("How full it runs", "soft"), Kit.Spring(), _load).Margin(bottom: 5f), _full,
                Heading("THE WAY DOWN"), _loop);
            ui.Tips.On(_wait, "Estimated wait", "What a guest joining now has to expect: the line ahead by the seats that come.");
            ui.Tips.On(_measured, "Measured wait", "How long those who got on today really stood in line, on average.");
            ui.Tips.On(_slows, "Reduced speed", "From gusts this strong on it runs at " + Kit.Percent(ui.Business.Economy.LiftWind.ReducedSpeed) + " of its speed and carries so many fewer guests.");
            ui.Tips.On(_stops, "Wind hold", "From gusts this strong on nobody gets on. Those on their way up still arrive, and those in line go elsewhere.");
            _stop = Kit.Push(Palette.Amber, "pause", "Emergency stop", Stop, 42f);
            _remove = Kit.Push(Palette.Red, "trash", "Remove", Remove, 42f);
            Footer.With(ui.Tips.On(_stop, "Emergency stop", "Holds the rope where it is, guests and all."), Kit.Spring(), ui.Tips.On(_remove, "Take the lift down", "Nothing is paid back."));
        }

        protected override object Subject => _lift;

        public override bool Take(Selection selection)
        {
            _lift = selection.Lift;
            if (_lift == null) return false;
            Refresh();
            return true;
        }

        /// <summary>Opens or closes a lift; one that is stopped does so when it goes on.</summary>
        public static void Keep(UiContext ui, BuiltLift lift, bool open)
        {
            string said = open ? ui.Lifts.OpenLift(lift.Id) : ui.Lifts.CloseLift(lift.Id);
            ui.Say(lift.Operation.State == LiftState.Stopped ? lift.Name + (open ? " opens" : " closes") + " when it goes on." : Words.Sentence(said) + ".", ToastKind.Info);
        }

        void Say(string message)
        {
            Ui.Say(Words.Sentence(message) + ".", ToastKind.Info);
            Refresh();
        }

        void Stop() => Say(_lift.Operation.State == LiftState.Stopped ? Ui.Lifts.ResumeLift(_lift.Id) : Ui.Lifts.StopLift(_lift.Id));

        void Remove()
        {
            var lift = _lift;
            Ui.Ask(new Question
            {
                Icon = "trash", Title = "Take " + lift.Name + " down?", Yes = "Take it down",
                Text = "It cost " + Funds.Format(lift.Quote.Total) + " and nothing is paid back. The trees along its line do not grow back either.",
                Do = () =>
                {
                    string said = Ui.Lifts.RemoveLift(lift.Id);
                    Ui.Say(Words.Sentence(said) + ".", Ui.Lifts.Lifts.Find(lift.Id) == null ? ToastKind.Good : ToastKind.Bad);
                },
            });
        }

        /// <summary>What a full day costs as the lift is set now: a closed one needs its upkeep, but neither power nor crew.</summary>
        public static double DayCost(UiContext ui, BuiltLift lift) => lift.Quote.DailyUpkeep + (lift.Operation.KeptOpen ? lift.Quote.HourlyRunning * ui.Traffic.Day.CloseSeconds / 3600.0 : 0.0);

        /// <summary>What the wind does to it, now or in the day that is planned (Step 9.8).</summary>
        void Wind(LiftOperation op, bool slow)
        {
            if (op.State == LiftState.WindHold)
                _notes.Say(NoteKind.Warning, "Too much wind: nobody gets on." + (op.RidersAboard > 0 ? " " + Kit.Count(op.RidersAboard, "guest is", "guests are") + " still on the way up." : "") + " It goes on " + Kit.Number(Ui.Business.Economy.LiftWind.RecoveryMinutes) + " minutes after the gusts drop.");
            else if (slow)
                _notes.Say(NoteKind.Warning, "Strong wind: it carries " + Kit.Number(op.RidersPerHourNow) + " guests an hour instead of " + Kit.Number(_lift.Capacity.IdealRidersPerHour) + ".");
            else if (Ui.Planning && op.IsOpen && Ui.Business.SeasonEnded == null && WindWords.Shut(Ui) == null)
            {
                var wind = Ui.Business.WindOn(Ui.Business.Day, _lift);
                if (wind.Worst == LiftWindState.Hold) _notes.Say(NoteKind.Warning, "Wind hold today " + WindWords.Hours(Ui, wind) + ".");
                else if (wind.Worst == LiftWindState.Reduced) _notes.Say(NoteKind.Info, "The wind slows it down today " + WindWords.Hours(Ui, wind) + ".");
            }
        }

        public override void Refresh()
        {
            if (_lift == null) return;
            var op = _lift.Operation;
            Name("lift", Palette.Amber, _lift.Name, _lift.Preset.Name + " · " + Words.Place(_lift.Preset.Role));
            var picture = Ui.Pictures.Of(_lift.Preset);
            if (picture != null && _picture.style.backgroundImage.value.texture != picture) _picture.style.backgroundImage = new StyleBackground(picture);
            _state.text = op.State switch { LiftState.Open => "Open", LiftState.Closing => "Closing", LiftState.Stopped => "Stopped", LiftState.WindHold => "Wind hold", _ => "Closed" };
            bool slow = op.State == LiftState.Open && op.Wind == LiftWindState.Reduced;
            if (slow) _state.text = "Reduced speed";
            _state.style.color = op.State == LiftState.Open && !slow ? Palette.GoodOnNight : op.State == LiftState.Closed ? Palette.NightText : Palette.WarnOnNight;
            bool on = op.KeptOpen;
            _open.Set(on);
            _switchText.text = op.State == LiftState.Closing ? "Closing: the last guests ride up" : op.State == LiftState.Stopped ? on ? "Opens when it goes on" : "Closes when it goes on" : op.State == LiftState.WindHold ? "Open, held by the wind" : on ? "Open to guests" : "Closed to guests";
            bool idle = Ui.Planning;
            _line.Set(Kit.Number(op.Queue.Count));
            double wait = ResortWatch.WaitOf(_lift);
            _wait.Set(idle || op.State != LiftState.Open ? "—" : Kit.Span(wait), wait >= ResortWatch.LongWaitSeconds ? Palette.Bad : wait >= 240.0 ? Palette.Warn : Palette.Ink);
            _measured.Set(op.Queue.TotalBoarded > 0 ? Kit.Span(op.Queue.MeanWaitSeconds) : "—");
            _aboard.Set(Kit.Number(op.RidersAboard));
            var line = _lift.Report.Alignment;
            _length.Set(line.HasValue ? Kit.Meters(line.Value.InclinedMeters) : "—");
            _climb.Set(line.HasValue ? Kit.Meters(line.Value.RiseMeters) : "—");
            _ride.Set(Kit.Span(op.RideSeconds), slow ? Palette.Warn : Palette.Ink);
            var limits = WindWords.LimitsOf(Ui, _lift.Preset);
            _slows.Set(Kit.Number(limits.ReducedKmh) + " km/h", slow ? Palette.Warn : Palette.Ink);
            _stops.Set(Kit.Number(limits.HoldKmh) + " km/h", op.State == LiftState.WindHold ? Palette.Bad : Palette.Ink);
            _cost.Set(Funds.Format((long)Math.Round(DayCost(Ui, _lift))));
            double ideal = slow ? op.RidersPerHourNow : _lift.Capacity.IdealRidersPerHour, window = Math.Max(60.0, Math.Min(1800.0, Ui.Now)), now = op.Boardings.RidersPerHour(op.Seconds, window), share = idle || Ui.Now < 60.0 ? 0.0 : now / ideal;
            _load.text = Kit.Number(idle ? 0.0 : now) + " of " + Kit.Number(ideal) + " an hour";
            _full.Set(share, share > 0.92 ? Palette.Red.Main : share > 0.7 ? Palette.Amber.Main : Palette.Green.Main);
            var loop = LiftLoops.Find(_lift, Ui.Trails.Network, Ui.Traffic.Graph);
            if (loop != null)
            {
                var names = new List<string>();
                foreach (var run in loop.Runs) names.Add(run.Name);
                _loop.text = string.Join(", then ", names) + ": " + Kit.Meters(loop.SkiMeters) + " back to its bottom station.";
            }

            _loop.Show(loop != null);
            _notes.Begin();
            if (loop == null) _notes.Say(NoteKind.Error, "No trail leads from its top back to its bottom. Guests would be stuck, so nobody rides it.");
            Wind(op, slow);
            if (op.State == LiftState.Stopped) _notes.Say(NoteKind.Warning, op.RidersAboard > 0 ? Kit.Count(op.RidersAboard, "guest hangs", "guests hang") + " in the air. Let it go on soon." : "The rope stands still.");
            if (!idle && op.State == LiftState.Open && wait >= ResortWatch.LongWaitSeconds) _notes.Say(NoteKind.Warning, "The line is long. Another lift nearby or a faster kind would shorten it.");
            _notes.End();
            _stop.Say(op.State == LiftState.Stopped ? "Go on" : "Emergency stop");
            _stop.Blocked = op.State == LiftState.Closed ? "It is not running." : null;
            string blocker = op.RemoveBlocker;
            _remove.Blocked = blocker == null ? null : Words.Sentence(blocker) + ".";
        }
    }
}
