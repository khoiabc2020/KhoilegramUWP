using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Telegram.Td.Api;
using Khoilegram.Common;

namespace Khoilegram.Services
{
    public partial class ProtoService
    {
        private readonly NewDictionary<int, SortedSet<OrderedChat>> _chatList = new NewDictionary<int, SortedSet<OrderedChat>>();
        private readonly DefaultDictionary<int, bool> _haveFullChatList = new DefaultDictionary<int, bool>();
        private readonly NewDictionary<int, DisposableMutex> _chatListLoads = new NewDictionary<int, DisposableMutex>();

        private void SetChatPositions(Chat chat, IList<ChatPosition> positions)
        {
            lock (_chatList)
            {
                foreach (var position in chat.Positions)
                {
                    var chatList = _chatList[position.List.ToId()];
                    if (chatList != null)
                    {
                        chatList.Remove(new OrderedChat(chat.Id, position));
                    }
                }

                chat.Positions = positions;

                foreach (var position in chat.Positions)
                {
                    var chatList = _chatList[position.List.ToId()];
                    if (chatList != null)
                    {
                        chatList.Add(new OrderedChat(chat.Id, position));
                    }
                }
            }
        }

        public async Task<Chats> GetChatListAsync(ChatList chatList, int offset, int limit)
        {
            var index = GetIdFromChatList(chatList);
            var requested = offset + limit;
            DisposableMutex loadGate;
            lock (_chatList)
            {
                loadGate = _chatListLoads[index];
            }

            using (await loadGate.WaitAsync().ConfigureAwait(false))
            {
                var canRequest = true;
                while (true)
                {
                    int cachedCount;
                    lock (_chatList)
                    {
                        var sorted = _chatList[index];
                        cachedCount = sorted.Count;
                        if (_haveFullChatList[index] || cachedCount >= requested || !canRequest)
                        {
                            if (!_haveFullChatList[index] && cachedCount <= offset && limit > 0)
                            {
                                return null;
                            }

                            var page = new long[Math.Max(0, Math.Min(limit, cachedCount - offset))];
                            var position = 0;
                            var copied = 0;
                            foreach (var chat in sorted)
                            {
                                if (copied == page.Length) break;
                                if (position++ >= offset)
                                {
                                    page[copied++] = chat.ChatId;
                                }
                            }
                            return new Chats(0, page);
                        }
                    }

                    var response = await _client.SendAsync(new LoadChats(chatList, requested - cachedCount)).ConfigureAwait(false);
                    lock (_chatList)
                    {
                        if (response is Error error && error.Code == 404)
                        {
                            _haveFullChatList[index] = true;
                        }

                        // TDLib publishes loaded chats before replying. Retry only when the cache grew.
                        canRequest = response is Ok && _chatList[index].Count > cachedCount;
                    }
                }
            }
        }

        private struct OrderedChat : IComparable<OrderedChat>
        {
            public readonly long ChatId;
            public readonly ChatPosition Position;

            public OrderedChat(long chatId, ChatPosition position)
            {
                ChatId = chatId;
                Position = position;
            }

            public int CompareTo(OrderedChat o)
            {
                if (Position.Order != o.Position.Order)
                {
                    return o.Position.Order < Position.Order ? -1 : 1;
                }

                if (ChatId != o.ChatId)
                {
                    return o.ChatId < ChatId ? -1 : 1;
                }

                return 0;
            }

            public override bool Equals(object obj)
            {
                OrderedChat o = (OrderedChat)obj;
                return ChatId == o.ChatId && Position.Order == o.Position.Order;
            }

            public override int GetHashCode()
            {
                return ChatId.GetHashCode() ^
                    Position.Order.GetHashCode();
            }
        }
    }

    class NewDictionary<TKey, TValue> : Dictionary<TKey, TValue> where TValue: new()
    {
        public new TValue this[TKey key]
        {
            get
            {
                if (TryGetValue(key, out TValue value))
                {
                    return value;
                }

                value = new TValue();
                base[key] = value;

                return value;
            }
            set
            {
                base[key] = value;
            }
        }
    }

    class DefaultDictionary<TKey, TValue> : Dictionary<TKey, TValue>
    {
        public new TValue this[TKey key]
        {
            get
            {
                if (TryGetValue(key, out TValue value))
                {
                    return value;
                }

                value = default;
                base[key] = value;

                return value;
            }
            set
            {
                base[key] = value;
            }
        }
    }
}
