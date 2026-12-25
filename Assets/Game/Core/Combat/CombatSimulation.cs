using System;
using System.Collections.Generic;
using System.Linq;
using ProjectArtOfAll.Core.Cards;
using ProjectArtOfAll.Core.Events;
using ProjectArtOfAll.Core.Rng;

namespace ProjectArtOfAll.Core.Combat
{
    /// <summary>
    /// Deterministic 60 Hz automatic combat. It returns state changes and events only;
    /// it never references Unity time, scenes or rendering objects.
    /// </summary>
    public sealed class CombatSimulation
    {
        public const int TicksPerSecond = 60;
        public const int TimeoutStartTick = 1200;
        public const int EndgameMaxCombatTicks = 2400;
        public const int HardDrawTick = 3600;
        public const int TimeoutIntervalTicks = 6;
        public const int MaxStatusLayers = 999999;

        /// <summary>被动之间可以互相触发，超过这个深度就丢弃后续触发，防止反馈环。</summary>
        private const int MaxPassiveDepth = 8;

        private readonly struct PendingRevive
        {
            public PendingRevive(
                CombatantRuntime side,
                CombatCardRuntime card,
                string replacementCardId)
            {
                Side = side;
                Card = card;
                ReplacementCardId = replacementCardId;
            }

            public CombatantRuntime Side { get; }
            public CombatCardRuntime Card { get; }
            public string ReplacementCardId { get; }
        }

        private readonly BattleSnapshot battleSnapshot;
        private readonly CombatantRuntime left;
        private readonly CombatantRuntime right;
        private readonly GameEventBus eventBus = new GameEventBus();
        private readonly AuraResolver auraResolver = new AuraResolver();
        private readonly EffectResolver effectResolver;
        private readonly bool isEndgameAnomaly;
        private int combatClockTicks;
        private int revivePauseRemainingTicks;
        private CombatEndReason? pendingPostReviveKnockoutReason;
        private readonly List<PendingRevive> pendingRevives = new List<PendingRevive>();
        private int passiveDepth;
        private int nextCastSequence;
        private int activeCastSequence;
        private int rightDamageTaken;

        public CombatSimulation(BattleSnapshot snapshot, ulong seed)
        {
            if (snapshot == null)
            {
                throw new ArgumentNullException(nameof(snapshot));
            }

            battleSnapshot = snapshot;
            left = new CombatantRuntime(snapshot.Left);
            right = new CombatantRuntime(snapshot.Right);
            isEndgameAnomaly = snapshot.Right != null &&
                               (snapshot.Right.IsEndgameAnomaly || snapshot.Right.IsUnknownHealth);
            Rng = new Pcg32(seed, 0x434F4D424154UL);
            effectResolver = new EffectResolver(auraResolver);

            eventBus.Publish(0L, new CombatStartedEvent(seed));

            // 事件增益里「开战即得护盾」的部分（R-EVT-003）先结算，再跑战斗开始被动。
            if (left.Shield > 0)
            {
                eventBus.Publish(0L, new ShieldGainedEvent(left.PlayerId, left.Shield));
                TriggerPassives(
                    left,
                    null,
                    PassiveTrigger.ShieldGained,
                    CardTag.None,
                    triggerAmount: left.Shield);
            }

            if (right.Shield > 0)
            {
                eventBus.Publish(0L, new ShieldGainedEvent(right.PlayerId, right.Shield));
                TriggerPassives(
                    right,
                    null,
                    PassiveTrigger.ShieldGained,
                    CardTag.None,
                    triggerAmount: right.Shield);
            }

            TriggerPassives(left, null, PassiveTrigger.BattleStart, CardTag.None);
            TriggerPassives(right, null, PassiveTrigger.BattleStart, CardTag.None);
        }

        public int Tick { get; private set; }
        public bool IsFinished { get; private set; }
        public CombatResult Result { get; private set; }
        public GameEventBus Events => eventBus;
        internal Pcg32 Rng { get; }
        internal CombatantRuntime Left => left;
        internal CombatantRuntime Right => right;

