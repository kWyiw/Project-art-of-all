using System;
using ProjectArtOfAll.Core.Rng;

namespace ProjectArtOfAll.Core.Cards
{
    /// <summary>
    /// Every atomic effect the card list needs. The combat resolver dispatches on these;
    /// adding a card must never require a new C# class.
    /// </summary>
    public enum EffectOp
    {
        DealDamage = 0,
        GainShield = 1,
        ApplyPoison = 2,
        ApplyBurn = 3,
        ApplyRegeneration = 4,
        Heal = 5,
        Charge = 6,
        Haste = 7,
        Slow = 8,
        MultiCast = 9,
        DestroySelf = 10,
        ModifyValue = 11,

        /// <summary>粉碎机 / 热熔切割器: add whole dice to this card's rolls.</summary>
        ModifyDiceCount = 12,

        /// <summary>特种橡胶: every shield this side gains is +N.</summary>
        ModifyShieldBonus = 13,

        /// <summary>Compound / Torch / Titan: raise this card's dice modifier for this battle.</summary>
        ModifyDiceModifier = 14,

        /// <summary>Placeholder 5: raise only this card's shield modifier.</summary>
        ModifyCardShieldBonus = 15,

        /// <summary>Chainsaw: halve the remaining cooldown after its first cast.</summary>
        HalveCurrentCooldownOnce = 16,

        /// <summary>破碎之刃: gain Shards directly on cast.</summary>
        GainShards = 17,

        /// <summary>储蓄金: increase max health at battle start.</summary>
        IncreaseMaxHealth = 18,

        /// <summary>氪金游戏机: reduce cooldown ticks per matching card in the bag.</summary>
        ReduceCooldownPerBagTag = 19,

        /// <summary>占位符A2: grant +1 modifier to the owner's next out-of-combat dice roll.</summary>
        GrantNextNonCombatRollBonus = 20,

        /// <summary>原初黑仗: direct damage to health, ignoring shield.</summary>
        DealTrueDamage = 21,

        /// <summary>书页左翼: randomly apply one implemented debuff (Poison or Burn).</summary>
        ApplyRandomDebuff = 22,

        /// <summary>树叶右翼: randomly double one active implemented debuff on enemy.</summary>
        DoubleRandomDebuff = 23,

        /// <summary>洁白法典: double all implemented debuffs currently on enemy.</summary>
        DoubleAllDebuffs = 24,

        /// <summary>荆棘冠: revive at 0 HP after pause animation and transform into another card.</summary>
        ReviveAndTransform = 25,

        /// <summary>圣盾系统: double this card's dice count for the rest of this battle.</summary>
        DoubleDiceCount = 26,

        /// <summary>百万英镑: reduce cooldown ticks per X value of all owned cards.</summary>
        ReduceCooldownPerOwnedValue = 27,

        /// <summary>不屈之证: on lethal damage, destroy this card and restore % of max health.</summary>
        DestroySelfAndHealPercent = 28,

        /// <summary>超级修复: repair one destroyed own card in battle.</summary>
        RepairCard = 29,

        /// <summary>超级修复: add per-die damage modifier to this card for the rest of battle.</summary>
        ModifyDamageDiceModifier = 30
    }

    /// <summary>Who or what an effect lands on.</summary>
    public enum EffectTarget
    {
        Enemy = 0,
        Self = 1,
        SelfCard = 2,
        RandomOwnCard = 3,
        RandomEnemyCard = 4,

        /// <summary>Both neighbours of the source card (发电机).</summary>
        AdjacentOwnCards = 5,

        /// <summary>All non-destroyed enemy battle cards.</summary>
        AllEnemyCards = 6,

        /// <summary>All non-destroyed own active battle cards.</summary>
        AllOwnActiveCards = 7,

        /// <summary>The card immediately to the right of the source card (百万英镑).</summary>
        AdjacentRightOwnCard = 8
    }

    public enum AmountKind
    {
        Constant = 0,
        Dice = 1,
        ValueScaledDice = 2,
        CardValue = 3,
        TriggerAmount = 4
    }

