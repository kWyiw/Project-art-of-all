using System;
using System.Collections.Generic;
using ProjectArtOfAll.Core.Cards;
using ProjectArtOfAll.Core.Events;
using ProjectArtOfAll.Core.Rng;

namespace ProjectArtOfAll.Core.Combat
{
    /// <summary>
    /// Executes one card's effect list. Every number it produces comes from the aura
    /// resolver, the card instance's permanent growth, or the roll itself — nothing is
    /// hard-coded per card id.
    /// </summary>
    internal sealed class EffectResolver
    {
        private readonly AuraResolver auraResolver;
        private readonly Stack<List<CombatCardRuntime>> candidateListPool =
            new Stack<List<CombatCardRuntime>>();

        public EffectResolver(AuraResolver auraResolver)
        {
            this.auraResolver = auraResolver;
        }

        public void ResolveActive(
            CombatSimulation simulation,
            CombatantRuntime source,
            CombatantRuntime enemy,
            CombatCardRuntime card)
        {
            foreach (CardEffect effect in card.Definition.ActiveEffects)
            {
                if (card.IsDestroyed)
                {
                    return;
                }

                Resolve(simulation, source, enemy, card, effect, fromPassive: false);
            }
        }

        public void Resolve(
            CombatSimulation simulation,
            CombatantRuntime owner,
            CombatantRuntime enemy,
            CombatCardRuntime card,
            CardEffect effect,
            bool fromPassive,
            int triggerAmount = 0)
        {
            switch (effect.Operation)
            {
                case EffectOp.Slow:
                    ApplySlow(simulation, owner, enemy, card, effect, fromPassive);
                    return;
                case EffectOp.Haste:
                    ApplyHaste(simulation, owner, card, effect);
                    return;
                case EffectOp.Charge:
                    ApplyCharge(simulation, owner, card, effect);
                    return;
                case EffectOp.DestroySelf:
                    DestroySelf(simulation, owner, card);
                    return;
                case EffectOp.ModifyValue:
                {
                    int valueDelta = RollFlat(effect);
                    if (card != null && valueDelta != 0)
                    {
                        int beforeValue = card.Instance.Value;
                        card.Instance.ModifyValue(valueDelta);
                        int actualDelta = card.Instance.Value - beforeValue;
                        if (actualDelta != 0)
                        {
                            card.BattleValueGain += actualDelta;
                        }
                    }

                    return;
                }
                case EffectOp.ModifyDiceCount:
                    ApplyDiceCount(card, effect);
                    return;
                case EffectOp.DoubleDiceCount:
                    card?.DoubleBattleDiceMultiplier();
                    return;
                case EffectOp.ModifyShieldBonus:
                    // 提升"每次获得护盾时的增量"（特种橡胶），本身不给盾。
                    owner.ShieldBonus += RollFlat(effect);
                    return;
                case EffectOp.ModifyDiceModifier:
                    card.BattleDiceModifier += RollFlat(effect);
                    return;
                case EffectOp.ModifyDamageDiceModifier:
                    if (card != null)
                    {
                        card.BattleDamageDiceModifier += RollFlat(effect);
                    }

                    return;
                case EffectOp.ModifyCardShieldBonus:
                    card.BattleShieldBonus += RollFlat(effect);
                    return;
                case EffectOp.HalveCurrentCooldownOnce:
                    int previousCooldown = card.BattleCooldownTicks;
                    card.HalveBattleCooldown();
                    if (card.BattleCooldownTicks != previousCooldown)
                    {
                        simulation.Publish(new CooldownChangedEvent(
                            owner.PlayerId,
                            card.Instance.Uid,
                            card.BattleCooldownTicks));
                    }

                    return;
                case EffectOp.GainShards:
                    simulation.AddBattleShards(owner, card, RollFlat(effect));
                    return;
                case EffectOp.ReduceCooldownPerBagTag:
                    ReduceBattleCooldownPerBagTag(simulation, owner, card, effect);
                    return;
                case EffectOp.ReduceCooldownPerOwnedValue:
                    ReduceBattleCooldownPerOwnedValue(simulation, owner, card, effect);
                    return;
                case EffectOp.RepairCard:
                    RepairOwnDestroyedCard(simulation, owner, effect);
                    return;
                case EffectOp.MultiCast:
                    ApplyMultiCast(simulation, owner, card, effect);
                    return;
                case EffectOp.GrantNextNonCombatRollBonus:
                    int rollCharges = Math.Max(1, effect.CardCount);
                    int rollModifier = Math.Max(1, RollFlat(effect));
                    owner.NonCombatRollBonusCharges += rollCharges;
                    simulation.Publish(new CombatNonCombatRollBonusEvent(
                        owner.PlayerId,
                        card?.Instance.Uid ?? -1,
                        rollModifier,
                        rollCharges));
                    return;
                default:
                    break;
            }

            int amount = effect.Amount.Kind == AmountKind.TriggerAmount
                ? Math.Max(0, triggerAmount)
                : Roll(simulation, owner, card, effect) + ValueBonus(owner, card);
            CombatantRuntime target = effect.Target == EffectTarget.Enemy ? enemy : owner;

            switch (effect.Operation)
            {
                case EffectOp.DealDamage:
                case EffectOp.DealTrueDamage:
                    // 事件增益（R-EVT-003）：本场战斗的伤害加成只加在牌造成的伤害上，
                    // 中毒/灼烧的周期结算不加。
                    int dealtDamage = amount + owner.DamageBonus;
                    int actualDamage = simulation.ApplyDamage(
                        owner.PlayerId,
                        target,
                        dealtDamage,
                        ignoresShield: effect.Operation == EffectOp.DealTrueDamage,
                        isCardAttack: true);
                    if (auraResolver.HasLifesteal(owner, card) && actualDamage > 0)
                    {
                        simulation.ApplyHealing(owner, actualDamage);
                    }

                    if (actualDamage > 0)
                    {
                        simulation.TriggerPassives(
                            owner,
                            card,
                            PassiveTrigger.DamageDealt,
                            card.Definition.Tags,
                            triggerAmount: actualDamage);
                    }
                    break;

                case EffectOp.GainShield:
                    simulation.GainShield(
                        owner,
                        target,
                        card,
                        amount + owner.BlockBonus);
                    break;

                case EffectOp.ApplyPoison:
                    ApplyPoisonLayers(simulation, owner, card, target, amount + owner.PoisonBonus);
                    break;

                case EffectOp.ApplyBurn:
                    ApplyBurnLayers(simulation, owner, card, target, amount + owner.BurnBonus);
                    break;

                case EffectOp.ApplyRandomDebuff:
                    if (simulation.Rng.NextInt(2) == 0)
                    {
                        ApplyPoisonLayers(simulation, owner, card, target, amount + owner.PoisonBonus);
                    }
                    else
                    {
                        ApplyBurnLayers(simulation, owner, card, target, amount + owner.BurnBonus);
                    }

                    break;

                case EffectOp.DoubleRandomDebuff:
                    DoubleRandomImplementedDebuff(simulation, owner, card, target);
                    break;

                case EffectOp.DoubleAllDebuffs:
                    DoubleAllImplementedDebuffs(simulation, owner, card, target);
                    break;

                case EffectOp.ReviveAndTransform:
                    break;

                case EffectOp.ApplyRegeneration:
                    int regenerationAmount = amount + owner.RegenerationBonus;
                    target.Regeneration += regenerationAmount;
                    simulation.Publish(new StatusAppliedEvent(
                        target.PlayerId,
                        StatusKind.Regeneration,
                        regenerationAmount));
                    break;

                case EffectOp.Heal:
                    simulation.ApplyHealing(target, amount + owner.HealBonus);
                    break;

                case EffectOp.IncreaseMaxHealth:
                    simulation.IncreaseMaxHealth(target, amount);
                    break;

                default:
                    throw new InvalidOperationException(
                        $"Effect {effect.Operation} is not handled.");
            }
        }

