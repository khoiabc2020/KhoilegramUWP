using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Linq;
using System.Numerics;
using System.Threading.Tasks;
using Telegram.Td.Api;
using Khoilegram.Collections;
using Khoilegram.Common;
using Khoilegram.Controls;
using Khoilegram.Controls.Cells;
using Khoilegram.Controls.Chats;
using Khoilegram.Controls.Gallery;
using Khoilegram.Converters;
using Khoilegram.Navigation;
using Khoilegram.Services;
using Khoilegram.ViewModels.Chats;
using Khoilegram.ViewModels.Delegates;
using Khoilegram.Views.Popups;
using Windows.UI.Core;
using Windows.UI.Xaml;
using Windows.UI.Xaml.Controls;
using Windows.UI.Xaml.Hosting;
using Windows.UI.Xaml.Input;
using Windows.UI.Xaml.Navigation;

namespace Khoilegram.Views.Chats
{
    public sealed partial class ChatSharedMediaView : UserControl, INavigablePage, IFileDelegate
    {
        public ChatSharedMediaViewModel ViewModel => DataContext as ChatSharedMediaViewModel;

        public ChatSharedMediaView()
        {
            InitializeComponent();

            Loaded += OnTabBarLoaded;
            Unloaded += OnTabBarUnloaded;

            InitializeSearch(SearchFiles, () => new SearchMessagesFilterDocument());
            InitializeSearch(SearchLinks, () => new SearchMessagesFilterUrl());
            InitializeSearch(SearchMusic, () => new SearchMessagesFilterAudio());
            InitializeSearch(SearchVoice, () => new SearchMessagesFilterVoiceNote());

            _tabs = new ObservableCollection<ChatSharedMediaTab>
            {
                new ChatSharedMediaTab { Title = Strings.Resources.SharedMediaTab2, Filter = new SearchMessagesFilterPhotoAndVideo(), List = ScrollingMedia, Section = PhotoSection },
                new ChatSharedMediaTab { Title = Strings.Resources.SharedFilesTab2, Filter = new SearchMessagesFilterDocument(), List = ScrollingFiles, Section = FileSection },
                new ChatSharedMediaTab { Title = Strings.Resources.SharedLinksTab2, Filter = new SearchMessagesFilterUrl(), List = ScrollingLinks, Section = LinkSection },
                new ChatSharedMediaTab { Title = Strings.Resources.SharedMusicTab2, Filter = new SearchMessagesFilterAudio(), List = ScrollingMusic, Section = MusicSection },
                new ChatSharedMediaTab { Title = Strings.Resources.SharedVoiceTab2, Filter = new SearchMessagesFilterVoiceNote(), List = ScrollingVoice, Section = VoiceSection },
                new ChatSharedMediaTab { Title = Strings.Resources.SharedGIFsTab2, Filter = new SearchMessagesFilterAnimation(), List = ScrollingAnimations, Section = AnimationSection },
            };

            Header.ItemsSource = _tabs;
            SelectSection(0);
        }

        public void OnNavigatedTo(NavigationEventArgs e)
        {
            ViewModel.PropertyChanged += OnPropertyChanged;
            ViewModel.MediaCountChanged += OnMediaCountChanged;
            SelectSection(ViewModel.SelectedIndex);
            UpdateSelectionBar();
        }

        public void OnNavigatedFrom(NavigationEventArgs e)
        {
            ViewModel.PropertyChanged -= OnPropertyChanged;
            ViewModel.MediaCountChanged -= OnMediaCountChanged;
        }

        private long _countChatId;
        private bool _datePickerOpen;
        private int _mediaSearchGeneration;
        private bool _resettingMediaSearch;

        private ChatSharedMediaTab SelectedMediaTab { get; set; }

