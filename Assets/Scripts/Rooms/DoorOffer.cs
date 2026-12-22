using System.Collections.Generic;
using UnityEngine;

namespace SwarmRogue
{
    public enum RoomType { Swarm, Elite, Event, Cursed, Shrine, Vault }
    public enum RoomReward { Heal, Xp, Upgrade }

    /// <summary>
    /// What a door promises: the kind of room, how dangerous it is and what you get for clearing it.
    /// Room types don't have their own content yet (milestone 4). Until then fights are goblin fights sized by
    /// their danger, and quiet rooms are empty and simply hand over their reward.
    /// </summary>
    public sealed class DoorOffer
    {
        public const int HealAmount = 20;
        public const int XpAmount = 10;

        // Budget multiplier for danger 0 (quiet), 1, 2 and 3.
        static readonly float[] BudgetScale = { 0f, 1f, 1.25f, 1.5f };

        // How often each type shows up, from the design doc.
        static readonly (RoomType type, int weight)[] Weights =
        {
            (RoomType.Swarm, 40), (RoomType.Elite, 15), (RoomType.Event, 15),
            (RoomType.Cursed, 10), (RoomType.Shrine, 10), (RoomType.Vault, 10),
        };

        public RoomType Type;
        public RoomReward Reward;
        public int Danger;

        public bool IsFight => Fights(Type);
        public float Budget => BudgetScale[Danger];

        public string RewardText => Reward == RoomReward.Heal ? $"Heal {HealAmount}" : Reward == RoomReward.Xp ? $"{XpAmount} XP" : "Free upgrade";
        public string DangerText => Danger == 0 ? "Safe" : "Danger " + new string('!', Danger);

        public Color Color => Type switch
        {
            RoomType.Swarm => new Color(0.95f, 0.45f, 0.3f),
            RoomType.Elite => new Color(1f, 0.75f, 0.2f),
            RoomType.Cursed => new Color(0.75f, 0.35f, 0.95f),
            RoomType.Event => new Color(0.4f, 0.75f, 1f),
            RoomType.Shrine => new Color(0.5f, 0.95f, 0.6f),
            _ => new Color(0.95f, 0.95f, 0.7f),
        };

        /// <summary>The first room of a run.</summary>
        public static DoorOffer Opening() => new DoorOffer { Type = RoomType.Swarm, Reward = RoomReward.Xp, Danger = 1 };

        /// <summary>
        /// One offer per door. Never the same type twice, always at least one fight,
        /// and only fights when the current room was a quiet one.
        /// </summary>
        public static List<DoorOffer> Roll(RandomStream rng, int doors, bool currentIsQuiet)
        {
            var types = new List<RoomType> { Pick(rng, null, true) };
            while (types.Count < doors) types.Add(Pick(rng, types, currentIsQuiet));
            rng.Shuffle(types);

            var offers = new List<DoorOffer>();
            foreach (var t in types)
            {
                var o = new DoorOffer { Type = t };
                o.Danger = !Fights(t) ? 0 : t == RoomType.Swarm ? rng.Range(1, 3) : 3;
                float roll = rng.Value;
                o.Reward = t == RoomType.Shrine ? RoomReward.Heal
                    : t == RoomType.Vault || o.Danger == 3 ? RoomReward.Upgrade
                    : roll < 0.45f ? RoomReward.Heal : roll < 0.8f ? RoomReward.Xp : RoomReward.Upgrade;
                offers.Add(o);
            }
            return offers;
        }

        static bool Fights(RoomType t) => t == RoomType.Swarm || t == RoomType.Elite || t == RoomType.Cursed;

        static RoomType Pick(RandomStream rng, List<RoomType> taken, bool fightsOnly)
        {
            int total = 0;
            foreach (var w in Weights) if (Allowed(w.type)) total += w.weight;
            int roll = rng.Range(0, total);
            foreach (var w in Weights)
            {
                if (!Allowed(w.type)) continue;
                roll -= w.weight;
                if (roll < 0) return w.type;
            }
            return RoomType.Swarm;

            bool Allowed(RoomType t) => (!fightsOnly || Fights(t)) && (taken == null || !taken.Contains(t));
        }
    }
}
