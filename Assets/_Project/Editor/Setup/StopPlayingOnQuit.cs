using ChairliftCo.Runtime.Interface;
using UnityEditor;

namespace ChairliftCo.Editor.Setup
{
    /// <summary>"Quit" in the game's menu ends play mode, as it would close the built game.</summary>
    [InitializeOnLoad]
    static class StopPlayingOnQuit
    {
        static StopPlayingOnQuit() => GameExit.Asked += () => EditorApplication.isPlaying = false;
    }
}