        private async void MediaDate_Click(object sender, RoutedEventArgs e)
        {
            var viewModel = ViewModel;
            var chatId = viewModel?.Chat?.Id;
            if (!chatId.HasValue || _datePickerOpen || viewModel.SelectionMode != ListViewSelectionMode.None)
            {
                return;
            }

            _datePickerOpen = true;
            try
            {
                var picker = new CalendarView { MaxDate = DateTimeOffset.Now, SelectionMode = CalendarViewSelectionMode.Single };
                var selectedDate = new DateTimeOffset(viewModel.MediaDate ?? DateTime.Today);
                picker.SelectedDates.Add(selectedDate);
                picker.SetDisplayDate(selectedDate);
                var dialog = new ContentPopup
                {
                    Title = Strings.Resources.JumpToDate, Content = picker,
                    PrimaryButtonText = Strings.Resources.OK, SecondaryButtonText = Strings.Resources.Cancel
                };
                var result = await dialog.ShowQueuedAsync();
                if (result == ContentDialogResult.Primary && picker.SelectedDates.Count > 0 &&
                    ReferenceEquals(ViewModel, viewModel) && viewModel.Chat?.Id == chatId &&
                    viewModel.SelectionMode == ListViewSelectionMode.None && SelectedMediaTab?.List == ScrollingMedia)
                {
                    var date = picker.SelectedDates[0].Date;
                    var end = DateTime.SpecifyKind(date.AddDays(1), DateTimeKind.Local).ToTimestamp();
                    var target = viewModel.Media?.FirstOrDefault(item => item != null &&
                        !(item.Content is MessageHeaderDate) && item.Date < end);
                    if (target != null && (!viewModel.MediaDate.HasValue || viewModel.MediaDate == date))
                    {
                        ScrollingMedia.ScrollIntoView(target, ScrollIntoViewAlignment.Leading);
                    }
                    else
                    {
                        viewModel.SetMediaDate(date);
                    }
                }
            }
            finally
            {
                _datePickerOpen = false;
            }
        }

        private void ClearMediaDate_Click(object sender, RoutedEventArgs e)
        {
            if (ViewModel?.SelectionMode == ListViewSelectionMode.None)
            {
                ViewModel.SetMediaDate(null);
            }
        }

        private void SelectSection(int index)
        {
            index = Math.Max(0, Math.Min(_tabs.Count - 1, index));
            var next = _tabs[index];
            if (!ReferenceEquals(SelectedMediaTab, next))
            {
                if (SelectedMediaTab != null)
                {
                    SelectedMediaTab.Section.Visibility = Visibility.Collapsed;
                }

                SelectedMediaTab = next;
                next.Section.Visibility = Visibility.Visible;
                Header.SelectedItem = next;
                Header.ScrollIntoView(next);
            }

            if (ViewModel != null)
            {
                if (ViewModel.SelectedIndex != index)
                {
                    ViewModel.SelectedIndex = index;
                }
                EnsureSelectedMedia(ViewModel.Chat);
            }
        }

        public void EnsureSelectedMedia(Chat chat)
        {
            if (chat == null)
            {
                return;
            }

            if (_countChatId != chat.Id)
            {
                _countChatId = chat.Id;
                _mediaSearchGeneration++;
                _resettingMediaSearch = true;
                SearchFiles.Text = SearchLinks.Text = SearchMusic.Text = SearchVoice.Text = string.Empty;
                _resettingMediaSearch = false;
                foreach (var tab in _tabs.Where(tab => tab.Filter != null))
                {
                    tab.Subtitle = null;
                }
            }

            if (SelectedMediaTab?.Filter is SearchMessagesFilter filter)
            {
                ViewModel.EnsureCollection(filter);
            }
        }

        private void OnMediaCountChanged(SearchMessagesFilter filter, int totalCount)
        {
            var tab = _tabs.FirstOrDefault(item => item.Filter?.GetType() == filter.GetType());
            if (tab != null)
            {
                tab.Subtitle = totalCount.ToString();
                Logs.PushDiagnostics.Write("shared_media", $"section={filter.GetType().Name};result=found;total={totalCount}");
            }
        }

