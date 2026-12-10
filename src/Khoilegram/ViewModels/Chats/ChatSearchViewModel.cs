using System;
using System.Collections;
using System.Collections.Generic;
using System.Threading.Tasks;
using Telegram.Td.Api;
using Khoilegram.Collections;
using Khoilegram.Common;
using Khoilegram.Services;

namespace Khoilegram.ViewModels.Chats
{
    public class ChatSearchViewModel : TLViewModelBase, IDisposable
    {
        private readonly DialogViewModel _dialog;
        private int _requestVersion;
        private bool _isSearching;
        private bool _isNavigating;

        public ChatSearchViewModel(IProtoService protoService, ICacheService cacheService, ISettingsService settingsService, IEventAggregator aggregator, DialogViewModel viewModel)
            : base(protoService, cacheService, settingsService, aggregator)
        {
            _dialog = viewModel;

            NextCommand = new RelayCommand(async () => await MoveAsync(-1), () => CanMove(-1));
            PreviousCommand = new RelayCommand(async () => await MoveAsync(1), () => CanMove(1));
        }

        public DialogViewModel Dialog
        {
            get
            {
                return _dialog;
            }
        }

        private ICollection _autocomplete;
        public ICollection Autocomplete
        {
            get { return _autocomplete; }
            set { Set(ref _autocomplete, value); }
        }

        #region Filters

        private string _query;
        public string Query
        {
            get { return _query; }
            set
            {
                if (Set(ref _query, value) && ReferenceEquals(_dialog.Search, this))
                {
                    _dialog.Delegate?.UpdateSearchMask(_dialog.Chat, this);
                }
            }
        }

        private DateTimeOffset? _date;
        public DateTimeOffset? Date
        {
            get { return _date; }
            set { Set(ref _date, value); }
        }

        private MessageSender _from;
        public MessageSender From
        {
            get { return _from; }
            set { Set(ref _from, value); }
        }

        public bool IsFromEnabled
        {
            get
            {
                var chat = Dialog.Chat;
                if (chat == null)
                {
                    return false;
                }

                if (chat.Type is ChatTypeBasicGroup || chat.Type is ChatTypeSupergroup supergroup && !supergroup.IsChannel)
                {
                    return true;
                }

                return false;
            }
        }

        private SearchMessagesFilter _filter;
        public SearchMessagesFilter Filter
        {
            get { return _filter; }
            set { Set(ref _filter, value); }
        }

        public ICollection Filters
        {
            get
            {
                return new List<ChatSearchMediaFilter>
                {
                    new ChatSearchMediaFilter(new SearchMessagesFilterPhoto(), "\uEB9F", Strings.Resources.AutoDownloadPhotos),
                    new ChatSearchMediaFilter(new SearchMessagesFilterVideo(), "\uE768", Strings.Resources.AutoDownloadVideos),
                    new ChatSearchMediaFilter(new SearchMessagesFilterDocument(), "\uE160", Strings.Resources.AutoDownloadFiles),
                    new ChatSearchMediaFilter(new SearchMessagesFilterUrl(), "\uE71B", Strings.Resources.SharedLinks),
                    new ChatSearchMediaFilter(new SearchMessagesFilterAudio(), "\uE8D6", Strings.Resources.SharedAudioFiles),
                    new ChatSearchMediaFilter(new SearchMessagesFilterVoiceNote(), "\uE720", Strings.Resources.AudioAutodownload),
                    new ChatSearchMediaFilter(new SearchMessagesFilterVideoNote(), "\uE612", Strings.Resources.VideoMessagesAutodownload),
                    new ChatSearchMediaFilter(new SearchMessagesFilterAnimation(), "\uF4A9", Strings.Resources.AccDescrGIFs)
                    //new SearchMessagesFilterCall(),
                    //new SearchMessagesFilterChatPhoto(),
                    //new SearchMessagesFilterMention(),
                    //new SearchMessagesFilterMissedCall(),
                    //new SearchMessagesFilterPhotoAndVideo(),
                    //new SearchMessagesFilterUnreadMention(),
                    //new SearchMessagesFilterVoiceAndVideoNote(),
                };
            }
        }

        #endregion

        #region Results

        public bool HasResults => Items?.Count > 0;

        private bool _isListVisible;
        public bool IsListVisible
        {
            get => _isListVisible;
            set
            {
                if (Set(ref _isListVisible, value))
                {
                    RaisePropertyChanged(() => ResultStatus);
                }
            }
        }

        public string ResultStatus
        {
            get
            {
                if (_isSearching) return Strings.Resources.Loading;
                if (Items == null) return string.Empty;
                if (Items.LastLoadFailed && Items.Count == 0) return Strings.Resources.ErrorOccurred;
                if (Items.Count == 0) return Strings.Resources.NoResult;
                if (IsListVisible)
                {
                    var count = Items.TotalCount < 0 ? Items.Count : Items.TotalCount;
                    return string.Format(LocaleService.Current.GetString("Additional.ChatSearchResultCount"), count);
                }
                if (SelectedItem == null) return string.Empty;

                return Items.TotalCount < 0
                    ? (SelectedIndex + 1).ToString()
                    : string.Format(Strings.Resources.Of, SelectedIndex + 1, Items.TotalCount);
            }
        }

