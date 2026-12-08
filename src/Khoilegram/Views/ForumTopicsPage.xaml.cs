using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using Telegram.Td.Api;
using Khoilegram.Common;
using Khoilegram.Converters;
using Khoilegram.Controls;
using Khoilegram.Navigation;
using Khoilegram.Services;
using Windows.UI;
using Windows.UI.Xaml;
using Windows.UI.Xaml.Controls;
using Windows.UI.Xaml.Input;
using Windows.UI.Xaml.Media;
using Windows.UI.Xaml.Navigation;

namespace Khoilegram.Views
{
    public sealed partial class ForumTopicsPage : HostedPage
    {
        public ObservableCollection<ForumGroupRow> ForumGroups { get; } = new ObservableCollection<ForumGroupRow>();
        public ObservableCollection<ForumTopicRow> Topics { get; } = new ObservableCollection<ForumTopicRow>();

        private readonly HashSet<int> _loadedTopics = new HashSet<int>();
        private TLNavigationService _navigation;
        private long _chatId;
        private int _searchVersion;
        private int _visitVersion;
        private bool _loading;
        private bool _replaceOnNextPage;
        private bool _hasNextPage;
        private bool _actionPending;
        private ScrollViewer _topicScrollViewer;
        private int _offsetDate;
        private long _offsetMessage;
        private int _offsetTopic;

        public ForumTopicsPage()
        {
            InitializeComponent();
        }

        protected override async void OnNavigatedTo(NavigationEventArgs e)
        {
            _navigation = WindowContext.GetForCurrentView().NavigationServices
                .OfType<TLNavigationService>().FirstOrDefault(service => ReferenceEquals(service.Frame, Frame));
            if (_navigation == null || !(e.Parameter is long chatId))
            {
                return;
            }

            _chatId = chatId;
            _visitVersion++;
            _actionPending = false;
            var chat = _navigation.ProtoService.GetChat(chatId);
            ForumTitle.Text = chat == null ? Strings.Resources.Search : _navigation.ProtoService.GetTitle(chat);
            if (chat != null)
            {
                ForumPhoto.Source = PlaceholderHelper.GetChat(_navigation.ProtoService, chat, 38);
                ForumPhoto.Visibility = Visibility.Visible;
                var group = chat.Type is ChatTypeSupergroup supergroup
                    ? _navigation.ProtoService.GetSupergroup(supergroup.SupergroupId)
                    : null;
                if (group?.MemberCount > 0)
                {
                    ForumSubtitle.Text = Locale.Declension("Members", group.MemberCount);
                    ForumSubtitle.Visibility = Visibility.Visible;
                }
            }
            await Task.WhenAll(RefreshAsync(), LoadForumGroupsAsync(chatId));
        }

        protected override void OnNavigatedFrom(NavigationEventArgs e)
        {
            _chatId = 0;
            _searchVersion++;
            _visitVersion++;
        }

        private async Task LoadForumGroupsAsync(long currentChatId)
        {
#if MODERN_TDLIB
            var service = _navigation.ProtoService;
            try
            {
                var result = await service.GetChatListAsync(new ChatListMain(), 0, 100);
                if (_chatId != currentChatId || result == null)
                {
                    return;
                }

                IEnumerable<long> ids = result.ChatIds;
                if (!ids.Contains(currentChatId))
                {
                    ids = new[] { currentChatId }.Concat(ids);
                }
                ForumGroups.Clear();
                ForumGroupRow current = null;
                foreach (var id in ids)
                {
                    var chat = service.GetChat(id);
                    if (chat == null)
                    {
                        continue;
                    }

                    var row = new ForumGroupRow(service, chat, id == currentChatId);
                    ForumGroups.Add(row);
                    if (row.IsCurrent)
                    {
                        current = row;
                    }
                }

                GroupRail.Visibility = ForumGroups.Count > 1 ? Visibility.Visible : Visibility.Collapsed;
                if (current != null && ForumGroups.Count > 1)
                {
                    GroupRailList.ScrollIntoView(current);
                }
                Logs.PushDiagnostics.Write("forum.rail", $"result=ok;count={ForumGroups.Count}");
            }
            catch (Exception error)
            {
                Logs.PushDiagnostics.Write("forum.rail", $"result=error;hresult=0x{error.HResult:X8}");
            }
#else
            await Task.CompletedTask;
#endif
        }

