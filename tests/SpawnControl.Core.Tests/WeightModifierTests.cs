namespace SpawnControl.Core.Tests
{
    public class WeightModifierTests
    {
        [Theory]
        [InlineData("=0", 40, 0)]
        [InlineData("=25", 40, 25)]
        [InlineData("+30", 10, 40)]
        [InlineData("+0", 10, 10)]
        [InlineData("x0.5", 10, 5)]
        [InlineData("x1.5", 3, 5)] // 4.5 rounds away from zero
        [InlineData("x1.5", 5, 8)] // 7.5
        [InlineData("x0.1", 4, 0)] // 0.4
        [InlineData("x2", 0, 0)]
        [InlineData("x0", 50, 0)]
        [InlineData("x.5", 10, 5)]
        [InlineData("+100000", 100000, 100000)] // clamped
        [InlineData("x100000", 100000, 100000)] // clamped
        public void Applies_to_a_weight(string text, int weight, int expected)
        {
            Assert.Equal(expected, WeightModifier.Parse(text)!.Value.Apply(weight));
        }

        [Theory]
        [InlineData(null)]
        [InlineData("")]
        [InlineData("=")]
        [InlineData("5")]
        [InlineData("-5")]
        [InlineData("*2")]
        [InlineData("X2")]
        [InlineData("= 5")]
        [InlineData("=-5")]
        [InlineData("+-5")]
        [InlineData("=1.5")] // set and add take whole numbers
        [InlineData("+1.5")]
        [InlineData("x1,5")]
        [InlineData("x1e2")]
        [InlineData("x1.5.2")]
        [InlineData("=100001")]
        [InlineData("x100000.5")]
        public void Rejects_anything_else(string? text)
        {
            Assert.Null(WeightModifier.Parse(text));
        }

        [Theory]
        [InlineData("=5")]
        [InlineData("+30")]
        [InlineData("x1.5")]
        public void Round_trips_to_text(string text)
        {
            Assert.Equal(text, WeightModifier.Parse(text)!.Value.ToString());
        }
    }
}
