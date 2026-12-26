using System;
using System.Collections.Generic;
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
using Khoilegram.Converters;
using Khoilegram.Navigation;
using Khoilegram.Navigation.Services;
using Khoilegram.Services;
using Khoilegram.Services.Updates;
using Khoilegram.ViewModels;
using Khoilegram.ViewModels.Delegates;
using Khoilegram.Views.BasicGroups;
using Khoilegram.Views.Channels;
using Khoilegram.Views.Host;
using Khoilegram.Views.Popups;
using Khoilegram.Views.Settings;
using Khoilegram.Views.Supergroups;
using Khoilegram.Views.Users;
using Windows.ApplicationModel.Core;
using Windows.ApplicationModel.DataTransfer;
using Windows.Foundation;
using Windows.Foundation.Metadata;
using Windows.UI;
using Windows.UI.Composition;
using Windows.UI.Core;
using Windows.UI.ViewManagement;
using Windows.UI.Xaml;
using Windows.UI.Xaml.Automation.Peers;
using Windows.UI.Xaml.Automation.Provider;
using Windows.UI.Xaml.Controls;
using Windows.UI.Xaml.Controls.Primitives;
using Windows.UI.Xaml.Data;
using Windows.UI.Xaml.Documents;
using Windows.UI.Xaml.Hosting;
using Windows.UI.Xaml.Input;
using Windows.UI.Xaml.Media;
using Windows.UI.Xaml.Navigation;

