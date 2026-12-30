using System;
using System.Collections.Generic;
using ChairliftCo.Core.Economy;
using ChairliftCo.Core.Lifts;
using ChairliftCo.Core.Trails;
using UnityEngine;
using UnityEngine.UIElements;
using static ChairliftCo.Core.Languages.Speech;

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
                _line = new Fact("guests", T("In line now")), _wait = new Fact("wait", T("Wait, estimated")),
                _aboard = new Fact("riders", T("On their way up")), _measured = new Fact("clock", T("Wait, measured")),
                _length = new Fact("length", T("Length")), _climb = new Fact("up", T("Climb")),
                _ride = new Fact("speed", T("Ride")), _cost = new Fact("money", T("Costs a day")),
                _slows = new Fact("wind", T("Slows down at")), _stops = new Fact("wind", T("Stops at"))).Margin(top: 14f);
            _load = Kit.Text("", "bold");
            _loop = Kit.Text("", "wrap");
            Body.With(_picture, SwitchRow(_switchText, _open), _notes, grid,
                Kit.Row(Kit.Text(T("How full it runs"), "soft"), Kit.Spring(), _load).Margin(bottom: 5f), _full,
                Heading(T("THE WAY DOWN")), _loop);
            ui.Tips.On(_wait, T("Estimated wait"), T("What a guest joining now has to expect: the line ahead by the seats that come."));
            ui.Tips.On(_measured, T("Measured wait"), T("How long those who got on today really stood in line, on average."));
            ui.Tips.On(_slows, T("Reduced speed"), T("From gusts this strong on it runs at {0} of its speed and carries so many fewer guests.", Kit.Percent(ui.Business.Economy.LiftWind.ReducedSpeed)));
            ui.Tips.On(_stops, T("Wind hold"), T("From gusts this strong on nobody gets on. Those on their way up still arrive, and those in line go elsewhere."));
            _stop = Kit.Push(Palette.Amber, "pause", T("Emergency stop"), Stop, 42f);
            _remove = Kit.Push(Palette.Red, "trash", T("Remove"), Remove, 42f);
            Footer.With(ui.Tips.On(_stop, T("Emergency stop"), T("Holds the rope where it is, guests and all.")), Kit.Spring(), ui.Tips.On(_remove, T("Take the lift down"), T("Nothing is paid back.")));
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
            ui.Say(lift.Operation.State == LiftState.Stopped ? open ? T("{0} opens when it goes on.", Named(lift.Name)) : T("{0} closes when it goes on.", Named(lift.Name)) : T("{0}.", Words.Sentence(said)), ToastKind.Info);
        }

        void Say(string message)
        {
            Ui.Say(T("{0}.", Words.Sentence(message)), ToastKind.Info);
            Refresh();
        }

        void Stop() => Say(_lift.Operation.State == LiftState.Stopped ? Ui.Lifts.ResumeLift(_lift.Id) : Ui.Lifts.StopLift(_lift.Id));

        void Remove()
        {
            var lift = _lift;
            Ui.Ask(new Question
            {
                Icon = "trash", Title = T("Take {0} down?", Named(lift.Name)), Yes = T("Take it down"),
                Text = T("It cost {0} and nothing is paid back. The trees along its line do not grow back either.", Funds.Format(lift.Quote.Total)),
                Do = () =>
                {
                    string said = Ui.Lifts.RemoveLift(lift.Id);
                    Ui.Say(T("{0}.", Words.Sentence(said)), Ui.Lifts.Lifts.Find(lift.Id) == null ? ToastKind.Good : ToastKind.Bad);
                },
            });
        }

        /// <summary>What a full day costs as the lift is set now: a closed one needs its upkeep, but neither power nor crew.</summary>
        public static double DayCost(UiContext ui, BuiltLift lift) => lift.Quote.DailyUpkeep + (lift.Operation.KeptOpen ? lift.Quote.HourlyRunning * ui.Traffic.Day.CloseSeconds / 3600.0 : 0.0);

        /// <summary>What the wind does to it, now or in the day that is planned (Step 9.8).</summary>
        void Wind(LiftOperation op, bool slow)
        {
            if (op.State == LiftState.WindHold)
                _notes.Say(NoteKind.Warning, Together(T("Too much wind: nobody gets on."),
                    op.RidersAboard == 0 ? null : op.RidersAboard == 1 ? T("{0} guest is still on the way up.", 1) : T("{0} guests are still on the way up.", Kit.Number(op.RidersAboard)),
                    T("It goes on {0} minutes after the gusts drop.", Kit.Number(Ui.Business.Economy.LiftWind.RecoveryMinutes))));
            else if (slow)
                _notes.Say(NoteKind.Warning, T("Strong wind: it carries {0} guests an hour instead of {1}.", Kit.Number(op.RidersPerHourNow), Kit.Number(_lift.Capacity.IdealRidersPerHour)));
            else if (Ui.Planning && op.IsOpen && Ui.Business.SeasonEnded == null && WindWords.Shut(Ui) == null)
            {
                var wind = Ui.Business.WindOn(Ui.Business.Day, _lift);
                if (wind.Worst == LiftWindState.Hold) _notes.Say(NoteKind.Warning, T("Wind hold today {0}.", WindWords.Hours(Ui, wind)));
                else if (wind.Worst == LiftWindState.Reduced) _notes.Say(NoteKind.Info, T("The wind slows it down today {0}.", WindWords.Hours(Ui, wind)));
            }
        }

        public override void Refresh()
        {
            if (_lift == null) return;
            var op = _lift.Operation;
            Name("lift", Palette.Amber, Named(_lift.Name), T(_lift.Preset.Name) + " · " + Words.Place(_lift.Preset.Role));
            var picture = Ui.Pictures.Of(_lift.Preset);
            if (picture != null && _picture.style.backgroundImage.value.texture != picture) _picture.style.backgroundImage = new StyleBackground(picture);
            _state.text = op.State switch { LiftState.Open => T("Open"), LiftState.Closing => T("Closing"), LiftState.Stopped => T("Stopped"), LiftState.WindHold => T("Wind hold"), _ => T("Closed") };
            bool slow = op.State == LiftState.Open && op.Wind == LiftWindState.Reduced;
            if (slow) _state.text = T("Reduced speed");
            _state.style.color = op.State == LiftState.Open && !slow ? Palette.GoodOnNight : op.State == LiftState.Closed ? Palette.NightText : Palette.WarnOnNight;
            bool on = op.KeptOpen;
            _open.Set(on);
            _switchText.text = op.State == LiftState.Closing ? T("Closing: the last guests ride up") : op.State == LiftState.Stopped ? on ? T("Opens when it goes on") : T("Closes when it goes on") : op.State == LiftState.WindHold ? T("Open, held by the wind") : on ? T("Open to guests") : T("Closed to guests");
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
            _slows.Set(T("{0} km/h", Kit.Number(limits.ReducedKmh)), slow ? Palette.Warn : Palette.Ink);
            _stops.Set(T("{0} km/h", Kit.Number(limits.HoldKmh)), op.State == LiftState.WindHold ? Palette.Bad : Palette.Ink);
            _cost.Set(Funds.Format((long)Math.Round(DayCost(Ui, _lift))));
            double ideal = slow ? op.RidersPerHourNow : _lift.Capacity.IdealRidersPerHour, window = Math.Max(60.0, Math.Min(1800.0, Ui.Now)), now = op.Boardings.RidersPerHour(op.Seconds, window), share = idle || Ui.Now < 60.0 ? 0.0 : now / ideal;
            _load.text = T("{0} of {1} an hour", Kit.Number(idle ? 0.0 : now), Kit.Number(ideal));
            _full.Set(share, share > 0.92 ? Palette.Red.Main : share > 0.7 ? Palette.Amber.Main : Palette.Green.Main);
            var loop = LiftLoops.Find(_lift, Ui.Trails.Network, Ui.Traffic.Graph);
            if (loop != null)
            {
                string way = null;
                foreach (var run in loop.Runs) way = way == null ? run.Name : T("{0}, then {1}", way, run.Name);
                _loop.text = T("{0}: {1} back to its bottom station.", way, Kit.Meters(loop.SkiMeters));
            }

            _loop.Show(loop != null);
            _notes.Begin();
            if (loop == null) _notes.Say(NoteKind.Error, T("No trail leads from its top back to its bottom. Guests would be stuck, so nobody rides it."));
            Wind(op, slow);
            if (op.State == LiftState.Stopped) _notes.Say(NoteKind.Warning, op.RidersAboard > 1 ? T("{0} guests hang in the air. Let it go on soon.", Kit.Number(op.RidersAboard))
                : op.RidersAboard > 0 ? T("{0} guest hangs in the air. Let it go on soon.", 1) : T("The rope stands still."));
            if (!idle && op.State == LiftState.Open && wait >= ResortWatch.LongWaitSeconds) _notes.Say(NoteKind.Warning, T("The line is long. Another lift nearby or a faster kind would shorten it."));
            _notes.End();
            _stop.Say(op.State == LiftState.Stopped ? T("Go on") : T("Emergency stop"));
            _stop.Blocked = op.State == LiftState.Closed ? T("It is not running.") : null;
            string blocker = op.RemoveBlocker;
            _remove.Blocked = blocker == null ? null : T("{0}.", Words.Sentence(blocker));
        }
    }
}