        private void ApplySlow(
            CombatSimulation simulation,
            CombatantRuntime owner,
            CombatantRuntime enemy,
            CombatCardRuntime card,
            CardEffect effect,
            bool fromPassive)
        {
            int count = Math.Max(1, (int)effect.Amount.Constant);
            int duration = Math.Max(0, effect.DurationTicks);

            if (effect.Target == EffectTarget.AllEnemyCards)
            {
                for (int i = 0; i < enemy.Cards.Count; i++)
                {
                    CombatCardRuntime target = enemy.Cards[i];
                    if (target.IsDestroyed || !target.Definition.IsActive)
                    {
                        continue;
                    }

                    ApplySlowToCard(simulation, owner, enemy, card, target, duration);
                }

                return;
            }

            List<CombatCardRuntime> candidates = RentCandidateList(enemy.Cards.Count);
            try
            {
                for (int i = 0; i < enemy.Cards.Count; i++)
                {
                    CombatCardRuntime candidate = enemy.Cards[i];
                    if (!candidate.IsDestroyed && candidate.Definition.IsActive)
                    {
                        candidates.Add(candidate);
                    }
                }

                for (int index = 0; index < count; index++)
                {
                    CombatCardRuntime target = PickRandomAndRemove(
                        candidates,
                        simulation.Rng);
                    if (target == null)
                    {
                        return;
                    }

                    ApplySlowToCard(simulation, owner, enemy, card, target, duration);

                    if (fromPassive)
                    {
                        continue;
                    }
                }
            }
            finally
            {
                ReturnCandidateList(candidates);
            }
        }

