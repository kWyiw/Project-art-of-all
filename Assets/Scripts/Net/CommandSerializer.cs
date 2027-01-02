using System;
using System.Collections.Generic;
using System.Linq;
using ProjectArtOfAll.Core.Commands;
using ProjectArtOfAll.Core.Match;
using UnityEngine;

namespace ProjectArtOfAll.Net
{
    /// <summary>
    /// 基于 UnityEngine.JsonUtility 的正式对局命令序列化器。
    /// 联机模式下拒绝一切开发者调试命令。
    /// </summary>
    public static class CommandSerializer
    {
        private const string KindRoll = "roll";
        private const string KindMove = "move";
        private const string KindSetNorma = "set_norma";
        private const string KindChooseReward = "choose_reward";
        private const string KindShopAction = "shop_action";
        private const string KindSellCard = "sell_card";
        private const string KindMoveCard = "move_card";
        private const string KindSwapCards = "swap_cards";
        private const string KindEquipCard = "equip_card";
        private const string KindUnequipCard = "unequip_card";
        private const string KindHomeUpgrade = "home_upgrade";
        private const string KindResolvePendingCombat = "resolve_combat";
        private const string KindCombatPrepReady = "combat_prep_ready";
        private const string KindTurnPresentationComplete = "turn_presentation_complete";
        private const string KindEventChoice = "event_choice";
        private const string KindEventTeleport = "event_teleport";

        [Serializable]
        private sealed class CommandWire
        {
            public string kind = string.Empty;
            public int playerId;
            public bool hasTargetNodeId;
            public int targetNodeId;
            public bool hasFirstForkDirection;
            public int firstForkDirection;
            public int[] forkDirections;
            public bool avoidEncounter;
            public int upgradeChoice;
            public bool deferHomeUpgrade;
            public bool deferCombat;
            public int norma;
            public int choiceIndex;
            public int shopAction;
            public int offerIndex;
            public int cardUid;
            public bool toBattle;
            public int column;
            public bool hasSwapTargetColumn;
            public bool hasSwapDisplacedColumn;
            public int displacedColumn;
            public int[] targetCardUids;
            public int optionIndex;
            public int turnNumber;
        }

        public static bool IsNetworkAllowed(IMatchCommand command)
        {
            if (command == null)
            {
                return false;
            }

            switch (command)
            {
                case RollCommand _:
                case MoveCommand _:
                case SetNormaCommand _:
                case ChooseRewardCommand _:
                case ShopActionCommand _:
                case SellCardCommand _:
                case MoveCardCommand _:
                case SwapCardsCommand _:
                case EquipCardCommand _:
                case UnequipCardCommand _:
                case HomeUpgradeCommand _:
                case ResolvePendingCombatCommand _:
                case CombatPrepReadyCommand _:
                case TurnPresentationCompleteCommand _:
                case EventChoiceCommand _:
                case EventTeleportCommand _:
                    return true;
                default:
                    return false;
            }
        }

        public static bool TryGetPlayerId(IMatchCommand command, out int playerId)
        {
            switch (command)
            {
                case RollCommand c: playerId = c.PlayerId; return true;
                case MoveCommand c: playerId = c.PlayerId; return true;
                case SetNormaCommand c: playerId = c.PlayerId; return true;
                case ChooseRewardCommand c: playerId = c.PlayerId; return true;
                case ShopActionCommand c: playerId = c.PlayerId; return true;
                case SellCardCommand c: playerId = c.PlayerId; return true;
                case MoveCardCommand c: playerId = c.PlayerId; return true;
                case SwapCardsCommand c: playerId = c.PlayerId; return true;
                case EquipCardCommand c: playerId = c.PlayerId; return true;
                case UnequipCardCommand c: playerId = c.PlayerId; return true;
                case HomeUpgradeCommand c: playerId = c.PlayerId; return true;
                case ResolvePendingCombatCommand c: playerId = c.PlayerId; return true;
                case CombatPrepReadyCommand c: playerId = c.PlayerId; return true;
                case TurnPresentationCompleteCommand c: playerId = c.PlayerId; return true;
                case EventChoiceCommand c: playerId = c.PlayerId; return true;
                case EventTeleportCommand c: playerId = c.PlayerId; return true;
                default: playerId = -1; return false;
            }
        }

        public static bool IsFreeCardCommand(IMatchCommand command)
        {
            switch (command)
            {
                case MoveCardCommand _:
                case SwapCardsCommand _:
                case SellCardCommand _:
                case EquipCardCommand _:
                case UnequipCardCommand _:
                    return true;
                default:
                    return false;
            }
        }

