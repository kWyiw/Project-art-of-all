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
        public const int HardDrawTick = 3600;
        public const int TimeoutIntervalTicks = 6;

        /// <summary>被动之间可以互相触发，超过这个深度就丢弃后续触发，防止反馈环。</summary>
        private const int MaxPassiveDepth = 8;

        private readonly BattleSnapshot battleSnapshot;
        private readonly CombatantRuntime left;
        private readonly CombatantRuntime right;
        private readonly GameEventBus eventBus = new GameEventBus();
        private readonly AuraResolver auraResolver = new AuraResolver();
        private readonly EffectResolver effectResolver;
        private readonly bool isEndgameAnomaly;
        private int passiveDepth;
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
            isEndgameAnomaly = snapshot.Right != null && snapshot.Right.IsUnknownHealth;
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

            if (Tick >= HardDrawTick)
            {
                FinishBattle(-1, CombatEndReason.HardTimeoutDraw);
                return;
            }

            if (isEndgameAnomaly && Tick >= TimeoutStartTick)
            {
                FinishBattle(left.PlayerId, CombatEndReason.TimeoutKnockout);
                return;
            }

            AdvanceCooldowns(left);
            AdvanceCooldowns(right);

            ResolvePeriodicStatuses(left);
            ResolvePeriodicStatuses(right);

            ResolveReadyCards(left, right);
            ResolveReadyCards(right, left);

            if (TryFinishFromKnockout(CombatEndReason.Knockout))
            {
                return;
            }

            ResolveTimeoutPenalty();
            if (TryFinishFromKnockout(CombatEndReason.TimeoutKnockout))
            {
                return;
            }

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

        internal void ApplyDamage(
            int sourcePlayerId,
            CombatantRuntime target,
            int amount,
            bool ignoresShield)
        {
            if (amount < 0)
            {
                throw new ArgumentOutOfRangeException(nameof(amount));
            }

            int shieldAbsorbed = 0;
            int healthDamage = amount;

            if (!ignoresShield && target.Shield > 0)
            {
                shieldAbsorbed = Math.Min(target.Shield, amount);
                target.Shield -= shieldAbsorbed;
                healthDamage -= shieldAbsorbed;
            }

            if (ReferenceEquals(target, right))
            {
                rightDamageTaken += amount;
            }

            if (isEndgameAnomaly && ReferenceEquals(target, right))
            {
                target.Health = Math.Max(1, target.MaximumHealth);
            }
            else
            {
                target.Health = Math.Max(0, target.Health - healthDamage);
            }

            Publish(
                new DamageDealtEvent(
                    sourcePlayerId,
                    target.PlayerId,
                    amount,
                    shieldAbsorbed,
                    ignoresShield));
        }

        internal void ApplyPoison(CombatantRuntime target, int amount)
        {
            target.Poison += Math.Max(0, amount);
            target.RefreshMaximumHealth(auraResolver.GetMaxHealthBonus(target));
        }

        internal void GainShield(
            CombatantRuntime owner,
            CombatantRuntime target,
            CombatCardRuntime sourceCard,
            int amount)
        {
            int granted = Math.Max(0, amount) +
                          Math.Max(0, owner.ShieldBonus) +
                          Math.Max(0, sourceCard?.BattleShieldBonus ?? 0) +
                          Math.Max(0, auraResolver.GetShieldModifier(owner, sourceCard));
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

        internal void ApplyHealing(CombatantRuntime target, int amount)
        {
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
                    Publish(
                        new CardCastEvent(
                            source.PlayerId,
                            card.Column,
                            card.Instance.Uid));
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
            if (Tick > 0 && Tick % 60 == 0 && target.Poison > 0)
            {
                ApplyDamage(-1, target, target.Poison, true);
            }

            if (Tick > 0 && Tick % 30 == 0 && target.Burn > 0)
            {
                ApplyDamage(-1, target, target.Burn, false);
                target.Burn = Math.Max(0, target.Burn - 1);
            }

            if (Tick > 0 && Tick % 60 == 0 && target.Regeneration > 0)
            {
                ApplyHealing(target, target.Regeneration);
            }
        }

        private void ResolveTimeoutPenalty()
        {
            if (Tick < TimeoutStartTick ||
                (Tick - TimeoutStartTick) % TimeoutIntervalTicks != 0)
            {
                return;
            }

            int penaltyIndex = (Tick - TimeoutStartTick) /
                               TimeoutIntervalTicks + 1;
            int damage = (penaltyIndex + 9) / 10;
            ApplyDamage(-1, left, damage, false);
            ApplyDamage(-1, right, damage, false);
        }

        private bool TryFinishFromKnockout(CombatEndReason reason)
        {
            if (!left.IsKnockedOut && !right.IsKnockedOut)
            {
                return false;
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
                right.NonCombatRollBonusCharges);
            Result.Battle = battleSnapshot;
            Publish(new CombatEndedEvent(winnerPlayerId, reason));
            Result.Timeline = eventBus.History.ToArray();
        }
    }
}
