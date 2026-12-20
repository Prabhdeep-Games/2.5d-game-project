namespace TheSpaceBetween
{
    /// <summary>Player-facing wording for every <see cref="SwapRejection"/>.</summary>
    public static class SwapRejectionText
    {
        /// <summary>A short sentence a player or a tester can read to understand the rejection.</summary>
        public static string Describe(SwapRejection reason)
        {
            switch (reason)
            {
                case SwapRejection.None:
                    return "Swap succeeded.";
                case SwapRejection.NoTargetInRange:
                    return "Nothing to swap with is within range.";
                case SwapRejection.TargetLocked:
                    return "That object cannot be swapped right now.";
                case SwapRejection.LineOfSightBlocked:
                    // No words: the swap is still refused, with its colour and sound, but nothing is written on screen.
                    return string.Empty;
                case SwapRejection.DestinationBlocked:
                    return "There is not enough room to fit at the new position.";
                default:
                    return reason.ToString();
            }
        }
    }
}
