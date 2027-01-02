using System;
using System.Collections.Generic;
using System.Linq;
using ProjectArtOfAll.Core.Cards;
using ProjectArtOfAll.Core.Util;

namespace ProjectArtOfAll.Core.Match
{
    /// <summary>
    /// 玩家持有的牌。背包与战斗各是一排栏位，每张牌占连续的 SlotSize 个格子，
    /// 牌与牌之间允许留空：玩家可以把牌放在任意合法空位，从而主动拆散相邻关系，
    /// 或者刻意把两张牌贴在一起吃相邻光环（R-AURA-001 / UI 规格 §3.2）。
    /// </summary>
    internal sealed class PlayerCardCollection
    {
        private readonly List<CardSlot> bagSlots = new List<CardSlot>();
        private readonly List<CardSlot> battleSlots = new List<CardSlot>();

        internal PlayerCardCollection()
        {
        }

        public PlayerCardCollection(
            IEnumerable<CardInstance> startingCards,
            int startingBattleCapacity)
        {
            if (startingCards == null)
            {
                throw new ArgumentNullException(nameof(startingCards));
            }

            int bagColumn = 0;
            foreach (CardInstance card in startingCards)
            {
                if (card == null)
                {
                    continue;
                }

                int column = CardSlotRules.FindFreeColumn(
                    bagSlots,
                    card.Definition.SlotSize,
                    LoadoutRules.BagCapacity,
                    preferredColumn: bagColumn);
                if (column < 0 || !TryPlace(bagSlots, card, column))
                {
                    throw new InvalidOperationException(
                        "The starting card collection exceeds the Bag capacity.");
                }

                bagColumn = column + card.Definition.SlotSize;
            }

            int battleColumn = 0;
            foreach (CardSlot slot in bagSlots.OrderBy(slot => slot.Column).ToList())
            {
                int column = CardSlotRules.FindFreeColumn(
                    battleSlots,
                    slot.Card.Definition.SlotSize,
                    startingBattleCapacity,
                    preferredColumn: battleColumn);
                if (column < 0)
                {
                    break;
                }

                if (TryMoveBetween(bagSlots, battleSlots, slot.Card, column))
                {
                    battleColumn = column + slot.Card.Definition.SlotSize;
                }
            }
        }

        /// <summary>全部已拥有的牌（背包在前、战斗在后，各自按列从左到右）。</summary>
        public IReadOnlyList<CardInstance> OwnedCards => BagCards.Concat(BattleCards).ToArray();

        /// <summary>背包栏位里的牌，按列从左到右。</summary>
        public IReadOnlyList<CardInstance> BagCards => bagSlots
            .OrderBy(slot => slot.Column)
            .Select(slot => slot.Card)
            .ToArray();

        /// <summary>战斗栏位里的牌，按列从左到右。</summary>
        public IReadOnlyList<CardInstance> BattleCards => battleSlots
            .OrderBy(slot => slot.Column)
            .Select(slot => slot.Card)
            .ToArray();

        /// <summary>背包栏位的占位（只含非空牌，按列排序）。</summary>
        public IReadOnlyList<CardSlot> BagSlots => bagSlots
            .OrderBy(slot => slot.Column)
            .ToArray();

        /// <summary>战斗栏位的占位（只含非空牌，按列排序）。</summary>
        public IReadOnlyList<CardSlot> BattleSlots => battleSlots
            .OrderBy(slot => slot.Column)
            .ToArray();

        public int OwnedWidth =>
            bagSlots.Sum(slot => slot.Card.Definition.SlotSize) +
            battleSlots.Sum(slot => slot.Card.Definition.SlotSize);

        public int BattleWidth => battleSlots.Sum(slot => slot.Card.Definition.SlotSize);

        /// <summary>背包这一排已占的宽度（不含战斗栏）。</summary>
        public int BagWidth => bagSlots.Sum(slot => slot.Card.Definition.SlotSize);

        public bool TryAddCard(CardInstance card)
        {
            return TryAddCardAt(card, -1);
        }

