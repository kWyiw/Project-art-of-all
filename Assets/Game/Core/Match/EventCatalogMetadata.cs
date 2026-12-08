using System;
using System.Collections.Generic;
using System.Linq;
using ProjectArtOfAll.Core.Cards;
using ProjectArtOfAll.Core.Util;

namespace ProjectArtOfAll.Core.Match
{
    [Flags]
    public enum EventStageFlags
    {
        None = 0,
        Stage1 = 1 << 0,
        Stage2 = 1 << 1,
        Stage3 = 1 << 2
    }

    public enum EventCategoryFilter
    {
        All = 0,
        Cards = 1,
        CombatBuff = 2,
        Movement = 3,
        ResourceTrade = 4
    }

    /// <summary>
    /// 事件图鉴共享元数据与筛选工具：提供阶段归属、效果分类、关联限定珍宝及选项摘要。
    /// </summary>
    public static class EventCatalogMetadata
    {
        public static IReadOnlyList<MatchEventDefinition> All => MatchEventCatalog.All;

        public static EventStageFlags StagesOf(MatchEventDefinition definition)
        {
            if (definition == null)
            {
                return EventStageFlags.None;
            }

            switch (definition.Kind)
            {
                case MatchEventKind.Expedition:
                case MatchEventKind.MysteryDrink:
                    return EventStageFlags.Stage1 | EventStageFlags.Stage2;
                case MatchEventKind.UnknownTrail:
                    return EventStageFlags.Stage1 | EventStageFlags.Stage2 | EventStageFlags.Stage3;
                case MatchEventKind.Raid:
                case MatchEventKind.HonorWall:
                case MatchEventKind.FreshStart:
                    return EventStageFlags.Stage2;
                case MatchEventKind.Biovirus:
                case MatchEventKind.ArtStudio:
                case MatchEventKind.HighStakes:
                    return EventStageFlags.Stage3;
                default:
                    return EventStageFlags.Stage1;
            }
        }

        public static int PrimaryStageNumber(MatchEventDefinition definition)
        {
            EventStageFlags stages = StagesOf(definition);
            if ((stages & EventStageFlags.Stage1) != 0) return 1;
            if ((stages & EventStageFlags.Stage2) != 0) return 2;
            if ((stages & EventStageFlags.Stage3) != 0) return 3;
            return 1;
        }

        public static string StageLabel(MatchEventDefinition definition)
        {
            EventStageFlags stages = StagesOf(definition);
            List<string> parts = new List<string>(3);
            if ((stages & EventStageFlags.Stage1) != 0) parts.Add("①");
            if ((stages & EventStageFlags.Stage2) != 0) parts.Add("②");
            if ((stages & EventStageFlags.Stage3) != 0) parts.Add("③");
            return parts.Count == 0 ? "未分组" : "阶段 " + string.Join(" / ", parts);
        }

        public static string CategoryLabel(EventCategoryFilter category)
        {
            switch (category)
            {
                case EventCategoryFilter.Cards:
                    return "获得珍宝";
                case EventCategoryFilter.CombatBuff:
                    return "战斗增益";
                case EventCategoryFilter.Movement:
                    return "地图传送";
                case EventCategoryFilter.ResourceTrade:
                    return "资源交换";
                default:
                    return "全部";
            }
        }

        public static bool MatchesCategory(MatchEventDefinition definition, EventCategoryFilter category)
        {
            if (definition == null || category == EventCategoryFilter.All)
            {
                return true;
            }

            for (int i = 0; i < definition.Options.Count; i++)
            {
                EventEffectType effect = definition.Options[i].Effect;
                switch (category)
                {
                    case EventCategoryFilter.Cards:
                        if (effect == EventEffectType.RandomCards ||
                            effect == EventEffectType.GainCard ||
                            effect == EventEffectType.GainSpecificCards ||
                            effect == EventEffectType.KillTime ||
                            effect == EventEffectType.ModifyAllCardsValue ||
                            effect == EventEffectType.ModifyLeftmostBagCardValue ||
                            effect == EventEffectType.UpgradeRandomCards ||
                            effect == EventEffectType.UpgradeLeftmostBagCard ||
                            effect == EventEffectType.UpgradeAllCards)
                        {
                            return true;
                        }
                        break;
                    case EventCategoryFilter.CombatBuff:
                        if (effect == EventEffectType.BattleShield ||
                            effect == EventEffectType.BattlePower ||
                            effect == EventEffectType.KillTime)
                        {
                            return true;
                        }
                        break;
                    case EventCategoryFilter.Movement:
                        if (effect == EventEffectType.RandomTeleport ||
                            effect == EventEffectType.TeleportTarget)
                        {
                            return true;
                        }
                        break;
                    case EventCategoryFilter.ResourceTrade:
                        if (effect == EventEffectType.LoseWinGainShards ||
                            effect == EventEffectType.LoseShardsByLevel ||
                            effect == EventEffectType.HonorWallRoll ||
                            effect == EventEffectType.GainWins ||
                            effect == EventEffectType.BiovirusDiceLoss ||
                            effect == EventEffectType.HighStakesRoll)
                        {
                            return true;
                        }
                        break;
                }
            }

            return false;
        }

        public static IReadOnlyList<CardDefinition> LinkedCardsOf(MatchEventDefinition definition)
        {
            List<CardDefinition> cards = new List<CardDefinition>();
            if (definition == null)
            {
                return cards;
            }

            HashSet<string> seen = new HashSet<string>(StringComparer.Ordinal);
            for (int i = 0; i < definition.Options.Count; i++)
            {
                MatchEventOption opt = definition.Options[i];
                TryAddCard(opt.CardId, seen, cards);
                if (opt.CardIds != null)
                {
                    for (int j = 0; j < opt.CardIds.Count; j++)
                    {
                        TryAddCard(opt.CardIds[j], seen, cards);
                    }
                }
            }

            return cards;
        }

