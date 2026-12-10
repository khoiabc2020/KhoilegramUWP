using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Telegram.Td.Api;
using Khoilegram.Common;
using Khoilegram.Services;

namespace Khoilegram.Collections
{
    public class MediaCollection : IncrementalCollection<Message>
    {
        private readonly IProtoService _protoService;
        private readonly SearchMessagesFilter _filter;
        private readonly long _chatId;
        private readonly string _query;
        private readonly Action<int> _reportInitialCount;
        private readonly int? _dayStart;
        private readonly int? _dayEnd;

        private long _lastMaxId;
        private bool _hasMore = true;
        private bool _pageFailed;
        private bool _hasLoaded;
        private readonly HashSet<long> _messageIds = new HashSet<long>();

        private FileContext<Message> _filesMap = new FileContext<Message>();

        public MediaCollection(IProtoService protoService, long chatId, SearchMessagesFilter filter, string query = null, Action<int> reportInitialCount = null, DateTime? day = null)
        {
            _protoService = protoService;
            _chatId = chatId;
            _filter = filter;
            _query = query ?? string.Empty;
            _reportInitialCount = reportInitialCount;
            if (day.HasValue)
            {
                var midnight = DateTime.SpecifyKind(day.Value.Date, DateTimeKind.Local);
                _dayStart = midnight.ToTimestamp();
                _dayEnd = midnight.AddDays(1).ToTimestamp();
            }
        }

        public bool CanRetry => _pageFailed && !IsLoading;
        public bool IsEmpty => _hasLoaded && !_hasMore && Count == 0;

        public void RemoveMessages(ISet<long> removed)
        {
            _messageIds.UnionWith(removed);
            var hasMessagesInMonth = false;
            for (var index = Count - 1; index >= 0; index--)
            {
                var item = this[index];
                if (item.Content is MessageHeaderDate)
                {
                    if (!hasMessagesInMonth)
                    {
                        RemoveAt(index);
                    }
                    hasMessagesInMonth = false;
                }
                else if (removed.Contains(item.Id))
                {
                    RemoveAt(index);
                }
                else
                {
                    hasMessagesInMonth = true;
                }
            }
            RaisePropertyChanged(nameof(IsEmpty));
        }

        public async Task RetryAsync()
        {
            if (CanRetry)
            {
                _pageFailed = false;
                RaisePropertyChanged(nameof(CanRetry));
                await LoadMoreItemsAsync(32);
            }
        }

