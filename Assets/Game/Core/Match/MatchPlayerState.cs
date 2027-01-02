using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using ProjectArtOfAll.Core.Cards;
using ProjectArtOfAll.Core.Util;

namespace ProjectArtOfAll.Core.Match
{
    public sealed class MatchPlayerState
    {
        private readonly PlayerCardCollection cards;

        /// <summary>还在倒计数的战斗增益（事件给的，见 <see cref="BattleModifier"/>）。</summary>
        private readonly List<BattleModifier> battleModifiers = new List<BattleModifier>();
        private readonly List<string> deletedCardIdsThisRound = new List<string>();

        internal MatchPlayerState(
            int id,
            string name,
            int homeNode,
            int currentNode,
            IEnumerable<CardInstance> cards)
        {
            Id = id;
            Name = name;
            HomeNode = homeNode;
            CurrentNode = currentNode;
            Level = 1;
            Shards = 0;
            Wins = 0;
            Norma = NormaType.Shard;
            this.cards = new PlayerCardCollection(cards, 4);
        }

        internal MatchPlayerState(
            int id,
            string name,
            int homeNode,
            int currentNode)
        {
            Id = id;
            Name = name;
            HomeNode = homeNode;
            CurrentNode = currentNode;
            Level = 1;
            Shards = 0;
            Wins = 0;
            Norma = NormaType.Shard;
            cards = new PlayerCardCollection();
        }

        internal PlayerCardCollection CardCollection => cards;

        internal void RestoreBattleModifiers(IEnumerable<BattleModifier> modifiers)
        {
            battleModifiers.Clear();
            if (modifiers == null)
            {
                return;
            }

            foreach (BattleModifier modifier in modifiers)
            {
                if (!modifier.IsExpired)
                {
                    battleModifiers.Add(modifier);
                }
            }
        }

        public int Id { get; }
        public string Name { get; }
        public string CharacterId { get; internal set; } = string.Empty;
        public int HomeNode { get; }
        public int CurrentNode { get; internal set; }

        /// <summary>
        /// Node the player stepped off to reach <see cref="CurrentNode"/>; -1 when unknown
        /// (spawn). Teleports resolve the destination's normal counter-clockwise arrival
        /// so the next move never offers the way back.
        /// </summary>
        public int LastArrivalNode { get; internal set; } = -1;

        /// <summary>
        /// True once the player has taken a voluntary move, so the forced counter-clockwise
        /// first step away from Home only applies to the opening move (R-MAP-002).
        /// </summary>
        public bool HasMoved { get; internal set; }

        /// <summary>铁丝网留下的禁行回合数；大于 0 时这几次掷骰都不能移动（R-TRAP-001）。</summary>
        public int ImmobileRounds { get; internal set; }

        /// <summary>占位符A2：战斗内主动触发后，后续几次战斗外掷骰获得 +1 修正。</summary>
        public int PendingNonCombatRollBonusCharges { get; internal set; }

        /// <summary>luckydie（好运骰）：出售后下 1 次战斗外掷骰获得的附加修正。</summary>
        public int PendingNextNonCombatRollFlatBonus { get; internal set; }

        /// <summary>跳过该玩家接下来自己的 N 个回合；每轮每名玩家只有一个回合。</summary>
        public int SkipTurns { get; internal set; }
        public int Level { get; internal set; }
        public int Shards { get; internal set; }
        public int Wins { get; internal set; }
        public NormaType Norma { get; internal set; }
        public IReadOnlyList<CardInstance> OwnedCards => cards.OwnedCards;

        /// <summary>True when the card currently sits in the battle row (CJ-5).</summary>
        public bool IsEquipped(CardInstance card)
        {
            return card != null && cards.IsEquipped(card.Uid);
        }

        public IReadOnlyList<CardInstance> BattleCards => cards.BattleCards;

        /// <summary>背包栏位的占位（牌可以放在任意合法空位，中间允许留空）。</summary>
        public IReadOnlyList<CardSlot> BagSlots => cards.BagSlots;

        public IReadOnlyList<CardInstance> BagCards => cards.BagCards;

        /// <summary>战斗栏位的占位（相邻光环按这里的列号判断相邻）。</summary>
        public IReadOnlyList<CardSlot> BattleSlots => cards.BattleSlots;

