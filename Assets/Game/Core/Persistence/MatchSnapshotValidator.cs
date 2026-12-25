using System;
using System.Collections.Generic;
using System.Globalization;
using ProjectArtOfAll.Core.Cards;
using ProjectArtOfAll.Core.Commands;
using ProjectArtOfAll.Core.Match;

namespace ProjectArtOfAll.Core.Persistence
{
    /// <summary>
    /// 对局快照不变量校验器（纵深防御）：
    /// 即使在 Editor 明文调试或异常恢复路径下，也拒绝越界等级、重叠/超容量卡槽、重复 UID、非法枚举及非法随机数状态。
    /// </summary>
    public static class MatchSnapshotValidator
    {
        public const int ExpectedPlayerCount = 4;

        public static bool IsValid(
            MatchSnapshot match,
            ICardCatalog catalog,
            out string failureReason)
        {
            failureReason = null;
            if (match == null)
            {
                failureReason = "Match snapshot is null.";
                return false;
            }

            if (catalog == null)
            {
                failureReason = "Card catalog is null.";
                return false;
            }

            if (match.Players == null || match.Players.Count != ExpectedPlayerCount)
            {
                failureReason = "Match snapshot must contain exactly 4 players.";
                return false;
            }

            if (match.CurrentPlayerIndex < 0 || match.CurrentPlayerIndex >= ExpectedPlayerCount)
            {
                failureReason = "CurrentPlayerIndex out of range.";
                return false;
            }

            if (match.RoundNumber < 1 || match.TurnNumber < 1 || match.NextCardUid < 1)
            {
                failureReason = "RoundNumber, TurnNumber, or NextCardUid is invalid.";
                return false;
            }

            if (!Enum.IsDefined(typeof(MatchPhase), match.Phase))
            {
                failureReason = "MatchPhase is undefined.";
                return false;
            }

            MatchPhase phase = (MatchPhase)match.Phase;
            if (phase == MatchPhase.AwaitMove && match.LastRoll <= 0)
            {
                failureReason = "AwaitMove snapshot requires LastRoll > 0.";
                return false;
            }

            if (match.LastRoll < 0)
            {
                failureReason = "LastRoll cannot be negative.";
                return false;
            }

            if (match.WinnerPlayerId < -1 || match.WinnerPlayerId >= ExpectedPlayerCount)
            {
                failureReason = "WinnerPlayerId out of range.";
                return false;
            }

            if (match.EndgameTriggerPlayerId < -1 || match.EndgameTriggerPlayerId >= ExpectedPlayerCount)
            {
                failureReason = "EndgameTriggerPlayerId out of range.";
                return false;
            }

            if (!TryParseUInt64(match.Seed) ||
                !TryParseUInt64(match.RandomState) ||
                !TryParseUInt64(match.ShopRandomState) ||
                !TryParseUInt64(match.RewardRandomState) ||
                !TryParseUInt64(match.CombatRandomState) ||
                !TryParseUInt64(match.EventRandomState) ||
                !TryParseUInt64(match.MonsterRandomState))
            {
                failureReason = "One or more RNG state strings are not valid UInt64 values.";
                return false;
            }

            if (match.MonsterPools != null)
            {
                for (int index = 0; index < match.MonsterPools.Count; index++)
                {
                    MonsterPoolSnapshot pool = match.MonsterPools[index];
                    if (pool == null || pool.NodeId < 0 || pool.Count < 0)
                    {
                        failureReason = "MonsterPool entry is invalid.";
                        return false;
                    }
                }
            }

            if (match.Traps != null)
            {
                for (int index = 0; index < match.Traps.Count; index++)
                {
                    BoardTrapSnapshot trap = match.Traps[index];
                    if (trap == null ||
                        trap.NodeId < 0 ||
                        !Enum.IsDefined(typeof(BoardTrapKind), trap.Kind) ||
                        trap.OwnerPlayerId < -1 ||
                        trap.OwnerPlayerId >= ExpectedPlayerCount ||
                        trap.Charges < 0 ||
                        trap.Amount < 0)
                    {
                        failureReason = "BoardTrap entry is invalid.";
                        return false;
                    }
                }
            }

            HashSet<int> seenCardUids = new HashSet<int>();
            for (int playerIndex = 0; playerIndex < match.Players.Count; playerIndex++)
            {
                MatchPlayerSnapshot player = match.Players[playerIndex];
                if (player == null || player.Id != playerIndex)
                {
                    failureReason = "Player entry is null or Id does not match seat index.";
                    return false;
                }

                if (player.Level < 1 || player.Level > 6)
                {
                    failureReason = "Player level out of range (expected 1..6).";
                    return false;
                }

                if (player.Shards < 0 ||
                    player.Wins < 0 ||
                    player.ImmobileRounds < 0 ||
                    player.SkipTurns < 0 ||
                    player.PendingNonCombatRollBonusCharges < 0 ||
                    player.PendingNextNonCombatRollFlatBonus < 0)
                {
                    failureReason = "Player numeric stats contain negative values.";
                    return false;
                }

                if (!Enum.IsDefined(typeof(NormaType), player.Norma))
                {
                    failureReason = "Player Norma enum value is undefined.";
                    return false;
                }

                if (player.BattleModifiers != null)
                {
                    for (int modIndex = 0; modIndex < player.BattleModifiers.Count; modIndex++)
                    {
                        BattleModifierSnapshot mod = player.BattleModifiers[modIndex];
                        if (mod == null ||
                            mod.BattlesRemaining < 0 ||
                            mod.ShieldPercent < 0 ||
                            mod.DamageBonus < 0 ||
                            mod.BlockBonus < 0 ||
                            mod.HealBonus < 0 ||
                            mod.PoisonBonus < 0 ||
                            mod.BurnBonus < 0 ||
                            mod.RegenerationBonus < 0)
                        {
                            failureReason = "Player BattleModifier entry is invalid.";
                            return false;
                        }
                    }
                }

                if (!ValidateSlots(
                        player.BagSlots,
                        LoadoutRules.BagCapacity,
                        catalog,
                        seenCardUids,
                        out failureReason))
                {
                    return false;
                }

                int battleCapacity = LoadoutRules.GetBattleCapacity(player.Level);
                if (!ValidateSlots(
                        player.BattleSlots,
                        battleCapacity,
                        catalog,
                        seenCardUids,
                        out failureReason))
                {
                    return false;
                }
            }

            if (phase == MatchPhase.AwaitNorma &&
                match.Players[match.CurrentPlayerIndex].Level >= 6)
            {
                failureReason = "AwaitNorma snapshot is invalid for a level-6 player.";
                return false;
            }

            if (!ValidateTransientState(match, catalog, out failureReason))
            {
                return false;
            }

            return true;
        }

