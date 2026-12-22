using System.Collections.Generic;

namespace SwarmRogue
{
    /// <summary>A small seeded random generator (SplitMix64). Same seed, same numbers, on every machine.</summary>
    public sealed class RandomStream
    {
        ulong state;

        public RandomStream(ulong seed) => state = seed;

        ulong Next()
        {
            state += 0x9E3779B97F4A7C15UL;
            return RunRng.Scramble(state);
        }

        /// <summary>0 (included) to 1 (not included).</summary>
        public float Value => (Next() >> 40) / (float)(1 << 24);

        public float Range(float min, float max) => min + (max - min) * Value;

        /// <summary>Whole number from min (included) to max (not included).</summary>
        public int Range(int min, int max) => max <= min ? min : min + (int)(Next() % (ulong)(max - min));

        public void Shuffle<T>(IList<T> list)
        {
            for (int i = list.Count - 1; i > 0; i--)
            {
                int j = Range(0, i + 1);
                (list[i], list[j]) = (list[j], list[i]);
            }
        }
    }

    /// <summary>
    /// All the seeded randomness for one room. Layout, spawns and rewards each get their own stream,
    /// so killing enemies in a different order can never change the shape of a room or a later spawn.
    /// Run seed + floor + room number always gives the same streams.
    /// </summary>
    public sealed class RunRng
    {
        public const int MaxSeed = 1000000; // six digits, easy to read out loud

        enum Stream { Layout = 1, Spawns = 2, Rewards = 3, Doors = 4 }

        public readonly int Seed, Floor, Room;
        public readonly RandomStream Spawns;
        public readonly RandomStream Rewards;
        public readonly RandomStream Doors;

        public RunRng(int seed, int floor = 1, int room = 1)
        {
            Seed = seed;
            Floor = floor;
            Room = room;
            Spawns = Make(Stream.Spawns, 0);
            Rewards = Make(Stream.Rewards, 0);
            Doors = Make(Stream.Doors, 0);
        }

        /// <summary>A fresh layout stream. If a layout turns out invalid, ask again with the next attempt number.</summary>
        public RandomStream Layout(int attempt) => Make(Stream.Layout, attempt);

        /// <summary>An unpredictable seed for a new run.</summary>
        public static int NewSeed() => (int)(Scramble((ulong)System.DateTime.UtcNow.Ticks) % MaxSeed);

        RandomStream Make(Stream stream, int attempt)
        {
            ulong h = Scramble((ulong)Seed + 1);
            h = Scramble(h ^ (ulong)Floor * 0x100000001B3UL);
            h = Scramble(h ^ (ulong)Room * 0x1000193UL);
            h = Scramble(h ^ (ulong)stream);
            return new RandomStream(Scramble(h ^ (ulong)attempt));
        }

        internal static ulong Scramble(ulong z)
        {
            z = (z ^ (z >> 30)) * 0xBF58476D1CE4E5B9UL;
            z = (z ^ (z >> 27)) * 0x94D049BB133111EBUL;
            return z ^ (z >> 31);
        }
    }
}