namespace Khoilegram.Views
{
    public sealed partial class MainPage : Page,
        IRootContentPage,
        INavigatingPage,
        IChatsDelegate,
        IHandle<UpdateChatPosition>,
        IHandle<UpdateChatIsMarkedAsUnread>,
        IHandle<UpdateChatReadInbox>,
        IHandle<UpdateChatReadOutbox>,
        IHandle<UpdateChatUnreadMentionCount>,
        IHandle<UpdateChatTitle>,
        IHandle<UpdateChatPhoto>,
        IHandle<UpdateChatAction>,
        IHandle<UpdateUserStatus>,
        IHandle<UpdateMessageMentionRead>,
        IHandle<UpdateUnreadChatCount>,
        //IHandle<UpdateMessageContent>,
        IHandle<UpdateSecretChat>,
        IHandle<UpdateChatFilters>,
        IHandle<UpdateChatNotificationSettings>,
        IHandle<UpdatePasscodeLock>,
        IHandle<UpdateFile>,
        IHandle<UpdateConnectionState>,
        IHandle<UpdateOption>,
        IHandle<UpdateCallDialog>,
        IHandle<UpdateChatListLayout>,
        IHandle<UpdateChatFiltersLayout>,
        IHandle<UpdateConfetti>
    {
        public MainViewModel ViewModel => DataContext as MainViewModel;
        public RootPage Root { get; set; }
        public SettingsService CurrentSettingsService { get { return SettingsService.Current; } }

        private readonly ICacheService _cacheService;

        private bool _unloaded;
        private bool _compactLandscapeChrome;
        private bool _useTransparentTabBars;

        private void OnPageSizeChanged(object sender, SizeChangedEventArgs e)
        {
            var compact = e.NewSize.Height > 0 && e.NewSize.Width > e.NewSize.Height;
            if (compact == _compactLandscapeChrome || PrimaryNavigation == null)
            {
                return;
            }

            _compactLandscapeChrome = compact;
            ApplyChatListHeadingSize();
            ApplyTabBarSize();
        }

        public MainPage()
        {
#if MODERN_TDLIB
            // .NET Native inlines aggressively, so the captured stack names only this
            // constructor. Step through it so the failing statement is identified, and
            // report which x:Name fields are null, since an element that is not realized
            // by InitializeComponent leaves its generated field null.
            Logs.PushDiagnostics.Write("main.construct", "step=initialize_component");
#endif
            InitializeComponent();
#if MODERN_TDLIB
            Logs.PushDiagnostics.Write("main.construct", "step=elements"
                + $";settingsView={Null(SettingsView)}"
                + $";chatsList={Null(ChatsList)}"
                + $";pageHeader={Null(PageHeader)}"
                + $";archivedPanel={Null(ArchivedChatsPanel)}"
                + $";archivedCompact={Null(ArchivedChatsCompactPanel)}"
                + $";archivedChats={Null(ArchivedChats)}"
                + $";masterDetail={Null(MasterDetail)}"
                + $";settingsFlyout={Null(SettingsFlyout)}"
                + $";titleBar={Null(TitleBarrr)}"
                + $";stateLabel={Null(StateLabel)}");

            Logs.PushDiagnostics.Write("main.construct", "step=resolve_viewmodel");
            Logs.PushDiagnostics.Write("main.di.preflight", TLContainer.Current.DescribeMainViewModelRegistrations());
#endif
            DataContext = TLContainer.Current.Resolve<MainViewModel>();

#if MODERN_TDLIB
            // TLContainer.Resolve returns default(T) rather than throwing when no container
            // is registered for the active session, so every member access below would fail
            // as a bare NullReferenceException with no indication of the cause.
            if (ViewModel == null)
            {
                Logs.PushDiagnostics.Write("main.construct", $"result=error;reason=viewmodel_unresolved;dataContext={Null(DataContext)}");
                throw new InvalidOperationException("MainViewModel could not be resolved for the active session.");
            }

            Logs.PushDiagnostics.Write("main.construct", "step=cache_service");
#endif

            _cacheService = ViewModel.CacheService;

#if MODERN_TDLIB
            Logs.PushDiagnostics.Write("main.construct", "step=chats_delegate");
#endif
            ViewModel.Chats.Delegate = this;
            ViewModel.Chats.SelectedItems.CollectionChanged += SelectedItems_CollectionChanged;
            ViewModel.ArchivedChats.Delegate = this;
            ViewModel.ArchivedChats.SelectedItems.CollectionChanged += SelectedItems_CollectionChanged;

            NavigationCacheMode = NavigationCacheMode.Enabled;

#if MODERN_TDLIB
            Logs.PushDiagnostics.Write("main.construct", "step=title_bar");
#endif
            InitializeTitleBar();
#if MODERN_TDLIB
            Logs.PushDiagnostics.Write("main.construct", "step=localization");
#endif
            InitializeLocalization();
#if MODERN_TDLIB
            Logs.PushDiagnostics.Write("main.construct", "step=lock");
#endif
            InitializeLock();

#if MODERN_TDLIB
            Logs.PushDiagnostics.Write("main.construct", "step=connection_state");
#endif
            var update = new UpdateConnectionState(ViewModel.CacheService.GetConnectionState());
            if (update.State != null)
            {
                Handle(update);
                ViewModel.Aggregator.Publish(update);
            }

            //InputPane.GetForCurrentView().Showing += (s, args) => args.EnsuredFocusedElementInView = true;
#if CLOUDUPDATES
            var updateShadow = DropShadowEx.Attach(UpdateShadow, 20, 0.25f);
            updateShadow.RelativeSizeAdjustment = Vector2.One;
#endif
#if MODERN_TDLIB
            Logs.PushDiagnostics.Write("main.construct", "step=flyout_placement");
#endif
            if (ApiInfo.CanUseNewFlyoutPlacementMode)
            {
                SettingsFlyout.Placement = FlyoutPlacementMode.BottomEdgeAlignedRight;
            }

#if MODERN_TDLIB
            Logs.PushDiagnostics.Write("main.construct", "step=chats_list_callback");
#endif
            ChatsList.RegisterPropertyChangedCallback(ChatsListView.SelectionMode2Property, List_SelectionModeChanged);

#if MODERN_TDLIB
            Logs.PushDiagnostics.Write("main.construct", "step=page_header_visual");

            // A failed cosmetic header clip should not prevent opening the chat list.
            try
            {
                var header = ElementCompositionPreview.GetElementVisual(PageHeader);
                header.Clip = header.Compositor.CreateInsetClip();
            }
            catch (Exception ex)
            {
                Logs.PushDiagnostics.WriteException("main.construct.page_header_visual", ex);
            }
#else
            var header = ElementCompositionPreview.GetElementVisual(PageHeader);
            header.Clip = header.Compositor.CreateInsetClip();
#endif

#if MODERN_TDLIB
            Logs.PushDiagnostics.Write("main.construct", "step=archived_panels");
#endif
            var show = !((TLViewModelBase)ViewModel).Settings.CollapseArchivedChats;

            ArchivedChatsPanel.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
            ArchivedChatsCompactPanel.Visibility = show ? Visibility.Collapsed : Visibility.Visible;
#if MODERN_TDLIB
            Logs.PushDiagnostics.Write("main.construct", "result=ok");
#endif
        }

#if MODERN_TDLIB
        private static string Null(object value)
        {
            return value == null ? "null" : "ok";
        }
#endif

        public void Dispose()
        {
            try
            {
                Bindings.StopTracking();

                var viewModel = ViewModel;
                if (viewModel != null)
                {
                    viewModel.Settings.Delegate = null;
                    viewModel.Chats.Delegate = null;
                    viewModel.Chats.SelectedItems.CollectionChanged -= SelectedItems_CollectionChanged;
                    viewModel.ArchivedChats.Delegate = null;
                    viewModel.ArchivedChats.SelectedItems.CollectionChanged -= SelectedItems_CollectionChanged;

                    viewModel.Aggregator.Unsubscribe(this);
                    viewModel.Dispose();
                }

                MasterDetail.NavigationService.FrameFacade.Navigating -= OnNavigating;
                MasterDetail.NavigationService.FrameFacade.Navigated -= OnNavigated;

                MasterDetail.Dispose();
                SettingsView?.Dispose();
            }
            catch { }
        }

        private void InitializeTitleBar()
        {
            var sender = CoreApplication.GetCurrentView().TitleBar;

            TitleBarrr.Visibility = sender.IsVisible ? Visibility.Visible : Visibility.Collapsed;
            TitleBarrr.Height = sender.Height;
            TitleBarrr.ColumnDefinitions[0].Width = new GridLength(Math.Max(sender.SystemOverlayLeftInset, 6), GridUnitType.Pixel);
            TitleBarrr.ColumnDefinitions[2].Width = new GridLength(Math.Max(sender.SystemOverlayRightInset, 6), GridUnitType.Pixel);

            StateLabel.FlowDirection = sender.SystemOverlayLeftInset > 0 ? FlowDirection.RightToLeft : FlowDirection.LeftToRight;

            sender.IsVisibleChanged += CoreTitleBar_LayoutMetricsChanged;
            sender.LayoutMetricsChanged += CoreTitleBar_LayoutMetricsChanged;
        }

        private void CoreTitleBar_LayoutMetricsChanged(CoreApplicationViewTitleBar sender, object args)
        {
            TitleBarrr.Visibility = sender.IsVisible ? Visibility.Visible : Visibility.Collapsed;
            TitleBarrr.Height = sender.Height;
            TitleBarrr.ColumnDefinitions[0].Width = new GridLength(Math.Max(sender.SystemOverlayLeftInset, 6), GridUnitType.Pixel);
            TitleBarrr.ColumnDefinitions[2].Width = new GridLength(Math.Max(sender.SystemOverlayRightInset, 6), GridUnitType.Pixel);

            StateLabel.FlowDirection = sender.SystemOverlayLeftInset > 0 ? FlowDirection.RightToLeft : FlowDirection.LeftToRight;
        }

        private void InitializeLocalization()
        {
            TabChats.Header = Strings.Additional.Chats;
        }

        private void InitializeLock()
        {
            Lock.Visibility = ViewModel.Passcode.IsEnabled ? Visibility.Visible : Visibility.Collapsed;
            Lock.IsChecked = ViewModel.Passcode.IsLocked;
        }

#region Handle

        public void UpdateChatLastMessage(Chat chat)
        {
            Handle(chat.Id, (chatView, updateChat) =>
            {
                chatView.UpdateChatReadInbox(updateChat);
                chatView.UpdateChatLastMessage(updateChat);
            });
        }

        public void Handle(UpdateChatPosition update)
        {
            if (update.Position.List is ChatListArchive)
            {
                this.BeginOnUIThread(() => ArchivedChats.UpdateChatList(ViewModel.ProtoService, ViewModel.Chats, new ChatListArchive()));
            }
        }

        public void Handle(UpdateChatIsMarkedAsUnread update)
        {
            Handle(update.ChatId, (chatView, chat) => chatView.UpdateChatReadInbox(chat));
        }

        public void Handle(UpdateChatReadInbox update)
        {
            Handle(update.ChatId, (chatView, chat) => chatView.UpdateChatReadInbox(chat));
        }

        public void Handle(UpdateChatReadOutbox update)
        {
            Handle(update.ChatId, (chatView, chat) => chatView.UpdateChatReadOutbox(chat));
        }

        public void Handle(UpdateChatUnreadMentionCount update)
        {
            Handle(update.ChatId, (chatView, chat) => chatView.UpdateChatUnreadMentionCount(chat));
        }

        public void Handle(UpdateChatTitle update)
        {
            Handle(update.ChatId, (chatView, chat) => chatView.UpdateChatTitle(chat));
        }

        public void Handle(UpdateChatPhoto update)
        {
            Handle(update.ChatId, (chatView, chat) => chatView.UpdateChatPhoto(chat));
        }

        public void Handle(UpdateChatAction update)
        {
            Handle(update.ChatId, (chatView, chat) => chatView.UpdateChatActions(chat, ViewModel.ProtoService.GetChatActions(chat.Id)));
        }

        public void Handle(UpdateUserStatus update)
        {
            if (_cacheService.TryGetChatFromUser(update.UserId, out Chat result))
            {
                var user = _cacheService.GetUser(update.UserId);
                if (user != null && user.Type is UserTypeRegular && user.Id != _cacheService.Options.MyId && user.Id != 777000)
                {
                    Handle(result.Id, (chatView, chat) => chatView.UpdateUserStatus(chat, update.Status));
                }
            }
        }

        public void Handle(UpdateMessageMentionRead update)
        {
            Handle(update.ChatId, (chatView, chat) => chatView.UpdateChatUnreadMentionCount(chat));
        }

        public void Handle(UpdateMessageContent update)
        {
            Handle(update.ChatId, update.MessageId, chat => chat.LastMessage.Content = update.NewContent, (chatView, chat) => chatView.UpdateChatLastMessage(chat));
        }

        public void Handle(UpdateSecretChat update)
        {
            if (_cacheService.TryGetChatFromSecret(update.SecretChat.Id, out Chat result))
            {
                Handle(result.Id, (chatView, chat) => chatView.UpdateChatLastMessage(chat));
            }
        }

        public void Handle(UpdateChatNotificationSettings update)
        {
            Handle(update.ChatId, (chatView, chat) => chatView.UpdateNotificationSettings(chat));
        }

        public void Handle(UpdateUnreadChatCount update)
        {
            if (update.ChatList is ChatListArchive)
            {
                this.BeginOnUIThread(() => ArchivedChats.UpdateChatList(ViewModel.ProtoService, ViewModel.Chats, update.ChatList));
            }
        }

        private void Handle(long chatId, long messageId, Action<Chat> update, Action<ChatCell, Chat> action)
        {
            var chat = _cacheService.GetChat(chatId);
            if (chat.LastMessage == null || chat.LastMessage.Id != messageId)
            {
                return;
            }

            update(chat);

            this.BeginOnUIThread(() =>
            {
                var chatList = GetChatListForChat(chat);
                if (chatList == null)
                {
                    return;
                }

                var container = chatList.ContainerFromItem(chat) as ListViewItem;
                if (container == null)
                {
                    return;
                }

                var chatView = container.ContentTemplateRoot as ChatCell;
                if (chatView != null)
                {
                    action(chatView, chat);
                }
            });
        }

        private void Handle(long chatId, Action<ChatCell, Chat> action)
        {
            var chat = _cacheService.GetChat(chatId);
            //if (chat.Positions.Any(x => x.List is ChatListArchive))
            //{
            //    ArchivedChats.UpdateChatList(ViewModel.ProtoService, ViewModel.Chats, new ChatListArchive());
            //}

            this.BeginOnUIThread(() =>
            {
                var chatList = GetChatListForChat(chat);
                if (chatList == null)
                {
                    return;
                }

                var container = chatList.ContainerFromItem(chat) as ListViewItem;
                if (container == null)
                {
                    return;
                }

                var chatView = container.ContentTemplateRoot as ChatCell;
                if (chatView != null)
                {
                    action(chatView, chat);
                }
            });
        }

        public void Handle(UpdateChatFilters update)
        {
            this.BeginOnUIThread(() =>
            {
                ShowHideLeftTabs(ViewModel.Chats.Settings.IsLeftTabsEnabled && update.ChatFilters.Count > 0);
                ShowHideTopTabs(!ViewModel.Chats.Settings.IsLeftTabsEnabled && update.ChatFilters.Count > 0);
                ShowHideArchive(ViewModel.SelectedFilter == null || ViewModel.SelectedFilter.ChatList is ChatListMain);

                UpdateBackButtonVisibility();
                UpdatePrimaryChrome();
            });
        }

        public void Handle(UpdatePasscodeLock update)
        {
            this.BeginOnUIThread(() =>
            {
                Lock.Visibility = update.IsEnabled ? Visibility.Visible : Visibility.Collapsed;
                Lock.IsChecked = update.IsLocked;
            });
        }

        public void Handle(UpdateFile update)
        {
            this.BeginOnUIThread(() =>
            {
                for (int i = 0; i < ViewModel.Chats.Items.Count; i++)
                {
                    var chat = ViewModel.Chats.Items[i];
                    if (chat.UpdateFile(update.File))
                    {
                        var container = ChatsList.ContainerFromIndex(i) as ListViewItem;
                        if (container == null)
                        {
                            continue;
                        }

                        var chatView = container.ContentTemplateRoot as ChatCell;
                        if (chatView != null)
                        {
                            chatView.UpdateFile(chat, update.File);
                        }
                    }
                }

                for (int i = 0; i < ViewModel.Contacts.Items.Count; i++)
                {
                    var user = ViewModel.Contacts.Items[i];
                    if (user.UpdateFile(update.File))
                    {
                        var container = UsersListView.ContainerFromIndex(i) as ListViewItem;
                        if (container == null)
                        {
                            continue;
                        }

                        var content = container.ContentTemplateRoot as Grid;

                        var photo = content.Children[0] as ProfilePicture;
                        photo.Source = PlaceholderHelper.GetUser(null, user, 36);
                    }
                }

                SettingsView?.UpdateFile(update.File);
            });
        }

        public void Handle(UpdateConfetti update)
        {
            this.BeginOnUIThread(() =>
            {
                if (!SettingsService.Current.Appearance.ReduceEffects)
                {
                    FindName(nameof(Confetti));
                    Confetti.Start();
                }
            });
        }

        public void Handle(UpdateConnectionState update)
        {
            this.BeginOnUIThread(() =>
            {
                SetProxyVisibility(_cacheService.Options.ExpectBlocking, _cacheService.Options.EnabledProxyId, update.State);

                switch (update.State)
                {
                    case ConnectionStateWaitingForNetwork waitingForNetwork:
                        ShowState(Strings.Resources.WaitingForNetwork);
                        break;
                    case ConnectionStateConnecting connecting:
                        ShowState(Strings.Resources.Connecting);
                        break;
                    case ConnectionStateConnectingToProxy connectingToProxy:
                        ShowState(Strings.Resources.ConnectingToProxy);
                        break;
                    case ConnectionStateUpdating updating:
                        ShowState(Strings.Resources.Updating);
                        break;
                    case ConnectionStateReady ready:
                        //ShowStatus(Strings.Resources.Connected);
                        HideStatus();
                        return;
                }
            });
        }

        public void Handle(UpdateOption update)
        {
            if (update.Name.Equals("expect_blocking") || update.Name.Equals("enabled_proxy_id"))
            {
                this.BeginOnUIThread(() => SetProxyVisibility(_cacheService.Options.ExpectBlocking, _cacheService.Options.EnabledProxyId, _cacheService.GetConnectionState()));
            }
        }

        private void SetProxyVisibility(bool expectBlocking, long proxyId, ConnectionState connectionState)
        {
            if (expectBlocking || proxyId != 0)
            {
                Proxy.Visibility = Visibility.Visible;
            }
            else
            {
                switch (connectionState)
                {
                    case ConnectionStateWaitingForNetwork waitingForNetwork:
                    case ConnectionStateConnecting connecting:
                    case ConnectionStateConnectingToProxy connectingToProxy:
                        Proxy.Visibility = Visibility.Visible;
                        break;
                    default:
                        Proxy.Visibility = Visibility.Collapsed;
                        break;
                }
            }

            Proxy.IconUri = connectionState is ConnectionStateReady && proxyId != 0 ? ProxyEnabledIcon : ProxyDisabledIcon;
        }

        private static readonly Uri ProxyEnabledIcon = new Uri("ms-appx:///Assets/TelegramIos/ProxyEnabled.png");
        private static readonly Uri ProxyDisabledIcon = new Uri("ms-appx:///Assets/TelegramIos/ProxyDisabled.png");

        private void ShowState(string text)
        {
            State.IsIndeterminate = true;
            StateLabel.Text = text;

            var peer = FrameworkElementAutomationPeer.FromElement(StateLabel);
            peer.RaiseAutomationEvent(AutomationEvents.LiveRegionChanged);
        }

        private void HideStatus()
        {
            State.IsIndeterminate = false;
#if DEBUG && !MOCKUP
            StateLabel.Text = Strings.Resources.AppName;
#else
            StateLabel.Text = "Unigram";
#endif
        }

        public void Handle(UpdateCallDialog update)
        {
            this.BeginOnUIThread(() =>
            {
                CallBanner.Visibility = update.IsOpen ? Visibility.Collapsed : Visibility.Visible;
            });
        }

        public void Handle(UpdateChatListLayout update)
        {
            this.BeginOnUIThread(() =>
            {
                ChatsList.UpdateViewState(MasterDetail.CurrentState);
                ArchivedChats.UpdateViewState(new ChatListArchive(), false, MasterDetail.CurrentState == MasterDetailState.Compact, ((TLViewModelBase)ViewModel).Settings.UseThreeLinesLayout);
            });
        }

        public void Handle(UpdateChatFiltersLayout update)
        {
            this.BeginOnUIThread(() =>
            {
                ShowHideTopTabs(!ViewModel.Chats.Settings.IsLeftTabsEnabled && ViewModel.Filters.Count > 0);
                ShowHideLeftTabs(ViewModel.Chats.Settings.IsLeftTabsEnabled && ViewModel.Filters.Count > 0);
            });
        }

#endregion

        public void ShowChatsUndo(IList<Chat> chats, UndoType type, Action<IList<Chat>> undo, Action<IList<Chat>> action = null)
        {
            Undo.Show(chats, type, undo, action);
        }

        private bool _tabsTopCollapsed = true;
        private bool _tabsLeftCollapsed = true;

        private void ShowHideTopTabs(bool show)
        {
            if ((show && ChatTabs?.Visibility == Visibility.Visible) || (!show && (ChatTabs == null || ChatTabs.Visibility == Visibility.Collapsed || _tabsTopCollapsed)))
            {
                return;
            }

            if (show)
            {
                _tabsTopCollapsed = false;
            }

            if (Window.Current.Content is RootPage root && show)
            {
                root.SetTopPadding(new Thickness());
            }

            if (ChatTabs == null)
                FindName(nameof(ChatTabs));

            var element = VisualTreeHelper.GetChild(ChatsList, 0) as UIElement;
            if (element == null)
            {
                // Too early, no animation needed
                ChatsList.Margin = new Thickness();

                if (show)
                {
                    _tabsTopCollapsed = false;
                }
                else
                {
                    ChatTabs.Visibility = Visibility.Collapsed;
                }

                return;
            }

            ChatTabs.Visibility = Visibility.Visible;
            ChatsList.Margin = new Thickness(0, 0, 0, -40);

            var parent = ElementCompositionPreview.GetElementVisual(ChatsList);

            var visual = ElementCompositionPreview.GetElementVisual(element);
            var header = ElementCompositionPreview.GetElementVisual(ChatTabsView);

            parent.Clip = null;

            var batch = visual.Compositor.CreateScopedBatch(CompositionBatchTypes.Animation);
            batch.Completed += (s, args) =>
            {
                header.Offset = new Vector3();
                visual.Offset = new Vector3();

                ChatsList.Margin = new Thickness();

                if (show)
                {
                    _tabsTopCollapsed = false;
                }
                else
                {
                    ChatTabs.Visibility = Visibility.Collapsed;
                }
            };

            var offset = visual.Compositor.CreateVector3KeyFrameAnimation();
            offset.InsertKeyFrame(show ? 0 : 1, new Vector3(0, -40, 0));
            offset.InsertKeyFrame(show ? 1 : 0, new Vector3());
            //offset.Duration = TimeSpan.FromMilliseconds(150);

            var opacity1 = visual.Compositor.CreateScalarKeyFrameAnimation();
            opacity1.InsertKeyFrame(show ? 0 : 1, 0);
            opacity1.InsertKeyFrame(show ? 1 : 0, 1);
            opacity1.Duration = TimeSpan.FromTicks(opacity1.Duration.Ticks / 2); // newer Framework / C# language spec is able to do that: opacity1.Duration /= 2; 

            var opacity2 = visual.Compositor.CreateScalarKeyFrameAnimation();
            opacity2.InsertKeyFrame(show ? 0 : 1, 1);
            opacity2.InsertKeyFrame(show ? 1 : 0, 0);
            opacity2.Duration = TimeSpan.FromTicks(opacity2.Duration.Ticks / 2); //opacity2.Duration /= 2;

            header.StartAnimation("Offset", offset);
            visual.StartAnimation("Offset", offset);

            batch.End();
        }

        private void ShowHideLeftTabs(bool show)
        {
            if ((show && ChatTabsLeft?.Visibility == Visibility.Visible) || (!show && (ChatTabsLeft == null || ChatTabsLeft.Visibility == Visibility.Collapsed || _tabsLeftCollapsed)))
            {
                UpdateLeftTabsScale(show);
                return;
            }

            if (show)
            {
                _tabsLeftCollapsed = false;
            }

            //if (Window.Current.Content is RootPage root)
            //{
            //    root.SetTopPadding(new Thickness(show ? 72 : 0, 0, 0, 0));
            //}

            if (ChatTabsLeft == null)
                FindName(nameof(ChatTabsLeft));

            UpdateLeftTabsScale(show);

            var element = VisualTreeHelper.GetChild(ChatsList, 0) as UIElement;
            if (element == null)
            {
                // Too early, no animation needed
                ChatsList.Margin = new Thickness();

                if (show)
                {
                    _tabsLeftCollapsed = false;
                }
                else
                {
                    ChatTabs.Visibility = Visibility.Collapsed;
                }

                return;
            }

            ChatTabsLeft.Visibility = Visibility.Visible;
            ChatsList.Margin = new Thickness(0, 0, 0, -40);

            var parent = ElementCompositionPreview.GetElementVisual(ChatsList);

            var visual = ElementCompositionPreview.GetElementVisual(element);
            var header = ElementCompositionPreview.GetElementVisual(ChatTabsView);

            parent.Clip = null;

            var batch = visual.Compositor.CreateScopedBatch(CompositionBatchTypes.Animation);
            batch.Completed += (s, args) =>
            {
                header.Offset = new Vector3();
                visual.Offset = new Vector3();

                ChatsList.Margin = new Thickness();

                if (show)
                {
                    _tabsLeftCollapsed = false;
                }
                else
                {
                    ChatTabsLeft.Visibility = Visibility.Collapsed;
                }
            };

            var offset = visual.Compositor.CreateVector3KeyFrameAnimation();
            offset.InsertKeyFrame(show ? 0 : 1, new Vector3(0, -40, 0));
            offset.InsertKeyFrame(show ? 1 : 0, new Vector3());
            //offset.Duration = TimeSpan.FromMilliseconds(150);

            var opacity1 = visual.Compositor.CreateScalarKeyFrameAnimation();
            opacity1.InsertKeyFrame(show ? 0 : 1, 0);
            opacity1.InsertKeyFrame(show ? 1 : 0, 1);
            opacity1.Duration = TimeSpan.FromTicks(opacity1.Duration.Ticks / 2); // newer Framework / language is able to do that: opacity1.Duration /= 2; 

            var opacity2 = visual.Compositor.CreateScalarKeyFrameAnimation();
            opacity2.InsertKeyFrame(show ? 0 : 1, 1);
            opacity2.InsertKeyFrame(show ? 1 : 0, 0);
            opacity2.Duration = TimeSpan.FromTicks(opacity2.Duration.Ticks / 2); //opacity2.Duration /= 2;

            header.StartAnimation("Offset", offset);
            visual.StartAnimation("Offset", offset);

            batch.End();
        }

        private void UpdateLeftTabsScale(bool show)
        {
            if (ChatFiltersSide?.RenderTransform is ScaleTransform scaleTransform && (scaleTransform.ScaleX != SettingsService.Current.Appearance.TabsLeftLayoutScale || ChatTabsLeft.Width.Equals(double.NaN)))
            {
                scaleTransform.ScaleX = SettingsService.Current.Appearance.TabsLeftLayoutScale;
                scaleTransform.ScaleY = scaleTransform.ScaleX;
                ChatTabsLeft.Width = 72 * scaleTransform.ScaleX;
                ChatFiltersSide.Margin = new Thickness(0, 0, -72 + 72 * scaleTransform.ScaleX, 0);
            }

            if (Window.Current.Content is RootPage root)
            {
                root.SetTopPadding(new Thickness(show ? 72 * SettingsService.Current.Appearance.TabsLeftLayoutScale : 0, 0, 0, 0));
            }
        }

        internal void RouteBack(HandledRoutedEventArgs args)
        {
            if (MasterDetail.NavigationService == null)
            {
                OnBackRequested(args);
                return;
            }

            MasterDetail.RouteBack(args);
        }

        public void OnBackRequesting(HandledRoutedEventArgs args)
        {
            /*if (SearchField.FocusState != FocusState.Unfocused && !string.IsNullOrEmpty(SearchField.Text))
            {
                SearchField.Text = string.Empty;
                args.Handled = true;
            }
            else*/
            if (SearchChrome.Visibility == Visibility.Visible)
            {
                CloseSearch();
                args.Handled = true;
            }
            else if (ViewModel.Chats.SelectionMode == ListViewSelectionMode.Multiple)
            {
                Manage_Click(null, null);
                args.Handled = true;
            }
        }

        public void OnBackRequested(HandledRoutedEventArgs args)
        {
            OnBackRequesting(args);

            if (args.Handled)
            {
                return;
            }

            if (rpMasterTitlebar.SelectedIndex > 0)
            {
                rpMasterTitlebar.SelectedIndex = 0;
                args.Handled = true;
            }
            else if (FolderPanel.Visibility == Visibility.Visible)
            {
                SetFolder(new ChatListMain());
                args.Handled = true;
            }
#if MODERN_TDLIB
            else if (ViewModel.Chats.Items.ChatList is ChatListFolder)
#else
            else if (ViewModel.Chats.Items.ChatList is ChatListFilter)
#endif
            {
                ViewModel.SelectedFilter = ChatFilterViewModel.Main;
                ConvertFilter(ChatFilterViewModel.Main);
                args.Handled = true;
            }
        }

        private ChatsPage GetChatListForChat(Chat chat)
        {
            if (chat.Positions.Any(x => x.List.ListEquals(ViewModel.Chats.Items.ChatList)))
            {
                return ChatsList;
            }
            else if (chat.Positions.Any(x => x.List.ListEquals(ViewModel.Folder?.Items.ChatList, false)))
            {
                return FolderList;
            }

            return null;
        }

        private void OnLoaded(object sender, RoutedEventArgs e)
        {
            SettingsService.Current.Appearance.TabBarTransparencyChanged += TabBarTransparencyChanged;
            SettingsService.Current.Appearance.TabBarScaleChanged += TabBarScaleChanged;
            SettingsService.Current.Appearance.ChatListTextScaleChanged += ChatListTextScaleChanged;
            ApplyTabBarAppearance();
            ApplyTabBarSize();
            ApplyChatListHeadingSize();
            Playback.Update(ViewModel.ProtoService, ViewModel.PlaybackService, ViewModel.NavigationService, ViewModel.Aggregator);

            ViewModel.Aggregator.Subscribe(this);
            InitializeStories();
            Window.Current.CoreWindow.CharacterReceived += OnCharacterReceived;
            WindowContext.GetForCurrentView().AcceleratorKeyActivated += OnAcceleratorKeyActivated;

            OnStateChanged(null, null);

            var update = new UpdateConnectionState(ViewModel.CacheService.GetConnectionState());
            if (update.State != null)
            {
                Handle(update);
                ViewModel.Aggregator.Publish(update);
            }

            if (_unloaded)
            {
                _unloaded = false;
                ChatsList.ItemsSource = null;

                Bindings.StopTracking();
                Bindings.Update();
            }
        }

        private void OnCurrentItemChanged(object sender, PropertyChangedEventArgs e)
        {
            this.BeginOnUIThread(() => ShowHideBanner(ViewModel.PlaybackService.CurrentItem != null));
        }

        private bool _bannerCollapsed;

        private async void ShowHideBanner(bool show)
        {
            if ((show && Playback.Visibility == Visibility.Visible) || (!show && (Playback.Visibility == Visibility.Collapsed || _bannerCollapsed)))
            {
                return;
            }

            if (show)
            {
                _bannerCollapsed = false;
            }
            else
            {
                _bannerCollapsed = true;
            }

            Playback.Visibility = Visibility.Visible;
            await Playback.UpdateLayoutAsync();

            var detail = ElementCompositionPreview.GetElementVisual(MasterDetail.NavigationService.Frame);
            var playback = ElementCompositionPreview.GetElementVisual(Playback);

            var batch = detail.Compositor.CreateScopedBatch(CompositionBatchTypes.Animation);
            batch.Completed += (s, args) =>
            {
                detail.Offset = new Vector3();
                MasterDetail.NavigationService.Frame.Margin = new Thickness();

                if (show)
                {
                    _bannerCollapsed = false;
                }
                else
                {
                    Playback.Visibility = Visibility.Collapsed;
                }
            };

            var y = (float)Playback.ActualHeight;

            MasterDetail.NavigationService.Frame.Margin = new Thickness(0, 0, 0, -y);

            float y0, y1;

            if (show)
            {
                y0 = -y;
                y1 = 0;
            }
            else
            {
                y0 = 0;
                y1 = -y;
            }

            var offset0 = detail.Compositor.CreateVector3KeyFrameAnimation();
            offset0.InsertKeyFrame(0, new Vector3(0, y0, 0));
            offset0.InsertKeyFrame(1, new Vector3(0, y1, 0));
            detail.StartAnimation("Offset", offset0);
            playback.StartAnimation("Offset", offset0);

            batch.End();
        }

        private void OnUnloaded(object sender, RoutedEventArgs e)
        {
            StopStoryUpdates();
            SettingsService.Current.Appearance.TabBarTransparencyChanged -= TabBarTransparencyChanged;
            SettingsService.Current.Appearance.TabBarScaleChanged -= TabBarScaleChanged;
            SettingsService.Current.Appearance.ChatListTextScaleChanged -= ChatListTextScaleChanged;
            //var viewModel = ViewModel;
            //if (viewModel != null)
            //{
            //    viewModel.Chats.SelectedItems.CollectionChanged -= SelectedItems_CollectionChanged;
            //    viewModel.ArchivedChats.SelectedItems.CollectionChanged -= SelectedItems_CollectionChanged;

            //    viewModel.Aggregator.Unsubscribe(this);
            //}

            Window.Current.CoreWindow.CharacterReceived -= OnCharacterReceived;
            WindowContext.GetForCurrentView().AcceleratorKeyActivated -= OnAcceleratorKeyActivated;

            var titleBar = CoreApplication.GetCurrentView().TitleBar;
            titleBar.IsVisibleChanged -= CoreTitleBar_LayoutMetricsChanged;
            titleBar.LayoutMetricsChanged -= CoreTitleBar_LayoutMetricsChanged;

            //MasterDetail.Dispose();
            //SettingsView.Dispose();

            //DataContext = null;
            Bindings.StopTracking();

            _unloaded = true;
        }

        private void OnCharacterReceived(CoreWindow sender, CharacterReceivedEventArgs args)
        {
            if (MasterDetail.NavigationService.Frame.Content is BlankPage == false)
            {
                return;
            }

            var character = System.Text.Encoding.UTF32.GetString(BitConverter.GetBytes(args.KeyCode));
            if (character.Length == 0 || char.IsControl(character[0]) || char.IsWhiteSpace(character[0]))
            {
                return;
            }

            var focused = FocusManager.GetFocusedElement();
            if (focused == null || (focused is TextBox == false && focused is RichEditBox == false))
            {
                var popups = VisualTreeHelper.GetOpenPopups(Window.Current);
                if (popups.Count > 0)
                {
                    return;
                }

                Search_Click(null, null);
                SearchField.Text = character;
                SearchField.SelectionStart = character.Length;

                args.Handled = true;
            }
        }

        private void OnAcceleratorKeyActivated(CoreDispatcher sender, AcceleratorKeyEventArgs args)
        {
            var commands = ViewModel.ShortcutService.Process(args);
            foreach (var command in commands)
            {
                ProcessChatCommands(command, args);
                ProcessFolderCommands(command, args);
                ProcessAppCommands(command, args);
            }
        }

        private async void ProcessAppCommands(ShortcutCommand command, AcceleratorKeyEventArgs args)
        {
            if (command == ShortcutCommand.Search)
            {
                if (MasterDetail.NavigationService.Frame.Content is ISearchablePage child && args.VirtualKey != Windows.System.VirtualKey.E)
                {
                    child.Search();
                }
                else
                {
                    Search_Click(null, null);
                }

                args.Handled = true;
            }
            else if (command == ShortcutCommand.Quit || command == ShortcutCommand.Close)
            {
                if (args.VirtualKey == Windows.System.VirtualKey.Q && App.Connection != null)
                {
                    await App.Connection.SendMessageAsync(new Windows.Foundation.Collections.ValueSet { { "Exit", string.Empty } });
                }

                Application.Current.Exit();
            }
            else if (command == ShortcutCommand.Lock)
            {
                Lock_Click(null, null);
            }
        }

        private void ProcessFolderCommands(ShortcutCommand command, AcceleratorKeyEventArgs args)
        {
            var folders = ViewModel.Filters;
            if (folders.IsEmpty())
            {
                return;
            }

            if (command == ShortcutCommand.FolderPrevious)
            {
                args.Handled = true;
                ScrollFolder(-1, true);
            }
            else if (command == ShortcutCommand.FolderNext)
            {
                args.Handled = false;
                ScrollFolder(+1, true);
            }
            else if (command == ShortcutCommand.ShowAllChats)
            {
                args.Handled = true;
                ScrollFolder(int.MinValue, true);
            }
            else if (command == ShortcutCommand.ShowFolderLast)
            {
                args.Handled = true;
                ScrollFolder(int.MaxValue, true);
            }
            else if (command == ShortcutCommand.ShowArchive)
            {
                args.Handled = true;
                ArchivedChats_Click(null, null);
            }
            else if (command >= ShortcutCommand.ShowFolder1 && command <= ShortcutCommand.ShowFolder6)
            {
                var index = command - ShortcutCommand.ShowAllChats;
                if (folders.Count > index)
                {
                    ViewModel.SelectedFilter = folders[index];
                }
            }
        }

        private async void ProcessChatCommands(ShortcutCommand command, AcceleratorKeyEventArgs args)
        {
            if (command == ShortcutCommand.ChatPrevious)
            {
                args.Handled = true;
                Scroll(-1, true);
            }
            else if (command == ShortcutCommand.ChatNext)
            {
                args.Handled = true;
                Scroll(+1, true);
            }
            else if (command == ShortcutCommand.ChatFirst)
            {
                args.Handled = true;
                Scroll(int.MinValue, true);
            }
            else if (command == ShortcutCommand.ChatLast)
            {
                args.Handled = true;
                Scroll(int.MaxValue, true);
            }
            else if (command == ShortcutCommand.ChatSelf)
            {
                args.Handled = true;

                var response = await ViewModel.ProtoService.SendAsync(new CreatePrivateChat(ViewModel.CacheService.Options.MyId, false));
                if (response is Chat chat)
                {
                    MasterDetail.NavigationService.NavigateToChat(chat, force: false);
                    MasterDetail.NavigationService.GoBackAt(0, false);
                }
            }
            else if (command >= ShortcutCommand.ChatPinned1 && command <= ShortcutCommand.ChatPinned5)
            {
                var folders = ViewModel.Filters;
                if (folders.Count > 0)
                {
                    return;
                }

                var index = command - ShortcutCommand.ChatPinned1;

                var response = await ViewModel.ProtoService.GetChatListAsync(new ChatListMain(), 0, (int)ViewModel.CacheService.Options.PinnedChatCountMax * 2 + 1);
                if (response is Telegram.Td.Api.Chats chats && index >= 0 && index < chats.ChatIds.Count)
                {
                    for (int i = 0; i < chats.ChatIds.Count; i++)
                    {
                        var chat = ViewModel.CacheService.GetChat(chats.ChatIds[i]);
                        if (chat == null)
                        {
                            return;
                        }

                        //if (chat.Source != null)
                        //{
                        //    index++;
                        //}
                        //else if (i == index)
                        //{
                        //    if (chat.IsPinned)
                        //    {
                        //        MasterDetail.NavigationService.NavigateToChat(chats.ChatIds[index]);
                        //        MasterDetail.NavigationService.GoBackAt(0, false);
                        //    }

                        //    return;
                        //}
                    }
                }
            }
        }

        public void Scroll(int offset, bool navigate)
        {
            int index;
            if (offset == int.MaxValue)
            {
                index = ViewModel.Chats.Items.Count - 1;
            }
            else if (offset == int.MinValue)
            {
                index = 0;
            }
            else
            {
                var already = ViewModel.Chats.Items.FirstOrDefault(x => x.Id == ViewModel.Chats.SelectedItem);
                if (already == null)
                {
                    return;
                }

                index = ViewModel.Chats.Items.IndexOf(already) + offset;
            }

            if (index >= 0 && index < ViewModel.Chats.Items.Count)
            {
                ChatsList.SelectedIndex = index;

                if (navigate)
                {
                    Navigate(ChatsList.SelectedItem);
                }
            }
            else if (index < 0 && offset == -1 && !navigate)
            {
                Search_Click(null, null);
            }
        }

        public void ScrollFolder(int offset, bool navigate)
        {
            if (FolderPanel.Visibility == Visibility.Visible)
            {
                SetFolder(new ChatListMain());
            }

            var already = ViewModel.SelectedFilter;
            if (already == null)
            {
                return;
            }

            var index = ViewModel.Filters.IndexOf(already);
            if (offset == int.MaxValue)
            {
                index = ViewModel.Filters.Count - 1;
            }
            else if (offset == int.MinValue)
            {
                index = 0;
            }
            else
            {
                index += offset;
            }

            if (index >= 0 && index < ViewModel.Filters.Count)
            {
                ViewModel.SelectedFilter = ViewModel.Filters[index];
            }
        }

        public void Initialize()
        {
#if MODERN_TDLIB
            // Reached from OnNavigatedTo, so this runs on both routes to MainPage (launch
            // and post-login) while still inside Frame.Navigate. Every dereference below is
            // a crash candidate and none of them are otherwise visible, so step through it.
            Logs.PushDiagnostics.Write("main.initialize", "step=begin");

            if (ViewModel == null)
            {
                Logs.PushDiagnostics.Write("main.initialize", "result=error;reason=viewmodel_null");
                throw new InvalidOperationException("MainPage.Initialize ran without a MainViewModel.");
            }

            Logs.PushDiagnostics.Write("main.initialize", $"step=backstack;frame={(Frame == null ? "null" : "ok")}");
#endif
            Frame.BackStack.Clear();

            if (MasterDetail.NavigationService == null)
            {
#if MODERN_TDLIB
                Logs.PushDiagnostics.Write("main.initialize", "step=master_detail_initialize");
#endif
                MasterDetail.Initialize("Main", Frame, ViewModel.ProtoService.SessionId);
                MasterDetail.NavigationService.FrameFacade.Navigating += OnNavigating;
                MasterDetail.NavigationService.FrameFacade.Navigated += OnNavigated;
            }

            MasterDetail.RenderDiagnostics = GetChatListRenderDiagnostics;

#if MODERN_TDLIB
            Logs.PushDiagnostics.Write("main.initialize", "step=navigation_services");
#endif
            ViewModel.NavigationService = MasterDetail.NavigationService;
            ViewModel.Chats.NavigationService = MasterDetail.NavigationService;
            ViewModel.Contacts.NavigationService = MasterDetail.NavigationService;
            ViewModel.Calls.NavigationService = MasterDetail.NavigationService;
            ViewModel.Settings.NavigationService = MasterDetail.NavigationService;

#if MODERN_TDLIB
            Logs.PushDiagnostics.Write("main.initialize", "step=archived_chats");
#endif
            ArchivedChats.UpdateChatList(ViewModel.ProtoService, ViewModel.Chats, new ChatListArchive());
#if MODERN_TDLIB
            Logs.PushDiagnostics.Write("main.initialize", "step=done;result=ok");
#endif
        }

        private string GetChatListRenderDiagnostics()
        {
            // The search and folder animations drive these panels through composition, which
            // XAML Visibility/Opacity does not reflect, so report both.
            return $"pivot={rpMasterTitlebar?.SelectedIndex ?? -1};search_collapsed={(_searchCollapsed ? 1 : 0)}"
                + $";dialogs={DescribeComposed(DialogsPanel)};search={DescribeComposed(DialogsSearchPanel)}"
                + $";chats_panel={DescribeComposed(ChatsPanel)};list={DescribeComposed(ChatsList)}"
                + $";items={ChatsList?.Items?.Count ?? -1};realized={ChatsList?.ItemsPanelRoot?.Children.Count ?? -1}";
        }

        private static string DescribeComposed(UIElement element)
        {
            var result = MasterDetailView.DescribeElement(element);
            if (element == null)
            {
                return result;
            }

            var visual = ElementCompositionPreview.GetElementVisual(element);
            var culture = System.Globalization.CultureInfo.InvariantCulture;
            return result + $"/vo{visual.Opacity.ToString("0.##", culture)}/vs{visual.Scale.X.ToString("0.##", culture)}/vx{(int)visual.Offset.X}/vy{(int)visual.Offset.Y}";
        }

        protected override void OnNavigatedTo(NavigationEventArgs e)
        {
#if MODERN_TDLIB
            try
            {
                Initialize();
            }
            catch (Exception ex)
            {
                Logs.PushDiagnostics.WriteException("main.navigated_to", ex);
                throw;
            }
#else
            Initialize();
#endif
        }

        public async void Activate(string parameter)
        {
            Initialize();

            if (parameter == null)
            {
                return;
            }

            if (parameter.StartsWith("tg:toast"))
            {
                parameter = parameter.Substring("tg:toast?".Length);
            }
            else if (parameter.StartsWith("tg://toast"))
            {
                parameter = parameter.Substring("tg://toast?".Length);
            }

            if (Uri.TryCreate(parameter, UriKind.Absolute, out Uri scheme))
            {
                Activate(scheme);
            }
            else
            {
                var data = Toast.SplitArguments(parameter);
                var function = Toast.GetChatFunction(data, out string kind);
                if (function != null)
                {
                    var response = await ViewModel.ProtoService.SendAsync(function);
                    if (response is Chat chat)
                    {
                        MasterDetail.NavigationService.NavigateToChat(chat, force: false);
                    }
#if MODERN_TDLIB
                    Logs.PushDiagnostics.Write("toast.activate", $"target={kind};result={(response is Chat ? "opened" : "chat_not_found")}");
#endif
                }
            }
        }

        public async void Activate(Uri scheme)
        {
            if (App.DataPackages.TryRemove(0, out DataPackageView package))
            {
                await SharePopup.GetForCurrentView().ShowAsync(package);
            }

            if (MessageHelper.IsTelegramUrl(scheme))
            {
                MessageHelper.OpenTelegramUrl(ViewModel.ProtoService, MasterDetail.NavigationService, scheme);
            }
            else if (scheme.Scheme.Equals("ms-contact-profile") || scheme.Scheme.Equals("ms-ipmessaging"))
            {
                var query = scheme.Query.ParseQueryString();
                if (query.TryGetValue("ContactRemoteIds", out string remote) && int.TryParse(remote.Substring(1), out int from_id))
                {
                    var response = await ViewModel.ProtoService.SendAsync(new CreatePrivateChat(from_id, false));
                    if (response is Chat chat)
                    {
                        MasterDetail.NavigationService.NavigateToChat(chat, force: false);
                    }
                }
            }
        }

        private void OnNavigating(object sender, NavigatingEventArgs e)
        {
            var frame = sender as Frame;

            MasterDetail.BackgroundOpacity =
                e.SourcePageType == typeof(ChatPage) ||
                e.SourcePageType == typeof(ChatPinnedPage) ||
                e.SourcePageType == typeof(ChatThreadPage) ||
                e.SourcePageType == typeof(ChatScheduledPage) ||
                e.SourcePageType == typeof(ChatEventLogPage) ||
                e.SourcePageType == typeof(BlankPage) ||
                frame.CurrentSourcePageType == typeof(ChatPage) ||
                frame.CurrentSourcePageType == typeof(ChatPinnedPage) ||
                frame.CurrentSourcePageType == typeof(ChatThreadPage) ||
                frame.CurrentSourcePageType == typeof(ChatScheduledPage) ||
                frame.CurrentSourcePageType == typeof(ChatEventLogPage) ||
                frame.CurrentSourcePageType == typeof(BlankPage) ? 1 : 0;
        }

        private void OnNavigated(object sender, NavigatedEventArgs e)
        {
            //if (e.SourcePageType == typeof(BlankPage))
            //{
            //    Grid.SetRow(Separator, 0);
            //    Separator.Visibility = Visibility.Collapsed;
            //}
            //else
            //{
            //    Grid.SetRow(Separator, 1);
            //    Separator.Visibility = Visibility.Visible;
            //}

            if (MasterDetail.CurrentState == MasterDetailState.Minimal)
            {
                SetTitleBarVisibility(Visibility.Visible);
            }
            else
            {
                SetTitleBarVisibility(e.SourcePageType == typeof(BlankPage) ? Visibility.Collapsed : Visibility.Visible);
            }

            UpdatePrimaryChrome();
            UpdateListViewsSelectedItem(MasterDetail.NavigationService.GetPeerFromBackStack());
        }

        private void OnStateChanged(object sender, EventArgs e)
        {
            if (MasterDetail.CurrentState == MasterDetailState.Minimal)
            {
                if (ViewModel.Chats.SelectionMode != ListViewSelectionMode.Multiple)
                {
                    ViewModel.Chats.SelectedItem = null;
                    ViewModel.Chats.SelectionMode = ListViewSelectionMode.None;
                }

                Separator.BorderThickness = new Thickness(0);
                Separator.Visibility = Visibility.Collapsed;

                SetTitleBarVisibility(Visibility.Visible);
                Header.Visibility = Visibility.Visible;
                StateLabel.Visibility = Visibility.Visible;
            }
            else
            {
                if (ViewModel.Chats.SelectionMode != ListViewSelectionMode.Multiple)
                {
                    if (ChatsList.SelectedItem2 is Chat chat)
                    {
                        ViewModel.Chats.SelectedItem = chat.Id;
                    }

                    ViewModel.Chats.SelectionMode = ListViewSelectionMode.Single;
                    //ViewModel.Chats.SelectedItem = ViewModel.Chats.SelectedItem;
                }

                Separator.BorderThickness = new Thickness(0, 0, 1, 0);
                Separator.Visibility = Visibility.Visible;

                SetTitleBarVisibility(MasterDetail.NavigationService.CurrentPageType == typeof(BlankPage) ? Visibility.Collapsed : Visibility.Visible);
                Header.Visibility = MasterDetail.CurrentState == MasterDetailState.Expanded ? Visibility.Visible : Visibility.Collapsed;
                StateLabel.Visibility = MasterDetail.CurrentState == MasterDetailState.Expanded ? Visibility.Visible : Visibility.Collapsed;
            }

            UpdatePrimaryChrome();

            ChatsList.UpdateViewState(MasterDetail.CurrentState);
        }

        private void UpdatePrimaryChrome()
        {
            var searching = SearchChrome.Visibility == Visibility.Visible;
            var selecting = ChatsList.SelectionMode2 == ListViewSelectionMode.Multiple || FolderList?.SelectionMode2 == ListViewSelectionMode.Multiple;
            var showPrimaryChrome = !searching && !selecting && MasterDetail.CurrentState != MasterDetailState.Compact;
            PrimaryNavigation.Visibility = showPrimaryChrome ? Visibility.Visible : Visibility.Collapsed;
            UpdateNavigationInsets();
            var showChatActions = !searching && !selecting && rpMasterTitlebar.SelectedIndex == 0;
            ChatsSearchShortcut.Visibility = showChatActions ? Visibility.Visible : Visibility.Collapsed;
            ChatsMenuShortcut.Visibility = showChatActions && !(ViewModel.Folder?.Items?.ChatList is ChatListArchive)
                ? Visibility.Visible : Visibility.Collapsed;
            EditChatsMenuItem.Visibility = FolderPanel.Visibility == Visibility.Visible
                ? Visibility.Collapsed : Visibility.Visible;
        }

        private void PrimaryNavigation_SizeChanged(object sender, SizeChangedEventArgs e)
        {
            UpdateNavigationInsets();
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
            _useTransparentTabBars = SettingsService.Current.Appearance.ShowTransparentTabBars;
            Grid.SetRow(PrimaryNavigation, _useTransparentTabBars ? 2 : 3);
            PrimaryNavigation.Style = (Style)Application.Current.Resources[
                _useTransparentTabBars ? "KhoilegramFloatingTabBarStyle" : "KhoilegramDockedTabBarStyle"];
            UpdateNavigationInsets();
        }

        private async void TabBarScaleChanged(object sender, EventArgs e)
        {
            if (Dispatcher.HasThreadAccess)
            {
                ApplyTabBarSize();
            }
            else
            {
                await Dispatcher.RunAsync(CoreDispatcherPriority.Normal, ApplyTabBarSize);
            }
        }

        private async void ChatListTextScaleChanged(object sender, EventArgs e)
        {
            if (Dispatcher.HasThreadAccess)
            {
                ApplyChatListHeadingSize();
            }
            else
            {
                await Dispatcher.RunAsync(CoreDispatcherPriority.Normal, ApplyChatListHeadingSize);
            }
        }

        private void ApplyChatListHeadingSize()
        {
            var scale = SettingsService.Current.Appearance.ChatListTextScale / 100d;
            var compact = _compactLandscapeChrome;
            PageHeader.Height = Math.Max(44, Math.Round((compact ? 44 : 52) * scale));
            PrimaryHeading.FontSize = (compact ? 20 : 23) * scale;
            Separator.Margin = new Thickness(0, -PageHeader.Height, 0, 0);

            var metrics = new ChatListMetrics(scale);
            if (ArchiveCompactIcon != null && ArchiveCompactLabel != null)
            {
                ArchiveCompactIcon.Width = ArchiveCompactIcon.Height = Math.Round(metrics.AvatarSize / 2);
                ArchiveCompactLabel.FontSize = metrics.PreviewSize;
            }
            ResizeContactRows(UsersListView, scale);
            ResizeContactRows(ContactsSearchListView, scale);
            if (CallsListView?.ItemsPanelRoot is Panel calls)
            {
                foreach (var child in calls.Children)
                {
                    if (child is ListViewItem item && item.ContentTemplateRoot is CallCell call)
                    {
                        call.ApplyTextScale(scale);
                    }
                }
            }
#if MODERN_TDLIB
            if (StoryItems != null)
            {
                foreach (var item in StoryItems.Children)
                {
                    ScaleStoryButton(item is Grid grid ? grid.Children.FirstOrDefault() as Button : item as Button, scale);
                }
            }
#endif
            SettingsView?.ApplyTextScale(scale);
        }

        private static void ResizeContactRows(ListView view, double scale)
        {
            if (view?.ItemsPanelRoot is Panel rows)
            {
                foreach (var child in rows.Children)
                {
                    if (child is ListViewItem item && item.ContentTemplateRoot is Grid row)
                    {
                        ResizeContactRow(row, scale);
                    }
                }
            }
        }

        private static void ResizeContactRow(Grid row, double scale)
        {
            var metrics = new ChatListMetrics(scale);
            row.MinHeight = metrics.RowHeight();
            if (row.Children[0] is ProfilePicture photo)
            {
                photo.Width = photo.Height = metrics.AvatarSize;
            }
            ((TextBlock)row.Children[1]).FontSize = metrics.TitleSize;
            ((TextBlock)row.Children[2]).FontSize = metrics.PreviewSize;
        }

        private void ApplyTabBarSize()
        {
            var scale = SettingsService.Current.Appearance.TabBarScale / 100d;
            var compact = _compactLandscapeChrome;
            var edge = compact ? 8 : 12;
            var verticalMargin = (compact ? 2 : 4) * scale;
            PrimaryNavigation.Margin = new Thickness(edge, verticalMargin, edge, verticalMargin * 2);
            PrimaryNavigation.Padding = new Thickness((compact ? 1 : 3) * scale);
            PrimaryNavigation.CornerRadius = new CornerRadius((compact ? 18 : 24) * scale);

            var buttonHeight = Math.Max(44, Math.Round((compact ? 44 : 52) * scale));
            var iconSize = Math.Round(24 * scale);
            var labelSize = Math.Max(10, 12 * scale);
            void ApplyTab(RadioButton button, BitmapIcon icon, TextBlock label)
            {
                button.MinHeight = buttonHeight;
                icon.Width = icon.Height = iconSize;
                label.FontSize = labelSize;
                label.Margin = new Thickness(2, 3 * scale, 2, 0);
            }

            ApplyTab(ChatsDestination, ChatsTabIcon, ChatsTabLabel);
            ApplyTab(ContactsDestination, ContactsTabIcon, ContactsTabLabel);
            ApplyTab(CallsDestination, CallsTabIcon, CallsTabLabel);
            ApplyTab(SettingsDestination, SettingsTabIcon, SettingsTabLabel);
            ChatsTabBadge.Margin = new Thickness(27 * scale, -2, 0, 0);
            UpdateNavigationInsets();
        }

        private void UpdateNavigationInsets()
        {
            if (PrimaryNavigation == null)
            {
                return;
            }

            var measuredHeight = PrimaryNavigation.ActualHeight;
            var barHeight = measuredHeight > 0 ? measuredHeight : (ChatsDestination?.MinHeight ?? 52)
                + PrimaryNavigation.Padding.Top + PrimaryNavigation.Padding.Bottom
                + PrimaryNavigation.BorderThickness.Top + PrimaryNavigation.BorderThickness.Bottom;
            var height = _useTransparentTabBars && PrimaryNavigation.Visibility == Visibility.Visible
                ? barHeight + PrimaryNavigation.Margin.Bottom + 6
                : 0;
            ChatsList?.SetNavigationInset(height);
            FolderList?.SetNavigationInset(height);
            SettingsView?.SetNavigationInset(height);
            if (ContactsNavigationSpacer != null)
            {
                ContactsNavigationSpacer.Height = height;
            }
            if (CallsNavigationSpacer != null)
            {
                CallsNavigationSpacer.Height = height;
            }
        }

        private void UpdateBackButtonVisibility()
        {
            var showBack = FolderPanel.Visibility == Visibility.Visible && SearchChrome.Visibility != Visibility.Visible;
            BackButton.Visibility = showBack ? Visibility.Visible : Visibility.Collapsed;
            MainHeader.Padding = new Thickness(showBack ? 44 : 14, 0, 4, 0);
        }

        private void UpdateListViewsSelectedItem(long chatId)
        {
            ViewModel.Chats.SelectedItem = chatId;

            var dialog = ViewModel.Chats.Items.FirstOrDefault(x => x.Id == chatId);
            if (ViewModel.Chats.SelectionMode != ListViewSelectionMode.Multiple)
            {
                ChatsList.SelectedItem2 = dialog;
            }

            var folder = ViewModel.Folder;
            if (folder == null)
            {
                return;
            }

            folder.SelectedItem = chatId;

            dialog = folder.Items.FirstOrDefault(x => x.Id == chatId);
            if (folder.SelectionMode != ListViewSelectionMode.Multiple)
            {
                FolderList.SelectedItem2 = dialog;
            }
        }

        private void SetTitleBarVisibility(Visibility visibility)
        {
            MasterDetail.IsBlank = visibility == Visibility.Collapsed;
            VisualStateManager.GoToState(this, visibility == Visibility.Collapsed ? "Normal" : "TitleBar", false);
        }

        private void ListView_ItemClick(object sender, ItemClickEventArgs e)
        {
            if (ReferenceEquals(sender, DialogsSearchListView) && ViewModel.Chats.Search?.Query != SearchField.Text.Trim())
            {
                return;
            }

            if (ViewModel.Chats.SelectionMode == ListViewSelectionMode.Multiple && e.ClickedItem is Chat chat)
            {
                if (ViewModel.Chats.SelectedItems.Contains(chat))
                {
                    ViewModel.Chats.SelectedItems.Remove(chat);
                }
                else
                {
                    ViewModel.Chats.SelectedItems.Add(chat);
                }

                if (ViewModel.Chats.SelectedItems.IsEmpty())
                {
                    ViewModel.Chats.SelectionMode = MasterDetail.CurrentState == MasterDetailState.Minimal
                        ? ListViewSelectionMode.None
                        : ListViewSelectionMode.Single;
                }
            }
            else
            {
                Navigate(e.ClickedItem);
            }
        }

        public async void Navigate(object item)
        {
            if (item is TLCallGroup callGroup)
            {
                item = callGroup.Message;
            }

            if (item is Message message)
            {
                ViewModel.Chats.SelectedItem = message.ChatId;

                var threadId = ModernTdlibCompatibility.GetMessageThreadId(message);
                MasterDetail.NavigationService.NavigateToChat(message.ChatId, message: message.Id,
                    thread: threadId < 0 ? (long?)threadId : null, force: false);
            }
            else
            {
                SearchField.Text = string.Empty;
                CloseSearch();
            }

            if (item is TLCallGroup group)
            {
                item = group.Message;
            }
            else if (item is SearchResult result)
            {
                if (result.Chat != null)
                {
                    item = result.Chat;
                    ViewModel.ProtoService.Send(new AddRecentlyFoundChat(result.Chat.Id));
                }
                else
                {
                    item = result.User;
                }
            }

            //if (item is TLMessageCommonBase message)
            //{
            //    if (message.Parent != null)
            //    {
            //        MasterDetail.NavigationService.NavigateToDialog(message.Parent, message.Id);
            //    }
            //}
            //else
            //{
            //    SearchField.Text = string.Empty;
            //}

            if (item is User user)
            {
                var response = await ViewModel.ProtoService.SendAsync(new CreatePrivateChat(user.Id, false));
                if (response is Chat)
                {
                    item = response as Chat;
                }
            }

            if (item is Chat chat)
            {
                ViewModel.Chats.SelectedItem = chat.Id;

                var folder = ViewModel.Folder;
                if (folder != null)
                {
                    folder.SelectedItem = chat.Id;
                }

                MasterDetail.NavigationService.NavigateToChat(chat, force: false);
                MasterDetail.NavigationService.GoBackAt(0, false);
            }
        }

        private async void ListView_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (ReferenceEquals(sender, DialogsSearchListView) || ReferenceEquals(sender, ContactsSearchListView))
            {
                return;
            }

            UpdateManage();

            var listView = sender as ListView;
            if (listView.SelectedItem != null)
            {
                //listView.ScrollIntoView(listView.SelectedItem);
            }
            else
            {
                // Find another solution
                await Task.Delay(500);
                UpdateListViewsSelectedItem(MasterDetail.NavigationService.GetPeerFromBackStack());
            }
        }

