using ChairliftCo.Runtime.Inspection;
using UnityEngine;
using UnityEngine.UIElements;

namespace ChairliftCo.Runtime.Interface
{
    /// <summary>Keeps keys for the text field while the player types into it (<see cref="UiFocus"/>).</summary>
    public static class Typing
    {
        /// <summary>Watches a field; Enter and Esc end the typing.</summary>
        public static TextField Watch(TextField field, System.Action done = null, System.Action given = null)
        {
            field.RegisterCallback<FocusInEvent>(e => UiFocus.IsTyping = true);
            field.RegisterCallback<FocusOutEvent>(e => UiFocus.IsTyping = false);
            field.RegisterCallback<DetachFromPanelEvent>(e => UiFocus.IsTyping = false);
            field.RegisterCallback<KeyDownEvent>(e =>
            {
                if (e.keyCode != KeyCode.Return && e.keyCode != KeyCode.KeypadEnter && e.keyCode != KeyCode.Escape) return;
                bool take = e.keyCode != KeyCode.Escape;
                // The key itself must not reach the tools in this frame.
                field.schedule.Execute(() =>
                {
                    field.Blur();
                    if (take) done?.Invoke();
                    else given?.Invoke();
                }).StartingIn(30);
                e.StopPropagation();
            }, TrickleDown.TrickleDown);
            return field;
        }
    }
}
