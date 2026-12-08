using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.Linq;
using System.Threading.Tasks;
using Telegram.Td.Api;
using Khoilegram.Collections;
using Khoilegram.Common;
using Khoilegram.Controls;
using Khoilegram.Converters;
using Khoilegram.Services;
using Windows.UI.Xaml.Controls;

namespace Khoilegram.ViewModels
{
    public class CallsViewModel : TLViewModelBase, IChildViewModel
    {
        public CallsViewModel(IProtoService protoService, ICacheService cacheService, ISettingsService settingsService, IEventAggregator aggregator)
            : base(protoService, cacheService, settingsService, aggregator)
        {
            Items = new ItemsCollection(protoService);

            CallDeleteCommand = new RelayCommand<TLCallGroup>(CallDeleteExecute);
        }

        public ItemsCollection Items { get; private set; }

        public void Activate()
        {
            Items = new ItemsCollection(ProtoService);
            RaisePropertyChanged(() => Items);
        }

        public void Deactivate()
        {
        }

        public class ItemsCollection : IncrementalCollection<TLCallGroup>
        {
            private readonly IProtoService _protoService;

#if MODERN_TDLIB
            private string _offset = string.Empty;
#else
            private long _lastMaxId;
#endif
            private bool _hasMoreItems = true;
            private bool _hasLoadError;

            public bool HasLoadError => _hasLoadError;
            public bool ShowInitialLoading => Count == 0 && _hasMoreItems && !_hasLoadError;
            public bool ShowEmptyHistory => Count == 0 && !_hasMoreItems && !_hasLoadError;

            public ItemsCollection(IProtoService protoService)
            {
                _protoService = protoService;
            }

            public override async Task<IList<TLCallGroup>> LoadDataAsync()
            {
                IList<Message> messages;
#if MODERN_TDLIB
                var previousOffset = _offset;
                var response = await _protoService.SendAsync(new SearchCallMessages
                {
                    Offset = previousOffset,
                    Limit = 50,
                    OnlyMissed = false
                });
                if (!(response is FoundMessages found))
                {
                    return OnLoadError();
                }

                messages = found.Messages;
                _offset = found.NextOffset ?? string.Empty;
                _hasMoreItems = !string.IsNullOrEmpty(_offset) && _offset != previousOffset;
#else
                var response = await _protoService.SendAsync(new SearchCallMessages(_lastMaxId, 50, false));
                if (!(response is Messages found))
                {
                    return OnLoadError();
                }

                messages = found.MessagesValue;
                _hasMoreItems = messages.Count > 0;
                if (_hasMoreItems)
                {
                    _lastMaxId = messages.Min(message => message.Id);
                }
#endif
                List<TLCallGroup> groups = new List<TLCallGroup>();
                List<Message> currentMessages = null;
                Chat currentChat = null;
                User currentPeer = null;
                bool currentFailed = false;
                DateTime? currentTime = null;

                foreach (var message in messages)
                {
                    var chat = _protoService.GetChat(message.ChatId);
                    if (chat == null)
                    {
                        continue;
                    }

                    var call = message.Content as MessageCall;
                    if (call == null)
                    {
                        continue;
                    }

                    var peer = _protoService.GetUser(chat);
                    if (peer == null)
                    {
                        continue;
                    }

                    var outgoing = message.IsOutgoing;
                    var missed = call.DiscardReason is CallDiscardReasonMissed || call.DiscardReason is CallDiscardReasonDeclined;
                    var failed = !outgoing && missed;
                    var time = BindConvert.Current.DateTime(message.Date);

                    if (currentPeer != null)
                    {
                        if (currentPeer.Id == peer.Id && currentFailed == failed && currentTime.Value.Date == time.Date)
                        {
                            currentMessages.Add(message);
                            continue;
                        }
                        else
                        {
                            groups.Add(new TLCallGroup(currentMessages, currentChat.Id, currentPeer, currentFailed));
                        }
                    }

                    currentChat = chat;
                    currentPeer = peer;
                    currentMessages = new List<Message> { message };
                    currentFailed = failed;
                    currentTime = time;
                }

                if (currentMessages?.Count > 0)
                {
                    groups.Add(new TLCallGroup(currentMessages, currentChat.Id, currentPeer, currentFailed));
                }

                Logs.PushDiagnostics.Write("calls.history", $"result=ok;count={groups.Count}");
                return groups;
            }

            protected override bool GetHasMoreItems()
            {
                return _hasMoreItems;
            }

            protected override void Merge(IList<TLCallGroup> result)
            {
                base.Merge(result);
                RaisePropertyChanged(nameof(HasLoadError));
                UpdateHistoryState();
            }

