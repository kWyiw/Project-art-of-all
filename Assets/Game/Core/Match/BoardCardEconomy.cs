using System;
using System.Collections.Generic;
using System.Linq;
using ProjectArtOfAll.Core.Cards;

namespace ProjectArtOfAll.Core.Match
{
    /// <summary>
    /// 棋盘层的卡牌经济被动（设计稿里写在「战斗外成长」那些行）。
    ///
    /// 战斗内的被动是 <see cref="Cards.PassiveDefinition"/> 数据，由 CombatSimulation 跑；
    /// 棋盘层没有事件总线可以挂，所以这一层按基础牌 id 结算，集中在这一个类里，
    /// 方便以后整体搬成数据（对照表见 规则书/卡牌实现核对表.md）。
    /// </summary>
    internal static class BoardCardEconomy
    {
        public const string ShredderId = "id001";
        public const string SnowPurifierId = "id020";
        public const string RecyclerId = "id019";
        public const string FreshWaterId = "id021";
        public const string DorayakiId = "id027";
        public const string FortuneCookieId = "id028";
        public const string GoldenChariotId = "id034";
        public const string SixSixStreakId = "id035";
        public const string ValuePlaceholder7Id = "id036";
        public const string DamageCompanionId = "id041";
        public const string LuckyDieId = "id057";
        public const string NewLuckyDieId = "id076";
        public const string ProductionLineId = "id059";
        public const string BlackMarketId = "id060";
        public const string PointsCardId = "id061";
        public const string MemberCardId = "id062";
        public const string PiggyBankId = "id063";
        public const string LooseChangeId = "id064";
        public const string SavingsFundId = "id066";
        public const string EventStopperId = "id071";
        public const string RollChargeId = "id072";
        public const string FreeStopId = "id073";

        /// <summary>出售这张牌时，给「最左侧的某类牌」加多少永久修正（升级版翻倍）。</summary>
        public static int SaleBuffAmount(CardDefinition sold)
        {
            if (sold == null)
            {
                return 0;
            }

            switch (sold.BaseId)
            {
                case FortuneCookieId:
                case FreshWaterId:
                    return sold.IsUpgraded ? 2 : 1;
                default:
                    return 0;
            }
        }

        /// <summary>
        /// 回收站：战斗栏里放着回收站时，出售的废料按大小多卖 1/2/3 碎片；
        /// 升级版回收站翻倍（设计稿「升级版回收站对废料牌的价值加成翻倍」）。
        /// </summary>
        public static int RecyclerBonus(MatchPlayerState player, CardInstance card)
        {
            if (player == null || card == null || !card.Definition.HasTag(CardTag.Waste))
            {
                return 0;
            }

            int bonus = 0;
            foreach (CardInstance owned in player.OwnedCards)
            {
                if (!string.Equals(owned.Definition.BaseId, RecyclerId, StringComparison.Ordinal))
                {
                    continue;
                }

                int perSize = owned.IsUpgraded ? 2 : 1;
                bonus += Math.Max(1, card.Definition.SlotSize) * perSize;
            }

            return bonus;
        }

        /// <summary>出售时的实际成交价：牌面价值 + 回收站加成 + 事件牌出售加价（神秘饮料 +6）。</summary>
        public static int SaleValue(MatchPlayerState player, CardInstance card)
        {
            if (card == null)
            {
                return 0;
            }

            int eventSaleBonus = string.Equals(
                    card.Definition.BaseId,
                    "id051",
                    StringComparison.Ordinal)
                ? 6
                : 0;
            return card.Value + RecyclerBonus(player, card) + eventSaleBonus;
        }

        public static int EffectiveValue(MatchPlayerState player, CardInstance card)
        {
            return card == null ? 0 : card.Value + RecyclerBonus(player, card);
        }

