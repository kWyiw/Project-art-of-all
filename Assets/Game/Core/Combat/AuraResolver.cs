using System;
using System.Collections.Generic;
using ProjectArtOfAll.Core.Cards;

namespace ProjectArtOfAll.Core.Combat
{
    /// <summary>
    /// Recomputes auras on every query (R-AURA-002) so reordering the battle bar instantly
    /// changes every number. Auras never chain: each one only reads the current card list.
    /// </summary>
    internal sealed class AuraResolver
    {
        public int GetDiceModifier(CombatantRuntime side, CombatCardRuntime target)
        {
            return GetAuraValue(side, target, AuraStat.DiceFlatModifier);
        }

        public int GetDamageDiceModifier(CombatantRuntime side, CombatCardRuntime target)
        {
            return GetAuraValue(side, target, AuraStat.DamageDiceModifier);
        }

        public int GetBonusMultiCast(CombatantRuntime side, CombatCardRuntime target)
        {
            return GetAuraValue(side, target, AuraStat.MultiCast);
        }

        public int GetBonusDiceCount(CombatantRuntime side, CombatCardRuntime target)
        {
            return GetAuraValue(side, target, AuraStat.DiceCount);
        }

        /// <summary>结算数值直接 +N（自噬之蛇的「所有数值 +100」）。</summary>
        public int GetValueBonus(CombatantRuntime side, CombatCardRuntime target)
        {
            return GetAuraValue(side, target, AuraStat.ValueBonus);
        }

        public int GetShieldModifier(CombatantRuntime side, CombatCardRuntime target)
        {
            return GetAuraValue(side, target, AuraStat.ShieldBonus);
        }

        public bool HasLifesteal(CombatantRuntime side, CombatCardRuntime target)
        {
            return GetAuraValue(side, target, AuraStat.Lifesteal) > 0;
        }

        /// <summary>自噬之蛇: the target card's dice always roll their maximum face.</summary>
        public bool HasMaxRoll(CombatantRuntime side, CombatCardRuntime target)
        {
            return GetAuraValue(side, target, AuraStat.MaxRoll) > 0;
        }

        /// <summary>君王之戒：战斗开始后前 N tick 不扣生命（可扣护盾/上减益）。</summary>
        public int GetOpeningDamageImmunityTicks(CombatantRuntime side)
        {
            if (side == null)
            {
                return 0;
            }

            int best = 0;
            foreach (CombatCardRuntime source in side.ActiveCards())
            {
                foreach (AuraDefinition aura in source.Definition.Auras)
                {
                    if (aura.Stat == AuraStat.OpeningDamageImmunityTicks &&
                        aura.Amount > best)
                    {
                        best = aura.Amount;
                    }
                }
            }

            return best;
        }

        /// <summary>君王之戒：生命值低于阈值时受到的伤害按百分比减免。</summary>
        public int GetLowHealthDamageReductionPercent(CombatantRuntime side)
        {
            if (side == null)
            {
                return 0;
            }

            int reduction = 0;
            foreach (CombatCardRuntime source in side.ActiveCards())
            {
                foreach (AuraDefinition aura in source.Definition.Auras)
                {
                    if (aura.Stat == AuraStat.LowHealthDamageReductionPercent &&
                        (aura.HealthThreshold <= 0 || side.Health < aura.HealthThreshold))
                    {
                        reduction += aura.Amount;
                    }
                }
            }

            return Math.Max(0, Math.Min(100, reduction));
        }

        /// <summary>恶龙：战斗中此珍宝的有效价值（自身价值 + 临时战斗价值光环）。</summary>
        public static int GetCombatCardValue(CombatantRuntime side, CombatCardRuntime target)
        {
            if (target == null || target.IsDestroyed)
            {
                return 0;
            }

            return Math.Max(0, target.Instance.Value) +
                   GetAuraValue(side, target, AuraStat.CombatCardValue);
        }

        /// <summary>母体：每层中毒提供的最大生命加成。</summary>
        public int GetMaxHealthBonus(CombatantRuntime side)
        {
            if (side == null || side.Poison <= 0)
            {
                return 0;
            }

            int total = 0;
            foreach (CombatCardRuntime source in side.ActiveCards())
            {
                foreach (AuraDefinition aura in source.Definition.Auras)
                {
                    if (aura.Stat == AuraStat.MaxHealthPerPoison)
                    {
                        total += aura.Amount * side.Poison;
                    }
                }
            }

            return Math.Max(0, total);
        }