        public void SelectMedia()
        {
            if (SelectedMediaTab?.Filter == null)
            {
                SelectSection(_tab?.Index == 0 ? 1 : 0);
            }
        }

        public void SelectProfileTab()
        {
            if (_tab != null)
            {
                SelectSection(_tab.Index);
            }
        }

        private readonly ObservableCollection<ChatSharedMediaTab> _tabs;


        private bool _isEmbedded;
        public bool IsEmbedded
        {
            get => _isEmbedded;
            set
            {
                UpdateEmbeddedLayout(value);
            }
        }

        private double _mediaTabInset;

        private IProfileTab _tab;
        public IProfileTab Tab
        {
            get => _tab;
            set
            {
                var previousSelection = SelectedMediaTab;
                if (_tab is UserControl previousTab)
                {
                    _tabs.RemoveAt(_tab.Index);
                    MediaSections.Children.Remove(previousTab);
                }

                _tab = value;
                if (value is UserControl next)
                {
                    value.Update(_isEmbedded, true);
                    next.Visibility = Visibility.Collapsed;
                    next.Margin = new Thickness(0, _mediaTabInset, 0, 0);
                    var tab = new ChatSharedMediaTab { Title = value.Text, Section = next };
                    switch (value)
                    {
                        case Users.UserCommonChatsView uccv:
                            tab.Subtitle = uccv.GroupInCommonCount > 0 ? uccv.GroupInCommonCount.ToString() : null;
                            break;
                        case Supergroups.SupergroupMembersView sgmv:
                            if (ViewModel.Chat?.Type is ChatTypeBasicGroup dbasic && ViewModel.ProtoService.GetBasicGroup(dbasic.BasicGroupId) is BasicGroup dgroup)
                            {
                                tab.Subtitle = dgroup.MemberCount.ToString();
                                if (dgroup.MemberCount != sgmv.ViewModel.Members?.Count)
                                    sgmv.ViewModel.Members = new ViewModels.ChatMemberGroupedCollection(sgmv.ViewModel.ProtoService, sgmv.ViewModel.Chat.Id, string.Empty, !sgmv.ViewModel.IsEmbedded);
                            }
                            else if (ViewModel.Chat?.Type is ChatTypeSupergroup dsuper && ViewModel.ProtoService.GetSupergroup(dsuper.SupergroupId) is Supergroup dsgroup)
                                tab.Subtitle = dsgroup.MemberCount.ToString();
                            else
                                sgmv.ViewModel.PropertyChanged += SupergroupMembersViewModelPropertyChanged;
                            void SupergroupMembersViewModelPropertyChanged(object sender, PropertyChangedEventArgs e)
                            {
                                if (e.PropertyName.Equals("Members") && sender is ViewModels.Supergroups.SupergroupMembersViewModel vm)
                                {
                                    if (vm.Chat?.Type is ChatTypeBasicGroup basic && vm.ProtoService.GetBasicGroup(basic.BasicGroupId) is BasicGroup group)
                                        tab.Subtitle = group.MemberCount.ToString();
                                    else if (vm.Chat?.Type is ChatTypeSupergroup super && vm.ProtoService.GetSupergroup(super.SupergroupId) is Supergroup sgroup)
                                        tab.Subtitle = sgroup.MemberCount.ToString();
                                    sgmv.ViewModel.PropertyChanged -= SupergroupMembersViewModelPropertyChanged;
                                }
                            }
                            break;
                    }

                    _tabs.Insert(value.Index, tab);
                    MediaSections.Children.Insert(value.Index, next);
                }

                var index = previousSelection == null ? -1 : _tabs.IndexOf(previousSelection);
                SelectSection(index >= 0 ? index : value?.Index ?? 0);
            }
        }

        public void UpdateProfileTabCount(int count)
        {
            if (_tab != null)
            {
                _tabs[_tab.Index].Subtitle = count > 0 ? count.ToString() : null;
            }
        }

