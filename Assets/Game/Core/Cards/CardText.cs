using System;
using System.Collections.Generic;
using System.Text;

namespace ProjectArtOfAll.Core.Cards
{
    public enum EffectActivationScope
    {
        None = 0,
        EquippedOnly = 1,
        Always = 2
    }

    /// <summary>
    /// Card face text. Kept in the pure kernel so the HUD, the headless simulator and the
    /// tests all describe a card the same way (and so "卡面文案" can be asserted in checks).
    /// </summary>
    public static class CardText
    {
        private static readonly CardTag[] TagOrder =
        {
            CardTag.Weapon,
            CardTag.Tool,
            CardTag.Waste,
            CardTag.Food,
            CardTag.Companion,
            CardTag.Trap,
            CardTag.Estate,
            CardTag.Craft,
            CardTag.Resource,
            CardTag.Mascot,
            CardTag.Vehicle,
            CardTag.Apparel,
            CardTag.Disease,
            CardTag.Event,
            CardTag.LegendaryWeapon
        };

        public static string TagName(CardTag tag)
        {
            switch (tag)
            {
                case CardTag.Weapon:
                    return "武器";
                case CardTag.Tool:
                    return "工具";
                case CardTag.Waste:
                    return "废料";
                case CardTag.Food:
                    return "食物";
                case CardTag.Companion:
                    return "伙伴";
                case CardTag.Trap:
                    return "陷阱";
                case CardTag.Estate:
                    return "地产";
                case CardTag.Craft:
                    return "技艺";
                case CardTag.Resource:
                    return "资源";
                case CardTag.Mascot:
                    return "藏品";
                case CardTag.Disease:
                    return "疾病";
                case CardTag.Event:
                    return "事件";
                case CardTag.Vehicle:
                    return "载具";
                case CardTag.Apparel:
                    return "服饰";
                case CardTag.LegendaryWeapon:
                    return "传奇武器";
                default:
                    return "无";
            }
        }

        public static string TagList(CardTag tags)
        {
            if (tags == CardTag.None)
            {
                return "无标签";
            }

            List<string> names = new List<string>();
            foreach (CardTag tag in TagOrder)
            {
                if ((tags & tag) != 0)
                {
                    names.Add(TagName(tag));
                }
            }

            return names.Count == 0 ? "无标签" : string.Join(" · ", names);
        }

        /// <summary>「3 秒」/「被动」。180 tick = 3 秒。</summary>
        public static string Seconds(int ticks)
        {
            if (ticks <= 0)
            {
                return "被动";
            }

            float seconds = ticks / 60f;
            return seconds >= 10f
                ? string.Concat(((int)(seconds + 0.5f)).ToString(), " 秒")
                : string.Concat(seconds.ToString("0.##"), " 秒");
        }

        public static string Cooldown(CardDefinition card)
        {
            if (card == null)
            {
                return string.Empty;
            }

            return card.IsActive ? Seconds(card.CooldownTicks) : "被动";
        }

        /// <summary>「1d6」「2d20」「Xd4」「3」。</summary>
        public static string Amount(EffectAmount amount)
        {
            switch (amount.Kind)
            {
                case AmountKind.Dice:
                    return string.Concat(
                        amount.Count.ToString(),
                        "d",
                        amount.Faces.ToString());
                case AmountKind.ValueScaledDice:
                    return string.Concat("Xd", amount.Faces.ToString());
                case AmountKind.CardValue:
                    return amount.Constant > 1
                        ? string.Concat("X*", amount.Constant.ToString())
                        : "X";
                case AmountKind.TriggerAmount:
                    return "触发值";
                default:
                    return amount.Constant.ToString();
            }
        }

        public static string TargetName(EffectTarget target)
        {
            switch (target)
            {
                case EffectTarget.Enemy:
                    return string.Empty;
                case EffectTarget.Self:
                case EffectTarget.SelfCard:
                    return "自身 ";
                case EffectTarget.RandomOwnCard:
                    return "随机我方珍宝 ";
                case EffectTarget.RandomEnemyCard:
                    return "随机敌方珍宝 ";
                case EffectTarget.AdjacentOwnCards:
                    return "相邻我方珍宝 ";
                case EffectTarget.AdjacentRightOwnCard:
                    return "右侧相邻我方珍宝 ";
                case EffectTarget.AllEnemyCards:
                    return "敌方所有珍宝 ";
                case EffectTarget.AllOwnActiveCards:
                    return "己方所有珍宝 ";
                default:
                    return string.Empty;
            }
        }

