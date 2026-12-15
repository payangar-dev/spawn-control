using System;

namespace SpawnControl.Core
{
    /// <summary>Content keys (DawnLib namespaced keys such as "lethal_company:flowerman") as the config uses them.</summary>
    public static class ContentKeys
    {
        /// <summary>DawnLib lowercases its keys; the config matches them regardless of case.</summary>
        public static readonly StringComparer Comparer = StringComparer.OrdinalIgnoreCase;

        /// <summary>The "any moon" key of an enemy's per-moon weights.</summary>
        public const string AnyMoon = "*";

        public const char ComboSeparator = '|';

        /// <summary>DawnLib's key of clear weather (WeatherKeys.None), which no WeatherEffect stands for.</summary>
        public const string ClearWeather = "lethal_company:none";

        /// <summary>Key of a two-part combo entry: "moon|interior" or "moon|weather".</summary>
        public static string Combo(string moon, string context) => moon + ComboSeparator + context;

        /// <summary>Key of a three-part combo entry: "moon|interior|weather".</summary>
        public static string Combo(string moon, string interior, string weather) => Combo(Combo(moon, interior), weather);
    }
}