        private void Group_ItemClick(object sender, ItemClickEventArgs e)
        {
            if (!(e.ClickedItem is ForumGroupRow group) || group.IsCurrent || _chatId == 0)
            {
                return;
            }

            var currentChatId = _chatId;
            var frame = _navigation.Frame;
            _navigation.NavigateToChat(group.Id);
            if (_chatId != 0 || !(frame.Content is ForumTopicsPage))
            {
                return;
            }

            var entries = frame.BackStack;
            if (entries.Count > 0)
            {
                var previous = entries[entries.Count - 1];
                if (previous.SourcePageType == typeof(ForumTopicsPage) && previous.Parameter is long previousId && previousId == currentChatId)
                {
                    entries.RemoveAt(entries.Count - 1);
                }
            }
        }

        private void Search_Click(object sender, RoutedEventArgs e)
        {
            if (Query.Visibility == Visibility.Visible)
            {
                Query.Text = string.Empty;
                Query.Visibility = Visibility.Collapsed;
                return;
            }

            Query.Visibility = Visibility.Visible;
            Query.Focus(FocusState.Keyboard);
        }

        private async void Query_TextChanged(object sender, TextChangedEventArgs e)
        {
            if (_chatId == 0)
            {
                return;
            }

            var version = ++_searchVersion;
            _loading = false;
            _hasNextPage = false;
            LoadMoreButton.Visibility = Visibility.Collapsed;
            await Task.Delay(Constants.TypingTimeout);
            if (version == _searchVersion && _chatId != 0)
            {
                await RefreshAsync();
            }
        }

        private void Profile_Click(object sender, RoutedEventArgs e)
        {
            if (_chatId != 0)
            {
                _navigation.Navigate(typeof(ProfilePage), _chatId);
            }
        }

        private Supergroup GetForumGroup(Chat chat)
        {
            return chat?.Type is ChatTypeSupergroup group ? _navigation.ProtoService.GetSupergroup(group.SupergroupId) : null;
        }

        private static bool CanManageTopics(Supergroup group)
        {
            return group?.Status is ChatMemberStatusCreator
                || group?.Status is ChatMemberStatusAdministrator admin && admin.Rights?.CanManageTopics == true;
        }

        private bool CanCreateTopics()
        {
            var chat = _navigation?.ProtoService.GetChat(_chatId);
            var group = GetForumGroup(chat);
            if (CanManageTopics(group))
            {
                return true;
            }

            if (group?.Status is ChatMemberStatusRestricted restricted)
            {
                return restricted.IsMember && restricted.Permissions?.CanCreateTopics == true;
            }

            return (group?.Status is ChatMemberStatusMember || group?.Status is ChatMemberStatusAdministrator)
                && chat.Permissions?.CanCreateTopics == true;
        }

        private static string ForumText(string key)
        {
            return LocaleService.Current.GetString("Additional." + key);
        }

        private void ForumMenu_Opening(object sender, object args)
        {
            CreateTopicMenuItem.Visibility = CanCreateTopics() ? Visibility.Visible : Visibility.Collapsed;
            CreateTopicMenuItem.IsEnabled = !_actionPending;
        }

        private async void CreateTopic_Click(object sender, RoutedEventArgs e)
        {
            if (CanCreateTopics())
            {
                await RunTopicActionAsync(chatId => SubmitTopicNameAsync(chatId, null));
            }
        }

        private async Task<BaseObject> SubmitTopicNameAsync(long chatId, ForumTopicRow topic)
        {
            var visit = _visitVersion;
            var dialog = new InputDialog
            {
                Title = ForumText(topic == null ? "ForumNewTopic" : "ForumRenameTopic"),
                PlaceholderText = ForumText("ForumTopicName"),
                Text = topic?.Title ?? string.Empty,
                PrimaryButtonText = Strings.Resources.Save,
                SecondaryButtonText = Strings.Resources.Cancel,
                MaxLength = 128
            };

            if (await dialog.ShowQueuedAsync() != ContentDialogResult.Primary || visit != _visitVersion)
            {
                return null;
            }

            var title = dialog.Text?.Trim();
            if (string.IsNullOrEmpty(title))
            {
                await MessagePopup.ShowAsync(ForumText("ForumTopicNameRequired"), dialog.Title as string, Strings.Resources.OK);
                return null;
            }

            if (topic == null)
            {
                return await _navigation.ProtoService.SendAsync(new CreateForumTopic
                {
                    ChatId = chatId,
                    Name = title,
                    Icon = new ForumTopicIcon { Color = 0x6FB9F0 }
                });
            }

            if (title == topic.Title)
            {
                return null;
            }

            return await _navigation.ProtoService.SendAsync(new EditForumTopic
            {
                ChatId = chatId,
                ForumTopicId = topic.Id,
                Name = title,
                EditIconCustomEmoji = false
            });
        }