        public static string GetKindName(IMatchCommand command)
        {
            switch (command)
            {
                case RollCommand _: return KindRoll;
                case MoveCommand _: return KindMove;
                case SetNormaCommand _: return KindSetNorma;
                case ChooseRewardCommand _: return KindChooseReward;
                case ShopActionCommand _: return KindShopAction;
                case SellCardCommand _: return KindSellCard;
                case MoveCardCommand _: return KindMoveCard;
                case SwapCardsCommand _: return KindSwapCards;
                case EquipCardCommand _: return KindEquipCard;
                case UnequipCardCommand _: return KindUnequipCard;
                case HomeUpgradeCommand _: return KindHomeUpgrade;
                case ResolvePendingCombatCommand _: return KindResolvePendingCombat;
                case CombatPrepReadyCommand _: return KindCombatPrepReady;
                case TurnPresentationCompleteCommand _: return KindTurnPresentationComplete;
                case EventChoiceCommand _: return KindEventChoice;
                case EventTeleportCommand _: return KindEventTeleport;
                default: return string.Empty;
            }
        }

        public static RejectedCommandCategory GetRejectionCategory(IMatchCommand command)
        {
            if (command == null)
            {
                return RejectedCommandCategory.Unknown;
            }

            if (!IsNetworkAllowed(command))
            {
                return RejectedCommandCategory.DisallowedDebug;
            }

            if (IsFreeCardCommand(command))
            {
                return RejectedCommandCategory.FreeCard;
            }

            if (command is CombatPrepReadyCommand)
            {
                return RejectedCommandCategory.CombatPrepReady;
            }

            if (command is TurnPresentationCompleteCommand)
            {
                return RejectedCommandCategory.TurnPresentation;
            }

            return RejectedCommandCategory.MainFlow;
        }

        public static bool IsMovementCommandKind(string kind)
        {
            return string.Equals(kind, KindRoll, StringComparison.Ordinal) ||
                   string.Equals(kind, KindMove, StringComparison.Ordinal) ||
                   string.Equals(kind, KindEventTeleport, StringComparison.Ordinal);
        }

        public static string Serialize(IMatchCommand command)
        {
            if (!IsNetworkAllowed(command))
            {
                throw new InvalidOperationException(
                    "Command type cannot be serialized over network: " +
                    (command != null ? command.GetType().Name : "null"));
            }

            CommandWire wire = new CommandWire();
            switch (command)
            {
                case RollCommand roll:
                    wire.kind = KindRoll;
                    wire.playerId = roll.PlayerId;
                    break;
                case MoveCommand move:
                    wire.kind = KindMove;
                    wire.playerId = move.PlayerId;
                    wire.hasTargetNodeId = move.TargetNodeId.HasValue;
                    wire.targetNodeId = move.TargetNodeId ?? -1;
                    wire.hasFirstForkDirection = move.FirstForkDirection.HasValue;
                    wire.firstForkDirection = move.FirstForkDirection ?? -1;
                    wire.forkDirections = move.ForkDirections != null
                        ? move.ForkDirections.ToArray()
                        : Array.Empty<int>();
                    wire.avoidEncounter = move.AvoidEncounter;
                    wire.upgradeChoice = (int)move.UpgradeChoice;
                    wire.deferHomeUpgrade = move.DeferHomeUpgrade;
                    wire.deferCombat = move.DeferCombat;
                    break;
                case SetNormaCommand norma:
                    wire.kind = KindSetNorma;
                    wire.playerId = norma.PlayerId;
                    wire.norma = (int)norma.Norma;
                    break;
                case ChooseRewardCommand reward:
                    wire.kind = KindChooseReward;
                    wire.playerId = reward.PlayerId;
                    wire.choiceIndex = reward.ChoiceIndex;
                    break;
                case ShopActionCommand shop:
                    wire.kind = KindShopAction;
                    wire.playerId = shop.PlayerId;
                    wire.shopAction = (int)shop.Action;
                    wire.offerIndex = shop.OfferIndex;
                    break;
                case SellCardCommand sell:
                    wire.kind = KindSellCard;
                    wire.playerId = sell.PlayerId;
                    wire.cardUid = sell.CardUid;
                    break;
                case MoveCardCommand moveCard:
                    wire.kind = KindMoveCard;
                    wire.playerId = moveCard.PlayerId;
                    wire.cardUid = moveCard.CardUid;
                    wire.toBattle = moveCard.ToBattle;
                    wire.column = moveCard.Column;
                    break;
                case SwapCardsCommand swap:
                    wire.kind = KindSwapCards;
                    wire.playerId = swap.PlayerId;
                    wire.cardUid = swap.CardUid;
                    wire.hasSwapTargetColumn = swap.TargetColumn >= 0;
                    wire.column = swap.TargetColumn;
                    wire.hasSwapDisplacedColumn = swap.DisplacedTargetColumn >= 0;
                    wire.displacedColumn = swap.DisplacedTargetColumn;
                    wire.targetCardUids = swap.TargetCardUids != null
                        ? swap.TargetCardUids.ToArray()
                        : Array.Empty<int>();
                    break;
                case EquipCardCommand equip:
                    wire.kind = KindEquipCard;
                    wire.playerId = equip.PlayerId;
                    wire.cardUid = equip.CardUid;
                    break;
                case UnequipCardCommand unequip:
                    wire.kind = KindUnequipCard;
                    wire.playerId = unequip.PlayerId;
                    wire.cardUid = unequip.CardUid;
                    break;
                case HomeUpgradeCommand upgrade:
                    wire.kind = KindHomeUpgrade;
                    wire.playerId = upgrade.PlayerId;
                    wire.upgradeChoice = (int)upgrade.Choice;
                    break;
                case ResolvePendingCombatCommand resolve:
                    wire.kind = KindResolvePendingCombat;
                    wire.playerId = resolve.PlayerId;
                    break;
                case CombatPrepReadyCommand ready:
                    wire.kind = KindCombatPrepReady;
                    wire.playerId = ready.PlayerId;
                    break;
                case TurnPresentationCompleteCommand presentation:
                    wire.kind = KindTurnPresentationComplete;
                    wire.playerId = presentation.PlayerId;
                    wire.turnNumber = presentation.TurnNumber;
                    break;
                case EventChoiceCommand evChoice:
                    wire.kind = KindEventChoice;
                    wire.playerId = evChoice.PlayerId;
                    wire.optionIndex = evChoice.OptionIndex;
                    break;
                case EventTeleportCommand evTeleport:
                    wire.kind = KindEventTeleport;
                    wire.playerId = evTeleport.PlayerId;
                    wire.targetNodeId = evTeleport.TargetNodeId;
                    break;
            }

            return JsonUtility.ToJson(wire);
        }