        /// <summary>
        /// 找到一张可以融合升级的同名牌：还没有升级过、而且自己手里确实有它
        /// （CJ-5.11）。战斗栏优先于背包，各自按列从左到右，结果稳定可复现。
        /// </summary>
        public CardInstance FindUpgradableCopy(string baseId)
        {
            if (string.IsNullOrEmpty(baseId))
            {
                return null;
            }

            foreach (CardSlot slot in battleSlots
                         .OrderBy(slot => slot.Column)
                         .Concat(bagSlots.OrderBy(slot => slot.Column)))
            {
                CardInstance card = slot.Card;
                if (card == null || !card.CanUpgrade)
                {
                    continue;
                }

                if (string.Equals(card.Definition.BaseId, baseId, StringComparison.Ordinal))
                {
                    return card;
                }
            }

            return null;
        }

        /// <summary>战斗栏这一排是否还有足够剩余宽度装下指定大小的卡牌。</summary>
        public bool CanFitInBattle(int battleCapacity, int requiredWidth)
        {
            if (requiredWidth <= 0)
            {
                return true;
            }

            if (battleCapacity <= 0 || requiredWidth > battleCapacity)
            {
                return false;
            }

            return BattleWidth + requiredWidth <= battleCapacity;
        }

        /// <summary>直接把新牌放进战斗栏（用于手牌与背包统一容器直购/直接获牌）。</summary>
        public bool TryAddToBattle(CardInstance card, int battleCapacity)
        {
            if (card == null)
            {
                throw new ArgumentNullException(nameof(card));
            }

            if (OwnedCards.Any(existing => existing.Uid == card.Uid) ||
                !CanFitInBattle(battleCapacity, card.Definition.SlotSize))
            {
                return false;
            }

            int target = CardSlotRules.FindFreeColumn(
                battleSlots,
                card.Definition.SlotSize,
                battleCapacity,
                preferredColumn: -1);
            if (target >= 0)
            {
                return TryPlace(battleSlots, card, target);
            }

            return TryRepackWithCard(battleSlots, battleCapacity, card, null);
        }

        /// <summary>把新牌放进背包：给了 <paramref name="column"/> 就放那里，否则最靠左的合法空位。</summary>
        public bool TryAddCardAt(CardInstance card, int column)
        {
            if (card == null)
            {
                throw new ArgumentNullException(nameof(card));
            }

            if (OwnedCards.Any(existing => existing.Uid == card.Uid) ||
                !LoadoutRules.FitsInBag(BagWidth, card.Definition.SlotSize))
            {
                return false;
            }

            int target = CardSlotRules.FindFreeColumn(
                bagSlots,
                card.Definition.SlotSize,
                LoadoutRules.BagCapacity,
                preferredColumn: column);
            if (target >= 0)
            {
                return TryPlace(bagSlots, card, target);
            }

            // R-ECO-006 的容量口径是背包总宽度。零散空格可能拼不出连续位置，
            // 此时按原顺序做最小位移重排，避免“还剩 5c 却收不下 2c 牌”。
            return TryRepackWithCard(bagSlots, LoadoutRules.BagCapacity, card, null);
        }

        public bool TryEquip(int cardUid, int battleCapacity)
        {
            return TryEquipAt(cardUid, battleCapacity, -1);
        }

        public bool TryEquipAt(int cardUid, int battleCapacity, int column)
        {
            CardInstance card = FindByUid(cardUid);
            if (card == null || IsEquipped(cardUid))
            {
                return false;
            }

            if (BattleWidth + card.Definition.SlotSize > battleCapacity)
            {
                return false;
            }

            int target = CardSlotRules.FindFreeColumn(
                battleSlots,
                card.Definition.SlotSize,
                battleCapacity,
                preferredColumn: column);
            if (target >= 0)
            {
                return TryMoveBetween(bagSlots, battleSlots, card, target);
            }

            // 升级扩槽（ShiftBattleColumns）或中途出售/拆牌会在战斗栏留下零散空格，
            // 自动装配（column < 0）遇到碎片化空位时紧凑重排后再装入。
            return column < 0 && TryRepackWithCard(battleSlots, battleCapacity, card, bagSlots);
        }