        private static bool ValidateTransientState(
            MatchSnapshot match,
            ICardCatalog catalog,
            out string failureReason)
        {
            failureReason = null;

            if (match.MoveCandidates != null)
            {
                for (int index = 0; index < match.MoveCandidates.Count; index++)
                {
                    MovementCandidateSnapshot candidate = match.MoveCandidates[index];
                    if (candidate == null || candidate.Path == null)
                    {
                        failureReason = "MoveCandidates contains a null entry or null path.";
                        return false;
                    }
                }
            }

            if (match.RewardChoiceCardIds != null)
            {
                for (int index = 0; index < match.RewardChoiceCardIds.Count; index++)
                {
                    string cardId = match.RewardChoiceCardIds[index];
                    if (string.IsNullOrEmpty(cardId) ||
                        !catalog.TryGet(cardId, out CardDefinition def) ||
                        def == null)
                    {
                        failureReason = "RewardChoiceCardIds references unknown CardId.";
                        return false;
                    }
                }
            }

            if (match.HasShop && match.Shop != null)
            {
                if (match.Shop.RemainingRerolls < 0)
                {
                    failureReason = "Shop RemainingRerolls cannot be negative.";
                    return false;
                }

                if (match.Shop.Offers != null)
                {
                    for (int index = 0; index < match.Shop.Offers.Count; index++)
                    {
                        ShopOfferSnapshot offer = match.Shop.Offers[index];
                        if (offer == null ||
                            offer.Price < 0 ||
                            string.IsNullOrEmpty(offer.CardId) ||
                            !catalog.TryGet(offer.CardId, out CardDefinition def) ||
                            def == null)
                        {
                            failureReason = "Shop offer contains invalid Price or unknown CardId.";
                            return false;
                        }
                    }
                }
            }

            if (match.HasEvent && match.Event != null)
            {
                if (match.Event.NodeId < 0 ||
                    !Enum.IsDefined(typeof(MatchEventKind), match.Event.Kind))
                {
                    failureReason = "Event snapshot contains invalid NodeId or Kind.";
                    return false;
                }
            }

            if (match.HasPendingCombat && match.PendingCombat != null)
            {
                PendingCombatSnapshot pc = match.PendingCombat;
                if (pc.AttackerId < 0 ||
                    pc.AttackerId >= ExpectedPlayerCount ||
                    pc.ArrivalNodeId < 0 ||
                    !Enum.IsDefined(typeof(HomeUpgradeChoice), pc.UpgradeChoice))
                {
                    failureReason = "PendingCombat header fields are out of range.";
                    return false;
                }

                if (pc.PvpDefenderIds != null)
                {
                    for (int index = 0; index < pc.PvpDefenderIds.Count; index++)
                    {
                        int defenderId = pc.PvpDefenderIds[index];
                        if (defenderId < 0 ||
                            defenderId >= ExpectedPlayerCount ||
                            defenderId == pc.AttackerId)
                        {
                            failureReason = "PendingCombat PvpDefenderIds contains invalid seat id.";
                            return false;
                        }
                    }
                }

                if (!string.IsNullOrEmpty(pc.MonsterId))
                {
                    if (pc.MonsterMaxHealth < 1 ||
                        pc.MonsterLoadoutLevel < 1 ||
                        pc.MonsterLoadoutLevel > 6 ||
                        pc.MonsterInitialShield < 0)
                    {
                        failureReason = "PendingCombat monster stats are out of range.";
                        return false;
                    }

                    int monsterCapacity = LoadoutRules.GetBattleCapacity(pc.MonsterLoadoutLevel);
                    int monsterWidth = 0;
                    if (pc.MonsterCardIds != null)
                    {
                        for (int index = 0; index < pc.MonsterCardIds.Count; index++)
                        {
                            string cardId = pc.MonsterCardIds[index];
                            if (string.IsNullOrEmpty(cardId) ||
                                !catalog.TryGet(cardId, out CardDefinition def) ||
                                def == null)
                            {
                                failureReason = "PendingCombat MonsterCardIds references unknown CardId.";
                                return false;
                            }

                            monsterWidth += def.SlotSize;
                            if (monsterWidth > monsterCapacity)
                            {
                                failureReason = "PendingCombat monster cards exceed battle capacity.";
                                return false;
                            }
                        }
                    }
                }
            }

            return true;
        }

