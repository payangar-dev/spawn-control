using BepInEx.Configuration;
using BepInEx.Logging;

namespace SpawnControl
{
    internal static class Log
    {
        private static ManualLogSource source;
        private static ConfigEntry<bool> debugLogging;

        public static void Init(ManualLogSource logSource, ConfigEntry<bool> debugSwitch)
        {
            source = logSource;
            debugLogging = debugSwitch;
        }

        public static void Info(string message) => source.LogInfo(message);
        public static void Warning(string message) => source.LogWarning(message);
        public static void Error(string message) => source.LogError(message);

        /// <summary>
        /// Detailed logs behind the DebugLogging switch. Written at Info level because
        /// BepInEx hides Debug by default, so the switch alone is enough to see them.
        /// </summary>
        public static void Debug(string message)
        {
            if (debugLogging.Value)
            {
                source.LogInfo(message);
            }
        }
    }
}