        /// <summary>
        /// 把牌摆到战斗栏位的 <paramref name="column"/> 列（从背包取出或在本行内移动）。
        /// 目标列空闲时直接落位；若行内总宽度足够但目标列被遮挡，则执行最小位移让位（Nudge）精准落入 <paramref name="column"/>。
        /// </summary>
        public bool TryMoveToBattle(int cardUid, int battleCapacity, int column)
        {
            CardInstance card = FindByUid(cardUid);
            if (card == null)
            {
                return false;
            }

            int slotSize = card.Definition.SlotSize;
            bool alreadyEquipped = IsEquipped(cardUid);
            int widthWithout = BattleWidth - (alreadyEquipped ? slotSize : 0);
            if (widthWithout + slotSize > battleCapacity)
            {
                return false;
            }

            if (column >= 0 && column + slotSize <= battleCapacity)
            {
                if (!CardSlotRules.Overlaps(battleSlots, column, slotSize, cardUid))
                {
                    return TryMoveBetween(bagSlots, battleSlots, card, column);
                }

                if (CardSlotRules.TrySolveNudge(
                        battleSlots,
                        cardUid,
                        slotSize,
                        column,
                        battleCapacity,
                        out List<CardSlot> nudged))
                {
                    return ApplyNudgedMove(bagSlots, battleSlots, card, column, nudged);
                }
            }

            int target = CardSlotRules.FindFreeColumn(
                battleSlots,
                slotSize,
                battleCapacity,
                ignoreUid: cardUid,
                preferredColumn: column);
            if (target < 0)
            {
                return false;
            }

            return TryMoveBetween(bagSlots, battleSlots, card, target);
        }

        /// <summary>把牌摆回背包栏位的 <paramref name="column"/> 列（总宽度足够且目标列被占时支持最小位移让位）。</summary>
        public bool TryMoveToBag(int cardUid, int column)
        {
            CardInstance card = FindByUid(cardUid);
            if (card == null)
            {
                return false;
            }

            int slotSize = card.Definition.SlotSize;
            bool alreadyInBag = !IsEquipped(cardUid);
            int widthWithout = BagWidth - (alreadyInBag ? slotSize : 0);
            if (widthWithout + slotSize > LoadoutRules.BagCapacity)
            {
                return false;
            }

            if (column >= 0 && column + slotSize <= LoadoutRules.BagCapacity)
            {
                if (!CardSlotRules.Overlaps(bagSlots, column, slotSize, cardUid))
                {
                    return TryMoveBetween(battleSlots, bagSlots, card, column);
                }

                if (CardSlotRules.TrySolveNudge(
                        bagSlots,
                        cardUid,
                        slotSize,
                        column,
                        LoadoutRules.BagCapacity,
                        out List<CardSlot> nudged))
                {
                    return ApplyNudgedMove(battleSlots, bagSlots, card, column, nudged);
                }
            }

            int target = CardSlotRules.FindFreeColumn(
                bagSlots,
                slotSize,
                LoadoutRules.BagCapacity,
                ignoreUid: cardUid,
                preferredColumn: column);
            if (target < 0)
            {
                return false;
            }

            return TryMoveBetween(battleSlots, bagSlots, card, target);
        }

        private bool ApplyNudgedMove(
            List<CardSlot> otherRow,
            List<CardSlot> destRow,
            CardInstance card,
            int targetColumn,
            List<CardSlot> nudgedOthers)
        {
            Remove(otherRow, card.Uid);
            destRow.Clear();
            if (nudgedOthers != null)
            {
                for (int index = 0; index < nudgedOthers.Count; index++)
                {
                    destRow.Add(nudgedOthers[index]);
                }
            }

            destRow.Add(new CardSlot(targetColumn, card));
            return true;
        }

        /// <summary>两张或同总宽/含空位区间的卡牌互换位置（如 2c ↔ 1c+空 / 1c+1c、3c ↔ 1c/2c/1c+2c/1c+1c+1c）。</summary>
        public bool TrySwapCards(int firstCardUid, int secondCardUid, int battleCapacity, int targetColumn = -1)
        {
            return TrySwapWithCards(firstCardUid, new[] { secondCardUid }, battleCapacity, targetColumn);
        }