        public static bool TryDeserialize(string json, out IMatchCommand command)
        {
            command = null;
            if (string.IsNullOrEmpty(json))
            {
                return false;
            }

            CommandWire wire;
            try
            {
                wire = JsonUtility.FromJson<CommandWire>(json);
            }
            catch
            {
                return false;
            }

            if (wire == null || string.IsNullOrEmpty(wire.kind))
            {
                return false;
            }

            switch (wire.kind)
            {
                case KindRoll:
                    command = new RollCommand(wire.playerId);
                    return true;
                case KindMove:
                    command = new MoveCommand(
                        wire.playerId,
                        wire.hasTargetNodeId ? wire.targetNodeId : (int?)null,
                        wire.hasFirstForkDirection ? wire.firstForkDirection : (int?)null,
                        wire.forkDirections,
                        wire.avoidEncounter,
                        Enum.IsDefined(typeof(HomeUpgradeChoice), wire.upgradeChoice)
                            ? (HomeUpgradeChoice)wire.upgradeChoice
                            : HomeUpgradeChoice.Auto,
                        wire.deferHomeUpgrade,
                        wire.deferCombat);
                    return true;
                case KindSetNorma:
                    command = new SetNormaCommand(
                        wire.playerId,
                        Enum.IsDefined(typeof(NormaType), wire.norma)
                            ? (NormaType)wire.norma
                            : NormaType.Shard);
                    return true;
                case KindChooseReward:
                    command = new ChooseRewardCommand(wire.playerId, wire.choiceIndex);
                    return true;
                case KindShopAction:
                    command = new ShopActionCommand(
                        wire.playerId,
                        Enum.IsDefined(typeof(ShopActionType), wire.shopAction)
                            ? (ShopActionType)wire.shopAction
                            : ShopActionType.Leave,
                        wire.offerIndex);
                    return true;
                case KindSellCard:
                    command = new SellCardCommand(wire.playerId, wire.cardUid);
                    return true;
                case KindMoveCard:
                    command = new MoveCardCommand(wire.playerId, wire.cardUid, wire.toBattle, wire.column);
                    return true;
                case KindSwapCards:
                    command = new SwapCardsCommand(
                        wire.playerId,
                        wire.cardUid,
                        (IReadOnlyList<int>)(wire.targetCardUids ?? Array.Empty<int>()),
                        wire.hasSwapTargetColumn ? wire.column : -1,
                        wire.hasSwapDisplacedColumn ? wire.displacedColumn : -1);
                    return true;
                case KindEquipCard:
                    command = new EquipCardCommand(wire.playerId, wire.cardUid);
                    return true;
                case KindUnequipCard:
                    command = new UnequipCardCommand(wire.playerId, wire.cardUid);
                    return true;
                case KindHomeUpgrade:
                    command = new HomeUpgradeCommand(
                        wire.playerId,
                        Enum.IsDefined(typeof(HomeUpgradeChoice), wire.upgradeChoice)
                            ? (HomeUpgradeChoice)wire.upgradeChoice
                            : HomeUpgradeChoice.Decline);
                    return true;
                case KindResolvePendingCombat:
                    command = new ResolvePendingCombatCommand(wire.playerId);
                    return true;
                case KindCombatPrepReady:
                    command = new CombatPrepReadyCommand(wire.playerId);
                    return true;
                case KindTurnPresentationComplete:
                    command = new TurnPresentationCompleteCommand(
                        wire.playerId,
                        wire.turnNumber);
                    return true;
                case KindEventChoice:
                    command = new EventChoiceCommand(wire.playerId, wire.optionIndex);
                    return true;
                case KindEventTeleport:
                    command = new EventTeleportCommand(wire.playerId, wire.targetNodeId);
                    return true;
                default:
                    return false;
            }
        }
    }
}