        public static string Effect(CardEffect effect)
        {
            if (effect == null)
            {
                return string.Empty;
            }

            string amount = Amount(effect.Amount);
            string body;
            switch (effect.Operation)
            {
                case EffectOp.DealDamage:
                    body = string.Concat(amount, " 伤害");
                    break;
                case EffectOp.DealTrueDamage:
                    body = string.Concat(amount, " 真实伤害");
                    break;
                case EffectOp.GainShield:
                    body = string.Concat(amount, " 护盾");
                    break;
                case EffectOp.ApplyPoison:
                    body = string.Concat(amount, " 层中毒");
                    break;
                case EffectOp.ApplyBurn:
                    body = string.Concat(amount, " 层燃烧");
                    break;
                case EffectOp.ApplyRegeneration:
                    body = string.Concat(amount, " 层再生");
                    break;
                case EffectOp.Heal:
                    body = string.Concat("治疗 ", amount);
                    break;
                case EffectOp.Charge:
                {
                    int chargeTicks = effect.DurationTicks > 0
                        ? effect.DurationTicks
                        : effect.Amount.Constant;
                    body = string.Concat("充能 ", Seconds(chargeTicks));
                    break;
                }
                case EffectOp.Haste:
                    body = string.Concat("加速 ", Seconds(effect.DurationTicks));
                    break;
                case EffectOp.Slow:
                    body = string.Concat("缓速 ", Seconds(effect.DurationTicks));
                    break;
                case EffectOp.MultiCast:
                {
                    if (effect.Target == EffectTarget.RandomOwnCard)
                    {
                        string filter = string.Empty;
                        if (effect.RequiredTag != CardTag.None)
                        {
                            filter = string.Concat(filter, TagName(effect.RequiredTag));
                        }

                        if (effect.RequiredActiveOp == EffectOp.ApplyBurn)
                        {
                            filter = string.Concat(filter, "灼烧");
                        }

                        return string.Concat("随机己方", filter, "珍宝 多重释放 +", amount);
                    }

                    body = string.Concat(
                        "额外施放 ×",
                        effect.CardCount.ToString());
                    break;
                }
                case EffectOp.GrantNextNonCombatRollBonus:
                    return string.Concat(
                        "战斗外下 ",
                        Math.Max(1, effect.CardCount).ToString(),
                        " 次掷骰+",
                        amount,
                        "修正");
                case EffectOp.DestroySelf:
                    body = "删除此珍宝";
                    break;
                case EffectOp.ModifyValue:
                    body = string.Concat("价值+", amount);
                    break;
                case EffectOp.ModifyDiceCount:
                    body = string.Concat("骰数+", amount);
                    break;
                case EffectOp.DoubleDiceCount:
                    body = "本场战斗掷骰数翻倍";
                    break;
                case EffectOp.ModifyShieldBonus:
                    body = string.Concat("护盾获得+", amount);
                    break;
                case EffectOp.ModifyDiceModifier:
                    body = string.Concat("骰值+", amount, "修正");
                    break;
                case EffectOp.ModifyDamageDiceModifier:
                    body = string.Concat("伤害骰值+", amount, "修正");
                    break;
                case EffectOp.ModifyCardShieldBonus:
                    body = string.Concat("本珍宝护盾修正+", amount);
                    break;
                case EffectOp.HalveCurrentCooldownOnce:
                    body = "首次使用后冷却减半";
                    break;
                case EffectOp.GainShards:
                    body = string.Concat("获得 ", amount, "g");
                    break;
                case EffectOp.IncreaseMaxHealth:
                    body = string.Concat("最大生命 +", amount);
                    break;
                case EffectOp.ReduceCooldownPerBagTag:
                    body = string.Concat(
                        "预备栏每有1张",
                        effect.RequiredTag == CardTag.None ? string.Empty : TagName(effect.RequiredTag),
                        "珍宝冷却 -",
                        Seconds(effect.DurationTicks));
                    break;
                case EffectOp.ReduceCooldownPerOwnedValue:
                    body = string.Concat(
                        "持有的所有珍宝价值之和每有",
                        amount,
                        "g冷却 -",
                        Seconds(effect.DurationTicks));
                    break;
                case EffectOp.DestroySelfAndHealPercent:
                    body = string.Concat("删除此珍宝并恢复 ", amount, "% 最大生命");
                    break;
                case EffectOp.RepairCard:
                    body = string.Concat("召回 ", amount, " 张被删除的珍宝");
                    break;
                case EffectOp.ApplyRandomDebuff:
                    body = string.Concat("随机施加 ", amount, " 层减益效果");
                    break;
                case EffectOp.DoubleRandomDebuff:
                    body = "随机使1种减益效果层数翻倍";
                    break;
                case EffectOp.DoubleAllDebuffs:
                    body = "使持有的减益效果层数翻倍";
                    break;
                case EffectOp.ReviveAndTransform:
                    body = string.Concat("复活（", Seconds(effect.DurationTicks), "）并替换为关联珍宝");
                    break;
                default:
                    body = effect.Operation.ToString();
                    break;
            }

            return string.Concat(TargetName(effect.Target), body);
        }

