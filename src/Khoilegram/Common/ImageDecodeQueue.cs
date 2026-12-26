using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

using Windows.UI.Core;

namespace Khoilegram.Common
{
    public enum ImageDecodePriority
    {
        High,
        Low
    }

    // Two-lane priority queue inspired by YouTube ARM's dual image decode queues:
    // visible/small items (High) always drain before secondary/large items (Low),
    // and cancelled jobs from recycled containers are dropped before running.
    public static class ImageDecodeQueue
    {
        private sealed class WorkItem
        {
            public CoreDispatcher Dispatcher;
            public Func<Task> Action;
            public CancellationToken Token;
        }

        private static readonly object _sync = new object();
        private static readonly Queue<WorkItem> _highQueue = new Queue<WorkItem>();
        private static readonly Queue<WorkItem> _lowQueue = new Queue<WorkItem>();
        private static int _activeCount;

        public static void Enqueue(CoreDispatcher dispatcher, ImageDecodePriority priority, CancellationToken token, Action action)
        {
            if (action == null || token.IsCancellationRequested)
            {
                return;
            }

            Enqueue(dispatcher, priority, token, () =>
            {
                action();
                return Task.CompletedTask;
            });
        }

        private static bool _draining;

        public static void Enqueue(CoreDispatcher dispatcher, ImageDecodePriority priority, CancellationToken token, Func<Task> action)
        {
            if (action == null || token.IsCancellationRequested)
            {
                return;
            }

            lock (_sync)
            {
                var item = new WorkItem
                {
                    Dispatcher = dispatcher,
                    Action = action,
                    Token = token
                };

                if (priority == ImageDecodePriority.High)
                {
                    _highQueue.Enqueue(item);
                }
                else
                {
                    _lowQueue.Enqueue(item);
                }

                if (_draining)
                {
                    return;
                }

                _draining = true;
            }

            Drain();
        }

        public static void ClearLowPriority()
        {
            lock (_sync)
            {
                _lowQueue.Clear();
            }
        }

        private static void Drain()
        {
            while (true)
            {
                WorkItem next = null;
                lock (_sync)
                {
                    var limit = Math.Max(1, PerformanceManager.MaxConcurrentImageDecodes);
                    if (_activeCount >= limit)
                    {
                        _draining = false;
                        return;
                    }

                    while (_highQueue.Count > 0)
                    {
                        var candidate = _highQueue.Dequeue();
                        if (!candidate.Token.IsCancellationRequested)
                        {
                            next = candidate;
                            break;
                        }
                    }

                    if (next == null)
                    {
                        while (_lowQueue.Count > 0)
                        {
                            var candidate = _lowQueue.Dequeue();
                            if (!candidate.Token.IsCancellationRequested)
                            {
                                next = candidate;
                                break;
                            }
                        }
                    }

                    if (next == null)
                    {
                        _draining = false;
                        return;
                    }

                    _activeCount++;
                }

                RunItem(next);
            }
        }

        private static async void RunItem(WorkItem item)
        {
            try
            {
                if (!item.Token.IsCancellationRequested)
                {
                    if (item.Dispatcher != null && !item.Dispatcher.HasThreadAccess)
                    {
                        await item.Dispatcher.RunAsync(CoreDispatcherPriority.Low, () =>
                        {
                            if (!item.Token.IsCancellationRequested)
                            {
                                var _ = item.Action();
                            }
                        });
                    }
                    else
                    {
                        await item.Action();
                    }
                }
            }
            catch
            {
                // Individual thumbnail failures must not stall the queue.
            }
            finally
            {
                bool shouldDrain;
                lock (_sync)
                {
                    _activeCount--;
                    shouldDrain = !_draining && (_highQueue.Count > 0 || _lowQueue.Count > 0);
                    if (shouldDrain)
                    {
                        _draining = true;
                    }
                }

                if (shouldDrain)
                {
                    Drain();
                }
            }
        }
    }
}
