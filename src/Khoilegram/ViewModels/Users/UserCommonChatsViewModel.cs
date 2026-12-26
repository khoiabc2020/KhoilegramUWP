using System.Collections.Generic;
using System;
using System.Linq;
using System.Threading.Tasks;
using Telegram.Td.Api;
using Khoilegram.Collections;
using Khoilegram.Common;
using Khoilegram.Services;
using Windows.UI.Xaml.Navigation;

namespace Khoilegram.ViewModels.Users
{
    public class UserCommonChatsViewModel : TLViewModelBase
    {
        public UserCommonChatsViewModel(IProtoService protoService, ICacheService cacheService, ISettingsService settingsService, IEventAggregator aggregator)
            : base(protoService, cacheService, settingsService, aggregator)
        {
        }

        public override Task OnNavigatedToAsync(object parameter, NavigationMode mode, IDictionary<string, object> state)
        {
            var chat = parameter is long chatId ? CacheService.GetChat(chatId) : null;
            var user = chat == null ? null : CacheService.GetUser(chat);
            Items = user == null ? null : new ItemsCollection(ProtoService, user.Id);
            RaisePropertyChanged(() => Items);
            return Task.CompletedTask;
        }

        public ItemsCollection Items { get; private set; }

        public class ItemsCollection : IncrementalCollection<Chat>
        {
            private readonly IProtoService _protoService;
            private readonly long _userId;
            private readonly HashSet<long> _seen = new HashSet<long>();
            private long _offset;
            private bool _hasMore = true;
            private bool _failed;

            public ItemsCollection(IProtoService protoService, long userId)
            {
                _protoService = protoService;
                _userId = userId;
            }

            public bool CanRetry => _failed && !IsLoading;
            public bool IsEmpty => !_hasMore && Count == 0;

            public async Task RetryAsync()
            {
                if (CanRetry)
                {
                    _failed = false;
                    await LoadMoreItemsAsync(20);
                }
            }

            public override async Task<IList<Chat>> LoadDataAsync()
            {
                if (IsLoading || !GetHasMoreItems())
                {
                    return Array.Empty<Chat>();
                }

                IsLoading = true;
                RaisePropertyChanged(nameof(CanRetry));
                try
                {
                    for (var page = 0; _hasMore && page < 4; page++)
                    {
                        const int pageSize = 20;
                        var response = await _protoService.SendAsync(new GetGroupsInCommon(_userId, _offset, pageSize));
                        if (!(response is Telegram.Td.Api.Chats chats))
                        {
                            _failed = true;
                            return Array.Empty<Chat>();
                        }

                        var missingIds = new List<long>();
                        var orderedIds = new List<long>();
                        var resolved = new Dictionary<long, Chat>();
                        foreach (var id in chats.ChatIds.Distinct())
                        {
                            if (!_seen.Contains(id))
                            {
                                orderedIds.Add(id);
                                var chat = _protoService.GetChat(id);
                                if (chat != null)
                                {
                                    resolved[id] = chat;
                                }
                                else
                                {
                                    missingIds.Add(id);
                                }
                            }
                        }

                        if (missingIds.Count > 0)
                        {
                            var maxConcurrency = PerformanceManager.MaxConcurrentMetadataRequests;
                            using (var gate = new System.Threading.SemaphoreSlim(maxConcurrency, maxConcurrency))
                            {
                                var fetched = await System.Threading.Tasks.Task.WhenAll(missingIds.Select(async id =>
                                {
                                    await gate.WaitAsync();
                                    try
                                    {
                                        return (Id: id, Chat: (await _protoService.SendAsync(new GetChat(id))) as Chat);
                                    }
                                    finally
                                    {
                                        gate.Release();
                                    }
                                }));

                                foreach (var entry in fetched)
                                {
                                    if (entry.Chat != null)
                                    {
                                        resolved[entry.Id] = entry.Chat;
                                    }
                                }
                            }
                        }

                        var result = new List<Chat>();
                        foreach (var id in orderedIds)
                        {
                            if (resolved.TryGetValue(id, out var chat))
                            {
                                result.Add(chat);
                            }
                        }

                        var nextOffset = chats.ChatIds.LastOrDefault();
                        _hasMore = nextOffset != 0 && nextOffset != _offset && !_seen.Contains(nextOffset);
                        _offset = nextOffset;
                        _seen.UnionWith(chats.ChatIds);
                        if (result.Count > 0)
                        {
                            return result;
                        }
                    }

                    _failed = _hasMore;
                    return Array.Empty<Chat>();
                }
                catch
                {
                    _failed = true;
                    return Array.Empty<Chat>();
                }
                finally
                {
                    IsLoading = false;
                    RaisePropertyChanged(nameof(CanRetry));
                }
            }

            protected override bool GetHasMoreItems() => _hasMore && !_failed;

            protected override void Merge(IList<Chat> result)
            {
                base.Merge(result);
                RaisePropertyChanged(nameof(IsEmpty));
            }
        }
    }
}