        private async Task RunTopicActionAsync(Func<long, Task<BaseObject>> send)
        {
            if (_chatId == 0 || _actionPending)
            {
                return;
            }

            var visit = _visitVersion;
            var chatId = _chatId;
            _actionPending = true;
            try
            {
                var result = await send(chatId);
                if (visit != _visitVersion || result == null)
                {
                    return;
                }

                if (result is ForumTopicInfo created)
                {
                    _navigation.NavigateToChat(chatId, thread: -(long)created.ForumTopicId);
                }
                else if (result is Ok)
                {
                    await RefreshAsync(preserveRows: true);
                }
                else
                {
                    Logs.PushDiagnostics.Write("forum.action", $"result=rejected;code={(result as Error)?.Code}");
                    await MessagePopup.ShowAsync(Strings.Resources.ErrorOccurred, ForumTitle.Text, Strings.Resources.OK);
                }
            }
            catch (Exception error)
            {
                Logs.PushDiagnostics.Write("forum.action", $"result=error;hresult=0x{error.HResult:X8}");
                if (visit == _visitVersion)
                {
                    await MessagePopup.ShowAsync(Strings.Resources.ErrorOccurred, ForumTitle.Text, Strings.Resources.OK);
                }
            }
            finally
            {
                if (visit == _visitVersion)
                {
                    _actionPending = false;
                }
            }
        }

        private void TopicOptions_Click(object sender, RoutedEventArgs e)
        {
            var anchor = (FrameworkElement)sender;
            if (anchor.DataContext is ForumTopicRow topic)
            {
                GetTopicMenu(topic)?.ShowAt(anchor);
            }
        }

        private void Topic_ContextRequested(UIElement sender, ContextRequestedEventArgs e)
        {
            var anchor = (FrameworkElement)sender;
            if (anchor.DataContext is ForumTopicRow topic && GetTopicMenu(topic) is MenuFlyout menu)
            {
                e.ShowAt(menu, anchor);
            }
        }

        private MenuFlyout GetTopicMenu(ForumTopicRow row)
        {
            if (_actionPending || _chatId == 0)
            {
                return null;
            }

            var canManage = CanManageTopics(GetForumGroup(_navigation.ProtoService.GetChat(_chatId)));
            if (!canManage && !row.IsOutgoing)
            {
                return null;
            }

            var menu = new MenuFlyout();
            AddTopicAction(menu, ForumText("ForumRenameTopic"), "ChatEdit", chatId => SubmitTopicNameAsync(chatId, row));
            AddTopicAction(menu, ForumText(row.IsClosed ? "ForumReopenTopic" : "ForumCloseTopic"),
                row.IsClosed ? "ActionUndo" : "ActionSecret",
                chatId => _navigation.ProtoService.SendAsync(new ToggleForumTopicIsClosed
                {
                    ChatId = chatId, ForumTopicId = row.Id, IsClosed = !row.IsClosed
                }));
            if (canManage)
            {
                AddTopicAction(menu, row.IsPinned ? Strings.Resources.DialogUnpin : Strings.Resources.DialogPin,
                    row.IsPinned ? "ChatUnpin" : "ChatPin",
                    chatId => _navigation.ProtoService.SendAsync(new ToggleForumTopicIsPinned
                    {
                        ChatId = chatId, ForumTopicId = row.Id, IsPinned = !row.IsPinned
                    }));
            }

            return menu;
        }

