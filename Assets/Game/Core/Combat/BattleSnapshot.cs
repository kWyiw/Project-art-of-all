using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using ProjectArtOfAll.Core.Cards;

namespace ProjectArtOfAll.Core.Combat
{
    public sealed class CombatantSnapshot
    {
        public CombatantSnapshot(
            int playerId,
            int level,
            IEnumerable<CardInstance> battleCards,
            int? maxHealth = null,
            CombatBonus? bonus = null,
            string displayName = null,
            int wins = 0,
            int shards = 0,
            int bagMascotCount = 0,
            bool isUnknownHealth = false,
            int initialShield = 0,
            bool isEndgameAnomaly = false,
            int ownedTotalCardValue = -1,
            IEnumerable<string> deletedCardIdsThisRound = null)
            : this(
                playerId,
                level,
                CardSlotRules.Unpack(battleCards),
                maxHealth,
                bonus,
                displayName,
                wins,
                shards,
                bagMascotCount,
                isUnknownHealth,
                initialShield,
                isEndgameAnomaly,
                ownedTotalCardValue,
                deletedCardIdsThisRound)
        {
        }

        /// <summary>
        /// 带占位的构造：战斗栏里的牌可以留空，相邻光环按列号判断相邻。
        /// </summary>
        public CombatantSnapshot(
            int playerId,
            int level,
            IEnumerable<CardSlot> battleSlots,
            int? maxHealth = null,
            CombatBonus? bonus = null,
            string displayName = null,
            int wins = 0,
            int shards = 0,
            int bagMascotCount = 0,
            bool isUnknownHealth = false,
            int initialShield = 0,
            bool isEndgameAnomaly = false,
            int ownedTotalCardValue = -1,
            IEnumerable<string> deletedCardIdsThisRound = null)
        {
            if (playerId < 0)
            {
                throw new ArgumentOutOfRangeException(nameof(playerId));
            }

            int defaultHealth = BattleConfig.GetMaxHealth(level);
            if (maxHealth.HasValue && maxHealth.Value <= 0)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(maxHealth),
                    "Max health must be positive.");
            }

            if (battleSlots == null)
            {
                throw new ArgumentNullException(nameof(battleSlots));
            }

            List<CardSlot> slots = battleSlots.ToList();
            if (slots.Any(slot => slot.Card == null))
            {
                throw new ArgumentException(
                    "Battle slots cannot contain empty entries.",
                    nameof(battleSlots));
            }

            int capacity = LoadoutRules.GetBattleCapacity(level);
            if (slots.Any(slot => slot.Column < 0 || slot.RightColumn >= capacity))
            {
                throw new ArgumentException(
                    "A battle slot extends past the battle capacity.",
                    nameof(battleSlots));
            }

            for (int i = 0; i < slots.Count; i++)
            {
                for (int j = i + 1; j < slots.Count; j++)
                {
                    if (slots[i].Column <= slots[j].RightColumn &&
                        slots[j].Column <= slots[i].RightColumn)
                    {
                        throw new ArgumentException(
                            "Two battle slots overlap.",
                            nameof(battleSlots));
                    }
                }
            }

            int usedWidth = slots.Sum(slot => slot.Card.Definition.SlotSize);
            if (usedWidth > capacity)
            {
                throw new ArgumentException(
                    $"Battle loadout uses {usedWidth}c but level {level} only allows {capacity}c.",
                    nameof(battleSlots));
            }

