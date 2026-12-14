namespace SpawnControl.Core
{
    /// <summary>
    /// A clock window [Start, End): Start included, End excluded, running forward round the 24-hour clock.
    /// Times before the clock's start of day (06:00 in vanilla) belong to the night after midnight, so
    /// ["22:00", "02:00"] runs across midnight, ["18:00", "06:00"] runs from 18:00 to the end of the day,
    /// and ["18:00", "10:00"] allows 06:00 to 10:00 as well as 18:00 onward.
    /// </summary>
    public sealed class TimeWindow
    {
        public TimeWindow(ClockTime start, ClockTime end)
        {
            Start = start;
            End = end;
        }

        public ClockTime Start { get; }

        public ClockTime End { get; }

        /// <summary>
        /// True when <paramref name="clockMinute"/> (minutes since the 00:00 that opens the day, so past
        /// 1440 after midnight) falls in the window, for a day whose clock starts at <paramref name="dayStartMinute"/>.
        /// </summary>
        public bool Contains(int clockMinute, int dayStartMinute)
        {
            var start = Unwrap(Start, dayStartMinute);
            var end = Unwrap(End, dayStartMinute);
            if (start == end)
            {
                return false;
            }
            return start < end
                ? clockMinute >= start && clockMinute < end
                : clockMinute >= start || clockMinute < end;
        }

        /// <summary>Minute of <paramref name="time"/> on the day timeline: before the day starts means after midnight.</summary>
        internal static int Unwrap(ClockTime time, int dayStartMinute) =>
            time.MinuteOfDay < dayStartMinute ? time.MinuteOfDay + ClockTime.MinutesPerDay : time.MinuteOfDay;

        public override string ToString() => $"[{Start}, {End})";
    }
}