        private void AddTopicAction(MenuFlyout flyout, string title, string icon, Func<long, Task<BaseObject>> send)
        {
            var item = new MenuFlyoutItem
            {
                Text = title,
                Icon = MenuFlyoutHelper.CreateIosMenuIcon(icon)
            };
            item.Click += async (sender, e) => await RunTopicActionAsync(send);
            flyout.Items.Add(item);
        }

        private async void Refresh_Click(object sender, RoutedEventArgs e)
        {
            await RefreshAsync(preserveRows: true);
        }

        private Task RefreshAsync(bool preserveRows = false)
        {
            _searchVersion++;
            _loading = false;
            _hasNextPage = false;
            _offsetDate = 0;
            _offsetMessage = 0;
            _offsetTopic = 0;
            _replaceOnNextPage = preserveRows;
            if (!preserveRows)
            {
                Topics.Clear();
                _loadedTopics.Clear();
            }
            return LoadTopicsAsync();
        }

        private async void LoadMore_Click(object sender, RoutedEventArgs e)
        {
            await LoadTopicsAsync();
        }

        private void TopicList_Loaded(object sender, RoutedEventArgs e)
        {
            TopicList_Unloaded(sender, e);
            _topicScrollViewer = TopicList.GetScrollViewer();
            if (_topicScrollViewer != null)
            {
                _topicScrollViewer.ViewChanged += TopicScrollViewer_ViewChanged;
            }
        }

        private void TopicList_Unloaded(object sender, RoutedEventArgs e)
        {
            if (_topicScrollViewer != null)
            {
                _topicScrollViewer.ViewChanged -= TopicScrollViewer_ViewChanged;
                _topicScrollViewer = null;
            }
        }

        private async void TopicScrollViewer_ViewChanged(object sender, ScrollViewerViewChangedEventArgs e)
        {
            var viewer = (ScrollViewer)sender;
            if (!e.IsIntermediate && _hasNextPage && viewer.ScrollableHeight > 0
                && viewer.ScrollableHeight - viewer.VerticalOffset <= 120)
            {
                await LoadTopicsAsync();
            }
        }