        public static string Aura(AuraDefinition aura)
        {
            if (aura == null)
            {
                return string.Empty;
            }

            if (aura.Stat == AuraStat.MaxRoll)
            {
                return string.Concat(AuraTargetName(aura), "骰值必定取最大值");
            }

            string stat;
            switch (aura.Stat)
            {
                case AuraStat.MultiCast:
                    stat = "额外施放";
                    break;
                case AuraStat.DiceCount:
                    stat = "骰数";
                    break;
                case AuraStat.ValueBonus:
                    stat = "数值";
                    break;
                case AuraStat.ShieldBonus:
                    stat = "护盾修正";
                    break;
                case AuraStat.Lifesteal:
                    stat = "吸血";
                    break;
                case AuraStat.DamageDiceModifier:
                    stat = "伤害骰值";
                    break;
                case AuraStat.MaxHealthPerPoison:
                    stat = "每层中毒最大生命";
                    break;
                case AuraStat.OpeningDamageImmunityTicks:
                    return string.Concat("战斗开始后 ", Seconds(aura.Amount), " 内不会受到生命伤害");
                case AuraStat.LowHealthDamageReductionPercent:
                    return string.Concat(
                        "生命低于 ",
                        aura.HealthThreshold.ToString(),
                        " 时受到伤害-",
                        aura.Amount.ToString(),
                        "%");
                case AuraStat.CombatCardValue:
                    return string.Concat(AuraTargetName(aura), "战斗中价值提升相邻珍宝价值之和");
                default:
                    stat = "骰值";
                    break;
            }
            string amount = aura.Amount >= 0
                ? string.Concat("+", aura.Amount.ToString())
                : aura.Amount.ToString();
            return string.Concat(AuraTargetName(aura), stat, amount);
        }

        private static string AuraTargetName(AuraDefinition aura)
        {
            string tag = aura.RequiredTag == CardTag.None
                ? string.Empty
                : TagName(aura.RequiredTag);
            switch (aura.Target)
            {
                case AuraTarget.Self:
                    return "自身 ";
                case AuraTarget.AdjacentLeft:
                    return string.Concat("左邻", tag);
                case AuraTarget.AdjacentRight:
                    return string.Concat("右邻", tag);
                case AuraTarget.AllAdjacent:
                    return string.Concat("相邻", tag);
                case AuraTarget.AllByTag:
                    return string.Concat("全场", tag);
                default:
                    return string.Empty;
            }
        }

        public static string TriggerName(PassiveTrigger trigger)
        {
            switch (trigger)
            {
                case PassiveTrigger.BattleStart:
                    return "战斗开始时";
                case PassiveTrigger.OwnCardCast:
                    return "己方施放";
                case PassiveTrigger.AnyCardCast:
                    return "任一方施放";
                case PassiveTrigger.SlowApplied:
                    return "缓速命中时";
                case PassiveTrigger.HasteApplied:
                    return "加速命中时";
                case PassiveTrigger.ChargeApplied:
                    return "充能命中时";
                case PassiveTrigger.BurnApplied:
                    return "燃烧命中时";
                case PassiveTrigger.DamageDealt:
                    return "造成伤害后";
                case PassiveTrigger.DamageTaken:
                    return "受到伤害后";
                case PassiveTrigger.ShieldGained:
                    return "获得护盾后";
                case PassiveTrigger.CardSold:
                    return "被出售时";
                case PassiveTrigger.PoisonApplied:
                    return "中毒命中时";
                case PassiveTrigger.EnemyCardCast:
                    return "敌人使用珍宝时";
                case PassiveTrigger.EnemyAttack:
                    return "敌人攻击时";
                case PassiveTrigger.FirstLethal:
                    return "生命首次降至0时";
                case PassiveTrigger.CardDestroyed:
                    return "珍宝被摧毁时";
                default:
                    return "触发时";
            }
        }

        public static string Passive(PassiveDefinition passive)
        {
            if (passive == null)
            {
                return string.Empty;
            }

            string tag = passive.CastTag == CardTag.None
                ? string.Empty
                : TagName(passive.CastTag);
            string adjacent = passive.RequiresRightAdjacentSource
                ? "右侧相邻"
                : (passive.RequiresAdjacentSource ? "相邻" : string.Empty);
            return string.Concat(
                TriggerName(passive.Trigger),
                adjacent,
                tag,
                " → ",
                Effect(passive.Effect));
        }

        /// <summary>一行卡面摘要：尺寸 · 冷却 · 标签。</summary>
        public static string Meta(CardDefinition card)
        {
            if (card == null)
            {
                return string.Empty;
            }

            return string.Concat(
                card.SlotSize.ToString(),
                "c · ",
                Cooldown(card),
                " · ",
                TagList(card.Tags));
        }

        /// <summary>两行卡面摘要：第一行「冷却」，第二行「标签」（宽度已由卡面尺寸与边框体现）。</summary>
        public static string FaceMeta(CardDefinition card)
        {
            if (card == null)
            {
                return string.Empty;
            }

            return string.Concat(
                Cooldown(card),
                "\n",
                TagList(card.Tags));
        }