    /// <summary>
    /// An immutable amount description. Value-scaled dice read the card's current value
    /// (铜锣烧 Xd4, 黄金战车 Xd6), so the same card grows as its value grows.
    /// </summary>
    public readonly struct EffectAmount
    {
        private EffectAmount(AmountKind kind, int count, int faces, int constant)
        {
            Kind = kind;
            Count = count;
            Faces = faces;
            Constant = constant;
        }

        public AmountKind Kind { get; }
        public int Count { get; }
        public int Faces { get; }
        public int Constant { get; }

        public static EffectAmount Flat(int value)
        {
            if (value < 0)
            {
                throw new ArgumentOutOfRangeException(nameof(value));
            }

            return new EffectAmount(AmountKind.Constant, 0, 2, value);
        }

        public static EffectAmount Dice(int count, int faces)
        {
            if (count < 0)
            {
                throw new ArgumentOutOfRangeException(nameof(count));
            }

            if (faces < 2)
            {
                throw new ArgumentOutOfRangeException(nameof(faces));
            }

            return new EffectAmount(AmountKind.Dice, count, faces, 0);
        }

        /// <summary>XdF where X is the card's current value (minimum one die).</summary>
        public static EffectAmount ValueDice(int faces)
        {
            if (faces < 2)
            {
                throw new ArgumentOutOfRangeException(nameof(faces));
            }

            return new EffectAmount(AmountKind.ValueScaledDice, 0, faces, 0);
        }

        /// <summary>Uses the card's current value multiplied by <paramref name="multiplier"/>.</summary>
        public static EffectAmount FromCardValue(int multiplier = 1)
        {
            if (multiplier < 1)
            {
                throw new ArgumentOutOfRangeException(nameof(multiplier));
            }

            return new EffectAmount(AmountKind.CardValue, 0, 0, multiplier);
        }

        /// <summary>Uses the amount carried by the event that triggered this passive.</summary>
        public static EffectAmount FromTriggerAmount()
        {
            return new EffectAmount(AmountKind.TriggerAmount, 0, 0, 0);
        }

        public int DiceCountFor(int value)
        {
            switch (Kind)
            {
                case AmountKind.ValueScaledDice:
                    return Math.Max(1, value);
                case AmountKind.Dice:
                    return Count;
                default:
                    return 0;
            }
        }

        public bool IsDice =>
            Kind == AmountKind.Dice || Kind == AmountKind.ValueScaledDice;

        /// <summary>
        /// Rolls the amount. Per-die modifiers clamp inside [1, faces] as the rules require
        /// (d6 roll 6 with +1 is still 6; roll 1 with -1 is still 1).
        /// </summary>
        public int Roll(
            Pcg32 rng,
            int value,
            int perDieModifier = 0,
            bool forceMaximum = false,
            int extraDice = 0)
        {
            if (Kind == AmountKind.CardValue)
            {
                int multiplier = Constant > 0 ? Constant : 1;
                return Math.Max(0, value * multiplier);
            }

            if (!IsDice)
            {
                return Constant;
            }

            if (rng == null)
            {
                throw new ArgumentNullException(nameof(rng));
            }

            int dice = DiceCountFor(value) + Math.Max(0, extraDice);
            int total = 0;
            for (int die = 0; die < dice; die++)
            {
                int rolled = forceMaximum
                    ? Faces
                    : rng.NextInt(1, Faces + 1) + perDieModifier;
                total += Math.Max(1, Math.Min(Faces, rolled));
            }

            return total;
        }
    }

    /// <summary>One atomic effect entry in a card's active or passive list.</summary>
    public sealed class CardEffect
    {
        public CardEffect(
            EffectOp operation,
            EffectAmount amount,
            EffectTarget target,
            CardTag requiredTag = CardTag.None,
            int cardCount = 1,
            int durationTicks = 0,
            EffectOp? requiredActiveOp = null,
            string replacementCardId = null)
        {
            if (cardCount < 0)
            {
                throw new ArgumentOutOfRangeException(nameof(cardCount));
            }

            if (durationTicks < 0)
            {
                throw new ArgumentOutOfRangeException(nameof(durationTicks));
            }

            Operation = operation;
            Amount = amount;
            Target = target;
            RequiredTag = requiredTag;
            CardCount = cardCount;
            DurationTicks = durationTicks;
            RequiredActiveOp = requiredActiveOp;
            ReplacementCardId = replacementCardId;
        }

        public EffectOp Operation { get; }
        public EffectAmount Amount { get; }
        public EffectTarget Target { get; }
        public CardTag RequiredTag { get; }
        public int CardCount { get; }
        public int DurationTicks { get; }
        public EffectOp? RequiredActiveOp { get; }
        public string ReplacementCardId { get; }

