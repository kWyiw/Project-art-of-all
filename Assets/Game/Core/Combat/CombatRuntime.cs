using System;
using System.Collections.Generic;
using ProjectArtOfAll.Core.Cards;

namespace ProjectArtOfAll.Core.Combat
{
    internal sealed class CombatantRuntime
    {
        public CombatantRuntime(CombatantSnapshot snapshot)
        {
            Snapshot = snapshot;
            BaseMaximumHealth = snapshot.MaxHealth;
            MaximumHealth = BaseMaximumHealth;
            Health = MaximumHealth;
            // 事件给的增益（R-EVT-003）：开战先按最大生命值百分比给盾，之后每张牌伤害/格挡各加点。
            Shield = Math.Max(0, snapshot.InitialShield) + snapshot.Bonus.ShieldFor(MaximumHealth);
            DamageBonus = snapshot.Bonus.DamageBonus;
            BlockBonus = snapshot.Bonus.BlockBonus;
            HealBonus = snapshot.Bonus.HealBonus;
            PoisonBonus = snapshot.Bonus.PoisonBonus;
            BurnBonus = snapshot.Bonus.BurnBonus;
            RegenerationBonus = snapshot.Bonus.RegenerationBonus;
            ShieldBonus = 0;
            Cards = new List<CombatCardRuntime>(snapshot.BattleSlots.Count);
            for (int index = 0; index < snapshot.BattleSlots.Count; index++)
            {
                CardSlot slot = snapshot.BattleSlots[index];
                Cards.Add(new CombatCardRuntime(slot.Card, slot.Column));
            }

            Cards.Sort((leftCard, rightCard) => leftCard.Column.CompareTo(rightCard.Column));
            DeletedCardIdsThisRound = snapshot.DeletedCardIdsThisRound != null
                ? new List<string>(snapshot.DeletedCardIdsThisRound)
                : new List<string>();
        }

        public CombatantSnapshot Snapshot { get; }
        public int PlayerId => Snapshot.PlayerId;
        public int Wins => Snapshot.Wins;
        public int Shards => Snapshot.Shards;
        public int BagMascotCount => Snapshot.BagMascotCount;
        public int OwnedTotalCardValue => Snapshot.OwnedTotalCardValue;
        public int BaseMaximumHealth { get; }
        public int BattleMaxHealthBonus { get; private set; }
        public int MaximumHealth { get; private set; }
        public int ShardsGained { get; set; }
        public int Health { get; set; }
        public int Shield { get; set; }
        public int Poison { get; set; }
        public int Burn { get; set; }
        public int Regeneration { get; set; }

        /// <summary>事件增益：本场战斗所有伤害 +N。</summary>
        public int DamageBonus { get; }

        /// <summary>事件增益：本场战斗所有格挡 +N。</summary>
        public int BlockBonus { get; }

        /// <summary>事件「神秘饮料」：本场治疗数值 +N。</summary>
        public int HealBonus { get; }

        /// <summary>事件「神秘饮料」：本场中毒数值 +N。</summary>
        public int PoisonBonus { get; }

        /// <summary>事件「神秘饮料」：本场灼烧数值 +N。</summary>
        public int BurnBonus { get; }

        /// <summary>事件「神秘饮料」：本场再生数值 +N。</summary>
        public int RegenerationBonus { get; }

        /// <summary>特种橡胶: every shield this side gains is +N.</summary>
        public int ShieldBonus { get; set; }

        /// <summary>占位符A2: +1 out-of-combat roll charges earned during this battle.</summary>
        public int NonCombatRollBonusCharges { get; set; }

        private int nextReplacementUid = 900000;

        public List<CombatCardRuntime> Cards { get; }
        public List<string> DeletedCardIdsThisRound { get; }
        public List<string> RecalledCardIds { get; } = new List<string>();

        internal int AllocateReplacementUid()
        {
            return nextReplacementUid++;
        }

        internal void ReplaceCard(CombatCardRuntime oldCard, CombatCardRuntime replacement)
        {
            if (oldCard == null || replacement == null)
            {
                return;
            }

            int index = Cards.IndexOf(oldCard);
            if (index >= 0)
            {
                Cards[index] = replacement;
            }
        }

        internal void ResetAllCardCooldowns()
        {
            for (int index = 0; index < Cards.Count; index++)
            {
                CombatCardRuntime card = Cards[index];
                if (card != null && !card.IsDestroyed)
                {
                    card.ResetCooldownForBattle();
                }
            }
        }

        public bool IsKnockedOut => Health <= 0;

        public int BagTagCount(CardTag tag)
        {
            return tag == CardTag.Mascot ? BagMascotCount : 0;
        }

        internal void RefreshMaximumHealth(int auraBonus)
        {
            MaximumHealth = Math.Max(
                1,
                BaseMaximumHealth + BattleMaxHealthBonus + Math.Max(0, auraBonus));
            Health = Math.Min(Health, MaximumHealth);
        }

        internal void AddBattleMaxHealthBonus(int added, int auraBonus)
        {
            if (added <= 0)
            {
                return;
            }

            BattleMaxHealthBonus += added;
            MaximumHealth = Math.Max(
                1,
                BaseMaximumHealth + BattleMaxHealthBonus + Math.Max(0, auraBonus));
            Health = Math.Min(MaximumHealth, Health + added);
        }

