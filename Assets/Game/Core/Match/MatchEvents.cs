using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using ProjectArtOfAll.Core.Rng;

namespace ProjectArtOfAll.Core.Match
{
    /// <summary>
    /// 事件格上出现的阶段事件。阶段池由 <see cref="MatchEventCatalog.PickForPhase"/> 决定。
    /// </summary>
    public enum MatchEventKind
    {
        Expedition = 0,
        MysteryDrink = 1,
        UnknownTrail = 2,
        Raid = 3,
        Biovirus = 4,
        HonorWall = 5,
        FreshStart = 6,
        ArtStudio = 7,
        HighStakes = 8
    }

    /// <summary>选项结算后要做的事。数值由 <see cref="MatchEventOption"/> 上的字段解释。</summary>
    public enum EventEffectType
    {
        /// <summary>随机获得 <see cref="MatchEventOption.Count"/> 张 <see cref="MatchEventOption.SlotSize"/> 格的牌。</summary>
        RandomCards = 0,

        /// <summary>接下来 <see cref="MatchEventOption.Battles"/> 场战斗开始时，获得相当于最大生命值 <see cref="MatchEventOption.Amount"/>% 的护盾。</summary>
        BattleShield = 1,

        /// <summary>获得一张 <see cref="MatchEventOption.CardId"/> 指定的牌。</summary>
        GainCard = 2,

        /// <summary>接下来 <see cref="MatchEventOption.Battles"/> 场战斗里，伤害/格挡/恢复各 +Amount，状态数值 +StatusAmount。</summary>
        BattlePower = 3,

        /// <summary>传送到随机地块，不触发额外移动。</summary>
        RandomTeleport = 4,

        /// <summary>支付后进入指定地块选择。</summary>
        TeleportTarget = 5,

        /// <summary>获得一张事件牌，并开启若干完整轮的杀戮时间。</summary>
        KillTime = 6,

        /// <summary>失去胜场并获得碎片。</summary>
        LoseWinGainShards = 7,

        /// <summary>一次获得多张指定牌。</summary>
        GainSpecificCards = 8,

        /// <summary>失去当前等级倍率的碎片。</summary>
        LoseShardsByLevel = 9,

        /// <summary>荣誉墙：进行一次掷骰判定，获得 骰点 × 当前等级 × 当前胜场 的碎片。</summary>
        HonorWallRoll = 10,

        /// <summary>获得若干胜场。</summary>
        GainWins = 11,

        /// <summary>己方全部卡牌价值 +Amount。</summary>
        ModifyAllCardsValue = 12,

        /// <summary>背包最左侧卡牌价值 +Amount。</summary>
        ModifyLeftmostBagCardValue = 13,

        /// <summary>瘟疫表征：进行一次掷骰判定，失去 (6 - 1D6) × 当前等级 × Amount 碎片。</summary>
        BiovirusDiceLoss = 14,

        /// <summary>画室：随机升级 Count 张可升级的牌。</summary>
        UpgradeRandomCards = 15,

        /// <summary>画室：升级背包最左侧可升级的牌。</summary>
        UpgradeLeftmostBagCard = 16,

        /// <summary>画室：升级所有可升级的牌。</summary>
        UpgradeAllCards = 17,

        /// <summary>豪赌：进行一次掷骰判定，Amount 为奖励倍率（1 或 2）。</summary>
        HighStakesRoll = 18
    }

    /// <summary>事件面板上的一个选项。费用与效果都写在数据里，UI 只负责展示。</summary>
    public sealed class MatchEventOption
    {
        public MatchEventOption(
            string label,
            string description,
            int shardCost,
            EventEffectType effect,
            int slotSize = 1,
            int count = 1,
            int amount = 0,
            int battles = 1,
            string cardId = null,
            int shardCostPerLevel = 0,
            int winsCost = 0,
            int rounds = 0,
            string[] cardIds = null,
            int cardWidth = -1,
            int statusAmount = 0)
        {
            if (string.IsNullOrWhiteSpace(label))
            {
                throw new ArgumentException("An event option needs a label.", nameof(label));
            }

            if (shardCost < 0)
            {
                throw new ArgumentOutOfRangeException(nameof(shardCost));
            }

            if (count <= 0)
            {
                throw new ArgumentOutOfRangeException(nameof(count));
            }

            if (battles <= 0)
            {
                throw new ArgumentOutOfRangeException(nameof(battles));
            }

            if (shardCostPerLevel < 0)
            {
                throw new ArgumentOutOfRangeException(nameof(shardCostPerLevel));
            }

            if (winsCost < 0)
            {
                throw new ArgumentOutOfRangeException(nameof(winsCost));
            }

            if (rounds < 0)
            {
                throw new ArgumentOutOfRangeException(nameof(rounds));
            }

            if (statusAmount < 0)
            {
                throw new ArgumentOutOfRangeException(nameof(statusAmount));
            }

            if (cardWidth < -1)
            {
                throw new ArgumentOutOfRangeException(nameof(cardWidth));
            }

            DefaultLabel = label;
            DefaultDescription = description ?? string.Empty;
            Label = DefaultLabel;
            Description = DefaultDescription;
            ShardCost = shardCost;
            Effect = effect;
            SlotSize = slotSize;
            Count = count;
            Amount = amount;
            Battles = battles;
            CardId = cardId;
            ShardCostPerLevel = shardCostPerLevel;
            WinsCost = winsCost;
            Rounds = rounds;
            CardIds = (cardIds ?? Array.Empty<string>()).Clone() as string[]
                ?? Array.Empty<string>();
            StatusAmount = statusAmount;
            CardWidth = cardWidth >= 0
                ? cardWidth
                : ComputeCardWidth(effect, slotSize, count, cardIds);
        }