        public void TickOnce()
        {
            if (IsFinished)
            {
                return;
            }

            if (revivePauseRemainingTicks > 0)
            {
                revivePauseRemainingTicks--;
                if (revivePauseRemainingTicks == 0)
                {
                    CompletePendingRevive();
                    CombatEndReason postReviveReason =
                        pendingPostReviveKnockoutReason ?? CombatEndReason.Knockout;
                    pendingPostReviveKnockoutReason = null;
                    if (TryFinishFromKnockout(postReviveReason))
                    {
                        return;
                    }
                }

                Tick++;
                return;
            }

            if (combatClockTicks >= HardDrawTick || Tick >= HardDrawTick + 1200)
            {
                FinishBattle(
                    isEndgameAnomaly ? left.PlayerId : -1,
                    CombatEndReason.HardTimeoutDraw);
                return;
            }

            if (isEndgameAnomaly && combatClockTicks >= EndgameMaxCombatTicks)
            {
                FinishBattle(left.PlayerId, CombatEndReason.TimeoutKnockout);
                return;
            }

            AdvanceCooldowns(left);
            AdvanceCooldowns(right);

            ResolvePeriodicStatuses(left);
            if (revivePauseRemainingTicks > 0 || TryFinishFromKnockout(CombatEndReason.Knockout))
            {
                if (revivePauseRemainingTicks > 0)
                {
                    pendingPostReviveKnockoutReason = CombatEndReason.Knockout;
                    combatClockTicks++;
                    Tick++;
                }

                return;
            }

            ResolvePeriodicStatuses(right);
            if (revivePauseRemainingTicks > 0 || TryFinishFromKnockout(CombatEndReason.Knockout))
            {
                if (revivePauseRemainingTicks > 0)
                {
                    pendingPostReviveKnockoutReason = CombatEndReason.Knockout;
                    combatClockTicks++;
                    Tick++;
                }

                return;
            }

            ResolveReadyCards(left, right);
            if (revivePauseRemainingTicks > 0 || TryFinishFromKnockout(CombatEndReason.Knockout))
            {
                if (revivePauseRemainingTicks > 0)
                {
                    pendingPostReviveKnockoutReason = CombatEndReason.Knockout;
                    combatClockTicks++;
                    Tick++;
                }

                return;
            }

            ResolveReadyCards(right, left);
            if (revivePauseRemainingTicks > 0 || TryFinishFromKnockout(CombatEndReason.Knockout))
            {
                if (revivePauseRemainingTicks > 0)
                {
                    pendingPostReviveKnockoutReason = CombatEndReason.Knockout;
                    combatClockTicks++;
                    Tick++;
                }

                return;
            }

            if (!isEndgameAnomaly)
            {
                ResolveTimeoutPenalty();
                if (revivePauseRemainingTicks > 0 || TryFinishFromKnockout(CombatEndReason.TimeoutKnockout))
                {
                    if (revivePauseRemainingTicks > 0)
                    {
                        pendingPostReviveKnockoutReason = CombatEndReason.TimeoutKnockout;
                        combatClockTicks++;
                        Tick++;
                    }

                    return;
                }
            }

            combatClockTicks++;
            Tick++;
        }

        public CombatResult RunToCompletion()
        {
            while (!IsFinished)
            {
                TickOnce();
            }

            return Result;
        }

        internal int ApplyDamage(
            int sourcePlayerId,
            CombatantRuntime target,
            int amount,
            bool ignoresShield,
            bool isCardAttack = false,
            bool deferLethalChecks = false)
        {
            if (amount < 0)
            {
                throw new ArgumentOutOfRangeException(nameof(amount));
            }

            int effectiveAmount = amount;
            int reductionPercent = auraResolver.GetLowHealthDamageReductionPercent(target);
            if (reductionPercent > 0 && effectiveAmount > 0)
            {
                effectiveAmount = Math.Max(0, effectiveAmount * (100 - reductionPercent) / 100);
            }

            int immunityTicks = auraResolver.GetOpeningDamageImmunityTicks(target);
            bool isOpeningHpImmune = immunityTicks > 0 && combatClockTicks < immunityTicks;

            int shieldAbsorbed = 0;
            int healthDamage;
            if (!ignoresShield && target.Shield > 0)
            {
                shieldAbsorbed = Math.Min(target.Shield, effectiveAmount);
                target.Shield -= shieldAbsorbed;
                healthDamage = effectiveAmount - shieldAbsorbed;
            }
            else
            {
                healthDamage = effectiveAmount;
            }

            if (isOpeningHpImmune)
            {
                healthDamage = 0;
            }

            int actualDamage = shieldAbsorbed + healthDamage;
            if (ReferenceEquals(target, right))
            {
                rightDamageTaken += actualDamage;
            }

            target.Health = Math.Max(0, target.Health - healthDamage);

            Publish(
                new DamageDealtEvent(
                    sourcePlayerId,
                    target.PlayerId,
                    actualDamage,
                    shieldAbsorbed,
                    ignoresShield));

            if (isCardAttack && sourcePlayerId >= 0)
            {
                TriggerPassives(
                    target,
                    null,
                    PassiveTrigger.EnemyAttack,
                    CardTag.None,
                    triggerAmount: actualDamage);
            }

            if (target.Health <= 0)
            {
                if (!deferLethalChecks)
                {
                    ResolveLethalCheck(target);
                }

                return actualDamage;
            }

            if (actualDamage > 0)
            {
                TriggerPassives(
                    target,
                    null,
                    PassiveTrigger.DamageTaken,
                    CardTag.None,
                    triggerAmount: actualDamage);
            }

            return actualDamage;
        }

