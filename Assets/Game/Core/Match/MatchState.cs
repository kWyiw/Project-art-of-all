using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using ProjectArtOfAll.Core.Board;
using ProjectArtOfAll.Core.Util;

namespace ProjectArtOfAll.Core.Match
{
    public sealed class MatchState
    {
        private readonly List<MatchPlayerState> players;
        private readonly Dictionary<int, int> monsterPools =
            new Dictionary<int, int>();
        private readonly List<BoardTrap> traps = new List<BoardTrap>();

        internal MatchState(MapGraph graph, ulong seed, bool immediateEndgameBossOnFirstLevelSix = false)
        {
            Seed = seed;
            ImmediateEndgameBossOnFirstLevelSix = immediateEndgameBossOnFirstLevelSix;
            Players = new ReadOnlyCollection<MatchPlayerState>(players = new List<MatchPlayerState>());
            Map = graph;
            CurrentPlayerIndex = 0;
            RoundNumber = 1;
            TurnNumber = 1;
            Phase = MatchPhase.AwaitRoll;
            WinnerPlayerId = -1;
            EndgameTriggerPlayerId = -1;
            KillTimeStartRound = -1;
            KillTimeEndRound = -1;

            foreach (MapNode node in graph.Nodes)
            {
                if (IsMonsterTile(node.TileType))
                {
                    monsterPools[node.Id] = 3;
                }
            }
        }

        public ulong Seed { get; }
        public bool ImmediateEndgameBossOnFirstLevelSix { get; internal set; }
        public MapGraph Map { get; }
        public IReadOnlyList<MatchPlayerState> Players { get; }
        public int CurrentPlayerIndex { get; internal set; }
        public int RoundNumber { get; internal set; }
        public int TurnNumber { get; internal set; }
        public MatchPhase Phase { get; internal set; }
        public int WinnerPlayerId { get; internal set; }
        public bool IsEndgameActive { get; internal set; }
        public int EndgameTriggerPlayerId { get; internal set; }
        public int LastRoll { get; internal set; }
        public int KillTimeStartRound { get; internal set; }
        public int KillTimeEndRound { get; internal set; }
        public bool IsKillTimeActive =>
            KillTimeStartRound > 0 &&
            RoundNumber >= KillTimeStartRound &&
            RoundNumber <= KillTimeEndRound;
        public MatchPlayerState CurrentPlayer => Players[CurrentPlayerIndex];

        /// <summary>
        /// R-MON-001. Late takes precedence: if one player reaches Lv.4 before every
        /// player reaches Lv.2, later monster encounters still use the late roster.
        /// </summary>
        public MonsterPhase MonsterPhase
        {
            get
            {
                if (Players.Any(player => player.Level >= 4))
                {
                    return MonsterPhase.Late;
                }

                return Players.All(player => player.Level >= 2)
                    ? MonsterPhase.Mid
                    : MonsterPhase.Early;
            }
        }

        /// <summary>地块上还生效的陷阱（铁丝网 / 路障），按放置顺序。</summary>
        public IReadOnlyList<BoardTrap> Traps => traps;

        public IReadOnlyList<BoardTrap> TrapsAt(int nodeId)
        {
            List<BoardTrap> found = new List<BoardTrap>();
            foreach (BoardTrap trap in traps)
            {
                if (trap.NodeId == nodeId)
                {
                    found.Add(trap);
                }
            }

            return found;
        }

        internal BoardTrap AddTrap(
            int nodeId,
            BoardTrapKind kind,
            int ownerPlayerId,
            int charges,
            int amount = 0,
            int expiresAtRound = -1)
        {
            BoardTrap trap = new BoardTrap(
                nodeId,
                kind,
                ownerPlayerId,
                charges,
                amount,
                expiresAtRound);
            traps.Add(trap);
            return trap;
        }

        internal void RemoveTrap(BoardTrap trap)
        {
            traps.Remove(trap);
        }

        internal void SyncTimedTrapsForRound(int roundNumber)
        {
            for (int index = traps.Count - 1; index >= 0; index--)
            {
                BoardTrap trap = traps[index];
                if (trap.ExpiresAtRound <= 0)
                {
                    continue;
                }

                int remaining = trap.ExpiresAtRound - roundNumber;
                if (remaining <= 0)
                {
                    traps.RemoveAt(index);
                }
                else
                {
                    trap.Charges = remaining;
                }
            }
        }

        internal IReadOnlyDictionary<int, int> RawMonsterPools => monsterPools;

        internal void RestorePoolsAndTraps(
            IEnumerable<KeyValuePair<int, int>> pools,
            IEnumerable<BoardTrap> savedTraps)
        {
            monsterPools.Clear();
            if (pools != null)
            {
                foreach (KeyValuePair<int, int> pair in pools)
                {
                    monsterPools[pair.Key] = pair.Value;
                }
            }

            traps.Clear();
            if (savedTraps != null)
            {
                traps.AddRange(savedTraps);
            }
        }