        private void SelectedItems_CollectionChanged(object sender, System.Collections.Specialized.NotifyCollectionChangedEventArgs e)
        {
            UpdateManage();
        }

#region Context menu

        private void TopChat_ContextRequested(UIElement sender, ContextRequestedEventArgs args)
        {
            var flyout = new MenuFlyout();

            var element = sender as FrameworkElement;
            var chat = element.Tag as Chat;

            flyout.CreateFlyoutItem(_ => true, ViewModel.Chats.TopChatDeleteCommand, chat, Strings.Resources.Delete, new FontIcon { Glyph = Icons.Delete });

            args.ShowAt(flyout, element);
        }

        private void Call_ContextRequested(UIElement sender, ContextRequestedEventArgs args)
        {
            var flyout = new MenuFlyout();

            var element = sender as FrameworkElement;
            var call = element.Tag as TLCallGroup;

            flyout.CreateFlyoutItem(_ => true, ViewModel.Calls.CallDeleteCommand, call, Strings.Resources.Delete, new FontIcon { Glyph = Icons.Delete });

            args.ShowAt(flyout, element);
        }




        private Visibility CallDelete_Loaded(TLCallGroup group)
        {
            return Visibility.Visible;
        }

#endregion

#region Binding

        private string ConvertGeoLive(int count, IList<Message> items)
        {
            //if (count > 1)
            //{
            //    return string.Format("sharing to {0} chats", count);
            //}
            //else if (count == 1 && items[0].Parent is ITLDialogWith with)
            //{
            //    return string.Format("sharing to {0}", with.DisplayName);
            //}

            return null;
        }