            protected override void OnCollectionChanged(NotifyCollectionChangedEventArgs e)
            {
                base.OnCollectionChanged(e);
                UpdateHistoryState();
            }

            private IList<TLCallGroup> OnLoadError()
            {
                _hasMoreItems = false;
                _hasLoadError = true;
                Logs.PushDiagnostics.Write("calls.history", "result=error");
                return Array.Empty<TLCallGroup>();
            }

            private void UpdateHistoryState()
            {
                RaisePropertyChanged(nameof(ShowInitialLoading));
                RaisePropertyChanged(nameof(ShowEmptyHistory));
            }
        }

        #region Context menu

        public RelayCommand<TLCallGroup> CallDeleteCommand { get; }
        private async void CallDeleteExecute(TLCallGroup group)
        {
            var confirm = await MessagePopup.ShowAsync(Strings.Resources.ConfirmDeleteCallLog, Strings.Resources.AppName, Strings.Resources.OK, Strings.Resources.Cancel);
            if (confirm != ContentDialogResult.Primary)
            {
                return;
            }

            var response = await ProtoService.SendAsync(new DeleteMessages(group.ChatId, group.Items.Select(x => x.Id).ToArray(), false));
            if (response is Ok)
            {
                Items.Remove(group);
            }
        }

        #endregion
    }

    public class TLCallGroup
    {
        public TLCallGroup(IEnumerable<Message> messages, long chatId, User peer, bool failed)
        {
            Items = new ObservableCollection<Message>(messages);
            ChatId = chatId;
            Peer = peer;
            IsFailed = failed;
        }

        public ObservableCollection<Message> Items { get; private set; }

        public User Peer { get; private set; }

        public long ChatId { get; private set; }

        public bool IsFailed { get; private set; }

        public override string ToString()
        {
            if (Items.Count > 1)
            {
                return string.Format("{0} ({1}) - {2}", Peer.GetFullName(), Items.Count, DisplayType);
            }

            return string.Format("{0} - {1}", Peer.GetFullName(), DisplayType);
        }

        private string _displayType;
        public string DisplayType
        {
            get
            {
                if (_displayType == null)
                    _displayType = GetDisplayType();

                return _displayType;
            }
        }

        public Message Message
        {
            get
            {
                return Items.FirstOrDefault();
            }
        }

        private enum TLCallDisplayType
        {
            Outgoing,
            Incoming,
            Cancelled,
            Missed
        }

        private string GetDisplayType()
        {
            if (IsFailed)
            {
                return Strings.Resources.CallMessageIncomingMissed;
            }

            var finalType = string.Empty;
            var types = new List<TLCallDisplayType>();
            foreach (var message in Items)
            {
                var call = message.Content as MessageCall;
                if (call == null)
                {
                    continue;
                }

                var outgoing = message.IsOutgoing;
                var missed = call.DiscardReason is CallDiscardReasonMissed || call.DiscardReason is CallDiscardReasonDeclined;

                var type = missed ? (outgoing ? TLCallDisplayType.Cancelled : TLCallDisplayType.Missed) : (outgoing ? TLCallDisplayType.Outgoing : TLCallDisplayType.Incoming);

                if (types.Contains(type)) { }
                else
                {
                    types.Add(type);
                }
            }

            if (types.Count > 1)
            {
                while (types.Contains(TLCallDisplayType.Cancelled))
                {
                    types.Remove(TLCallDisplayType.Cancelled);
                }
            }

            var typesArray = types.OrderBy(x => (int)x);
            foreach (var typeValue in typesArray)
            {
                var type = StringForDisplayType(typeValue);
                if (finalType.Length == 0)
                {
                    finalType = type;
                }
                else
                {
                    finalType += $", {type}";
                }
            }

            if (Items.Count == 1)
            {
                var message = Items[0];

                var call = message.Content as MessageCall;
                if (call == null)
                {
                    return string.Empty;
                }

                var missed = call.DiscardReason is CallDiscardReasonMissed || call.DiscardReason is CallDiscardReasonDeclined;

                var duration = missed || call.Duration < 1 ? null : Locale.FormatCallDuration(call.Duration);
                finalType = duration != null ? string.Format("{0} ({1})", finalType, duration) : finalType;
            }

            return finalType;
        }

        private string StringForDisplayType(TLCallDisplayType type)
        {
            switch (type)
            {
                case TLCallDisplayType.Outgoing:
                    return Strings.Resources.CallMessageOutgoing;
                case TLCallDisplayType.Incoming:
                    return Strings.Resources.CallMessageIncoming;
                case TLCallDisplayType.Cancelled:
                    return Strings.Resources.CallMessageOutgoingMissed;
                case TLCallDisplayType.Missed:
                    return Strings.Resources.CallMessageIncomingMissed;
                default:
                    return null;
            }
        }
    }
}