        private void ApplySlowToCard(
            CombatSimulation simulation,
            CombatantRuntime owner,
            CombatantRuntime enemy,
            CombatCardRuntime sourceCard,
            CombatCardRuntime target,
            int duration)
        {
            target.Cooldown.ApplySlow(duration);
            simulation.Publish(new SlowAppliedEvent(
                enemy.PlayerId,
                target.Instance.Uid,
                duration,
                sourceCard?.Instance.Uid ?? -1));
            simulation.TriggerPassives(
                owner,
                sourceCard,
                PassiveTrigger.SlowApplied,
                CardTag.None,
                triggerAmount: duration);
        }

        private void ApplyHaste(
            CombatSimulation simulation,
            CombatantRuntime owner,
            CombatCardRuntime card,
            CardEffect effect)
        {
            int count = Math.Max(1, (int)effect.Amount.Constant);
            int duration = Math.Max(0, effect.DurationTicks);

            if (effect.Target == EffectTarget.SelfCard)
            {
                if (card != null && !card.IsDestroyed)
                {
                    card.Cooldown.ApplyHaste(duration);
                    simulation.Publish(new HasteAppliedEvent(
                        owner.PlayerId,
                        card.Instance.Uid,
                        duration));
                    simulation.TriggerPassives(
                        owner,
                        card,
                        PassiveTrigger.HasteApplied,
                        CardTag.None,
                        card);
                }

                return;
            }

            List<CombatCardRuntime> candidates = RentCandidateList(owner.Cards.Count);
            try
            {
                for (int i = 0; i < owner.Cards.Count; i++)
                {
                    CombatCardRuntime target = owner.Cards[i];
                    if (!target.IsDestroyed &&
                        target.Definition.IsActive &&
                        (effect.RequiredTag == CardTag.None ||
                         target.Definition.HasTag(effect.RequiredTag)))
                    {
                        candidates.Add(target);
                    }
                }

                for (int index = 0; index < count; index++)
                {
                    CombatCardRuntime target = PickRandomAndRemove(
                        candidates,
                        simulation.Rng);
                    if (target == null)
                    {
                        return;
                    }

                    target.Cooldown.ApplyHaste(duration);
                    simulation.Publish(new HasteAppliedEvent(
                        owner.PlayerId,
                        target.Instance.Uid,
                        duration));
                    simulation.TriggerPassives(
                        owner,
                        card,
                        PassiveTrigger.HasteApplied,
                        CardTag.None,
                        target);
                }
            }
            finally
            {
                ReturnCandidateList(candidates);
            }
        }

