namespace ChairliftCo.Core.Saves
{
    /// <summary>
    /// Versions of what is in a save (M12.2). New fields and fields that are gone need no new version: they are told apart by their names, and a new one
    /// starts with its default. A new version is for a change of meaning; <c>Upgrade</c> then takes an older state there step by step. The file it came
    /// from is never touched.
    /// </summary>
    public static partial class SaveSchema
    {
        public const int Current = 1;
    }
}
