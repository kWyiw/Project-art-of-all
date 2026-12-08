using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;

namespace ProjectArtOfAll.Core.Commands
{
    public enum HomeUpgradeChoice
    {
        Auto = 0,
        Decline = 1,
        SpendShards = 2,
        SpendWins = 3
    }

    /// <summary>
    /// Requests movement toward a specific stopping node.
    /// TargetNodeId is null when the player chooses to continue rather than stop.
    /// FirstForkDirection is the zero-based outgoing-edge index at the first fork.
    /// R-MOVE-003: intermediate tiles are Pass; the endpoint or the chosen
    /// stopping tile is Arrival.
    /// </summary>
    public sealed class MoveCommand : IMatchCommand
    {
        public MoveCommand(
            int playerId,
            int? targetNodeId = null,
            int? firstForkDirection = null,
            IEnumerable<int> forkDirections = null,
            bool avoidEncounter = false,
            HomeUpgradeChoice homeUpgradeChoice = HomeUpgradeChoice.Auto,
            bool deferHomeUpgrade = false,
            bool deferCombat = false)
        {
            PlayerId = playerId;
            TargetNodeId = targetNodeId;
            FirstForkDirection = firstForkDirection;
            ForkDirections = new ReadOnlyCollection<int>(
                new List<int>(forkDirections ?? Array.Empty<int>()).ToArray());
            AvoidEncounter = avoidEncounter;
            UpgradeChoice = homeUpgradeChoice;
            DeferHomeUpgrade = deferHomeUpgrade;
            DeferCombat = deferCombat;
        }

        public int PlayerId { get; }
        public int? TargetNodeId { get; }
        public int? FirstForkDirection { get; }
        public IReadOnlyList<int> ForkDirections { get; }

        /// <summary>
        /// R-MOVE-009：正好停在别人所在的格子上时，玩家可以「避开」——不结算战斗，
        /// 两人同格（R-TILE-009），这一回合照常结束。
        /// </summary>
        public bool AvoidEncounter { get; }

        /// <summary>
        /// 停在 Home 格时的升级选择：Auto 按默认规则，Decline 不升级，SpendShards/SpendWins 分别按碎片或胜场达标升级（不扣除）。
        /// </summary>
        public HomeUpgradeChoice UpgradeChoice { get; }

        /// <summary>
        /// 停在 Home 格且先结算战斗时延后到战斗播完再确认升级。
        /// </summary>
        public bool DeferHomeUpgrade { get; }

        /// <summary>
        /// 是否挂起战斗到前端倒计时/Skip 预备阶段结束后再调用 ResolvePendingCombatCommand 结算。
        /// </summary>
        public bool DeferCombat { get; }
    }
}
