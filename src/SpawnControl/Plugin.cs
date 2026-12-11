using System;
using BepInEx;
using HarmonyLib;
using SpawnControl.Content;
using SpawnControl.Core;
using SpawnControl.Network;

namespace SpawnControl
{
    [BepInPlugin(Guid, Name, PluginVersion.Value)]
    [BepInDependency(Dependencies.DawnLib)]
    [BepInDependency(Dependencies.WeatherRegistry, BepInDependency.DependencyFlags.SoftDependency)]
    [BepInDependency(Dependencies.LethalLevelLoader, BepInDependency.DependencyFlags.SoftDependency)]
    [BepInDependency(Dependencies.LobbyCompatibility, BepInDependency.DependencyFlags.SoftDependency)]
    [BepInDependency(Dependencies.StarlancerAIFix, BepInDependency.DependencyFlags.SoftDependency)]
    public class Plugin : BaseUnityPlugin
    {
        public const string Guid = "payangar.spawncontrol";
        public const string Name = "SpawnControl";

        internal static Harmony Harmony { get; } = new Harmony(Guid);

        /// <summary>Full path of the JSON config file.</summary>
        internal static string JsonConfigPath { get; private set; }

        private void Awake()
        {
            // Plugin.Config (BepInEx/config/payangar.spawncontrol.cfg) is the file LethalConfig lists automatically.
            var enabled = Config.Bind("General", "Enabled", true,
                "Apply the JSON config. When false, the mod patches nothing. Takes effect on the next game start.");
            var debugLogging = Config.Bind("General", "DebugLogging", false,
                "Log every spawn and interior decision.");
            var fileName = Config.Bind("General", "ConfigFile", ConfigFileName.Default,
                "Name of the JSON config file, in the BepInEx config folder. Takes effect on the next game start.");

            Log.Init(Logger, debugLogging);

            var path = ConfigFileName.Resolve(Paths.ConfigPath, fileName.Value);
            if (path == null)
            {
                Log.Warning($"ConfigFile \"{fileName.Value}\" is not a plain .json file name, using {ConfigFileName.Default}.");
                path = ConfigFileName.Resolve(Paths.ConfigPath, ConfigFileName.Default)!;
            }
            JsonConfigPath = path;

            if (!enabled.Value)
            {
                Log.Info($"{Name} {PluginVersion.Value} disabled in {Config.ConfigFilePath}: the game is left untouched.");
                return;
            }

            // Read now so that config errors show in the log at startup; read again each time the lever is pulled.
            ConfigStore.Refresh();
            Harmony.PatchAll(typeof(Plugin).Assembly);
            if (Dependencies.IsLoaded(Dependencies.LethalLevelLoader))
            {
                try
                {
                    LethalLevelLoaderCompat.Patch(Harmony);
                }
                catch (Exception e)
                {
                    Log.Error("Patching LethalLevelLoader failed, its interior list is left as it computes it: " + e);
                }
            }
            if (Dependencies.IsLoaded(Dependencies.LobbyCompatibility))
            {
                try
                {
                    LobbyCompatibilityCompat.Register();
                }
                catch (Exception e)
                {
                    Log.Error("Registering with LobbyCompatibility failed, the lobby list will not show a mismatch: " + e);
                }
            }
            Log.Info($"{Name} {PluginVersion.Value} loaded. Config: {JsonConfigPath}. StarlancerAIFix: {(Dependencies.IsLoaded(Dependencies.StarlancerAIFix) ? "present" : "absent")}.");
        }
    }
}
