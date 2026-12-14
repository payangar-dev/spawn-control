using System;

namespace SpawnControl.Core
{
    /// <summary>
    /// Spawn draws of one pool during the current wave, against the pool's per_wave bounds. A draw is one call of the
    /// game's draw method: a group (spawnInGroupsOf, or the extra vents SpawnCycleFixes fills for a group) is one draw.
    /// </summary>
    public sealed class WaveCounter
    {
        /// <param name="limits">The pool's per_wave setting; null keeps the game's behavior.</param>
        public WaveCounter(PerWave? limits)
        {
            Limits = limits;
        }

        public PerWave? Limits { get; }

        /// <summary>Draws that spawned something this wave.</summary>
        public int Count { get; private set; }

        /// <summary>True once a draw of this wave found no candidate: the game ends the wave there.</summary>
        public bool Ended { get; private set; }

        /// <summary>True once the wave's maximum is reached: further draws of this wave must not happen.</summary>
        public bool IsFull => Limits.HasValue && Count >= Limits.Value.Max;

        /// <summary>Call when a new wave of the pool starts.</summary>
        public void Reset()
        {
            Count = 0;
            Ended = false;
        }

        /// <summary>Call after each draw that spawned something.</summary>
        public void Record() => Count++;

        /// <summary>Call after a draw that found no candidate.</summary>
        public void RecordFailure() => Ended = true;

        /// <summary>
        /// Minimum draws to attempt this wave: the larger of the game's own minimum (eclipse, apparatus pulled,
        /// end of quota) and the configured one. The maximum still caps it.
        /// </summary>
        public int MinimumDraws(int gameMinimum) => Limits.HasValue ? Math.Max(gameMinimum, Limits.Value.Min) : gameMinimum;

        /// <summary>
        /// Draws still to attempt so that the wave reaches its minimum, for a pool whose game loop has no minimum of
        /// its own (daytime). None once a draw found no candidate, as the game stops there, or once the maximum is reached.
        /// </summary>
        public int MissingDraws(int gameMinimum)
        {
            if (Ended || IsFull)
            {
                return 0;
            }
            var missing = MinimumDraws(gameMinimum) - Count;
            if (Limits.HasValue)
            {
                missing = Math.Min(missing, Limits.Value.Max - Count);
            }
            return Math.Max(0, missing);
        }

        /// <summary>One-line summary for the wave log, such as "2 draws [1, 4], max reached".</summary>
        public string Summary()
        {
            var text = Count == 1 ? "1 draw" : $"{Count} draws";
            if (Limits.HasValue)
            {
                text += " " + Limits.Value;
            }
            if (IsFull)
            {
                text += ", max reached";
            }
            else if (Ended)
            {
                text += ", nothing left to draw";
            }
            return text;
        }
    }
}