        /// <summary>
        /// 棋盘层的被动（设计稿里写在「战斗外成长」那些行）。这些规则没有战斗事件可以挂，
        /// 由 BoardCardEconomy 按基础牌 id 结算，卡面文案在这里补一句，别让玩家以为它没效果。
        /// </summary>
        public static string BoardNote(CardDefinition card)
        {
            switch (card?.BaseId)
            {
                case "id001":
                    return "棋盘层：每场战斗开始删除预备栏最左侧的一张废料，自身骰数永久 +1。";
                case "id020":
                    return "棋盘层：每回合结束生成一张「淡水」。";
                case "id019":
                    return card.IsUpgraded
                        ? "棋盘层：出售废料时按尺寸多卖碎片，升级版翻倍。"
                        : "棋盘层：出售废料时按尺寸多卖碎片。";
                case "id021":
                    return card.IsUpgraded
                        ? "棋盘层：出售时给最左侧的恢复珍宝 +2 永久修正。"
                        : "棋盘层：出售时给最左侧的恢复珍宝 +1 永久修正。";
                case "id028":
                    return card.IsUpgraded
                        ? "棋盘层：出售时给最左侧的食物 +2 永久修正。"
                        : "棋盘层：出售时给最左侧的食物 +1 永久修正。";
                case "id027":
                    return "棋盘层：每回合结束价值 +1，恢复的骰数跟着涨。";
                case "id034":
                    return "棋盘层：你每卖掉一张珍宝，它的价值 +1。";
                case "id035":
                    return "棋盘层：你每次移动骰掷出 6，此珍宝价值 +2。";
                case "id036":
                    return "棋盘层：每次停在奖励地块，此珍宝价值 +1。";
                case "id041":
                    return "棋盘层：每回合结束永久 +1 伤害修正。";
                case "id017":
                    return card.IsUpgraded
                        ? "棋盘层：出售时在当前地块留下陷阱，停留者 3 回合不能移动。"
                        : "棋盘层：出售时在当前地块留下陷阱，停留者 2 回合不能移动。";
                case "id022":
                    return card.IsUpgraded
                        ? "棋盘层：出售时在当前地块留下陷阱，经过者强制停下（触发 4 次后失效）。"
                        : "棋盘层：出售时在当前地块留下陷阱，经过者强制停下（触发 3 次后失效）。";
                case "id074":
                    return card.IsUpgraded
                        ? "棋盘层：出售时在当前地块放置持续 5 轮的陷阱，其他玩家停留时须支付等于出售价值的碎片。"
                        : "棋盘层：出售时在当前地块放置持续 3 轮的陷阱，其他玩家停留时须支付等于出售价值的碎片。";
                case "id051":
                    return "被动：价值+6。";
                case "id053":
                    return "棋盘层：每次战斗后，将双方预备栏中一张 1c 珍宝转化为瘟疫表征；无法出售。";
                case "id054":
                    return "棋盘层：此珍宝无法出售。";
                case "id057":
                    return card.IsUpgraded
                        ? "棋盘层：战斗外的所有掷骰获得 +2 修正。"
                        : "棋盘层：战斗外的所有掷骰获得 +1 修正。";
                case "id076":
                    return "消耗品：出售时下 1 次战斗外掷骰 +5 修正，触发后消耗此珍宝。";
                case "id059":
                    return card.IsUpgraded
                        ? "棋盘层：每当你的回合开始时，随机生成 1 张 1c 珍宝，其价值 +2。"
                        : "棋盘层：每当你的回合开始时，随机生成 1 张 1c 珍宝，其价值 +1。";
                case "id060":
                    return "棋盘层：每当你的回合结束时，删除预备栏最左侧的珍宝，根据其大小获得 2/4/6 碎片。";
                case "id061":
                    return card.IsUpgraded
                        ? "棋盘层：每次在商店消费，其价值 +2。"
                        : "棋盘层：每次在商店消费，其价值 +1。";
                case "id062":
                    return card.IsUpgraded
                        ? "棋盘层：商店中随机一张珍宝售价 -3。"
                        : "棋盘层：商店中随机一张珍宝售价 -2。";
                case "id063":
                    return "棋盘层：回合结束失去 1 碎片使此珍宝价值 +1；出售时向预备栏加入等于其价值张「镀金铜钱」。";
                case "id064":
                    return "无额外被动。";
                case "id065":
                    return "棋盘层：预备栏中每有一张藏品珍宝，战斗开始时冷却时间 -1 秒。";
                case "id066":
                    return "棋盘层：每次出售珍宝时，此珍宝价值 +1。";
                case "id071":
                    return card.IsUpgraded
                        ? "棋盘层：经过事件地块时可选择停在该地块，每次停在事件地块获得 6 碎片。"
                        : "棋盘层：经过事件地块时可选择停在该地块，每次停在事件地块获得 4 碎片。";
                case "id072":
                    return "棋盘层：战斗内每次主动使用，使你战斗外下 1 次掷骰获得 +1 修正（可叠加次数）。";
                case "id073":
                    return card.IsUpgraded
                        ? "棋盘层：行动掷骰若大于 2，可选择在经过的任何地块停下。"
                        : "棋盘层：行动掷骰若大于 3，可选择在经过的任何地块停下。";
                default:
                    return string.Empty;
            }
        }

