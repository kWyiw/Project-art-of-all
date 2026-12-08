using System;
using System.Collections.Generic;
using System.Linq;

namespace ProjectArtOfAll.Core.Cards
{
    public interface ICardCatalog
    {
        CardDefinition Get(string id);
        bool TryGet(string id, out CardDefinition definition);
        IReadOnlyList<CardDefinition> All { get; }
    }

    /// <summary>
    /// The full card catalog, imported from 卡牌设计稿\第一套卡牌.txt, 第二套卡牌.txt
    /// and 事件设计稿\第一批事件.txt. Every card is pure data.
    ///
    /// 卡面写「1d4/1d6」的地方是同一张牌的两级：基础版用斜杠前的数值，升级版用斜杠后的
    /// 数值，升级版 id 是基础版 id 加一个 "+"、名字加一个 "+"（CJ-5.11 融合升级）。
    /// 一张牌只能升级一次，所以升级版自己不再带升级版。
    /// </summary>
    public sealed class CardDatabase : ICardCatalog
    {
        public const string SourceFile = "卡牌设计稿/第一套卡牌.txt";
        public const string SecondSourceFile = "卡牌设计稿/第二套卡牌.txt";

        private const int TicksPerSecond = 60;

        public static CardDatabase Instance { get; } =
            new CardDatabase(CreateDefinitions());

        private readonly IReadOnlyDictionary<string, CardDefinition> byId;
        private readonly List<CardDefinition> allDefinitions;

        public CardDatabase(IEnumerable<CardDefinition> definitions)
        {
            if (definitions == null)
            {
                throw new ArgumentNullException(nameof(definitions));
            }

            List<CardDefinition> all = definitions.ToList();
            if (all.Count == 0)
            {
                throw new ArgumentException("The catalog cannot be empty.", nameof(definitions));
            }

            IGrouping<string, CardDefinition> duplicate = all
                .GroupBy(card => card.Id, StringComparer.Ordinal)
                .FirstOrDefault(group => group.Count() > 1);
            if (duplicate != null)
            {
                throw new ArgumentException(
                    $"Duplicate card id '{duplicate.Key}'.",
                    nameof(definitions));
            }

            allDefinitions = all;
            byId = all.ToDictionary(card => card.Id, StringComparer.Ordinal);
            All = all.Where(card => !card.IsUpgraded).ToList().AsReadOnly();
            CodexDefinitions = all.Where(card => !card.IsHiddenFromCodex).ToList().AsReadOnly();
        }

        /// <summary>可以出现在商店 / 奖励里的基础牌（升级版不在池子里）。</summary>
        public IReadOnlyList<CardDefinition> All { get; }

        /// <summary>基础牌 + 升级版，含 id 查找。</summary>
        public IReadOnlyList<CardDefinition> AllDefinitions => allDefinitions.AsReadOnly();

        /// <summary>可在珍宝图鉴与自定义对战面板展示的卡牌（排除隐藏 Boss 传奇武器）。</summary>
        public IReadOnlyList<CardDefinition> CodexDefinitions { get; }

        public CardDefinition Get(string id)
        {
            if (!byId.TryGetValue(id ?? string.Empty, out CardDefinition definition))
            {
                throw new KeyNotFoundException($"Unknown card id '{id}'.");
            }

            return definition;
        }

        public bool TryGet(string id, out CardDefinition definition)
        {
            return byId.TryGetValue(id ?? string.Empty, out definition);
        }

        /// <summary>
        /// 用外部映射覆写卡牌显示名；未在映射中的基础卡恢复默认名。
        /// 升级版若未单独指定 id+，则自动跟随基础版变成「新名称+」。
        /// </summary>
        public void ApplyDisplayNameOverrides(IReadOnlyDictionary<string, string> overrides)
        {
            foreach (CardDefinition card in allDefinitions)
            {
                card.ResetDisplayName();
            }

            if (overrides == null || overrides.Count == 0)
            {
                return;
            }

            foreach (CardDefinition card in allDefinitions)
            {
                if (card.IsUpgraded)
                {
                    continue;
                }

                if (overrides.TryGetValue(card.Id, out string customName) &&
                    !string.IsNullOrWhiteSpace(customName))
                {
                    card.SetDisplayName(customName.Trim());
                }
            }

            foreach (CardDefinition card in allDefinitions)
            {
                if (!card.IsUpgraded)
                {
                    continue;
                }

                if (overrides.TryGetValue(card.Id, out string customUpgradeName) &&
                    !string.IsNullOrWhiteSpace(customUpgradeName))
                {
                    card.SetDisplayName(customUpgradeName.Trim());
                }
                else if (TryGet(card.BaseId, out CardDefinition baseCard) &&
                         !string.Equals(baseCard.DisplayName, baseCard.DefaultDisplayName, StringComparison.Ordinal))
                {
                    card.SetDisplayName(baseCard.DisplayName + "+");
                }
            }
        }

        public void ResetDisplayNames()
        {
            foreach (CardDefinition card in allDefinitions)
            {
                card.ResetDisplayName();
            }
        }

        /// <summary>Default sale value: 1c = 1g, 2c = 2g, 3c = 4g (卡牌示例.txt).</summary>
        public static int DefaultValueForSize(int slotSize)
        {
            switch (slotSize)
            {
                case 1:
                    return 1;
                case 2:
                    return 2;
                default:
                    return 4;
            }
        }