        private void OnTabBarLoaded(object sender, RoutedEventArgs e)
        {
            SettingsService.Current.Appearance.TabBarTransparencyChanged += TabBarTransparencyChanged;
            ApplyTabBarAppearance();
        }

        private void OnTabBarUnloaded(object sender, RoutedEventArgs e)
        {
            _mediaSearchGeneration++;
            SettingsService.Current.Appearance.TabBarTransparencyChanged -= TabBarTransparencyChanged;
        }

        private async void TabBarTransparencyChanged(object sender, EventArgs e)
        {
            if (Dispatcher.HasThreadAccess)
            {
                ApplyTabBarAppearance();
            }
            else
            {
                await Dispatcher.RunAsync(CoreDispatcherPriority.Normal, ApplyTabBarAppearance);
            }
        }

        private void ApplyTabBarAppearance()
        {
            var floating = SettingsService.Current.Appearance.ShowTransparentTabBars;
            Grid.SetRow(MediaSections, floating ? 0 : 1);
            Grid.SetRowSpan(MediaSections, floating ? 2 : 1);
            TabBarSurface.Style = (Style)Application.Current.Resources[
                floating ? "KhoilegramFloatingTabBarStyle" : "KhoilegramDockedTabBarStyle"];

            _mediaTabInset = floating ? 56 : 0;
            MediaTabInset.Height = AnimationsTabInset.Height = floating ? 60 : 8;
            var margin = new Thickness(0, _mediaTabInset, 0, 0);
            HeaderFiles.Margin = HeaderLinks.Margin = HeaderMusic.Margin = HeaderVoice.Margin = margin;
            if (_tab is UserControl current)
            {
                current.Margin = margin;
            }
        }

        private void UpdateEmbeddedLayout(bool embedded)
        {
            _isEmbedded = embedded;
            _tab?.Update(embedded, true);
            Header.Height = 48;
            HeaderPage.Height = 48;
            HeaderPage.BackVisibility = embedded ? Visibility.Collapsed : Visibility.Visible;
            HeaderPanel.MaxWidth = embedded ? 640 : double.PositiveInfinity;

            HeaderFiles.Padding = HeaderLinks.Padding = HeaderMusic.Padding = HeaderVoice.Padding = new Thickness(0, embedded ? 12 : 16, 0, 8);
            HeaderFiles.Radius = HeaderLinks.Radius = HeaderMusic.Radius = HeaderVoice.Radius = new CornerRadius(embedded ? 0 : 8, embedded ? 0 : 8, 8, 8);
        }

        private void InitializeSearch(TextBox field, Func<SearchMessagesFilter> filter)
        {
            var revision = 0;
            field.TextChanged += async (sender, args) =>
            {
                var request = ++revision;
                var generation = _mediaSearchGeneration;
                var viewModel = ViewModel;
                var chat = viewModel?.Chat;
                if (_resettingMediaSearch || chat == null)
                {
                    return;
                }

                var query = field.Text.Trim();
                if (query.Length > 0)
                {
                    await Task.Delay(Constants.TypingTimeout);
                }

                if (request == revision && generation == _mediaSearchGeneration &&
                    ReferenceEquals(viewModel, ViewModel) && viewModel.Chat?.Id == chat.Id)
                {
                    viewModel.Find(filter(), query);
                }
            };
        }

        private void OnPropertyChanged(object sender, PropertyChangedEventArgs e)
        {
            if (e.PropertyName == nameof(ChatSharedMediaViewModel.Chat))
            {
                EnsureSelectedMedia(ViewModel.Chat);
            }
            else if (e.PropertyName == nameof(ChatSharedMediaViewModel.SelectedIndex))
            {
                SelectSection(ViewModel.SelectedIndex);
            }
            else if (e.PropertyName == nameof(ChatSharedMediaViewModel.SelectionMode))
            {
                UpdateSelectionBar();
            }
            else if (e.PropertyName.Equals("SelectedItems"))
            {
                SelectedMediaTab?.List?.SelectedItems.AddRange(ViewModel.SelectedItems);
            }
        }

