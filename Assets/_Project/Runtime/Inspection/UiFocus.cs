using System;
using UnityEngine;

namespace ChairliftCo.Runtime.Inspection
{
    /// <summary>
    /// What the interface holds of the player's input: whether they are typing into a text field (Step 3.9: naming trails), when
    /// tool and camera keys are ignored so typed letters only go to the field, and which parts of the screen it covers (D96).
    /// </summary>
    public static class UiFocus
    {
        static bool _typing;

        /// <summary>Keys mean nothing to the tools and the camera: letters are typed, or a question waits for its answer.</summary>
        public static bool IsTyping
        {
            get => _typing || IsAsking;
            set => _typing = value;
        }

        /// <summary>A question is on the screen that has to be answered before anything else.</summary>
        public static bool IsAsking { get; set; }

        /// <summary>Asks the interface on screen whether a position (pixels, origin bottom left) is on it; null without one.</summary>
        public static Func<Vector2, bool> Covers { get; set; }

        public static bool IsOver(Vector2 screenPosition) => Covers != null && Covers(screenPosition);
    }
}