        private async Task LoadTopicsAsync()
        {
            if (_loading || _chatId == 0 || _navigation == null)
            {
                return;
            }

#if MODERN_TDLIB
            var version = _searchVersion;
            _loading = true;
            _hasNextPage = false;
            LoadMoreButton.Visibility = Visibility.Collapsed;
            LoadingRing.Visibility = Visibility.Visible;
            LoadingRing.IsActive = true;
            StatusLabel.Text = string.Empty;

            var request = new GetForumTopics
            {
                ChatId = _chatId,
                Query = Query.Text.Trim(),
                OffsetDate = _offsetDate,
                OffsetMessageId = _offsetMessage,
                OffsetForumTopicId = _offsetTopic,
                Limit = 35
            };
            BaseObject response;
            try
            {
                response = await _navigation.ProtoService.SendAsync(request);
            }
            catch (Exception error)
            {
                Logs.PushDiagnostics.Write("forum.topics", $"result=transport_error;hresult=0x{error.HResult:X8}");
                response = null;
            }
            if (version != _searchVersion)
            {
                return;
            }

            _loading = false;
            LoadingRing.IsActive = false;
            LoadingRing.Visibility = Visibility.Collapsed;

            if (!(response is ForumTopics found))
            {
                Logs.PushDiagnostics.Write("forum.topics", "result=error");
                StatusLabel.Text = Strings.Resources.ErrorOccurred;
                LoadMoreButton.Content = Strings.Resources.Retry;
                LoadMoreButton.Visibility = Visibility.Visible;
                return;
            }

            if (_replaceOnNextPage)
            {
                Topics.Clear();
                _loadedTopics.Clear();
                _replaceOnNextPage = false;
            }

            var icons = new List<ForumTopicRow>();
            var canManage = CanManageTopics(GetForumGroup(_navigation.ProtoService.GetChat(_chatId)));
            foreach (var topic in found.Topics)
            {
                if (topic?.Info == null || !_loadedTopics.Add(topic.Info.ForumTopicId))
                {
                    continue;
                }

                var message = topic.LastMessage;
                var preview = GetPreview(message);
                var sender = message?.IsOutgoing == true ? null : GetMessageSender(message);
                var deliveryGlyph = GetDeliveryGlyph(message, topic.LastReadOutboxMessageId);
                var row = new ForumTopicRow(topic.Info.ForumTopicId, topic.Info.Name, preview, sender,
                    message?.Date ?? 0, topic.UnreadCount, topic.Info.Icon?.Color ?? 0x0088ff,
                    topic.Info.IsGeneral, topic.IsPinned, topic.Info.IsClosed, canManage, topic.Info.IsOutgoing,
                    topic.Info.Icon?.CustomEmojiId ?? 0, deliveryGlyph);
                Topics.Add(row);
                if (row.CustomEmojiId != 0)
                {
                    icons.Add(row);
                }
            }

            Logs.PushDiagnostics.Write("forum.topics", $"result=ok;count={Topics.Count}");
            if (Topics.Count == 0)
            {
                StatusLabel.Text = Strings.Resources.NoResult;
            }

            var hasNext = found.NextOffsetForumTopicId != 0 &&
                found.Topics.Count > 0 &&
                (found.NextOffsetDate != _offsetDate || found.NextOffsetMessageId != _offsetMessage || found.NextOffsetForumTopicId != _offsetTopic);
            _offsetDate = found.NextOffsetDate;
            _offsetMessage = found.NextOffsetMessageId;
            _offsetTopic = found.NextOffsetForumTopicId;
            _hasNextPage = hasNext;
            LoadMoreButton.Content = LocaleService.Current.GetString("Additional.AccountLoadMore");
            LoadMoreButton.Visibility = hasNext ? Visibility.Visible : Visibility.Collapsed;
            await LoadTopicIconsAsync(icons, version);
#else
            await Task.CompletedTask;
#endif
        }

#if MODERN_TDLIB
        private async Task LoadTopicIconsAsync(List<ForumTopicRow> rows, int version)
        {
            if (rows.Count == 0)
            {
                return;
            }

            var service = _navigation.ProtoService;
            try
            {
                var request = new GetCustomEmojiStickers { CustomEmojiIds = rows.Select(row => row.CustomEmojiId).Distinct().ToArray() };
                var response = await service.SendAsync(request) as Stickers;
                if (version != _searchVersion || response == null)
                {
                    return;
                }

                var icons = new Dictionary<long, EmojiPickerItem>();
                foreach (var sticker in response.StickersValue)
                {
                    if (sticker.FullType is StickerFullTypeCustomEmoji)
                    {
                        var icon = new EmojiPickerItem(sticker);
                        icons[icon.Id] = icon;
                    }
                }
                foreach (var row in rows)
                {
                    if (icons.TryGetValue(row.CustomEmojiId, out var icon))
                    {
                        row.SetCustomIcon(icon);
                    }
                }
                var pending = new Queue<EmojiPickerItem>(icons.Values);
                while (pending.Count > 0 && version == _searchVersion)
                {
                    var batch = new List<Task>(3);
                    while (pending.Count > 0 && batch.Count < 3)
                    {
                        batch.Add(pending.Dequeue().LoadThumbnailAsync(service));
                    }

                    await Task.WhenAll(batch);
                }
            }
            catch (Exception error)
            {
                Logs.PushDiagnostics.Write("forum.icons", $"result=error;hresult=0x{error.HResult:X8}");
            }
        }
#endif

        private static string GetDeliveryGlyph(Message message, long lastReadOutboxId)
        {
            if (message?.IsOutgoing != true || message.IsService())
            {
                return string.Empty;
            }

            switch (message.SendingState)
            {
                case MessageSendingStateFailed _: return "\uE599";
                case MessageSendingStatePending _: return "\uE600";
                default: return message.Id <= lastReadOutboxId ? "\uE601" : "\uE602";
            }
        }

        private static string GetPreview(Message message)
        {
            if (message == null)
            {
                return Strings.Resources.NoMessages;
            }
            if (message.Content is MessageDocument document)
            {
                var filename = document.Document?.FileName;
                var caption = document.Caption?.Text;
                return string.Join(" · ", new[] { string.IsNullOrWhiteSpace(filename) ? Strings.Resources.AttachDocument : filename, caption }
                    .Where(part => !string.IsNullOrWhiteSpace(part)));
            }
            return Automation.GetSummary2(message);
        }