        public string DefaultLabel { get; }

        public string DefaultDescription { get; }

        public string Label { get; private set; }

        public string Description { get; private set; }

        internal void SetText(string label, string description)
        {
            Label = string.IsNullOrWhiteSpace(label) ? DefaultLabel : label.Trim();
            Description = description ?? DefaultDescription;
        }

        internal void ResetText()
        {
            Label = DefaultLabel;
            Description = DefaultDescription;
        }

        public int ShardCost { get; }

        public EventEffectType Effect { get; }

        public int SlotSize { get; }

        public int Count { get; }

        public int Amount { get; }

        public int Battles { get; }

        public string CardId { get; }

        public int ShardCostPerLevel { get; }

        public int WinsCost { get; }

        public int Rounds { get; }

        public IReadOnlyList<string> CardIds { get; }

        public int StatusAmount { get; }

        /// <summary>这次选项要塞进背包的格数（0 表示不拿牌）。</summary>
        public int CardWidth { get; }

        public int GetShardCost(int level)
        {
            int currentLevel = Math.Max(1, level);
            return ShardCost + ShardCostPerLevel * currentLevel;
        }

        private static int ComputeCardWidth(
            EventEffectType effect,
            int slotSize,
            int count,
            string[] cardIds)
        {
            switch (effect)
            {
                case EventEffectType.RandomCards:
                case EventEffectType.GainCard:
                case EventEffectType.KillTime:
                    return slotSize * count;
                case EventEffectType.GainSpecificCards:
                    return slotSize * (cardIds == null ? 0 : cardIds.Length);
                default:
                    return 0;
            }
        }
    }

    /// <summary>一整个事件：标题、说明与三个选项。</summary>
    public sealed class MatchEventDefinition
    {
        public MatchEventDefinition(
            MatchEventKind kind,
            string id,
            string title,
            string description,
            IEnumerable<MatchEventOption> options)
        {
            if (string.IsNullOrWhiteSpace(id))
            {
                throw new ArgumentException("An event needs an id.", nameof(id));
            }

            if (options == null)
            {
                throw new ArgumentNullException(nameof(options));
            }

            List<MatchEventOption> list = new List<MatchEventOption>(options);
            if (list.Count == 0)
            {
                throw new ArgumentException("An event needs at least one option.", nameof(options));
            }

            Kind = kind;
            Id = id;
            DefaultTitle = title ?? string.Empty;
            DefaultDescription = description ?? string.Empty;
            Title = DefaultTitle;
            Description = DefaultDescription;
            Options = new ReadOnlyCollection<MatchEventOption>(list);
        }

        public MatchEventKind Kind { get; }

        public string Id { get; }

        public string DefaultTitle { get; }

        public string DefaultDescription { get; }

        public string Title { get; private set; }

        public string Description { get; private set; }

        public IReadOnlyList<MatchEventOption> Options { get; }

        internal void SetText(string title, string description)
        {
            Title = string.IsNullOrWhiteSpace(title) ? DefaultTitle : title.Trim();
            Description = description ?? DefaultDescription;
        }

        internal void ResetText()
        {
            Title = DefaultTitle;
            Description = DefaultDescription;
            for (int i = 0; i < Options.Count; i++)
            {
                Options[i].ResetText();
            }
        }
    }

    public sealed class MatchEventOptionTextOverride
    {
        public string Label { get; set; }
        public string Description { get; set; }
    }

    public sealed class MatchEventTextOverride
    {
        public string Title { get; set; }
        public string Description { get; set; }
        public IReadOnlyList<MatchEventOptionTextOverride> Options { get; set; }
    }