        /// <summary>出售结算后的成长：幸运饼干 / 淡水 / 黄金战车。</summary>
        public static void OnCardSold(MatchPlayerState seller, CardInstance sold)
        {
            if (seller == null || sold == null)
            {
                return;
            }

            string baseId = sold.Definition.BaseId;
            if (string.Equals(baseId, FortuneCookieId, StringComparison.Ordinal))
            {
                BuffLeftmost(
                    seller,
                    definition => definition.HasTag(CardTag.Food),
                    SaleBuffAmount(sold.Definition),
                    healingOnly: false);
            }
            else if (string.Equals(baseId, FreshWaterId, StringComparison.Ordinal))
            {
                BuffLeftmost(
                    seller,
                    definition => definition.ActiveEffects.Any(
                        effect => effect.Operation == EffectOp.Heal),
                    SaleBuffAmount(sold.Definition),
                    healingOnly: true);
            }
            else if (string.Equals(baseId, GoldenChariotId, StringComparison.Ordinal))
            {
                // 黄金战车自己被卖掉就不再成长；这一条留给别的牌。
            }

            int nextRollFlatBonus = OnCardSoldRollFlatBonus(sold.Definition);
            if (nextRollFlatBonus > 0)
            {
                seller.AddPendingNextNonCombatRollFlatBonus(nextRollFlatBonus);
            }

            foreach (CardInstance owned in seller.OwnedCards)
            {
                if (ReferenceEquals(owned, sold))
                {
                    continue;
                }

                string ownedBaseId = owned.Definition.BaseId;
                if (string.Equals(ownedBaseId, GoldenChariotId, StringComparison.Ordinal) ||
                    string.Equals(ownedBaseId, SavingsFundId, StringComparison.Ordinal))
                {
                    owned.ModifyValue(1);
                }
            }
        }

        /// <summary>新藏品 luckydie：出售后下 1 次战斗外掷骰获得 +5 修正。</summary>
        public static int OnCardSoldRollFlatBonus(CardDefinition sold)
        {
            if (sold != null &&
                string.Equals(sold.BaseId, NewLuckyDieId, StringComparison.Ordinal))
            {
                return 5;
            }

            return 0;
        }

        /// <summary>好运骰：战斗外掷骰总修正（含背包与战斗栏）。</summary>
        public static int NonCombatRollModifier(MatchPlayerState player)
        {
            if (player == null)
            {
                return 0;
            }

            int total = 0;
            foreach (CardInstance owned in player.OwnedCards)
            {
                if (string.Equals(owned.Definition.BaseId, LuckyDieId, StringComparison.Ordinal))
                {
                    total += owned.IsUpgraded ? 2 : 1;
                }
            }

            return total;
        }

