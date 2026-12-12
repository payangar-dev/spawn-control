namespace SpawnControl.Core
{
    /// <summary>
    /// Spawns of one pool since landing, in individuals, against the pool's max_per_day. A draw that brings a group
    /// adds each member; the limit refuses the next draws once reached, so the last draw's group can go past it.
    /// </summary>
    public sealed class PoolDayCounter
    {
        /// <param name="max">The pool's max_per_day; null: no limit.</param>
        /// <param name="count">Individuals already spawned today, when the day's settings are applied again mid-day.</param>
        public PoolDayCounter(int? max, int count = 0)
        {
            Max = max;
            Count = count;
        }

        public int? Max { get; }

        /// <summary>Individuals the pool spawned today.</summary>
        public int Count { get; private set; }

        /// <summary>True once the day's maximum is reached: further draws of the pool must not happen today.</summary>
        public bool IsFull => Max.HasValue && Count >= Max.Value;

        /// <summary>Call after each draw with the number of individuals it spawned.</summary>
        public void Record(int individuals)
        {
            if (individuals > 0)
            {
                Count += individuals;
            }
        }

        /// <summary>For the wave log, such as "day 3/5"; empty without a limit.</summary>
        public string Summary() => Max.HasValue ? $"day {Count}/{Max.Value}" + (IsFull ? " reached" : "") : "";
    }
}