        private static List<CardDefinition> CreateDefinitions()
        {
            const CardScope battle = CardScope.BattleOnly;
            const CardScope both = CardScope.BagAndBattle;

            List<CardDefinition> all = new List<CardDefinition>();

            // ── 一、工具 / 废料（22 张） ───────────────────────────────────────
            // 粉碎机：升级只加伤害；「每场战斗开始摧毁背包最左侧的废料，永久 +1 骰数」
            // 是棋盘层被动，由 BoardCardEconomy 在开战前结算。
            Add(
                all,
                Card(
                    "shredder", "粉碎机", 3, 9, CardTag.Estate | CardTag.Weapon, 4, battle,
                    effects: new[] { Damage(1, 8) }),
                new Upgrade(effects: new[] { Damage(1, 12) }));

            Add(
                all,
                Card(
                    "generator", "发电机", 2, 3, CardTag.Estate | CardTag.Tool, 2, battle,
                    effects: new[] { Charge(1, EffectTarget.AdjacentOwnCards) }),
                new Upgrade(effects: new[] { Charge(2, EffectTarget.AdjacentOwnCards) }));

            Add(
                all,
                Card(
                    "concrete_block", "混凝土块", 1, 3, CardTag.Waste | CardTag.Weapon, 1, battle,
                    effects: new[] { Damage(1, 4), Slow(1, 1) }),
                new Upgrade(effects: new[] { Damage(1, 4), Slow(1, 2) }));

            Add(
                all,
                Card(
                    "crowbar", "撬棍", 1, 3, CardTag.Weapon | CardTag.Tool, 1, battle,
                    effects: new[] { Damage(1, 6) }),
                new Upgrade(cooldownSeconds: 2));

            Add(
                all,
                Card(
                    "fireman_axe", "消防斧", 2, 6, CardTag.Weapon | CardTag.Tool, 2, battle,
                    effects: new[] { Damage(1, 20) }),
                new Upgrade(cooldownSeconds: 4));

            Add(
                all,
                Card(
                    "car_door", "汽车门板", 2, 9, CardTag.Waste, 2, battle,
                    effects: new[] { Shield(2, 20) }),
                new Upgrade(effects: new[] { Shield(3, 20) }));

            Add(
                all,
                Card(
                    "nuclear_water", "核废水", 1, 4, CardTag.Waste, 1, battle,
                    effects: new[] { Status(EffectOp.ApplyPoison, 1, 4) }),
                new Upgrade(effects: new[] { Status(EffectOp.ApplyPoison, 1, 6) }));

            Add(
                all,
                Card(
                    "oil_barrel", "油桶", 2, 6, CardTag.Waste, 2, battle,
                    effects: new[] { Status(EffectOp.ApplyBurn, 1, 6) }),
                new Upgrade(effects: new[] { Status(EffectOp.ApplyBurn, 1, 10) }));

            // 塑料棚：主动缓速 3 张牌 2 秒，等于触发 3 次缓速，所以被动会给自己 3 次护盾。
            Add(
                all,
                Card(
                    "plastic_shed", "塑料棚", 3, 6, CardTag.Waste, 4, battle,
                    effects: new[] { Slow(2, 3) },
                    passives: new[]
                    {
                        new PassiveDefinition(PassiveTrigger.SlowApplied, Shield(1, 6))
                    }),
                new Upgrade(passives: new[]
                {
                    new PassiveDefinition(PassiveTrigger.SlowApplied, Shield(1, 10))
                }));

            Add(
                all,
                Card(
                    "special_rubber", "特种橡胶", 1, 0, CardTag.Waste, 1, battle,
                    passives: new[]
                    {
                        new PassiveDefinition(PassiveTrigger.BurnApplied, ShieldBonus(1))
                    }),
                new Upgrade(passives: new[]
                {
                    new PassiveDefinition(PassiveTrigger.BurnApplied, ShieldBonus(2))
                }));

            Add(
                all,
                Card(
                    "whetstone", "磨刀石", 1, 0, CardTag.Waste, 1, battle,
                    auras: new[]
                    {
                        new AuraDefinition(
                            AuraTarget.AllAdjacent,
                            AuraStat.DamageDiceModifier,
                            2,
                            CardTag.Weapon)
                    }),
                new Upgrade(auras: new[]
                {
                    new AuraDefinition(
                        AuraTarget.AllAdjacent,
                        AuraStat.DamageDiceModifier,
                        4,
                        CardTag.Weapon)
                }));

            Add(
                all,
                Card(
                    "duct_tape", "胶带", 1, 0, CardTag.Waste, 1, battle,
                    passives: new[]
                    {
                        new PassiveDefinition(
                            PassiveTrigger.AnyCardCast,
                            Shield(1, 4),
                            requiresAdjacentSource: true)
                    }),
                new Upgrade(passives: new[]
                {
                    new PassiveDefinition(
                        PassiveTrigger.AnyCardCast,
                        Shield(1, 6),
                        requiresAdjacentSource: true)
                }));

            Add(
                all,
                Card(
                    "molotov", "燃烧瓶", 1, 6, CardTag.Waste, 1, battle,
                    effects: new[]
                    {
                        Status(EffectOp.ApplyBurn, 1, 6),
                        Slow(1, 2),
                        DestroySelf()
                    }),
                new Upgrade(effects: new[]
                {
                    Status(EffectOp.ApplyBurn, 1, 8),
                    Slow(2, 2),
                    DestroySelf()
                }));

            Add(
                all,
                Card(
                    "lighter", "打火机", 1, 5, CardTag.Tool, 1, battle,
                    effects: new[] { Status(EffectOp.ApplyBurn, 1, 4) }),
                new Upgrade(effects: new[] { Status(EffectOp.ApplyBurn, 1, 6) }));

            Add(
                all,
                Card(
                    "campfire", "火堆", 2, 8, CardTag.Waste | CardTag.Tool, 2, battle,
                    effects: new[] { Status(EffectOp.ApplyBurn, 1, 4) },
                    auras: new[]
                    {
                        new AuraDefinition(
                            AuraTarget.Self,
                            AuraStat.MultiCast,
                            1,
                            CardTag.Waste,
                            AuraScaling.PerAdjacentMatchingTag)
                    }),
                new Upgrade(effects: new[] { Status(EffectOp.ApplyBurn, 1, 6) }));

            Add(
                all,
                Card(
                    "lubricant", "润滑油", 1, 5, CardTag.Waste, 1, battle,
                    effects: new[] { Haste(3, 1, CardTag.Tool) }),
                new Upgrade(effects: new[] { Haste(3, 2, CardTag.Tool) }));

            // 铁丝网：出售时放陷阱是棋盘层被动，陷阱系统尚未实现（见核对表）。
            Add(
                all,
                Card(
                    "barbed_wire", "铁丝网", 2, 6, CardTag.Trap, 2, battle,
                    effects: new[] { Slow(1, 2) }),
                new Upgrade(effects: new[] { Slow(1, 3) }));

            Add(
                all,
                Card(
                    "heat_cutter", "热熔切割器", 2, 12, CardTag.Weapon | CardTag.Tool, 2, battle,
                    effects: new[]
                    {
                        Damage(1, 6),
                        Status(EffectOp.ApplyBurn, 1, 4)
                    },
                    passives: new[]
                    {
                        new PassiveDefinition(PassiveTrigger.SlowApplied, ModifyDiceCount(1))
                    }),
                new Upgrade(effects: new[]
                {
                    Damage(1, 8),
                    Status(EffectOp.ApplyBurn, 1, 6)
                }));

            // 回收站：废料多重释放 +1；废料价值 +1/2/3 由 BoardCardEconomy 结算（升级版翻倍）。
            // 设计稿只写了「升级版对废料牌的价值加成翻倍」，所以升级版的光环与基础版相同。
            Add(
                all,
                Card(
                    "recycler", "回收站", 3, 0, CardTag.Estate, 4, both,
                    auras: new[]
                    {
                        new AuraDefinition(
                            AuraTarget.AllByTag,
                            AuraStat.MultiCast,
                            1,
                            CardTag.Waste)
                    }),
                new Upgrade(auras: new[]
                {
                    new AuraDefinition(
                        AuraTarget.AllByTag,
                        AuraStat.MultiCast,
                        1,
                        CardTag.Waste)
                }));

            // 雪水净化器：设计稿没写升级版（只有被动产出的「淡水/淡水+」），所以不能融合升级。
            Add(
                all,
                Card(
                    "snow_purifier", "雪水净化器", 2, 8, CardTag.Estate | CardTag.Waste, 2, both,
                    effects: new[] { Heal(1, 20) }));

            // 淡水：出售时给最左侧的恢复牌 +1/+2 永久修正（棋盘层，BoardCardEconomy）。
            Add(
                all,
                Card(
                    "fresh_water", "淡水", 1, 5, CardTag.Waste, 0, battle,
                    effects: new[] { Heal(1, 4) }),
                new Upgrade(effects: new[] { Heal(1, 4) }));

            // 路障：出售时放陷阱，经过时强制停留（3/4 次后失效）——陷阱系统未实现。
            Add(
                all,
                Card(
                    "roadblock", "路障", 2, 6, CardTag.Waste | CardTag.Estate, 2, battle,
                    effects: new[] { Shield(1, 12) }),
                new Upgrade(effects: new[] { Shield(1, 20) }));

            // ── 二、食物 / 伙伴（10 张） ──────────────────────────────────────
            Add(
                all,
                Card(
                    "mineral_water", "矿泉水", 1, 3, CardTag.Food, 1, battle,
                    effects: new[] { Heal(1, 6) }),
                new Upgrade(cooldownSeconds: 2));

            Add(
                all,
                Card(
                    "chocolate", "巧克力", 1, 5, CardTag.Food, 1, battle,
                    effects: new[]
                    {
                        Haste(2, 1),
                        Slow(1, 1)
                    }),
                new Upgrade(cooldownSeconds: 3));

            Add(
                all,
                Card(
                    "hardtack", "压缩饼干", 1, 3, CardTag.Food, 1, battle,
                    effects: new[] { Regeneration(1, 4) }),
                new Upgrade(effects: new[] { Regeneration(1, 8) }));

            Add(
                all,
                Card(
                    "baguette", "法棍", 1, 6, CardTag.Food | CardTag.Weapon, 1, battle,
                    effects: new[]
                    {
                        Damage(1, 6),
                        Heal(1, 6)
                    }),
                new Upgrade(effects: new[]
                {
                    Damage(1, 10),
                    Heal(1, 10)
                }));

            // 铜锣烧：恢复 Xd4 / Xd6，X 为当前价值；每轮结束价值 +1（棋盘层）。
            Add(
                all,
                Card(
                    "dorayaki", "铜锣烧", 1, 6, CardTag.Food, 1, both,
                    effects: new[]
                    {
                        new CardEffect(
                            EffectOp.Heal,
                            EffectAmount.ValueDice(4),
                            EffectTarget.Self)
                    }),
                new Upgrade(effects: new[]
                {
                    new CardEffect(
                        EffectOp.Heal,
                        EffectAmount.ValueDice(6),
                        EffectTarget.Self)
                }));

            // 幸运饼干：出售时给最左侧的食物 +1/+2 永久修正（棋盘层，BoardCardEconomy）。
            Add(
                all,
                Card(
                    "fortune_cookie", "幸运饼干", 1, 0, CardTag.Food, 1, both,
                    passives: new[]
                    {
                        new PassiveDefinition(
                            PassiveTrigger.CardSold,
                            new CardEffect(
                                EffectOp.ModifyValue,
                                EffectAmount.Flat(1),
                                EffectTarget.Self))
                    }),
                new Upgrade(passives: new[]
                {
                    new PassiveDefinition(
                        PassiveTrigger.CardSold,
                        new CardEffect(
                            EffectOp.ModifyValue,
                            EffectAmount.Flat(2),
                            EffectTarget.Self))
                }));

            Add(
                all,
                Card(
                    "doggy", "小汪", 2, 8, CardTag.Companion, 2, battle,
                    effects: new[] { Damage(1, 20) },
                    passives: new[]
                    {
                        new PassiveDefinition(
                            PassiveTrigger.OwnCardCast,
                            Charge(2, EffectTarget.SelfCard),
                            CardTag.Food)
                    }),
                new Upgrade(cooldownSeconds: 6));

            // 鲨旋风：出手同时给己方所有武器 +2/+3 伤害修正。
            Add(
                all,
                Card(
                    "shark_cyclone", "鲨旋风", 2, 6, CardTag.Weapon | CardTag.Companion, 2, battle,
                    effects: new[] { Damage(1, 6) },
                    auras: new[]
                    {
                        new AuraDefinition(
                            AuraTarget.AllByTag,
                            AuraStat.DamageDiceModifier,
                            2,
                            CardTag.Weapon)
                    }),
                new Upgrade(auras: new[]
                {
                    new AuraDefinition(
                        AuraTarget.AllByTag,
                        AuraStat.DamageDiceModifier,
                        3,
                        CardTag.Weapon)
                }));

            Add(
                all,
                Card(
                    "blade", "刀片", 1, 6, CardTag.Weapon, 1, battle,
                    effects: new[] { Damage(2, 6) }),
                new Upgrade(effects: new[] { Damage(3, 6) }));

            // 企鹅：其他伙伴或食物施放时给自己充能 1 秒（自己施放不算）。
            Add(
                all,
                Card(
                    "penguin", "企鹅", 1, 7, CardTag.Weapon | CardTag.Companion, 1, battle,
                    effects: new[] { Damage(1, 12) },
                    passives: new[]
                    {
                        PenguinCharge(CardTag.Companion),
                        PenguinCharge(CardTag.Food)
                    }),
                new Upgrade(cooldownSeconds: 5));

            // ── 三、特殊（2 张） ──────────────────────────────────────────────
            // 自噬之蛇：右侧相邻牌所有数值 +20 修正（升级后左右都吃）。
            Add(
                all,
                Card(
                    "ouroboros", "自噬之蛇", 1, 0, CardTag.Companion, 1, battle,
                    auras: new[]
                    {
                        new AuraDefinition(
                            AuraTarget.AdjacentRight,
                            AuraStat.ValueBonus,
                            20)
                    }),
                new Upgrade(auras: new[]
                {
                    new AuraDefinition(
                        AuraTarget.AllAdjacent,
                        AuraStat.ValueBonus,
                        20)
                }));

            // 黄金战车：Xd6 / Xd10 伤害，X 为当前价值；每次出售卡牌使它的价值 +1（棋盘层）。
            Add(
                all,
                Card(
                    "golden_chariot", "黄金战车", 3, 12, CardTag.Weapon, 4, both,
                    effects: new[]
                    {
                        new CardEffect(
                            EffectOp.DealDamage,
                            EffectAmount.ValueDice(6),
                            EffectTarget.Enemy)
                    }),
                new Upgrade(effects: new[]
                {
                    new CardEffect(
                        EffectOp.DealDamage,
                        EffectAmount.ValueDice(10),
                        EffectTarget.Enemy)
                }));

            // ── 四、藏品 / 价值系列 ───────────────────────────────────────
            Add(
                all,
                Card(
                    "six_six_streak", "六六大顺", 2, 6, CardTag.Mascot, 2, both,
                    effects: new[] { Shield(2, 20) },
                    auras: new[]
                    {
                        new AuraDefinition(
                            AuraTarget.Self,
                            AuraStat.ShieldBonus,
                            1,
                            scaling: AuraScaling.SelfAndAdjacentValue)
                    }));

            Add(
                all,
                Card(
                    "placeholder_7", "占位符7", 1, 6, CardTag.Mascot, 2, both,
                    effects: new[]
                    {
                        new CardEffect(
                            EffectOp.ApplyRegeneration,
                            EffectAmount.FromCardValue(),
                            EffectTarget.Self)
                    }));

            // ── 五、第二套：武器 / 废料 / 伙伴 / 疾病 ──────────────────────
            Add(
                all,
                Card(
                    "rusted_blade", "锈刃", 3, 5, CardTag.Weapon, 4, battle,
                    effects: new[] { Damage(1, 10) },
                    passives: new[]
                    {
                        new PassiveDefinition(
                            PassiveTrigger.DamageDealt,
                            Status(EffectOp.ApplyPoison, 1, 2))
                    }),
                new Upgrade(passives: new[]
                {
                    new PassiveDefinition(
                        PassiveTrigger.DamageDealt,
                        Status(EffectOp.ApplyPoison, 1, 4))
                }));

            Add(
                all,
                Card(
                    "compound", "化合物", 2, 4, CardTag.Waste, 2, battle,
                    effects: new[] { Status(EffectOp.ApplyPoison, 1, 6) },
                    passives: new[]
                    {
                        new PassiveDefinition(
                            PassiveTrigger.HasteApplied,
                            ModifyDiceModifier(1),
                            targetCardOnly: true)
                    }));

            Add(
                all,
                Card(
                    "torch", "火炬", 2, 4, CardTag.Waste, 2, battle,
                    effects: new[] { Status(EffectOp.ApplyBurn, 1, 6) },
                    passives: new[]
                    {
                        new PassiveDefinition(
                            PassiveTrigger.OwnCardCast,
                            ModifyDiceModifier(1),
                            sourceCardOnly: true)
                    }),
                new Upgrade(effects: new[] { Status(EffectOp.ApplyBurn, 1, 10) }));

            Add(
                all,
                Card(
                    "catalyst", "催化剂", 1, 5, CardTag.Waste, 1, battle,
                    effects: new[] { Haste(1, 2) },
                    passives: new[]
                    {
                        new PassiveDefinition(
                            PassiveTrigger.PoisonApplied,
                            Charge(1, EffectTarget.SelfCard)),
                        new PassiveDefinition(
                            PassiveTrigger.BurnApplied,
                            Charge(1, EffectTarget.SelfCard))
                    }),
                new Upgrade(effects: new[] { Haste(1, 3) }));

            Add(
                all,
                Card(
                    "placeholder_1", "占位符1", 1, 5,
                    CardTag.Weapon | CardTag.Companion, 1, both,
                    effects: new[] { Damage(1, 8) },
                    auras: new[]
                    {
                        new AuraDefinition(
                            AuraTarget.Self,
                            AuraStat.Lifesteal,
                            1)
                    }),
                new Upgrade(effects: new[] { Damage(1, 12) }));

            Add(
                all,
                Card(
                    "placeholder_2", "占位符2", 2, 0, CardTag.Tool, 2, battle,
                    auras: new[]
                    {
                        new AuraDefinition(
                            AuraTarget.AdjacentRight,
                            AuraStat.Lifesteal,
                            1,
                            CardTag.Weapon)
                    }),
                new Upgrade(auras: new[]
                {
                    new AuraDefinition(
                        AuraTarget.AllAdjacent,
                        AuraStat.Lifesteal,
                        1,
                        CardTag.Weapon)
                }));

            Add(
                all,
                Card(
                    "placeholder_3", "占位符3", 3, 10, CardTag.Weapon, 4, battle,
                    effects: new[] { Damage(1, 100) },
                    auras: new[]
                    {
                        new AuraDefinition(
                            AuraTarget.Self,
                            AuraStat.DamageDiceModifier,
                            10,
                            CardTag.Weapon,
                            AuraScaling.PerOtherMatchingTag)
                    }),
                new Upgrade(cooldownSeconds: 8));

            Add(
                all,
                Card(
                    "placeholder_4", "占位符4", 3, 7,
                    CardTag.Weapon | CardTag.Companion, 4, battle,
                    effects: new[]
                    {
                        Damage(1, 20),
                        Haste(1, 1)
                    },
                    passives: new[]
                    {
                        new PassiveDefinition(
                            PassiveTrigger.EnemyCardCast,
                            Charge(2, EffectTarget.SelfCard))
                    }),
                new Upgrade(cooldownSeconds: 5));

            Add(
                all,
                Card(
                    "chainsaw", "链锯", 3, 6, CardTag.Weapon | CardTag.Tool, 4, battle,
                    effects: new[] { Damage(2, 20) },
                    passives: new[]
                    {
                        new PassiveDefinition(
                            PassiveTrigger.OwnCardCast,
                            HalveCurrentCooldown(),
                            sourceCardOnly: true,
                            oncePerBattle: true)
                    }));

            Add(
                all,
                Card(
                    "nail_gun", "射钉枪", 2, 3, CardTag.Weapon | CardTag.Tool, 2, battle,
                    effects: new[]
                    {
                        Damage(1, 6),
                        Slow(1, 1)
                    }),
                new Upgrade(effects: new[]
                {
                    Damage(1, 8),
                    Slow(1, 2)
                }));

            // 设计稿没有给占位符5词条；它是护盾支援牌，暂归“工具”。
            Add(
                all,
                Card(
                    "placeholder_5", "占位符5", 2, 5, CardTag.Tool, 2, battle,
                    effects: new[] { Shield(1, 20) },
                    passives: new[]
                    {
                        new PassiveDefinition(
                            PassiveTrigger.OwnCardCast,
                            ModifyCardShieldBonus(2),
                            requiresAdjacentSource: true)
                    }),
                new Upgrade(passives: new[]
                {
                    new PassiveDefinition(
                        PassiveTrigger.OwnCardCast,
                        ModifyCardShieldBonus(4),
                        requiresAdjacentSource: true)
                }));

            Add(
                all,
                Card(
                    "titan", "泰坦", 3, 25, CardTag.Weapon | CardTag.Companion, 4, battle,
                    effects: new[] { Damage(2, 100) },
                    passives: TitanPassives(4)),
                new Upgrade(passives: TitanPassives(6)));

            Add(
                all,
                Card(
                    "fruit_knife", "水果刀", 1, 6, CardTag.Tool | CardTag.Weapon, 1, battle,
                    effects: new[] { Damage(1, 12) },
                    auras: new[]
                    {
                        new AuraDefinition(
                            AuraTarget.Self,
                            AuraStat.DamageDiceModifier,
                            1,
                            scaling: AuraScaling.PerOwnerRegeneration)
                    }));

            Add(
                all,
                Card(
                    "food_poisoning", "食物中毒", 2, 6, CardTag.Disease, 2, battle,
                    effects: new[]
                    {
                        new CardEffect(
                            EffectOp.Charge,
                            EffectAmount.Flat(2 * TicksPerSecond),
                            EffectTarget.AdjacentOwnCards,
                            CardTag.Food)
                    },
                    passives: new[]
                    {
                        new PassiveDefinition(
                            PassiveTrigger.OwnCardCast,
                            Status(EffectOp.ApplyPoison, 1, 2),
                            CardTag.Food)
                    }));

            // ── 六、事件限定牌 ───────────────────────────────────────────────
            // 神秘饮料：1c 食物/事件牌，商店出售时额外获得 6g。
            // CardDefinition 要求每张牌至少有一个效果；CardSold 是一个永不进入战斗的棋盘标记。
            all.Add(
                Card(
                    "mystery_drink", "神秘饮料", 1, 0,
                    CardTag.Food | CardTag.Event, 1, both,
                    passives: new[]
                    {
                        new PassiveDefinition(
                            PassiveTrigger.CardSold,
                            new CardEffect(
                                EffectOp.ModifyValue,
                                EffectAmount.Flat(0),
                                EffectTarget.Self))
                    }));

            Add(
                all,
                Card(
                    "murder_weapon", "凶器", 1, 8,
                    CardTag.Weapon | CardTag.Event, 1, battle,
                    effects: new[] { Damage(3, 20) },
                    auras: new[]
                    {
                        new AuraDefinition(
                            AuraTarget.Self,
                            AuraStat.DamageDiceModifier,
                            2,
                            scaling: AuraScaling.PerOwnerWins)
                    }),
                new Upgrade(effects: new[] { Damage(4, 20) }));

            Add(
                all,
                Card(
                    "biovirus", "瘟疫表征", 1, 3,
                    CardTag.Disease | CardTag.Event, 1, both,
                    effects: new[]
                    {
                        Status(EffectOp.ApplyPoison, 1, 4),
                        new CardEffect(
                            EffectOp.ApplyPoison,
                            EffectAmount.Dice(1, 4),
                            EffectTarget.Self)
                    },
                    cannotSell: true),
                new Upgrade(effects: new[]
                {
                    Status(EffectOp.ApplyPoison, 1, 6),
                    new CardEffect(
                        EffectOp.ApplyPoison,
                        EffectAmount.Dice(1, 6),
                        EffectTarget.Self)
                }));

            Add(
                all,
                Card(
                    "mother", "母体", 2, 0,
                    CardTag.Companion | CardTag.Disease | CardTag.Event, 2, battle,
                    auras: new[]
                    {
                        new AuraDefinition(
                            AuraTarget.Self,
                            AuraStat.MaxHealthPerPoison,
                            15)
                    },
                    passives: new[]
                    {
                        new PassiveDefinition(
                            PassiveTrigger.PoisonApplied,
                            new CardEffect(
                                EffectOp.ApplyRegeneration,
                                EffectAmount.FromTriggerAmount(),
                                EffectTarget.Self))
                    },
                    cannotSell: true),
                new Upgrade(auras: new[]
                {
                    new AuraDefinition(
                        AuraTarget.Self,
                        AuraStat.MaxHealthPerPoison,
                        20)
                }));

            // ── 七、第三套：载具 / 藏品 / 经济扩展 ─────────────────────────
            Add(
                all,
                Card(
                    "offroad_vehicle", "越野车", 2, 4, CardTag.Vehicle, 2, battle,
                    effects: new[]
                    {
                        Damage(1, 20),
                        new CardEffect(
                            EffectOp.Haste,
                            EffectAmount.Flat(1),
                            EffectTarget.SelfCard,
                            cardCount: 1,
                            durationTicks: 1 * TicksPerSecond)
                    },
                    passives: new[]
                    {
                        new PassiveDefinition(
                            PassiveTrigger.ShieldGained,
                            ModifyDiceModifier(2))
                    }),
                new Upgrade(cooldownSeconds: 3));

            Add(
                all,
                Card(
                    "shattered_blade", "破碎之刃", 2, 8, CardTag.Weapon, 2, battle,
                    effects: new[]
                    {
                        Damage(1, 10),
                        GainShards(1)
                    }),
                new Upgrade(effects: new[]
                {
                    Damage(1, 10),
                    GainShards(2)
                }));

            Add(
                all,
                Card(
                    "lucky_die", "好运骰", 2, 0, CardTag.Mascot, 2, both,
                    allowNoEffects: true),
                new Upgrade());

            Add(
                all,
                Card(
                    "battle_die", "战斗骰", 2, 0, CardTag.Mascot, 2, battle,
                    auras: new[]
                    {
                        new AuraDefinition(
                            AuraTarget.AllByTag,
                            AuraStat.DiceFlatModifier,
                            1)
                    }),
                new Upgrade(auras: new[]
                {
                    new AuraDefinition(
                        AuraTarget.AllByTag,
                        AuraStat.DiceFlatModifier,
                        2)
                }));

            Add(
                all,
                Card(
                    "production_line", "生产线", 3, 0, CardTag.Estate, 4, both,
                    allowNoEffects: true),
                new Upgrade());

            all.Add(
                Card(
                    "black_market", "黑市", 3, 6, CardTag.Estate, 4, both,
                    effects: new[] { Shield(1, 100) },
                    auras: new[]
                    {
                        new AuraDefinition(
                            AuraTarget.Self,
                            AuraStat.ShieldBonus,
                            1,
                            scaling: AuraScaling.PerOwnerShards)
                    }));

            Add(
                all,
                Card(
                    "points_card", "积分卡", 1, 0, CardTag.Mascot, 1, both,
                    allowNoEffects: true),
                new Upgrade());

            Add(
                all,
                Card(
                    "member_card", "会员卡", 1, 0, CardTag.Mascot, 1, both,
                    allowNoEffects: true),
                new Upgrade());

            all.Add(
                Card(
                    "piggy_bank", "存钱罐", 1, 5, CardTag.Mascot, 1, both,
                    effects: new[] { Damage(1, 10) }));

            all.Add(
                Card(
                    "loose_change", "镀金铜钱", 1, 0, CardTag.Mascot, 1, both,
                    allowNoEffects: true,
                    isTokenOnly: true));

            Add(
                all,
                Card(
                    "pay_to_win_arcade", "氪金游戏机", 3, 11, CardTag.Estate | CardTag.Weapon, 4, battle,
                    effects: new[]
                    {
                        Damage(1, 20),
                        Shield(1, 20)
                    },
                    passives: new[]
                    {
                        new PassiveDefinition(
                            PassiveTrigger.BattleStart,
                            new CardEffect(
                                EffectOp.ReduceCooldownPerBagTag,
                                EffectAmount.Flat(1),
                                EffectTarget.SelfCard,
                                requiredTag: CardTag.Mascot,
                                durationTicks: TicksPerSecond))
                    }),
                new Upgrade(effects: new[]
                {
                    Damage(1, 30),
                    Shield(1, 30)
                }));

            Add(
                all,
                Card(
                    "savings_fund", "储蓄金", 2, 0, CardTag.Mascot, 2, both,
                    passives: new[]
                    {
                        new PassiveDefinition(
                            PassiveTrigger.BattleStart,
                            new CardEffect(
                                EffectOp.IncreaseMaxHealth,
                                EffectAmount.FromCardValue(10),
                                EffectTarget.Self))
                    }),
                new Upgrade(passives: new[]
                {
                    new PassiveDefinition(
                        PassiveTrigger.BattleStart,
                        new CardEffect(
                            EffectOp.IncreaseMaxHealth,
                            EffectAmount.FromCardValue(15),
                            EffectTarget.Self))
                }));

            // ── 八、占位符扩展：工具 / 服饰 / 藏品 ───────────────────────────
            Add(
                all,
                Card(
                    "placeholder_6", "占位符6", 2, 6, CardTag.Tool, 2, battle,
                    effects: new[]
                    {
                        new CardEffect(
                            EffectOp.MultiCast,
                            EffectAmount.Flat(1),
                            EffectTarget.RandomOwnCard,
                            requiredTag: CardTag.Companion,
                            cardCount: 1)
                    }),
                new Upgrade(cooldownSeconds: 5));

            Add(
                all,
                Card(
                    "placeholder_7_tool", "占位符7_工具", 1, 0, CardTag.Tool, 1, battle,
                    passives: new[]
                    {
                        new PassiveDefinition(PassiveTrigger.BattleStart, Haste(1, 2)),
                        new PassiveDefinition(PassiveTrigger.BattleStart, Slow(1, 2))
                    }),
                new Upgrade(passives: new[]
                {
                    new PassiveDefinition(PassiveTrigger.BattleStart, Haste(1, 3)),
                    new PassiveDefinition(PassiveTrigger.BattleStart, Slow(1, 3))
                }));

            Add(
                all,
                Card(
                    "placeholder_8", "占位符8", 1, 0, CardTag.Apparel, 1, battle,
                    passives: new[]
                    {
                        new PassiveDefinition(
                            PassiveTrigger.OwnCardCast,
                            Slow(1, 1),
                            requiresRightAdjacentSource: true)
                    }),
                new Upgrade(passives: new[]
                {
                    new PassiveDefinition(
                        PassiveTrigger.OwnCardCast,
                        Slow(2, 1),
                        requiresRightAdjacentSource: true)
                }));

            Add(
                all,
                Card(
                    "placeholder_9", "占位符9", 2, 10, CardTag.Apparel, 2, battle,
                    effects: new[]
                    {
                        new CardEffect(
                            EffectOp.MultiCast,
                            EffectAmount.Flat(1),
                            EffectTarget.RandomOwnCard,
                            cardCount: 1,
                            requiredActiveOp: EffectOp.ApplyBurn)
                    },
                    passives: new[]
                    {
                        new PassiveDefinition(
                            PassiveTrigger.BurnApplied,
                            Charge(2, EffectTarget.SelfCard))
                    }),
                new Upgrade(cooldownSeconds: 8));

            Add(
                all,
                Card(
                    "placeholder_a1", "占位符A1", 2, 0, CardTag.Mascot, 2, both,
                    allowNoEffects: true),
                new Upgrade());

            Add(
                all,
                Card(
                    "placeholder_a2", "占位符A2", 1, 8, CardTag.Mascot, 1, both,
                    effects: new[]
                    {
                        new CardEffect(
                            EffectOp.GrantNextNonCombatRollBonus,
                            EffectAmount.Flat(1),
                            EffectTarget.Self,
                            cardCount: 1)
                    }),
                new Upgrade(cooldownSeconds: 6));

            Add(
                all,
                Card(
                    "placeholder_a3", "占位符A3", 3, 0, CardTag.Mascot, 4, both,
                    allowNoEffects: true),
                new Upgrade());

            // ── 九、新增实装珍宝 ─────────────────────────────────────────────────
            Add(
                all,
                Card(
                    "private_territory", "私人领土", 2, 8,
                    CardTag.Trap | CardTag.Estate, 2, both,
                    effects: new[]
                    {
                        new CardEffect(
                            EffectOp.ModifyValue,
                            EffectAmount.Flat(2),
                            EffectTarget.SelfCard)
                    }),
                new Upgrade());

            Add(
                all,
                Card(
                    "dragon", "恶龙", 2, 8,
                    CardTag.Companion | CardTag.Weapon, 2, battle,
                    effects: new[] { Damage(1, 20) },
                    auras: new[]
                    {
                        new AuraDefinition(
                            AuraTarget.Self,
                            AuraStat.CombatCardValue,
                            1,
                            scaling: AuraScaling.AdjacentCardValue),
                        new AuraDefinition(
                            AuraTarget.Self,
                            AuraStat.MultiCast,
                            1,
                            scaling: AuraScaling.PerFiveCombatValue)
                    }),
                new Upgrade(cooldownSeconds: 6));

            Add(
                all,
                Card(
                    "luckydie", "好运骰", 2, 0, CardTag.Mascot, 2, both,
                    allowNoEffects: true));

            Add(
                all,
                Card(
                    "aegis_system", "圣盾系统", 2, 6, CardTag.Estate, 2, battle,
                    effects: new[] { Shield(1, 10) },
                    passives: new[]
                    {
                        new PassiveDefinition(
                            PassiveTrigger.OwnCardCast,
                            new CardEffect(
                                EffectOp.DoubleDiceCount,
                                EffectAmount.Flat(1),
                                EffectTarget.SelfCard),
                            sourceCardOnly: true)
                    }));

            Add(
                all,
                Card(
                    "million_pounds", "百万英镑", 2, 10, CardTag.Mascot, 2, battle,
                    effects: new[] { Charge(2, EffectTarget.AdjacentRightOwnCard) },
                    passives: new[]
                    {
                        new PassiveDefinition(
                            PassiveTrigger.BattleStart,
                            new CardEffect(
                                EffectOp.ReduceCooldownPerOwnedValue,
                                EffectAmount.Flat(10),
                                EffectTarget.SelfCard,
                                durationTicks: TicksPerSecond))
                    }),
                new Upgrade(effects: new[] { Charge(3, EffectTarget.AdjacentRightOwnCard) }));

            Add(
                all,
                Card(
                    "unyielding_token", "不屈之证", 2, 0, CardTag.Apparel, 2, battle,
                    passives: new[]
                    {
                        new PassiveDefinition(
                            PassiveTrigger.FirstLethal,
                            new CardEffect(
                                EffectOp.DestroySelfAndHealPercent,
                                EffectAmount.Flat(25),
                                EffectTarget.SelfCard))
                    }),
                new Upgrade(passives: new[]
                {
                    new PassiveDefinition(
                        PassiveTrigger.FirstLethal,
                        new CardEffect(
                            EffectOp.DestroySelfAndHealPercent,
                            EffectAmount.Flat(50),
                            EffectTarget.SelfCard))
                }));

            Add(
                all,
                Card(
                    "super_repair", "超级修复", 3, 6,
                    CardTag.Weapon | CardTag.Tool, 4, battle,
                    effects: new[]
                    {
                        new CardEffect(
                            EffectOp.RepairCard,
                            EffectAmount.Flat(1),
                            EffectTarget.RandomOwnCard),
                        Damage(1, 50)
                    },
                    passives: new[]
                    {
                        new PassiveDefinition(
                            PassiveTrigger.CardDestroyed,
                            new CardEffect(
                                EffectOp.ModifyDamageDiceModifier,
                                EffectAmount.Flat(5),
                                EffectTarget.SelfCard),
                            ownSideOnly: false)
                    }));

            // ── 八、终局 Boss 传奇武器（不在珍宝图鉴与随机池中展示） ─────────────────
            Add(
                all,
                Card(
                    "boss_echo_ring", "右手尾指的\n回响之戒", 1, 0, CardTag.LegendaryWeapon, 0, battle,
                    passives: new[]
                    {
                        new PassiveDefinition(
                            PassiveTrigger.EnemyCardCast,
                            HealFlat(50),
                            minOwnerHealthExclusive: 800),
                        new PassiveDefinition(
                            PassiveTrigger.DamageTaken,
                            HealFlat(25),
                            maxOwnerHealthExclusive: 800)
                    },
                    cannotSell: true,
                    isTokenOnly: true,
                    isHiddenFromCodex: true));

            Add(
                all,
                Card(
                    "boss_primal_black_staff", "原初黑仗", 1, 3, CardTag.LegendaryWeapon, 0, battle,
                    effects: new[]
                    {
                        new CardEffect(
                            EffectOp.DealTrueDamage,
                            EffectAmount.Dice(1, 50),
                            EffectTarget.Enemy)
                    },
                    passives: new[]
                    {
                        new PassiveDefinition(
                            PassiveTrigger.EnemyAttack,
                            new CardEffect(
                                EffectOp.Slow,
                                EffectAmount.Flat(1),
                                EffectTarget.AllEnemyCards,
                                durationTicks: 1 * TicksPerSecond))
                    },
                    cannotSell: true,
                    isTokenOnly: true,
                    isHiddenFromCodex: true));

            Add(
                all,
                Card(
                    "boss_page_left_wing", "书页左翼", 2, 0, CardTag.LegendaryWeapon, 0, battle,
                    passives: new[]
                    {
                        new PassiveDefinition(
                            PassiveTrigger.DamageTaken,
                            new CardEffect(
                                EffectOp.ApplyRandomDebuff,
                                EffectAmount.Dice(1, 6),
                                EffectTarget.Enemy),
                            minOwnerShieldExclusive: 50)
                    },
                    cannotSell: true,
                    isTokenOnly: true,
                    isHiddenFromCodex: true));

            Add(
                all,
                Card(
                    "boss_thorns_crown", "荆棘冠", 2, 0, CardTag.LegendaryWeapon, 0, battle,
                    passives: new[]
                    {
                        new PassiveDefinition(
                            PassiveTrigger.FirstLethal,
                            new CardEffect(
                                EffectOp.ReviveAndTransform,
                                EffectAmount.Flat(1),
                                EffectTarget.SelfCard,
                                durationTicks: 3 * TicksPerSecond,
                                replacementCardId: "boss_external_brain"),
                            oncePerBattle: true)
                    },
                    cannotSell: true,
                    isTokenOnly: true,
                    isHiddenFromCodex: true));

            Add(
                all,
                Card(
                    "boss_external_brain", "外置脑", 2, 2, CardTag.LegendaryWeapon, 0, battle,
                    effects: new[]
                    {
                        new CardEffect(
                            EffectOp.Charge,
                            EffectAmount.Flat(1 * TicksPerSecond),
                            EffectTarget.AllOwnActiveCards)
                    },
                    cannotSell: true,
                    isTokenOnly: true,
                    isHiddenFromCodex: true));

            Add(
                all,
                Card(
                    "boss_leaf_right_wing", "树叶右翼", 2, 3, CardTag.LegendaryWeapon, 0, battle,
                    effects: new[]
                    {
                        new CardEffect(
                            EffectOp.DoubleRandomDebuff,
                            EffectAmount.Flat(1),
                            EffectTarget.Enemy)
                    },
                    cannotSell: true,
                    isTokenOnly: true,
                    isHiddenFromCodex: true));

            Add(
                all,
                Card(
                    "boss_white_codex", "洁白法典", 1, 0, CardTag.LegendaryWeapon, 0, battle,
                    passives: new[]
                    {
                        new PassiveDefinition(
                            PassiveTrigger.SlowApplied,
                            new CardEffect(
                                EffectOp.DoubleAllDebuffs,
                                EffectAmount.Flat(1),
                                EffectTarget.Enemy),
                            requiredAccumulatedTicks: 3 * TicksPerSecond)
                    },
                    cannotSell: true,
                    isTokenOnly: true,
                    isHiddenFromCodex: true));

            Add(
                all,
                Card(
                    "boss_king_ring", "左手无名指的\n君王之戒", 1, 0, CardTag.LegendaryWeapon, 0, battle,
                    auras: new[]
                    {
                        new AuraDefinition(
                            AuraTarget.Self,
                            AuraStat.OpeningDamageImmunityTicks,
                            5 * TicksPerSecond),
                        new AuraDefinition(
                            AuraTarget.Self,
                            AuraStat.LowHealthDamageReductionPercent,
                            50,
                            healthThreshold: 100)
                    },
                    cannotSell: true,
                    isTokenOnly: true,
                    isHiddenFromCodex: true));

            return all;
        }