        internal void ApplyPoison(CombatantRuntime target, int amount)
        {
            target.Poison = Math.Min(
                MaxStatusLayers,
                target.Poison + Math.Max(0, amount));
            int beforeMax = target.MaximumHealth;
            target.RefreshMaximumHealth(auraResolver.GetMaxHealthBonus(target));
            if (target.MaximumHealth != beforeMax)
            {
                Publish(new MaxHealthChangedEvent(
                    target.PlayerId,
                    target.MaximumHealth,
                    target.Health));
            }
        }

        internal void ApplyBurn(CombatantRuntime target, int amount)
        {
            target.Burn = Math.Min(
                MaxStatusLayers,
                target.Burn + Math.Max(0, amount));
        }

        internal void GainShield(
            CombatantRuntime owner,
            CombatantRuntime target,
            CombatCardRuntime sourceCard,
            int amount)
        {
            int granted = Math.Max(0, amount);
            if (granted <= 0)
            {
                return;
            }

            target.Shield += granted;
            Publish(new ShieldGainedEvent(target.PlayerId, granted));
            TriggerPassives(
                target,
                sourceCard,
                PassiveTrigger.ShieldGained,
                sourceCard?.Definition.Tags ?? CardTag.None,
                triggerAmount: granted);
        }

        internal void AddBattleShards(
            CombatantRuntime owner,
            CombatCardRuntime sourceCard,
            int amount)
        {
            int gained = Math.Max(0, amount);
            if (gained <= 0 || owner == null)
            {
                return;
            }

            owner.ShardsGained += gained;
            Publish(new CombatShardsGainedEvent(
                owner.PlayerId,
                sourceCard?.Instance.Uid ?? -1,
                gained));
        }

        internal void IncreaseMaxHealth(CombatantRuntime target, int bonus)
        {
            int added = Math.Max(0, bonus);
            if (added <= 0 || target == null)
            {
                return;
            }

            target.AddBattleMaxHealthBonus(added, auraResolver.GetMaxHealthBonus(target));
            Publish(new MaxHealthChangedEvent(
                target.PlayerId,
                target.MaximumHealth,
                target.Health));
        }

        internal void ApplyHealing(
            CombatantRuntime target,
            int amount,
            bool allowFromZero = false)
        {
            if (target == null || (!allowFromZero && target.Health <= 0))
            {
                return;
            }

            int before = target.Health;
            target.Health = Math.Min(
                target.MaximumHealth,
                target.Health + Math.Max(0, amount));
            Publish(
                new HealthRestoredEvent(
                    target.PlayerId,
                    amount,
                    target.Health - before));
        }

        internal void Publish(GameEvent gameEvent)
        {
            eventBus.Publish(Tick, gameEvent);
        }

