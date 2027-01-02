using System;
using System.Collections.Generic;
using System.Linq;
using ProjectArtOfAll.Core.Commands;

namespace ProjectArtOfAll.Core.Match
{
    public sealed class RollCommand : IMatchCommand
    {
        public RollCommand(int playerId)
        {
            PlayerId = playerId;
        }

        public int PlayerId { get; }
    }

    /// <summary>Editor/playtest-only roll that fixes the current movement range to 1–99.</summary>
    public sealed class DebugRollCommand : IMatchCommand
    {
        public DebugRollCommand(int playerId, int value)
        {
            if (value < 1 || value > 99)
            {
                throw new System.ArgumentOutOfRangeException(
                    nameof(value),
                    "Debug roll must be between 1 and 99.");
            }

            PlayerId = playerId;
            Value = value;
        }

        public int PlayerId { get; }
        public int Value { get; }
    }

    public sealed class SetNormaCommand : IMatchCommand
    {
        public SetNormaCommand(int playerId, NormaType norma)
        {
            PlayerId = playerId;
            Norma = norma;
        }

        public int PlayerId { get; }
        public NormaType Norma { get; }
    }

    public sealed class ChooseRewardCommand : IMatchCommand
    {
        public ChooseRewardCommand(int playerId, int choiceIndex)
        {
            PlayerId = playerId;
            ChoiceIndex = choiceIndex;
        }

        public int PlayerId { get; }
        public int ChoiceIndex { get; }
    }

    public enum ShopActionType
    {
        Buy = 0,
        Reroll = 1,
        Leave = 2
    }

    public sealed class ShopActionCommand : IMatchCommand
    {
        public ShopActionCommand(
            int playerId,
            ShopActionType action,
            int offerIndex = -1)
        {
            PlayerId = playerId;
            Action = action;
            OfferIndex = offerIndex;
        }

        public int PlayerId { get; }
        public ShopActionType Action { get; }
        public int OfferIndex { get; }
    }

    public sealed class SellCardCommand : IMatchCommand
    {
        public SellCardCommand(int playerId, int cardUid)
        {
            PlayerId = playerId;
            CardUid = cardUid;
        }

        public int PlayerId { get; }
        public int CardUid { get; }
    }

    /// <summary>
    /// Free card action (`大富翁层规则书.md` R-TURN-002): put a card into any legal column of
    /// the bag or the battle row. Cards may leave gaps between them on purpose
    /// (UI 规格 §3.2), so <see cref="Column"/> is a slot column, not a compacted index.
    /// </summary>
    public sealed class MoveCardCommand : IMatchCommand
    {
        public MoveCardCommand(int playerId, int cardUid, bool toBattle, int column)
        {
            PlayerId = playerId;
            CardUid = cardUid;
            ToBattle = toBattle;
            Column = column;
        }

        public int PlayerId { get; }
        public int CardUid { get; }
        public bool ToBattle { get; }

        /// <summary>目标栏位里最左一列的列号（0 起）。</summary>
        public int Column { get; }
    }

    public sealed class SwapCardsCommand : IMatchCommand
    {
        public SwapCardsCommand(
            int playerId,
            int firstCardUid,
            int secondCardUid,
            int targetColumn = -1,
            int displacedTargetColumn = -1)
            : this(playerId, firstCardUid, new[] { secondCardUid }, targetColumn, displacedTargetColumn)
        {
        }

        public SwapCardsCommand(
            int playerId,
            int cardUid,
            IReadOnlyList<int> targetCardUids,
            int targetColumn = -1,
            int displacedTargetColumn = -1)
        {
            PlayerId = playerId;
            CardUid = cardUid;
            FirstCardUid = cardUid;
            TargetCardUids = targetCardUids == null
                ? Array.Empty<int>()
                : targetCardUids.ToArray();
            SecondCardUid = TargetCardUids.Count > 0 ? TargetCardUids[0] : -1;
            TargetColumn = targetColumn;
            DisplacedTargetColumn = displacedTargetColumn;
        }

        public int PlayerId { get; }
        public int CardUid { get; }
        public IReadOnlyList<int> TargetCardUids { get; }
        public int FirstCardUid { get; }
        public int SecondCardUid { get; }

        /// <summary>
        /// 主卡（大卡/被拖卡）在目标行的起始列号；小于 0 表示按目标卡最左列自动推导（兼容旧等宽互换）。
        /// </summary>
        public int TargetColumn { get; }

        /// <summary>
        /// 被换位目标牌（如反向小换大时的小卡）在源行的显式落位起始列号；小于 0 表示按主卡旧区间相对位置推导。
        /// </summary>
        public int DisplacedTargetColumn { get; }
    }

    public sealed class EquipCardCommand : IMatchCommand
    {
        public EquipCardCommand(int playerId, int cardUid)
        {
            PlayerId = playerId;
            CardUid = cardUid;
        }