        /// <summary>
        /// 将 <paramref name="cardUid"/>（宽 K 格）落位到目标行的 <paramref name="targetColumn"/> 起的 K 格区间，
        /// 并将该区间内被完整覆盖的 1~N 张目标牌按相对位置放入 <paramref name="cardUid"/> 空出的 K 格中，
        /// 严格保持其余牌位与原有空位不变（支持 2c↔1c+空、2c↔1c+1c、3c↔1c/2c/1c+1c/1c+2c/1c+1c+1c 等同排及跨排叠换）。
        /// </summary>
        public bool TrySwapWithCards(
            int cardUid,
            IReadOnlyList<int> targetCardUids,
            int battleCapacity,
            int targetColumn = -1,
            int displacedTargetColumn = -1)
        {
            if (targetCardUids == null || targetCardUids.Count == 0)
            {
                return false;
            }

            if (!TryLocateSlot(cardUid, out List<CardSlot> sourceList, out int sourceIndex))
            {
                return false;
            }

            CardSlot sourceSlot = sourceList[sourceIndex];
            if (sourceSlot.Card == null)
            {
                return false;
            }

            int neededSize = sourceSlot.Card.Definition.SlotSize;
            List<CardSlot> targetList = null;
            List<CardSlot> resolvedTargets = new List<CardSlot>(targetCardUids.Count);
            HashSet<int> seenTargetUids = new HashSet<int>();
            int totalTargetWidth = 0;

            for (int index = 0; index < targetCardUids.Count; index++)
            {
                int targetUid = targetCardUids[index];
                if (targetUid == cardUid || !seenTargetUids.Add(targetUid))
                {
                    return false;
                }

                if (!TryLocateSlot(targetUid, out List<CardSlot> foundList, out int foundIndex))
                {
                    return false;
                }

                CardSlot foundSlot = foundList[foundIndex];
                if (foundSlot.Card == null)
                {
                    return false;
                }

                if (targetList == null)
                {
                    targetList = foundList;
                }
                else if (!ReferenceEquals(targetList, foundList))
                {
                    return false;
                }

                totalTargetWidth += foundSlot.Card.Definition.SlotSize;
                resolvedTargets.Add(foundSlot);
            }

            if (targetList == null || totalTargetWidth <= 0 || totalTargetWidth > neededSize)
            {
                return false;
            }

            resolvedTargets.Sort((leftSlot, rightSlot) => leftSlot.Column.CompareTo(rightSlot.Column));
            int minTargetColumn = resolvedTargets[0].Column;
            int maxTargetRight = resolvedTargets[resolvedTargets.Count - 1].RightColumn;
            bool explicitDisplacedPlacement = displacedTargetColumn >= 0;
            bool packDisplacedTargets =
                explicitDisplacedPlacement &&
                (maxTargetRight - minTargetColumn + 1 > neededSize);
            if (!explicitDisplacedPlacement &&
                maxTargetRight - minTargetColumn + 1 > neededSize)
            {
                // 隐式相对位置换位时目标跨度不可超出主卡宽度；显式落位且总宽 <= 主卡宽度时允许紧凑装入空出区间
                return false;
            }

            int sourceCapacity = ReferenceEquals(sourceList, battleSlots)
                ? battleCapacity
                : LoadoutRules.BagCapacity;
            int targetCapacity = ReferenceEquals(targetList, battleSlots)
                ? battleCapacity
                : LoadoutRules.BagCapacity;

            int resolvedTargetColumn = targetColumn >= 0 ? targetColumn : minTargetColumn;
            int targetRight = resolvedTargetColumn + neededSize - 1;
            if (!explicitDisplacedPlacement &&
                (resolvedTargetColumn > minTargetColumn || maxTargetRight > targetRight))
            {
                return false;
            }

            if (sourceSlot.Column < 0 || sourceSlot.Column + neededSize > sourceCapacity ||
                resolvedTargetColumn < 0 || resolvedTargetColumn + neededSize > targetCapacity)
            {
                return false;
            }

            bool sameRow = ReferenceEquals(sourceList, targetList);
            if (!sameRow)
            {
                int targetUsedWidth = targetList.Sum(slot => slot.Card != null ? slot.Card.Definition.SlotSize : 0);
                if (targetUsedWidth - totalTargetWidth + neededSize > targetCapacity)
                {
                    return false;
                }

                int sourceUsedWidth = sourceList.Sum(slot => slot.Card != null ? slot.Card.Definition.SlotSize : 0);
                if (sourceUsedWidth - neededSize + totalTargetWidth > sourceCapacity)
                {
                    return false;
                }
            }

            // 目标区间内不能与未列入 targetCardUids 的其他卡牌冲突
            for (int index = 0; index < targetList.Count; index++)
            {
                CardSlot existing = targetList[index];
                if (existing.Card == null ||
                    seenTargetUids.Contains(existing.Card.Uid) ||
                    (sameRow && existing.Card.Uid == cardUid))
                {
                    continue;
                }

                if (existing.Column <= targetRight && existing.RightColumn >= resolvedTargetColumn)
                {
                    return false;
                }
            }

            int sourceCol = sourceSlot.Column;
            int sourceRight = sourceSlot.RightColumn;
            bool intervalsOverlap = !explicitDisplacedPlacement && sameRow && sourceCol <= targetRight && resolvedTargetColumn <= sourceRight;
            if (intervalsOverlap && resolvedTargetColumn == sourceCol)
            {
                return false;
            }

            int[] destinationColumns = new int[resolvedTargets.Count];
            int nextPackedCol = displacedTargetColumn;
            for (int index = 0; index < resolvedTargets.Count; index++)
            {
                CardSlot targetSlot = resolvedTargets[index];
                int destCol;
                if (explicitDisplacedPlacement)
                {
                    if (packDisplacedTargets)
                    {
                        destCol = nextPackedCol;
                        nextPackedCol += targetSlot.Card.Definition.SlotSize;
                    }
                    else
                    {
                        int offset = targetSlot.Column - minTargetColumn;
                        destCol = displacedTargetColumn + offset;
                    }
                }
                else if (!intervalsOverlap)
                {
                    // 按目标牌在主卡 K 格落点区间内的原相对位置，放入主卡空出的 K 格中，其余空位原样保留
                    int offset = targetSlot.Column - resolvedTargetColumn;
                    destCol = sourceCol + offset;
                }
                else if (resolvedTargetColumn > sourceCol)
                {
                    // 同排右移滑动重叠：主卡空出左侧 [sourceCol, resolvedTargetColumn - 1]，新覆盖右侧 [sourceRight + 1, targetRight]
                    int newlyCoveredStart = sourceRight + 1;
                    int offset = targetSlot.Column - newlyCoveredStart;
                    destCol = sourceCol + offset;
                    if (offset < 0 || destCol + targetSlot.Card.Definition.SlotSize > resolvedTargetColumn)
                    {
                        return false;
                    }
                }
                else
                {
                    // 同排左移滑动重叠：主卡空出右侧 [targetRight + 1, sourceRight]，新覆盖左侧 [resolvedTargetColumn, sourceCol - 1]
                    int offset = targetSlot.Column - resolvedTargetColumn;
                    destCol = (targetRight + 1) + offset;
                    if (offset < 0 || destCol + targetSlot.Card.Definition.SlotSize - 1 > sourceRight)
                    {
                        return false;
                    }
                }

                int destRight = destCol + targetSlot.Card.Definition.SlotSize - 1;
                if (destCol < 0 || destRight >= sourceCapacity)
                {
                    return false;
                }

                if (explicitDisplacedPlacement)
                {
                    if (sameRow && destCol <= targetRight && destRight >= resolvedTargetColumn)
                    {
                        return false;
                    }

                    for (int otherIndex = 0; otherIndex < sourceList.Count; otherIndex++)
                    {
                        CardSlot existing = sourceList[otherIndex];
                        if (existing.Card == null ||
                            existing.Card.Uid == cardUid ||
                            (sameRow && seenTargetUids.Contains(existing.Card.Uid)))
                        {
                            continue;
                        }

                        if (existing.Column <= destRight && existing.RightColumn >= destCol)
                        {
                            return false;
                        }
                    }
                }

                destinationColumns[index] = destCol;
            }

            Remove(sourceList, cardUid);
            for (int index = 0; index < resolvedTargets.Count; index++)
            {
                Remove(targetList, resolvedTargets[index].Card.Uid);
            }

            targetList.Add(new CardSlot(resolvedTargetColumn, sourceSlot.Card));
            for (int index = 0; index < resolvedTargets.Count; index++)
            {
                sourceList.Add(new CardSlot(destinationColumns[index], resolvedTargets[index].Card));
            }

            return true;
        }