        public override async Task<IList<Message>> LoadDataAsync()
        {
            if (IsLoading || !_hasMore || _pageFailed)
            {
                return Array.Empty<Message>();
            }

            IsLoading = true;
            try
            {
                if (_dayEnd.HasValue && _lastMaxId == 0)
                {
                    var anchor = await _protoService.SendAsync(new GetChatMessageByDate(_chatId, _dayEnd.Value - 1));
                    if (anchor is Message message && message.Date >= _dayStart.Value && message.Id != 0)
                    {
                        _lastMaxId = message.Id;
                    }
                    else
                    {
                        _pageFailed = !(anchor is Message) && !(anchor is Error error && error.Code == 404);
                        _hasLoaded = !_pageFailed;
                        _hasMore = _pageFailed;
                        return Array.Empty<Message>();
                    }
                }

                // A page can contain only messages already seen by this collection.
                // Follow its cursor so the list still receives items to extend the viewport.
                for (var page = 0; _hasMore && page < 4; page++)
                {
                    const int pageSize = 32;
                    var fromMessageId = _lastMaxId;
                    var response = await _protoService.SendAsync(
#if MODERN_TDLIB
                        ModernTdlibCompatibility.CreateSearchChatMessages(_chatId, null, _query, null, fromMessageId, 0, pageSize, _filter)
#else
                        new SearchChatMessages(_chatId, _query, null, fromMessageId, 0, pageSize, _filter, 0)
#endif
                    );
                    if (!ModernTdlibCompatibility.TryGetSearchChatMessages(response, out var totalCount, out var messages, out var nextFromMessageId))
                    {
                        _pageFailed = true;
                        Logs.PushDiagnostics.Write("shared_media", $"result=page_rejected;section={_filter.GetType().Name};code={(response as Error)?.Code}");
                        return Array.Empty<Message>();
                    }

                    var result = messages.Where(message => message != null && !_messageIds.Contains(message.Id)
                            && (!_dayStart.HasValue || (message.Date >= _dayStart.Value && message.Date < _dayEnd.Value)))
                        .GroupBy(message => message.Id)
                        .Select(group => group.First())
                        .ToArray();
                    ProcessFiles(result);
                    _messageIds.UnionWith(result.Select(message => message.Id));
                    _lastMaxId = nextFromMessageId;
                    _hasMore = nextFromMessageId != 0 && nextFromMessageId != fromMessageId
                        && (!_dayStart.HasValue || !messages.Any(message => message != null && message.Date < _dayStart.Value));
                    var firstPage = !_hasLoaded;
                    _hasLoaded = true;
                    if (firstPage)
                    {
                        _reportInitialCount?.Invoke(totalCount);
                    }

                    if (result.Length > 0)
                    {
                        return result;
                    }
                }

                _pageFailed = _hasMore;
                return Array.Empty<Message>();
            }
            catch (Exception error)
            {
                _pageFailed = true;
                Logs.PushDiagnostics.Write("shared_media", $"result=page_error;hresult=0x{error.HResult:X8}");
                return Array.Empty<Message>();
            }
            finally
            {
                IsLoading = false;
                RaisePropertyChanged(nameof(CanRetry));
            }
        }

        protected override bool GetHasMoreItems()
        {
            return _hasMore && !_pageFailed;
        }

        protected override void Merge(IList<Message> result)
        {
            base.Merge(result);
            RaisePropertyChanged(nameof(IsEmpty));
        }

        protected override void InsertItem(int index, Message item)
        {
            base.InsertItem(index, item);

            var previous = index > 0 ? this[index - 1] : null;
            var next = index < Count - 1 ? this[index + 1] : null;

            UpdateSeparatorOnInsert(item, next, index);
            UpdateSeparatorOnInsert(previous, item, index - 1);
        }

        private static Message ShouldUpdateSeparatorOnInsert(Message item, Message previous, int index)
        {
            if (item != null && previous != null)
            {
                var itemDate = Utils.UnixTimestampToDateTime(item.Date);
                var previousDate = Utils.UnixTimestampToDateTime(previous.Date);
                if (previousDate.Year != itemDate.Year || previousDate.Month != itemDate.Month)
                {
                    var service = CreateSeparatorMessage(previous);
                    return service;
                }
            }
            else if (item == null && previous != null)
            {
                var service = CreateSeparatorMessage(previous);
                return service;
            }

            return null;
        }

        private void UpdateSeparatorOnInsert(Message item, Message previous, int index)
        {
            var service = ShouldUpdateSeparatorOnInsert(item, previous, index);
            if (service != null)
            {
                base.InsertItem(index + 1, service);
            }
        }

        private static Message CreateSeparatorMessage(Message previous)
        {
#if MODERN_TDLIB
            return ModernTdlibCompatibility.CreateMessage(0, previous.SenderId, previous.ChatId, null, null, previous.IsOutgoing, previous.IsChannelPost, previous.Date, new MessageHeaderDate());
#else
            return new Message(0, previous.SenderId, previous.ChatId, null, null, previous.IsOutgoing, false, false, false, false, true, false, false, false, false, false, false, previous.IsChannelPost, false, previous.Date, 0, null, null, 0, 0, 0, 0, 0, 0, string.Empty, 0, string.Empty, new MessageHeaderDate(), null);
#endif
        }



