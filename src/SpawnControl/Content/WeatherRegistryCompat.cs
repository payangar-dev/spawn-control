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