        // ── 构造辅助：让卡表读起来像卡面 ─────────────────────────────────────

        /// <summary>一张牌的两级：只写变化的部分，其余从基础版继承。</summary>
        private sealed class Upgrade
        {
            public Upgrade(
                int cooldownSeconds = -1,
                CardEffect[] effects = null,
                AuraDefinition[] auras = null,
                PassiveDefinition[] passives = null)
            {
                CooldownSeconds = cooldownSeconds;
                Effects = effects;
                Auras = auras;
                Passives = passives;
            }

            public int CooldownSeconds { get; }
            public CardEffect[] Effects { get; }
            public AuraDefinition[] Auras { get; }
            public PassiveDefinition[] Passives { get; }
        }

        private static void Add(
            List<CardDefinition> all,
            CardDefinition baseCard,
            Upgrade upgrade = null)
        {
            all.Add(baseCard);
            if (upgrade == null)
            {
                return;
            }

            CardDefinition upgraded = new CardDefinition(
                baseCard.Id + "+",
                baseCard.DisplayName + "+",
                baseCard.SlotSize,
                upgrade.CooldownSeconds >= 0
                    ? upgrade.CooldownSeconds * TicksPerSecond
                    : baseCard.CooldownTicks,
                baseCard.Tags,
                baseCard.Value,
                baseCard.Scope,
                upgrade.Effects ?? baseCard.ActiveEffects,
                upgrade.Auras ?? baseCard.Auras,
                upgrade.Passives ?? baseCard.Passives,
                baseId: baseCard.Id,
                isUpgraded: true,
                cannotSell: baseCard.CannotSell,
                allowNoEffects: baseCard.ActiveEffects.Count == 0 &&
                                baseCard.Auras.Count == 0 &&
                                baseCard.Passives.Count == 0 &&
                                (upgrade.Effects == null || upgrade.Effects.Length == 0) &&
                                (upgrade.Auras == null || upgrade.Auras.Length == 0) &&
                                (upgrade.Passives == null || upgrade.Passives.Length == 0),
                isTokenOnly: baseCard.IsTokenOnly,
                isHiddenFromCodex: baseCard.IsHiddenFromCodex);
            baseCard.LinkUpgrade(upgraded);
            all.Add(upgraded);
        }