        internal void TriggerPassives(
            CombatantRuntime owner,
            CombatCardRuntime sourceCard,
            PassiveTrigger trigger,
            CardTag castTag,
            CombatCardRuntime targetCard = null,
            int triggerAmount = 0)
        {
            if (passiveDepth >= MaxPassiveDepth)
            {
                return;
            }

            passiveDepth++;
            try
            {
                List<CombatCardRuntime> ownerCards = owner.Cards;
                for (int cardIndex = 0; cardIndex < ownerCards.Count; cardIndex++)
                {
                    CombatCardRuntime card = ownerCards[cardIndex];
                    if (card.IsDestroyed)
                    {
                        continue;
                    }

                    for (int passiveIndex = 0;
                         passiveIndex < card.Definition.Passives.Count;
                         passiveIndex++)
                    {
                        PassiveDefinition passive = card.Definition.Passives[passiveIndex];
                        if (passive.Trigger != trigger)
                        {
                            continue;
                        }

                        if (passive.CastTag != CardTag.None &&
                            (castTag & passive.CastTag) == 0)
                        {
                            continue;
                        }

                        if (passive.RequiresAdjacentSource &&
                            (sourceCard == null || !IsAdjacent(card, sourceCard)))
                        {
                            continue;
                        }

                        if (passive.RequiresRightAdjacentSource &&
                            (sourceCard == null || !sourceCard.IsImmediatelyRightOf(card)))
                        {
                            continue;
                        }

                        // 企鹅「使用其他伙伴或食物时」：自己这次施放不算。
                        if (passive.ExcludesSource &&
                            sourceCard != null &&
                            ReferenceEquals(card, sourceCard))
                        {
                            continue;
                        }

                        if (passive.SourceCardOnly &&
                            !ReferenceEquals(card, sourceCard))
                        {
                            continue;
                        }

                        if (passive.TargetCardOnly &&
                            !ReferenceEquals(card, targetCard))
                        {
                            continue;
                        }

                        if (passive.OncePerBattle &&
                            !card.TryMarkPassiveOnce(passiveIndex))
                        {
                            continue;
                        }

                        if (passive.MinOwnerHealthExclusive.HasValue &&
                            owner.Health <= passive.MinOwnerHealthExclusive.Value)
                        {
                            continue;
                        }

                        if (trigger == PassiveTrigger.EnemyCardCast &&
                            activeCastSequence > 0 &&
                            passive.MinOwnerHealthExclusive.HasValue &&
                            card.LastDamageTakenThresholdCastSequence == activeCastSequence)
                        {
                            // 同一张牌在本轮敌方施法中已因跌入低血线触发过 DamageTaken，不再跨线双触发高血线分支。
                            continue;
                        }

                        if (passive.MaxOwnerHealthExclusive.HasValue &&
                            owner.Health >= passive.MaxOwnerHealthExclusive.Value)
                        {
                            continue;
                        }

                        if (passive.MinOwnerShieldExclusive.HasValue &&
                            owner.Shield <= passive.MinOwnerShieldExclusive.Value)
                        {
                            continue;
                        }

                        if (trigger == PassiveTrigger.DamageTaken &&
                            activeCastSequence > 0 &&
                            passive.MaxOwnerHealthExclusive.HasValue)
                        {
                            card.LastDamageTakenThresholdCastSequence = activeCastSequence;
                        }

                        if (passive.RequiredAccumulatedTicks > 0)
                        {
                            if (triggerAmount <= 0)
                            {
                                continue;
                            }

                            card.AccumulatedTriggerTicks += triggerAmount;
                            while (card.AccumulatedTriggerTicks >= passive.RequiredAccumulatedTicks)
                            {
                                card.AccumulatedTriggerTicks -= passive.RequiredAccumulatedTicks;
                                effectResolver.Resolve(
                                    this,
                                    owner,
                                    enemyOf(owner),
                                    card,
                                    passive.Effect,
                                    fromPassive: true,
                                    triggerAmount: triggerAmount);
                            }

                            continue;
                        }

                        effectResolver.Resolve(
                            this,
                            owner,
                            enemyOf(owner),
                            card,
                            passive.Effect,
                            fromPassive: true,
                            triggerAmount: triggerAmount);
                    }
                }
            }
            finally
            {
                passiveDepth--;
            }
        }

        private CombatantRuntime enemyOf(CombatantRuntime owner)
        {
            return ReferenceEquals(owner, left) ? right : left;
        }

        /// <summary>两张牌在战斗栏里是否紧贴（列号相连，中间不留空格）。</summary>
        private static bool IsAdjacent(
            CombatCardRuntime anchor,
            CombatCardRuntime other)
        {
            return anchor != null && anchor.IsAdjacentTo(other);
        }