        internal void ShiftBattleColumns(int delta)
        {
            if (delta <= 0 || battleSlots.Count == 0)
            {
                return;
            }

            for (int index = 0; index < battleSlots.Count; index++)
            {
                CardSlot slot = battleSlots[index];
                if (slot.Card != null)
                {
                    battleSlots[index] = new CardSlot(slot.Column + delta, slot.Card);
                }
            }
        }

        public bool TryUnequip(int cardUid)
        {
            CardInstance card = FindByUid(cardUid);
            if (card == null || !IsEquipped(cardUid))
            {
                return false;
            }

            if (!LoadoutRules.FitsInBag(BagWidth, card.Definition.SlotSize))
            {
                return false;
            }

            int target = CardSlotRules.FindFreeColumn(
                bagSlots,
                card.Definition.SlotSize,
                LoadoutRules.BagCapacity,
                ignoreUid: cardUid);
            if (target >= 0)
            {
                return TryMoveBetween(battleSlots, bagSlots, card, target);
            }

            // 背包剩余总宽度足够但空位碎片化时紧凑重排后再卸下，避免“空 5c 却卸不下 2c/3c 牌”。
            return TryRepackWithCard(bagSlots, LoadoutRules.BagCapacity, card, battleSlots);
        }

        public bool TryRemove(int cardUid, out CardInstance removed)
        {
            removed = FindByUid(cardUid);
            if (removed == null)
            {
                return false;
            }

            Remove(bagSlots, cardUid);
            Remove(battleSlots, cardUid);
            return true;
        }