        private static CardDefinition Card(
            string id,
            string name,
            int slotSize,
            int cooldownSeconds,
            CardTag tags,
            int value,
            CardScope scope,
            CardEffect[] effects = null,
            AuraDefinition[] auras = null,
            PassiveDefinition[] passives = null,
            bool cannotSell = false,
            bool allowNoEffects = false,
            bool isTokenOnly = false,
            bool isHiddenFromCodex = false)
        {
            return new CardDefinition(
                id,
                name,
                slotSize,
                cooldownSeconds * TicksPerSecond,
                tags,
                value,
                scope,
                effects ?? Array.Empty<CardEffect>(),
                auras,
                passives,
                cannotSell: cannotSell,
                allowNoEffects: allowNoEffects,
                isTokenOnly: isTokenOnly,
                isHiddenFromCodex: isHiddenFromCodex);
        }

        private static CardEffect HealFlat(int amount)
        {
            return new CardEffect(
                EffectOp.Heal,
                EffectAmount.Flat(amount),
                EffectTarget.Self);
        }

        private static CardEffect GainShards(int amount)
        {
            return new CardEffect(
                EffectOp.GainShards,
                EffectAmount.Flat(amount),
                EffectTarget.Self);
        }

        private static CardEffect Damage(int count, int faces)
        {
            return new CardEffect(
                EffectOp.DealDamage,
                EffectAmount.Dice(count, faces),
                EffectTarget.Enemy);
        }

