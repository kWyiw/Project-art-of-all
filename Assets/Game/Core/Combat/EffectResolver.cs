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
                    card.Instance.ModifyValue(RollFlat(effect));
                    return;
                case EffectOp.ModifyDiceCount:
                    ApplyDiceCount(card, effect);
                    return;
                case EffectOp.ModifyShieldBonus:
                    // 提升"每次获得护盾时的增量"（特种橡胶），本身不给盾。
                    owner.ShieldBonus += RollFlat(effect);
                    return;
                case EffectOp.ModifyDiceModifier:
                    card.BattleDiceModifier += RollFlat(effect);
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
                    // 事件增益（R-EVT-003）：本场战斗的伤害加成只加在牌造成的伤害上，
                    // 中毒/灼烧的周期结算不加。
                    int dealtDamage = amount + owner.DamageBonus;
                    simulation.ApplyDamage(
                        owner.PlayerId,
                        target,
                        dealtDamage,
                        ignoresShield: false);
                    if (auraResolver.HasLifesteal(owner, card))
                    {
                        simulation.ApplyHealing(owner, dealtDamage);
                    }

                    simulation.TriggerPassives(
                        owner,
                        card,
                        PassiveTrigger.DamageDealt,
                        card.Definition.Tags,
                        triggerAmount: dealtDamage);
                    break;

                case EffectOp.GainShield:
                    simulation.GainShield(
                        owner,
                        target,
                        card,
                        amount + owner.BlockBonus);
                    break;

                case EffectOp.ApplyPoison:
                    int poisonAmount = amount + owner.PoisonBonus;
                    simulation.ApplyPoison(target, poisonAmount);
                    simulation.Publish(new StatusAppliedEvent(
                        target.PlayerId,
                        StatusKind.Poison,
                        poisonAmount));
                    simulation.TriggerPassives(
                        owner,
                        card,
                        PassiveTrigger.PoisonApplied,
                        CardTag.None,
                        triggerAmount: poisonAmount);
                    break;

                case EffectOp.ApplyBurn:
                    int burnAmount = amount + owner.BurnBonus;
                    target.Burn += burnAmount;
                    simulation.Publish(new StatusAppliedEvent(
                        target.PlayerId,
                        StatusKind.Burn,
                        burnAmount));
                    simulation.TriggerPassives(
                        owner,
                        card,
                        PassiveTrigger.BurnApplied,
                        CardTag.None,
                        triggerAmount: burnAmount);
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

            List<CombatCardRuntime> candidates = RentCandidateList(enemy.Cards.Count);
            try
            {
                for (int i = 0; i < enemy.Cards.Count; i++)
                {
                    CombatCardRuntime candidate = enemy.Cards[i];
                    if (!candidate.IsDestroyed)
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

                    target.Cooldown.ApplySlow(duration);
                    simulation.Publish(new SlowAppliedEvent(
                        enemy.PlayerId,
                        target.Instance.Uid,
                        duration,
                        card?.Instance.Uid ?? -1));
                    simulation.TriggerPassives(
                        owner,
                        card,
                        PassiveTrigger.SlowApplied,
                        CardTag.None);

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
                    for (int index = 0; index < owner.Cards.Count; index++)
                    {
                        CombatCardRuntime own = owner.Cards[index];
                        if (!own.IsDestroyed)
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
                            neighbour.IsAdjacentTo(card) &&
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
                (effect.Operation == EffectOp.DealDamage
                    ? auraResolver.GetDamageDiceModifier(owner, card)
                    : 0) +
                (effect.Operation == EffectOp.Heal
                    ? card.Instance.PermanentHealingModifier
                    : 0);
            int extraDice =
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