    /// <summary>玩家停在事件格时正在进行的选择。</summary>
    public sealed class MatchEventSession
    {
        public MatchEventSession(int nodeId, MatchEventDefinition definition)
        {
            NodeId = nodeId;
            Definition = definition ?? throw new ArgumentNullException(nameof(definition));
        }

        public int NodeId { get; }

        public MatchEventDefinition Definition { get; }

        public IReadOnlyList<MatchEventOption> Options => Definition.Options;
    }

    /// <summary>
    /// 两张地图共用的事件表。事件按地块节点号固定分配，所以同一种子下同一个格子
    /// 永远出同一个事件（R-EVT-002）。
    /// </summary>
    public static class MatchEventCatalog
    {
        public const string MysteryDrinkCardId = "id051";
        public const string MurderWeaponCardId = "id052";
        public const string BiovirusCardId = "id053";
        public const string MotherCardId = "id054";

        /// <summary>只能由事件发放的牌：不进奖励 / 商店的随机牌池。</summary>
        public static bool IsEventOnlyCard(string cardId)
        {
            return string.Equals(cardId, MysteryDrinkCardId, StringComparison.Ordinal) ||
                   string.Equals(cardId, MurderWeaponCardId, StringComparison.Ordinal) ||
                   string.Equals(cardId, BiovirusCardId, StringComparison.Ordinal) ||
                   string.Equals(cardId, MotherCardId, StringComparison.Ordinal);
        }

        private static readonly MatchEventDefinition Expedition = CreateExpedition();
        private static readonly MatchEventDefinition MysteryDrink = CreateMysteryDrink();
        private static readonly MatchEventDefinition UnknownTrail = CreateUnknownTrail();
        private static readonly MatchEventDefinition Raid = CreateRaid();
        private static readonly MatchEventDefinition Biovirus = CreateBiovirus();
        private static readonly MatchEventDefinition HonorWall = CreateHonorWall();
        private static readonly MatchEventDefinition FreshStart = CreateFreshStart();
        private static readonly MatchEventDefinition ArtStudio = CreateArtStudio();
        private static readonly MatchEventDefinition HighStakes = CreateHighStakes();

        // TODO: 暂时屏蔽 UnknownTrail（其中「雇个向导」会进入 MatchPhase.AwaitEventTarget，
        //       需在 CpuBrain / CpuMatchRunner 中补齐该阶段处理后再重新放回事件池）。
        private static readonly MatchEventDefinition[] StageOne =
        {
            Expedition,
            MysteryDrink
            // UnknownTrail
        };

        private static readonly MatchEventDefinition[] StageTwo =
        {
            Raid,
            HonorWall,
            FreshStart,
            Expedition,
            MysteryDrink
            // UnknownTrail
        };

        private static readonly MatchEventDefinition[] StageThree =
        {
            Biovirus,
            ArtStudio,
            HighStakes
            // UnknownTrail
        };

        private static readonly MatchEventDefinition[] Definitions =
        {
            Expedition,
            MysteryDrink,
            UnknownTrail,
            Raid,
            Biovirus,
            HonorWall,
            FreshStart,
            ArtStudio,
            HighStakes
        };

        public static IReadOnlyList<MatchEventDefinition> All => Definitions;

        /// <summary>
        /// 用外部映射覆写事件标题、描述与选项文本；未提供或留空的字段保持默认文案。
        /// </summary>
        public static void ApplyTextOverrides(IReadOnlyDictionary<string, MatchEventTextOverride> overrides)
        {
            ResetTexts();
            if (overrides == null || overrides.Count == 0)
            {
                return;
            }

            for (int i = 0; i < Definitions.Length; i++)
            {
                MatchEventDefinition def = Definitions[i];
                if (!overrides.TryGetValue(def.Id, out MatchEventTextOverride data) || data == null)
                {
                    continue;
                }

                string nextTitle = string.IsNullOrWhiteSpace(data.Title) ? def.DefaultTitle : data.Title.Trim();
                string nextDesc = string.IsNullOrEmpty(data.Description) ? def.DefaultDescription : data.Description;
                def.SetText(nextTitle, nextDesc);

                if (data.Options == null)
                {
                    continue;
                }

                int count = Math.Min(def.Options.Count, data.Options.Count);
                for (int j = 0; j < count; j++)
                {
                    MatchEventOptionTextOverride optOverride = data.Options[j];
                    if (optOverride == null)
                    {
                        continue;
                    }

                    MatchEventOption option = def.Options[j];
                    string optLabel = string.IsNullOrWhiteSpace(optOverride.Label)
                        ? option.DefaultLabel
                        : optOverride.Label.Trim();
                    string optDesc = string.IsNullOrEmpty(optOverride.Description)
                        ? option.DefaultDescription
                        : optOverride.Description;
                    option.SetText(optLabel, optDesc);
                }
            }
        }

