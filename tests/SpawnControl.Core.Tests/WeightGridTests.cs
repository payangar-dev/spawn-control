using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace SpawnControl.Core.Tests
{
    public class WeightGridTests
    {
        private static readonly string[] Interiors = { "i:a", "i:b" };
        private static readonly string[] Weathers = { "w:none", "w:rain" };

        private static string Summarize(int[,] weights) =>
            WeightGrid.Summarize(Interiors, Weathers, weights).ToString(Formatting.None);

        [Fact]
        public void Constant_weight_is_a_number()
        {
            Assert.Equal("5", Summarize(new[,] { { 5, 5 }, { 5, 5 } }));
        }

        [Fact]
        public void Weight_by_interior_only()
        {
            Assert.Equal("""{"by_interior":{"i:a":5,"i:b":0}}""", Summarize(new[,] { { 5, 5 }, { 0, 0 } }));
        }

        [Fact]
        public void Weight_by_weather_only()
        {
            Assert.Equal("""{"by_weather":{"w:none":1,"w:rain":9}}""", Summarize(new[,] { { 1, 9 }, { 1, 9 } }));
        }

        [Fact]
        public void Weight_by_both_keeps_constant_rows_short()
        {
            Assert.Equal("""{"by_interior":{"i:a":{"by_weather":{"w:none":1,"w:rain":9}},"i:b":4}}""",
                Summarize(new[,] { { 1, 9 }, { 4, 4 } }));
        }

        [Fact]
        public void Single_row_depends_on_weather_only()
        {
            var token = WeightGrid.Summarize(new[] { "*" }, Weathers, new[,] { { 2, 3 } });
            Assert.Equal("""{"by_weather":{"w:none":2,"w:rain":3}}""", token.ToString(Formatting.None));
        }

        [Fact]
        public void Mismatched_grid_is_rejected()
        {
            Assert.Throws<System.ArgumentException>(() => WeightGrid.Summarize(Interiors, Weathers, new int[1, 2]));
        }

        [Fact]
        public void Empty_grid_is_zero()
        {
            Assert.Equal(JTokenType.Integer, WeightGrid.Summarize(new string[0], Weathers, new int[0, 2]).Type);
        }
    }
}