        private static CardEffect Shield(int count, int faces)
        {
            return new CardEffect(
                EffectOp.GainShield,
                EffectAmount.Dice(count, faces),
                EffectTarget.Self);
        }

        private static CardEffect Heal(int count, int faces)
        {
            return new CardEffect(
                EffectOp.Heal,
                EffectAmount.Dice(count, faces),
                EffectTarget.Self);
        }

        /// <summary>中毒 / 灼烧这类打到对手身上的状态。</summary>
        private static CardEffect Status(EffectOp operation, int count, int faces)
        {
            return new CardEffect(
                operation,
                EffectAmount.Dice(count, faces),
                EffectTarget.Enemy);
        }

        /// <summary>再生这类加到自己身上的状态。</summary>
        private static CardEffect Regeneration(int count, int faces)
        {
            return new CardEffect(
                EffectOp.ApplyRegeneration,
                EffectAmount.Dice(count, faces),
                EffectTarget.Self);
        }

        /// <summary>缓速对方 <paramref name="count"/> 张牌 <paramref name="seconds"/> 秒。</summary>
        private static CardEffect Slow(int seconds, int count)
        {
            return new CardEffect(
                EffectOp.Slow,
                EffectAmount.Flat(count),
                EffectTarget.RandomEnemyCard,
                cardCount: count,
                durationTicks: seconds * TicksPerSecond);
        }

