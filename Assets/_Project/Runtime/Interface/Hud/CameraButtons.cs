using System;
using UnityEngine.UIElements;
using static ChairliftCo.Core.Languages.Speech;

namespace ChairliftCo.Runtime.Interface
{
    /// <summary>Turning, zooming and coming home with the mouse alone, above the status panel.</summary>
    public sealed class CameraButtons : VisualElement
    {
        readonly UiContext _ui;
        float _turn, _zoom;

        public CameraButtons(UiContext ui)
        {
            _ui = ui;
            this.Class("camera-place row");
            this.With(
                Held("turn-left", T("Turn left"), "Q", -1f, 0f), Kit.Gap(6f),
                Held("turn-right", T("Turn right"), "E", 1f, 0f), Kit.Gap(14f),
                Held("minus", T("Farther away"), "X", 0f, 1f), Kit.Gap(6f),
                Held("plus", T("Closer"), "Z", 0f, -1f), Kit.Gap(14f),
                ui.Tips.On(Round("home", () => _ui.Moves.Home()), T("Back to the whole mountain"), T("Drag to move, right-drag to turn, scroll to zoom."), "H"));
        }

        static PuffButton Round(string icon, Action click) => new PuffButton(Palette.Night, click, 22f, 4f).Size(44f, 46f).Holding(new Icon(icon, 24f));

        PuffButton Held(string icon, string name, string key, float turn, float zoom)
        {
            var button = Round(icon, null);
            void Set(bool on)
            {
                if (turn != 0f) _turn = on ? turn : 0f;
                if (zoom != 0f) _zoom = on ? zoom : 0f;
                _ui.Moves.Hold(_turn, _zoom);
            }

            button.RegisterCallback<PointerDownEvent>(e => Set(true), TrickleDown.TrickleDown);
            button.RegisterCallback<PointerUpEvent>(e => Set(false), TrickleDown.TrickleDown);
            button.RegisterCallback<PointerLeaveEvent>(e => Set(false));
            button.RegisterCallback<PointerCaptureOutEvent>(e => Set(false));
            return _ui.Tips.On(button, name, null, key);
        }
    }
}