        /// <summary>这张牌当前占用的列号；不在任何栏位时返回 -1。</summary>
        public int ColumnOf(int cardUid)
        {
            return cards.ColumnOf(cardUid);
        }

        public int OwnedCardWidth => cards.OwnedWidth;
        public int BattleCardWidth => cards.BattleWidth;

        /// <summary>背包这一排已占的宽度；背包容量校验只看这个值（CJ-5.1 / CJ-6.2）。</summary>
        public int BagCardWidth => cards.BagWidth;

        public int EffectiveCardValue(CardInstance card)
        {
            return BoardCardEconomy.EffectiveValue(this, card);
        }

        public int SaleValue(CardInstance card)
        {
            return BoardCardEconomy.SaleValue(this, card);
        }

        public int OwnedTotalCardValue()
        {
            return BoardCardEconomy.OwnedTotalCardValue(this);
        }

        public bool MeetsCurrentNorma()
        {
            if (Level >= 6)
            {
                return true;
            }

            if (Level <= 1)
            {
                return NormaRules.MeetsThreshold(Level, NormaType.Shard, Shards, Wins) ||
                       NormaRules.MeetsThreshold(Level, NormaType.Wins, Shards, Wins);
            }

            return NormaRules.MeetsThreshold(Level, Norma, Shards, Wins);
        }

        /// <summary>事件给的临时战斗增益（R-EVT-003），按剩余场次从多到少排列。</summary>
        public IReadOnlyList<BattleModifier> BattleModifiers => battleModifiers;
        public IReadOnlyList<string> DeletedCardIdsThisRound => deletedCardIdsThisRound;

        /// <summary>
        /// 把还生效的增益合成一份：护盾百分比、伤害、格挡逐项相加。
        /// 没有增益时返回全零的一份（场次留 1，方便直接塞进战斗快照）。
        /// </summary>
        internal BattleModifier CombinedBattleModifier()
        {
            int shieldPercent = 0;
            int damageBonus = 0;
            int blockBonus = 0;
            int healBonus = 0;
            int poisonBonus = 0;
            int burnBonus = 0;
            int regenerationBonus = 0;
            foreach (BattleModifier modifier in battleModifiers)
            {
                shieldPercent += modifier.ShieldPercent;
                damageBonus += modifier.DamageBonus;
                blockBonus += modifier.BlockBonus;
                healBonus += modifier.HealBonus;
                poisonBonus += modifier.PoisonBonus;
                burnBonus += modifier.BurnBonus;
                regenerationBonus += modifier.RegenerationBonus;
            }

            return new BattleModifier(
                shieldPercent,
                damageBonus,
                blockBonus,
                1,
                healBonus,
                poisonBonus,
                burnBonus,
                regenerationBonus);
        }

        internal void AddBattleModifier(BattleModifier modifier)
        {
            if (modifier.IsExpired)
            {
                return;
            }

            battleModifiers.Add(modifier);
        }

        internal void AddNonCombatRollBonusCharges(int count)
        {
            if (count > 0)
            {
                PendingNonCombatRollBonusCharges += count;
            }
        }

        internal bool ConsumeNonCombatRollBonusCharge()
        {
            if (PendingNonCombatRollBonusCharges <= 0)
            {
                return false;
            }

            PendingNonCombatRollBonusCharges--;
            return true;
        }

        internal void AddPendingNextNonCombatRollFlatBonus(int amount)
        {
            if (amount > 0)
            {
                PendingNextNonCombatRollFlatBonus += amount;
            }
        }

        internal int ConsumePendingNextNonCombatRollFlatBonus()
        {
            if (PendingNextNonCombatRollFlatBonus <= 0)
            {
                return 0;
            }

            int amount = PendingNextNonCombatRollFlatBonus;
            PendingNextNonCombatRollFlatBonus = 0;
            return amount;
        }

        /// <summary>每打完一场战斗，所有增益的剩余场次各减一，归零的丢掉。</summary>
        internal void ConsumeBattleModifiers()
        {
            for (int i = battleModifiers.Count - 1; i >= 0; i--)
            {
                BattleModifier next = battleModifiers[i].Consume();
                if (next.IsExpired)
                {
                    battleModifiers.RemoveAt(i);
                }
                else
                {
                    battleModifiers[i] = next;
                }
            }
        }

