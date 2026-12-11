using BepInEx.Bootstrap;

namespace SpawnControl
{
    /// <summary>BepInEx GUIDs of the plugins this mod depends on or detects.</summary>
    internal static class Dependencies
    {
        public const string DawnLib = "com.github.teamxiaolan.dawnlib";
        public const string WeatherRegistry = "mrov.WeatherRegistry";
        public const string LethalLevelLoader = "imabatby.lethallevelloader";
        public const string LobbyCompatibility = "BMX.LobbyCompatibility";
        public const string StarlancerAIFix = "AudioKnight.StarlancerAIFix";
        public const string SpawnCycleFixes = "butterystancakes.lethalcompany.spawncyclefixes";

        /// <summary>True when the plugin is loaded. Reliable from our Awake for the GUIDs we declare as dependencies, since BepInEx loads them first.</summary>
        public static bool IsLoaded(string guid) => Chainloader.PluginInfos.ContainsKey(guid);
    }
}