        private void ResolveReadyCards(
            CombatantRuntime source,
            CombatantRuntime enemy)
        {
            List<CombatCardRuntime> cards = source.Cards;
            for (int index = 0; index < cards.Count; index++)
            {
                if (IsFinished ||
                    revivePauseRemainingTicks > 0 ||
                    enemy.IsKnockedOut ||
                    source.IsKnockedOut)
                {
                    return;
                }

                CombatCardRuntime card = cards[index];
                if (card.IsDestroyed || !card.Cooldown.IsReady || !card.Definition.IsActive)
                {
                    continue;
                }

                card.Cooldown.SetRemainingTicks(card.BattleCooldownTicks);
                int casts = 1 + Math.Max(
                    0,
                    auraResolver.GetBonusMultiCast(source, card) + card.BattleMultiCastBonus);

                for (int cast = 0; cast < casts && !card.IsDestroyed; cast++)
                {
                    if (IsFinished ||
                        revivePauseRemainingTicks > 0 ||
                        enemy.IsKnockedOut ||
                        source.IsKnockedOut)
                    {
                        return;
                    }

                    Publish(
                        new CardCastEvent(
                            source.PlayerId,
                            card.Column,
                            card.Instance.Uid));
                    int previousCastSequence = activeCastSequence;
                    activeCastSequence = ++nextCastSequence;
                    try
                    {
                        effectResolver.ResolveActive(this, source, enemy, card);

                        CardTag castTag = card.Definition.Tags;
                        TriggerPassives(source, card, PassiveTrigger.OwnCardCast, castTag);
                        TriggerPassives(source, card, PassiveTrigger.AnyCardCast, castTag);
                        TriggerPassives(
                            enemy,
                            card,
                            PassiveTrigger.EnemyCardCast,
                            castTag);
                    }
                    finally
                    {
                        activeCastSequence = previousCastSequence;
                    }
                }
            }
        }

        private static void AdvanceCooldowns(CombatantRuntime combatant)
        {
            foreach (CombatCardRuntime card in combatant.Cards)
            {
                if (!card.IsDestroyed)
                {
                    card.Cooldown.AdvanceTick();
                }
            }
        }

        private void ResolvePeriodicStatuses(CombatantRuntime target)
        {
            if (combatClockTicks > 0 && combatClockTicks % 60 == 0 && target.Poison > 0)
            {
                ApplyDamage(-1, target, target.Poison, true);
                if (revivePauseRemainingTicks > 0 || target.IsKnockedOut)
                {
                    return;
                }
            }

            if (combatClockTicks > 0 && combatClockTicks % 30 == 0 && target.Burn > 0)
            {
                ApplyDamage(-1, target, target.Burn, false);
                target.Burn = Math.Max(0, target.Burn - 1);
                if (revivePauseRemainingTicks > 0 || target.IsKnockedOut)
                {
                    return;
                }
            }

            if (combatClockTicks > 0 && combatClockTicks % 60 == 0 && target.Regeneration > 0)
            {
                ApplyHealing(target, target.Regeneration);
            }
        }

        private void ResolveTimeoutPenalty()
        {
            if (combatClockTicks < TimeoutStartTick ||
                (combatClockTicks - TimeoutStartTick) % TimeoutIntervalTicks != 0)
            {
                return;
            }

            int penaltyIndex = (combatClockTicks - TimeoutStartTick) /
                               TimeoutIntervalTicks + 1;
            int damage = (penaltyIndex + 9) / 10;
            ApplyDamage(-1, left, damage, false, deferLethalChecks: true);
            ApplyDamage(-1, right, damage, false, deferLethalChecks: true);
            ResolveLethalCheck(left, ignoreRevivePause: true);
            ResolveLethalCheck(right, ignoreRevivePause: true);
        }

        private void ResolveLethalCheck(CombatantRuntime target, bool ignoreRevivePause = false)
        {
            if (target == null || target.Health > 0)
            {
                return;
            }

            if (!ignoreRevivePause && revivePauseRemainingTicks != 0)
            {
                return;
            }

            if (TryTriggerLethalSave(target))
            {
                return;
            }

            TryBeginRevive(target);
        }

        internal void NotifyCardDestroyed(CombatantRuntime owner, CombatCardRuntime card)
        {
            CardTag destroyedTags = card != null ? card.Definition.Tags : CardTag.None;
            TriggerPassives(left, card, PassiveTrigger.CardDestroyed, destroyedTags);
            TriggerPassives(right, card, PassiveTrigger.CardDestroyed, destroyedTags);
        }

