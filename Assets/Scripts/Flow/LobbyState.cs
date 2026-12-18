using System;
using System.Collections.Generic;
using ProjectArtOfAll.Core.Match;
using UnityEngine;

namespace ProjectArtOfAll.Flow
{
    /// <summary>What occupies a lobby seat.</summary>
    public enum LobbySeatKind
    {
        Empty = 0,

        /// <summary>The player sitting at this machine.</summary>
        LocalHuman = 1,

        /// <summary>A human on another client.</summary>
        RemoteHuman = 2,

        Cpu = 3
    }

    public sealed class LobbySeatSnapshot
    {
        public int SeatIndex;
        public LobbySeatKind Kind;
        public ulong SteamId;
        public string DisplayName = string.Empty;
        public string CharacterId = string.Empty;
        public CpuArchetype Archetype = CpuArchetype.Aggressive;
        public CpuDifficulty Difficulty = CpuDifficulty.Normal;
        public bool Ready;
    }

    /// <summary>One seat of the ready room. Mutable only through <see cref="LobbyState"/>.</summary>
    public sealed class LobbySeat
    {
        internal LobbySeat(int index)
        {
            Index = index;
            Kind = LobbySeatKind.Empty;
            Archetype = CpuArchetype.Aggressive;
            Difficulty = CpuDifficulty.Normal;
            CharacterId = CharacterCatalog.DefaultForSeat(index).Id;
            DisplayName = string.Empty;
        }

        public int Index { get; }

        public LobbySeatKind Kind { get; internal set; }

        public ulong SteamId { get; internal set; }

        public string DisplayName { get; internal set; }

        public string CharacterId { get; internal set; }

        public CpuArchetype Archetype { get; internal set; }

        public CpuDifficulty Difficulty { get; internal set; }

        public bool Ready { get; internal set; }

        public bool IsHuman =>
            Kind == LobbySeatKind.LocalHuman || Kind == LobbySeatKind.RemoteHuman;

        public bool IsEmpty => Kind == LobbySeatKind.Empty;

        /// <summary>Player id used by the match kernel; identical to the seat index.</summary>
        public int PlayerId => Index;

        public string Title => "席位 " + (Index + 1);

        public string OccupantLabel
        {
            get
            {
                switch (Kind)
                {
                    case LobbySeatKind.LocalHuman:
                        if (!string.IsNullOrEmpty(DisplayName))
                        {
                            return DisplayName;
                        }

                        return Index == LobbyState.HostSeat ? "你 · 房主" : "你";
                    case LobbySeatKind.RemoteHuman:
                        return !string.IsNullOrEmpty(DisplayName)
                            ? DisplayName
                            : "远程玩家";
                    case LobbySeatKind.Cpu:
                        return LobbyState.ArchetypeLabel(Archetype)
                               + " · " + LobbyState.DifficultyLabel(Difficulty);
                    default:
                        return "空席位";
                }
            }
        }
    }

    /// <summary>
    /// Ready-room state: four seats, each carrying a unique character and seat index (1P~4P).
    /// </summary>
    public static class LobbyState
    {
        public const int SeatCount = 4;
        public const int HostSeat = 0;

        private static readonly CpuArchetype[] Archetypes =
        {
            CpuArchetype.Aggressive,
            CpuArchetype.Economist,
            CpuArchetype.Guardian,
            CpuArchetype.Hunter
        };

        private static readonly CpuDifficulty[] Difficulties =
        {
            CpuDifficulty.Easy,
            CpuDifficulty.Normal,
            CpuDifficulty.Hard
        };

        private static LobbySeat[] seats;

        /// <summary>Raised after any change, so the ready-room screen can repaint.</summary>
        public static event Action Changed;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            seats = null;
            Changed = null;
        }

        public static IReadOnlyList<LobbySeat> Seats
        {
            get
            {
                EnsureCreated();
                return seats;
            }
        }

        public static LobbySeat Get(int index)
        {
            EnsureCreated();
            if (index < 0 || index >= SeatCount)
            {
                throw new ArgumentOutOfRangeException(nameof(index));
            }

            return seats[index];
        }

