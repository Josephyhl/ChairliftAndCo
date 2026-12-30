using System;
using ChairliftCo.Runtime.Inspection;
using UnityEngine;
using UnityEngine.UIElements;

namespace ChairliftCo.Runtime.Interface
{
    /// <summary>Keeps keys for the text field while the player types into it (<see cref="UiFocus"/>).</summary>
    public static class Typing
    {
        /// <summary>The frames in which the key that ended the letters may still arrive.</summary>
        const int Echo = 2;

        /// <summary>The last frame in which the field that is typed into saw letters in hand.</summary>
        static int s_inHand = int.MinValue / 2;

        /// <summary>The letters that the computer's input method has in hand, to make Chinese signs of (D128); a test has its own.</summary>
        public static Func<string> Letters { get; set; } = OfTheComputer;

        /// <summary>
        /// Signs are just being put together: Enter, Esc and the arrows are for the input method then and mean nothing here, and neither does the
        /// key that ended it.
        /// </summary>
        public static bool Composes
        {
            get
            {
                int since = Time.frameCount - s_inHand;
                return since >= 0 && since <= Echo;
            }
        }

        /// <summary>Where the text field itself reads them.</summary>
        public static string OfTheComputer() => UnityEngine.Input.compositionString;

        /// <summary>Watches a field; Enter and Esc end the typing.</summary>
        public static TextField Watch(TextField field, Action done = null, Action given = null)
        {
            string shown = "";
            var choices = Vector2.zero;
            var look = field.schedule.Execute(() =>
            {
                string letters = Letters() ?? "";
                if (letters.Length > 0) s_inHand = Time.frameCount;
                else choices = Below(field); // it stays where the letters begin
                if (letters != shown)
                {
                    shown = letters;
                    Look(field);
                }

                UnityEngine.Input.compositionCursorPos = choices;
            }).Every(0);
            look.Pause();
            field.RegisterCallback<FocusInEvent>(e =>
            {
                UiFocus.IsTyping = true;
                shown = "";
                look.Resume();
            });
            field.RegisterCallback<FocusOutEvent>(e =>
            {
                UiFocus.IsTyping = false;
                look.Pause();
            });
            field.RegisterCallback<DetachFromPanelEvent>(e => UiFocus.IsTyping = false);
            field.RegisterValueChangedCallback(e => UiFonts.Learn(field, e.newValue));
            field.RegisterCallback<KeyDownEvent>(e =>
            {
                if (e.keyCode != KeyCode.Return && e.keyCode != KeyCode.KeypadEnter && e.keyCode != KeyCode.Escape) return;
                e.StopPropagation(); // the field itself would end the typing as well
                if (Composes) return;
                bool take = e.keyCode != KeyCode.Escape;
                // The key itself must not reach the tools in this frame.
                field.schedule.Execute(() =>
                {
                    field.Blur();
                    if (take) done?.Invoke();
                    else given?.Invoke();
                }).StartingIn(30);
            }, TrickleDown.TrickleDown);
            return field;
        }

        /// <summary>
        /// Where the input method shows the signs to choose from: right below the letters. Unity would ask for a place in the units of the panel
        /// instead of pixels, and on a Mac it counts from the lower edge.
        /// </summary>
        static Vector2 Below(TextField field)
        {
            var text = field.Q(TextField.textInputUssName)?.Q<TextElement>();
            if (text?.panel == null) return Vector2.zero;
            var at = text.LocalToWorld(new Vector2(field.textSelection.cursorPosition.x, text.layout.height)) * (Screen.width / field.panel.visualTree.worldBound.width);
            bool fromBelow = Application.platform == RuntimePlatform.OSXPlayer || Application.platform == RuntimePlatform.OSXEditor;
            return fromBelow ? new Vector2(at.x, Screen.height - at.y) : at;
        }

        /// <summary>The field looks at the letters in hand only when a key comes: here is one that types nothing.</summary>
        static void Look(TextField field)
        {
            using var key = KeyDownEvent.GetPooled('\0', KeyCode.None, EventModifiers.None);
            field.SendEvent(key);
        }
    }
}
