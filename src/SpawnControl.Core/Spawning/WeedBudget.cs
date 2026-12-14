namespace SpawnControl.Core
{
    /// <summary>
    /// The weed pool's power budget. The game has no field for it: RoundManager.SpawnRandomWeedEnemy compares
    /// against the literal 4 (eligibility: PowerLevel &gt; 4f - currentWeedEnemyPower, and again for each group member).
    /// </summary>
    /// <remarks>
    /// To set another budget B without rewriting the method, currentWeedEnemyPower is shifted by 4 - B for the
    /// duration of the call: PowerLevel &gt; 4 - (power + 4 - B) is PowerLevel &gt; B - power. The spawns the method adds
    /// to the field land on top of the shift, which is taken off again afterwards.
    /// </remarks>
    public static class WeedBudget
    {
        /// <summary>The budget the game hardcodes in RoundManager.SpawnRandomWeedEnemy.</summary>
        public const int Vanilla = 4;

        /// <summary>What to add to currentWeedEnemyPower during a draw so that the game checks against <paramref name="budget"/>.</summary>
        public static float PowerShift(int budget) => Vanilla - budget;
    }
}