        /// <summary>Fresh room: the local player sits at the host seat, the rest is empty.</summary>
        public static void Reset()
        {
            seats = new LobbySeat[SeatCount];
            for (int index = 0; index < SeatCount; index++)
            {
                seats[index] = new LobbySeat(index);
            }

            seats[HostSeat].Kind = LobbySeatKind.LocalHuman;
            seats[HostSeat].Ready = true;
            seats[HostSeat].CharacterId = CharacterCatalog.RedHoodId;
            Notify();
        }

        /// <summary>Restore lobby seat states from a save file without firing reset side-effects.</summary>
        public static void RestoreSeats(IReadOnlyList<LobbySeatSaveData> savedSeats)
        {
            EnsureCreated();
            if (savedSeats == null || savedSeats.Count != SeatCount)
            {
                return;
            }

            for (int index = 0; index < SeatCount; index++)
            {
                LobbySeatSaveData saved = savedSeats[index];
                if (saved == null)
                {
                    continue;
                }

                LobbySeat seat = seats[index];
                seat.Kind = Enum.IsDefined(typeof(LobbySeatKind), saved.Kind)
                    ? (LobbySeatKind)saved.Kind
                    : (index == HostSeat ? LobbySeatKind.LocalHuman : LobbySeatKind.Cpu);
                seat.Archetype = Enum.IsDefined(typeof(CpuArchetype), saved.Archetype)
                    ? (CpuArchetype)saved.Archetype
                    : Archetypes[index % Archetypes.Length];
                seat.Difficulty = Enum.IsDefined(typeof(CpuDifficulty), saved.Difficulty)
                    ? (CpuDifficulty)saved.Difficulty
                    : CpuDifficulty.Normal;
                seat.Ready = saved.Ready;
                seat.CharacterId = CharacterCatalog.Find(saved.CharacterId) != null
                    ? saved.CharacterId
                    : CharacterCatalog.DefaultForSeat(index).Id;
                seat.SteamId = 0;
                seat.DisplayName = string.Empty;
            }

            Notify();
        }

        /// <summary>Applies an authoritative host snapshot, allowing LocalHuman to sit on any seat 0..3.</summary>
        public static void ApplyRemoteLobbySnapshot(
            int localSeatIndex,
            IReadOnlyList<LobbySeatSnapshot> remoteSeats)
        {
            EnsureCreated();
            if (remoteSeats == null || remoteSeats.Count != SeatCount)
            {
                return;
            }

            for (int index = 0; index < SeatCount; index++)
            {
                LobbySeatSnapshot src = remoteSeats[index];
                LobbySeat dst = seats[index];
                if (src == null)
                {
                    dst.Kind = LobbySeatKind.Empty;
                    dst.SteamId = 0;
                    dst.DisplayName = string.Empty;
                    dst.Ready = false;
                    dst.CharacterId = CharacterCatalog.DefaultForSeat(index).Id;
                    continue;
                }

                LobbySeatKind resolvedKind = src.Kind;
                if (resolvedKind == LobbySeatKind.LocalHuman || resolvedKind == LobbySeatKind.RemoteHuman)
                {
                    resolvedKind = index == localSeatIndex
                        ? LobbySeatKind.LocalHuman
                        : LobbySeatKind.RemoteHuman;
                }

                dst.Kind = resolvedKind;
                dst.SteamId = src.SteamId;
                dst.DisplayName = src.DisplayName ?? string.Empty;
                dst.CharacterId = CharacterCatalog.Find(src.CharacterId) != null
                    ? src.CharacterId
                    : CharacterCatalog.DefaultForSeat(index).Id;
                dst.Archetype = src.Archetype;
                dst.Difficulty = src.Difficulty;
                dst.Ready = src.Ready;
            }

            Notify();
        }

        public static bool IsCharacterTaken(string characterId, int excludeSeat = -1)
        {
            EnsureCreated();
            if (string.IsNullOrEmpty(characterId))
            {
                return false;
            }

            for (int index = 0; index < SeatCount; index++)
            {
                if (index == excludeSeat)
                {
                    continue;
                }

                LobbySeat seat = seats[index];
                if (seat.IsEmpty)
                {
                    continue;
                }

                if (string.Equals(seat.CharacterId, characterId, StringComparison.Ordinal))
                {
                    return true;
                }
            }

            return false;
        }