        private static bool ValidateSlots(
            List<CardSlotSnapshot> slots,
            int capacity,
            ICardCatalog catalog,
            HashSet<int> seenCardUids,
            out string failureReason)
        {
            failureReason = null;
            if (slots == null)
            {
                return true;
            }

            int occupiedMask = 0;
            for (int index = 0; index < slots.Count; index++)
            {
                CardSlotSnapshot slot = slots[index];
                if (slot == null)
                {
                    failureReason = "Card slot entry is null.";
                    return false;
                }

                if (slot.Uid < 0 || !seenCardUids.Add(slot.Uid))
                {
                    failureReason = "Card slot has invalid or duplicate Uid.";
                    return false;
                }

                if (string.IsNullOrEmpty(slot.CardId) ||
                    !catalog.TryGet(slot.CardId, out CardDefinition def) ||
                    def == null)
                {
                    failureReason = "Card slot references unknown CardId.";
                    return false;
                }

                int size = def.SlotSize;
                if (size < 1 || size > 3 || slot.Column < 0 || slot.Column + size > capacity)
                {
                    failureReason = "Card slot column or size exceeds zone capacity.";
                    return false;
                }

                for (int col = slot.Column; col < slot.Column + size; col++)
                {
                    int bit = 1 << col;
                    if ((occupiedMask & bit) != 0)
                    {
                        failureReason = "Card slots overlap in the same zone.";
                        return false;
                    }

                    occupiedMask |= bit;
                }

                int minValueBonus = Math.Min(0, -def.Value);
                int maxValueBonus = Math.Max(0, 20 - def.Value);
                if (slot.ValueBonus < minValueBonus ||
                    slot.ValueBonus > maxValueBonus ||
                    slot.PermanentDiceModifier < -5 ||
                    slot.PermanentDiceModifier > 5 ||
                    slot.PermanentDiceCountBonus < -2 ||
                    slot.PermanentDiceCountBonus > 4 ||
                    slot.PermanentHealingModifier < -5 ||
                    slot.PermanentHealingModifier > 5)
                {
                    failureReason = "Card slot permanent growth modifier out of valid range.";
                    return false;
                }
            }

            return true;
        }

        private static bool TryParseUInt64(string text)
        {
            return !string.IsNullOrEmpty(text) &&
                   ulong.TryParse(
                       text,
                       NumberStyles.Integer,
                       CultureInfo.InvariantCulture,
                       out _);
        }
    }
}