        private void ProcessFiles(IList<Message> messages, Message parent = null)
        {
            foreach (var message in messages)
            {
                var target = parent ?? message;
                var content = message.Content as object;
                if (content is MessageAnimation animationMessage)
                {
                    content = animationMessage.Animation;
                }
                else if (content is MessageAudio audioMessage)
                {
                    content = audioMessage.Audio;
                }
                else if (content is MessageDocument documentMessage)
                {
                    content = documentMessage.Document;
                }
                else if (content is MessageGame gameMessage)
                {
                    if (gameMessage.Game.Animation != null)
                    {
                        content = gameMessage.Game.Animation;
                    }
                    else if (gameMessage.Game.Photo != null)
                    {
                        content = gameMessage.Game.Photo;
                    }
                }
                else if (content is MessageLocation locationMessage)
                {
                    content = locationMessage.Location;
                }
                else if (content is MessagePhoto photoMessage)
                {
                    content = photoMessage.Photo;
                }
                else if (content is MessageSticker stickerMessage)
                {
                    content = stickerMessage.Sticker;
                }
                else if (content is MessageText textMessage)
                {
                    if (textMessage.WebPage?.Animation != null)
                    {
                        content = textMessage.WebPage.Animation;
                    }
                    else if (textMessage.WebPage?.Audio != null)
                    {
                        content = textMessage.WebPage.Audio;
                    }
                    else if (textMessage.WebPage?.Document != null)
                    {
                        content = textMessage.WebPage.Document;
                    }
                    else if (textMessage.WebPage?.Sticker != null)
                    {
                        content = textMessage.WebPage.Sticker;
                    }
                    else if (textMessage.WebPage?.Video != null)
                    {
                        content = textMessage.WebPage.Video;
                    }
                    else if (textMessage.WebPage?.VideoNote != null)
                    {
                        content = textMessage.WebPage.VideoNote;
                    }
                    else if (textMessage.WebPage?.VoiceNote != null)
                    {
                        content = textMessage.WebPage.VoiceNote;
                    }
                    // PHOTO SHOULD ALWAYS BE AT THE END!
                    else if (textMessage?.WebPage?.Photo != null)
                    {
                        content = textMessage?.WebPage?.Photo;
                    }
                }
                else if (content is MessageVideo videoMessage)
                {
                    content = videoMessage.Video;
                }
                else if (content is MessageVideoNote videoNoteMessage)
                {
                    content = videoNoteMessage.VideoNote;
                }
                else if (content is MessageVoiceNote voiceNoteMessage)
                {
                    content = voiceNoteMessage.VoiceNote;
                }

                if (content is Animation animation)
                {
                    if (animation.Thumbnail != null)
                    {
                        _filesMap[animation.Thumbnail.File.Id].Add(target);
                    }

                    _filesMap[animation.AnimationValue.Id].Add(target);
                }
                else if (content is Audio audio)
                {
                    if (audio.AlbumCoverThumbnail != null)
                    {
                        _filesMap[audio.AlbumCoverThumbnail.File.Id].Add(target);
                    }

                    _filesMap[audio.AudioValue.Id].Add(target);
                }
                else if (content is Document document)
                {
                    if (document.Thumbnail != null)
                    {
                        _filesMap[document.Thumbnail.File.Id].Add(target);
                    }

                    _filesMap[document.DocumentValue.Id].Add(target);
                }
                else if (content is Photo photo)
                {
                    foreach (var size in photo.Sizes)
                    {
                        _filesMap[size.Photo.Id].Add(target);
                    }
                }
                else if (content is Sticker sticker)
                {
                    if (sticker.Thumbnail != null)
                    {
                        _filesMap[sticker.Thumbnail.File.Id].Add(target);
                    }

                    _filesMap[sticker.StickerValue.Id].Add(target);
                }
                else if (content is Video video)
                {
                    if (video.Thumbnail != null)
                    {
                        _filesMap[video.Thumbnail.File.Id].Add(target);
                    }

                    _filesMap[video.VideoValue.Id].Add(target);
                }
                else if (content is VideoNote videoNote)
                {
                    if (videoNote.Thumbnail != null)
                    {
                        _filesMap[videoNote.Thumbnail.File.Id].Add(target);
                    }

                    _filesMap[videoNote.Video.Id].Add(target);
                }
                else if (content is VoiceNote voiceNote)
                {
                    _filesMap[voiceNote.Voice.Id].Add(target);
                }
            }
        }