        public int SelectedIndex
        {
            get
            {
                if (Items == null || SelectedItem == null)
                {
                    return 0;
                }

                return Items.IndexOf(SelectedItem);
            }
        }

        protected Message _selectedItem;
        public Message SelectedItem
        {
            get
            {
                return _selectedItem;
            }
            set
            {
                Set(ref _selectedItem, value);
                UpdateCommands();
                RaisePropertyChanged(() => SelectedIndex);
            }
        }

        protected SearchChatMessagesCollection _items;
        public SearchChatMessagesCollection Items
        {
            get
            {
                return _items;
            }
            set
            {
                if (Set(ref _items, value))
                {
                    RaisePropertyChanged(() => HasResults);
                }
            }
        }

        #endregion

        public async void Search(string query, MessageSender from, SearchMessagesFilter filter)
        {
            bool FromEquals(MessageSender x, MessageSender y)
            {
                if (x is MessageSenderUser userX && y is MessageSenderUser userY)
                {
                    return userX.UserId == userY.UserId;
                }
                else if (x is MessageSenderChat chatX && y is MessageSenderChat chatY)
                {
                    return chatX.ChatId == chatY.ChatId;
                }

                return x == null && y == null;
            }

            query = query?.Trim() ?? string.Empty;
            if (Dialog.Type == DialogType.EventLog)
            {
                await Dialog.LoadEventLogSliceAsync(query);
            }
            else
            {
                if (string.Equals(_query, query) && FromEquals(_from, from) && _filter?.GetType() == filter?.GetType())
                {
                    if (!IsListVisible && CanMove(1))
                    {
                        await MoveAsync(1);
                        return;
                    }

                    if (_isSearching || _isNavigating || Items?.Count > 0)
                    {
                        return;
                    }
                }

                InvalidateResults();
                var chat = _dialog.Chat;
                if (chat == null || (string.IsNullOrWhiteSpace(query) && from == null && filter == null))
                {
                    return;
                }

                From = from;
                Filter = filter;
                Query = query;
                _isSearching = true;
                RaisePropertyChanged(() => ResultStatus);
                var version = _requestVersion;

                var collection = new SearchChatMessagesCollection(ProtoService, chat.Id, _dialog.ThreadId, query, from, filter);
                try
                {
                    await collection.LoadMoreItemsAsync(100);
                    if (!IsCurrent(version))
                    {
                        return;
                    }

                    Items = collection;
                    if (collection.Count > 0)
                    {
                        await ShowResultAsync(collection[0], version);
                    }
                }
                finally
                {
                    if (IsCurrent(version))
                    {
                        _isSearching = false;
                        UpdateCommands();
                    }
                }
            }
        }

        public RelayCommand NextCommand { get; }
        public RelayCommand PreviousCommand { get; }

        private bool CanMove(int direction)
        {
            if (_isSearching || _isNavigating || Items == null || SelectedItem == null)
            {
                return false;
            }

            var index = SelectedIndex + direction;
            return index >= 0 && (index < Items.Count || Items.HasMoreItems);
        }

        private async Task MoveAsync(int direction)
        {
            if (!CanMove(direction))
            {
                return;
            }

            var version = _requestVersion;
            var items = Items;
            var index = SelectedIndex + direction;
            _isNavigating = true;
            UpdateCommands();
            try
            {
                if (index >= items.Count)
                {
                    await items.LoadMoreItemsAsync(100);
                }

                if (IsCurrent(version) && index < items.Count)
                {
                    await ShowResultAsync(items[index], version);
                }
            }
            finally
            {
                if (IsCurrent(version))
                {
                    _isNavigating = false;
                    UpdateCommands();
                }
            }
        }

        public async Task SelectResultAsync(Message message)
        {
            var version = _requestVersion;
            if (!IsCurrent(version) || Items?.Contains(message) != true)
            {
                return;
            }

            _isNavigating = true;
            UpdateCommands();
            try
            {
                await ShowResultAsync(message, version);
            }
            finally
            {
                if (IsCurrent(version))
                {
                    _isNavigating = false;
                    UpdateCommands();
                }
            }
        }

        private Task ShowResultAsync(Message message, int version)
        {
            SelectedItem = message;
            return Dialog.LoadMessageSliceAsync(null, message.Id, disableAnimation: true, isCurrent: () => IsCurrent(version));
        }

        private bool IsCurrent(int version)
        {
            return _requestVersion == version && ReferenceEquals(Dialog.Search, this);
        }

        private void UpdateCommands()
        {
            NextCommand.RaiseCanExecuteChanged();
            PreviousCommand.RaiseCanExecuteChanged();
            RaisePropertyChanged(() => ResultStatus);
        }

        public void InvalidateResults()
        {
            _requestVersion++;
            _isSearching = false;
            _isNavigating = false;
            Query = null;
            From = null;
            Filter = null;
            Items = null;
            SelectedItem = null;
        }

        public void Dispose()
        {
            Autocomplete = null;
            InvalidateResults();
        }
    }

    public class ChatSearchMediaFilter
    {
        public SearchMessagesFilter Filter { get; private set; }
        public string Glyph { get; private set; }
        public string Text { get; private set; }

        public ChatSearchMediaFilter(SearchMessagesFilter filter, string glyph, string text)
        {
            Filter = filter;
            Glyph = glyph;
            Text = text;
        }
    }
}