        public override string ToString()
        {
            return RequiredTag == CardTag.None
                ? $"{Operation}({Amount.Kind})"
                : $"{Operation}({Amount.Kind},{RequiredTag})";
        }
    }

    /// <summary>Events a passive can subscribe to. Mirrors the R-EVT-002 event list.</summary>
    public enum PassiveTrigger
    {
        BattleStart = 0,
        OwnCardCast = 1,
        AnyCardCast = 2,
        SlowApplied = 3,
        HasteApplied = 4,
        ChargeApplied = 5,
        BurnApplied = 6,
        DamageDealt = 7,
        DamageTaken = 8,
        ShieldGained = 9,

        /// <summary>棋盘层事件；战斗中不会触发（幸运饼干）。</summary>
        CardSold = 10,
        PoisonApplied = 11,
        EnemyCardCast = 12,

        /// <summary>敌人每次攻击（造成伤害结算）时触发。</summary>
        EnemyAttack = 13,

        /// <summary>生命值首次降至 0 时触发复活。</summary>
        FirstLethal = 14,

        /// <summary>战斗中任一珍宝被摧毁时触发（超级修复）。</summary>
        CardDestroyed = 15
    }

    /// <summary>
    /// A passive watcher on the owner's card. Passives never occupy the cooldown loop and
    /// never fire from their own card being cast unless <see cref="OwnSourceOnly"/> is false.
    /// </summary>
    public sealed class PassiveDefinition
    {
        public PassiveDefinition(
            PassiveTrigger trigger,
            CardEffect effect,
            CardTag castTag = CardTag.None,
            bool ownSideOnly = true,
            bool requiresAdjacentSource = false,
            bool excludesSource = false,
            bool sourceCardOnly = false,
            bool targetCardOnly = false,
            bool oncePerBattle = false,
            bool requiresRightAdjacentSource = false,
            int? minOwnerHealthExclusive = null,
            int? maxOwnerHealthExclusive = null,
            int? minOwnerShieldExclusive = null,
            int requiredAccumulatedTicks = 0)
        {
            if (requiredAccumulatedTicks < 0)
            {
                throw new ArgumentOutOfRangeException(nameof(requiredAccumulatedTicks));
            }

            Trigger = trigger;
            Effect = effect ?? throw new ArgumentNullException(nameof(effect));
            CastTag = castTag;
            OwnSideOnly = ownSideOnly;
            RequiresAdjacentSource = requiresAdjacentSource;
            ExcludesSource = excludesSource;
            SourceCardOnly = sourceCardOnly;
            TargetCardOnly = targetCardOnly;
            OncePerBattle = oncePerBattle;
            RequiresRightAdjacentSource = requiresRightAdjacentSource;
            MinOwnerHealthExclusive = minOwnerHealthExclusive;
            MaxOwnerHealthExclusive = maxOwnerHealthExclusive;
            MinOwnerShieldExclusive = minOwnerShieldExclusive;
            RequiredAccumulatedTicks = requiredAccumulatedTicks;
        }

        public PassiveTrigger Trigger { get; }
        public CardEffect Effect { get; }
        public CardTag CastTag { get; }
        public bool OwnSideOnly { get; }
        public bool RequiresAdjacentSource { get; }

        /// <summary>企鹅: 「使用其他伙伴或食物时」——触发的牌本身不能是这张牌。</summary>
        public bool ExcludesSource { get; }

        /// <summary>Compound / Torch / Chainsaw: only an event caused by this same card.</summary>
        public bool SourceCardOnly { get; }

        /// <summary>Compound: only when this same card receives the haste.</summary>
        public bool TargetCardOnly { get; }

        /// <summary>Chainsaw: the passive can fire only once in one battle.</summary>
        public bool OncePerBattle { get; }

        /// <summary>占位符8: only triggered by the card immediately to the right.</summary>
        public bool RequiresRightAdjacentSource { get; }

        /// <summary>Optional owner HP > threshold guard.</summary>
        public int? MinOwnerHealthExclusive { get; }

        /// <summary>Optional owner HP &lt; threshold guard.</summary>
        public int? MaxOwnerHealthExclusive { get; }

        /// <summary>Optional owner Shield > threshold guard.</summary>
        public int? MinOwnerShieldExclusive { get; }

        /// <summary>Optional tick threshold (e.g. 180 ticks = 3s accumulated slow) before firing.</summary>
        public int RequiredAccumulatedTicks { get; }
    }
}