        private string GetMessageSender(Message message)
        {
            var service = _navigation.ProtoService;
            switch (message?.SenderId)
            {
                case MessageSenderUser user:
                    return service.GetUser(user.UserId)?.GetFullName();
                case MessageSenderChat chat:
                    var sender = service.GetChat(chat.ChatId);
                    return sender == null ? null : service.GetTitle(sender);
                default:
                    return null;
            }
        }

        private void Topic_ItemClick(object sender, ItemClickEventArgs e)
        {
            if (e.ClickedItem is ForumTopicRow topic && _chatId != 0)
            {
                _navigation.NavigateToChat(_chatId, thread: -(long)topic.Id);
            }
        }
    }

    public sealed class ForumGroupRow
    {
        private readonly IProtoService _service;
        private readonly Chat _chat;
        private ImageSource _photo;

        public ForumGroupRow(IProtoService service, Chat chat, bool isCurrent)
        {
            _service = service;
            _chat = chat;
            Id = chat.Id;
            Title = service.GetTitle(chat);
            IsCurrent = isCurrent;
            UnreadCount = chat.UnreadCount;
        }

        public long Id { get; }
        public string Title { get; }
        public ImageSource Photo => _photo ?? (_photo = PlaceholderHelper.GetChat(_service, _chat, 37));
        public bool IsCurrent { get; }
        public int UnreadCount { get; }
        public string UnreadLabel => UnreadCount > 99 ? "99+" : UnreadCount.ToString();
    }

    public sealed class ForumTopicRow : INotifyPropertyChanged
    {
        public ForumTopicRow(int id, string title, string preview, string sender, int lastActivity, int unreadCount,
            int color, bool isGeneral, bool isPinned, bool isClosed, bool canManage, bool isOutgoing,
            long customEmojiId, string deliveryGlyph)
        {
            Id = id;
            Title = title;
            Preview = preview?.Trim();
            Sender = string.IsNullOrWhiteSpace(sender) ? string.Empty : sender + " \u00b7 ";
            LastActivity = lastActivity > 0 ? BindConvert.Current.DateExtended(lastActivity) : string.Empty;
            UnreadCount = unreadCount;
            IsPinned = isPinned;
            IsClosed = isClosed;
            IsOutgoing = isOutgoing;
            CanManage = canManage || isOutgoing;
            DeliveryGlyph = deliveryGlyph;
            CustomEmojiId = customEmojiId;
            FallbackIcon = isGeneral || string.IsNullOrWhiteSpace(title) ? "#" : StringInfo.GetNextTextElement(title.Trim()).ToUpperInvariant();
            var red = (byte)(color >> 16);
            var green = (byte)(color >> 8);
            var blue = (byte)color;
            Accent = new SolidColorBrush(Color.FromArgb(255, red, green, blue));
            var luminance = red * 299 + green * 587 + blue * 114;
            IconForeground = new SolidColorBrush(luminance >= 155000 ? Color.FromArgb(255, 19, 33, 51) : Colors.White);
        }

        public int Id { get; }
        public string Title { get; }
        public string Preview { get; }
        public string Sender { get; }
        private string FallbackIcon { get; }
        public long CustomEmojiId { get; }
        public EmojiPickerItem CustomIcon { get; private set; }
        public string IconText => CustomIcon?.Label ?? FallbackIcon;
        public Visibility IconPlaceholderVisibility => CustomIcon?.Thumbnail == null ? Visibility.Visible : Visibility.Collapsed;
        public string LastActivity { get; }
        public string DeliveryGlyph { get; }
        public Visibility DeliveryVisibility => string.IsNullOrEmpty(DeliveryGlyph) ? Visibility.Collapsed : Visibility.Visible;
        public int UnreadCount { get; }
        public bool IsPinned { get; }
        public bool IsClosed { get; }
        public bool IsOutgoing { get; }
        public bool CanManage { get; }
        public string UnreadLabel => UnreadCount > 99 ? "99+" : UnreadCount.ToString();
        public SolidColorBrush Accent { get; }
        public SolidColorBrush IconForeground { get; }

        internal void SetCustomIcon(EmojiPickerItem icon)
        {
            CustomIcon = icon;
            icon.PropertyChanged += (sender, args) =>
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(IconPlaceholderVisibility)));
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(CustomIcon)));
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(IconText)));
        }

        public event PropertyChangedEventHandler PropertyChanged;
    }
}