        /// <summary>
        /// 一张牌当前生效的「修正」上下文。修正按颗加到骰面结果上，动态文本把它写成
        /// 「1d8+2 / 1d8-1」；数量类加成（多重释放、目标数、秒数）不属于修正。
        /// </summary>
        public readonly struct CardModifierContext
        {
            public static readonly CardModifierContext None = new CardModifierContext(0, 0, 0);

            public CardModifierContext(
                int diceModifier,
                int damageDiceModifier = 0,
                int healingModifier = 0,
                int valueBonus = 0)
            {
                DiceModifier = diceModifier;
                DamageDiceModifier = damageDiceModifier;
                HealingModifier = healingModifier;
                ValueBonus = valueBonus;
            }

            /// <summary>所有骰子都吃到的修正（光环骰值修正 + 永久骰修正）。</summary>
            public int DiceModifier { get; }

            /// <summary>只作用于伤害骰的追加修正（光环伤害骰值修正）。</summary>
            public int DamageDiceModifier { get; }

            /// <summary>只作用于恢复骰的追加修正（永久治疗修正）。</summary>
            public int HealingModifier { get; }

            /// <summary>结算数值直接 +N（衔尾蛇标本的「所有数值+20」），在骰子结果之后平加。</summary>
            public int ValueBonus { get; }

            public bool IsZero =>
                DiceModifier == 0 &&
                DamageDiceModifier == 0 &&
                HealingModifier == 0 &&
                ValueBonus == 0;

            /// <summary>没有栏位上下文的路径（商店/图鉴/兜底文案）：只算这张牌自己的光环。</summary>
            public static CardModifierContext ForDefinition(CardDefinition card)
            {
                if (card == null)
                {
                    return None;
                }

                CardInstance instance = new CardInstance(0, card);
                return FromLoadout(instance, new[] { new CardSlot(0, instance) });
            }

            /// <summary>自身光环 + 永久成长，不需要栏位上下文（背包牌/卡牌列表）。</summary>
            public static CardModifierContext FromInstance(CardInstance card)
            {
                if (card == null)
                {
                    return None;
                }

                CardModifierContext self = ForDefinition(card.Definition);
                return new CardModifierContext(
                    self.DiceModifier + card.PermanentDiceModifier,
                    self.DamageDiceModifier,
                    self.HealingModifier + card.PermanentHealingModifier,
                    self.ValueBonus);
            }

            /// <summary>按当前栏位求值：光环修正 + 永久成长（与战斗结算的口径一致）。</summary>
            public static CardModifierContext FromLoadout(
                CardInstance card,
                IReadOnlyList<CardSlot> slots,
                int ownerWins = 0,
                int ownerRegeneration = 0)
            {
                if (card == null)
                {
                    return None;
                }

                if (slots == null)
                {
                    return FromInstance(card);
                }

                int flat = LoadoutPreview.FlatDiceModifier(
                    slots, card.Uid, ownerWins, ownerRegeneration);
                int damage = LoadoutPreview.DamageDiceModifier(
                    slots, card.Uid, ownerWins, ownerRegeneration);
                int value = LoadoutPreview.ValueBonus(
                    slots, card.Uid, ownerWins, ownerRegeneration);
                return new CardModifierContext(
                    flat + card.PermanentDiceModifier,
                    damage,
                    card.PermanentHealingModifier,
                    value);
            }
        }

        /// <summary>
        /// 按运行时上下文补充动态括号数值（例如百万英镑显示「当前：价值 X」），
        /// 并把当前修正写进骰子表达式（1d8 → 1d8+2 / 1d8-1）。
        /// </summary>
        public static string FormatDynamicLine(
            CardDefinition card,
            string line,
            int? ownedTotalValue = null,
            CardModifierContext? modifiers = null)
        {
            if (string.IsNullOrEmpty(line))
            {
                return line;
            }

            string result = line;
            if (card != null &&
                ownedTotalValue.HasValue &&
                string.Equals(card.BaseId, "id078", StringComparison.Ordinal) &&
                result.Contains("持有的所有珍宝价值之和"))
            {
                int total = Math.Max(0, ownedTotalValue.Value);
                result = string.Concat(result, "（当前：价值 ", total.ToString(), "）");
            }

            CardModifierContext context = modifiers ??
                (card != null ? CardModifierContext.ForDefinition(card) : CardModifierContext.None);
            return AppendDiceModifiers(result, context);
        }

        /// <summary>骰子表达式后面按颗追加带符号修正；没有修正时原样返回。</summary>
        public static string AppendDiceModifiers(string line, CardModifierContext modifiers)
        {
            if (string.IsNullOrEmpty(line) || modifiers.IsZero)
            {
                return line;
            }

            StringBuilder builder = new StringBuilder(line.Length + 8);
            int index = 0;
            while (index < line.Length)
            {
                if (TryReadDiceExpression(line, index, out int length))
                {
                    builder.Append(line, index, length);
                    int after = index + length;
                    if (!HasSignedNumberAt(line, after))
                    {
                        int modifier = ResolveDiceModifier(line, index, after, modifiers);
                        if (modifier != 0)
                        {
                            builder.Append(modifier > 0 ? '+' : '-');
                            builder.Append(Math.Abs(modifier).ToString());
                        }

                        // 平加类（衔尾蛇标本「所有数值+20」）与按颗修正用空格区分。
                        if (modifiers.ValueBonus != 0)
                        {
                            builder.Append(' ');
                            builder.Append(modifiers.ValueBonus > 0 ? '+' : '-');
                            builder.Append(Math.Abs(modifiers.ValueBonus).ToString());
                        }
                    }

                    index = after;
                    continue;
                }

                builder.Append(line[index]);
                index++;
            }

            return builder.ToString();
        }