        public bool TryGetMessagesForFileId(int fileId, out IList<Message> items)
        {
            if (_filesMap.TryGetValue(fileId, out List<Message> messages))
            {
                items = messages;
                return true;
            }

            items = null;
            return false;
        }
    }

    public class GroupedMediaCollection : IncrementalCollection<DateMessageKeyedList>
    {
        private readonly IProtoService _protoService;
        private readonly SearchMessagesFilter _filter;
        private readonly long _chatId;
        private readonly string _query;

        private FileContext<Message> _filesMap = new FileContext<Message>();

        private long _lastMaxId;
        private bool _hasMore;

        public GroupedMediaCollection(IProtoService protoService, long chatId, SearchMessagesFilter filter, string query = null)
        {
            _protoService = protoService;
            _chatId = chatId;
            _filter = filter;
            _query = query ?? string.Empty;
        }

        public override async Task<IList<DateMessageKeyedList>> LoadDataAsync()
        {
            try
            {
                var response = await _protoService.SendAsync(
#if MODERN_TDLIB
                    ModernTdlibCompatibility.CreateSearchChatMessages(_chatId, null, _query, null, _lastMaxId, 0, 50, _filter)
#else
                    new SearchChatMessages(_chatId, _query, null, _lastMaxId, 0, 50, _filter, 0)
#endif
                );
                if (ModernTdlibCompatibility.TryGetSearchChatMessages(
                    response,
                    out _,
                    out var messages,
                    out var nextFromMessageId))
                {
                    ProcessFiles(messages);

                    if (messages.Count > 0)
                    {
                        _lastMaxId = nextFromMessageId != 0
                            ? nextFromMessageId
                            : messages.Min(x => x.Id);
                        _hasMore = nextFromMessageId != 0;
                    }
                    else
                    {
                        _hasMore = false;
                    }

                    return messages.GroupBy(x =>
                    {
                        var dateTime = Utils.UnixTimestampToDateTime(x.Date);
                        return new DateTime(dateTime.Year, dateTime.Month, 1);

                    }).Select(x => new DateMessageKeyedList(x)).ToList();
                }
            }
            catch { }

            return new DateMessageKeyedList[0];
        }

        protected override bool GetHasMoreItems()
        {
            return _hasMore;
        }

        protected override void Merge(IList<DateMessageKeyedList> result)
        {
            base.Merge(result);
        }