        private bool TryTriggerLethalSave(CombatantRuntime target)
        {
            if (target == null)
            {
                return false;
            }

            for (int cardIndex = 0; cardIndex < target.Cards.Count; cardIndex++)
            {
                CombatCardRuntime card = target.Cards[cardIndex];
                if (card == null || card.IsDestroyed)
                {
                    continue;
                }

                for (int passiveIndex = 0;
                     passiveIndex < card.Definition.Passives.Count;
                     passiveIndex++)
                {
                    PassiveDefinition passive = card.Definition.Passives[passiveIndex];
                    if (passive.Trigger != PassiveTrigger.FirstLethal ||
                        passive.Effect.Operation != EffectOp.DestroySelfAndHealPercent)
                    {
                        continue;
                    }

                    if (passive.OncePerBattle && !card.TryMarkPassiveOnce(passiveIndex))
                    {
                        continue;
                    }

                    card.Destroy();
                    Publish(new CardDestroyedEvent(target.PlayerId, card.Instance.Uid));
                    NotifyCardDestroyed(target, card);

                    int percent = Math.Max(1, (int)passive.Effect.Amount.Constant);
                    int restore = Math.Max(1, target.MaximumHealth * percent / 100);
                    ApplyHealing(target, restore, allowFromZero: true);
                    return true;
                }
            }

            return false;
        }

        private bool TryBeginRevive(CombatantRuntime target)
        {
            if (target == null)
            {
                return false;
            }

            for (int existing = 0; existing < pendingRevives.Count; existing++)
            {
                if (ReferenceEquals(pendingRevives[existing].Side, target))
                {
                    return true;
                }
            }

            for (int cardIndex = 0; cardIndex < target.Cards.Count; cardIndex++)
            {
                CombatCardRuntime card = target.Cards[cardIndex];
                if (card == null || card.IsDestroyed)
                {
                    continue;
                }

                for (int passiveIndex = 0;
                     passiveIndex < card.Definition.Passives.Count;
                     passiveIndex++)
                {
                    PassiveDefinition passive = card.Definition.Passives[passiveIndex];
                    if (passive.Trigger != PassiveTrigger.FirstLethal ||
                        passive.Effect.Operation != EffectOp.ReviveAndTransform)
                    {
                        continue;
                    }

                    if (passive.OncePerBattle && !card.TryMarkPassiveOnce(passiveIndex))
                    {
                        continue;
                    }

                    int pauseTicks = Math.Max(1, passive.Effect.DurationTicks);
                    pendingRevives.Add(new PendingRevive(
                        target,
                        card,
                        passive.Effect.ReplacementCardId));
                    revivePauseRemainingTicks = Math.Max(revivePauseRemainingTicks, pauseTicks);
                    Publish(new CombatReviveStartedEvent(
                        target.PlayerId,
                        card.Instance.Uid,
                        pauseTicks));
                    return true;
                }
            }

            return false;
        }

        private void CompletePendingRevive()
        {
            if (pendingRevives.Count == 0)
            {
                return;
            }

            List<PendingRevive> batch = new List<PendingRevive>(pendingRevives);
            pendingRevives.Clear();

            for (int idx = 0; idx < batch.Count; idx++)
            {
                CombatantRuntime side = batch[idx].Side;
                CombatCardRuntime oldCard = batch[idx].Card;
                string replacementId = batch[idx].ReplacementCardId;
                if (side == null || oldCard == null)
                {
                    continue;
                }

                bool hadDebuffs = side.Poison > 0 || side.Burn > 0;
                side.Poison = 0;
                side.Burn = 0;
                int beforeMaxHealth = side.MaximumHealth;
                side.RefreshMaximumHealth(auraResolver.GetMaxHealthBonus(side));
                if (side.MaximumHealth != beforeMaxHealth)
                {
                    Publish(new MaxHealthChangedEvent(
                        side.PlayerId,
                        side.MaximumHealth,
                        side.Health));
                }
                if (hadDebuffs)
                {
                    Publish(new CombatDebuffsClearedEvent(side.PlayerId));
                }

                int beforeHealth = side.Health;
                side.Health = side.MaximumHealth;
                Publish(new HealthRestoredEvent(
                    side.PlayerId,
                    side.MaximumHealth,
                    side.Health - beforeHealth));

                int oldUid = oldCard.Instance.Uid;
                int newUid = oldUid;
                string resolvedId = oldCard.Definition.Id;
                int column = oldCard.Column;

                if (!string.IsNullOrEmpty(replacementId) &&
                    CardDatabase.Instance.TryGet(replacementId, out CardDefinition replacementDef))
                {
                    newUid = side.AllocateReplacementUid();
                    resolvedId = replacementDef.Id;
                    CombatCardRuntime replacementRuntime = new CombatCardRuntime(
                        new CardInstance(newUid, replacementDef),
                        column);
                    side.ReplaceCard(oldCard, replacementRuntime);
                }

                side.ResetAllCardCooldowns();
                Publish(new CombatReviveCompletedEvent(
                    side.PlayerId,
                    oldUid,
                    newUid,
                    resolvedId,
                    column,
                    side.Health));
            }
        }

