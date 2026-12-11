namespace SpawnControl.Core.Tests
{
    public class ClockTests
    {
        private static ClockTime T(string text) => ClockTime.Parse(text)!.Value;

        private static TimeWindow W(string start, string end) => new TimeWindow(T(start), T(end));

        // 18 clock hours (06:00 to 24:00) of 60 day time units: one unit per clock minute.
        private static readonly DayClock Clock = new DayClock(totalTime: 1080f, numberOfHours: 18f);

        [Theory]
        [InlineData("00:00", 0)]
        [InlineData("06:00", 360)]
        [InlineData("18:30", 1110)]
        [InlineData("23:59", 1439)]
        [InlineData("24:00", 1440)]
        public void Parses_clock_times(string text, int minute)
        {
            Assert.Equal(minute, T(text).MinuteOfDay);
            Assert.Equal(text, T(text).ToString());
        }

        [Theory]
        [InlineData(null)]
        [InlineData("")]
        [InlineData("6:00")]
        [InlineData("06:0")]
        [InlineData("06-00")]
        [InlineData("24:01")]
        [InlineData("25:00")]
        [InlineData("12:60")]
        [InlineData("-1:00")]
        [InlineData("1a:00")]
        [InlineData("06:00 ")]
        [InlineData("\u0661\u0662:00")] // Arabic-Indic digits
        public void Rejects_other_clock_texts(string? text)
        {
            Assert.Null(ClockTime.Parse(text));
        }

        [Theory]
        [InlineData(0f, 360)]
        [InlineData(720f, 1080)] // 18:00
        [InlineData(1080f, 1440)] // 24:00
        [InlineData(719.9f, 1079)] // the HUD truncates
        public void Maps_day_time_to_the_displayed_clock(float dayTime, int minute)
        {
            Assert.Equal(minute, Clock.ClockMinuteAt(dayTime));
        }

        [Theory]
        [InlineData("06:00", 0f)]
        [InlineData("18:00", 720f)]
        [InlineData("24:00", 1080f)]
        [InlineData("00:00", 1080f)] // midnight closes the day
        [InlineData("02:00", 1200f)] // after midnight, for mods that run the day past it
        public void Maps_the_clock_to_day_time(string text, float dayTime)
        {
            Assert.Equal(dayTime, Clock.DayTimeAt(T(text)), 3);
            Assert.Equal(dayTime / 1080f, Clock.NormalizedTimeAt(T(text)), 5);
        }

        [Fact]
        public void Follows_mods_that_change_the_length_of_hours()
        {
            // 100 day time units per clock hour.
            var clock = new DayClock(totalTime: 1800f, numberOfHours: 18f);
            Assert.Equal(1200f, clock.DayTimeAt(T("18:00")), 3);
            Assert.Equal(T("18:00").MinuteOfDay, clock.ClockMinuteAt(1200f));
        }

        [Fact]
        public void Follows_mods_that_change_the_number_of_hours()
        {
            // 20 clock hours (06:00 to 02:00) over the same total time.
            var clock = new DayClock(totalTime: 1080f, numberOfHours: 20f);
            Assert.Equal(1080f * 12f / 20f, clock.DayTimeAt(T("18:00")), 3);
            Assert.Equal(26 * 60, clock.ClockMinuteAt(1080f));
        }

        [Fact]
        public void Round_trips_every_quarter_hour()
        {
            for (var minute = 360; minute <= 1440; minute += 15)
            {
                var time = ClockTime.FromMinutes(minute);
                Assert.Equal(minute, Clock.ClockMinuteAt(Clock.DayTimeAt(time)));
            }
        }

        [Theory]
        [InlineData("17:59", false)]
        [InlineData("18:00", true)]
        [InlineData("23:59", true)]
        public void Window_includes_its_start_and_excludes_its_end(string now, bool allowed)
        {
            var window = W("18:00", "24:00");
            Assert.Equal(allowed, Clock.IsAllowed(window, Clock.DayTimeAt(T(now))));
        }

        [Fact]
        public void No_window_allows_any_time()
        {
            Assert.True(Clock.IsAllowed(null, 0f));
            Assert.True(Clock.IsAllowed(null, 1080f));
        }

        [Theory]
        [InlineData("21:59", false)]
        [InlineData("22:00", true)]
        [InlineData("23:30", true)]
        [InlineData("01:00", true)]
        [InlineData("02:00", false)]
        public void Window_across_midnight(string now, bool allowed)
        {
            var clock = new DayClock(totalTime: 1200f, numberOfHours: 20f);
            Assert.Equal(allowed, clock.IsAllowed(W("22:00", "02:00"), clock.DayTimeAt(T(now))));
        }

        [Theory]
        [InlineData("06:00", false)]
        [InlineData("17:00", false)]
        [InlineData("18:00", true)]
        [InlineData("23:00", true)]
        public void Window_ending_at_the_start_of_day_runs_to_the_end_of_day(string now, bool allowed)
        {
            Assert.Equal(allowed, Clock.IsAllowed(W("18:00", "06:00"), Clock.DayTimeAt(T(now))));
        }

        [Theory]
        [InlineData("06:00", true)]
        [InlineData("07:59", true)]
        [InlineData("08:00", false)]
        [InlineData("23:00", false)]
        public void Window_starting_before_the_start_of_day(string now, bool allowed)
        {
            // 04:00 to 08:00: the part before 06:00 belongs to the next night.
            Assert.Equal(allowed, Clock.IsAllowed(W("04:00", "08:00"), Clock.DayTimeAt(T(now))));
        }

        [Theory]
        [InlineData("06:00", true)]
        [InlineData("09:59", true)]
        [InlineData("10:00", false)]
        [InlineData("17:59", false)]
        [InlineData("18:00", true)]
        public void Window_ending_before_its_start_wraps_round_the_clock(string now, bool allowed)
        {
            Assert.Equal(allowed, Clock.IsAllowed(W("18:00", "10:00"), Clock.DayTimeAt(T(now))));
        }

        [Theory]
        [InlineData("09:00", true)]
        [InlineData("12:00", false)]
        public void Day_only_window(string now, bool allowed)
        {
            Assert.Equal(allowed, Clock.IsAllowed(W("06:00", "12:00"), Clock.DayTimeAt(T(now))));
        }

        [Fact]
        public void Empty_window_allows_nothing()
        {
            Assert.False(W("00:00", "24:00").Contains(720, DayClock.VanillaStartMinute));
        }
    }
}