            PlayerId = playerId;
            Level = level;
            DisplayName = string.IsNullOrEmpty(displayName)
                ? "Player " + playerId.ToString()
                : displayName;
            MaxHealth = maxHealth ?? defaultHealth;
            Bonus = bonus ?? default(CombatBonus);
            Wins = Math.Max(0, wins);
            Shards = Math.Max(0, shards);
            BagMascotCount = Math.Max(0, bagMascotCount);
            IsUnknownHealth = isUnknownHealth;
            InitialShield = Math.Max(0, initialShield);
            IsEndgameAnomaly = isEndgameAnomaly || isUnknownHealth;
            BattleSlots = Array.AsReadOnly(
                slots.OrderBy(slot => slot.Column).ToArray());
            BattleCards = Array.AsReadOnly(
                slots.OrderBy(slot => slot.Column)
                    .Select(slot => slot.Card)
                    .ToArray());
            OwnedTotalCardValue = ownedTotalCardValue >= 0
                ? ownedTotalCardValue
                : slots.Sum(slot => Math.Max(0, slot.Card.Value));
            DeletedCardIdsThisRound = deletedCardIdsThisRound != null
                ? (IReadOnlyList<string>)Array.AsReadOnly(
                    deletedCardIdsThisRound.Where(id => !string.IsNullOrEmpty(id)).ToArray())
                : Array.Empty<string>();
        }

        public int PlayerId { get; }
        public int Level { get; }
        public string DisplayName { get; }

        /// <summary>本场最大生命值。默认按等级取（100/150/200/250/300），模拟模式可以自己填。</summary>
        public int MaxHealth { get; }

        /// <summary>
        /// 事件给的临时战斗增益（R-EVT-003）。战斗开始时结算护盾，之后每次伤害/格挡各加一次。
        /// </summary>
        public CombatBonus Bonus { get; }

        /// <summary> accrued wins used by event cards such as 凶器. </summary>
        public int Wins { get; }

        /// <summary>持有碎片数（黑市等按碎片缩放护盾）。</summary>
        public int Shards { get; }

        /// <summary>背包中带有藏品词条的牌数量（氪金游戏机开战减冷却）。</summary>
        public int BagMascotCount { get; }

        /// <summary>持有的全部珍宝价值之和（百万英镑开战减冷却，含战斗栏与背包）。</summary>
        public int OwnedTotalCardValue { get; }

        /// <summary>生命值显示为 ???/??? 且受击仅掉血跳字、不缩短血条。</summary>
        public bool IsUnknownHealth { get; }

        /// <summary>开战自带的初始护盾（如终局 Boss 的 200 护盾）。</summary>
        public int InitialShield { get; }

        /// <summary>是否为终局 Boss 遭遇战。</summary>
        public bool IsEndgameAnomaly { get; }

        /// <summary>战斗栏的占位（按列排序，中间可能有空列）。</summary>
        public IReadOnlyList<CardSlot> BattleSlots { get; }

        public IReadOnlyList<CardInstance> BattleCards { get; }

        /// <summary>本轮内此前被删除的珍宝代号列表（供超级修复等效果随机召回）。</summary>
        public IReadOnlyList<string> DeletedCardIdsThisRound { get; }
    }

    public sealed class BattleSnapshot
    {
        public BattleSnapshot(CombatantSnapshot left, CombatantSnapshot right)
        {
            Left = left ?? throw new ArgumentNullException(nameof(left));
            Right = right ?? throw new ArgumentNullException(nameof(right));

            if (left.PlayerId == right.PlayerId)
            {
                throw new ArgumentException(
                    "A combatant cannot fight itself in a two-player battle.");
            }
        }

        public CombatantSnapshot Left { get; }
        public CombatantSnapshot Right { get; }
    }

    /// <summary>
    /// 事件给的临时战斗增益（R-EVT-003）：战斗开始时按最大生命值的百分比给护盾，
    /// 之后每张牌造成的伤害与获得的格挡各加一份固定值。
    /// </summary>
    public readonly struct CombatBonus
    {
        public CombatBonus(
            int shieldPercent,
            int damageBonus,
            int blockBonus,
            int healBonus = 0,
            int poisonBonus = 0,
            int burnBonus = 0,
            int regenerationBonus = 0)
        {
            ShieldPercent = shieldPercent < 0 ? 0 : shieldPercent;
            DamageBonus = damageBonus < 0 ? 0 : damageBonus;
            BlockBonus = blockBonus < 0 ? 0 : blockBonus;
            HealBonus = healBonus < 0 ? 0 : healBonus;
            PoisonBonus = poisonBonus < 0 ? 0 : poisonBonus;
            BurnBonus = burnBonus < 0 ? 0 : burnBonus;
            RegenerationBonus = regenerationBonus < 0 ? 0 : regenerationBonus;
        }

        public int ShieldPercent { get; }

        public int DamageBonus { get; }

        public int BlockBonus { get; }

        public int HealBonus { get; }

        public int PoisonBonus { get; }

        public int BurnBonus { get; }

        public int RegenerationBonus { get; }

        public bool IsNone =>
            ShieldPercent == 0 &&
            DamageBonus == 0 &&
            BlockBonus == 0 &&
            HealBonus == 0 &&
            PoisonBonus == 0 &&
            BurnBonus == 0 &&
            RegenerationBonus == 0;

        public int ShieldFor(int maximumHealth)
        {
            if (ShieldPercent <= 0 || maximumHealth <= 0)
            {
                return 0;
            }

            return maximumHealth * ShieldPercent / 100;
        }
    }

    public static class BattleConfig
    {
        public static int GetMaxHealth(int level)
        {
            switch (level)
            {
                case 1:
                    return 100;
                case 2:
                    return 150;
                case 3:
                    return 200;
                case 4:
                    return 250;
                case 5:
                    return 300;
                case 6:
                    return 350;
                default:
                    throw new ArgumentOutOfRangeException(
                        nameof(level),
                        "Combat levels must be between 1 and 6.");
            }
        }
    }
}