        public IReadOnlyList<CombatCardRuntime> ActiveCards()
        {
            List<CombatCardRuntime> active = new List<CombatCardRuntime>(Cards.Count);
            for (int index = 0; index < Cards.Count; index++)
            {
                CombatCardRuntime card = Cards[index];
                if (!card.IsDestroyed)
                {
                    active.Add(card);
                }
            }

            return active;
        }
    }

    internal sealed class CombatCardRuntime
    {
        public CombatCardRuntime(CardInstance instance, int column)
        {
            Instance = instance;
            Column = column;
            // 战斗开始时冷却从零开始走（BT-2.5 ③）：主动牌要等满一整条冷却才会施放第一次。
            BattleCooldownTicks = instance.Definition.IsActive
                ? instance.Definition.CooldownTicks
                : 0;
            Cooldown = new CooldownTimer(BattleCooldownTicks);
        }

        private readonly HashSet<int> triggeredOncePassives = new HashSet<int>();

        public CardInstance Instance { get; }
        public CardDefinition Definition => Instance.Definition;

        /// <summary>战斗栏里的最左列号；相邻光环按列号判断相邻，中间留空就不相邻。</summary>
        public int Column { get; }

        /// <summary>这张牌占的格子数。</summary>
        public int Size => System.Math.Max(1, Definition.SlotSize);

        /// <summary>紧贴在本卡左侧（中间没有空格）。</summary>
        public bool IsImmediatelyLeftOf(CombatCardRuntime other)
        {
            return other != null && Column + Size == other.Column;
        }

        /// <summary>紧贴在本卡右侧（中间没有空格）。</summary>
        public bool IsImmediatelyRightOf(CombatCardRuntime other)
        {
            return other != null && other.Column + other.Size == Column;
        }

        public bool IsAdjacentTo(CombatCardRuntime other)
        {
            return !ReferenceEquals(this, other) &&
                   (IsImmediatelyLeftOf(other) || IsImmediatelyRightOf(other));
        }

        /// <summary>Position inside the battle bar; the bar keeps its slots when a card dies.</summary>
        public CooldownTimer Cooldown { get; }

        /// <summary>
        /// The cooldown length used for this battle. Normally this is the definition value;
        /// Chainsaw changes it after its first cast so later cycles stay shortened.
        /// </summary>
        public int BattleCooldownTicks { get; private set; }

        public bool IsDestroyed { get; private set; }

        /// <summary>热熔切割器: dice gained inside this battle.</summary>
        public int BattleDiceBonus { get; set; }

        /// <summary>占位符6 / 占位符9: extra casts gained inside this battle.</summary>
        public int BattleMultiCastBonus { get; set; }

        /// <summary>Compound / Torch / Titan: per-die modifier gained inside this battle.</summary>
        public int BattleDiceModifier { get; set; }

        /// <summary>Placeholder 5 / 六六大顺: shield modifier gained or evaluated per card.</summary>
        public int BattleShieldBonus { get; set; }

        /// <summary>超级修复: per-die damage modifier gained inside this battle.</summary>
        public int BattleDamageDiceModifier { get; set; }

        /// <summary>圣盾系统: exponential multiplier for this card's dice count (1, 2, 4, 8...).</summary>
        public int BattleDiceCountMultiplier { get; private set; } = 1;

        /// <summary>私人领土: permanent value growth earned during this battle to sync back.</summary>
        public int BattleValueGain { get; set; }

        /// <summary>洁白法典等按累计值（如缓速 tick）触发的计数器。</summary>
        public int AccumulatedTriggerTicks { get; set; }

        /// <summary>记录本张牌在当前敌方单次施法中触发低血线 DamageTaken 被动的序号，防止跨血线双触发。</summary>
        internal int LastDamageTakenThresholdCastSequence { get; set; } = -1;

        public int TotalDiceCountBonus =>
            BattleDiceBonus + Instance.PermanentDiceCountBonus;

        public bool TryMarkPassiveOnce(int passiveIndex)
        {
            return triggeredOncePassives.Add(passiveIndex);
        }

        public void DoubleBattleDiceMultiplier()
        {
            BattleDiceCountMultiplier = Math.Min(1024, Math.Max(1, BattleDiceCountMultiplier * 2));
        }

        public void ResetCooldownForBattle()
        {
            Cooldown.Reset(BattleCooldownTicks);
        }

        public void Destroy()
        {
            IsDestroyed = true;
        }

        public void Repair()
        {
            IsDestroyed = false;
            Cooldown.Reset(BattleCooldownTicks);
        }

        public void HalveBattleCooldown()
        {
            BattleCooldownTicks = System.Math.Max(0, BattleCooldownTicks / 2);
            Cooldown.HalveRemaining();
        }

        public void ReduceBattleCooldown(int reductionTicks, int minTicks)
        {
            if (reductionTicks <= 0 || BattleCooldownTicks <= 0)
            {
                return;
            }

            BattleCooldownTicks = System.Math.Max(
                Math.Max(1, minTicks),
                BattleCooldownTicks - reductionTicks);
            // 保留开战被动（如 id068）已经施加的加速/缓速状态，不调用 Reset 清空速度修饰。
            Cooldown.SetInitialDurationPreserveSpeed(BattleCooldownTicks);
        }
    }
}
