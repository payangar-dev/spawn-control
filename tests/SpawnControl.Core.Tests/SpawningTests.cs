namespace SpawnControl.Core.Tests
{
    public class SpawningTests
    {
        [Fact]
        public void Wave_counter_without_limits_never_fills()
        {
            var counter = new WaveCounter(null);
            for (var i = 0; i < 50; i++)
            {
                counter.Record();
            }
            Assert.False(counter.IsFull);
            Assert.Equal(3, counter.MinimumDraws(3));
        }

        [Fact]
        public void Wave_counter_fills_at_max_and_resets_each_wave()
        {
            var counter = new WaveCounter(new PerWave(1, 2));
            Assert.False(counter.IsFull);
            counter.Record();
            Assert.False(counter.IsFull);
            counter.Record();
            Assert.True(counter.IsFull);
            Assert.Equal(2, counter.Count);
            counter.Reset();
            Assert.False(counter.IsFull);
            Assert.Equal(0, counter.Count);
        }

        [Fact]
        public void Max_zero_blocks_the_whole_wave()
        {
            Assert.True(new WaveCounter(new PerWave(0, 0)).IsFull);
        }

        [Theory]
        [InlineData(0, 2, 2)]
        [InlineData(3, 2, 3)] // eclipse, apparatus or end of quota minimum kept when larger
        [InlineData(2, 2, 2)]
        public void Minimum_draws_keep_the_larger_of_game_and_config(int gameMinimum, int configMinimum, int expected)
        {
            Assert.Equal(expected, new WaveCounter(new PerWave(configMinimum, 5)).MinimumDraws(gameMinimum));
        }

        [Fact]
        public void Daily_counter_counts_across_pools_until_reset()
        {
            var counter = new DailySpawnCounter<string>(ContentKeys.Comparer);
            var vanilla = SpawnModes.Find("vanilla")!;
            counter.Record("a:x");
            counter.Record("A:X", 2);
            Assert.Equal(3, counter.Get("a:x"));
            Assert.Equal(0, counter.Get("a:y"));
            Assert.True(counter.HasReachedMax(vanilla, "a:x", 3));
            Assert.False(counter.HasReachedMax(vanilla, "a:x", 4));
            counter.Reset();
            Assert.Equal(0, counter.Get("a:x"));
        }

        [Theory]
        [InlineData(0, 0, true)]
        [InlineData(0, 1, false)]
        [InlineData(1, 1, true)]
        [InlineData(2, 1, true)]
        public void Vanilla_mode_counts_every_spawn_of_the_day(int spawned, int max, bool reached)
        {
            Assert.Equal(reached, new VanillaSpawnMode().HasReachedMax(spawned, max));
        }

        [Fact]
        public void Only_the_vanilla_mode_exists()
        {
            Assert.Equal(new[] { "vanilla" }, SpawnModes.Names);
            Assert.Null(SpawnModes.Find("Vanilla"));
            Assert.Null(SpawnModes.Find("alive"));
        }
    }
}
