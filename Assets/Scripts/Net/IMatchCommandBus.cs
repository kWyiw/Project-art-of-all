using System;
using ProjectArtOfAll.Core.Commands;
using ProjectArtOfAll.Core.Match;

namespace ProjectArtOfAll.Net
{
    public readonly struct CommittedCommand
    {
        public CommittedCommand(
            int seq,
            IMatchCommand command,
            ulong expectedStateHash,
            bool hasAuthoritativeHash)
        {
            Seq = seq;
            Command = command;
            ExpectedStateHash = expectedStateHash;
            HasAuthoritativeHash = hasAuthoritativeHash;
        }

        public int Seq { get; }
        public IMatchCommand Command { get; }
        public ulong ExpectedStateHash { get; }
        public bool HasAuthoritativeHash { get; }
    }

    public enum RejectedCommandCategory
    {
        Unknown = 0,
        MainFlow = 1,
        FreeCard = 2,
        CombatPrepReady = 3,
        TurnPresentation = 4,
        DisallowedDebug = 5
    }

    public readonly struct CommandRejection
    {
        public CommandRejection(
            string reason,
            RejectedCommandCategory category = RejectedCommandCategory.Unknown,
            int playerId = -1,
            string commandKind = "")
        {
            Reason = reason ?? string.Empty;
            Category = category;
            PlayerId = playerId;
            CommandKind = commandKind ?? string.Empty;
        }

        public string Reason { get; }
        public RejectedCommandCategory Category { get; }
        public int PlayerId { get; }
        public string CommandKind { get; }

        public bool IsNonBlocking =>
            Category == RejectedCommandCategory.FreeCard ||
            Category == RejectedCommandCategory.CombatPrepReady ||
            Category == RejectedCommandCategory.TurnPresentation ||
            Category == RejectedCommandCategory.DisallowedDebug;
    }

    public interface IMatchCommandBus : IDisposable
    {
        bool IsOnline { get; }
        bool IsHost { get; }
        int LocalSeat { get; }

        event Action<CommandRejection> CommandRejected;
        event Action<MatchSnapshot> SnapshotSyncReceived;

        void RequestCommand(IMatchCommand command);
        bool TryPeekNextCommitted(out CommittedCommand committed);
        bool TryDequeueCommitted(out CommittedCommand committed);
        void RequestSnapshotSync();
        void Tick();
    }
}