        internal MatchPlayerState AddRestoredPlayer(
            int id,
            string name,
            int homeNode,
            int currentNode)
        {
            MatchPlayerState player = new MatchPlayerState(
                id,
                name,
                homeNode,
                currentNode);
            players.Add(player);
            return player;
        }

        internal MatchPlayerState AddPlayer(
            string name,
            int homeNode,
            IEnumerable<Cards.CardInstance> cards)
        {
            MatchPlayerState player = new MatchPlayerState(
                players.Count,
                name,
                homeNode,
                homeNode,
                cards);
            players.Add(player);
            return player;
        }

        public IReadOnlyDictionary<int, int> GetPlayerNodeIds()
        {
            return Players.ToDictionary(player => player.Id, player => player.CurrentNode);
        }

        public int GetMonsterPool(int nodeId)
        {
            MapNode node = Map.GetNode(nodeId);
            if (IsMonsterTile(node.TileType) && MonsterPhase == MonsterPhase.Late)
            {
                return 10;
            }

            return monsterPools.TryGetValue(nodeId, out int value) ? value : 0;
        }

        public bool IsBossNode(int nodeId)
        {
            MapNode node = Map.GetNode(nodeId);
            return IsMonsterTile(node.TileType) && MonsterPhase == MonsterPhase.Late;
        }

        internal int TakeMonsterPool(int nodeId)
        {
            if (IsBossNode(nodeId))
            {
                return 10;
            }

            int value = GetMonsterPool(nodeId);
            monsterPools[nodeId] = 0;
            return value;
        }

        internal void RefillMonsterPools()
        {
            foreach (MapNode node in Map.Nodes)
            {
                if (IsMonsterTile(node.TileType))
                {
                    if (!monsterPools.ContainsKey(node.Id))
                    {
                        monsterPools[node.Id] = 3;
                    }
                    else if (monsterPools[node.Id] <= 0)
                    {
                        monsterPools[node.Id] = 3;
                    }
                }
            }
        }

        public static bool IsMonsterTile(TileType type)
        {
            return type == TileType.Monster || type == TileType.Boss;
        }

        internal void StartKillTime(int rounds)
        {
            if (rounds <= 0)
            {
                return;
            }

            int nextStart = RoundNumber + 1;
            int nextEnd = nextStart + rounds - 1;
            if (IsKillTimeActive)
            {
                // 杀戮时间已处于生效期时保留当前起始轮，只向后顺延结束轮，不得关闭本轮剩余玩家的杀戮时间。
                KillTimeEndRound = System.Math.Max(KillTimeEndRound, nextEnd);
                return;
            }

            if (KillTimeStartRound == nextStart && KillTimeEndRound >= nextStart)
            {
                KillTimeEndRound = System.Math.Max(KillTimeEndRound, nextEnd);
                return;
            }

            KillTimeStartRound = nextStart;
            KillTimeEndRound = nextEnd;
        }

        public ulong ComputeHash(ulong randomState)
        {
            ulong hash = StableHash.Begin();
            hash = StableHash.Add(hash, Seed);
            hash = StableHash.Add(hash, randomState);
            hash = StableHash.Add(hash, CurrentPlayerIndex);
            hash = StableHash.Add(hash, RoundNumber);
            hash = StableHash.Add(hash, TurnNumber);
            hash = StableHash.Add(hash, (long)Phase);
            hash = StableHash.Add(hash, WinnerPlayerId);
            hash = StableHash.Add(hash, ImmediateEndgameBossOnFirstLevelSix ? 1L : 0L);
            hash = StableHash.Add(hash, IsEndgameActive ? 1L : 0L);
            hash = StableHash.Add(hash, EndgameTriggerPlayerId);
            hash = StableHash.Add(hash, LastRoll);
            hash = StableHash.Add(hash, (long)MonsterPhase);
            hash = StableHash.Add(hash, KillTimeStartRound);
            hash = StableHash.Add(hash, KillTimeEndRound);

            foreach (int nodeId in monsterPools.Keys.OrderBy(id => id))
            {
                hash = StableHash.Add(hash, nodeId);
                hash = StableHash.Add(hash, monsterPools[nodeId]);
            }

            foreach (BoardTrap trap in traps
                         .OrderBy(trap => trap.NodeId)
                         .ThenBy(trap => (long)trap.Kind))
            {
                hash = StableHash.Add(hash, trap.NodeId);
                hash = StableHash.Add(hash, (long)trap.Kind);
                hash = StableHash.Add(hash, trap.OwnerPlayerId);
                hash = StableHash.Add(hash, trap.Charges);
                hash = StableHash.Add(hash, trap.Amount);
                hash = StableHash.Add(hash, trap.ExpiresAtRound);
            }

            foreach (MatchPlayerState player in Players)
            {
                hash = player.AddToHash(hash);
            }

            return hash;
        }
    }
}