        private enum DiceClauseKind
        {
            Generic = 0,
            Damage = 1,
            Healing = 2
        }

        private static readonly string[] DamageKeywords = { "伤害" };
        private static readonly string[] HealingKeywords = { "治疗", "恢复", "生命" };

        private static int ResolveDiceModifier(
            string line,
            int diceStart,
            int diceEnd,
            CardModifierContext modifiers)
        {
            switch (ClassifyDiceClause(line, diceStart, diceEnd))
            {
                case DiceClauseKind.Damage:
                    return modifiers.DiceModifier + modifiers.DamageDiceModifier;
                case DiceClauseKind.Healing:
                    return modifiers.DiceModifier + modifiers.HealingModifier;
                default:
                    return modifiers.DiceModifier;
            }
        }

        /// <summary>先看骰子后面到标点为止的关键词，再回看前面同一分句；取最近的一个。</summary>
        private static DiceClauseKind ClassifyDiceClause(string line, int diceStart, int diceEnd)
        {
            int forwardEnd = diceEnd;
            while (forwardEnd < line.Length && !IsClauseDelimiter(line[forwardEnd]))
            {
                forwardEnd++;
            }

            int damage = IndexOfAny(line, diceEnd, forwardEnd, DamageKeywords);
            int healing = IndexOfAny(line, diceEnd, forwardEnd, HealingKeywords);
            if (damage >= 0 || healing >= 0)
            {
                return healing >= 0 && (damage < 0 || healing < damage)
                    ? DiceClauseKind.Healing
                    : DiceClauseKind.Damage;
            }

            int backwardStart = diceStart;
            while (backwardStart > 0 && !IsClauseDelimiter(line[backwardStart - 1]))
            {
                backwardStart--;
            }

            damage = LastIndexOfAny(line, backwardStart, diceStart, DamageKeywords);
            healing = LastIndexOfAny(line, backwardStart, diceStart, HealingKeywords);
            if (damage >= 0 || healing >= 0)
            {
                return healing >= 0 && (damage < 0 || healing > damage)
                    ? DiceClauseKind.Healing
                    : DiceClauseKind.Damage;
            }

            return DiceClauseKind.Generic;
        }

        private static bool IsClauseDelimiter(char ch)
        {
            return ch == '，' || ch == '。' || ch == '；' || ch == '、' ||
                   ch == ',' || ch == '.' || ch == ';' || ch == '\n' ||
                   ch == '和' || ch == '与' || ch == '并' ||
                   ch == '（' || ch == '）' || ch == '(' || ch == ')';
        }

        private static int IndexOfAny(string text, int start, int end, string[] keywords)
        {
            int best = -1;
            for (int i = 0; i < keywords.Length; i++)
            {
                int found = text.IndexOf(keywords[i], start, end - start, StringComparison.Ordinal);
                if (found >= 0 && (best < 0 || found < best))
                {
                    best = found;
                }
            }

            return best;
        }

        private static int LastIndexOfAny(string text, int start, int end, string[] keywords)
        {
            if (end <= start)
            {
                return -1;
            }

            int best = -1;
            for (int i = 0; i < keywords.Length; i++)
            {
                int found = text.LastIndexOf(keywords[i], end - 1, end - start, StringComparison.Ordinal);
                if (found >= 0 && found > best)
                {
                    best = found;
                }
            }

            return best;
        }

        /// <summary>识别「1d8 / 2D20 / Xd4 / d6」；不把 id1008 这类编号当成骰子。</summary>
        private static bool TryReadDiceExpression(string text, int index, out int length)
        {
            length = 0;
            if (index < 0 || index >= text.Length)
            {
                return false;
            }

            if (index > 0)
            {
                char previous = text[index - 1];
                if ((previous >= 'a' && previous <= 'z') ||
                    (previous >= 'A' && previous <= 'Z') ||
                    (previous >= '0' && previous <= '9'))
                {
                    return false;
                }
            }

            int scan = index;
            if (text[scan] == 'X' || text[scan] == 'x')
            {
                scan++;
            }
            else
            {
                while (scan < text.Length && text[scan] >= '0' && text[scan] <= '9')
                {
                    scan++;
                }
            }

            if (scan >= text.Length || (text[scan] != 'd' && text[scan] != 'D'))
            {
                return false;
            }

            scan++;
            int faceStart = scan;
            while (scan < text.Length && text[scan] >= '0' && text[scan] <= '9')
            {
                scan++;
            }

            if (scan == faceStart)
            {
                return false;
            }

            length = scan - index;
            return true;
        }

        private static bool HasSignedNumberAt(string text, int index)
        {
            return index + 1 < text.Length &&
                   (text[index] == '+' || text[index] == '-') &&
                   text[index + 1] >= '0' && text[index + 1] <= '9';
        }