        public static void ResetTexts()
        {
            for (int i = 0; i < Definitions.Length; i++)
            {
                Definitions[i].ResetText();
            }
        }

        public static MatchEventDefinition Get(MatchEventKind kind)
        {
            switch (kind)
            {
                case MatchEventKind.Expedition:
                    return Expedition;
                case MatchEventKind.MysteryDrink:
                    return MysteryDrink;
                case MatchEventKind.UnknownTrail:
                    return UnknownTrail;
                case MatchEventKind.Raid:
                    return Raid;
                case MatchEventKind.Biovirus:
                    return Biovirus;
                case MatchEventKind.HonorWall:
                    return HonorWall;
                case MatchEventKind.FreshStart:
                    return FreshStart;
                case MatchEventKind.ArtStudio:
                    return ArtStudio;
                case MatchEventKind.HighStakes:
                    return HighStakes;
                default:
                    throw new ArgumentOutOfRangeException(nameof(kind));
            }
        }

        /// <summary>旧调用方的兼容入口；正式对局使用 <see cref="PickForPhase"/>。</summary>
        public static MatchEventKind KindForNode(int nodeId)
        {
            return (nodeId % 2) == 0
                ? MatchEventKind.Expedition
                : MatchEventKind.MysteryDrink;
        }

        public static MatchEventDefinition PickForPhase(MonsterPhase phase, Pcg32 random)
        {
            MatchEventDefinition[] pool;
            switch (phase)
            {
                case MonsterPhase.Mid:
                    pool = StageTwo;
                    break;
                case MonsterPhase.Late:
                    pool = StageThree;
                    break;
                default:
                    pool = StageOne;
                    break;
            }

            return pool[random.NextInt(pool.Length)];
        }

        private static MatchEventDefinition CreateExpedition()
        {
            return new MatchEventDefinition(
                MatchEventKind.Expedition,
                "event001",
                "招募！……堂吉诃德？",
                "你在此处偶遇了一位头戴骑士头盔的老人，他邀请你和他一起最后发起一场伟大的冲锋。",
                new[]
                {
                    new MatchEventOption(
                        "加入他",
                        "加入这场短暂的旅行",
                        4,
                        EventEffectType.RandomCards,
                        slotSize: 1,
                        count: 3),
                    new MatchEventOption(
                        "保护他",
                        "小心不要撞上风车",
                        5,
                        EventEffectType.RandomCards,
                        slotSize: 2,
                        count: 2),
                    new MatchEventOption(
                        "拯救他",
                        "揭示真相比想象真相更难",
                        6,
                        EventEffectType.RandomCards,
                        slotSize: 3,
                        count: 1)
                });
        }

        private static MatchEventDefinition CreateMysteryDrink()
        {
            return new MatchEventDefinition(
                MatchEventKind.MysteryDrink,
                "event002",
                "时光特调",
                "你在此处偶遇了一位奇怪的酒保，他创造了一杯独属于你和时光的特调。",
                new[]
                {
                    new MatchEventOption(
                        "好，我喝！",
                        "味道怪怪的",
                        0,
                        EventEffectType.BattleShield,
                        amount: 50,
                        battles: 1),
                    new MatchEventOption(
                        "慢慢品鉴",
                        "拿走慢慢喝",
                        0,
                        EventEffectType.BattlePower,
                        amount: 2,
                        battles: 2,
                        statusAmount: 1),
                    new MatchEventOption(
                        "能打包吗？",
                        "打包或者卖掉",
                        0,
                        EventEffectType.GainCard,
                        slotSize: 1,
                        count: 1,
                        cardId: MysteryDrinkCardId)
                });
        }

        private static MatchEventDefinition CreateUnknownTrail()
        {
            return new MatchEventDefinition(
                MatchEventKind.UnknownTrail,
                "event003",
                "未择的僻径",
                "你在此处看到了一条没有路标的小径，一位即将作古的作家愿意带你一程。",
                new[]
                {
                    new MatchEventOption(
                        "随便走走",
                        "你选择了心中的路",
                        0,
                        EventEffectType.RandomTeleport),
                    new MatchEventOption(
                        "跟随作家",
                        "你选择了作家心中的路",
                        10,
                        EventEffectType.TeleportTarget)
                });
        }