        internal ulong AddToHash(ulong hash)
        {
            hash = StableHash.Add(hash, Id);
            hash = StableHash.Add(hash, Name);
            hash = StableHash.Add(hash, CharacterId ?? string.Empty);
            hash = StableHash.Add(hash, CurrentNode);
            hash = StableHash.Add(hash, LastArrivalNode);
            hash = StableHash.Add(hash, HasMoved ? 1L : 0L);
            hash = StableHash.Add(hash, HomeNode);
            hash = StableHash.Add(hash, Level);
            hash = StableHash.Add(hash, Shards);
            hash = StableHash.Add(hash, Wins);
            hash = StableHash.Add(hash, (long)Norma);
            hash = StableHash.Add(hash, ImmobileRounds);
            hash = StableHash.Add(hash, PendingNonCombatRollBonusCharges);
            hash = StableHash.Add(hash, PendingNextNonCombatRollFlatBonus);
            hash = StableHash.Add(hash, SkipTurns);

            foreach (BattleModifier modifier in battleModifiers)
            {
                hash = StableHash.Add(hash, modifier.ShieldPercent);
                hash = StableHash.Add(hash, modifier.DamageBonus);
                hash = StableHash.Add(hash, modifier.BlockBonus);
                hash = StableHash.Add(hash, modifier.HealBonus);
                hash = StableHash.Add(hash, modifier.PoisonBonus);
                hash = StableHash.Add(hash, modifier.BurnBonus);
                hash = StableHash.Add(hash, modifier.RegenerationBonus);
                hash = StableHash.Add(hash, modifier.BattlesRemaining);
            }

            hash = StableHash.Add(hash, deletedCardIdsThisRound.Count);
            for (int index = 0; index < deletedCardIdsThisRound.Count; index++)
            {
                hash = StableHash.Add(hash, deletedCardIdsThisRound[index] ?? string.Empty);
            }

            return cards.AddToHash(hash);
        }

        /// <summary>
        /// 获得一张牌。手里已经有同名牌且它还没升级时，这次拿到的牌与那张牌融合，
        /// 原牌升一级、不再产生新牌（CJ-5.11，融合升级）；已经升级过的同名牌不再吸收。
        /// </summary>
        internal CardAcquisition AcquireCard(
            Cards.CardDefinition definition,
            int uid,
            bool equipIfPossible)
        {
            if (definition == null)
            {
                throw new ArgumentNullException(nameof(definition));
            }

            if (!definition.IsUpgraded)
            {
                CardInstance existing = cards.FindUpgradableCopy(definition.BaseId);
                if (existing != null && existing.TryUpgrade())
                {
                    return CardAcquisition.Upgraded(existing);
                }
            }

            CardInstance card = new CardInstance(uid, definition);
            return TryAddCard(card, equipIfPossible)
                ? CardAcquisition.Added(card)
                : CardAcquisition.Failed();
        }

        public bool CanFuseCard(CardDefinition definition)
        {
            return definition != null &&
                   !definition.IsUpgraded &&
                   cards.FindUpgradableCopy(definition.BaseId) != null;
        }

        /// <summary>
        /// 统一容器容量判断：只要能原地融合升级，或者背包栏/手牌栏任一侧还放得下这张牌即允许获得。
        /// </summary>
        public bool CanAcquireCard(CardDefinition definition, bool equipIfPossible = true)
        {
            if (definition == null)
            {
                return false;
            }

            if (CanFuseCard(definition))
            {
                return true;
            }

            int size = definition.SlotSize;
            if (LoadoutRules.FitsInBag(BagCardWidth, size))
            {
                return true;
            }

            return equipIfPossible &&
                   Level <= 6 &&
                   cards.CanFitInBattle(LoadoutRules.GetBattleCapacity(Level), size);
        }