        /// <summary>
        /// 效果正文：优先用设计稿原文（<see cref="CardDesignText"/>，多行）；表里没有的珍宝
        /// （事件专属珍宝）退回按效果数据拼出来的单行文案。传入修正上下文时把当前修正写进骰子表达式。
        /// </summary>
        public static string Description(
            CardDefinition card,
            int? ownedTotalValue = null,
            CardModifierContext? modifiers = null)
        {
            IReadOnlyList<string> designLines = CardDesignText.Lines(card);
            if (designLines.Count == 0)
            {
                return GeneratedDescription(card, modifiers);
            }

            CardModifierContext context = modifiers ?? CardModifierContext.ForDefinition(card);
            List<string> formatted = new List<string>(designLines.Count);
            for (int index = 0; index < designLines.Count; index++)
            {
                formatted.Add(FormatDynamicLine(card, designLines[index], ownedTotalValue, context));
            }

            return string.Join("\n", formatted);
        }

        /// <summary>按效果数据拼出来的一行正文，只用于兜底。</summary>
        public static string GeneratedDescription(
            CardDefinition card,
            CardModifierContext? modifiers = null)
        {
            if (card == null)
            {
                return string.Empty;
            }

            List<string> parts = new List<string>();
            foreach (CardEffect effect in card.ActiveEffects)
            {
                parts.Add(Effect(effect));
            }

            foreach (AuraDefinition aura in card.Auras)
            {
                parts.Add(string.Concat("光环：", Aura(aura)));
            }

            foreach (PassiveDefinition passive in card.Passives)
            {
                // 出售类被动在战斗中永不触发（棋盘层按 id 结算），行文交给 BoardNote。
                if (passive.Trigger == PassiveTrigger.CardSold)
                {
                    continue;
                }

                parts.Add(string.Concat("被动：", Passive(passive)));
            }

            string note = BoardNote(card);
            if (note.Length > 0)
            {
                parts.Add(note);
            }

            CardModifierContext context = modifiers ?? CardModifierContext.ForDefinition(card);
            if (!context.IsZero)
            {
                for (int index = 0; index < parts.Count; index++)
                {
                    parts[index] = AppendDiceModifiers(parts[index], context);
                }
            }

            return string.Join("\n", parts);
        }

        /// <summary>悬停窗底部的词条解释：区分战斗内临时「摧毁」与棋盘层「永久摧毁」。</summary>
        public static IReadOnlyList<string> Glossary(CardDefinition card)
        {
            List<string> lines = new List<string>();
            string text = Description(card);
            if (string.IsNullOrEmpty(text))
            {
                return lines;
            }

            if (text.Contains("中毒") || text.Contains("剧毒"))
            {
                lines.Add("中毒：每秒失去「层数」点生命，无视护盾。");
            }

            if (text.Contains("灼烧") || text.Contains("燃烧"))
            {
                lines.Add("灼烧：每 0.5 秒受到「层数」点伤害，随后层数 −1。");
            }

            if (CardKeywords.ContainsKeyword(text, "再生"))
            {
                lines.Add("再生：每秒恢复「层数」点生命。");
            }

            if (text.Contains("护盾") || text.Contains("格挡"))
            {
                lines.Add("护盾：先于生命被扣除，战斗结束后清零。");
            }

            if (text.Contains("充能"))
            {
                lines.Add("充能：立刻把冷却读秒推进 N 秒。");
            }

            if (text.Contains("加速"))
            {
                lines.Add("加速：持续期间冷却读秒速度翻倍。");
            }

            if (text.Contains("缓速"))
            {
                lines.Add("缓速：持续期间冷却读秒速度减半。");
            }

            if (text.Contains("多重释放") || text.Contains("额外施放"))
            {
                lines.Add("多重释放：冷却走完后连续施放 N 次。");
            }

            if (CardKeywords.ContainsKeyword(text, "删除"))
            {
                lines.Add("删除：将指定珍宝移出你的栏位。");
            }

            if (CardKeywords.ContainsKeyword(text, "召回"))
            {
                lines.Add("召回：获得指定珍宝。");
            }

            if (text.Contains("吸血"))
            {
                lines.Add("吸血：此珍宝造成主动攻击伤害时，回复等量生命。");
            }

            return lines;
        }

        public static EffectActivationScope LineActivationScope(CardDefinition card, string line)
        {
            if (card == null || string.IsNullOrWhiteSpace(line))
            {
                return EffectActivationScope.None;
            }

            string trimmed = line.Trim();
            if (string.Equals(card.BaseId, "id064", StringComparison.Ordinal) ||
                string.Equals(trimmed, "无法出售。", StringComparison.Ordinal) ||
                string.Equals(trimmed, "无法出售", StringComparison.Ordinal) ||
                trimmed.StartsWith("消耗品：", StringComparison.Ordinal) ||
                trimmed.StartsWith("消耗品:", StringComparison.Ordinal) ||
                IsActiveOnlyLine(card, trimmed))
            {
                return EffectActivationScope.None;
            }

            if (IsBoardRuleLine(trimmed))
            {
                return EffectActivationScope.Always;
            }

            if (card.Scope == CardScope.BattleOnly)
            {
                return EffectActivationScope.EquippedOnly;
            }

            bool hasCombatEffect =
                (card.ActiveEffects != null && card.ActiveEffects.Count > 0) ||
                (card.Auras != null && card.Auras.Count > 0) ||
                HasCombatPassive(card.Passives);
            return hasCombatEffect
                ? EffectActivationScope.EquippedOnly
                : EffectActivationScope.Always;
        }

