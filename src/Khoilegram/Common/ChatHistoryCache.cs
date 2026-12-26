using System;
using System.Collections.Generic;
using System.Linq;
using Telegram.Td.Api;

namespace Khoilegram.Common
{
    // Bounded LRU cache of recent raw TDLib Message objects per (chatId, threadId).
    // Never stores MessageViewModel instances, so old DialogViewModel/ChatView trees
    // are never retained in memory.
    public static class ChatHistoryCache
    {
        private sealed class CacheEntry
        {
            public (long ChatId, long ThreadId) Key;
            public Message[] Messages;
        }

        private static readonly object _sync = new object();
        private static readonly Dictionary<(long ChatId, long ThreadId), LinkedListNode<CacheEntry>> _map =
            new Dictionary<(long ChatId, long ThreadId), LinkedListNode<CacheEntry>>();
        private static readonly LinkedList<CacheEntry> _lru = new LinkedList<CacheEntry>();

        public static bool TryGet(long chatId, long threadId, out Message[] messages)
        {
            lock (_sync)
            {
                if (_map.TryGetValue((chatId, threadId), out var node))
                {
                    _lru.Remove(node);
                    _lru.AddFirst(node);
                    messages = node.Value.Messages;
                    return messages != null && messages.Length > 0;
                }
            }

            messages = null;
            return false;
        }

        public static void Set(long chatId, long threadId, IList<Message> messages)
        {
            if (messages == null || messages.Count == 0)
            {
                return;
            }

            var maxChats = PerformanceManager.ChatHistoryCacheChats;
            var maxMessages = PerformanceManager.ChatHistoryCacheMessagesPerChat;
            if (maxChats <= 0 || maxMessages <= 0)
            {
                return;
            }

            var snapshot = messages
                .Where(x => x != null && x.Id != 0)
                .GroupBy(x => x.Id)
                .Select(g => g.First())
                .OrderByDescending(x => x.Id)
                .Take(maxMessages)
                .OrderBy(x => x.Id)
                .ToArray();

            if (snapshot.Length == 0)
            {
                return;
            }

            var key = (chatId, threadId);
            lock (_sync)
            {
                if (_map.TryGetValue(key, out var existing))
                {
                    _lru.Remove(existing);
                    existing.Value.Messages = snapshot;
                    _lru.AddFirst(existing);
                }
                else
                {
                    var node = _lru.AddFirst(new CacheEntry
                    {
                        Key = key,
                        Messages = snapshot
                    });
                    _map[key] = node;
                }

                while (_map.Count > maxChats && _lru.Last != null)
                {
                    var oldest = _lru.Last;
                    _lru.RemoveLast();
                    _map.Remove(oldest.Value.Key);
                }
            }
        }

        public static void Clear()
        {
            lock (_sync)
            {
                _map.Clear();
                _lru.Clear();
            }
        }
    }
}
