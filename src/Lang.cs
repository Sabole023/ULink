namespace ULink
{
    /// <summary>English by default, Vietnamese when chosen in Settings.</summary>
    static class L
    {
        public static volatile bool Vi;
        public static string T(string en, string vi) { return Vi ? vi : en; }
    }
}