        private string ConvertSortedBy(bool epoch)
        {
            return epoch ? Strings.Resources.SortedByLastSeen : Strings.Resources.SortedByName;
        }

        private Visibility ShowEmptyContacts(bool loaded, int count) => loaded && count == 0 ? Visibility.Visible : Visibility.Collapsed;

#endregion

        public Visibility NearbyContactsVisibility
        {
            get
            {
#if MODERN_TDLIB
                return Visibility.Collapsed;
#else
                return Visibility.Visible;
#endif
            }
        }

        private void ContactSort_Click(object sender, RoutedEventArgs e)
        {
            ViewModel.Contacts.IsSortedByEpoch = (sender as MenuFlyoutItem)?.Tag as string == "LastSeen";
        }

        private void NewContact_Click(object sender, RoutedEventArgs e)
        {
            MasterDetail.NavigationService.Navigate(typeof(UserCreatePage));
        }

        private void RetryCallHistory_Click(object sender, RoutedEventArgs e)
        {
            ViewModel.Calls.Activate();
        }

        private async void Pivot_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (rpMasterTitlebar.SelectedIndex > 0 && FolderPanel?.Visibility == Visibility.Visible)
            {
                SetFolder(new ChatListMain());
            }

            switch (rpMasterTitlebar.SelectedIndex)
            {
                case 0:
                    Root?.SetSelectedIndex(RootDestination.Chats);
                    break;
                case 1:
                    Root?.SetSelectedIndex(RootDestination.Contacts);
                    break;
                case 2:
                    Root?.SetSelectedIndex(RootDestination.Calls);
                    break;
                case 3:
                    Root?.SetSelectedIndex(RootDestination.Settings);
                    break;
            }