        private void ProcessFiles(IList<Message> messages, Message parent = null)
        {
            foreach (var message in messages)
            {
                var target = parent ?? message;
                var content = message.Content as object;
                if (content is MessageAnimation animationMessage)
                {
                    content = animationMessage.Animation;
                }
                else if (content is MessageAudio audioMessage)
                {
                    content = audioMessage.Audio;
                }
                else if (content is MessageDocument documentMessage)
                {
                    content = documentMessage.Document;
                }
                else if (content is MessageGame gameMessage)
                {
                    if (gameMessage.Game.Animation != null)
                    {
                        content = gameMessage.Game.Animation;
                    }
                    else if (gameMessage.Game.Photo != null)
                    {
                        content = gameMessage.Game.Photo;
                    }
                }
                else if (content is MessageInvoice invoiceMessage)
                {
                    content = invoiceMessage.GetPhoto();
                }
                else if (content is MessageLocation locationMessage)
                {
                    content = locationMessage.Location;
                }
                else if (content is MessagePhoto photoMessage)
                {
                    content = photoMessage.Photo;
                }
                else if (content is MessageSticker stickerMessage)
                {
                    content = stickerMessage.Sticker;
                }
                else if (content is MessageText textMessage)
                {
                    if (textMessage.WebPage?.Animation != null)
                    {
                        content = textMessage.WebPage.Animation;
                    }
                    else if (textMessage.WebPage?.Audio != null)
                    {
                        content = textMessage.WebPage.Audio;
                    }
                    else if (textMessage.WebPage?.Document != null)
                    {
                        content = textMessage.WebPage.Document;
                    }
                    else if (textMessage.WebPage?.Sticker != null)
                    {
                        content = textMessage.WebPage.Sticker;
                    }
                    else if (textMessage.WebPage?.Video != null)
                    {
                        content = textMessage.WebPage.Video;
                    }
                    else if (textMessage.WebPage?.VideoNote != null)
                    {
                        content = textMessage.WebPage.VideoNote;
                    }
                    else if (textMessage.WebPage?.VoiceNote != null)
                    {
                        content = textMessage.WebPage.VoiceNote;
                    }
                    // PHOTO SHOULD ALWAYS BE AT THE END!
                    else if (textMessage?.WebPage?.Photo != null)
                    {
                        content = textMessage?.WebPage?.Photo;
                    }
                }
                else if (content is MessageVideo videoMessage)
                {
                    content = videoMessage.Video;
                }
                else if (content is MessageVideoNote videoNoteMessage)
                {
                    content = videoNoteMessage.VideoNote;
                }
                else if (content is MessageVoiceNote voiceNoteMessage)
                {
                    content = voiceNoteMessage.VoiceNote;
                }

                if (content is Animation animation)
                {
                    if (animation.Thumbnail != null)
                    {
                        _filesMap[animation.Thumbnail.File.Id].Add(target);
                    }

                    _filesMap[animation.AnimationValue.Id].Add(target);
                }
                else if (content is Audio audio)
                {
                    if (audio.AlbumCoverThumbnail != null)
                    {
                        _filesMap[audio.AlbumCoverThumbnail.File.Id].Add(target);
                    }

                    _filesMap[audio.AudioValue.Id].Add(target);
                }
                else if (content is Document document)
                {
                    if (document.Thumbnail != null)
                    {
                        _filesMap[document.Thumbnail.File.Id].Add(target);
                    }

                    _filesMap[document.DocumentValue.Id].Add(target);
                }
                else if (content is Photo photo)
                {
                    foreach (var size in photo.Sizes)
                    {
                        _filesMap[size.Photo.Id].Add(target);
                    }
                }
                else if (content is Sticker sticker)
                {
                    if (sticker.Thumbnail != null)
                    {
                        _filesMap[sticker.Thumbnail.File.Id].Add(target);
                    }

                    _filesMap[sticker.StickerValue.Id].Add(target);
                }
                else if (content is Video video)
                {
                    if (video.Thumbnail != null)
                    {
                        _filesMap[video.Thumbnail.File.Id].Add(target);
                    }

                    _filesMap[video.VideoValue.Id].Add(target);
                }
                else if (content is VideoNote videoNote)
                {
                    if (videoNote.Thumbnail != null)
                    {
                        _filesMap[videoNote.Thumbnail.File.Id].Add(target);
                    }

                    _filesMap[videoNote.Video.Id].Add(target);
                }
                else if (content is VoiceNote voiceNote)
                {
                    _filesMap[voiceNote.Voice.Id].Add(target);
                }
            }
        }

        public bool TryGetMessagesForFileId(int fileId, out IList<Message> items)
        {
            if (_filesMap.TryGetValue(fileId, out List<Message> messages))
            {
                items = messages;
                return true;
            }

            items = null;
            return false;
        }
    }

    public class DateMessageKeyedList : KeyedList<DateTime, Message> /*, IKeyIndexMapping*/
    {
        public DateMessageKeyedList(DateTime key)
            : base(key)
        {
        }

        public DateMessageKeyedList(DateTime key, IEnumerable<Message> source)
            : base(key, source)
        {
        }

        public DateMessageKeyedList(IGrouping<DateTime, Message> source)
            : base(source)
        {
        }

        public string KeyFromIndex(int index)
        {
            return this[index].Id.ToString();
        }

        public int IndexFromKey(string key)
        {
            if (int.TryParse(key, out int id))
            {
                return IndexOf(this.FirstOrDefault(x => x.Id == id));
            }

            return -1;
        }
    }
}