        public static bool TrySetCharacter(int seatIndex, string characterId)
        {
            EnsureCreated();
            if (seatIndex < 0 || seatIndex >= SeatCount)
            {
                return false;
            }

            if (CharacterCatalog.Find(characterId) == null)
            {
                return false;
            }

            LobbySeat seat = seats[seatIndex];
            if (seat.IsEmpty)
            {
                return false;
            }

            if (string.Equals(seat.CharacterId, characterId, StringComparison.Ordinal))
            {
                return true;
            }

            if (IsCharacterTaken(characterId, excludeSeat: seatIndex))
            {
                return false;
            }

            seat.CharacterId = characterId;
            Notify();
            return true;
        }

        public static string PickFirstAvailableCharacter()
        {
            IReadOnlyList<CharacterSpec> all = CharacterCatalog.All;
            for (int index = 0; index < all.Count; index++)
            {
                if (!IsCharacterTaken(all[index].Id))
                {
                    return all[index].Id;
                }
            }

            return all[0].Id;
        }

        public static bool AreAllCharactersUnique()
        {
            EnsureCreated();
            HashSet<string> seen = new HashSet<string>(StringComparer.Ordinal);
            for (int index = 0; index < SeatCount; index++)
            {
                LobbySeat seat = seats[index];
                if (seat.IsEmpty)
                {
                    continue;
                }

                string charId = string.IsNullOrEmpty(seat.CharacterId)
                    ? CharacterCatalog.DefaultForSeat(index).Id
                    : seat.CharacterId;
                if (!seen.Add(charId))
                {
                    return false;
                }
            }

            return true;
        }

        public static string GetCharacterId(int playerId)
        {
            if (playerId < 0 || playerId >= SeatCount)
            {
                return CharacterCatalog.RedHoodId;
            }

            LobbySeat seat = Get(playerId);
            return CharacterCatalog.Get(seat.CharacterId).Id;
        }

        /// <summary>Put a CPU on an empty seat with a default (rotating) personality and unique character.</summary>
        public static bool AddCpu(int index)
        {
            return AddCpu(index, Archetypes[index % Archetypes.Length], GameSettings.CpuDifficultyTier);
        }

        public static bool AddCpu(int index, CpuArchetype archetype, CpuDifficulty difficulty)
        {
            LobbySeat seat = Get(index);
            if (!seat.IsEmpty)
            {
                return false;
            }

            seat.Kind = LobbySeatKind.Cpu;
            seat.SteamId = 0;
            seat.DisplayName = string.Empty;
            seat.Archetype = archetype;
            seat.Difficulty = difficulty;
            seat.Ready = true;
            seat.CharacterId = PickFirstAvailableCharacter();
            Notify();
            return true;
        }

        public static bool SetCpu(int index, CpuArchetype archetype, CpuDifficulty difficulty)
        {
            LobbySeat seat = Get(index);
            if (seat.Kind != LobbySeatKind.Cpu)
            {
                return false;
            }

            seat.Archetype = archetype;
            seat.Difficulty = difficulty;
            Notify();
            return true;
        }

        /// <summary>Clear a seat. The local human seat can never be removed in offline mode.</summary>
        public static bool Remove(int index)
        {
            LobbySeat seat = Get(index);
            if (seat.Kind == LobbySeatKind.LocalHuman)
            {
                return false;
            }

            seat.Kind = LobbySeatKind.Empty;
            seat.SteamId = 0;
            seat.DisplayName = string.Empty;
            seat.Ready = false;
            seat.Archetype = Archetypes[index % Archetypes.Length];
            seat.Difficulty = CpuDifficulty.Normal;
            seat.CharacterId = CharacterCatalog.DefaultForSeat(index).Id;
            Notify();
            return true;
        }

        public static bool CycleArchetype(int index, int delta)
        {
            LobbySeat seat = Get(index);
            if (seat.Kind != LobbySeatKind.Cpu)
            {
                return false;
            }

            int current = Array.IndexOf(Archetypes, seat.Archetype);
            int next = (current + delta) % Archetypes.Length;
            if (next < 0)
            {
                next += Archetypes.Length;
            }

            seat.Archetype = Archetypes[next];
            Notify();
            return true;
        }

        public static bool CycleDifficulty(int index, int delta)
        {
            LobbySeat seat = Get(index);
            if (seat.Kind != LobbySeatKind.Cpu)
            {
                return false;
            }

            int current = Array.IndexOf(Difficulties, seat.Difficulty);
            int next = (current + delta) % Difficulties.Length;
            if (next < 0)
            {
                next += Difficulties.Length;
            }

            seat.Difficulty = Difficulties[next];
            Notify();
            return true;
        }