            SearchChrome.Visibility = Visibility.Collapsed;
            SearchField.Text = string.Empty;
            MainHeader.Visibility = Visibility.Visible;

            UpdateBackButtonVisibility();

            UpdateHeader();
            UpdatePrimaryChrome();

            try
            {
                SearchReset();
                rpMasterTitlebar.IsLocked = ViewModel.Folder != null;
            }
            catch { }

            MasterDetail.NavigationService.GoBackAt(0);

            for (int i = 0; i < ViewModel.Children.Count; i++)
            {
                if (ViewModel.Children[i] is IChildViewModel child)
                {
                    if (i == rpMasterTitlebar.SelectedIndex)
                    {
                        child.Activate();
                    }
                    else
                    {
                        child.Deactivate();
                    }
                }
            }

            if (rpMasterTitlebar.SelectedIndex == 3)
            {
                await OpenSettingsViewAsync();
            }
        }

        private async Task<SettingsPage> OpenSettingsViewAsync()
        {
            var view = SettingsView;
            if (view == null)
            {
                view = (SettingsPage)FindName(nameof(SettingsView));
                view.DataContext = ViewModel.Settings;
                view.MasterDetail = MasterDetail;
                ViewModel.Settings.Delegate = view;
                UpdateNavigationInsets();
                Logs.PushDiagnostics.Write("settings.view", "stage=first_load");
            }

            await ViewModel.Settings.EnsureProfileAsync();
            return view;
        }

        private void UpdateHeader()
        {
            ChatsDestination.IsChecked = rpMasterTitlebar.SelectedIndex == 0;
            ContactsDestination.IsChecked = rpMasterTitlebar.SelectedIndex == 1;
            CallsDestination.IsChecked = rpMasterTitlebar.SelectedIndex == 2;
            SettingsDestination.IsChecked = rpMasterTitlebar.SelectedIndex == 3;

            ChatsOptions.Visibility = rpMasterTitlebar.SelectedIndex == 0 ? Visibility.Visible : Visibility.Collapsed;
            ContactsOptions.Visibility = rpMasterTitlebar.SelectedIndex == 1 ? Visibility.Visible : Visibility.Collapsed;
            SettingsOptions.Visibility = rpMasterTitlebar.SelectedIndex == 3 ? Visibility.Visible : Visibility.Collapsed;

            var searchText = rpMasterTitlebar.SelectedIndex == 3 ? Strings.Resources.SearchInSettings : Strings.Resources.Search;
            SearchField.PlaceholderText = searchText;

            switch (rpMasterTitlebar.SelectedIndex)
            {
                case 0:
                    PrimaryHeading.Text = ViewModel.Folder?.Items?.ChatList is ChatListArchive ? Strings.Resources.ArchivedChats : "Khoilegram";
                    break;
                case 1:
                    PrimaryHeading.Text = Strings.Resources.Contacts;
                    break;
                case 2:
                    PrimaryHeading.Text = Strings.Resources.Calls;
                    break;
                case 3:
                    PrimaryHeading.Text = Strings.Resources.Settings;
                    break;
            }
#if MODERN_TDLIB
            UpdateStoryPresentation();
#endif
        }

        #region Search

        private bool _searchCollapsed = true;
        private int _searchRevision;
        private ScrollViewer _searchResultsScroll;

        private void ShowHideSearch(bool show)
        {
            if (_searchCollapsed == !show)
            {
                return;
            }

            _searchCollapsed = !show;
            DialogsPanel.Visibility = show ? Visibility.Collapsed : Visibility.Visible;
            DialogsSearchPanel.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
        }

        private async void Search_Click(object sender, RoutedEventArgs e)
        {
            MainHeader.Visibility = Visibility.Collapsed;
            SearchChrome.Visibility = Visibility.Visible;
            rpMasterTitlebar.IsLocked = true;
            UpdateBackButtonVisibility();
            UpdatePrimaryChrome();

            SearchField.Focus(FocusState.Keyboard);
            await RefreshSearchAsync();
        }

        private void CloseSearch_Click(object sender, RoutedEventArgs e)
        {
            CloseSearch();
        }

        private void CloseSearch()
        {
            MainHeader.Visibility = Visibility.Visible;
            SearchChrome.Visibility = Visibility.Collapsed;
            SearchField.Text = string.Empty;
            UpdateBackButtonVisibility();
            UpdatePrimaryChrome();

            rpMasterTitlebar.IsLocked = ViewModel.Folder != null;
            SearchReset();
        }

        private async void Search_TextChanged(object sender, TextChangedEventArgs e)
        {
            if (SearchChrome.Visibility != Visibility.Visible)
            {
                return;
            }

            var revision = ++_searchRevision;
            if (rpMasterTitlebar.SelectedIndex == 0)
            {
                SearchEmptyLabel.Visibility = Visibility.Collapsed;
                SearchMoreMessages.Visibility = Visibility.Collapsed;
            }
            if (!string.IsNullOrWhiteSpace(SearchField.Text))
            {
                await Task.Delay(Constants.TypingTimeout);
            }

            if (IsCurrentSearch(revision))
            {
                await RefreshSearchAsync();
            }
        }

        private bool IsCurrentSearch(int revision)
        {
            return _searchRevision == revision && SearchChrome.Visibility == Visibility.Visible;
        }

        private async Task RefreshSearchAsync()
        {
            var query = SearchField.Text;

            if (rpMasterTitlebar.SelectedIndex == 0)
            {
                await RefreshChatSearchAsync(query);
            }
            else if (rpMasterTitlebar.SelectedIndex == 1)
            {
                var empty = string.IsNullOrWhiteSpace(query);
                ContactsSearchEmptyLabel.Visibility = Visibility.Collapsed;
                ContactsPanel.Visibility = empty ? Visibility.Visible : Visibility.Collapsed;
                var items = ViewModel.Contacts.Search = empty ? null : new SearchUsersCollection(ViewModel.ProtoService, query);
                if (items == null)
                {
                    return;
                }

                var revision = _searchRevision;
                await items.LoadMoreItemsAsync(0);
                for (uint phase = 1; phase <= 2 && IsCurrentSearch(revision) && ReferenceEquals(items, ViewModel.Contacts.Search); phase++)
                {
                    await items.LoadMoreItemsAsync(phase);
                }

                if (IsCurrentSearch(revision) && ReferenceEquals(items, ViewModel.Contacts.Search) && !items.Any(group => group.Count > 0))
                {
                    ContactsSearchEmptyLabel.Visibility = Visibility.Visible;
                }
            }
            else if (rpMasterTitlebar.SelectedIndex == 3)
            {
                var empty = string.IsNullOrWhiteSpace(query);
                SettingsView.Visibility = empty ? Visibility.Visible : Visibility.Collapsed;
                if (empty)
                {
                    ViewModel.Settings.Results.Clear();
                    SettingsSearchEmptyLabel.Visibility = Visibility.Collapsed;
                }
                else
                {
                    ViewModel.Settings.Search(query);
                    SettingsSearchEmptyLabel.Visibility = ViewModel.Settings.Results.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
                }
            }
        }

        private async Task RefreshChatSearchAsync(string query)
        {
            var revision = ++_searchRevision;
            query = query.Trim();
            ShowHideSearch(true);
            SearchEmptyLabel.Visibility = Visibility.Collapsed;
            SearchMoreMessages.Visibility = Visibility.Collapsed;

            var filters = ViewModel.Chats.SearchFilters.ToArray();
            var showRecent = filters.Length == 0 && string.IsNullOrWhiteSpace(query);
            SearchProgress.Visibility = showRecent ? Visibility.Collapsed : Visibility.Visible;
            IAsyncOperation<LoadMoreItemsResult> recentLoad = null;
            if (!showRecent)
            {
                ViewModel.Chats.TopChats = null;
            }
            else if (ViewModel.Chats.TopChats == null)
            {
                var recent = ViewModel.Chats.TopChats = new TopChatsCollection(ViewModel.ProtoService, new TopChatCategoryUsers(), 30);
                recentLoad = recent.LoadMoreItemsAsync(0);
            }

            var items = new SearchChatsCollection(ViewModel.ProtoService, query, filters);
            await items.LoadMoreItemsAsync(0);
            if (!IsCurrentSearch(revision))
            {
                return;
            }

            ViewModel.Chats.Search = items;
            if (showRecent)
            {
                await items.LoadMoreItemsAsync(1);
                if (recentLoad != null)
                {
                    await recentLoad;
                }
                return;
            }

            for (uint phase = 1; phase <= 4 && IsCurrentSearch(revision); phase++)
            {
                await items.LoadMoreItemsAsync(phase);
            }

            if (IsCurrentSearch(revision))
            {
                UpdateSearchResultsStatus(items);
            }
        }

        private void DialogsSearchListView_Loaded(object sender, RoutedEventArgs e)
        {
            _searchResultsScroll = DialogsSearchListView.GetScrollViewer();
            if (_searchResultsScroll != null)
            {
                _searchResultsScroll.ViewChanged += SearchResults_ViewChanged;
            }
        }

        private void DialogsSearchListView_Unloaded(object sender, RoutedEventArgs e)
        {
            if (_searchResultsScroll != null)
            {
                _searchResultsScroll.ViewChanged -= SearchResults_ViewChanged;
                _searchResultsScroll = null;
            }
        }

        private async void SearchResults_ViewChanged(object sender, ScrollViewerViewChangedEventArgs e)
        {
            if (sender is ScrollViewer scroll && !e.IsIntermediate && scroll.ScrollableHeight > 0 &&
                scroll.ScrollableHeight - scroll.VerticalOffset < 96 && ViewModel.Chats.Search?.HasMoreMessages == true &&
                !ViewModel.Chats.Search.MessageSearchFailed)
            {
                await LoadMoreSearchMessagesAsync();
            }
        }

        private async void SearchMoreMessages_Click(object sender, RoutedEventArgs e)
        {
            await LoadMoreSearchMessagesAsync();
        }

        private async Task LoadMoreSearchMessagesAsync()
        {
            var items = ViewModel.Chats.Search;
            var revision = _searchRevision;
            if (!IsCurrentSearch(revision) || items == null || items.IsLoadingMessages ||
                items.Query != SearchField.Text.Trim() || SearchMoreMessages.Visibility != Visibility.Visible)
            {
                return;
            }

            SearchProgress.Visibility = Visibility.Visible;
            SearchMoreMessages.Visibility = Visibility.Collapsed;
            await items.LoadMessagePageAsync();
            if (IsCurrentSearch(revision) && ReferenceEquals(ViewModel.Chats.Search, items))
            {
                UpdateSearchResultsStatus(items);
            }
        }

        private void UpdateSearchResultsStatus(SearchChatsCollection items)
        {
            SearchProgress.Visibility = Visibility.Collapsed;
            SearchEmptyLabel.Text = items.MessageSearchFailed ? Strings.Resources.ErrorOccurred : Strings.Resources.NoResult;
            SearchEmptyLabel.Visibility = items.Local.Count + items.Remote.Count + items.Messages.Count == 0
                ? Visibility.Visible : Visibility.Collapsed;
            SearchMoreMessages.Content = items.MessageSearchFailed ? Strings.Resources.Retry
                : LocaleService.Current.GetString("Additional.ReactionDetailsMore");
            SearchMoreMessages.Visibility = items.HasMoreMessages || items.MessageSearchFailed ? Visibility.Visible : Visibility.Collapsed;
        }

        private void SearchReset()
        {
            _searchRevision++;
            //DialogsPanel.Visibility = Visibility.Visible;
            ShowHideSearch(false);
            SearchEmptyLabel.Visibility = Visibility.Collapsed;
            SearchProgress.Visibility = Visibility.Collapsed;
            SearchMoreMessages.Visibility = Visibility.Collapsed;
            ContactsSearchEmptyLabel.Visibility = Visibility.Collapsed;
            SettingsSearchEmptyLabel.Visibility = Visibility.Collapsed;
            ContactsPanel.Visibility = Visibility.Visible;
            if (SettingsView != null)
            {
                SettingsView.Visibility = Visibility.Visible;
            }

            ViewModel.Chats.SearchFilters.Clear();
            ViewModel.Chats.TopChats = null;
            ViewModel.Chats.Search = null;
            ViewModel.Contacts.Search = null;
            ViewModel.Settings.Results.Clear();
        }

        private async void Search_KeyDown(object sender, KeyRoutedEventArgs e)
        {
            if (e.Key == Windows.System.VirtualKey.Escape)
            {
                e.Handled = true;
                CloseSearch();
                return;
            }

            if (rpMasterTitlebar.SelectedIndex == 3)
            {
                if (e.Key == Windows.System.VirtualKey.Enter && ViewModel.Settings.Results.FirstOrDefault() is SettingsSearchEntry entry)
                {
                    ViewModel.Settings.NavigateCommand.Execute(entry);
                    e.Handled = true;
                }

                return;
            }

            if (rpMasterTitlebar.SelectedIndex == 0 && e.Key == Windows.System.VirtualKey.Back &&
                SearchField.SelectionStart == 0 && SearchField.SelectionLength == 0 && ViewModel.Chats.SearchFilters.Count > 0)
            {
                e.Handled = true;
                ViewModel.Chats.SearchFilters.RemoveAt(ViewModel.Chats.SearchFilters.Count - 1);
                await RefreshChatSearchAsync(SearchField.Text);
                return;
            }

            var activePanel = rpMasterTitlebar.SelectedIndex == 0 ? DialogsPanel : ContactsPanel;
            var activeList = rpMasterTitlebar.SelectedIndex == 0 ? DialogsSearchListView : ContactsSearchListView;
            var activeResults = rpMasterTitlebar.SelectedIndex == 0 ? ChatsResults : ContactsResults;

            if (activePanel.Visibility == Visibility.Visible)
            {
                return;
            }

            if (rpMasterTitlebar.SelectedIndex == 0 && ViewModel.Chats.Search?.Query != SearchField.Text.Trim())
            {
                return;
            }

            if (e.Key == Windows.System.VirtualKey.Up || e.Key == Windows.System.VirtualKey.Down)
            {
                var index = e.Key == Windows.System.VirtualKey.Up ? -1 : 1;
                var next = activeList.SelectedIndex + index;
                if (next >= 0 && next < activeResults?.View.Count)
                {
                    activeList.SelectedIndex = next;
                    activeList.ScrollIntoView(activeList.SelectedItem);
                }

                e.Handled = true;
            }
            else if (e.Key == Windows.System.VirtualKey.Enter)
            {
                var index = Math.Max(activeList.SelectedIndex, 0);
                var container = activeList.ContainerFromIndex(index) as ListViewItem;
                if (container != null)
                {
                    var peer = new ListViewItemAutomationPeer(container);
                    var invokeProv = peer.GetPattern(PatternInterface.Invoke) as IInvokeProvider;
                    invokeProv.Invoke();
                }

                e.Handled = true;
            }
        }