        public static string ActivationLabel(EffectActivationScope scope)
        {
            switch (scope)
            {
                case EffectActivationScope.Always:
                    return "随时生效";
                case EffectActivationScope.EquippedOnly:
                    return "装配时生效";
                default:
                    return string.Empty;
            }
        }

        public static string ActivationSuffix(CardDefinition card, string line, bool bold = true)
        {
            string label = ActivationLabel(LineActivationScope(card, line));
            if (string.IsNullOrEmpty(label))
            {
                return string.Empty;
            }

            return bold
                ? string.Concat("  <b>", label, "</b>")
                : string.Concat("  ", label);
        }

        public static string AppendActivationHint(CardDefinition card, string line, bool bold = true)
        {
            if (string.IsNullOrEmpty(line))
            {
                return string.Empty;
            }

            return string.Concat(line, ActivationSuffix(card, line, bold));
        }

        public static string DescriptionWithActivation(
            CardDefinition card,
            bool bold = true,
            int? ownedTotalValue = null,
            CardModifierContext? modifiers = null)
        {
            IReadOnlyList<string> designLines = CardDesignText.Lines(card);
            if (designLines.Count > 0)
            {
                CardModifierContext designContext = modifiers ?? CardModifierContext.ForDefinition(card);
                List<string> formatted = new List<string>(designLines.Count);
                for (int index = 0; index < designLines.Count; index++)
                {
                    string dynamicLine = FormatDynamicLine(
                        card, designLines[index], ownedTotalValue, designContext);
                    formatted.Add(AppendActivationHint(card, dynamicLine, bold));
                }

                return string.Join("\n", formatted);
            }

            if (card == null)
            {
                return string.Empty;
            }

            CardModifierContext context = modifiers ?? CardModifierContext.ForDefinition(card);
            List<string> parts = new List<string>();
            foreach (CardEffect effect in card.ActiveEffects)
            {
                parts.Add(AppendDiceModifiers(Effect(effect), context));
            }

            foreach (AuraDefinition aura in card.Auras)
            {
                parts.Add(AppendActivationHint(
                    card,
                    AppendDiceModifiers(string.Concat("光环：", Aura(aura)), context),
                    bold));
            }

            foreach (PassiveDefinition passive in card.Passives)
            {
                if (passive.Trigger == PassiveTrigger.CardSold)
                {
                    continue;
                }

                parts.Add(AppendActivationHint(
                    card,
                    AppendDiceModifiers(string.Concat("被动：", Passive(passive)), context),
                    bold));
            }

            string note = BoardNote(card);
            if (note.Length > 0)
            {
                parts.Add(AppendActivationHint(
                    card, AppendDiceModifiers(note, context), bold));
            }

            return string.Join("\n", parts);
        }

        private static bool IsActiveOnlyLine(CardDefinition card, string line)
        {
            if (line.StartsWith("主动：", StringComparison.Ordinal) ||
                line.StartsWith("主动:", StringComparison.Ordinal))
            {
                return true;
            }

            // 铜锣烧第一行无「主动：」前缀但属于冷却触发的主动治疗效果。
            if (card != null &&
                string.Equals(card.BaseId, "id027", StringComparison.Ordinal) &&
                line.StartsWith("恢复", StringComparison.Ordinal))
            {
                return true;
            }

            return false;
        }

        private static bool HasCombatPassive(IReadOnlyList<PassiveDefinition> passives)
        {
            if (passives == null)
            {
                return false;
            }

            for (int index = 0; index < passives.Count; index++)
            {
                if (passives[index] != null && passives[index].Trigger != PassiveTrigger.CardSold)
                {
                    return true;
                }
            }

            return false;
        }

        private static bool IsBoardRuleLine(string line)
        {
            bool hasSellTrigger =
                line.Contains("出售时") ||
                line.Contains("被出售") ||
                line.Contains("出售废料") ||
                line.Contains("出售珍宝") ||
                line.Contains("出售卡牌") ||
                line.Contains("卖掉") ||
                line.Contains("商店出售");
            return hasSellTrigger ||
                   line.Contains("移动骰") ||
                   line.Contains("战斗外") ||
                   line.Contains("商店") ||
                   line.Contains("每回合") ||
                   line.Contains("回合开始") ||
                   line.Contains("回合结束") ||
                   line.Contains("每经过1回合") ||
                   line.Contains("每轮结束") ||
                   line.Contains("奖励地块") ||
                   line.Contains("事件地块") ||
                   line.Contains("行动掷骰") ||
                   line.Contains("经过的任何地块") ||
                   line.Contains("每次战斗后") ||
                   line.Contains("删除你预备栏") ||
                   line.Contains("价值+") ||
                   line.Contains("价值根据");
        }
    }
}
