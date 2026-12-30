using ChairliftCo.Runtime.Audio;
using UnityEngine;
using UnityEngine.UIElements;

namespace ChairliftCo.Runtime.Interface
{
    /// <summary>Short messages at the top of the screen that go away by themselves: what was just built, sold or refused.</summary>
    public sealed class Toasts : VisualElement
    {
        const int Most = 3;

        public Toasts() => this.Class("toasts").pickingMode = PickingMode.Ignore;

        public void Say(string text, ToastKind kind)
        {
            if (string.IsNullOrWhiteSpace(text)) return;
            var tone = kind == ToastKind.Good ? Palette.Green : kind == ToastKind.Bad ? Palette.Red : Palette.Blue;
            string icon = kind == ToastKind.Good ? "check" : kind == ToastKind.Bad ? "warning" : "info";
            foreach (var child in Children())
                if (child.userData as string == text)
                    return;
            this.Sound(kind == ToastKind.Good ? Cue.Good : kind == ToastKind.Bad ? Cue.Bad : Cue.Info);
            var plate = new Plate(PlateLook.Night, 18f, false, text.Length).Class("toast pop");
            plate.pickingMode = PickingMode.Ignore;
            plate.userData = text;
            plate.With(new Badge(icon, tone, 34f, 17f), Kit.Text(text, "night wrap toast__text"));
            Insert(0, plate);
            while (childCount > Most) RemoveAt(childCount - 1);
            plate.schedule.Execute(() => plate.AddToClassList("pop--in"));
            plate.schedule.Execute(() => plate.RemoveFromClassList("pop--in")).StartingIn(3600);
            plate.schedule.Execute(plate.RemoveFromHierarchy).StartingIn(3900);
        }
    }
}