        public static bool HasEventLimitedCard(MatchEventDefinition definition)
        {
            return LinkedCardsOf(definition).Count > 0;
        }

        public static IReadOnlyList<MatchEventDefinition> Filter(
            int stageFilter = 0,
            EventCategoryFilter categoryFilter = EventCategoryFilter.All,
            bool? limitedCardFilter = null)
        {
            return All
                .Where(ev =>
                {
                    if (stageFilter <= 0) return true;
                    EventStageFlags stages = StagesOf(ev);
                    if (stageFilter == 1) return (stages & EventStageFlags.Stage1) != 0;
                    if (stageFilter == 2) return (stages & EventStageFlags.Stage2) != 0;
                    if (stageFilter == 3) return (stages & EventStageFlags.Stage3) != 0;
                    return true;
                })
                .Where(ev => MatchesCategory(ev, categoryFilter))
                .Where(ev => !limitedCardFilter.HasValue || HasEventLimitedCard(ev) == limitedCardFilter.Value)
                .OrderBy(ev => ev.Title, PinyinSort.Comparer)
                .ThenBy(ev => ev.Id, StringComparer.Ordinal)
                .ToArray();
        }

        public static string FormatOptionCost(MatchEventOption option)
        {
            if (option == null)
            {
                return "免费";
            }

            if (option.ShardCostPerLevel > 0)
            {
                return $"等级×{option.ShardCostPerLevel} 碎片";
            }

            if (option.WinsCost > 0)
            {
                return $"-{option.WinsCost} 胜场";
            }

            if (option.ShardCost > 0)
            {
                return $"{option.ShardCost} 碎片";
            }

            return "免费";
        }

        public static string FormatOptionEffect(MatchEventOption option)
        {
            if (option == null)
            {
                return string.Empty;
            }

            switch (option.Effect)
            {
                case EventEffectType.RandomCards:
                    return $"随机获得 {option.Count} 张 {option.SlotSize}c 珍宝";
                case EventEffectType.BattleShield:
                    return $"下 {option.Battles} 场战斗开始获得 {option.Amount}% 最大生命值护盾";
                case EventEffectType.BattlePower:
                    return $"下 {option.Battles} 场战斗伤害/格挡/恢复 +{option.Amount}，灼烧/中毒/再生 +{option.StatusAmount}";
                case EventEffectType.GainCard:
                    return $"获得事件限定珍宝「{ResolveCardName(option.CardId)}」";
                case EventEffectType.RandomTeleport:
                    return "传送至地图上的随机地块";
                case EventEffectType.TeleportTarget:
                    return "自由选择并传送至指定地块";
                case EventEffectType.KillTime:
                    return $"获得「{ResolveCardName(option.CardId)}」，开启 {option.Rounds} 轮杀戮时间（PvP 胜场翻倍并掠夺碎片）";
                case EventEffectType.LoseWinGainShards:
                    return $"失去 {option.WinsCost} 胜场，立即获得 {option.Amount} 碎片";
                case EventEffectType.GainSpecificCards:
                    string names = string.Join("」「", option.CardIds.Select(ResolveCardName));
                    return $"同时获得事件限定珍宝「{names}」";
                case EventEffectType.LoseShardsByLevel:
                    return $"失去当前等级 ×{option.Amount} 碎片以息事宁人";
                case EventEffectType.HonorWallRoll:
                    return "进行 1D6 掷骰判定，获得 骰点 × 当前等级 × 当前胜场 的碎片";
                case EventEffectType.GainWins:
                    return $"立即获得 {option.Amount} 胜场";
                case EventEffectType.ModifyAllCardsValue:
                    return $"你持有的所有珍宝价值 +{option.Amount}";
                case EventEffectType.ModifyLeftmostBagCardValue:
                    return $"预备栏最左侧珍宝价值 +{option.Amount}";
                case EventEffectType.BiovirusDiceLoss:
                    return $"进行 1D6 掷骰判定，失去 (6 - 1D6) × 当前等级 × {Math.Max(1, option.Amount)} 碎片";
                case EventEffectType.UpgradeRandomCards:
                    return $"随机升级 {option.Count} 张可升级的珍宝";
                case EventEffectType.UpgradeLeftmostBagCard:
                    return "升级预备栏最左侧可升级的珍宝";
                case EventEffectType.UpgradeAllCards:
                    return "升级你持有的所有可升级珍宝";
                case EventEffectType.HighStakesRoll:
                    return option.Amount > 1
                        ? "进行 1D6 掷骰，按点数获得翻倍奖励（掷出 1 跳过你接下来的 2 个回合，分别落在接下来的两轮）"
                        : "进行 1D6 掷骰，按点数获得碎片/胜场/镀金铜钱（掷出 1 跳过你在下一轮中的回合）";
                default:
                    return option.Description;
            }
        }

        private static string ResolveCardName(string cardId)
        {
            if (string.IsNullOrEmpty(cardId))
            {
                return "未知珍宝";
            }

            CardDefinition card = CardDatabase.Instance.Get(cardId);
            return card != null ? card.DisplayName : cardId;
        }

        private static void TryAddCard(string cardId, HashSet<string> seen, List<CardDefinition> output)
        {
            if (string.IsNullOrEmpty(cardId) || !seen.Add(cardId))
            {
                return;
            }

            CardDefinition card = CardDatabase.Instance.Get(cardId);
            if (card != null)
            {
                output.Add(card);
            }
        }
    }
}