        private void ApplyCharge(
            CombatSimulation simulation,
            CombatantRuntime owner,
            CombatCardRuntime card,
            CardEffect effect)
        {
            int ticks = Math.Max(0, (int)effect.Amount.Constant);
            if (ticks == 0 || card == null)
            {
                return;
            }

            switch (effect.Target)
            {
                case EffectTarget.SelfCard:
                    ChargeCard(simulation, owner, card, ticks, card);
                    break;

                case EffectTarget.Self:
                case EffectTarget.AllOwnActiveCards:
                    for (int index = 0; index < owner.Cards.Count; index++)
                    {
                        CombatCardRuntime own = owner.Cards[index];
                        if (!own.IsDestroyed &&
                            (effect.Target != EffectTarget.AllOwnActiveCards ||
                             (own.Definition.IsActive && !ReferenceEquals(own, card))))
                        {
                            ChargeCard(simulation, owner, own, ticks, card);
                        }
                    }

                    break;

                case EffectTarget.AdjacentOwnCards:
                    for (int index = 0; index < owner.Cards.Count; index++)
                    {
                        CombatCardRuntime neighbour = owner.Cards[index];
                        if (!neighbour.IsDestroyed &&
                            neighbour.Definition.IsActive &&
                            neighbour.IsAdjacentTo(card) &&
                            (effect.RequiredTag == CardTag.None ||
                             neighbour.Definition.HasTag(effect.RequiredTag)))
                        {
                            ChargeCard(simulation, owner, neighbour, ticks, card);
                        }
                    }

                    break;

                case EffectTarget.AdjacentRightOwnCard:
                    for (int index = 0; index < owner.Cards.Count; index++)
                    {
                        CombatCardRuntime neighbour = owner.Cards[index];
                        if (!neighbour.IsDestroyed &&
                            neighbour.Definition.IsActive &&
                            neighbour.IsImmediatelyRightOf(card) &&
                            (effect.RequiredTag == CardTag.None ||
                             neighbour.Definition.HasTag(effect.RequiredTag)))
                        {
                            ChargeCard(simulation, owner, neighbour, ticks, card);
                        }
                    }

                    break;
            }
        }

        private void ChargeCard(
            CombatSimulation simulation,
            CombatantRuntime owner,
            CombatCardRuntime target,
            int ticks,
            CombatCardRuntime source)
        {
            target.Cooldown.ApplyCharge(ticks);
            simulation.Publish(new ChargeAppliedEvent(
                owner.PlayerId,
                target.Instance.Uid,
                ticks,
                source?.Instance.Uid ?? -1));
            simulation.TriggerPassives(
                owner,
                source,
                PassiveTrigger.ChargeApplied,
                CardTag.None);
        }

        private void DestroySelf(
            CombatSimulation simulation,
            CombatantRuntime owner,
            CombatCardRuntime card)
        {
            if (card == null || card.IsDestroyed)
            {
                return;
            }

            card.Destroy();
            simulation.Publish(new CardDestroyedEvent(
                owner.PlayerId,
                card.Instance.Uid));
            simulation.NotifyCardDestroyed(owner, card);
        }

        private static void ReduceBattleCooldownPerBagTag(
            CombatSimulation simulation,
            CombatantRuntime owner,
            CombatCardRuntime card,
            CardEffect effect)
        {
            if (owner == null || card == null || card.IsDestroyed || effect.DurationTicks <= 0)
            {
                return;
            }

            int count = owner.BagTagCount(effect.RequiredTag);
            if (count <= 0)
            {
                return;
            }

            int previousCooldown = card.BattleCooldownTicks;
            card.ReduceBattleCooldown(
                count * effect.DurationTicks,
                CombatSimulation.TicksPerSecond);
            if (card.BattleCooldownTicks != previousCooldown)
            {
                simulation.Publish(new CooldownChangedEvent(
                    owner.PlayerId,
                    card.Instance.Uid,
                    card.BattleCooldownTicks));
            }
        }

        private static void ReduceBattleCooldownPerOwnedValue(
            CombatSimulation simulation,
            CombatantRuntime owner,
            CombatCardRuntime card,
            CardEffect effect)
        {
            if (owner == null || card == null || card.IsDestroyed || effect.DurationTicks <= 0)
            {
                return;
            }

            int stepValue = Math.Max(1, RollFlat(effect));
            int steps = Math.Max(0, owner.OwnedTotalCardValue) / stepValue;
            if (steps <= 0)
            {
                return;
            }

            int previousCooldown = card.BattleCooldownTicks;
            card.ReduceBattleCooldown(
                steps * effect.DurationTicks,
                CombatSimulation.TicksPerSecond);
            if (card.BattleCooldownTicks != previousCooldown)
            {
                simulation.Publish(new CooldownChangedEvent(
                    owner.PlayerId,
                    card.Instance.Uid,
                    card.BattleCooldownTicks));
            }
        }