        /// <summary>判断事件给牌选项能否放入手牌栏与背包栏构成的统一容器（含融合）。</summary>
        public bool CanFitEventOption(MatchEventOption option)
        {
            if (option == null)
            {
                return false;
            }

            switch (option.Effect)
            {
                case EventEffectType.GainCard:
                case EventEffectType.KillTime:
                    return !string.IsNullOrEmpty(option.CardId) &&
                           CanAcquireCard(CardDatabase.Instance.Get(option.CardId));
                case EventEffectType.GainSpecificCards:
                    if (option.CardIds == null || option.CardIds.Count == 0)
                    {
                        return true;
                    }

                    int bagFree = Math.Max(0, LoadoutRules.BagCapacity - BagCardWidth);
                    int battleFree = Level <= 6
                        ? Math.Max(0, LoadoutRules.GetBattleCapacity(Level) - BattleCardWidth)
                        : 0;
                    List<int> neededSizes = new List<int>();
                    HashSet<int> fusedUids = new HashSet<int>();
                    for (int index = 0; index < option.CardIds.Count; index++)
                    {
                        CardDefinition def = CardDatabase.Instance.Get(option.CardIds[index]);
                        if (def == null)
                        {
                            continue;
                        }

                        if (!def.IsUpgraded)
                        {
                            CardInstance match = cards.FindUpgradableCopy(def.BaseId);
                            if (match != null && fusedUids.Add(match.Uid))
                            {
                                continue;
                            }
                        }

                        neededSizes.Add(Math.Max(1, def.SlotSize));
                    }

                    neededSizes.Sort((left, right) => right.CompareTo(left));
                    for (int index = 0; index < neededSizes.Count; index++)
                    {
                        int size = neededSizes[index];
                        if (bagFree >= size)
                        {
                            bagFree -= size;
                        }
                        else if (battleFree >= size)
                        {
                            battleFree -= size;
                        }
                        else
                        {
                            return false;
                        }
                    }

                    return true;
                case EventEffectType.RandomCards:
                    if (option.Count <= 0 || option.SlotSize <= 0)
                    {
                        return true;
                    }

                    int unitSize = option.SlotSize;
                    int bagSlotsAvailable = Math.Max(0, LoadoutRules.BagCapacity - BagCardWidth) / unitSize;
                    int battleSlotsAvailable = Level <= 6
                        ? Math.Max(0, LoadoutRules.GetBattleCapacity(Level) - BattleCardWidth) / unitSize
                        : 0;
                    return bagSlotsAvailable + battleSlotsAvailable >= option.Count;
                case EventEffectType.HighStakesRoll:
                {
                    // 掷出 2 会发放 Amount 张 1c 镀金铜钱；背包满时允许转进战斗栏。
                    int needed = Math.Max(1, option.Amount);
                    int highBagFree = Math.Max(0, LoadoutRules.BagCapacity - BagCardWidth);
                    int highBattleFree = Math.Max(
                        0,
                        LoadoutRules.GetBattleCapacity(Level) - BattleCardWidth);
                    return highBagFree + highBattleFree >= needed;
                }
                default:
                    return option.CardWidth <= 0 ||
                           LoadoutRules.FitsInBag(BagCardWidth, option.CardWidth) ||
                           (Level <= 6 && cards.CanFitInBattle(LoadoutRules.GetBattleCapacity(Level), option.CardWidth));
            }
        }

        public bool HasValidTargetsForEventOption(MatchEventOption option)
        {
            if (option == null)
            {
                return false;
            }

            switch (option.Effect)
            {
                case EventEffectType.ModifyAllCardsValue:
                    return OwnedCards.Count > 0;
                case EventEffectType.ModifyLeftmostBagCardValue:
                    return BagCards.Count > 0;
                case EventEffectType.UpgradeRandomCards:
                case EventEffectType.UpgradeAllCards:
                    for (int i = 0; i < OwnedCards.Count; i++)
                    {
                        if (OwnedCards[i].CanUpgrade)
                        {
                            return true;
                        }
                    }

                    return false;
                case EventEffectType.UpgradeLeftmostBagCard:
                    for (int i = 0; i < BagCards.Count; i++)
                    {
                        if (BagCards[i].CanUpgrade)
                        {
                            return true;
                        }
                    }

                    return false;
                default:
                    return true;
            }
        }

