using System;
using System.Collections.Generic;

namespace ProjectArtOfAll.Core.Match
{
    /// <summary>
    /// Serializable snapshot of a match at a turn-initial boundary (or finished state).
    /// Pure C# data compatible with Unity's JsonUtility.
    /// </summary>
    [Serializable]
    public sealed class MatchSnapshot
    {
        public string Seed = "0";
        public string RandomState = "0";
        public string ShopRandomState = "0";
        public string RewardRandomState = "0";
        public string CombatRandomState = "0";
        public string EventRandomState = "0";
        public string MonsterRandomState = "0";
        public int NextCardUid = 1;

        public int CurrentPlayerIndex;
        public int RoundNumber = 1;
        public int TurnNumber = 1;
        public int Phase;
        public int WinnerPlayerId = -1;
        public bool ImmediateEndgameBossOnFirstLevelSix;
        public bool IsEndgameActive;
        public int EndgameTriggerPlayerId = -1;
        public int LastRoll;
        public int KillTimeStartRound = -1;
        public int KillTimeEndRound = -1;

        public List<MonsterPoolSnapshot> MonsterPools = new List<MonsterPoolSnapshot>();
        public List<BoardTrapSnapshot> Traps = new List<BoardTrapSnapshot>();
        public List<MatchPlayerSnapshot> Players = new List<MatchPlayerSnapshot>();
    }

    [Serializable]
    public sealed class MonsterPoolSnapshot
    {
        public int NodeId;
        public int Count;
    }

    [Serializable]
    public sealed class BoardTrapSnapshot
    {
        public int NodeId;
        public int Kind;
        public int OwnerPlayerId;
        public int Charges;
        public int Amount;
        public int ExpiresAtRound = -1;
    }

    [Serializable]
    public sealed class MatchPlayerSnapshot
    {
        public int Id;
        public string Name;
        public string CharacterId = string.Empty;
        public int HomeNode;
        public int CurrentNode;
        public int LastArrivalNode = -1;
        public bool HasMoved;
        public int ImmobileRounds;
        public int PendingNonCombatRollBonusCharges;
        public int PendingNextNonCombatRollFlatBonus;
        public int SkipTurns;
        public int Level = 1;
        public int Shards;
        public int Wins;
        public int Norma;
        public List<BattleModifierSnapshot> BattleModifiers = new List<BattleModifierSnapshot>();
        public List<CardSlotSnapshot> BagSlots = new List<CardSlotSnapshot>();
        public List<CardSlotSnapshot> BattleSlots = new List<CardSlotSnapshot>();
    }

    [Serializable]
    public sealed class BattleModifierSnapshot
    {
        public int ShieldPercent;
        public int DamageBonus;
        public int BlockBonus;
        public int BattlesRemaining;
        public int HealBonus;
        public int PoisonBonus;
        public int BurnBonus;
        public int RegenerationBonus;
    }

    [Serializable]
    public sealed class CardSlotSnapshot
    {
        public int Column;
        public int Uid;
        public string CardId;
        public int ValueBonus;
        public int PermanentDiceModifier;
        public int PermanentDiceCountBonus;
        public int PermanentHealingModifier;
    }
}
