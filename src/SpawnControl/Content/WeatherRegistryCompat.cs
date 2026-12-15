using System;
using System.Linq;
using Newtonsoft.Json.Linq;
using WeatherRegistry;

namespace SpawnControl.Content
{
    /// <summary>The class that talks to WeatherRegistry, a dependency of the mod.</summary>
    internal static class WeatherRegistryCompat
    {
        public static bool IsReady() => WeatherManager.IsSetupFinished;

        /// <summary>
        /// Calls <paramref name="listener"/> on every machine each time WeatherRegistry has rebuilt every moon's weather list
        /// (StartupManager.Init, its Terminal.Start postfix), right before it draws the weathers or applies the host's.
        /// </summary>
        public static void OnSetupFinished(Action listener) => EventManager.SetupFinished.AddListener(() => listener());

        /// <summary>
        /// The variables WeatherRegistry gives a weather it injects into a moon's list (StartupManager.AddWeatherToLevels):
        /// its effect's defaults, 0 for a vanilla weather.
        /// </summary>
        public static (int variable1, int variable2) DefaultVariables(int type) =>
            WeatherManager.WeathersDictionary.TryGetValue((LevelWeatherType)type, out var weather) && weather?.Effect != null
                ? (weather.Effect.DefaultVariable1, weather.Effect.DefaultVariable2)
                : (0, 0);

        /// <summary>Whether WeatherRegistry registered the weather of this effect name, as DawnLib checks it (WeatherRegistryCompat.TryGetWeatherFromWeatherRegistry).</summary>
        public static bool IsRegistered(string effectName) =>
            WeatherManager.RegisteredWeathers.Any(w => w?.Effect != null && w.Effect.VanillaWeatherEffect != null && w.Effect.VanillaWeatherEffect.name == effectName);

        /// <summary>WeatherRegistry's weathers, keyed by their name, with the DawnLib key the config uses for them.</summary>
        public static JObject Describe()
        {
            var result = new JObject();
            foreach (var weather in WeatherManager.Weathers)
            {
                // Through TimeOfDay.effects, as at landing: the effect WeatherRegistry keeps for a vanilla weather is
                // not the one DawnLib registered (its key came out null for every vanilla weather).
                var key = ContentIndex.WeatherKey(weather.VanillaWeatherType);
                result[weather.Name] = new JObject
                {
                    ["key"] = key,
                    ["weather_type"] = (int)weather.VanillaWeatherType,
                    ["origin"] = weather.Type.ToString(),
                };
            }
            return result;
        }
    }
}