        internal bool TryAddCard(CardInstance card, bool equipIfPossible)
        {
            if (card == null)
            {
                return false;
            }

            if (cards.TryAddCard(card))
            {
                if (equipIfPossible && Level <= 6)
                {
                    cards.TryEquip(card.Uid, LoadoutRules.GetBattleCapacity(Level));
                }

                return true;
            }

            return equipIfPossible &&
                   Level <= 6 &&
                   cards.TryAddToBattle(card, LoadoutRules.GetBattleCapacity(Level));
        }

        internal bool TrySellCard(int cardUid, out CardInstance removed)
        {
            return cards.TryRemove(cardUid, out removed);
        }

        internal bool TryTransformBagCard(int cardUid, CardDefinition definition)
        {
            return cards.TryTransformBagCard(cardUid, definition);
        }

        /// <summary>把一张牌从手里直接拿掉（不结算碎片）：粉碎机吃掉背包里的废料用。</summary>
        internal bool TryConsumeCard(int cardUid, out CardInstance removed)
        {
            return cards.TryRemove(cardUid, out removed);
        }

        internal void RecordDeletedCardThisRound(string cardId)
        {
            if (!string.IsNullOrEmpty(cardId))
            {
                deletedCardIdsThisRound.Add(cardId);
            }
        }

        internal bool TryConsumeDeletedCardThisRound(string cardId)
        {
            if (string.IsNullOrEmpty(cardId))
            {
                return false;
            }

            for (int index = 0; index < deletedCardIdsThisRound.Count; index++)
            {
                if (string.Equals(deletedCardIdsThisRound[index], cardId, StringComparison.Ordinal))
                {
                    deletedCardIdsThisRound.RemoveAt(index);
                    return true;
                }
            }

            return false;
        }

        internal void ClearDeletedCardsThisRound()
        {
            deletedCardIdsThisRound.Clear();
        }

        internal void RestoreDeletedCardsThisRound(IEnumerable<string> cardIds)
        {
            deletedCardIdsThisRound.Clear();
            if (cardIds == null)
            {
                return;
            }

            foreach (string cardId in cardIds)
            {
                if (!string.IsNullOrEmpty(cardId))
                {
                    deletedCardIdsThisRound.Add(cardId);
                }
            }
        }

        internal bool TryEquipCard(int cardUid)
        {
            return Level <= 6 &&
                   cards.TryEquip(cardUid, LoadoutRules.GetBattleCapacity(Level));
        }

        /// <summary>把牌摆到某个栏位的 <paramref name="column"/> 列（背包 / 战斗都一样）。</summary>
        internal bool TryMoveCard(int cardUid, bool toBattle, int column)
        {
            return toBattle
                ? cards.TryMoveToBattle(cardUid, LoadoutRules.GetBattleCapacity(Level), column)
                : cards.TryMoveToBag(cardUid, column);
        }

        internal bool TrySwapCards(
            int cardUid,
            IReadOnlyList<int> targetCardUids,
            int targetColumn = -1,
            int displacedTargetColumn = -1)
        {
            int battleCapacity = Level >= 6
                ? LoadoutRules.BagCapacity
                : LoadoutRules.GetBattleCapacity(Level);
            return cards.TrySwapWithCards(
                cardUid,
                targetCardUids,
                battleCapacity,
                targetColumn,
                displacedTargetColumn);
        }

        internal void ShiftBattleColumnsOnLevelUp(int previousLevel)
        {
            if (previousLevel < 1 || previousLevel >= 5 || Level <= previousLevel)
            {
                return;
            }

            int oldCapacity = LoadoutRules.GetBattleCapacity(previousLevel);
            int newCapacity = Level >= 6
                ? LoadoutRules.BagCapacity
                : LoadoutRules.GetBattleCapacity(Level);
            int deltaLeft = Math.Max(
                0,
                (LoadoutRules.BagCapacity - oldCapacity) / 2 -
                (LoadoutRules.BagCapacity - newCapacity) / 2);
            cards.ShiftBattleColumns(deltaLeft);
        }

        internal bool TryUnequipCard(int cardUid)
        {
            return cards.TryUnequip(cardUid);
        }

        internal CardInstance FindCard(int cardUid)
        {
            return cards.FindByUid(cardUid);
        }

        internal bool IsCardEquipped(int cardUid)
        {
            return cards.IsEquipped(cardUid);
        }
    }
}