        /// <summary>只允许把背包里的牌永久转化为事件牌。</summary>
        public bool TryTransformBagCard(int cardUid, CardDefinition definition)
        {
            CardSlot? slot = Find(bagSlots, cardUid);
            if (!slot.HasValue || slot.Value.Card == null)
            {
                return false;
            }

            slot.Value.Card.TransformTo(definition);
            return true;
        }

        public CardInstance FindByUid(int cardUid)
        {
            CardSlot? bag = Find(bagSlots, cardUid);
            if (bag.HasValue)
            {
                return bag.Value.Card;
            }

            CardSlot? battle = Find(battleSlots, cardUid);
            return battle?.Card;
        }

        /// <summary>牌当前所在的栏位列号，不在任何栏位时返回 -1。</summary>
        public int ColumnOf(int cardUid)
        {
            CardSlot? bag = Find(bagSlots, cardUid);
            if (bag.HasValue)
            {
                return bag.Value.Column;
            }

            CardSlot? battle = Find(battleSlots, cardUid);
            return battle?.Column ?? -1;
        }

        public bool IsEquipped(int cardUid)
        {
            return Find(battleSlots, cardUid).HasValue;
        }

        public ulong AddToHash(ulong hash)
        {
            foreach (CardSlot slot in bagSlots.OrderBy(slot => slot.Column))
            {
                hash = StableHash.Add(hash, slot.Card.Uid);
                hash = StableHash.Add(hash, slot.Card.Definition.Id);
                hash = StableHash.Add(hash, 0);
                hash = StableHash.Add(hash, slot.Column);
                hash = AddCardGrowth(hash, slot.Card);
            }

            foreach (CardSlot slot in battleSlots.OrderBy(slot => slot.Column))
            {
                hash = StableHash.Add(hash, slot.Card.Uid);
                hash = StableHash.Add(hash, slot.Card.Definition.Id);
                hash = StableHash.Add(hash, 1);
                hash = StableHash.Add(hash, slot.Column);
                hash = AddCardGrowth(hash, slot.Card);
            }

            return hash;
        }

        private static ulong AddCardGrowth(ulong hash, CardInstance card)
        {
            hash = StableHash.Add(hash, card.ValueBonus);
            hash = StableHash.Add(hash, card.PermanentDiceModifier);
            hash = StableHash.Add(hash, card.PermanentDiceCountBonus);
            hash = StableHash.Add(hash, card.PermanentHealingModifier);
            return hash;
        }