        /// <summary>占位符A1：是否拥有可在事件地块主动停下的藏品。</summary>
        public static bool CanStopAtEvent(MatchPlayerState player)
        {
            if (player == null)
            {
                return false;
            }

            foreach (CardInstance owned in player.OwnedCards)
            {
                if (string.Equals(owned.Definition.BaseId, EventStopperId, StringComparison.Ordinal))
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>占位符A1：每次停在事件地块获得的碎片（基础 4 碎片 / 升级 6 碎片，多张叠加）。</summary>
        public static int EventStopShards(MatchPlayerState player)
        {
            if (player == null)
            {
                return 0;
            }

            int total = 0;
            foreach (CardInstance owned in player.OwnedCards)
            {
                if (string.Equals(owned.Definition.BaseId, EventStopperId, StringComparison.Ordinal))
                {
                    total += owned.IsUpgraded ? 6 : 4;
                }
            }

            return total;
        }

        /// <summary>占位符A3：行动掷骰大于 3（升级版大于 2）时可选择在经过的任何地块停下。</summary>
        public static bool CanStopAnywhere(MatchPlayerState player, int movementRoll)
        {
            if (player == null)
            {
                return false;
            }

            foreach (CardInstance owned in player.OwnedCards)
            {
                if (!string.Equals(owned.Definition.BaseId, FreeStopId, StringComparison.Ordinal))
                {
                    continue;
                }

                int threshold = owned.IsUpgraded ? 2 : 3;
                if (movementRoll > threshold)
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>生产线：回合开始随机生成 1c 牌及对应的价值加成列表。</summary>
        public static List<int> ProductionLineGrants(MatchPlayerState player)
        {
            List<int> bonuses = new List<int>();
            if (player == null)
            {
                return bonuses;
            }

            foreach (CardInstance owned in player.OwnedCards)
            {
                if (string.Equals(
                        owned.Definition.BaseId,
                        ProductionLineId,
                        StringComparison.Ordinal))
                {
                    bonuses.Add(owned.IsUpgraded ? 2 : 1);
                }
            }

            return bonuses;
        }

        /// <summary>会员卡：每张会员卡/会员卡+提供的商店单品折扣额。</summary>
        public static List<int> ShopDiscounts(MatchPlayerState player)
        {
            List<int> discounts = new List<int>();
            if (player == null)
            {
                return discounts;
            }

            foreach (CardInstance owned in player.OwnedCards)
            {
                if (string.Equals(owned.Definition.BaseId, MemberCardId, StringComparison.Ordinal))
                {
                    discounts.Add(owned.IsUpgraded ? 3 : 2);
                }
            }

            return discounts;
        }

        /// <summary>积分卡：在商店每次消费碎片后，已拥有的积分卡价值 +1/+2。</summary>
        public static void OnShopSpent(
            MatchPlayerState player,
            int spentShards,
            int excludeCardUid = -1)
        {
            if (player == null || spentShards <= 0)
            {
                return;
            }

            foreach (CardInstance owned in player.OwnedCards)
            {
                if (owned.Uid == excludeCardUid)
                {
                    continue;
                }

                if (string.Equals(owned.Definition.BaseId, PointsCardId, StringComparison.Ordinal))
                {
                    owned.ModifyValue(owned.IsUpgraded ? 2 : 1);
                }
            }
        }

        /// <summary>百万英镑：统计玩家持有的全部珍宝（含战斗栏与背包）当前价值之和。</summary>
        public static int OwnedTotalCardValue(MatchPlayerState player)
        {
            if (player == null)
            {
                return 0;
            }

            int total = 0;
            foreach (CardInstance owned in player.OwnedCards)
            {
                total += EffectiveValue(player, owned);
            }

            return total;
        }

        /// <summary>统计背包中拥有指定标签的牌数量（氪金游戏机减冷却等）。</summary>
        public static int BagTagCount(MatchPlayerState player, CardTag tag)
        {
            if (player == null)
            {
                return 0;
            }

            int count = 0;
            foreach (CardSlot slot in player.BagSlots)
            {
                if (slot.Card != null &&
                    (tag == CardTag.None || slot.Card.Definition.HasTag(tag)))
                {
                    count++;
                }
            }

            return count;
        }

        public static int CountCards(MatchPlayerState player, string baseId)
        {
            if (player == null || string.IsNullOrEmpty(baseId))
            {
                return 0;
            }

            return player.OwnedCards.Count(card =>
                string.Equals(card.Definition.BaseId, baseId, StringComparison.Ordinal));
        }

        public static CardInstance LeftmostBagCard(MatchPlayerState player, int excludeUid = -1)
        {
            if (player == null)
            {
                return null;
            }

            foreach (CardSlot slot in player.BagSlots)
            {
                if (slot.Card != null && slot.Card.Uid != excludeUid)
                {
                    return slot.Card;
                }
            }

            return null;
        }

        /// <summary>
        /// 该玩家回合结束：铜锣烧 / 占位符1成长；每张雪水净化器各产出一张淡水。
        /// 这些是棋盘层被动，放在背包里也生效。
        /// </summary>
        public static List<CardDefinition> OnTurnEnded(MatchPlayerState player)
        {
            List<CardDefinition> produced = new List<CardDefinition>();
            if (player == null)
            {
                return produced;
            }

            foreach (CardInstance owned in player.OwnedCards)
            {
                if (string.Equals(
                        owned.Definition.BaseId,
                        DamageCompanionId,
                        StringComparison.Ordinal))
                {
                    owned.PermanentDiceModifier += 1;
                }

                if (string.Equals(owned.Definition.BaseId, DorayakiId, StringComparison.Ordinal))
                {
                    owned.ModifyValue(1);
                }
            }

            int purifierCount = player.OwnedCards.Count(
                card => string.Equals(
                    card.Definition.BaseId,
                    SnowPurifierId,
                    StringComparison.Ordinal));
            CardDefinition freshWater = CardDatabase.Instance.Get(FreshWaterId);
            for (int index = 0; index < purifierCount; index++)
            {
                produced.Add(freshWater);
            }

            return produced;
        }

        /// <summary>六六大顺：该玩家自己的移动骰子掷出 6 时，每张六六大顺价值 +2。</summary>
        public static void OnDiceRolled(
            MatchPlayerState player,
            int roll)
        {
            if (player == null || roll != 6)
            {
                return;
            }

            foreach (CardInstance owned in player.OwnedCards)
            {
                if (string.Equals(
                        owned.Definition.BaseId,
                        SixSixStreakId,
                        StringComparison.Ordinal))
                {
                    owned.ModifyValue(2);
                }
            }
        }

        /// <summary>占位符7：每次真正停在奖励地块，每张占位符7价值 +1。</summary>
        public static void OnRewardStopped(MatchPlayerState player)
        {
            if (player == null)
            {
                return;
            }

            foreach (CardInstance owned in player.OwnedCards)
            {
                if (string.Equals(
                        owned.Definition.BaseId,
                        ValuePlaceholder7Id,
                        StringComparison.Ordinal))
                {
                    owned.ModifyValue(1);
                }
            }
        }

        /// <summary>
        /// 战斗开始：每张在场的粉碎机吃掉背包最左侧的一张废料，并给自己永久 +1 颗骰子。
        /// 返回被吃掉的牌，交给 MatchController 发事件。
        /// </summary>
        public static List<CardInstance> PrepareBattleDice(MatchPlayerState player)
        {
            List<CardInstance> consumed = new List<CardInstance>();
            if (player == null)
            {
                return consumed;
            }

            foreach (CardInstance shredder in player.BattleCards)
            {
                if (!string.Equals(
                        shredder.Definition.BaseId,
                        ShredderId,
                        StringComparison.Ordinal))
                {
                    continue;
                }

                if (shredder.PermanentDiceCountBonus >= CardInstance.MaxPermanentDiceCountBonus)
                {
                    continue;
                }

                CardSlot? leftmost = Leftmost(player, CardTag.Waste, includeBattle: false);
                if (leftmost == null)
                {
                    continue;
                }

                if (player.TryConsumeCard(leftmost.Value.Card.Uid, out CardInstance removed))
                {
                    shredder.PermanentDiceCountBonus += 1;
                    consumed.Add(removed);
                }
            }

            return consumed;
        }

        private static void BuffLeftmost(
            MatchPlayerState player,
            Predicate<CardDefinition> match,
            int amount,
            bool healingOnly)
        {
            if (amount <= 0)
            {
                return;
            }

            CardSlot? target = LeftmostCardSlot(player, match);
            if (target == null)
            {
                return;
            }

            if (healingOnly)
            {
                target.Value.Card.PermanentHealingModifier += amount;
            }
            else
            {
                target.Value.Card.PermanentDiceModifier += amount;
            }
        }

        private static CardSlot? LeftmostCardSlot(
            MatchPlayerState player,
            Predicate<CardDefinition> match)
        {
            foreach (CardInstance card in player.BattleCards)
            {
                if (match(card.Definition))
                {
                    return new CardSlot(player.ColumnOf(card.Uid), card);
                }
            }

            foreach (CardSlot slot in player.BagSlots)
            {
                if (slot.Card != null && match(slot.Card.Definition))
                {
                    return slot;
                }
            }

            return null;
        }

        private static CardSlot? Leftmost(
            MatchPlayerState player,
            CardTag tag,
            bool includeBattle)
        {
            if (includeBattle)
            {
                foreach (CardInstance card in player.BattleCards)
                {
                    if (card.Definition.HasTag(tag))
                    {
                        return new CardSlot(player.ColumnOf(card.Uid), card);
                    }
                }
            }

            foreach (CardSlot slot in player.BagSlots)
            {
                if (slot.Card != null && slot.Card.Definition.HasTag(tag))
                {
                    return slot;
                }
            }

            return null;
        }
    }
}