        private bool TryFinishFromKnockout(CombatEndReason reason)
        {
            if (revivePauseRemainingTicks > 0 ||
                (!left.IsKnockedOut && !right.IsKnockedOut))
            {
                return false;
            }

            if (isEndgameAnomaly)
            {
                FinishBattle(left.PlayerId, reason);
                return true;
            }

            if (left.IsKnockedOut && right.IsKnockedOut)
            {
                FinishBattle(-1, reason);
            }
            else if (left.IsKnockedOut)
            {
                FinishBattle(right.PlayerId, reason);
            }
            else
            {
                FinishBattle(left.PlayerId, reason);
            }

            return true;
        }

        private void FinishBattle(int winnerPlayerId, CombatEndReason reason)
        {
            if (IsFinished)
            {
                return;
            }

            IsFinished = true;
            Dictionary<int, int> leftValueGains = CollectCardValueGains(left);
            Dictionary<int, int> rightValueGains = CollectCardValueGains(right);
            IReadOnlyList<int> leftDestroyedUids = CollectDestroyedCardUids(left);
            IReadOnlyList<int> rightDestroyedUids = CollectDestroyedCardUids(right);
            IReadOnlyList<string> leftRecalledIds = left != null && left.RecalledCardIds.Count > 0
                ? left.RecalledCardIds.ToArray()
                : null;
            IReadOnlyList<string> rightRecalledIds = right != null && right.RecalledCardIds.Count > 0
                ? right.RecalledCardIds.ToArray()
                : null;
            Result = new CombatResult(
                winnerPlayerId,
                reason,
                Tick,
                left.Health,
                right.Health,
                left.Shield,
                right.Shield,
                left.ShardsGained,
                right.ShardsGained,
                rightDamageTaken,
                isEndgameAnomaly,
                left.NonCombatRollBonusCharges,
                right.NonCombatRollBonusCharges,
                activeCombatTicks: combatClockTicks,
                leftCardValueGains: leftValueGains,
                rightCardValueGains: rightValueGains,
                leftDestroyedCardUids: leftDestroyedUids,
                rightDestroyedCardUids: rightDestroyedUids,
                leftRecalledCardIds: leftRecalledIds,
                rightRecalledCardIds: rightRecalledIds);
            Result.Battle = battleSnapshot;
            Publish(new CombatEndedEvent(winnerPlayerId, reason));
            Result.Timeline = eventBus.History.ToArray();
        }

        private static Dictionary<int, int> CollectCardValueGains(CombatantRuntime side)
        {
            Dictionary<int, int> gains = null;
            if (side == null)
            {
                return null;
            }

            for (int index = 0; index < side.Cards.Count; index++)
            {
                CombatCardRuntime card = side.Cards[index];
                if (card.BattleValueGain != 0)
                {
                    if (gains == null)
                    {
                        gains = new Dictionary<int, int>();
                    }

                    gains[card.Instance.Uid] = card.BattleValueGain;
                }
            }

            return gains;
        }

        private static IReadOnlyList<int> CollectDestroyedCardUids(CombatantRuntime side)
        {
            List<int> destroyed = null;
            if (side == null)
            {
                return null;
            }

            for (int index = 0; index < side.Cards.Count; index++)
            {
                CombatCardRuntime card = side.Cards[index];
                if (card.IsDestroyed)
                {
                    if (destroyed == null)
                    {
                        destroyed = new List<int>();
                    }

                    destroyed.Add(card.Instance.Uid);
                }
            }

            return destroyed;
        }
    }
}