        private void RepairOwnDestroyedCard(
            CombatSimulation simulation,
            CombatantRuntime owner,
            CardEffect effect)
        {
            if (owner == null)
            {
                return;
            }

            int count = Math.Max(1, Math.Max((int)effect.Amount.Constant, effect.CardCount));
            List<CombatCardRuntime> candidates = RentCandidateList(owner.Cards.Count);
            try
            {
                for (int i = 0; i < owner.Cards.Count; i++)
                {
                    CombatCardRuntime target = owner.Cards[i];
                    if (target.IsDestroyed)
                    {
                        candidates.Add(target);
                    }
                }

                for (int index = 0; index < count; index++)
                {
                    int totalCandidates = candidates.Count + owner.DeletedCardIdsThisRound.Count;
                    if (totalCandidates <= 0)
                    {
                        return;
                    }

                    int pick = simulation.Rng.NextInt(0, totalCandidates);
                    if (pick < candidates.Count)
                    {
                        CombatCardRuntime target = candidates[pick];
                        candidates.RemoveAt(pick);
                        target.Repair();
                        simulation.Publish(new CardRepairedEvent(
                            owner.PlayerId,
                            target.Instance.Uid));
                    }
                    else
                    {
                        int roundIndex = pick - candidates.Count;
                        string recalledId = owner.DeletedCardIdsThisRound[roundIndex];
                        owner.DeletedCardIdsThisRound.RemoveAt(roundIndex);
                        owner.RecalledCardIds.Add(recalledId);
                    }
                }
            }
            finally
            {
                ReturnCandidateList(candidates);
            }
        }

        private void ApplyDiceCount(
            CombatCardRuntime card,
            CardEffect effect)
        {
            card.BattleDiceBonus += RollFlat(effect);
        }

        private void ApplyMultiCast(
            CombatSimulation simulation,
            CombatantRuntime owner,
            CombatCardRuntime card,
            CardEffect effect)
        {
            int bonus = Math.Max(1, RollFlat(effect));
            if (effect.Target == EffectTarget.SelfCard)
            {
                if (card != null && !card.IsDestroyed && card.Definition.IsActive)
                {
                    card.BattleMultiCastBonus += bonus;
                }

                return;
            }

            if (effect.Target != EffectTarget.RandomOwnCard)
            {
                return;
            }

            int count = Math.Max(1, effect.CardCount);
            List<CombatCardRuntime> candidates = RentCandidateList(owner.Cards.Count);
            try
            {
                for (int i = 0; i < owner.Cards.Count; i++)
                {
                    CombatCardRuntime target = owner.Cards[i];
                    if (target.IsDestroyed || !target.Definition.IsActive)
                    {
                        continue;
                    }

                    if (effect.RequiredTag != CardTag.None &&
                        !target.Definition.HasTag(effect.RequiredTag))
                    {
                        continue;
                    }

                    if (effect.RequiredActiveOp.HasValue &&
                        !HasActiveOperation(target.Definition, effect.RequiredActiveOp.Value))
                    {
                        continue;
                    }

                    candidates.Add(target);
                }

                for (int index = 0; index < count; index++)
                {
                    CombatCardRuntime target = PickRandomAndRemove(candidates, simulation.Rng);
                    if (target == null)
                    {
                        return;
                    }

                    target.BattleMultiCastBonus += bonus;
                }
            }
            finally
            {
                ReturnCandidateList(candidates);
            }
        }

        private static void ApplyPoisonLayers(
            CombatSimulation simulation,
            CombatantRuntime owner,
            CombatCardRuntime card,
            CombatantRuntime target,
            int layers)
        {
            int added = Math.Max(0, Math.Min(CombatSimulation.MaxStatusLayers - target.Poison, layers));
            if (added <= 0)
            {
                return;
            }

            simulation.ApplyPoison(target, added);
            simulation.Publish(new StatusAppliedEvent(
                target.PlayerId,
                StatusKind.Poison,
                added));
            simulation.TriggerPassives(
                owner,
                card,
                PassiveTrigger.PoisonApplied,
                CardTag.None,
                triggerAmount: added);
        }

        private static void ApplyBurnLayers(
            CombatSimulation simulation,
            CombatantRuntime owner,
            CombatCardRuntime card,
            CombatantRuntime target,
            int layers)
        {
            int added = Math.Max(0, Math.Min(CombatSimulation.MaxStatusLayers - target.Burn, layers));
            if (added <= 0)
            {
                return;
            }

            simulation.ApplyBurn(target, added);
            simulation.Publish(new StatusAppliedEvent(
                target.PlayerId,
                StatusKind.Burn,
                added));
            simulation.TriggerPassives(
                owner,
                card,
                PassiveTrigger.BurnApplied,
                CardTag.None,
                triggerAmount: added);
        }

