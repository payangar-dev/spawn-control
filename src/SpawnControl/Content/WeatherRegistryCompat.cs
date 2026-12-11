using System.Runtime.CompilerServices;
using Newtonsoft.Json.Linq;
using WeatherRegistry;

namespace SpawnControl.Content
{
    /// <summary>
    /// The only class that touches WeatherRegistry types. Call it only after checking that WeatherRegistry is
    /// loaded, so its absence never throws a TypeLoadException.
    /// </summary>
    internal static class WeatherRegistryCompat
    {
        [MethodImpl(MethodImplOptions.NoInlining)]
        public static bool IsReady() => WeatherManager.IsSetupFinished;

        /// <summary>WeatherRegistry's weathers, keyed by their name, with the DawnLib key the config uses for them.</summary>
        [MethodImpl(MethodImplOptions.NoInlining)]
        public static JObject Describe()
        {
            var result = new JObject();
            foreach (var weather in WeatherManager.Weathers)
            {
                var key = weather.VanillaWeatherType == LevelWeatherType.None
                    ? ContentIndex.NoWeather
                    : ContentIndex.WeatherKey(weather.Effect != null ? weather.Effect.VanillaWeatherEffect : null);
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
