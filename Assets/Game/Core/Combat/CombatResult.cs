using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using ProjectArtOfAll.Core.Events;

namespace ProjectArtOfAll.Core.Combat
{
    public sealed class CombatResult
    {
        private static readonly IReadOnlyDictionary<int, int> EmptyCardValueGains =
            new ReadOnlyDictionary<int, int>(new Dictionary<int, int>());
        private static readonly IReadOnlyList<int> EmptyCardUids = Array.Empty<int>();
        private static readonly IReadOnlyList<string> EmptyCardIds = Array.Empty<string>();

        public CombatResult(
            int winnerPlayerId,
            CombatEndReason reason,
            int endTick,
            int leftHealth,
            int rightHealth,
            int leftShield,
            int rightShield,
            int leftShardsGained = 0,
            int rightShardsGained = 0,
            int rightDamageTaken = 0,
            bool isEndgameAnomaly = false,
            int leftNonCombatRollBonusCharges = 0,
            int rightNonCombatRollBonusCharges = 0,
            int activeCombatTicks = -1,
            IReadOnlyDictionary<int, int> leftCardValueGains = null,
            IReadOnlyDictionary<int, int> rightCardValueGains = null,
            IReadOnlyList<int> leftDestroyedCardUids = null,
            IReadOnlyList<int> rightDestroyedCardUids = null,
            IReadOnlyList<string> leftRecalledCardIds = null,
            IReadOnlyList<string> rightRecalledCardIds = null)
        {
            WinnerPlayerId = winnerPlayerId;
            Reason = reason;
            EndTick = endTick;
            ActiveCombatTicks = activeCombatTicks >= 0 ? activeCombatTicks : endTick;
            LeftHealth = leftHealth;
            RightHealth = rightHealth;
            LeftShield = leftShield;
            RightShield = rightShield;
            LeftShardsGained = leftShardsGained;
            RightShardsGained = rightShardsGained;
            RightDamageTaken = rightDamageTaken;
            IsEndgameAnomaly = isEndgameAnomaly;
            LeftNonCombatRollBonusCharges = leftNonCombatRollBonusCharges;
            RightNonCombatRollBonusCharges = rightNonCombatRollBonusCharges;
            LeftCardValueGains = leftCardValueGains ?? EmptyCardValueGains;
            RightCardValueGains = rightCardValueGains ?? EmptyCardValueGains;
            LeftDestroyedCardUids = leftDestroyedCardUids ?? EmptyCardUids;
            RightDestroyedCardUids = rightDestroyedCardUids ?? EmptyCardUids;
            LeftRecalledCardIds = leftRecalledCardIds ?? EmptyCardIds;
            RightRecalledCardIds = rightRecalledCardIds ?? EmptyCardIds;
        }

        private string releasedRightDisplayName;

        public int WinnerPlayerId { get; }
        public CombatEndReason Reason { get; }
        public int EndTick { get; }
        public int ActiveCombatTicks { get; }
        public int LeftHealth { get; }
        public int RightHealth { get; }
        public int LeftShield { get; }
        public int RightShield { get; }
        public int LeftShardsGained { get; }
        public int RightShardsGained { get; }
        public int RightDamageTaken { get; }
        public bool IsEndgameAnomaly { get; }
        public int LeftNonCombatRollBonusCharges { get; }
        public int RightNonCombatRollBonusCharges { get; }
        public IReadOnlyDictionary<int, int> LeftCardValueGains { get; }
        public IReadOnlyDictionary<int, int> RightCardValueGains { get; }
        public IReadOnlyList<int> LeftDestroyedCardUids { get; }
        public IReadOnlyList<int> RightDestroyedCardUids { get; }
        public IReadOnlyList<string> LeftRecalledCardIds { get; }
        public IReadOnlyList<string> RightRecalledCardIds { get; }
        /// <summary>战前快照：表现层据此画出双方的战斗栏。</summary>
        public BattleSnapshot Battle { get; internal set; }

        /// <summary>按 tick 排序的完整事件时间轴（60 tick = 1 秒），供回放使用。</summary>
        public IReadOnlyList<GameEvent> Timeline { get; internal set; } =
            Array.Empty<GameEvent>();

        public int EndSecond => ActiveCombatTicks / 60;
        public bool IsDraw => WinnerPlayerId < 0;
        public string RightDisplayName =>
            Battle != null && Battle.Right != null
                ? Battle.Right.DisplayName
                : releasedRightDisplayName;

        /// <summary>
        /// 释放战斗回放用的大型时间轴与战前快照引用，仅保留轻量结果摘要字段，
        /// 避免长对局中数百场战斗的回放数据长期驻留托管堆。
        /// </summary>
        public void ReleasePlaybackData()
        {
            if (Battle != null &&
                Battle.Right != null &&
                string.IsNullOrEmpty(releasedRightDisplayName))
            {
                releasedRightDisplayName = Battle.Right.DisplayName;
            }

            Battle = null;
            Timeline = Array.Empty<GameEvent>();
        }
    }
}