        private static CardEffect Haste(
            int seconds,
            int count,
            CardTag requiredTag = CardTag.None)
        {
            return new CardEffect(
                EffectOp.Haste,
                EffectAmount.Flat(count),
                EffectTarget.RandomOwnCard,
                requiredTag,
                count,
                seconds * TicksPerSecond);
        }

        private static CardEffect Charge(int seconds, EffectTarget target)
        {
            return new CardEffect(
                EffectOp.Charge,
                EffectAmount.Flat(seconds * TicksPerSecond),
                target);
        }

        private static CardEffect DestroySelf()
        {
            return new CardEffect(
                EffectOp.DestroySelf,
                EffectAmount.Flat(1),
                EffectTarget.SelfCard);
        }

        private static CardEffect ModifyDiceCount(int amount)
        {
            return new CardEffect(
                EffectOp.ModifyDiceCount,
                EffectAmount.Flat(amount),
                EffectTarget.SelfCard);
        }

        private static CardEffect ShieldBonus(int amount)
        {
            return new CardEffect(
                EffectOp.ModifyShieldBonus,
                EffectAmount.Flat(amount),
                EffectTarget.Self);
        }

        private static CardEffect ModifyDiceModifier(int amount)
        {
            return new CardEffect(
                EffectOp.ModifyDiceModifier,
                EffectAmount.Flat(amount),
                EffectTarget.SelfCard);
        }

