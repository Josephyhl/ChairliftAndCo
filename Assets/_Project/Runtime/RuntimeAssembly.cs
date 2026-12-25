namespace ChairliftCo.Runtime
{
    /// <summary>
    /// Marker for the player-side presentation assembly.
    /// May use UnityEngine and Core; must not reference UnityEditor.
    /// </summary>
    public static class RuntimeAssembly
    {
        public const string Name = "ChairliftCo.Runtime";
        public const string CoreName = ChairliftCo.Core.CoreAssembly.Name;
    }
}
