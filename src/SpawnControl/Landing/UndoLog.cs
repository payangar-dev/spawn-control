using System;
using System.Collections.Generic;

namespace SpawnControl.Landing
{
    /// <summary>
    /// The game state the mod changed today, to put back at the end of the day. The first value seen for a field
    /// is the one restored, so writing the same field twice in a day still restores the game's value.
    /// </summary>
    internal sealed class UndoLog
    {
        private readonly Dictionary<(object target, string field), Action> restores = new Dictionary<(object, string), Action>();
        private readonly List<(List<SpawnableEnemyWithRarity> list, SpawnableEnemyWithRarity entry)> appended =
            new List<(List<SpawnableEnemyWithRarity>, SpawnableEnemyWithRarity)>();

        public bool IsEmpty => restores.Count == 0 && appended.Count == 0;

        /// <summary>Writes <paramref name="value"/> through <paramref name="write"/>, remembering <paramref name="current"/> the first time.</summary>
        public void Set<T>(object target, string field, T current, T value, Action<T> write)
        {
            if (!restores.ContainsKey((target, field)))
            {
                restores[(target, field)] = () => write(current);
            }
            write(value);
        }

        /// <summary>Adds an entry at the end of a list; restoring removes that very entry, wherever it is by then.</summary>
        public void Append(List<SpawnableEnemyWithRarity> list, SpawnableEnemyWithRarity entry)
        {
            list.Add(entry);
            appended.Add((list, entry));
        }

        /// <summary>Puts every field back and removes the appended entries. Each step runs even when another fails.</summary>
        public void Restore()
        {
            var failures = 0;
            foreach (var (list, entry) in appended)
            {
                failures += Try(() => list.Remove(entry));
            }
            foreach (var restore in restores.Values)
            {
                failures += Try(restore);
            }
            appended.Clear();
            restores.Clear();
            if (failures > 0)
            {
                Log.Error($"{failures} value(s) could not be restored at the end of the day; see the errors above.");
            }
        }

        private static int Try(Action action)
        {
            try
            {
                action();
                return 0;
            }
            catch (Exception e)
            {
                Log.Error("Restore failed: " + e);
                return 1;
            }
        }
    }
}