        private static CardEffect ModifyCardShieldBonus(int amount)
        {
            return new CardEffect(
                EffectOp.ModifyCardShieldBonus,
                EffectAmount.Flat(amount),
                EffectTarget.SelfCard);
        }

        private static CardEffect HalveCurrentCooldown()
        {
            return new CardEffect(
                EffectOp.HalveCurrentCooldownOnce,
                EffectAmount.Flat(1),
                EffectTarget.SelfCard);
        }

        private static PassiveDefinition[] TitanPassives(int diceModifier)
        {
            PassiveTrigger[] triggers =
            {
                PassiveTrigger.PoisonApplied,
                PassiveTrigger.BurnApplied,
                PassiveTrigger.HasteApplied,
                PassiveTrigger.SlowApplied
            };
            PassiveDefinition[] passives =
                new PassiveDefinition[triggers.Length * 2];
            for (int index = 0; index < triggers.Length; index++)
            {
                passives[index * 2] = new PassiveDefinition(
                    triggers[index],
                    Charge(2, EffectTarget.SelfCard));
                passives[index * 2 + 1] = new PassiveDefinition(
                    triggers[index],
                    ModifyDiceModifier(diceModifier));
            }

            return passives;
        }

        private static PassiveDefinition PenguinCharge(CardTag tag)
        {
            return new PassiveDefinition(
                PassiveTrigger.OwnCardCast,
                Charge(1, EffectTarget.SelfCard),
                tag,
                excludesSource: true);
        }
    }
}