#endregion

        private void Lock_Click(object sender, RoutedEventArgs e)
        {
            if (!ViewModel.Passcode.IsEnabled)
            {
                return;
            }

            Lock.IsChecked = !Lock.IsChecked;

            if (Lock.IsChecked == true)
            {
                ViewModel.Passcode.Lock();

                if (UIViewSettings.GetForCurrentView().UserInteractionMode == UserInteractionMode.Mouse)
                {
                    App.ShowPasscode();
                }

                Automation.SetToolTip(Lock, Strings.Resources.AccDescrPasscodeUnlock);
            }
            else
            {
                Automation.SetToolTip(Lock, Strings.Resources.AccDescrPasscodeLock);
            }
        }

        private async void EditPhoto_Click(object sender, RoutedEventArgs e)
        {
            var settings = await OpenSettingsViewAsync();
            settings.EditPhoto_Click(sender, e);
        }

        private void OnUpdate(object sender, EventArgs e)
        {
            Bindings.Update();
        }

        private void DialogsSearchListView_ChoosingItemContainer(ListViewBase sender, ChoosingItemContainerEventArgs args)
        {
            if (args.ItemContainer == null)
            {
                args.ItemContainer = new TextListViewItem();
                args.ItemContainer.Style = DialogsSearchListView.ItemContainerStyle;
            }

            args.ItemContainer.ContentTemplate = DialogsSearchListView.ItemTemplateSelector.SelectTemplate(args.Item, args.ItemContainer);
            args.IsContainerPrepared = true;
        }

        private void DialogsSearchListView_ContainerContentChanging(ListViewBase sender, ContainerContentChangingEventArgs args)
        {
            if (args.Item is SearchResult result)
            {
                var content = args.ItemContainer.ContentTemplateRoot as Grid;
                if (content == null)
                {
                    return;
                }

                if (args.Phase == 0)
                {
                    var grid = content.Children[1] as Grid;

                    var title = grid.Children[0] as TextBlock;
                    title.Style = App.Current.Resources[result?.Chat?.Type is ChatTypeSecret ? "SecretBodyTextBlockStyle" : "BodyTextBlockStyle"] as Style;

                    if (result.Chat != null)
                    {
                        title.Text = ViewModel.ProtoService.GetTitle(result.Chat);
                    }
                    else if (result.User != null)
                    {
                        title.Text = result.User.GetFullName();
                    }

                    var verified = grid.Children[1] as FrameworkElement;

                    if (result.User != null || result.Chat.Type is ChatTypePrivate || result.Chat.Type is ChatTypeSecret)
                    {
                        var user = result.User ?? ViewModel.ProtoService.GetUser(result.Chat);
                        verified.Visibility = user != null && ModernTdlibCompatibility.GetUserIsVerified(user) ? Visibility.Visible : Visibility.Collapsed;
                    }
                    else if (result.Chat != null && result.Chat.Type is ChatTypeSupergroup supergroup)
                    {
                        var group = ViewModel.ProtoService.GetSupergroup(supergroup.SupergroupId);
                        verified.Visibility = group != null && ModernTdlibCompatibility.GetSupergroupIsVerified(group) ? Visibility.Visible : Visibility.Collapsed;
                    }
                    else
                    {
                        verified.Visibility = Visibility.Collapsed;
                    }
                }
                else if (args.Phase == 1)
                {
                    var subtitle = content.Children[2] as TextBlock;
                    if (result.User != null || result.Chat != null && (result.Chat.Type is ChatTypePrivate privata || result.Chat.Type is ChatTypeSecret))
                    {
                        var user = result.User ?? ViewModel.ProtoService.GetUser(result.Chat);
                        if (result.IsPublic)
                        {
                            subtitle.Text = $"@{user.GetUsername()}";
                        }
                        else
                        {
                            subtitle.Text = LastSeenConverter.GetLabel(user, true);
                        }
                    }
                    else if (result.Chat != null && result.Chat.Type is ChatTypeSupergroup super)
                    {
                        var supergroup = ViewModel.ProtoService.GetSupergroup(super.SupergroupId);
                        if (result.IsPublic)
                        {
                            if (supergroup.MemberCount > 0)
                            {
                                subtitle.Text = string.Format("@{0}, {1}", supergroup.GetUsername(), Locale.Declension(supergroup.IsChannel ? "Subscribers" : "Members", supergroup.MemberCount));
                            }
                            else
                            {
                                subtitle.Text = $"@{supergroup.GetUsername()}";
                            }
                        }
                        else if (supergroup.MemberCount > 0)
                        {
                            subtitle.Text = Locale.Declension(supergroup.IsChannel ? "Subscribers" : "Members", supergroup.MemberCount);
                        }
                        else
                        {
                            subtitle.Text = string.Empty;
                        }
                    }
                    else
                    {
                        subtitle.Text = string.Empty;
                    }

                    if (ApiInfo.CanUseTextHighlighters)
                    {
                        if (subtitle.Text.StartsWith($"@{result.Query}", StringComparison.OrdinalIgnoreCase))
                        {
                            var highligher = new TextHighlighter();
                            highligher.Foreground = new SolidColorBrush(Colors.Red);
                            highligher.Background = new SolidColorBrush(Colors.Transparent);
                            highligher.Ranges.Add(new Windows.UI.Xaml.Documents.TextRange { StartIndex = 1, Length = result.Query.Length });

                            subtitle.TextHighlighters.Add(highligher);
                        }
                        else
                        {
                            subtitle.TextHighlighters.Clear();
                        }
                    }
                }
                else if (args.Phase == 2)
                {
                    var photo = content.Children[0] as ProfilePicture;
                    if (result.Chat != null)
                    {
                        photo.Source = PlaceholderHelper.GetChat(ViewModel.ProtoService, result.Chat, 36);
                    }
                    else if (result.User != null)
                    {
                        photo.Source = PlaceholderHelper.GetUser(ViewModel.ProtoService, result.User, 36);
                    }
                }

                if (args.Phase < 2)
                {
                    args.RegisterUpdateCallback(DialogsSearchListView_ContainerContentChanging);
                }
            }
            else if (args.Item is Message message)
            {
                var content = args.ItemContainer.ContentTemplateRoot as ChatCell;
                if (content == null)
                {
                    return;
                }

                content.UpdateMessage(ViewModel.ProtoService, ViewModel.Chats, message, ViewModel.Chats.Search?.Query);
            }

            args.Handled = true;
        }

        private void UsersListView_ChoosingItemContainer(ListViewBase sender, ChoosingItemContainerEventArgs args)
        {
            if (args.ItemContainer == null)
            {
                args.ItemContainer = new TextListViewItem();
                args.ItemContainer.Style = UsersListView.ItemContainerStyle;
                args.ItemContainer.ContentTemplate = UsersListView.ItemTemplate;
            }

            args.IsContainerPrepared = true;
        }

        private void UsersListView_ContainerContentChanging(ListViewBase sender, ContainerContentChangingEventArgs args)
        {
            if (args.InRecycleQueue)
            {
                //var photo = content.Children[0] as ProfilePicture;
                //photo.Source = null;

                return;
            }

            var content = args.ItemContainer.ContentTemplateRoot as Grid;
            if (content == null || !(args.Item is User user))
            {
                return;
            }

            if (args.Phase == 0)
            {
                ResizeContactRow(content, SettingsService.Current.Appearance.ChatListTextScale / 100d);
                var title = content.Children[1] as TextBlock;
                title.Text = user.GetFullName();
            }
            else if (args.Phase == 1)
            {
                var subtitle = content.Children[2] as TextBlock;
                subtitle.Text = LastSeenConverter.GetLabel(user, false);
                subtitle.Foreground = App.Current.Resources[user.Status is UserStatusOnline ? "SystemControlForegroundAccentBrush" : "SystemControlForegroundBaseMediumBrush"] as Brush;
            }
            else if (args.Phase == 2)
            {
                var photo = content.Children[0] as ProfilePicture;
                photo.Source = PlaceholderHelper.GetUser(ViewModel.ProtoService, user, 46);
            }

            if (args.Phase < 2)
            {
                args.RegisterUpdateCallback(UsersListView_ContainerContentChanging);
            }

            args.Handled = true;
        }

        private void Settings_ContainerContentChanging(ListViewBase sender, ContainerContentChangingEventArgs args)
        {
            if (args.InRecycleQueue)
            {
                return;
            }

            string GetPath(SettingsSearchEntry item)
            {
                if (item.Parent != null)
                {
                    return GetPath(item.Parent) + " > " + item.Text;
                }

                return item.Text;
            }

            var entry = args.Item as SettingsSearchEntry;
            var button = args.ItemContainer.ContentTemplateRoot as BadgeButton;
            button.Command = ViewModel.Settings.NavigateCommand;
            button.CommandParameter = entry;

            button.Content = entry.Text;
            button.Glyph = entry.Glyph ?? string.Empty;

            if (entry.Parent == null)
            {
                button.Badge = null;
                button.BadgeVisibility = Visibility.Collapsed;
            }
            else
            {
                button.Badge = GetPath(entry.Parent);
                button.BadgeVisibility = Visibility.Visible;
            }

            args.Handled = true;
        }

        private void ContactsSearchListView_ContainerContentChanging(ListViewBase sender, ContainerContentChangingEventArgs args)
        {
            if (args.InRecycleQueue)
            {
                //var photo = content.Children[0] as ProfilePicture;
                //photo.Source = null;

                return;
            }

            if (!(args.Item is SearchResult result))
            {
                return;
            }

            var chat = result.Chat;
            var user = result.User ?? ViewModel.ProtoService.GetUser(chat);

            if (user == null)
            {
                return;
            }

            var content = args.ItemContainer.ContentTemplateRoot as Grid;
            if (content == null)
            {
                return;
            }

            if (args.Phase == 0)
            {
                ResizeContactRow(content, SettingsService.Current.Appearance.ChatListTextScale / 100d);
                var title = content.Children[1] as TextBlock;
                title.Text = user.GetFullName();
            }
            else if (args.Phase == 1)
            {
                var subtitle = content.Children[2] as TextBlock;
                if (result.IsPublic)
                {
                    subtitle.Text = $"@{user.GetUsername()}";
                }
                else
                {
                    subtitle.Text = LastSeenConverter.GetLabel(user, true);
                }

                subtitle.Foreground = App.Current.Resources[!result.IsPublic && user.Status is UserStatusOnline
                    ? "SystemControlForegroundAccentBrush" : "SystemControlForegroundBaseMediumBrush"] as Brush;

                if (ApiInfo.CanUseTextHighlighters)
                {
                    subtitle.TextHighlighters.Clear();
                    if (!string.IsNullOrEmpty(result.Query) && subtitle.Text.StartsWith($"@{result.Query}", StringComparison.OrdinalIgnoreCase))
                    {
                        var highlighter = new TextHighlighter();
                        highlighter.Foreground = App.Current.Resources["SystemControlForegroundAccentBrush"] as Brush;
                        highlighter.Background = new SolidColorBrush(Colors.Transparent);
                        highlighter.Ranges.Add(new Windows.UI.Xaml.Documents.TextRange { StartIndex = 1, Length = result.Query.Length });

                        subtitle.TextHighlighters.Add(highlighter);
                    }
                }
            }
            else if (args.Phase == 2)
            {
                var photo = content.Children[0] as ProfilePicture;
                photo.Source = PlaceholderHelper.GetUser(ViewModel.ProtoService, user, 46);
            }

            if (args.Phase < 2)
            {
                args.RegisterUpdateCallback(ContactsSearchListView_ContainerContentChanging);
            }

            args.Handled = true;
        }

        private void TopChats_ContainerContentChanging(ListViewBase sender, ContainerContentChangingEventArgs args)
        {
            if (args.InRecycleQueue)
            {
                return;
            }

            var content = args.ItemContainer.ContentTemplateRoot as StackPanel;
            var chat = args.Item as Chat;

            args.ItemContainer.Tag = chat;
            content.Tag = chat;

            var grid = content.Children[0] as Grid;

            var photo = grid.Children[0] as ProfilePicture;
            var title = content.Children[1] as TextBlock;

            photo.Source = PlaceholderHelper.GetChat(ViewModel.ProtoService, chat, 48);
            title.Text = ViewModel.ProtoService.GetTitle(chat, true);

            var badge = grid.Children[1] as Border;
            var text = badge.Child as TextBlock;

            badge.Visibility = chat.UnreadCount > 0 ? Visibility.Visible : Visibility.Collapsed;
            text.Text = chat.UnreadCount.ToString();

            var user = ViewModel.CacheService.GetUser(chat);
            if (user != null)
            {
                var online = grid.Children[2] as Border;
                online.Visibility = user.Status is UserStatusOnline ? Visibility.Visible : Visibility.Collapsed;
            }
        }

        private void Calls_ContainerContentChanging(ListViewBase sender, ContainerContentChangingEventArgs args)
        {
            if (args.InRecycleQueue)
            {
                return;
            }

            var content = args.ItemContainer.ContentTemplateRoot as CallCell;
            var call = args.Item as TLCallGroup;

            args.ItemContainer.Tag = call;
            content.Tag = call;

            content.ApplyTextScale(SettingsService.Current.Appearance.ChatListTextScale / 100d);
            content.UpdateCall(ViewModel.ProtoService, call);
        }

        private string FormatPrimaryUnread(int count) => count > 99 ? "99+" : count.ToString();

        private void Accounts_Click(object sender, RoutedEventArgs e)
        {
            if (sender is FrameworkElement anchor)
            {
                Root?.ShowAccountSwitcher(anchor);
            }
        }

        private async void MyProfile_Click(object sender, RoutedEventArgs e)
        {
            var userId = ViewModel.CacheService.Options.MyId;
            if (userId == 0) return;

            var response = await ViewModel.ProtoService.SendAsync(new CreatePrivateChat(userId, false));
            if (response is Chat chat && !_unloaded)
                MasterDetail.NavigationService.Navigate(typeof(ProfilePage), chat.Id);
        }

        private object _lastPrimaryTab;
        private long _lastPrimaryTap;

        private void PrimaryAction_Click(object sender, RoutedEventArgs e)
        {
            if (sender is FrameworkElement action && action.Tag is string tag &&
                Enum.TryParse(tag, out RootDestination destination))
            {
                var now = System.Diagnostics.Stopwatch.GetTimestamp();
                var twice = ReferenceEquals(sender, _lastPrimaryTab)
                    && now - _lastPrimaryTap <= System.Diagnostics.Stopwatch.Frequency / 2;
                _lastPrimaryTab = twice ? null : sender;
                _lastPrimaryTap = now;
                var index = sender == ChatsDestination ? 0 : sender == ContactsDestination ? 1
                    : sender == CallsDestination ? 2 : sender == SettingsDestination ? 3 : -1;
                if (index >= 0 && index == rpMasterTitlebar.SelectedIndex)
                {
                    if (twice)
                    {
                        ScrollViewer scroll;
                        switch (index)
                        {
                            case 0:
                                scroll = DialogsPanel.Visibility == Visibility.Visible
                                    ? ChatsList.GetScrollViewer() : DialogsSearchListView.GetScrollViewer();
                                break;
                            case 1:
                                scroll = ContactsPanel.Visibility == Visibility.Visible
                                    ? UsersListView.GetScrollViewer() : ContactsSearchListView.GetScrollViewer();
                                break;
                            case 2: scroll = CallsListView.GetScrollViewer(); break;
                            default: scroll = SettingsView?.FindName("ScrollingHost") as ScrollViewer; break;
                        }
                        scroll?.ChangeView(null, 0, null, !ApiInfo.IsFullExperience);
                    }
                    // A first tap must preserve the selected chat folder.
                    return;
                }
                NavigationView_ItemClick(destination);
            }
        }

        public async void NavigationView_ItemClick(RootDestination destination)
        {
            if (destination == RootDestination.NewChat)
            {
                MasterDetail.NavigationService.Navigate(typeof(BasicGroupCreateStep1Page));
            }
            else if (destination == RootDestination.NewSecretChat)
            {
                ViewModel.CreateSecretChatCommand.Execute();
            }
            else if (destination == RootDestination.NewChannel)
            {
                MasterDetail.NavigationService.Navigate(typeof(ChannelCreateStep1Page));
            }
            else if (destination == RootDestination.Chats)
            {
                if (FolderPanel.Visibility == Visibility.Visible)
                {
                    SetFolder(new ChatListMain());
                }

                rpMasterTitlebar.SelectedIndex = 0;
                MasterDetail.Push(true);
            }
            else if (destination == RootDestination.Contacts)
            {
                rpMasterTitlebar.SelectedIndex = 1;
                MasterDetail.Push(true);
            }
            else if (destination == RootDestination.Calls)
            {
                rpMasterTitlebar.SelectedIndex = 2;
                MasterDetail.Push(true);
            }
            else if (destination == RootDestination.Settings)
            {
                rpMasterTitlebar.SelectedIndex = 3;
                MasterDetail.Push(true);
            }
            else if (destination == RootDestination.InviteFriends)
            {
                MasterDetail.NavigationService.Navigate(typeof(InvitePage));
            }
            else if (destination == RootDestination.SavedMessages)
            {
                var response = await ViewModel.ProtoService.SendAsync(new CreatePrivateChat(ViewModel.CacheService.Options.MyId, false));
                if (response is Chat chat)
                {
                    MasterDetail.NavigationService.NavigateToChat(chat, force: false);
                }
            }
        }

        private void Arrow_Click(object sender, RoutedEventArgs e)
        {
            var scrollViewer = ChatsList.GetScrollViewer();
            if (scrollViewer != null)
            {
                scrollViewer.ChangeView(null, 0, null);
            }
        }

        private void Proxy_Click(object sender, RoutedEventArgs e)
        {
            MasterDetail.NavigationService.Navigate(typeof(SettingsProxiesPage));
        }

        private void ChatBackgroundPresenter_Loading(FrameworkElement sender, object args)
        {
            if (sender is ChatBackgroundPresenter presenter)
            {
                presenter.Update(ViewModel.SessionId, ViewModel.ProtoService, ViewModel.Aggregator);
            }
        }

        private void ChatsNearby_Click(object sender, RoutedEventArgs e)
        {
#if !MODERN_TDLIB
            MasterDetail.NavigationService.Navigate(typeof(ChatsNearbyPage));
#else
            Khoilegram.Logs.PushDiagnostics.Write("chats_nearby.disabled", "result=unsupported;feature=experimental_tdlib");
#endif
        }

        private void LogOut_Click(object sender, RoutedEventArgs e)
        {
            MasterDetail.NavigationService.Navigate(typeof(LogOutPage));
        }

        private async void EditName_Click(object sender, RoutedEventArgs e)
        {
            var settings = await OpenSettingsViewAsync();
            settings.EditName_Click(sender, e);
        }

        private ChatFilterViewModel ConvertFilter(ChatFilterViewModel filter)
        {
            ShowHideTopTabs(!ViewModel.Chats.Settings.IsLeftTabsEnabled && ViewModel.Filters.Count > 0);
            ShowHideLeftTabs(ViewModel.Chats.Settings.IsLeftTabsEnabled && ViewModel.Filters.Count > 0);
            ShowHideArchive(filter == null || filter.ChatList is ChatListMain);

            UpdateBackButtonVisibility();
            UpdatePrimaryChrome();

            return filter;
        }

        private void ConvertFilterBack(object obj)
        {
            if (obj is ChatFilterViewModel filter)
            {
                ViewModel.SelectedFilter = filter;
                ConvertFilter(filter);
            }
        }

        private void SetFolder(ChatList chatList)
        {
            ViewModel.SetFolder(chatList);
            var showArchive = ViewModel.Folder != null;
            rpMasterTitlebar.IsLocked = showArchive;
            ChatsPanel.Visibility = showArchive ? Visibility.Collapsed : Visibility.Visible;
            FolderPanel.Visibility = showArchive ? Visibility.Visible : Visibility.Collapsed;

            UpdateBackButtonVisibility();
            UpdateHeader();
            UpdatePrimaryChrome();
        }

        public void ArchivedChats_Click(object sender, RoutedEventArgs e)
        {
            SetFolder(new ChatListArchive());
        }

        private void ChatFilter_ContextRequested(UIElement sender, ContextRequestedEventArgs args)
        {
            if (ViewModel == null)
            {
                return;
            }

            var flyout = new MenuFlyout();

            var element = sender as FrameworkElement;
            var filter = ChatFilters?.ItemFromContainer(sender) as ChatFilterViewModel;

            if (filter == null)
            {
                filter = ChatFiltersSide.ItemFromContainer(sender) as ChatFilterViewModel;
            }

            if (filter.ChatFilterId == Constants.ChatListMain)
            {
                flyout.CreateFlyoutItem(ViewModel.FilterEditCommand, filter, Strings.Resources.FilterEditAll, new FontIcon { Glyph = Icons.Edit });
                flyout.CreateFlyoutItem(ViewModel.FilterMarkAsReadCommand, filter, Strings.Resources.MarkAsRead, new FontIcon { Glyph = Icons.MarkAsRead });
            }
            else
            {
                flyout.CreateFlyoutItem(ViewModel.FilterEditCommand, filter, Strings.Resources.FilterEdit, new FontIcon { Glyph = Icons.Edit });
                flyout.CreateFlyoutItem(ViewModel.FilterMarkAsReadCommand, filter, Strings.Resources.MarkAsRead, new FontIcon { Glyph = Icons.MarkAsRead });
                flyout.CreateFlyoutItem(ViewModel.FilterAddCommand, filter, Strings.Resources.FilterAddChats, new FontIcon { Glyph = Icons.Add });
                flyout.CreateFlyoutSeparator();
                flyout.CreateFlyoutItem(ViewModel.FilterDeleteCommand, filter, Strings.Resources.Delete, new FontIcon { Glyph = Icons.Delete });
            }

            if (ApiInfo.CanUseNewFlyoutPlacementMode)
            {
                flyout.ShowAt(element, new FlyoutShowOptions { Placement = FlyoutPlacementMode.BottomEdgeAlignedLeft });
            }
            else
            {
                flyout.ShowAt(element);
            }
        }

        private void ArchivedChats_ContextRequested(UIElement sender, ContextRequestedEventArgs args)
        {
            var viewModel = ViewModel;
            if (viewModel == null)
            {
                return;
            }

            var flyout = new MenuFlyout();

            var element = sender as FrameworkElement;
            var chat = element.Tag as Chat;

            if (((TLViewModelBase)ViewModel).Settings.CollapseArchivedChats)
            {
                flyout.CreateFlyoutItem(new RelayCommand(ToggleArchive), Strings.Resources.AccDescrExpandPanel, new FontIcon { Glyph = Icons.Expand });
            }
            else
            {
                flyout.CreateFlyoutItem(new RelayCommand(ToggleArchive), Strings.Resources.AccDescrCollapsePanel, new FontIcon { Glyph = Icons.Collapse });
            }

            flyout.CreateFlyoutItem(ViewModel.FilterMarkAsReadCommand, Strings.Resources.MarkAllAsRead, new FontIcon { Glyph = Icons.MarkAsRead });

            args.ShowAt(flyout, element);
        }

        private async void ToggleArchive()
        {
            ViewModel.ToggleArchiveCommand.Execute();

            ArchivedChatsPanel.Visibility = Visibility.Visible;
            ArchivedChatsCompactPanel.Visibility = Visibility.Visible;

            await ArchivedChatsPanel.UpdateLayoutAsync();

            var show = !((TLViewModelBase)ViewModel).Settings.CollapseArchivedChats;

            var element = VisualTreeHelper.GetChild(ChatsList, 0) as UIElement;

            var presenter = ElementCompositionPreview.GetElementVisual(ArchivedChatsPresenter);
            var parent = ElementCompositionPreview.GetElementVisual(ChatsList);

            var chats = ElementCompositionPreview.GetElementVisual(element);
            var panel = ElementCompositionPreview.GetElementVisual(ArchivedChatsPanel);
            var compact = ElementCompositionPreview.GetElementVisual(ArchivedChatsCompactPanel);

            presenter.Clip = chats.Compositor.CreateInsetClip();
            parent.Clip = chats.Compositor.CreateInsetClip();

            var batch = chats.Compositor.CreateScopedBatch(CompositionBatchTypes.Animation);
            batch.Completed += (s, args) =>
            {
                chats.Offset = new Vector3();
                panel.Offset = new Vector3();
                compact.Offset = new Vector3();

                ArchivedChatsPanel.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
                ArchivedChatsCompactPanel.Visibility = show ? Visibility.Collapsed : Visibility.Visible;
                ChatsList.Margin = new Thickness();
            };

            var panelY = (float)ArchivedChatsPanel.ActualHeight;
            var compactY = (float)ArchivedChatsCompactPanel.ActualHeight;

            ChatsList.Margin = new Thickness(0, 0, 0, -(panelY - compactY));

            float y0, y1;

            if (show)
            {
                y0 = -(panelY - compactY);
                y1 = 0;
            }
            else
            {
                y0 = 0;
                y1 = -(panelY - compactY);
            }

            var offset0 = chats.Compositor.CreateVector3KeyFrameAnimation();
            offset0.InsertKeyFrame(0, new Vector3(0, y0, 0));
            offset0.InsertKeyFrame(1, new Vector3(0, y1, 0));
            chats.StartAnimation("Offset", offset0);

            var offset1 = chats.Compositor.CreateVector3KeyFrameAnimation();
            offset1.InsertKeyFrame(0, new Vector3(0, show ? 0 : compactY, 0));
            offset1.InsertKeyFrame(1, new Vector3(0, show ? compactY : 0, 0));
            compact.StartAnimation("Offset", offset1);

            var offset2 = chats.Compositor.CreateVector3KeyFrameAnimation();
            offset2.InsertKeyFrame(0, new Vector3(0, show ? -compactY : 0, 0));
            offset2.InsertKeyFrame(1, new Vector3(0, show ? 0 : -compactY, 0));
            panel.StartAnimation("Offset", offset2);

            batch.End();
        }

        private bool _archiveCollapsed;

        private async void ShowHideArchive(bool show)
        {
            if ((show && ArchivedChatsPresenter.Visibility == Visibility.Visible) || (!show && (ArchivedChatsPresenter.Visibility == Visibility.Collapsed || _archiveCollapsed)))
            {
                return;
            }

            if (show)
            {
                _archiveCollapsed = false;
            }
            else
            {
                _archiveCollapsed = true;
            }

            ArchivedChatsPresenter.Visibility = Visibility.Visible;
            await ArchivedChatsPanel.UpdateLayoutAsync();

            var element = VisualTreeHelper.GetChild(ChatsList, 0) as UIElement;

#if MODERN_TDLIB
            if (element == null)
            {
                // The chat list template is not realized yet, so there is nothing to
                // animate. Apply the end state directly instead of dereferencing a null
                // visual, which on this async void path would terminate the process.
                Logs.PushDiagnostics.Write("main.archive", $"step=show_hide;result=skipped;reason=visual_tree_not_realized;show={show}");

                ChatsList.Margin = new Thickness();

                if (!show)
                {
                    ArchivedChatsPresenter.Visibility = Visibility.Collapsed;
                }

                return;
            }
#endif

            var parent = ElementCompositionPreview.GetElementVisual(ChatsList);

            var chats = ElementCompositionPreview.GetElementVisual(element);
            var panel = ElementCompositionPreview.GetElementVisual(ArchivedChatsPanel);
            var compact = ElementCompositionPreview.GetElementVisual(ArchivedChatsCompactPanel);

            parent.Clip = chats.Compositor.CreateInsetClip();

            var batch = chats.Compositor.CreateScopedBatch(CompositionBatchTypes.Animation);
            batch.Completed += (s, args) =>
            {
                chats.Offset = new Vector3();
                ChatsList.Margin = new Thickness();

                if (show)
                {
                    _archiveCollapsed = false;
                }
                else
                {
                    ArchivedChatsPresenter.Visibility = Visibility.Collapsed;
                }
            };

            var y = (float)ArchivedChatsPresenter.ActualHeight;

            ChatsList.Margin = new Thickness(0, 0, 0, -y);

            float y0, y1;

            if (show)
            {
                y0 = -y;
                y1 = 0;
            }
            else
            {
                y0 = 0;
                y1 = -y;
            }

            var offset0 = chats.Compositor.CreateVector3KeyFrameAnimation();
            offset0.InsertKeyFrame(0, new Vector3(0, y0, 0));
            offset0.InsertKeyFrame(1, new Vector3(0, y1, 0));
            chats.StartAnimation("Offset", offset0);

            batch.End();
        }

        private void BackButton_Click(object sender, RoutedEventArgs e)
        {
            if (SearchChrome.Visibility == Visibility.Visible)
            {
                CloseSearch();
            }
            else if (rpMasterTitlebar.SelectedIndex > 0)
            {
                rpMasterTitlebar.SelectedIndex = 0;
            }
            else if (FolderPanel.Visibility == Visibility.Visible)
            {
                SetFolder(new ChatListMain());
            }
        }

