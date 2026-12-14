using System;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json.Linq;

namespace SpawnControl.Core
{
    /// <summary>
    /// Compact JSON form of a weight evaluated for every interior and weather of a moon, for the discovery file.
    /// </summary>
    public static class WeightGrid
    {
        /// <summary>
        /// A number when the weight never changes, <c>{"by_interior": {...}}</c> or <c>{"by_weather": {...}}</c> when
        /// it depends on one of them only, and otherwise <c>{"by_interior": {interior: number or {"by_weather": {...}}}}</c>.
        /// </summary>
        /// <param name="weights">weights[i, w]: the weight in interiors[i] under weathers[w].</param>
        public static JToken Summarize(IReadOnlyList<string> interiors, IReadOnlyList<string> weathers, int[,] weights)
        {
            if (weights.GetLength(0) != interiors.Count || weights.GetLength(1) != weathers.Count)
            {
                throw new ArgumentException("the grid does not match the interiors and weathers.", nameof(weights));
            }
            if (interiors.Count == 0 || weathers.Count == 0)
            {
                return new JValue(0);
            }
            var rowsConstant = Enumerable.Range(0, interiors.Count).All(i => RowConstant(weights, i));
            var columnsConstant = Enumerable.Range(0, weathers.Count).All(w => ColumnConstant(weights, w));
            if (rowsConstant && columnsConstant)
            {
                return new JValue(weights[0, 0]);
            }
            if (rowsConstant)
            {
                return new JObject(new JProperty("by_interior", Map(interiors, i => new JValue(weights[i, 0]))));
            }
            if (columnsConstant)
            {
                return new JObject(new JProperty("by_weather", Map(weathers, w => new JValue(weights[0, w]))));
            }
            return new JObject(new JProperty("by_interior", Map(interiors, i => RowConstant(weights, i)
                ? (JToken)new JValue(weights[i, 0])
                : new JObject(new JProperty("by_weather", Map(weathers, w => new JValue(weights[i, w])))))));
        }

        private static JObject Map(IReadOnlyList<string> keys, Func<int, JToken> value)
        {
            var obj = new JObject();
            for (var i = 0; i < keys.Count; i++)
            {
                obj[keys[i]] = value(i);
            }
            return obj;
        }

        private static bool RowConstant(int[,] weights, int i)
        {
            for (var w = 1; w < weights.GetLength(1); w++)
            {
                if (weights[i, w] != weights[i, 0])
                {
                    return false;
                }
            }
            return true;
        }

        private static bool ColumnConstant(int[,] weights, int w)
        {
            for (var i = 1; i < weights.GetLength(0); i++)
            {
                if (weights[i, w] != weights[0, w])
                {
                    return false;
                }
            }
            return true;
        }
    }
}
