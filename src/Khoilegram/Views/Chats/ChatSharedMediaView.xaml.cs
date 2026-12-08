using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Linq;
using System.Numerics;
using System.Reactive.Linq;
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

            InitializeSearch(SearchFiles, () => new SearchMessagesFilterDocument());
            InitializeSearch(SearchLinks, () => new SearchMessagesFilterUrl());
            InitializeSearch(SearchMusic, () => new SearchMessagesFilterAudio());
            InitializeSearch(SearchVoice, () => new SearchMessagesFilterVoiceNote());

            _tabs = new ObservableCollection<ChatSharedMediaTab>
            {
                new ChatSharedMediaTab { Title = Strings.Resources.SharedMediaTab2, Filter = new SearchMessagesFilterPhotoAndVideo(), List = ScrollingMedia },
                new ChatSharedMediaTab { Title = Strings.Resources.SharedFilesTab2, Filter = new SearchMessagesFilterDocument(), List = ScrollingFiles },
                new ChatSharedMediaTab { Title = Strings.Resources.SharedLinksTab2, Filter = new SearchMessagesFilterUrl(), List = ScrollingLinks },
                new ChatSharedMediaTab { Title = Strings.Resources.SharedMusicTab2, Filter = new SearchMessagesFilterAudio(), List = ScrollingMusic },
                new ChatSharedMediaTab { Title = Strings.Resources.SharedVoiceTab2, Filter = new SearchMessagesFilterVoiceNote(), List = ScrollingVoice },
                new ChatSharedMediaTab { Title = Strings.Resources.SharedGIFsTab2, Filter = new SearchMessagesFilterAnimation(), List = ScrollingAnimations },
            };

            Header.ItemsSource = _tabs;
            Header.SelectedIndex = 0;
        }

        public void OnNavigatedTo(NavigationEventArgs e)
        {
            ViewModel.PropertyChanged += OnPropertyChanged;
            ViewModel.MediaCountChanged += OnMediaCountChanged;
            EnsureSelectedMedia(ViewModel.Chat);
        }

        public void OnNavigatedFrom(NavigationEventArgs e)
        {
            ViewModel.PropertyChanged -= OnPropertyChanged;
            ViewModel.MediaCountChanged -= OnMediaCountChanged;
        }

        private long _countChatId;

        private ChatSharedMediaTab SelectedMediaTab
        {
            get
            {
                var index = ScrollingHost.SelectedIndex;
                return index >= 0 && index < _tabs.Count ? _tabs[index] : null;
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
            ScrollingHost.SelectedIndex = _tab?.Index == 0 ? 1 : 0;
        }

        public void SelectProfileTab()
        {
            if (_tab != null)
            {
                ScrollingHost.SelectedIndex = _tab.Index;
            }
        }

        private readonly ObservableCollection<ChatSharedMediaTab> _tabs;

        private bool _isLocked = false;

        private bool _isEmbedded;
        public bool IsEmbedded
        {
            get => _isEmbedded;
            set
            {
                Update(value, _isLocked);
            }
        }

        private IProfileTab _tab;
        public IProfileTab Tab
        {
            get => _tab;
            set
            {
                if (_tab != null && _tab is UserControl prev)
                {
                    DetachScrollViewer(_tab.GetScrollViewer());
                    prev.Loaded -= Tab_Loaded;
                    prev.Unloaded -= Tab_Unloaded;

                    _tabs.RemoveAt(_tab.Index);
                    ScrollingHost.Items.RemoveAt(_tab.Index);
                }

                _tab = value;

                if (value != null && value is UserControl next)
                {
                    next.Loaded += Tab_Loaded;
                    next.Unloaded += Tab_Unloaded;

                    var pivotItem = new PivotItem
                    {
                        Header = value.Text,
                        Content = next
                    };

                    var tab = new ChatSharedMediaTab {Title = value.Text};
                    switch (value)
                    {
                        case Users.UserCommonChatsView uccv:
                            tab.Subtitle = uccv.GroupInCommonCount.ToString();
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
                    ScrollingHost.Items.Insert(value.Index, pivotItem);
                }
            }
        }

        private void Update(bool embedded, bool locked)
        {
            _tab?.Update(embedded, locked);

            _isEmbedded = embedded;
            _isLocked = locked;

            var previous = (float)HeaderPage.ActualWidth;
            var size = embedded ? 640 : (float)ActualWidth;

            //Header.IsBackEnabled = !embedded;
            //Header.IsBackButtonVisible = embedded ? Microsoft.UI.Xaml.Controls.NavigationViewBackButtonVisible.Collapsed : Microsoft.UI.Xaml.Controls.NavigationViewBackButtonVisible.Visible;
            Header.Height = embedded ? 40 : 48;
            HeaderPage.Height = embedded ? 40 : 48;
            HeaderPage.BackVisibility = embedded ? Visibility.Collapsed : Visibility.Visible;
            HeaderPanel.CornerRadius = new CornerRadius(embedded ? 8 : 0, embedded ? 8 : 0, 0, 0);
            HeaderPanel.MaxWidth = embedded ? 640 : double.PositiveInfinity;
            HeaderPanel.Margin = new Thickness(embedded ? 12 : 0, 0, embedded ? 12 : 0, 0);

            HeaderMedia.Padding = HeaderAnimations.Padding = new Thickness(0, embedded ? 12 : 8, 0, 0);
            HeaderFiles.Padding = HeaderLinks.Padding = HeaderMusic.Padding = HeaderVoice.Padding = new Thickness(0, embedded ? 12 : 16, 0, 8);
            HeaderFiles.Radius = HeaderLinks.Radius = HeaderMusic.Radius = HeaderVoice.Radius = new CornerRadius(embedded ? 0 : 8, embedded ? 0 : 8, 8, 8);
        }

        public ScrollViewer GetScrollViewer()
        {
            var list = SelectedMediaTab?.List;
            return list == null ? _tab?.GetScrollViewer() : list.GetScrollViewer();
        }

        public void SetScrollMode(bool enable)
        {
            Update(_isEmbedded, enable);
            foreach (var scrollViewer in GetScrollViewers())
            {
                ApplyScrollMode(scrollViewer);
            }
        }

        private void ApplyScrollMode(ScrollViewer scrollViewer)
        {
            scrollViewer.VerticalScrollMode = _isLocked ? ScrollMode.Auto : ScrollMode.Disabled;
            scrollViewer.VerticalScrollBarVisibility = _isLocked ? ScrollBarVisibility.Auto : ScrollBarVisibility.Hidden;
        }

        private IEnumerable<ScrollViewer> GetScrollViewers()
        {
            foreach (var tab in _tabs)
            {
                var viewer = tab.List?.GetScrollViewer();
                if (viewer != null)
                {
                    yield return viewer;
                }
            }

            var profileViewer = _tab?.GetScrollViewer();
            if (profileViewer != null)
            {
                yield return profileViewer;
            }
        }

        public event EventHandler<ScrollViewerViewChangedEventArgs> ViewChanged;

        private void InitializeSearch(TextBox field, Func<SearchMessagesFilter> filter)
        {
            var observable = Observable.FromEventPattern<TextChangedEventArgs>(field, "TextChanged");
            var throttled = observable.Throttle(TimeSpan.FromMilliseconds(Constants.TypingTimeout)).ObserveOnDispatcher().Subscribe(x =>
            {
                ViewModel?.Find(filter(), field.Text);
            });
        }

        private void OnPropertyChanged(object sender, PropertyChangedEventArgs e)
        {
            if (e.PropertyName == nameof(ChatSharedMediaViewModel.Chat))
            {
                EnsureSelectedMedia(ViewModel.Chat);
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

        private void List_SelectionModeChanged(DependencyObject sender, DependencyProperty dp)
        {
            //ScrollingMedia.IsItemClickEnabled = ViewModel.SelectionMode == ListViewSelectionMode.None;
            //ScrollingFiles.IsItemClickEnabled = ViewModel.SelectionMode == ListViewSelectionMode.None;
            //ScrollingLinks.IsItemClickEnabled = ViewModel.SelectionMode == ListViewSelectionMode.None;
            //ScrollingMusic.IsItemClickEnabled = ViewModel.SelectionMode == ListViewSelectionMode.None;

            if (ViewModel.SelectionMode == ListViewSelectionMode.None)
            {
                ManagePanel.Visibility = Visibility.Collapsed;
                //InfoPanel.Visibility = Visibility.Visible;
            }
            else
            {
                ManagePanel.Visibility = Visibility.Visible;
                //InfoPanel.Visibility = Visibility.Collapsed;
            }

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

        private bool ConvertSelectionMode(ListViewSelectionMode mode)
        {
            List_SelectionModeChanged(null, null);
            return mode == ListViewSelectionMode.None ? false : true;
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
            if (args.InRecycleQueue)
            {
                return;
            }

            args.ItemContainer.Tag = args.Item;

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
                width >= height ? Math.Min(maxSize, width) : 0,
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

                    var container = ScrollingMedia.ContainerFromItem(message) as GridViewItem;
                    var content = container?.ContentTemplateRoot as HyperlinkButton;

                    if (content == null)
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
                ScrollingHost.SelectedIndex = _tabs.IndexOf(tab);
            }
        }

        private async void RetryMedia_Click(object sender, RoutedEventArgs e)
        {
            if (((FrameworkElement)sender).DataContext is MediaCollection media)
            {
                await media.RetryAsync();
            }
        }

        private void ScrollingHost_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            var index = ScrollingHost.SelectedIndex;
            if (_tabs != null && index >= 0 && index < _tabs.Count)
            {
                Header.SelectedItem = _tabs[index];
                Header.ScrollIntoView(_tabs[index]);
                EnsureSelectedMedia(ViewModel?.Chat);
            }
        }

        private void Scrolling_Loaded(object sender, RoutedEventArgs e)
        {
            AttachScrollViewer(((ListViewBase)sender).GetScrollViewer());
        }

        private void Scrolling_Unloaded(object sender, RoutedEventArgs e)
        {
            DetachScrollViewer(((ListViewBase)sender).GetScrollViewer());
        }

        private void Tab_Loaded(object sender, RoutedEventArgs e)
        {
            var tab = (IProfileTab)sender;
            tab.Update(_isEmbedded, _isLocked);
            AttachScrollViewer(tab.GetScrollViewer());
        }

        private void Tab_Unloaded(object sender, RoutedEventArgs e)
        {
            DetachScrollViewer(((IProfileTab)sender).GetScrollViewer());
        }

        private void AttachScrollViewer(ScrollViewer scrollViewer)
        {
            if (!_isEmbedded || scrollViewer == null)
            {
                return;
            }

            ApplyScrollMode(scrollViewer);
            scrollViewer.ViewChanged -= ScrollViewer_ViewChanged;
            scrollViewer.ViewChanged += ScrollViewer_ViewChanged;
        }

        private void DetachScrollViewer(ScrollViewer scrollViewer)
        {
            if (scrollViewer != null)
            {
                scrollViewer.ViewChanged -= ScrollViewer_ViewChanged;
            }
        }

        private void ScrollViewer_ViewChanged(object sender, ScrollViewerViewChangedEventArgs e)
        {
            if (_isLocked && ReferenceEquals(sender, GetScrollViewer()))
            {
                ViewChanged?.Invoke(sender, e);
            }
        }
    }

    public class ChatSharedMediaTab : INotifyPropertyChanged
    {
        private string _subtitle;

        public string Title { get; set; }
        public SearchMessagesFilter Filter { get; set; }
        public ListViewBase List { get; set; }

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
