using System;
using UnityEngine;

namespace ChairliftCo.Runtime.Interface
{
    /// <summary>Leaving the game. A player closes; the editor, where that does nothing, listens to stop playing instead.</summary>
    public static class GameExit
    {
        public static event Action Asked;

        public static void Quit()
        {
            Asked?.Invoke();
            Application.Quit();
        }
    }
}