        private static MatchEventDefinition CreateRaid()
        {
            return new MatchEventDefinition(
                MatchEventKind.Raid,
                "event004",
                "关于战争的集体性记忆",
                "你在此处看到一条征兵公告。最终，恨火、流向原野。",
                new[]
                {
                    new MatchEventOption(
                        "收买神祇……",
                        "接下来的 3 轮尽情杀戮",
                        10,
                        EventEffectType.KillTime,
                        slotSize: 1,
                        count: 1,
                        rounds: 3,
                        cardId: MurderWeaponCardId),
                    new MatchEventOption(
                        "……或者与祂一战。",
                        "虽败犹荣……",
                        0,
                        EventEffectType.LoseWinGainShards,
                        amount: 5,
                        winsCost: 1)
                });
        }

        private static MatchEventDefinition CreateBiovirus()
        {
            return new MatchEventDefinition(
                MatchEventKind.Biovirus,
                "event005",
                "或许是一场新的瘟疫",
                "你在此处见到了一位鸟嘴医生，他摘下了面具，邀请你共赴一场新的远征。",
                new[]
                {
                    new MatchEventOption(
                        "加入他",
                        "你带上了那副面具",
                        0,
                        EventEffectType.GainSpecificCards,
                        slotSize: 3,
                        count: 2,
                        cardIds: new[] { BiovirusCardId, MotherCardId },
                        cardWidth: 3),
                    new MatchEventOption(
                        "买通他",
                        "你阻止了人类的最后一场瘟疫",
                        0,
                        EventEffectType.BiovirusDiceLoss,
                        amount: 4)
                });
        }

        private static MatchEventDefinition CreateHonorWall()
        {
            return new MatchEventDefinition(
                MatchEventKind.HonorWall,
                "event006",
                "赎买荣耀",
                "你在此处见到了一位荣勋等身的老者。只要你愿意出钱，他愿意卖给你一枚他的勋章。",
                new[]
                {
                    new MatchEventOption(
                        "凭功领赏",
                        "让他看看你的赤诚",
                        0,
                        EventEffectType.HonorWallRoll),
                    new MatchEventOption(
                        "\"为你授勋\"",
                        "让他看看你的财力",
                        5,
                        EventEffectType.GainWins,
                        amount: 1)
                });
        }

        private static MatchEventDefinition CreateFreshStart()
        {
            return new MatchEventDefinition(
                MatchEventKind.FreshStart,
                "event007",
                "三色柱",
                "你在此处遇到了一位理发师，他声称可以为你打理一切陈旧的痛苦。",
                new[]
                {
                    new MatchEventOption(
                        "全面打理",
                        "把自己收拾干净",
                        0,
                        EventEffectType.ModifyAllCardsValue,
                        amount: 1),
                    new MatchEventOption(
                        "重点精修",
                        "\"我们来聊聊原生家庭吧……\"",
                        0,
                        EventEffectType.ModifyLeftmostBagCardValue,
                        amount: 4)
                });
        }

        private static MatchEventDefinition CreateArtStudio()
        {
            return new MatchEventDefinition(
                MatchEventKind.ArtStudio,
                "event008",
                "旧画架",
                "你在此处看到了一套画架，它等待着下一位使用者。",
                new[]
                {
                    new MatchEventOption(
                        "随手涂涂",
                        "显然你不会画画",
                        0,
                        EventEffectType.UpgradeRandomCards,
                        count: 2),
                    new MatchEventOption(
                        "仔细描摹",
                        "不过是增添一些色块……",
                        10,
                        EventEffectType.UpgradeLeftmostBagCard),
                    new MatchEventOption(
                        "画龙点睛",
                        "发挥的不错",
                        30,
                        EventEffectType.UpgradeAllCards)
                });
        }

        private static MatchEventDefinition CreateHighStakes()
        {
            return new MatchEventDefinition(
                MatchEventKind.HighStakes,
                "event009",
                "空赌桌",
                "你在此处看到了一张赌桌，即使没有人，赌局仍在进行。",
                new[]
                {
                    new MatchEventOption(
                        "小试一手",
                        "初尝禁果",
                        0,
                        EventEffectType.HighStakesRoll,
                        amount: 1,
                        cardWidth: 1),
                    new MatchEventOption(
                        "跟风倍投",
                        "只是又一次尝试",
                        30,
                        EventEffectType.HighStakesRoll,
                        amount: 2,
                        cardWidth: 2),
                    new MatchEventOption(
                        "ALL IN!",
                        "\"戒戒你好……\"",
                        0,
                        EventEffectType.HighStakesRoll,
                        amount: 2,
                        winsCost: 3,
                        cardWidth: 2)
                });
        }
    }
}