        private static bool TryPlace(List<CardSlot> slots, CardInstance card, int column)
        {
            if (card == null || column < 0 ||
                CardSlotRules.Overlaps(slots, column, card.Definition.SlotSize, card.Uid))
            {
                return false;
            }

            Remove(slots, card.Uid);
            slots.Add(new CardSlot(column, card));
            return true;
        }

        private bool TryRepackWithCard(
            List<CardSlot> targetSlots,
            int capacity,
            CardInstance card,
            List<CardSlot> removeFrom)
        {
            List<CardSlot> existing = targetSlots
                .OrderBy(slot => slot.Column)
                .ToList();
            int usedWidth = existing.Sum(slot => slot.Card.Definition.SlotSize);
            if (usedWidth + card.Definition.SlotSize > capacity)
            {
                return false;
            }

            int bestInsertion = -1;
            int bestMovement = int.MaxValue;
            int bestNewColumn = int.MaxValue;
            for (int insertion = 0; insertion <= existing.Count; insertion++)
            {
                int column = 0;
                int existingIndex = 0;
                int movement = 0;
                int newColumn = -1;
                bool valid = true;

                for (int order = 0; order <= existing.Count; order++)
                {
                    if (order == insertion)
                    {
                        newColumn = column;
                        column += card.Definition.SlotSize;
                    }
                    else
                    {
                        CardSlot slot = existing[existingIndex++];
                        movement += Math.Abs(slot.Column - column);
                        column += slot.Card.Definition.SlotSize;
                    }

                    if (column > capacity)
                    {
                        valid = false;
                        break;
                    }
                }

                if (valid &&
                    (movement < bestMovement ||
                     (movement == bestMovement && newColumn < bestNewColumn)))
                {
                    bestInsertion = insertion;
                    bestMovement = movement;
                    bestNewColumn = newColumn;
                }
            }

            if (bestInsertion < 0)
            {
                return false;
            }

            List<CardInstance> ordered = existing
                .Select(slot => slot.Card)
                .ToList();
            ordered.Insert(bestInsertion, card);

            if (removeFrom != null)
            {
                Remove(removeFrom, card.Uid);
            }

            targetSlots.Clear();
            int packedColumn = 0;
            foreach (CardInstance packed in ordered)
            {
                targetSlots.Add(new CardSlot(packedColumn, packed));
                packedColumn += packed.Definition.SlotSize;
            }

            return true;
        }

        private static bool TryMoveBetween(
            List<CardSlot> from,
            List<CardSlot> to,
            CardInstance card,
            int column)
        {
            if (card == null || column < 0 ||
                CardSlotRules.Overlaps(to, column, card.Definition.SlotSize, card.Uid))
            {
                return false;
            }

            Remove(from, card.Uid);
            Remove(to, card.Uid);
            to.Add(new CardSlot(column, card));
            return true;
        }

        private static void Remove(List<CardSlot> slots, int cardUid)
        {
            slots.RemoveAll(slot => slot.Card != null && slot.Card.Uid == cardUid);
        }

        private bool TryLocateSlot(int cardUid, out List<CardSlot> ownerList, out int slotIndex)
        {
            for (int index = 0; index < bagSlots.Count; index++)
            {
                if (bagSlots[index].Card != null && bagSlots[index].Card.Uid == cardUid)
                {
                    ownerList = bagSlots;
                    slotIndex = index;
                    return true;
                }
            }

            for (int index = 0; index < battleSlots.Count; index++)
            {
                if (battleSlots[index].Card != null && battleSlots[index].Card.Uid == cardUid)
                {
                    ownerList = battleSlots;
                    slotIndex = index;
                    return true;
                }
            }

            ownerList = null;
            slotIndex = -1;
            return false;
        }

        private static CardSlot? Find(List<CardSlot> slots, int cardUid)
        {
            foreach (CardSlot slot in slots)
            {
                if (slot.Card != null && slot.Card.Uid == cardUid)
                {
                    return slot;
                }
            }

            return null;
        }

        internal void RestoreSlot(bool inBattle, int column, CardInstance card)
        {
            if (card == null)
            {
                throw new ArgumentNullException(nameof(card));
            }

            if (column < 0)
            {
                throw new ArgumentOutOfRangeException(nameof(column));
            }

            List<CardSlot> target = inBattle ? battleSlots : bagSlots;
            target.Add(new CardSlot(column, card));
        }
    }
}
