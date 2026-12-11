namespace SpawnControl.Core
{
    /// <summary>
    /// Maps the clock the HUD shows to the game's day time, from values read at runtime so that mods
    /// changing the length or number of hours are followed.
    /// </summary>
    /// <remarks>
    /// Vanilla v81 (Assembly-CSharp): TimeOfDay.MoveTimeOfDay sets normalizedTimeOfDay = currentDayTime / totalTime,
    /// and HUDManager.SetClock(normalizedTimeOfDay, numberOfHours) shows the minute
    /// (int)(timeNormalized * (60f * numberOfHours)) + 360, i.e. the day starts at 06:00 and each of the
    /// numberOfHours clock hours lasts totalTime / numberOfHours day time units (lengthOfHours, since
    /// TimeOfDay.Start sets totalTime = lengthOfHours * numberOfHours). The HUD shows "12:00 AM" for every
    /// minute from 24:00 on; this class keeps counting past it.
    /// </remarks>
    public readonly struct DayClock
    {
        /// <summary>Clock minute of day time 0: the 360 hardcoded in HUDManager.SetClock (06:00).</summary>
        public const int VanillaStartMinute = 360;

        /// <param name="totalTime">TimeOfDay.totalTime: day time units in a full day.</param>
        /// <param name="numberOfHours">TimeOfDay.numberOfHours: clock hours in a full day.</param>
        /// <param name="startMinute">Clock minute at day time 0.</param>
        public DayClock(float totalTime, float numberOfHours, int startMinute = VanillaStartMinute)
        {
            TotalTime = totalTime;
            NumberOfHours = numberOfHours;
            StartMinute = startMinute;
        }

        public float TotalTime { get; }

        public float NumberOfHours { get; }

        public int StartMinute { get; }

        /// <summary>The clock minute the HUD shows at <paramref name="dayTime"/> (TimeOfDay.currentDayTime), not wrapped at midnight.</summary>
        public int ClockMinuteAt(float dayTime) => (int)(dayTime / TotalTime * (60f * NumberOfHours)) + StartMinute;

        /// <summary>The normalized time of day (TimeOfDay.normalizedTimeOfDay) at which the clock reaches <paramref name="time"/>.</summary>
        public float NormalizedTimeAt(ClockTime time) =>
            (TimeWindow.Unwrap(time, StartMinute) - StartMinute) / (60f * NumberOfHours);

        /// <summary>The day time (TimeOfDay.currentDayTime) at which the clock reaches <paramref name="time"/>.</summary>
        public float DayTimeAt(ClockTime time) => NormalizedTimeAt(time) * TotalTime;

        /// <summary>True when an enemy limited to <paramref name="hours"/> may be drawn at <paramref name="dayTime"/>. No window: any time.</summary>
        public bool IsAllowed(TimeWindow? hours, float dayTime) =>
            hours == null || hours.Contains(ClockMinuteAt(dayTime), StartMinute);
    }
}