        public void OnBackRequested(HandledRoutedEventArgs args)
        {
            if (ViewModel.SelectionMode != ListViewSelectionMode.None)
            {
                ViewModel.SelectionMode = ListViewSelectionMode.None;
                args.Handled = true;
            }
        }

        private async void Photo_Click(object sender, RoutedEventArgs e)
        {
            var element = sender as FrameworkElement;
            if (!(element?.Tag is Message message))
            {
                return;
            }

            var viewModel = new ChatGalleryViewModel(ViewModel.ProtoService, ViewModel.Aggregator, message.ChatId, 0, message, true);
            await GalleryView.GetForCurrentView().ShowAsync(viewModel, () => element);
        }

        private void UpdateSelectionBar()
        {
            var selecting = ViewModel.SelectionMode != ListViewSelectionMode.None;
            ManagePanel.Visibility = selecting ? Visibility.Visible : Visibility.Collapsed;
            Header.IsItemClickEnabled = !selecting;
            ViewModel.MessagesForwardCommand.RaiseCanExecuteChanged();
            ViewModel.MessagesDeleteCommand.RaiseCanExecuteChanged();
        }

        private void Manage_Click(object sender, RoutedEventArgs e)
        {
            if (ViewModel.SelectionMode == ListViewSelectionMode.None)
            {
                ViewModel.SelectionMode = ListViewSelectionMode.Multiple;
            }
            else
            {
                ViewModel.SelectionMode = ListViewSelectionMode.None;
            }
        }

        private void List_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            var list = (ListViewBase)sender;

            // Month headers are list items too, but must never be part of a selection.
            foreach (var header in e.AddedItems.OfType<Message>().Where(x => x.Content is MessageHeaderDate).ToList())
            {
                list.SelectedItems.Remove(header);
            }

            if (ViewModel.SelectionMode == ListViewSelectionMode.Multiple)
            {
                ViewModel.SelectedItems = new List<Message>(list.SelectedItems.Cast<Message>().Where(x => !(x.Content is MessageHeaderDate)));
            }
        }

        #region Context menu

        private void Message_ContextRequested(UIElement sender, ContextRequestedEventArgs args)
        {
            var flyout = new MenuFlyout();

            var element = sender as FrameworkElement;
            var message = element.Tag as Message;
            if (message == null || message.Content is MessageHeaderDate)
            {
                args.Handled = true;
                return;
            }

            var selected = ViewModel.SelectedItems;
            if (selected.Count > 0)
            {
                if (selected.Contains(message))
                {
                    flyout.CreateFlyoutItem(ViewModel.MessagesForwardCommand, Strings.Additional.SelectionForward, new FontIcon { Glyph = Icons.Share });
                    flyout.CreateFlyoutItem(ViewModel.MessagesDeleteCommand, Strings.Additional.SelectionDelete, new FontIcon { Glyph = Icons.Delete });
                    flyout.CreateFlyoutItem(ViewModel.MessagesUnselectCommand, Strings.Additional.SelectionClear);
                }
                else
                {
                    flyout.CreateFlyoutItem(MessageSelect_Loaded, ViewModel.MessageSelectCommand, message, Strings.Additional.Select, new FontIcon { Glyph = Icons.Select });
                }
            }
            else
            {

                flyout.CreateFlyoutItem(MessageView_Loaded, ViewModel.MessageViewCommand, message, Strings.Resources.ShowInChat, new FontIcon { Glyph = Icons.Message });
                flyout.CreateFlyoutItem(MessageDelete_Loaded, ViewModel.MessageDeleteCommand, message, Strings.Resources.Delete, new FontIcon { Glyph = Icons.Delete });
                flyout.CreateFlyoutItem(MessageForward_Loaded, ViewModel.MessageForwardCommand, message, Strings.Resources.Forward, new FontIcon { Glyph = Icons.Forward });
                flyout.CreateFlyoutItem(MessageSelect_Loaded, ViewModel.MessageSelectCommand, message, Strings.Additional.Select, new FontIcon { Glyph = Icons.Select });
                flyout.CreateFlyoutItem(MessageSave_Loaded, ViewModel.MessageSaveCommand, message, Strings.Additional.SaveAs, new FontIcon { Glyph = Icons.SaveAs });
            }
            
            args.ShowAt(flyout, element);
        }

