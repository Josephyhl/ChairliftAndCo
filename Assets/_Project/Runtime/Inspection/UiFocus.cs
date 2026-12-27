namespace ChairliftCo.Runtime.Inspection
{
    /// <summary>
    /// Whether the player is typing into a text field (Step 3.9: naming trails). While true, keyboard
    /// shortcuts — tool keys, camera keys — are ignored so typed letters only go to the field.
    /// </summary>
    public static class UiFocus
    {
        public static bool IsTyping { get; set; }
    }
}
