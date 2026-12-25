using System;
using System.Collections.Generic;

namespace ProjectArtOfAll.Core.Match
{
    /// <summary>
    /// Serializable snapshot of a match. Turn-start saves only contain stable state;
    /// online snapshot sync also carries the currently open shop/reward/event/pending
    /// combat and move candidates so a client can resume mid-turn.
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

        // 等待态快照：回合初存档时这些字段为空；联机中途同步时用于恢复当前面板。
        public bool HasShop;
        public ShopSnapshot Shop;
        public List<string> RewardChoiceCardIds = new List<string>();
        public bool HasEvent;
        public EventSnapshot Event;
        public bool HasPendingCombat;
        public PendingCombatSnapshot PendingCombat;
        public List<MovementCandidateSnapshot> MoveCandidates = new List<MovementCandidateSnapshot>();
        public int PendingEventOptionIndex = -1;
        public int PendingEventShardCost;

        // 联机快照附加战绩与终局伤害（旧存档缺字段时保持空/默认，完全向后兼容）。
        public bool HasLastEndgameDamageDealt;
        public int LastEndgameDamageDealt;
        public List<PlayerStatisticsSnapshot> PlayerStats = new List<PlayerStatisticsSnapshot>();
    }

    [Serializable]
    public sealed class PlayerStatisticsSnapshot
    {
        public int PlayerId;
        public int Turns;
        public int ShardsGained;
        public int ShardsLost;
        public int WinsGained;
        public int PeakShards;
        public int CurrentShards;
        public int FinalWins;
        public int Level = 1;
        public int BattlesFought;
        public int BattlesWon;
        public int PlayerBattlesFought;
        public int PlayerBattlesWon;
        public int StealsWon;
        public int ShardsStolenFrom;
        public int CardsBought;
        public int CardsSold;
        public int LevelSixTurn = -1;
        public int LastNorma;
    }

    [Serializable]
    public sealed class ShopSnapshot
    {
        public int RemainingRerolls = 1;
        public List<ShopOfferSnapshot> Offers = new List<ShopOfferSnapshot>();
    }

    [Serializable]
    public sealed class ShopOfferSnapshot
    {
        public string CardId;
        public int Price;
        public bool IsAvailable = true;
    }

    [Serializable]
    public sealed class EventSnapshot
    {
        public int Kind;
        public int NodeId;
    }

    [Serializable]
    public sealed class MovementCandidateSnapshot
    {
        public int TargetNodeId;
        public List<int> Path = new List<int>();
    }

    [Serializable]
    public sealed class PendingCombatSnapshot
    {
        public int AttackerId;
        public int ArrivalNodeId;
        public List<int> PvpDefenderIds = new List<int>();
        public bool HasPendingMonster;
        public bool HasPendingEndgame;
        public bool MonsterBoss;
        public int UpgradeChoice;
        public bool DeferHomeUpgrade;
        public bool ArrivalTrapsResolved;
        public List<int> ReadyPlayerIds = new List<int>();

        public string MonsterId;
        public string MonsterDisplayName;
        public int MonsterMaxHealth;
        public int MonsterLoadoutLevel;
        public bool MonsterIsEndgameAnomaly;
        public int MonsterInitialShield;
        public List<string> MonsterCardIds = new List<string>();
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
        public List<string> DeletedCardIdsThisRound = new List<string>();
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
