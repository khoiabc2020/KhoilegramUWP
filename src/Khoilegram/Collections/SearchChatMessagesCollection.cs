using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices.WindowsRuntime;
using System.Threading;
using Telegram.Td.Api;
using Khoilegram.Services;
using Windows.Foundation;
using Windows.UI.Xaml.Data;

namespace Khoilegram.Collections
{
    public class SearchChatMessagesCollection : MvxObservableCollection<Message>, ISupportIncrementalLoading
    {
        private readonly IProtoService _protoService;

        private readonly long _chatId;
        private readonly long _threadId;
        private readonly string _query;
        private readonly MessageSender _sender;
        private readonly SearchMessagesFilter _filter;
        private bool _hasMoreItems = true;
        private long _nextFromMessageId;
        private readonly SemaphoreSlim _loadLock = new SemaphoreSlim(1, 1);
        private readonly HashSet<long> _messageIds = new HashSet<long>();

        public SearchChatMessagesCollection(IProtoService protoService, long chatId, long threadId, string query, MessageSender sender, SearchMessagesFilter filter)
        {
            _protoService = protoService;

            _chatId = chatId;
            _threadId = threadId;
            _query = query;
            _sender = sender;
            _filter = filter;
        }



        public int TotalCount { get; private set; } = -1;
        public bool LastLoadFailed { get; private set; }

        public IAsyncOperation<LoadMoreItemsResult> LoadMoreItemsAsync(uint count)
        {
            return AsyncInfo.Run(async token =>
            {
                await _loadLock.WaitAsync(token);
                try
                {
                    for (var page = 0; _hasMoreItems && page < 3 && !token.IsCancellationRequested; page++)
                    {
                        var fromMessageId = _nextFromMessageId;
                        var limit = (int)Math.Max(1u, Math.Min(100u, count));
                        var response = await _protoService.SendAsync(
#if MODERN_TDLIB
                            ModernTdlibCompatibility.CreateSearchChatMessages(_chatId, ModernTdlibCompatibility.GetMessageTopic(_threadId), _query, _sender, fromMessageId, 0, limit, _filter)
#else
                            new SearchChatMessages(_chatId, _query, _sender, fromMessageId, 0, limit, _filter, _threadId)
#endif
                        );
                        token.ThrowIfCancellationRequested();
                        if (!ModernTdlibCompatibility.TryGetSearchChatMessages(response, out var totalCount, out var messages, out var next))
                        {
                            LastLoadFailed = true;
                            return new LoadMoreItemsResult();
                        }

                        LastLoadFailed = false;
                        _nextFromMessageId = next;
                        var newMessages = messages.Where(message => message != null && _messageIds.Add(message.Id)).ToArray();
#if MODERN_TDLIB
                        _hasMoreItems = next != 0 && next != fromMessageId;
#else
                        _hasMoreItems = next != 0 && next != fromMessageId && Count + newMessages.Length < totalCount;
#endif
                        var loadedCount = Count + newMessages.Length;
                        TotalCount = !_hasMoreItems ? loadedCount : totalCount < 0 ? -1 : Math.Max(totalCount, loadedCount);
                        if (newMessages.Length > 0)
                        {
                            AddRange(newMessages);
                            return new LoadMoreItemsResult { Count = (uint)newMessages.Length };
                        }
                    }

                    return new LoadMoreItemsResult { Count = 0 };
                }
                finally
                {
                    _loadLock.Release();
                }
            });
        }

        public bool HasMoreItems => _hasMoreItems;
    }
}