        /// <summary>Reserve a seat for a remote client; keeps the room shape intact.</summary>
        public static bool SetRemoteHuman(int index)
        {
            LobbySeat seat = Get(index);
            if (seat.Kind == LobbySeatKind.LocalHuman)
            {
                return false;
            }

            seat.Kind = LobbySeatKind.RemoteHuman;
            seat.Ready = false;
            if (IsCharacterTaken(seat.CharacterId, excludeSeat: index))
            {
                seat.CharacterId = PickFirstAvailableCharacter();
            }

            Notify();
            return true;
        }

        public static bool ToggleReady(int index)
        {
            LobbySeat seat = Get(index);
            if (!seat.IsHuman)
            {
                return false;
            }

            seat.Ready = !seat.Ready;
            Notify();
            return true;
        }

        public static void SetReady(int index, bool ready)
        {
            LobbySeat seat = Get(index);
            if (!seat.IsHuman)
            {
                return;
            }

            if (seat.Ready == ready)
            {
                return;
            }

            seat.Ready = ready;
            Notify();
        }

        public static int FilledSeatCount
        {
            get
            {
                EnsureCreated();
                int count = 0;
                for (int index = 0; index < SeatCount; index++)
                {
                    if (!seats[index].IsEmpty)
                    {
                        count++;
                    }
                }

                return count;
            }
        }

        public static bool AllSeatsFilled => FilledSeatCount == SeatCount;

        public static bool AllHumansReady
        {
            get
            {
                EnsureCreated();
                for (int index = 0; index < SeatCount; index++)
                {
                    LobbySeat seat = seats[index];
                    if (seat.IsHuman && !seat.Ready)
                    {
                        return false;
                    }
                }

                return true;
            }
        }

        /// <summary>Host may start once every seat is occupied, every human is ready, and characters are unique.</summary>
        public static bool CanStart => AllSeatsFilled && AllHumansReady && AreAllCharactersUnique();

        public static int LocalHumanSeat
        {
            get
            {
                EnsureCreated();
                for (int index = 0; index < SeatCount; index++)
                {
                    if (seats[index].Kind == LobbySeatKind.LocalHuman)
                    {
                        return index;
                    }
                }

                return HostSeat;
            }
        }

        public static string[] ExportCharacterIds()
        {
            EnsureCreated();
            string[] ids = new string[SeatCount];
            for (int index = 0; index < SeatCount; index++)
            {
                ids[index] = GetCharacterId(index);
            }

            return ids;
        }

        /// <summary>Kernel personality for a seat; empty seats fall back to the seat mapping.</summary>
        public static CpuPersonality PersonalityFor(int index)
        {
            LobbySeat seat = Get(index);
            if (seat.Kind == LobbySeatKind.Cpu)
            {
                return CpuPersonality.Create(seat.Archetype, seat.Difficulty);
            }

            return CpuPersonality.ForSeat(index, CpuDifficulty.Normal, SeatCount);
        }

        public static string ArchetypeLabel(CpuArchetype archetype)
        {
            switch (archetype)
            {
                case CpuArchetype.Aggressive:
                    return "激进";
                case CpuArchetype.Economist:
                    return "理财";
                case CpuArchetype.Guardian:
                    return "守护";
                case CpuArchetype.Hunter:
                    return "狩猎";
                default:
                    return archetype.ToString();
            }
        }

        public static string DifficultyLabel(CpuDifficulty difficulty)
        {
            switch (difficulty)
            {
                case CpuDifficulty.Easy:
                    return "新手";
                case CpuDifficulty.Hard:
                    return "困难";
                default:
                    return "普通";
            }
        }

        private static void EnsureCreated()
        {
            if (seats == null)
            {
                seats = new LobbySeat[SeatCount];
                for (int index = 0; index < SeatCount; index++)
                {
                    seats[index] = new LobbySeat(index);
                }

                seats[HostSeat].Kind = LobbySeatKind.LocalHuman;
                seats[HostSeat].Ready = true;
                seats[HostSeat].CharacterId = CharacterCatalog.RedHoodId;
            }
        }

        private static void Notify()
        {
            Changed?.Invoke();
        }
    }
}
