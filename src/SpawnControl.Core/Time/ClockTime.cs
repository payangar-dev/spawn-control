using System;
using System.Globalization;

namespace SpawnControl.Core
{
    /// <summary>A time of the in-game clock, "HH:MM" from "00:00" to "24:00".</summary>
    public readonly struct ClockTime : IEquatable<ClockTime>
    {
        public const int MinutesPerDay = 24 * 60;

        private ClockTime(int minuteOfDay)
        {
            MinuteOfDay = minuteOfDay;
        }

        /// <summary>Minutes since 00:00, from 0 to 1440 ("24:00").</summary>
        public int MinuteOfDay { get; }

        public static ClockTime FromMinutes(int minuteOfDay)
        {
            if (minuteOfDay < 0 || minuteOfDay > MinutesPerDay)
            {
                throw new ArgumentOutOfRangeException(nameof(minuteOfDay));
            }
            return new ClockTime(minuteOfDay);
        }

        /// <summary>Parses exactly "HH:MM" (24-hour, "24:00" allowed). Returns null for anything else.</summary>
        public static ClockTime? Parse(string? text)
        {
            if (text == null || text.Length != 5 || text[2] != ':'
                || !IsDigits(text, 0) || !IsDigits(text, 3))
            {
                return null;
            }
            var hours = int.Parse(text.Substring(0, 2), CultureInfo.InvariantCulture);
            var minutes = int.Parse(text.Substring(3, 2), CultureInfo.InvariantCulture);
            if (minutes > 59 || hours > 24 || (hours == 24 && minutes != 0))
            {
                return null;
            }
            return new ClockTime(hours * 60 + minutes);
        }

        private static bool IsDigits(string text, int start) => IsDigit(text[start]) && IsDigit(text[start + 1]);

        private static bool IsDigit(char c) => c >= '0' && c <= '9';

        public bool Equals(ClockTime other) => MinuteOfDay == other.MinuteOfDay;

        public override bool Equals(object? obj) => obj is ClockTime other && Equals(other);

        public override int GetHashCode() => MinuteOfDay;

        public override string ToString() => $"{MinuteOfDay / 60:00}:{MinuteOfDay % 60:00}";
    }
}
