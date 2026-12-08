namespace ProjectArtOfAll.Core.Events
{
    public enum StatusKind
    {
        Poison = 0,
        Burn = 1,
        Regeneration = 2,
        Shield = 3
    }

    public enum CombatEndReason
    {
        Knockout = 0,
        TimeoutKnockout = 1,
        HardTimeoutDraw = 2
    }

    public sealed class CombatStartedEvent : GameEvent
    {
        public CombatStartedEvent(ulong seed)
        {
            Seed = seed;
        }

        public ulong Seed { get; }
    }

    public sealed class CardCastEvent : GameEvent
    {
        public CardCastEvent(int playerId, int column, int cardUid)
        {
            PlayerId = playerId;
            Column = column;
            CardUid = cardUid;
        }

        public int PlayerId { get; }

        /// <summary>施放时这张牌在战斗栏里的最左列号（中间可以留空）。</summary>
        public int Column { get; }

        public int CardUid { get; }
    }

    /// <summary>
    /// A card's cooldown length changed for the rest of this battle (链锯).
    /// The playback layer uses this instead of the immutable definition value.
    /// </summary>
    public sealed class CooldownChangedEvent : GameEvent
    {
        public CooldownChangedEvent(int playerId, int cardUid, int cooldownTicks)
        {
            PlayerId = playerId;
            CardUid = cardUid;
            CooldownTicks = cooldownTicks;
        }

        public int PlayerId { get; }
        public int CardUid { get; }
        public int CooldownTicks { get; }
    }

    public sealed class DamageDealtEvent : GameEvent
    {
        public DamageDealtEvent(
            int sourcePlayerId,
            int targetPlayerId,
            int amount,
            int shieldAbsorbed,
            bool ignoresShield)
        {
            SourcePlayerId = sourcePlayerId;
            TargetPlayerId = targetPlayerId;
            Amount = amount;
            ShieldAbsorbed = shieldAbsorbed;
            IgnoresShield = ignoresShield;
        }

        public int SourcePlayerId { get; }
        public int TargetPlayerId { get; }
        public int Amount { get; }
        public int ShieldAbsorbed { get; }
        public bool IgnoresShield { get; }
    }

    public sealed class ShieldGainedEvent : GameEvent
    {
        public ShieldGainedEvent(int playerId, int amount)
        {
            PlayerId = playerId;
            Amount = amount;
        }

        public int PlayerId { get; }
        public int Amount { get; }
    }

    public sealed class StatusAppliedEvent : GameEvent
    {
        public StatusAppliedEvent(int playerId, StatusKind status, int layers)
        {
            PlayerId = playerId;
            Status = status;
            Layers = layers;
        }

        public int PlayerId { get; }
        public StatusKind Status { get; }
        public int Layers { get; }
    }

    /// <summary>充能：一张牌被瞬间推进了 <see cref="Ticks"/> 的读秒。</summary>
    public sealed class ChargeAppliedEvent : GameEvent
    {
        public ChargeAppliedEvent(int playerId, int cardUid, int ticks, int sourceCardUid)
        {
            PlayerId = playerId;
            CardUid = cardUid;
            Ticks = ticks;
            SourceCardUid = sourceCardUid;
        }

        public int PlayerId { get; }
        public int CardUid { get; }
        public int Ticks { get; }

        /// <summary>-1 when the charge came from a passive instead of a cast card.</summary>
        public int SourceCardUid { get; }
    }

    public sealed class HasteAppliedEvent : GameEvent
    {
        public HasteAppliedEvent(int playerId, int cardUid, int durationTicks)
        {
            PlayerId = playerId;
            CardUid = cardUid;
            DurationTicks = durationTicks;
        }

        public int PlayerId { get; }
        public int CardUid { get; }
        public int DurationTicks { get; }
    }

    public sealed class SlowAppliedEvent : GameEvent
    {
        public SlowAppliedEvent(int playerId, int cardUid, int durationTicks, int sourceCardUid)
        {
            PlayerId = playerId;
            CardUid = cardUid;
            DurationTicks = durationTicks;
            SourceCardUid = sourceCardUid;
        }

        public int PlayerId { get; }
        public int CardUid { get; }
        public int DurationTicks { get; }

        /// <summary>-1 when the slow came from a passive instead of a cast card.</summary>
        public int SourceCardUid { get; }
    }

    public sealed class CardDestroyedEvent : GameEvent
    {
        public CardDestroyedEvent(int playerId, int cardUid)
        {
            PlayerId = playerId;
            CardUid = cardUid;
        }

        public int PlayerId { get; }
        public int CardUid { get; }
    }

    public sealed class CardRepairedEvent : GameEvent
    {
        public CardRepairedEvent(int playerId, int cardUid)
        {
            PlayerId = playerId;
            CardUid = cardUid;
        }

        public int PlayerId { get; }
        public int CardUid { get; }
    }

    public sealed class CombatEndedEvent : GameEvent
    {
        public CombatEndedEvent(int winnerPlayerId, CombatEndReason reason)
        {
            WinnerPlayerId = winnerPlayerId;
            Reason = reason;
        }

    /// <summary>-1 means a draw.</summary>
        public int WinnerPlayerId { get; }
        public CombatEndReason Reason { get; }
    }

    /// <summary>战斗内牌（如破碎之刃）为拥有者赚取的碎片，在战后统一结算。</summary>
    public sealed class CombatShardsGainedEvent : GameEvent
    {
        public CombatShardsGainedEvent(int playerId, int cardUid, int amount)
        {
            PlayerId = playerId;
            CardUid = cardUid;
            Amount = amount;
        }

        public int PlayerId { get; }
        public int CardUid { get; }
        public int Amount { get; }
    }

    /// <summary>战斗内最大生命值发生变动（储蓄金 / 母体等）。</summary>
    public sealed class MaxHealthChangedEvent : GameEvent
    {
        public MaxHealthChangedEvent(int playerId, int maximumHealth, int health)
        {
            PlayerId = playerId;
            MaximumHealth = maximumHealth;
            Health = health;
        }

        public int PlayerId { get; }
        public int MaximumHealth { get; }
        public int Health { get; }
    }

    /// <summary>战斗内牌（如红色休止符）为拥有者累计战斗外掷骰修正。</summary>
    public sealed class CombatNonCombatRollBonusEvent : GameEvent
    {
        public CombatNonCombatRollBonusEvent(int playerId, int cardUid, int modifier, int charges)
        {
            PlayerId = playerId;
            CardUid = cardUid;
            Modifier = modifier;
            Charges = charges;
        }

        public int PlayerId { get; }
        public int CardUid { get; }
        public int Modifier { get; }
        public int Charges { get; }
    }

    /// <summary>荆棘冠首次降至0生命触发复活暂停。</summary>
    public sealed class CombatReviveStartedEvent : GameEvent
    {
        public CombatReviveStartedEvent(int playerId, int cardUid, int durationTicks)
        {
            PlayerId = playerId;
            CardUid = cardUid;
            DurationTicks = durationTicks;
        }

        public int PlayerId { get; }
        public int CardUid { get; }
        public int DurationTicks { get; }
    }

    /// <summary>复活结束：清空异常、回满生命、所有技能冷却重算，并将触发牌替换为关联珍宝。</summary>
    public sealed class CombatReviveCompletedEvent : GameEvent
    {
        public CombatReviveCompletedEvent(
            int playerId,
            int oldCardUid,
            int newCardUid,
            string newCardId,
            int column,
            int restoredHealth)
        {
            PlayerId = playerId;
            OldCardUid = oldCardUid;
            NewCardUid = newCardUid;
            NewCardId = newCardId;
            Column = column;
            RestoredHealth = restoredHealth;
        }

        public int PlayerId { get; }
        public int OldCardUid { get; }
        public int NewCardUid { get; }
        public string NewCardId { get; }
        public int Column { get; }
        public int RestoredHealth { get; }
    }

    /// <summary>战斗内某一方的中毒/灼烧异常被清空（如复活时）。</summary>
    public sealed class CombatDebuffsClearedEvent : GameEvent
    {
        public CombatDebuffsClearedEvent(int playerId)
        {
            PlayerId = playerId;
        }

        public int PlayerId { get; }
    }
}