        private static int GetAuraValue(
            CombatantRuntime side,
            CombatCardRuntime target,
            AuraStat stat)
        {
            if (target == null || target.IsDestroyed)
            {
                return 0;
            }

            List<CombatCardRuntime> activeCards = side.Cards;
            bool hasTarget = false;
            for (int index = 0; index < activeCards.Count; index++)
            {
                if (ReferenceEquals(activeCards[index], target))
                {
                    hasTarget = true;
                    break;
                }
            }

            if (!hasTarget)
            {
                return 0;
            }

            int total = 0;
            for (int sourceIndex = 0; sourceIndex < activeCards.Count; sourceIndex++)
            {
                CombatCardRuntime source = activeCards[sourceIndex];
                if (source.IsDestroyed)
                {
                    continue;
                }
                foreach (AuraDefinition aura in source.Definition.Auras)
                {
                    if (aura.Stat != stat ||
                        !Targets(aura, source, target))
                    {
                        continue;
                    }

                    switch (aura.Scaling)
                    {
                        case AuraScaling.PerAdjacentMatchingTag:
                            total += aura.Amount * CountAdjacentMatching(
                                source,
                                aura.RequiredTag,
                                activeCards);
                            break;
                        case AuraScaling.PerOtherMatchingTag:
                            total += aura.Amount * CountOtherMatching(
                                source,
                                aura.RequiredTag,
                                activeCards);
                            break;
                        case AuraScaling.SelfAndAdjacentValue:
                            total += aura.Amount * SumSelfAndAdjacentValue(
                                source,
                                target,
                                activeCards);
                            break;
                        case AuraScaling.PerOwnerRegeneration:
                            total += aura.Amount * Math.Max(0, side.Regeneration);
                            break;
                        case AuraScaling.PerOwnerWins:
                            total += aura.Amount * Math.Max(0, side.Wins);
                            break;
                        case AuraScaling.PerOwnerShards:
                            total += aura.Amount * Math.Max(0, side.Shards);
                            break;
                        case AuraScaling.AdjacentCardValue:
                            total += aura.Amount * SumAdjacentCardValue(
                                source,
                                target,
                                activeCards);
                            break;
                        case AuraScaling.PerFiveCombatValue:
                            total += aura.Amount * (GetCombatCardValue(side, target) / 5);
                            break;
                        default:
                            total += aura.Amount;
                            break;
                    }
                }
            }

            return total;
        }

        private static bool Targets(
            AuraDefinition aura,
            CombatCardRuntime source,
            CombatCardRuntime target)
        {
            if (aura.RequiredTag != CardTag.None &&
                !target.Definition.HasTag(aura.RequiredTag))
            {
                return false;
            }

            if (aura.MinimumSlotSize > 0 &&
                target.Definition.SlotSize < aura.MinimumSlotSize)
            {
                return false;
            }

            switch (aura.Target)
            {
                case AuraTarget.Self:
                    return source == target;
                case AuraTarget.AdjacentLeft:
                    // 目标是源卡的左邻：两张牌的列号紧贴（中间留空就不算相邻）。
                    return target.IsImmediatelyLeftOf(source);
                case AuraTarget.AdjacentRight:
                    return target.IsImmediatelyRightOf(source);
                case AuraTarget.AllAdjacent:
                    return target.IsAdjacentTo(source);
                case AuraTarget.AllByTag:
                    return true;
                default:
                    return false;
            }
        }

        private static int CountAdjacentMatching(
            CombatCardRuntime source,
            CardTag requiredTag,
            IReadOnlyList<CombatCardRuntime> activeCards)
        {
            int count = 0;
            for (int index = 0; index < activeCards.Count; index++)
            {
                CombatCardRuntime candidate = activeCards[index];
                if (candidate.IsDestroyed || !candidate.IsAdjacentTo(source))
                {
                    continue;
                }

                if (requiredTag == CardTag.None ||
                    candidate.Definition.HasTag(requiredTag))
                {
                    count++;
                }
            }

            return count;
        }

        private static int CountOtherMatching(
            CombatCardRuntime source,
            CardTag requiredTag,
            IReadOnlyList<CombatCardRuntime> activeCards)
        {
            int count = 0;
            for (int index = 0; index < activeCards.Count; index++)
            {
                CombatCardRuntime candidate = activeCards[index];
                if (candidate.IsDestroyed || ReferenceEquals(candidate, source))
                {
                    continue;
                }

                if (requiredTag == CardTag.None ||
                    candidate.Definition.HasTag(requiredTag))
                {
                    count++;
                }
            }

            return count;
        }

        private static int SumSelfAndAdjacentValue(
            CombatCardRuntime source,
            CombatCardRuntime target,
            IReadOnlyList<CombatCardRuntime> activeCards)
        {
            if (!ReferenceEquals(source, target))
            {
                return 0;
            }

            int total = Math.Max(0, target.Instance.Value);
            for (int index = 0; index < activeCards.Count; index++)
            {
                CombatCardRuntime candidate = activeCards[index];
                if (!candidate.IsDestroyed && candidate.IsAdjacentTo(target))
                {
                    total += Math.Max(0, candidate.Instance.Value);
                }
            }

            return total;
        }

        private static int SumAdjacentCardValue(
            CombatCardRuntime source,
            CombatCardRuntime target,
            IReadOnlyList<CombatCardRuntime> activeCards)
        {
            if (!ReferenceEquals(source, target))
            {
                return 0;
            }

            int total = 0;
            for (int index = 0; index < activeCards.Count; index++)
            {
                CombatCardRuntime candidate = activeCards[index];
                if (!candidate.IsDestroyed && candidate.IsAdjacentTo(target))
                {
                    total += Math.Max(0, candidate.Instance.Value);
                }
            }

            return total;
        }
    }
}