        private bool MessageView_Loaded(Message message)
        {
            return true;
        }

        private bool MessageSave_Loaded(Message message)
        {
            return true;
        }

        private bool MessageDelete_Loaded(Message message)
        {
            return ModernTdlibCompatibility.GetMessageCanBeDeletedOnlyForSelf(ViewModel.ProtoService, message)
                || ModernTdlibCompatibility.GetMessageCanBeDeletedForAllUsers(ViewModel.ProtoService, message);
        }

        private bool MessageForward_Loaded(Message message)
        {
            return ModernTdlibCompatibility.GetMessageCanBeForwarded(ViewModel.ProtoService, message);
        }

        private bool MessageSelect_Loaded(Message message)
        {
            return ViewModel.SelectionMode == ListViewSelectionMode.None;
        }

        #endregion

        private void OnChoosingItemContainer(ListViewBase sender, ChoosingItemContainerEventArgs args)
        {
            var isHeader = args.Item is Message item && item.Content is MessageHeaderDate;
            var style = isHeader
                ? (Style)Resources[sender is ListView ? "HeaderListViewItemStyle" : "HeaderGridViewItemStyle"]
                : sender.ItemContainerStyle;

            // Headers and media need different containers, so don't reuse one across kinds.
            if (args.ItemContainer == null || args.ItemContainer.Style != style)
            {
                if (sender is ListView)
                {
                    args.ItemContainer = new AccessibleChatListViewItem(ViewModel.ProtoService);
                }
                else
                {
                    args.ItemContainer = new ChatGridViewItem(ViewModel.ProtoService);
                }

                args.ItemContainer.Style = style;

                if (!isHeader)
                {
                    args.ItemContainer.ContextRequested += Message_ContextRequested;
                }
            }

            args.ItemContainer.ContentTemplate = sender.ItemTemplateSelector.SelectTemplate(args.Item, args.ItemContainer);
            args.IsContainerPrepared = true;
        }