        public int PlayerId { get; }
        public int CardUid { get; }
    }

    public sealed class UnequipCardCommand : IMatchCommand
    {
        public UnequipCardCommand(int playerId, int cardUid)
        {
            PlayerId = playerId;
            CardUid = cardUid;
        }

        public int PlayerId { get; }
        public int CardUid { get; }
    }

    /// <summary>
    /// Local developer-only card injection. The UI gates this command behind
    /// GameSettings.DeveloperMode; it never advances the turn.
    /// </summary>
    public sealed class GrantCardCommand : IMatchCommand
    {
        public GrantCardCommand(int playerId, string cardId)
        {
            PlayerId = playerId;
            CardId = cardId;
        }

        public int PlayerId { get; }
        public string CardId { get; }
    }

    /// <summary>
    /// Local developer-only stats editor (shards / wins). The UI gates this command
    /// behind GameSettings.DeveloperMode; it never advances the turn.
    /// </summary>
    public sealed class SetPlayerStatsCommand : IMatchCommand
    {
        public SetPlayerStatsCommand(int playerId, int? shards = null, int? wins = null)
        {
            PlayerId = playerId;
            Shards = shards;
            Wins = wins;
        }

        public int PlayerId { get; }
        public int? Shards { get; }
        public int? Wins { get; }
    }

    /// <summary>开发者模式：直接呼出指定的棋盘事件面板，结算后恢复触发前阶段。</summary>
    public sealed class TriggerDeveloperEventCommand : IMatchCommand
    {
        public TriggerDeveloperEventCommand(int playerId, MatchEventKind kind)
        {
            PlayerId = playerId;
            Kind = kind;
        }

        public int PlayerId { get; }
        public MatchEventKind Kind { get; }
    }

    /// <summary>开发者模式：直接触发 6 级终局异变（可选立即进入与「???」的对战）。</summary>
    public sealed class TriggerDeveloperEndgameCommand : IMatchCommand
    {
        public TriggerDeveloperEndgameCommand(int playerId, bool startCombatImmediately = false)
        {
            PlayerId = playerId;
            StartCombatImmediately = startCombatImmediately;
        }

        public int PlayerId { get; }
        public bool StartCombatImmediately { get; }
    }

    /// <summary>
    /// 事件格上的选择（R-EVT-001）。<see cref="OptionIndex"/> 取 -1 表示不参与、
    /// 直接走完这一回合，所以碎片不够时永远有出路。
    /// </summary>
    public sealed class EventChoiceCommand : IMatchCommand
    {
        public EventChoiceCommand(int playerId, int optionIndex)
        {
            PlayerId = playerId;
            OptionIndex = optionIndex;
        }

        public int PlayerId { get; }

        public int OptionIndex { get; }
    }

    /// <summary>未知小径的指定地块选择。</summary>
    public sealed class EventTeleportCommand : IMatchCommand
    {
        public EventTeleportCommand(int playerId, int targetNodeId)
        {
            PlayerId = playerId;
            TargetNodeId = targetNodeId;
        }

        public int PlayerId { get; }
        public int TargetNodeId { get; }
    }

    /// <summary>Home 格战斗结算完成后提交升级路线的确认命令。</summary>
    public sealed class HomeUpgradeCommand : IMatchCommand
    {
        public HomeUpgradeCommand(int playerId, HomeUpgradeChoice choice)
        {
            PlayerId = playerId;
            Choice = choice;
        }

        public int PlayerId { get; }
        public HomeUpgradeChoice Choice { get; }
    }

    /// <summary>前端完成战斗预备倒计时或点击 Skip 后，用最新手牌快照真正结算挂起的战斗。</summary>
    public sealed class ResolvePendingCombatCommand : IMatchCommand
    {
        public ResolvePendingCombatCommand(int playerId)
        {
            PlayerId = playerId;
        }

        public int PlayerId { get; }
    }

    /// <summary>
    /// 联机准备期的单方 Ready/Skip。PvP 只有攻守双方都 Ready 才提前开战；
    /// PvE 只有发起者需要 Ready。超时仍由发起者的 7 秒倒计时兜底。
    /// </summary>
    public sealed class CombatPrepReadyCommand : IMatchCommand
    {
        public CombatPrepReadyCommand(int playerId)
        {
            PlayerId = playerId;
        }

        public int PlayerId { get; }
    }

    /// <summary>
    /// 联机回合屏障：本地已经播完该回合的移动/战斗/结算动画，房主可以放行下一回合命令。
    /// 该命令只由房主消费，不进入对局状态，也不广播。
    /// </summary>
    public sealed class TurnPresentationCompleteCommand : IMatchCommand
    {
        public TurnPresentationCompleteCommand(int playerId, int turnNumber)
        {
            PlayerId = playerId;
            TurnNumber = turnNumber;
        }

        public int PlayerId { get; }
        public int TurnNumber { get; }
    }

}
