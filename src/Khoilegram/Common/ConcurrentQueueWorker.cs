using System;
using System.Threading;
using System.Threading.Tasks;

namespace Khoilegram.Common
{
    public class ConcurrentQueueWorker
    {
        private readonly SemaphoreSlim _slots;
        public int MaxConcurrentCount { get; }

        public ConcurrentQueueWorker(int maxConcurrentCount)
        {
            MaxConcurrentCount = maxConcurrentCount;
            _slots = new SemaphoreSlim(maxConcurrentCount, maxConcurrentCount);
        }

        public async Task Enqueue(Func<Task> task)
        {
            // Reserve before scheduling so a release cannot overtake its press.
            await _slots.WaitAsync().ConfigureAwait(false);
            try { await Task.Run(task).ConfigureAwait(false); }
            finally { _slots.Release(); }
        }
    }
}