#region Selection

        private void List_SelectionModeChanged(DependencyObject sender, DependencyProperty dp)
        {
            if (ViewModel.Chats.SelectionMode == ListViewSelectionMode.Multiple)
            {
                ShowHideManagePanel(true);
            }
            else
            {
                ShowHideManagePanel(false);
            }

            UpdatePrimaryChrome();
        }

        private void ShowHideManagePanel(bool show)
        {
            var manage = ElementCompositionPreview.GetElementVisual(ManagePanel);
            var info = ElementCompositionPreview.GetElementVisual(MainHeader);

            manage.StopAnimation("Offset");
            manage.StopAnimation("Opacity");
            info.StopAnimation("Offset");
            info.StopAnimation("Opacity");

            if ((show && MainHeader.Visibility == Visibility.Collapsed) || (!show && ManagePanel.Visibility == Visibility.Collapsed))
            {
                return;
            }

            manage.Offset = new Vector3(show ? -32 : 0, 0, 0);
            manage.Opacity = show ? 0 : 1;

            info.Offset = new Vector3(show ? 0 : 32, 0, 0);
            info.Opacity = show ? 1 : 0;

            var batch = manage.Compositor.CreateScopedBatch(CompositionBatchTypes.Animation);
            batch.Completed += (s, args) =>
            {
                manage.Offset = new Vector3(show ? 0 : -32, 0, 0);
                manage.Opacity = show ? 1 : 0;

                info.Offset = new Vector3(show ? 32 : 0, 0, 0);
                info.Opacity = show ? 0 : 1;

                if (show)
                {
                    MainHeader.Visibility = Visibility.Collapsed;
                    ManagePanel.Visibility = Visibility.Visible;
                }
                else
                {
                    MainHeader.Visibility = Visibility.Visible;
                    ManagePanel.Visibility = Visibility.Collapsed;

                    ViewModel.Chats.SelectedItems.Clear();
                }
            };

            var offset1 = manage.Compositor.CreateVector3KeyFrameAnimation();
            offset1.InsertKeyFrame(show ? 0 : 1, new Vector3(-32, 0, 0));
            offset1.InsertKeyFrame(show ? 1 : 0, new Vector3());

            var opacity1 = manage.Compositor.CreateScalarKeyFrameAnimation();
            opacity1.InsertKeyFrame(show ? 0 : 1, 0);
            opacity1.InsertKeyFrame(show ? 1 : 0, 1);

            var offset2 = manage.Compositor.CreateVector3KeyFrameAnimation();
            offset2.InsertKeyFrame(show ? 0 : 1, new Vector3());
            offset2.InsertKeyFrame(show ? 1 : 0, new Vector3(32, 0, 0));

            var opacity2 = manage.Compositor.CreateScalarKeyFrameAnimation();
            opacity2.InsertKeyFrame(show ? 0 : 1, 1);
            opacity2.InsertKeyFrame(show ? 1 : 0, 0);

            manage.StartAnimation("Offset", offset1);
            manage.StartAnimation("Opacity", opacity1);
            info.StartAnimation("Offset", offset2);
            info.StartAnimation("Opacity", opacity2);

            batch.End();

            if (show)
            {
                ManagePanel.Visibility = Visibility.Visible;
            }
            else
            {
                MainHeader.Visibility = Visibility.Visible;
            }
        }

        private void Manage_Click(object sender, RoutedEventArgs e)
        {
            if (ViewModel.Chats.SelectionMode != ListViewSelectionMode.Multiple)
            {
                ViewModel.Chats.SelectionMode = ListViewSelectionMode.Multiple;
            }
            else
            {
                ViewModel.Chats.SelectionMode = MasterDetail.CurrentState == MasterDetailState.Minimal
                    ? ListViewSelectionMode.None
                    : ListViewSelectionMode.Single;
            }
        }

        public void SetSelectionMode(bool enabled)
        {
            if (enabled)
            {
                ViewModel.Chats.SelectionMode = ListViewSelectionMode.Multiple;
            }
            else
            {
                ViewModel.Chats.SelectionMode = MasterDetail.CurrentState == MasterDetailState.Minimal
                    ? ListViewSelectionMode.None
                    : ListViewSelectionMode.Single;
            }
        }

        public void SetSelectedItem(Chat chat)
        {
            if (ViewModel.Chats.SelectionMode != ListViewSelectionMode.Multiple)
            {
                ChatsList.SelectedItem2 = chat;
            }
        }

        public void SetSelectedItems(IList<Chat> chats)
        {
            ChatsList.SetSelectedItems(null);

            //if (ViewModel.Chats.SelectionMode == ListViewSelectionMode.Multiple)
            //{
            //    foreach (var item in chats)
            //    {
            //        if (!ChatsList.SelectedItems.Contains(item))
            //        {
            //            ChatsList.SelectedItems.Add(item);
            //        }
            //    }

            //    foreach (Chat item in ChatsList.SelectedItems)
            //    {
            //        if (!chats.Contains(item))
            //        {
            //            ChatsList.SelectedItems.Remove(item);
            //        }
            //    }
            //}
        }

        public bool IsItemSelected(Chat chat)
        {
            return ViewModel.Chats.SelectedItems.Contains(chat);
        }

        private void UpdateManage()
        {
            if (ViewModel.Chats.SelectedItems.Count > 0)
            {
                var muted = ViewModel.Chats.SelectedItems.Any(x => ViewModel.CacheService.GetNotificationSettingsMuteFor(x) > 0);
                ManageMute.IconUri = MenuFlyoutHelper.NotificationIconUri(!muted);
                Automation.SetToolTip(ManageMute, muted ? Strings.Resources.UnmuteNotifications : Strings.Resources.MuteNotifications);

                var unread = ViewModel.Chats.SelectedItems.Any(x => x.IsUnread());
                ManageMark.IconUri = new Uri(unread
                    ? "ms-appx:///Assets/TelegramIos/ActionRead.png"
                    : "ms-appx:///Assets/TelegramIos/ActionUnread.png");
                Automation.SetToolTip(ManageMark, unread ? Strings.Resources.MarkAsRead : Strings.Resources.MarkAsUnread);

                ManageClear.IsEnabled = ViewModel.Chats.SelectedItems.All(x => ChatsList.DialogClear_Loaded(x));
            }
        }

