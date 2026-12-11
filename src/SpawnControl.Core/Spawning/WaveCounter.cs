using System;

namespace SpawnControl.Core
{
    /// <summary>Spawn draws of one pool during the current wave, against the pool's per_wave bounds.</summary>
    public sealed class WaveCounter
    {
        /// <param name="limits">The pool's per_wave setting; null keeps the game's behavior.</param>
        public WaveCounter(PerWave? limits)
        {
            Limits = limits;
        }

        public PerWave? Limits { get; }

        public int Count { get; private set; }

        /// <summary>True once the wave's maximum is reached: further draws of this wave must not happen.</summary>
        public bool IsFull => Limits.HasValue && Count >= Limits.Value.Max;

        /// <summary>Call when a new wave of the pool starts.</summary>
        public void Reset() => Count = 0;

        /// <summary>Call after each draw that spawned something.</summary>
        public void Record() => Count++;

        /// <summary>
        /// Minimum draws to attempt this wave: the larger of the game's own minimum (eclipse, apparatus pulled,
        /// end of quota) and the configured one. The maximum still caps it.
        /// </summary>
        public int MinimumDraws(int gameMinimum) => Limits.HasValue ? Math.Max(gameMinimum, Limits.Value.Min) : gameMinimum;
    }
}
