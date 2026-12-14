using System;
using System.Globalization;

namespace SpawnControl.Core
{
    public enum ModifierOperation
    {
        /// <summary>"=n": the weight becomes n.</summary>
        Set,
        /// <summary>"+n": n is added to the weight.</summary>
        Add,
        /// <summary>"xn": the weight is multiplied by n, rounded to the nearest whole number.</summary>
        Multiply,
    }

    /// <summary>An interior or weather modifier of an enemy weight: "=n", "+n" or "xn".</summary>
    public readonly struct WeightModifier
    {
        /// <summary>Highest weight the config accepts or produces.</summary>
        public const int MaxWeight = 100_000;

        public WeightModifier(ModifierOperation operation, decimal value)
        {
            Operation = operation;
            Value = value;
        }

        public ModifierOperation Operation { get; }

        public decimal Value { get; }

        public int Apply(int weight)
        {
            decimal result = Operation switch
            {
                ModifierOperation.Set => Value,
                ModifierOperation.Add => weight + Value,
                _ => Math.Round(weight * Value, MidpointRounding.AwayFromZero),
            };
            return (int)Math.Max(0m, Math.Min(MaxWeight, result));
        }

        /// <summary>
        /// Parses "=n" or "+n" (n a whole number) and "xn" (n a decimal number with a dot), n from 0 to
        /// <see cref="MaxWeight"/>. Returns null when the text is anything else.
        /// </summary>
        public static WeightModifier? Parse(string? text)
        {
            if (text == null || text.Length < 2)
            {
                return null;
            }
            ModifierOperation operation;
            switch (text[0])
            {
                case '=': operation = ModifierOperation.Set; break;
                case '+': operation = ModifierOperation.Add; break;
                case 'x': operation = ModifierOperation.Multiply; break;
                default: return null;
            }
            var number = text.Substring(1);
            // Digits and at most one dot only: no sign, exponent, spaces or thousands separators.
            foreach (var c in number)
            {
                if (!(c >= '0' && c <= '9') && c != '.')
                {
                    return null;
                }
            }
            var style = operation == ModifierOperation.Multiply ? NumberStyles.AllowDecimalPoint : NumberStyles.None;
            if (!decimal.TryParse(number, style, CultureInfo.InvariantCulture, out var value) || value > MaxWeight)
            {
                return null;
            }
            return new WeightModifier(operation, value);
        }

        public override string ToString() =>
            (Operation == ModifierOperation.Set ? "=" : Operation == ModifierOperation.Add ? "+" : "x")
            + Value.ToString(CultureInfo.InvariantCulture);
    }
}