#endregion

        private void Confetti_Completed(object sender, EventArgs e)
        {
            this.BeginOnUIThread(() =>
            {
                UnloadObject(Confetti);
            });
        }

        public static string GetFilterIcon(ChatListFilterFlags filter)
        {
            if (filter == ChatListFilterFlags.ExcludeMuted)
            {
                return Icons.Unmute;
            }
            else if (filter == ChatListFilterFlags.ExcludeRead)
            {
                return Icons.MarkAsUnread; //FontFamily = App.Current.Resources["TelegramThemeFontFamily"] as FontFamily };
            }
            else if (filter == ChatListFilterFlags.ExcludeArchived)
            {
                return Icons.Archive;
            }
            else if (filter == ChatListFilterFlags.IncludeContacts)
            {
                return Icons.Contact;
            }
            else if (filter == ChatListFilterFlags.IncludeNonContacts)
            {
                return Icons.Help;
            }
            else if (filter == ChatListFilterFlags.IncludeGroups)
            {
                return Icons.Group;
            }
            else if (filter == ChatListFilterFlags.IncludeChannels)
            {
                return Icons.Channel;
            }
            else if (filter == ChatListFilterFlags.IncludeBots)
            {
                return Icons.Bot;
            }

            return null;
        }

        private void ChatFilters_DragItemsStarting(object sender, DragItemsStartingEventArgs e)
        {
            var list = sender as TopNavView;
            if (list == null)
            {
                return;
            }

            if (e.Items.Count > 1 || e.Items[0] is ChatFilterViewModel filter && filter.ChatList is ChatListMain)
            {
                list.CanReorderItems = false;
                e.Cancel = true;
            }
            else
            {
                var items = ViewModel?.Filters;
                if (items == null || items.Count < 3)
                {
                    list.CanReorderItems = false;
                    e.Cancel = true;
                }
                else
                {
                    list.CanReorderItems = true;
                }
            }
        }

        private void ChatFilters_DragItemsCompleted(ListViewBase sender, DragItemsCompletedEventArgs args)
        {
            sender.CanReorderItems = false;

            if (args.DropResult == DataPackageOperation.Move && args.Items.Count == 1 && args.Items[0] is ChatFilterViewModel filter)
            {
                var items = ViewModel?.Filters;
                var index = items.IndexOf(filter);

                var compare = items[index > 0 ? index - 1 : index + 1];
                if (compare.ChatList is ChatListMain && index > 0)
                {
                    compare = items[index + 1];
                }

#if MODERN_TDLIB
                if (compare.ChatList is ChatListFolder)
                {
                    var chatFolderIds = items
                        .Where(x => x.ChatList is ChatListFolder)
                        .Select(x => x.ChatFilterId)
                        .ToList();
                    ViewModel.ProtoService.Send(new ReorderChatFolders(chatFolderIds, 0));
                }
#else
                if (compare.ChatList is ChatListFilter)
                {
                    ViewModel.ProtoService.Send(new ReorderChatFilters(items.Where(x => x.ChatList is ChatListFilter).Select(x => x.ChatFilterId).ToArray()));
                }
#endif
                else
                {
#if MODERN_TDLIB
                    ViewModel.Handle(new UpdateChatFilters { ChatFilters = ViewModel.CacheService.ChatFilters });
#else
                    ViewModel.Handle(new UpdateChatFilters(ViewModel.CacheService.ChatFilters));
#endif
                }
            }
        }

        private void ChatFilter_ItemClick(object sender, ItemClickEventArgs e)
        {
            rpMasterTitlebar.SelectedIndex = 0;

            if (MasterDetail.CurrentState == MasterDetailState.Minimal &&
                MasterDetail.NavigationService.CurrentPageType != typeof(BlankPage))
            {
                MasterDetail.NavigationService.GoBackAt(0);
            }
        }

        private async void SearchFilters_ItemClick(object sender, ItemClickEventArgs e)
        {
            if (e.ClickedItem is ISearchChatsFilter filter)
            {
                var filters = ViewModel.Chats.SearchFilters;
                var existing = filters.FirstOrDefault(item => item.GetType() == filter.GetType());
                if (existing != null)
                {
                    filters.Remove(existing);
                }
                filters.Add(filter);

                await RefreshChatSearchAsync(SearchField.Text);
            }
        }

        private async void RemoveSearchFilter_Click(object sender, RoutedEventArgs e)
        {
            if (sender is FrameworkElement element && element.DataContext is ISearchChatsFilter filter)
            {
                ViewModel.Chats.SearchFilters.Remove(filter);
                await RefreshChatSearchAsync(SearchField.Text);
            }
        }
    }

    public class HostedPage : Page
    {
        public UIElement Header
        {
            get { return (UIElement)GetValue(HeaderProperty); }
            set { SetValue(HeaderProperty, value); }
        }

        public static readonly DependencyProperty HeaderProperty =
            DependencyProperty.Register("Header", typeof(UIElement), typeof(HostedPage), new PropertyMetadata(null));
    }

    public class HostedUserControl : UserControl
    {
        public UIElement Header
        {
            get { return (UIElement)GetValue(HeaderProperty); }
            set { SetValue(HeaderProperty, value); }
        }

        public static readonly DependencyProperty HeaderProperty =
            DependencyProperty.Register("Header", typeof(UIElement), typeof(HostedUserControl), new PropertyMetadata(null));
    }
}