        private void OnContainerContentChanging(ListViewBase sender, ContainerContentChangingEventArgs args)
        {
            var container = args.ItemContainer;
            if (container == null) return;
            if (args.InRecycleQueue)
            {
                container.Tag = null;
                if (container.ContentTemplateRoot is SimpleHyperlinkButton recycled)
                {
                    recycled.Tag = null;
                    if (recycled.Content is Image image) image.Source = null;
                    else if (recycled.Content is Grid layout && layout.Children.Count > 0 &&
                        layout.Children[0] is Image preview) preview.Source = null;
                }
                return;
            }

            // A deferred phase must never paint a tile reassigned during a fast scroll.
            if (args.Phase == 0) container.Tag = args.Item;
            else if (!ReferenceEquals(container.Tag, args.Item)) return;

            var message = args.Item as Message;
            if (message == null)
            {
                return;
            }

            if (args.ItemContainer.ContentTemplateRoot is SimpleHyperlinkButton hyperlink)
            {
                if (message.Content is MessagePhoto photoMessage && hyperlink.Content is Image photo)
                {
                    if (args.Phase == 0)
                    {
                        photo.Source = null;
                        args.RegisterUpdateCallback(OnContainerContentChanging);
                    }
                    else
                    {
                        var small = photoMessage.Photo.GetSmall();
                        photo.Source = small == null ? null : GetGridThumbnail(small.Photo, small.Width, small.Height);
                    }
                }
                else if (message.Content is MessageVideo videoMessage && hyperlink.Content is Grid grid)
                {
                    var thumbnail = grid.Children[0] as Image;
                    var panel = grid.Children[1] as Grid;
                    if (args.Phase == 0)
                    {
                        thumbnail.Source = null;
                        (panel.Children[1] as TextBlock).Text = videoMessage.Video.GetDuration();
                        args.RegisterUpdateCallback(OnContainerContentChanging);
                    }
                    else
                    {
                        var image = videoMessage.Video.Thumbnail;
                        thumbnail.Source = image == null ? null : GetGridThumbnail(image.File, image.Width, image.Height);
                    }
                }
                else if (message.Content is MessageAnimation animation && hyperlink.Content is Grid animationGrid
                    && animationGrid.Children[0] is Image animationImage)
                {
                    if (args.Phase == 0)
                    {
                        animationImage.Source = null;
                        args.RegisterUpdateCallback(OnContainerContentChanging);
                    }
                    else
                    {
                        var thumbnail = animation.Animation.Thumbnail;
                        animationImage.Source = thumbnail == null ? null : GetGridThumbnail(thumbnail.File, thumbnail.Width, thumbnail.Height);
                    }
                }
                args.Handled = true;
            }
            else if (args.ItemContainer.ContentTemplateRoot is SharedFileCell fileCell)
            {
                fileCell.UpdateMessage(ViewModel.ProtoService, ViewModel, message);
            }
            else if (args.ItemContainer.ContentTemplateRoot is SharedLinkCell linkCell)
            {
                linkCell.UpdateMessage(ViewModel.ProtoService, ViewModel.NavigationService, message);
            }
            else if (args.ItemContainer.ContentTemplateRoot is SharedAudioCell audioCell)
            {
                audioCell.UpdateMessage(ViewModel.PlaybackService, ViewModel.ProtoService, message);
            }
            else if (args.ItemContainer.ContentTemplateRoot is SharedVoiceCell voiceCell)
            {
                voiceCell.UpdateMessage(ViewModel.PlaybackService, ViewModel.ProtoService, message);
            }
            else if (message.Content is MessageHeaderDate && args.ItemContainer.ContentTemplateRoot is Border content && content.Child is TextBlock header)
            {
                header.Text = BindConvert.MonthGrouping(Utils.UnixTimestampToDateTime(message.Date));
            }

            if (args.ItemContainer.ContentTemplateRoot is FrameworkElement element)
            {
                element.Tag = message;
            }
        }

        private Windows.UI.Xaml.Media.ImageSource GetGridThumbnail(Telegram.Td.Api.File file, int width, int height)
        {
            const int maxSize = 128;
            return PlaceholderHelper.GetBitmap(ViewModel.ProtoService, file,
                width <= 0 && height <= 0 ? maxSize : width >= height ? Math.Min(maxSize, width) : 0,
                height > width ? Math.Min(maxSize, height) : 0);
        }

