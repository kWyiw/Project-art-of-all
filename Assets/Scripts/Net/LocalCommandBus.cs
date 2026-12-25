using System;
using System.Collections.Generic;
using ProjectArtOfAll.Core.Commands;
using ProjectArtOfAll.Core.Match;
using ProjectArtOfAll.Flow;

namespace ProjectArtOfAll.Net
{
    /// <summary>单机命令总线：本地直接入队消费，零网络开销。</summary>
    public sealed class LocalCommandBus : IMatchCommandBus
    {
        private readonly Queue<CommittedCommand> queue = new Queue<CommittedCommand>();
        private int nextSeq;

        public bool IsOnline => false;
        public bool IsHost => true;
        public int LocalSeat => GameSession.HumanSeat;

        public event Action<CommandRejection> CommandRejected { add { } remove { } }
        public event Action<MatchSnapshot> SnapshotSyncReceived { add { } remove { } }

        public void RequestCommand(IMatchCommand command)
        {
            if (command == null)
            {
                return;
            }

            nextSeq++;
            queue.Enqueue(new CommittedCommand(nextSeq, command, 0UL, hasAuthoritativeHash: false));
        }

        public bool TryPeekNextCommitted(out CommittedCommand committed)
        {
            if (queue.Count > 0)
            {
                committed = queue.Peek();
                return true;
            }

            committed = default;
            return false;
        }

        public bool TryDequeueCommitted(out CommittedCommand committed)
        {
            if (queue.Count > 0)
            {
                committed = queue.Dequeue();
                return true;
            }

            committed = default;
            return false;
        }

        public void RequestSnapshotSync()
        {
        }

        public void Tick()
        {
        }

        public void Dispose()
        {
            queue.Clear();
        }
    }
}
