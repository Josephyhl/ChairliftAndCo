using ChairliftCo.Core.Buildings;
using ChairliftCo.Core.Guests;
using ChairliftCo.Core.Lifts;
using ChairliftCo.Core.Trails;
using UnityEngine;
using UnityEngine.UIElements;

namespace ChairliftCo.Runtime.Interface
{
    /// <summary>The tag beside the pointer that says what it is on, before a click opens the card about it.</summary>
    public sealed class HoverTag : VisualElement
    {
        readonly UiContext _ui;
        readonly Icon _icon;
        readonly DifficultyMark _mark;
        readonly MoodFace _face;
        readonly Label _name, _text;

        public HoverTag(UiContext ui)
        {
            _ui = ui;
            pickingMode = PickingMode.Ignore;
            this.Class("cursor");
            var plate = new Plate(PlateLook.Night, 12f, false, 6).Class("row hover__plate");
            plate.pickingMode = PickingMode.Ignore;
            _icon = new Icon("info", 28f);
            _mark = new DifficultyMark(28f);
            _face = new MoodFace(30f);
            _name = Kit.Text("", "night hover__name");
            _text = Kit.Text("", "night-soft hover__text");
            Add(plate.With(_icon, _mark, _face, Kit.Column(_name, _text).Margin(left: 10f)));
            this.Show(false);
        }

        public void Show(object what, Vector2 screen)
        {
            if (what == null || parent == null)
            {
                this.Show(false);
                return;
            }

            _icon.Show(what is BuiltLift || what is FacilitySite);
            _mark.Show(what is BuiltTrail);
            _face.Show(what is Guest);
            switch (what)
            {
                case Guest guest:
                    _face.Set(guest.Satisfaction.Score / 100.0);
                    Say(_ui.NameOf(guest), Words.Sentence(_ui.Traffic.Whereabouts(guest).now));
                    break;
                case BuiltLift lift:
                    _icon.Show("lift").Tint(Palette.Hex(0xFFC04A));
                    Say(lift.Name + " · " + lift.Preset.Name, lift.Operation.State == LiftState.WindHold ? "On wind hold" : lift.Operation.State != LiftState.Open ? "Not running"
                        : _ui.Planning || lift.Operation.Queue.Count == 0 ? "No line" : Kit.Number(lift.Operation.Queue.Count) + " in line, about " + Kit.Span(ResortWatch.WaitOf(lift)));
                    break;
                case BuiltTrail trail:
                    _mark.Set(trail.Difficulty.Level);
                    Say(trail.Name, DifficultyMark.NameOf(trail.Difficulty.Level) + " · " + Kit.Meters(trail.Profile.SurfaceLengthMeters));
                    break;
                case FacilitySite site:
                    _icon.Show(FacilityBuildPanel.IconOf(site.Kind)).Tint(Palette.Hex(0xFF9580));
                    Say(site.Name, Busy(site));
                    break;
            }

            this.Show(true);
            CursorTag.Follow(this, _ui, screen);
        }

        void Say(string name, string text)
        {
            _name.text = name;
            _text.text = text;
        }

        string Busy(FacilitySite site)
        {
            var tool = _ui.Buildings;
            if (!site.IsOpen) return "Closed today";
            var lot = tool.Parking.Of(site.Id);
            if (lot != null) return Kit.Number(lot.Used) + " of " + Kit.Number(lot.Spaces) + " spaces taken";
            var desk = tool.Rentals.Of(site.Id);
            var food = tool.Restaurants.Of(site.Id);
            var point = tool.TicketWindows.PointOf(site.Id);
            int waiting = (point?.Queue.Waiting ?? 0) + (desk?.Queue.Waiting ?? 0) + (food?.Waiting ?? 0);
            return waiting > 0 ? Kit.Number(waiting) + " in line" : food != null ? Kit.Number(food.Room.InUse) + " of " + Kit.Number(food.Seats) + " seats taken" : "No line";
        }
    }
}
