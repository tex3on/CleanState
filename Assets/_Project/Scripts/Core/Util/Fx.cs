using System;

namespace GS.Core
{
    /// <summary>
    /// Fixed-point helpers. All simulation quantities are stored as long "milli" units (1.0 == 1000).
    /// Integer math keeps the simulation deterministic across machines (required for lockstep multiplayer and replays).
    /// Floats are allowed only when loading data (converted once) and in the presentation layer.
    /// </summary>
    public static class Fx
    {
        public const long One = 1000;

        public static long FromDouble(double v) { return (long)Math.Round(v * One); }
        public static double ToDouble(long v) { return v / (double)One; }

        /// <summary>a * b where both are milli values.</summary>
        public static long Mul(long a, long b) { return a * b / One; }

        /// <summary>a / b where both are milli values. Returns 0 when b == 0.</summary>
        public static long Div(long a, long b) { return b == 0 ? 0 : a * One / b; }

        public static long Clamp(long v, long min, long max) { return v < min ? min : (v > max ? max : v); }

        public static string Format(long v, int decimals = 1)
        {
            return ToDouble(v).ToString("F" + decimals, System.Globalization.CultureInfo.InvariantCulture);
        }
    }

    /// <summary>xorshift64* — deterministic, serializable RNG. Never use System.Random or UnityEngine.Random in the sim.</summary>
    public sealed class DeterministicRandom
    {
        public ulong State;

        public DeterministicRandom() { State = 0x9E3779B97F4A7C15UL; }
        public DeterministicRandom(ulong seed) { State = seed == 0 ? 0x9E3779B97F4A7C15UL : seed; }

        public ulong NextULong()
        {
            ulong x = State;
            x ^= x >> 12; x ^= x << 25; x ^= x >> 27;
            State = x;
            return x * 0x2545F4914F6CDD1DUL;
        }

        /// <summary>Uniform int in [min, max).</summary>
        public int Range(int min, int max)
        {
            if (max <= min) return min;
            return min + (int)(NextULong() % (ulong)(max - min));
        }

        /// <summary>Uniform milli value in [0, 1000).</summary>
        public long NextMilli() { return (long)(NextULong() % 1000UL); }

        public bool Chance(long milliProbability) { return NextMilli() < milliProbability; }
    }

    /// <summary>Calendar date. 365-day years without leap years (same simplification as Paradox games).</summary>
    public struct GameDate : IComparable<GameDate>
    {
        public int Year;
        public int Month; // 1..12
        public int Day;   // 1..DaysIn(Month)

        static readonly int[] DaysInMonth = { 31, 28, 31, 30, 31, 30, 31, 31, 30, 31, 30, 31 };

        public GameDate(int year, int month, int day) { Year = year; Month = month; Day = day; }

        public static int DaysIn(int month) { return DaysInMonth[month - 1]; }

        public GameDate NextDay()
        {
            var d = this;
            d.Day++;
            if (d.Day > DaysIn(d.Month)) { d.Day = 1; d.Month++; }
            if (d.Month > 12) { d.Month = 1; d.Year++; }
            return d;
        }

        public bool IsFirstOfMonth { get { return Day == 1; } }

        public int CompareTo(GameDate o)
        {
            if (Year != o.Year) return Year.CompareTo(o.Year);
            if (Month != o.Month) return Month.CompareTo(o.Month);
            return Day.CompareTo(o.Day);
        }

        public override string ToString() { return Day.ToString("00") + "." + Month.ToString("00") + "." + Year; }
    }
}
