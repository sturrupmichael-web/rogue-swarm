using System;
using System.Globalization;
using System.Text.RegularExpressions;

namespace SwarmRogue
{
    /// <summary>
    /// A D&amp;D dice expression like "2d6+3", "1d4+1", "d8", "3d8-2" or a flat "5".
    /// </summary>
    [Serializable]
    public struct Dice
    {
        public int Count;
        public int Sides;
        public int Bonus;

        static readonly Regex Pattern = new Regex(@"^\s*(\d*)\s*[dD]\s*(\d+)\s*(?:([+-])\s*(\d+))?\s*$", RegexOptions.Compiled);

        public Dice(int count, int sides, int bonus = 0)
        {
            Count = count;
            Sides = sides;
            Bonus = bonus;
        }

        /// <summary>Average result, the way SRD stat blocks list it (rounded down when used for HP).</summary>
        public float Average => Count * (Sides + 1) / 2f + Bonus;

        public int Min => Count + Bonus;
        public int Max => Count * Sides + Bonus;

        public int Roll()
        {
            int total = Bonus;
            for (int i = 0; i < Count; i++) total += UnityEngine.Random.Range(1, Sides + 1);
            return total;
        }

        public static Dice Parse(string text)
        {
            if (TryParse(text, out var d)) return d;
            throw new FormatException($"Not a dice expression: \"{text}\"");
        }

        public static bool TryParse(string text, out Dice dice)
        {
            dice = default;
            if (string.IsNullOrWhiteSpace(text)) return false;

            if (int.TryParse(text.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out int flat))
            {
                dice = new Dice(0, 0, flat);
                return true;
            }

            var m = Pattern.Match(text);
            if (!m.Success) return false;
            int count = m.Groups[1].Value.Length > 0 ? int.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture) : 1;
            int sides = int.Parse(m.Groups[2].Value, CultureInfo.InvariantCulture);
            int bonus = m.Groups[4].Success ? int.Parse(m.Groups[4].Value, CultureInfo.InvariantCulture) : 0;
            if (m.Groups[3].Value == "-") bonus = -bonus;
            if (sides <= 0) return false;
            dice = new Dice(count, sides, bonus);
            return true;
        }

        public override string ToString()
        {
            if (Count == 0 || Sides == 0) return Bonus.ToString(CultureInfo.InvariantCulture);
            if (Bonus == 0) return $"{Count}d{Sides}";
            return Bonus > 0 ? $"{Count}d{Sides}+{Bonus}" : $"{Count}d{Sides}{Bonus}";
        }
    }

    /// <summary>Parses a dice string once and re-parses only when the text changes (e.g. edited in the Inspector).</summary>
    public class DiceCache
    {
        string text;
        Dice dice;

        public Dice Get(string source)
        {
            if (source != text)
            {
                text = source;
                if (!Dice.TryParse(source, out dice))
                {
                    UnityEngine.Debug.LogWarning($"Rogue Swarm: \"{source}\" is not a dice expression like 2d6+3. Using 1.");
                    dice = new Dice(0, 0, 1);
                }
            }
            return dice;
        }
    }
}
