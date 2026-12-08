using System;

namespace ProjectArtOfAll.Core.Combat
{
    /// <summary>
    /// 单侧在一场战斗结算中的净变化。ShardsDelta 是这场战斗直接导致的净碎片变化
    /// （含战斗内获得、怪物池/掠夺、被掠夺/失败损失），不含战斗后的回合末经济或全局发放。
    /// </summary>
    public sealed class CombatSideSettlement
    {
        public CombatSideSettlement(
            int shardsDelta,
            int winsDelta,
            int inCombatShards,
            int cardValueGain,
            int nonCombatRollCharges)
        {
            ShardsDelta = shardsDelta;
            WinsDelta = winsDelta;
            InCombatShards = inCombatShards;
            CardValueGain = cardValueGain;
            NonCombatRollCharges = Math.Max(0, nonCombatRollCharges);
        }

        public int ShardsDelta { get; }
        public int WinsDelta { get; }

        /// <summary>战斗内卡牌直接获得的碎片，是 ShardsDelta 的子集，用于 UI 拆分说明。</summary>
        public int InCombatShards { get; }

        /// <summary>战斗内价值成长合计，可为正/负。</summary>
        public int CardValueGain { get; }

        public int NonCombatRollCharges { get; }
    }

    /// <summary>
    /// 一场战斗的权威结算摘要。由内核在结算时生成，UI 只读，不再从事件流反推。
    /// </summary>
    public sealed class CombatSettlement
    {
        public CombatSettlement(
            int attackerId,
            int defenderId,
            int winnerPlayerId,
            bool isDraw,
            bool isPvp,
            bool isBoss,
            bool isKillTime,
            bool isEndgame,
            int poolReward,
            int killTimeSteal,
            int biovirusTransformCount,
            string opponentName,
            int endSecond,
            int endgameDamage,
            CombatSideSettlement attacker,
            CombatSideSettlement defender)
        {
            AttackerId = attackerId;
            DefenderId = defenderId;
            WinnerPlayerId = winnerPlayerId;
            IsDraw = isDraw;
            IsPvp = isPvp;
            IsBoss = isBoss;
            IsKillTime = isKillTime;
            IsEndgame = isEndgame;
            PoolReward = Math.Max(0, poolReward);
            KillTimeSteal = Math.Max(0, killTimeSteal);
            BiovirusTransformCount = Math.Max(0, biovirusTransformCount);
            OpponentName = opponentName ?? string.Empty;
            EndSecond = Math.Max(0, endSecond);
            EndgameDamage = Math.Max(0, endgameDamage);
            Attacker = attacker ?? throw new ArgumentNullException(nameof(attacker));
            Defender = defender ?? throw new ArgumentNullException(nameof(defender));
        }

        public int AttackerId { get; }
        public int DefenderId { get; }
        public int WinnerPlayerId { get; }
        public bool IsDraw { get; }
        public bool IsPvp { get; }
        public bool IsBoss { get; }
        public bool IsKillTime { get; }
        public bool IsEndgame { get; }
        public int PoolReward { get; }
        public int KillTimeSteal { get; }
        public int BiovirusTransformCount { get; }
        public string OpponentName { get; }
        public int EndSecond { get; }
        public int EndgameDamage { get; }
        public CombatSideSettlement Attacker { get; }
        public CombatSideSettlement Defender { get; }
    }
}
