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

    public interface IMatchCommandBus : IDisposable
    {
        bool IsOnline { get; }
        bool IsHost { get; }
        int LocalSeat { get; }

        event Action<string> CommandRejected;
        event Action<MatchSnapshot> SnapshotSyncReceived;

        void RequestCommand(IMatchCommand command);
        bool TryPeekNextCommitted(out CommittedCommand committed);
        bool TryDequeueCommitted(out CommittedCommand committed);
        void RequestSnapshotSync();
        void Tick();
    }
}