        public void UpdateFile(Telegram.Td.Api.File file)
        {
            var viewModel = ViewModel;
            if (viewModel == null)
            {
                return;
            }

            if (viewModel.Media != null && viewModel.Media.TryGetMessagesForFileId(file.Id, out IList<Message> messages))
            {
                foreach (var message in messages)
                {
                    message.UpdateFile(file);
                    if (file.Local?.IsDownloadingCompleted != true)
                    {
                        continue;
                    }

                    var container = ScrollingMedia.ContainerFromItem(message) as GridViewItem;
                    var content = container?.ContentTemplateRoot as HyperlinkButton;

                    if (content == null || !ReferenceEquals(container.Tag, message))
                    {
                        continue;
                    }

                    if (message.Content is MessagePhoto photo)
                    {
                        var small = photo.Photo.GetSmall();
                        if (small != null && small.Photo.Id == file.Id && file.Local.IsDownloadingCompleted)
                        {
                            var thumbnail = content.Content as Image;
                            thumbnail.Source = GetGridThumbnail(small.Photo, small.Width, small.Height);
                        }
                    }
                    else if (message.Content is MessageVideo video)
                    {
                        var thumb = video.Video.Thumbnail;
                        if (thumb != null && thumb.File.Id == file.Id && file.Local.IsDownloadingCompleted)
                        {
                            var grid = content.Content as Grid;
                            var thumbnail = grid.Children[0] as Image;
                            thumbnail.Source = GetGridThumbnail(thumb.File, thumb.Width, thumb.Height);
                        }
                    }
                }

                if (file.Local.IsDownloadingCompleted && file.Remote.IsUploadingCompleted)
                {
                    messages.Clear();
                }
            }

            if (viewModel.Files != null && viewModel.Files.TryGetMessagesForFileId(file.Id, out messages))
            {
                foreach (var message in messages)
                {
                    message.UpdateFile(file);

                    var container = ScrollingFiles.ContainerFromItem(message) as ListViewItem;
                    var content = container?.ContentTemplateRoot as SharedFileCell;

                    if (content == null)
                    {
                        continue;
                    }

                    content.UpdateFile(message, file);
                }
            }

            if (viewModel.Music != null && viewModel.Music.TryGetMessagesForFileId(file.Id, out messages))
            {
                foreach (var message in messages)
                {
                    message.UpdateFile(file);

                    var container = ScrollingMusic.ContainerFromItem(message) as ListViewItem;
                    var content = container?.ContentTemplateRoot as SharedAudioCell;

                    if (content == null)
                    {
                        continue;
                    }

                    content.UpdateFile(message, file);
                }
            }

            if (viewModel.Voice != null && viewModel.Voice.TryGetMessagesForFileId(file.Id, out messages))
            {
                foreach (var message in messages)
                {
                    message.UpdateFile(file);

                    var container = ScrollingVoice.ContainerFromItem(message) as ListViewItem;
                    var content = container?.ContentTemplateRoot as SharedVoiceCell;

                    if (content == null)
                    {
                        continue;
                    }

                    content.UpdateFile(message, file);
                }
            }

            if (viewModel.Animations != null && viewModel.Animations.TryGetMessagesForFileId(file.Id, out messages))
            {
                foreach (var message in messages)
                {
                    message.UpdateFile(file);

                    if (message.Content is MessageAnimation animation
                        && animation.Animation.Thumbnail is Thumbnail thumbnail
                        && thumbnail.File.Id == file.Id && file.Local.IsDownloadingCompleted
                        && ScrollingAnimations.ContainerFromItem(message) is GridViewItem item
                        && item.ContentTemplateRoot is SimpleHyperlinkButton button
                        && button.Content is Grid grid && grid.Children[0] is Image image)
                    {
                        image.Source = GetGridThumbnail(thumbnail.File, thumbnail.Width, thumbnail.Height);
                    }
                }

                if (file.Local.IsDownloadingCompleted && file.Remote.IsUploadingCompleted)
                {
                    messages.Clear();
                }
            }
        }

        private void Header_ItemClick(object sender, ItemClickEventArgs e)
        {
            if (e.ClickedItem is ChatSharedMediaTab tab)
            {
                SelectSection(_tabs.IndexOf(tab));
            }
        }

        private async void RetryMedia_Click(object sender, RoutedEventArgs e)
        {
            if (((FrameworkElement)sender).DataContext is MediaCollection media)
            {
                await media.RetryAsync();
            }
        }

    }

    public class ChatSharedMediaTab : INotifyPropertyChanged
    {
        private string _subtitle;

        public string Title { get; set; }
        public SearchMessagesFilter Filter { get; set; }
        public ListViewBase List { get; set; }
        public UIElement Section { get; set; }

        public string Subtitle
        {
            get => _subtitle;
            set
            {
                if (_subtitle != value)
                {
                    _subtitle = value;
                    PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Subtitle)));
                }
            }
        }

        public event PropertyChangedEventHandler PropertyChanged;
    }

    public interface IProfileTab
    {
        int Index { get; }
        string Text { get; }

        ListViewBase GetSelector();
        ScrollViewer GetScrollViewer();

        void Update(bool embedded, bool locked);
    }
}