        private static void DoubleRandomImplementedDebuff(
            CombatSimulation simulation,
            CombatantRuntime owner,
            CombatCardRuntime card,
            CombatantRuntime target)
        {
            bool hasPoison = target.Poison > 0;
            bool hasBurn = target.Burn > 0;
            if (!hasPoison && !hasBurn)
            {
                return;
            }

            bool doublePoison = hasPoison && (!hasBurn || simulation.Rng.NextInt(2) == 0);
            if (doublePoison)
            {
                ApplyPoisonLayers(simulation, owner, card, target, target.Poison);
            }
            else
            {
                ApplyBurnLayers(simulation, owner, card, target, target.Burn);
            }
        }

        private static void DoubleAllImplementedDebuffs(
            CombatSimulation simulation,
            CombatantRuntime owner,
            CombatCardRuntime card,
            CombatantRuntime target)
        {
            if (target.Poison > 0)
            {
                ApplyPoisonLayers(simulation, owner, card, target, target.Poison);
            }

            if (target.Burn > 0)
            {
                ApplyBurnLayers(simulation, owner, card, target, target.Burn);
            }
        }

        private static bool HasActiveOperation(CardDefinition definition, EffectOp operation)
        {
            if (definition == null || definition.ActiveEffects == null)
            {
                return false;
            }

            for (int i = 0; i < definition.ActiveEffects.Count; i++)
            {
                if (definition.ActiveEffects[i].Operation == operation)
                {
                    return true;
                }
            }

            return false;
        }

        private List<CombatCardRuntime> RentCandidateList(int capacity)
        {
            if (candidateListPool.Count > 0)
            {
                List<CombatCardRuntime> pooled = candidateListPool.Pop();
                pooled.Clear();
                return pooled;
            }

            return new List<CombatCardRuntime>(capacity);
        }

        private void ReturnCandidateList(List<CombatCardRuntime> list)
        {
            list.Clear();
            candidateListPool.Push(list);
        }

        private int Roll(
            CombatSimulation simulation,
            CombatantRuntime owner,
            CombatCardRuntime card,
            CardEffect effect)
        {
            int perDieModifier =
                auraResolver.GetDiceModifier(owner, card) +
                card.BattleDiceModifier +
                card.Instance.PermanentDiceModifier +
                (effect.Operation == EffectOp.DealDamage ||
                 effect.Operation == EffectOp.DealTrueDamage
                    ? card.BattleDamageDiceModifier + auraResolver.GetDamageDiceModifier(owner, card)
                    : 0) +
                (effect.Operation == EffectOp.GainShield
                    ? Math.Max(0, owner.ShieldBonus) +
                      Math.Max(0, card.BattleShieldBonus) +
                      Math.Max(0, auraResolver.GetShieldModifier(owner, card))
                    : 0) +
                (effect.Operation == EffectOp.Heal
                    ? card.Instance.PermanentHealingModifier
                    : 0);
            int scaledBaseDice = effect.Amount.Kind == AmountKind.Dice && card.BattleDiceCountMultiplier > 1
                ? Math.Max(0, effect.Amount.Count * (card.BattleDiceCountMultiplier - 1))
                : 0;
            int extraDice =
                scaledBaseDice +
                card.TotalDiceCountBonus +
                auraResolver.GetBonusDiceCount(owner, card);
            bool forceMaximum = auraResolver.HasMaxRoll(owner, card);

            return effect.Amount.Roll(
                simulation.Rng,
                card.Instance.Value,
                perDieModifier,
                forceMaximum,
                extraDice);
        }

        /// <summary>自噬之蛇这类「所有数值 +N」的光环（直接加在结算结果上）。</summary>
        private int ValueBonus(CombatantRuntime owner, CombatCardRuntime card)
        {
            return auraResolver.GetValueBonus(owner, card);
        }

        private static int RollFlat(CardEffect effect)
        {
            return Math.Max(0, (int)effect.Amount.Constant);
        }

        private static CombatCardRuntime PickRandomAndRemove(
            List<CombatCardRuntime> candidates,
            Pcg32 rng)
        {
            if (candidates.Count == 0)
            {
                return null;
            }

            int index = rng.NextInt(0, candidates.Count);
            CombatCardRuntime target = candidates[index];
            candidates.RemoveAt(index);
            return target;
        }
    }
}
