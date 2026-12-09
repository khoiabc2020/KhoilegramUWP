using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Numerics;
using System.Reactive.Linq;
using Telegram.Td.Api;
using Khoilegram.Collections;
using Khoilegram.Common;
using Khoilegram.Controls;
using Khoilegram.Views.Popups;
using Khoilegram.Services;
using Khoilegram.Controls.Gallery;
using Khoilegram.Converters;
using Khoilegram.ViewModels;
using Khoilegram.ViewModels.Chats;
using Khoilegram.ViewModels.Delegates;
using Khoilegram.ViewModels.Users;
using Khoilegram.Views.Chats;
using Khoilegram.Views.Supergroups;
using Khoilegram.Views.Users;
using Windows.ApplicationModel.DataTransfer;
using Windows.Foundation;
using Windows.Foundation.Metadata;
using Windows.UI.Text;
using Windows.UI.Xaml;
using Windows.UI.Xaml.Controls;
using Windows.UI.Xaml.Controls.Primitives;
using Windows.UI.Xaml.Documents;
using Windows.UI.Xaml.Hosting;
using Windows.UI.Xaml.Input;
using Windows.UI.Xaml.Media;
using Windows.UI.Xaml.Navigation;
using Point = Windows.Foundation.Point;

namespace Khoilegram.Views
{
    public sealed partial class ProfilePage : HostedPage, IProfileDelegate, Navigation.INavigablePage
    {
        public ProfileViewModel ViewModel => DataContext as ProfileViewModel;

        private long _memberTabChatId;
        private long _profileChatId;
        private int _commonChatCount;
        private bool _updatingNotifications;
        private ChatSharedMediaView _sharedMedia;
        private NavigationEventArgs _profileNavigation;
        private bool _mediaFocused;
        private double _profileOffset;
#if MODERN_TDLIB
        private BusinessInfo _businessInfo;
#endif

        public ProfilePage()
        {
            InitializeComponent();
            DataContext = TLContainer.Current.Resolve<ProfileViewModel, IProfileDelegate>(this);
            ProfileActionHost.SizeChanged += (sender, args) => UpdateProfileActionLayout();
            foreach (var button in ProfileActions.Children)
            {
                button.RegisterPropertyChangedCallback(VisibilityProperty, (sender, property) => UpdateProfileActionLayout());
            }
            foreach (var button in ProfileExtraActions.Children)
            {
                button.RegisterPropertyChangedCallback(VisibilityProperty, (sender, property) => UpdateProfileExtraActions());
            }

            if (ApiInfo.CanAddContextRequestedEvent)
            {
                DescriptionLabel.AddHandler(ContextRequestedEvent, new TypedEventHandler<UIElement, ContextRequestedEventArgs>(About_ContextRequested), true);
                DescriptionPanel.AddHandler(ContextRequestedEvent, new TypedEventHandler<UIElement, ContextRequestedEventArgs>(Description_ContextRequested), true);
            }
        }

        private void UpdateProfileActionLayout()
        {
            var columns = ProfileActions.Children.Count(button => button.Visibility == Visibility.Visible);
            if (columns == 0 || ProfileActionHost.ActualWidth <= 0)
            {
                return;
            }

            var width = Math.Max(0, Math.Min(110, Math.Floor(ProfileActionHost.ActualWidth / columns) - 6));
            foreach (var button in ProfileActions.Children.OfType<Button>())
            {
                button.Width = width;
            }
        }

        private void UpdateProfileExtraActions()
        {
            ProfileExtraActionsCard.Visibility = ProfileExtraActions.Children.Any(button => button.Visibility == Visibility.Visible)
                ? Visibility.Visible : Visibility.Collapsed;
        }

        protected override void OnNavigatedTo(NavigationEventArgs e)
        {
            _profileNavigation = e;
            if (_mediaFocused)
            {
                _sharedMedia?.OnNavigatedTo(e);
            }
        }

        protected override void OnNavigatedFrom(NavigationEventArgs e)
        {
            if (_mediaFocused)
            {
                _sharedMedia?.OnNavigatedFrom(e);
            }
            _profileNavigation = null;
        }

        private async void Photo_Click(object sender, RoutedEventArgs e)
        {
            var chat = ViewModel.Chat;
            if (chat == null)
            {
                return;
            }

            if (chat.Type is ChatTypePrivate || chat.Type is ChatTypeSecret)
            {
                var user = ViewModel.ProtoService.GetUser(chat);
                if (user == null || user.ProfilePhoto == null)
                {
                    return;
                }

                var userFull = ViewModel.ProtoService.GetUserFull(user.Id);
                if (userFull?.Photo == null)
                {
                    return;
                }

                var viewModel = new UserPhotosViewModel(ViewModel.ProtoService, ViewModel.Aggregator, user, userFull);
                await GalleryView.GetForCurrentView().ShowAsync(viewModel, () => Photo);
            }
            else if (chat.Type is ChatTypeBasicGroup)
            {
                var basicGroupFull = ViewModel.ProtoService.GetBasicGroupFull(chat);
                if (basicGroupFull?.Photo == null)
                {
                    return;
                }

                var viewModel = new ChatPhotosViewModel(ViewModel.ProtoService, ViewModel.Aggregator, chat, basicGroupFull.Photo);
                await GalleryView.GetForCurrentView().ShowAsync(viewModel, () => Photo);
            }
            else if (chat.Type is ChatTypeSupergroup)
            {
                var supergroupFull = ViewModel.ProtoService.GetSupergroupFull(chat);
                if (supergroupFull?.Photo == null)
                {
                    return;
                }

                var viewModel = new ChatPhotosViewModel(ViewModel.ProtoService, ViewModel.Aggregator, chat, supergroupFull.Photo);
                await GalleryView.GetForCurrentView().ShowAsync(viewModel, () => Photo);
            }
        }

        private void Notifications_Toggled(object sender, RoutedEventArgs e)
        {
            if (!_updatingNotifications && sender is ToggleSwitch toggle && toggle.FocusState != FocusState.Unfocused)
            {
                ViewModel?.ToggleMuteCommand.Execute(toggle.IsOn);
            }
        }

        private void CopyLocation_Click(object sender, RoutedEventArgs e)
        {
            if (Location.Badge is string address && !string.IsNullOrWhiteSpace(address))
            {
                var data = new DataPackage();
                data.SetText(address);
                ClipboardEx.TrySetContent(data);
            }
        }

        #region Delegate

        public void UpdateChat(Chat chat)
        {
            if (_profileChatId != chat.Id)
            {
                CloseSharedMedia();
                _profileChatId = chat.Id;
                _profileOffset = 0;
                ScrollingHost.ChangeView(null, 0, null, true);
                _memberTabChatId = 0;
                _commonChatCount = 0;
                CommonGroupsShortcut.Badge = null;
                CommonGroupsShortcut.Visibility = Visibility.Collapsed;
                UpdateSharedMediaTab();
            }

            PremiumBadge.Visibility = Visibility.Collapsed;
            StoriesShortcut.Visibility = Visibility.Collapsed;
            GiftsShortcut.Visibility = Visibility.Collapsed;
            BoostsShortcut.Visibility = Visibility.Collapsed;
            BusinessShortcut.Visibility = Visibility.Collapsed;
#if MODERN_TDLIB
            _businessInfo = null;
#endif
            UpdateChatTitle(chat);
            UpdateChatPhoto(chat);
            GroupMembersShortcut.Visibility = Visibility.Collapsed;
            GroupTopicsShortcut.Visibility = Visibility.Collapsed;
            GroupInvite.Visibility = Visibility.Collapsed;

            UpdateChatNotificationSettings(chat);

            Call.Visibility = Visibility.Collapsed;
            ProfileVideoCall.Visibility = Visibility.Collapsed;
        }

        public void UpdateChatTitle(Chat chat)
        {
            Title.Text = ViewModel.ProtoService.GetTitle(chat);
            TitleInfo.Text = Title.Text;
        }

        public void UpdateChatPhoto(Chat chat)
        {
            Photo.Source = PlaceholderHelper.GetChat(ViewModel.ProtoService, chat, 96);
            PhotoInfo.Source = Photo.Source;
        }

        public void UpdateChatNotificationSettings(Chat chat)
        {
            if (chat?.Id != _profileChatId)
            {
                return;
            }
            var unmuted = ViewModel.CacheService.GetNotificationSettingsMuteFor(chat) == 0;
            _updatingNotifications = true;
            try
            {
                Notifications.IsOn = unmuted;
                NotificationIcon.UriSource = MenuFlyoutHelper.NotificationIconUri(!unmuted);
            }
            finally
            {
                _updatingNotifications = false;
            }
        }

        public void UpdateUser(Chat chat, User user, bool secret)
        {
            if (chat.Id != _profileChatId || user == null)
            {
                return;
            }
#if MODERN_TDLIB
            StoriesShortcut.Visibility = !secret && user.ActiveStoryState != null ? Visibility.Visible : Visibility.Collapsed;
#endif
            var showCommonGroups = user.Id != ViewModel.CacheService.Options.MyId &&
                (user.Type is UserTypeRegular || user.Type is UserTypeBot);
            var commonGroupsVisibility = showCommonGroups ? Visibility.Visible : Visibility.Collapsed;
            if (CommonGroupsShortcut.Visibility != commonGroupsVisibility)
            {
                CommonGroupsShortcut.Visibility = commonGroupsVisibility;
                UpdateSharedMediaTab();
            }

            Subtitle.Text = LastSeenConverter.GetLabel(user, true);
            SubtitleInfo.Text = Subtitle.Text;

            Verified.Visibility = ModernTdlibCompatibility.GetUserIsVerified(user) ? Visibility.Visible : Visibility.Collapsed;
            PremiumBadge.Visibility = ModernTdlibCompatibility.GetUserIsPremium(user) ? Visibility.Visible : Visibility.Collapsed;

            UserPhone.Badge = PhoneNumber.Format(user.PhoneNumber);
            UserPhone.Visibility = string.IsNullOrEmpty(user.PhoneNumber) ? Visibility.Collapsed : Visibility.Visible;

            Username.Badge = $"{user.GetUsername()}";
            Username.Visibility = string.IsNullOrEmpty(user.GetUsername()) ? Visibility.Collapsed : Visibility.Visible;

            DescriptionTitle.Text = user.Type is UserTypeBot ? Strings.Resources.DescriptionPlaceholder : Strings.Resources.UserBio;

            if (user.Id == ViewModel.CacheService.Options.MyId)
            {
                NotificationsPanel.Visibility = Visibility.Collapsed;
            }
            else
            {
                NotificationsPanel.Visibility = Visibility.Visible;
            }

            if (secret)
            {
                UserStartSecret.Visibility = Visibility.Collapsed;
            }
            else
            {
                if (user.Type is UserTypeBot ||
                    user.Id == ViewModel.CacheService.Options.MyId ||
                    LastSeenConverter.IsServiceUser(user) ||
                    LastSeenConverter.IsSupportUser(user) ||
                    user.Type is UserTypeDeleted)
                {
                    MiscPanel.Visibility = Visibility.Collapsed;
                    UserStartSecret.Visibility = Visibility.Collapsed;
                }
                else
                {
                    MiscPanel.Visibility = Visibility.Visible;
                    UserStartSecret.Visibility = Visibility.Visible;
                }

                SecretLifetime.Visibility = Visibility.Collapsed;
                SecretHashKey.Visibility = Visibility.Collapsed;
            }

            // Unused:
            Location.Visibility = Visibility.Collapsed;

            GroupLeave.Visibility = Visibility.Collapsed;
            GroupInvite.Visibility = Visibility.Collapsed;

            ChannelMembersPanel.Visibility = Visibility.Collapsed;
            MembersPanel.Visibility = Visibility.Collapsed;
            //Admins.Visibility = Visibility.Collapsed;
            //Banned.Visibility = Visibility.Collapsed;
            //Restricted.Visibility = Visibility.Collapsed;
            //Members.Visibility = Visibility.Collapsed;
        }

        public void UpdateUserFullInfo(Chat chat, User user, UserFullInfo fullInfo, bool secret, bool accessToken)
        {
            if (chat.Id != _profileChatId || user == null || fullInfo == null)
            {
                return;
            }
#if MODERN_TDLIB
            GiftsShortcut.Visibility = !secret && fullInfo.GiftCount > 0 ? Visibility.Visible : Visibility.Collapsed;
            _businessInfo = secret ? null : fullInfo.BusinessInfo;
            BusinessShortcut.Visibility = _businessInfo?.Location != null || _businessInfo?.OpeningHours != null || _businessInfo?.StartPage != null
                ? Visibility.Visible : Visibility.Collapsed;
#endif
            if (user.Type is UserTypeBot)
            {
                var description = ModernTdlibCompatibility.GetUserFullInfoDescription(fullInfo, true);
                GetEntities(description);
                DescriptionPanel.Visibility = string.IsNullOrEmpty(description) ? Visibility.Collapsed : Visibility.Visible;
            }
            else
            {
                var description = ModernTdlibCompatibility.GetUserFullInfoDescription(fullInfo, false);
                GetEntities(description);
                DescriptionPanel.Visibility = string.IsNullOrEmpty(description) ? Visibility.Collapsed : Visibility.Visible;
            }

            if (_commonChatCount != fullInfo.GroupInCommonCount)
            {
                _commonChatCount = fullInfo.GroupInCommonCount;
                CommonGroupsShortcut.Badge = _commonChatCount > 0 ? _commonChatCount.ToString() : null;
                UpdateSharedMediaTab();
            }

            Call.Visibility = fullInfo.CanBeCalled ? Visibility.Visible : Visibility.Collapsed;
#if MODERN_TGCALLS
            ProfileVideoCall.Visibility = fullInfo.CanBeCalled && fullInfo.SupportsVideoCalls
                ? Visibility.Visible : Visibility.Collapsed;
#endif
            Edit.Visibility = Visibility.Collapsed;
        }

        public void UpdateUserStatus(Chat chat, User user)
        {
            if (chat?.Id == _profileChatId && user != null)
            {
                Subtitle.Text = LastSeenConverter.GetLabel(user, true);
                SubtitleInfo.Text = Subtitle.Text;
            }
        }



        public void UpdateSecretChat(Chat chat, SecretChat secretChat)
        {
            if (secretChat.State is SecretChatStateReady ready)
            {
                var ttl = ModernTdlibCompatibility.GetChatMessageTtlSetting(chat);
                SecretLifetime.Badge = ttl > 0 ? Locale.FormatTtl(ttl) : Strings.Resources.ShortMessageLifetimeForever;
                //SecretIdenticon.Source = PlaceholderHelper.GetIdenticon(secretChat.KeyHash, 24);

                MiscPanel.Visibility = Visibility.Visible;
                SecretLifetime.Visibility = Visibility.Visible;
                SecretHashKey.Visibility = Visibility.Visible;
            }
            else
            {
                MiscPanel.Visibility = Visibility.Collapsed;
                SecretLifetime.Visibility = Visibility.Collapsed;
                SecretHashKey.Visibility = Visibility.Collapsed;
            }
        }



        public void UpdateBasicGroup(Chat chat, BasicGroup group)
        {
            Subtitle.Text = Locale.Declension("Members", group.MemberCount);

            DescriptionTitle.Text = Strings.Resources.DescriptionPlaceholder;

            GroupInvite.Visibility = group.Status is ChatMemberStatusCreator || (group.Status is ChatMemberStatusAdministrator administrator && ModernTdlibCompatibility.GetAdministratorCanInviteUsers(administrator)) || chat.Permissions.CanInviteUsers ? Visibility.Visible : Visibility.Collapsed;

            Edit.Visibility = chat.Permissions.CanChangeInfo || group.Status is ChatMemberStatusCreator || group.Status is ChatMemberStatusAdministrator ? Visibility.Visible : Visibility.Collapsed;
            Edit.Glyph = Icons.Edit;

            ToolTipService.SetToolTip(Edit, Strings.Resources.ChannelEdit);

            // Unused:
            Call.Visibility = Visibility.Collapsed;

            Verified.Visibility = Visibility.Collapsed;
            UserPhone.Visibility = Visibility.Collapsed;
            Location.Visibility = Visibility.Collapsed;
            Username.Visibility = Visibility.Collapsed;

            DescriptionPanel.Visibility = Visibility.Collapsed;

            //UserCommonChats.Visibility = Visibility.Collapsed;
            UserStartSecret.Visibility = Visibility.Collapsed;

            MiscPanel.Visibility = Visibility.Collapsed;

            SecretLifetime.Visibility = Visibility.Collapsed;
            SecretHashKey.Visibility = Visibility.Collapsed;

            GroupLeave.Visibility = Visibility.Collapsed;

            ChannelMembersPanel.Visibility = Visibility.Collapsed;
            MembersPanel.Visibility = Visibility.Collapsed;
            //Admins.Visibility = Visibility.Collapsed;
            //Banned.Visibility = Visibility.Collapsed;
            //Restricted.Visibility = Visibility.Collapsed;
            //Members.Visibility = Visibility.Collapsed;

            SetGroupMembersTab(chat.Id);
        }

        public void UpdateBasicGroupFullInfo(Chat chat, BasicGroup group, BasicGroupFullInfo fullInfo)
        {
            GetEntities(fullInfo.Description);
            DescriptionPanel.Visibility = string.IsNullOrEmpty(fullInfo.Description) ? Visibility.Collapsed : Visibility.Visible;

            ViewModel.Members = new SortedObservableCollection<ChatMember>(new ChatMemberComparer(ViewModel.ProtoService, true), fullInfo.Members);
        }



        public void UpdateSupergroup(Chat chat, Supergroup group)
        {
#if MODERN_TDLIB
            StoriesShortcut.Visibility = group.ActiveStoryState != null ? Visibility.Visible : Visibility.Collapsed;
            BoostsShortcut.Visibility = Visibility.Visible;
#endif
            Subtitle.Text = Locale.Declension(group.IsChannel ? "Subscribers" : "Members", group.MemberCount);

            DescriptionTitle.Text = Strings.Resources.DescriptionPlaceholder;

            Automation.SetToolTip(Edit, group.IsChannel ? Strings.Resources.ManageChannelMenu : Strings.Resources.ManageGroupMenu);

            Call.Visibility = Visibility.Collapsed;
            Edit.Visibility = group.Status is ChatMemberStatusCreator || group.Status is ChatMemberStatusAdministrator ? Visibility.Visible : Visibility.Collapsed;
            Edit.Glyph = Icons.Edit;

            Verified.Visibility = ModernTdlibCompatibility.GetSupergroupIsVerified(group) ? Visibility.Visible : Visibility.Collapsed;

            Username.Badge = $"{group.GetUsername()}";
            Username.Visibility = string.IsNullOrEmpty(group.GetUsername()) ? Visibility.Collapsed : Visibility.Visible;

            Location.Visibility = group.HasLocation ? Visibility.Visible : Visibility.Collapsed;

            if (group.IsChannel && !(group.Status is ChatMemberStatusCreator) && !(group.Status is ChatMemberStatusLeft) && !(group.Status is ChatMemberStatusBanned))
            {
                MiscPanel.Visibility = Visibility.Visible;
                GroupLeave.Visibility = Visibility.Visible;
            }
            else
            {
                MiscPanel.Visibility = Visibility.Collapsed;
                GroupLeave.Visibility = Visibility.Collapsed;
            }

            GroupInvite.Visibility = !group.IsChannel && (group.Status is ChatMemberStatusCreator || (group.Status is ChatMemberStatusAdministrator administrator && ModernTdlibCompatibility.GetAdministratorCanInviteUsers(administrator)) || chat.Permissions.CanInviteUsers) ? Visibility.Visible : Visibility.Collapsed;

            ChannelMembersPanel.Visibility = group.IsChannel && (group.Status is ChatMemberStatusCreator || group.Status is ChatMemberStatusAdministrator) ? Visibility.Visible : Visibility.Collapsed;
            MembersPanel.Visibility = group.IsChannel ? Visibility.Collapsed : Visibility.Collapsed;
            //Admins.Visibility = Visibility.Collapsed;
            //Banned.Visibility = Visibility.Collapsed;
            //Restricted.Visibility = Visibility.Collapsed;
            //Members.Visibility = Visibility.Collapsed;


            // Unused:
            UserPhone.Visibility = Visibility.Collapsed;
            //UserCommonChats.Visibility = Visibility.Collapsed;
            UserStartSecret.Visibility = Visibility.Collapsed;
            SecretLifetime.Visibility = Visibility.Collapsed;
            SecretHashKey.Visibility = Visibility.Collapsed;

            if (group.IsChannel)
            {
                GroupMembersShortcut.Visibility = ChannelMembersPanel.Visibility;
                if (_memberTabChatId != 0)
                {
                    _memberTabChatId = 0;
                    UpdateSharedMediaTab();
                }
            }
            else
            {
                SetGroupMembersTab(chat.Id);
#if MODERN_TDLIB
                GroupTopicsShortcut.Visibility = group.IsForum ? Visibility.Visible : Visibility.Collapsed;
#endif
            }
        }

        private void SetGroupMembersTab(long chatId)
        {
            GroupMembersShortcut.Visibility = Visibility.Visible;
            if (_memberTabChatId != chatId)
            {
                _memberTabChatId = chatId;
                UpdateSharedMediaTab();
            }
        }

        private ChatSharedMediaView GetSharedMedia()
        {
            if (_sharedMedia == null)
            {
                _sharedMedia = new ChatSharedMediaView
                {
                    DataContext = ViewModel.ChatSharedMedia,
                    IsEmbedded = true
                };
                _sharedMedia.ViewModel.Delegate = _sharedMedia;
                UpdateSharedMediaTab();
                SharedMediaHost.Content = _sharedMedia;
            }

            return _sharedMedia;
        }

        private void UpdateSharedMediaTab()
        {
            if (_sharedMedia == null)
            {
                return;
            }

            if (_memberTabChatId != 0)
            {
                _sharedMedia.Tab = new SupergroupMembersView { DataContext = ViewModel.SupergroupMembers, IsEmbedded = true };
            }
            else if (CommonGroupsShortcut.Visibility == Visibility.Visible)
            {
                if (_sharedMedia.Tab is UserCommonChatsView commonChats)
                {
                    commonChats.GroupInCommonCount = _commonChatCount;
                    _sharedMedia.UpdateProfileTabCount(_commonChatCount);
                    return;
                }

                _sharedMedia.Tab = new UserCommonChatsView
                {
                    DataContext = ViewModel.UserCommonChats, IsEmbedded = true, GroupInCommonCount = _commonChatCount
                };
            }
            else
            {
                _sharedMedia.Tab = null;
            }
        }

        public void UpdateSupergroupFullInfo(Chat chat, Supergroup group, SupergroupFullInfo fullInfo)
        {
            GetEntities(fullInfo.Description);
            DescriptionPanel.Visibility = string.IsNullOrEmpty(fullInfo.Description) ? Visibility.Collapsed : Visibility.Visible;

            Location.Visibility = fullInfo.Location != null ? Visibility.Visible : Visibility.Collapsed;
            Location.Badge = fullInfo.Location?.Address;

            Admins.Badge = fullInfo.AdministratorCount;
            //Admins.Visibility = fullInfo.AdministratorCount > 0 ? Visibility.Visible : Visibility.Collapsed;

            Banned.Badge = fullInfo.BannedCount;
            //Banned.Visibility = fullInfo.BannedCount > 0 ? Visibility.Visible : Visibility.Collapsed;

            //Restricted.Badge = fullInfo.RestrictedCount;
            //Restricted.Visibility = fullInfo.RestrictedCount > 0 ? Visibility.Visible : Visibility.Collapsed;

            Members.Badge = fullInfo.MemberCount;
            //Members.Visibility = fullInfo.CanGetMembers && group.IsChannel ? Visibility.Visible : Visibility.Collapsed;
        }



        public void UpdateFile(File file)
        {
            var chat = ViewModel.Chat;
            if (chat != null && chat.UpdateFile(file))
            {
                Photo.Source = PlaceholderHelper.GetChat(null, chat, 64);
            }

            //for (int i = 0; i < ScrollingHost.Items.Count; i++)
            //{
            //    var member = ScrollingHost.Items[i] as ChatMember;

            //    var user = ViewModel.ProtoService.GetUser(member.UserId);
            //    if (user == null)
            //    {
            //        return;
            //    }

            //    if (user.UpdateFile(file))
            //    {
            //        var container = ScrollingHost.ContainerFromIndex(i) as ListViewItem;
            //        if (container == null)
            //        {
            //            return;
            //        }

            //        var content = container.ContentTemplateRoot as Grid;

            //        var photo = content.Children[0] as ProfilePicture;
            //        photo.Source = PlaceholderHelper.GetUser(null, user, 36);
            //    }
            //}
        }

        #endregion

        #region Context menu

        private void About_ContextRequested(UIElement sender, ContextRequestedEventArgs args)
        {
            MessageHelper.Hyperlink_ContextRequested(null, sender, args);
        }

        private void About_ContextMenuOpening(object sender, ContextMenuEventArgs e)
        {
            e.Handled = true;
        }

        private void Description_ContextRequested(UIElement sender, ContextRequestedEventArgs args)
        {
            var flyout = FlyoutBase.GetAttachedFlyout(sender as FrameworkElement) as MenuFlyout;
            if (flyout == null)
            {
                return;
            }

            if (args.TryGetPosition(sender, out Point point))
            {
                if (point.X < 0 || point.Y < 0)
                {
                    point = new Point(Math.Max(point.X, 0), Math.Max(point.Y, 0));
                }

                flyout.ShowAt(sender, point);
            }
            else
            {
                flyout.ShowAt(sender as FrameworkElement);
            }
        }

        private void Menu_ContextRequested(object sender, RoutedEventArgs e)
        {
            var flyout = new MenuFlyout();

            var chat = ViewModel.Chat;
            if (chat == null)
            {
                return;
            }

            if (chat.Type is ChatTypePrivate || chat.Type is ChatTypeSecret)
            {
                var userId = chat.Type is ChatTypePrivate privata ? privata.UserId : chat.Type is ChatTypeSecret secret ? secret.UserId : 0;
                if (userId != ViewModel.CacheService.Options.MyId)
                {
                    var user = ViewModel.CacheService.GetUser(userId);
                    if (user == null)
                    {
                        return;
                    }

                    var fullInfo = ViewModel.CacheService.GetUserFull(userId);
                    if (fullInfo == null)
                    {
                        return;
                    }

                    //if (fullInfo.CanBeCalled)
                    //{
                    //    callItem = menu.addItem(call_item, R.drawable.ic_call_white_24dp);
                    //}
                    if (user.IsContact)
                    {
                        flyout.CreateFlyoutItem(ViewModel.ShareCommand, Strings.Resources.ShareContact, new FontIcon { Glyph = Icons.Share });
                        flyout.CreateFlyoutItem(chat.IsChatBlocked() ? ViewModel.UnblockCommand : ViewModel.BlockCommand, chat.IsChatBlocked() ? Strings.Resources.Unblock : Strings.Resources.BlockContact, new FontIcon { Glyph = chat.IsChatBlocked() ? Icons.Banned : Icons.Banned });
                        flyout.CreateFlyoutItem(ViewModel.EditCommand, Strings.Resources.EditContact, new FontIcon { Glyph = Icons.Edit });
                        flyout.CreateFlyoutItem(ViewModel.DeleteCommand, Strings.Resources.DeleteContact, new FontIcon { Glyph = Icons.Delete });
                    }
                    else
                    {
                        if (user.Type is UserTypeBot bot)
                        {
                            if (bot.CanJoinGroups)
                            {
                                flyout.CreateFlyoutItem(ViewModel.InviteCommand, Strings.Resources.BotInvite, new FontIcon { Glyph = Icons.AddUser });
                            }

                            flyout.CreateFlyoutItem(null, Strings.Resources.BotShare, new FontIcon { Glyph = Icons.Share });
                        }
                        else
                        {
                            flyout.CreateFlyoutItem(ViewModel.AddCommand, Strings.Resources.AddContact, new FontIcon { Glyph = Icons.AddUser });
                        }

                        if (user.PhoneNumber.Length > 0)
                        {
                            flyout.CreateFlyoutItem(ViewModel.ShareCommand, Strings.Resources.ShareContact, new FontIcon { Glyph = Icons.Share });
                            flyout.CreateFlyoutItem(chat.IsChatBlocked() ? ViewModel.UnblockCommand : ViewModel.BlockCommand, chat.IsChatBlocked() ? Strings.Resources.Unblock : Strings.Resources.BlockContact, new FontIcon { Glyph = chat.IsChatBlocked() ? Icons.Banned : Icons.Banned });
                        }
                        else
                        {
                            if (user.Type is UserTypeBot)
                            {
                                flyout.CreateFlyoutItem(chat.IsChatBlocked() ? ViewModel.UnblockCommand : ViewModel.BlockCommand, chat.IsChatBlocked() ? Strings.Resources.BotRestart : Strings.Resources.BotStop, new FontIcon { Glyph = chat.IsChatBlocked() ? Icons.Banned : Icons.Banned });
                            }
                            else
                            {
                                flyout.CreateFlyoutItem(chat.IsChatBlocked() ? ViewModel.UnblockCommand : ViewModel.BlockCommand, chat.IsChatBlocked() ? Strings.Resources.Unblock : Strings.Resources.BlockContact, new FontIcon { Glyph = chat.IsChatBlocked() ? Icons.Banned : Icons.Banned });
                            }
                        }
                    }
                }
                else
                {
                    flyout.CreateFlyoutItem(ViewModel.ShareCommand, Strings.Resources.ShareContact, new FontIcon { Glyph = Icons.Share });
                }
            }
            //if (writeButton != null)
            //{
            //    boolean isChannel = ChatObject.isChannel(currentChat);
            //    if (isChannel && !ChatObject.canChangeChatInfo(currentChat) || !isChannel && !currentChat.admin && !currentChat.creator && currentChat.admins_enabled)
            //    {
            //        writeButton.setImageResource(R.drawable.floating_message);
            //        writeButton.setPadding(0, AndroidUtilities.dp(3), 0, 0);
            //    }
            //    else
            //    {
            //        writeButton.setImageResource(R.drawable.floating_camera);
            //        writeButton.setPadding(0, 0, 0, 0);
            //    }
            //}
            if (chat.Type is ChatTypeSupergroup super)
            {
                var supergroup = ViewModel.ProtoService.GetSupergroup(super.SupergroupId);
                if (supergroup == null)
                {
                    return;
                }

                if (supergroup.Status is ChatMemberStatusCreator || supergroup.Status is ChatMemberStatusAdministrator)
                {
                    if (supergroup.IsChannel)
                    {
                        //flyout.CreateFlyoutItem(ViewModel.EditCommand, Strings.Resources.ManageChannelMenu, new FontIcon { Glyph = Icons.Edit });
                    }
                    else
                    {
                        flyout.CreateFlyoutItem(ViewModel.EditCommand, Strings.Resources.ManageGroupMenu, new FontIcon { Glyph = Icons.Edit });
                    }
                }

                var fullInfo = ViewModel.ProtoService.GetSupergroupFull(super.SupergroupId);

                if (fullInfo != null && fullInfo.CanGetStatistics)
                {
                    flyout.CreateFlyoutItem(ViewModel.StatisticsCommand, Strings.Resources.Statistics, new FontIcon { Glyph = Icons.Statistics });
                }

                if (!super.IsChannel)
                {
                    flyout.CreateFlyoutItem(ViewModel.MembersCommand, Strings.Resources.SearchMembers, new FontIcon { Glyph = Icons.Search });

                    if (!(supergroup.Status is ChatMemberStatusCreator) && !(supergroup.Status is ChatMemberStatusLeft) && !(supergroup.Status is ChatMemberStatusBanned))
                    {
                        flyout.CreateFlyoutItem(ViewModel.DeleteCommand, Strings.Resources.LeaveMegaMenu, new FontIcon { Glyph = Icons.Delete });
                    }
                }
                else if (supergroup.HasLinkedChat)
                {
                    flyout.CreateFlyoutItem(ViewModel.DiscussCommand, Strings.Resources.ViewDiscussion, new FontIcon { Glyph = Icons.Message });
                }
            }
            else if (chat.Type is ChatTypeBasicGroup basic)
            {
                var basicGroup = ViewModel.ProtoService.GetBasicGroup(basic.BasicGroupId);
                if (basicGroup == null)
                {
                    return;
                }

                if (chat.Permissions.CanChangeInfo || basicGroup.Status is ChatMemberStatusCreator || basicGroup.Status is ChatMemberStatusAdministrator)
                {
                    flyout.CreateFlyoutItem(ViewModel.EditCommand, Strings.Resources.ChannelEdit, new FontIcon { Glyph = Icons.Edit });
                }

                flyout.CreateFlyoutItem(ViewModel.MembersCommand, Strings.Resources.SearchMembers, new FontIcon { Glyph = Icons.Search });

                flyout.CreateFlyoutItem(ViewModel.DeleteCommand, Strings.Resources.DeleteAndExit, new FontIcon { Glyph = Icons.Delete });
            }

            flyout.CreateFlyoutItem(null, Strings.Resources.AddShortcut, new FontIcon { Glyph = Icons.Pin });

            if (flyout.Items.Count > 0)
            {
                if (ApiInfo.CanUseNewFlyoutPlacementMode)
                {
                    flyout.Placement = FlyoutPlacementMode.BottomEdgeAlignedRight;
                }

                flyout.ShowAt((Button)sender);
            }
        }

        #endregion

        #region Entities

        private void GetEntities(string text)
        {
            DescriptionSpan.Inlines.Clear();

            var response = ViewModel.ProtoService.Execute(new GetTextEntities(text));
            if (response is TextEntities entities)
            {
                ReplaceEntities(DescriptionSpan, text, entities.Entities);
            }
            else
            {
                DescriptionSpan.Inlines.Add(new Run { Text = text });
            }
        }

        private void ReplaceEntities(Span span, string text, IList<TextEntity> entities)
        {
            var previous = 0;

            foreach (var entity in entities.OrderBy(x => x.Offset))
            {
                if (entity.Offset > previous)
                {
                    span.Inlines.Add(new Run { Text = text.Substring(previous, entity.Offset - previous) });
                }

                if (entity.Length + entity.Offset > text.Length)
                {
                    previous = entity.Offset + entity.Length;
                    continue;
                }

                if (entity.Type is TextEntityTypeBold)
                {
                    span.Inlines.Add(new Run { Text = text.Substring(entity.Offset, entity.Length), FontWeight = FontWeights.SemiBold });
                }
                else if (entity.Type is TextEntityTypeItalic)
                {
                    span.Inlines.Add(new Run { Text = text.Substring(entity.Offset, entity.Length), FontStyle = FontStyle.Italic });
                }
                else if (entity.Type is TextEntityTypeCode)
                {
                    span.Inlines.Add(new Run { Text = text.Substring(entity.Offset, entity.Length), FontFamily = new FontFamily("Consolas") });
                }
                else if (entity.Type is TextEntityTypePre || entity.Type is TextEntityTypePreCode)
                {
                    // TODO any additional
                    span.Inlines.Add(new Run { Text = text.Substring(entity.Offset, entity.Length), FontFamily = new FontFamily("Consolas") });
                }
                else if (entity.Type is TextEntityTypeUrl || entity.Type is TextEntityTypeEmailAddress || entity.Type is TextEntityTypePhoneNumber || entity.Type is TextEntityTypeMention || entity.Type is TextEntityTypeHashtag || entity.Type is TextEntityTypeCashtag || entity.Type is TextEntityTypeBotCommand)
                {
                    var hyperlink = new Hyperlink();
                    var data = text.Substring(entity.Offset, entity.Length);

                    hyperlink.Click += (s, args) => Entity_Click(entity.Type, data);
                    hyperlink.Inlines.Add(new Run { Text = data });
                    //hyperlink.Foreground = foreground;
                    span.Inlines.Add(hyperlink);

                    if (entity.Type is TextEntityTypeUrl)
                    {
                        MessageHelper.SetEntityData(hyperlink, data);
                    }
                }
                else if (entity.Type is TextEntityTypeTextUrl || entity.Type is TextEntityTypeMentionName)
                {
                    var hyperlink = new Hyperlink();
                    object data;
                    if (entity.Type is TextEntityTypeTextUrl textUrl)
                    {
                        data = textUrl.Url;
                        MessageHelper.SetEntityData(hyperlink, textUrl.Url);
                        ToolTipService.SetToolTip(hyperlink, textUrl.Url);
                    }
                    else if (entity.Type is TextEntityTypeMentionName mentionName)
                    {
                        data = mentionName.UserId;
                    }

                    hyperlink.Click += (s, args) => Entity_Click(entity.Type, null);
                    hyperlink.Inlines.Add(new Run { Text = text.Substring(entity.Offset, entity.Length) });
                    //hyperlink.Foreground = foreground;
                    span.Inlines.Add(hyperlink);
                }

                previous = entity.Offset + entity.Length;
            }

            if (text.Length > previous)
            {
                span.Inlines.Add(new Run { Text = text.Substring(previous) });
            }
        }

        private void Entity_Click(TextEntityType type, string data)
        {
            if (type is TextEntityTypeBotCommand)
            {

            }
            else if (type is TextEntityTypeEmailAddress)
            {
                ViewModel.OpenUrl("mailto:" + data, false);
            }
            else if (type is TextEntityTypePhoneNumber)
            {
                ViewModel.OpenUrl("tel:" + data, false);
            }
            else if (type is TextEntityTypeHashtag || type is TextEntityTypeCashtag)
            {

            }
            else if (type is TextEntityTypeMention)
            {
                ViewModel.OpenUsername(data);
            }
            else if (type is TextEntityTypeMentionName mentionName)
            {
                ViewModel.OpenUser(mentionName.UserId);
            }
            else if (type is TextEntityTypeTextUrl textUrl)
            {
                ViewModel.OpenUrl(textUrl.Url, true);
            }
            else if (type is TextEntityTypeUrl)
            {
                ViewModel.OpenUrl(data, false);
            }
        }

        #endregion

        private async void Stories_Click(object sender, RoutedEventArgs e)
        {
#if MODERN_TDLIB
            var chat = ViewModel.Chat;
            if (chat != null)
            {
                await new ProfileStoriesPopup(ViewModel.ProtoService, chat).ShowQueuedAsync();
            }
#else
            await System.Threading.Tasks.Task.CompletedTask;
#endif
        }

        private async void Gifts_Click(object sender, RoutedEventArgs e)
        {
#if MODERN_TDLIB
            if (ViewModel.Chat?.Type is ChatTypePrivate person)
            {
                await new AccountActivityPopup(ViewModel.ProtoService, new MessageSenderUser(person.UserId), true).ShowQueuedAsync();
            }
#else
            await System.Threading.Tasks.Task.CompletedTask;
#endif
        }

        private async void Boosts_Click(object sender, RoutedEventArgs e)
        {
#if MODERN_TDLIB
            var chat = ViewModel.Chat;
            if (chat == null)
            {
                return;
            }

            BoostsShortcut.IsEnabled = false;
            var response = await ViewModel.ProtoService.SendAsync(new GetChatBoostStatus(chat.Id));
            if (ViewModel.Chat?.Id != chat.Id || !(response is ChatBoostStatus status))
            {
                BoostsShortcut.IsEnabled = true;
                if (ViewModel.Chat?.Id == chat.Id)
                {
                    await MessagePopup.ShowAsync(Strings.Resources.ErrorOccurred, LocaleService.Current.GetString("Additional.ProfileBoosts"), Strings.Resources.OK);
                }
                return;
            }

            var title = LocaleService.Current.GetString("Additional.ProfileBoosts");
            var detail = string.Format(LocaleService.Current.GetString("Additional.ProfileBoostSummary"), status.Level, status.BoostCount);
            if (status.NextLevelBoostCount > status.BoostCount)
            {
                detail += "\n" + string.Format(LocaleService.Current.GetString("Additional.ProfileBoostNext"), status.NextLevelBoostCount - status.BoostCount);
            }
            var ownUser = ViewModel.ProtoService.GetUser(ViewModel.ProtoService.Options.MyId);
            var slots = ModernTdlibCompatibility.GetUserIsPremium(ownUser)
                ? await ViewModel.ProtoService.SendAsync(new GetAvailableChatBoostSlots()) as ChatBoostSlots : null;
            BoostsShortcut.IsEnabled = true;
            if (ViewModel.Chat?.Id != chat.Id)
            {
                return;
            }
            var now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
            var slot = slots?.Slots?.FirstOrDefault(candidate => candidate.CurrentlyBoostedChatId == 0 &&
                candidate.ExpirationDate > now && candidate.CooldownUntilDate <= now);
            if (slot == null)
            {
                await MessagePopup.ShowAsync(detail, title, Strings.Resources.OK);
                return;
            }

            detail += "\n\n" + string.Format(LocaleService.Current.GetString("Additional.ProfileApplyBoostPrompt"), chat.Title);
            var confirm = await MessagePopup.ShowAsync(detail, title, LocaleService.Current.GetString("Additional.ProfileApplyBoost"), Strings.Resources.Cancel);
            if (confirm == ContentDialogResult.Primary && ViewModel.Chat?.Id == chat.Id)
            {
                var applied = await ViewModel.ProtoService.SendAsync(new BoostChat { ChatId = chat.Id, SlotIds = new[] { slot.SlotId } });
                if (ViewModel.Chat?.Id == chat.Id)
                {
                    await MessagePopup.ShowAsync(applied is ChatBoostSlots ? LocaleService.Current.GetString("Additional.ProfileBoostApplied") :
                        Strings.Resources.ErrorOccurred, title, Strings.Resources.OK);
                }
            }
#else
            await System.Threading.Tasks.Task.CompletedTask;
#endif
        }

        private async void Business_Click(object sender, RoutedEventArgs e)
        {
#if MODERN_TDLIB
            var info = _businessInfo;
            if (info == null)
            {
                return;
            }

            var lines = new List<string>();
            if (!string.IsNullOrWhiteSpace(info.Location?.Address))
            {
                lines.Add(info.Location.Address);
            }
            var schedule = info.LocalOpeningHours ?? info.OpeningHours;
            if (schedule?.OpeningHours?.Count > 0)
            {
                var zone = info.LocalOpeningHours != null ? LocaleService.Current.GetString("Additional.BusinessLocalTime") : schedule.TimeZoneId;
                lines.Add(string.Format(LocaleService.Current.GetString("Additional.BusinessHours"), zone));
                foreach (var interval in schedule.OpeningHours)
                {
                    var day = (DayOfWeek)((interval.StartMinute / 1440 + 1) % 7);
                    var start = FormatBusinessTime(interval.StartMinute % 1440);
                    var end = FormatBusinessTime((interval.EndMinute - 1) % 1440 + 1);
                    lines.Add($"{CultureInfo.CurrentCulture.DateTimeFormat.GetDayName(day)}  {start} – {end}");
                }
            }
            if (!string.IsNullOrWhiteSpace(info.StartPage?.Title))
            {
                lines.Add(info.StartPage.Title);
            }
            if (!string.IsNullOrWhiteSpace(info.StartPage?.Message))
            {
                lines.Add(info.StartPage.Message);
            }
            var popup = new ContentPopup
            {
                Title = LocaleService.Current.GetString("Additional.ProfileBusiness"),
                PrimaryButtonText = Strings.Resources.OK,
                Content = new ScrollViewer
                {
                    MaxHeight = 310,
                    Content = new TextBlock { Text = lines.Count > 0 ? string.Join("\n", lines) : Strings.Resources.NoResult, TextWrapping = TextWrapping.Wrap }
                }
            };
            await popup.ShowQueuedAsync();
#else
            await System.Threading.Tasks.Task.CompletedTask;
#endif
        }

#if MODERN_TDLIB
        private static string FormatBusinessTime(int minute) => $"{minute / 60:00}:{minute % 60:00}";
#endif

        private void SharedMedia_Click(object sender, RoutedEventArgs e)
        {
            var media = GetSharedMedia();
            media.SelectMedia();
            OpenSharedMedia();
        }

        private void GroupMembers_Click(object sender, RoutedEventArgs e)
        {
            if (_memberTabChatId != 0)
            {
                GetSharedMedia().SelectProfileTab();
                OpenSharedMedia();
            }
            else
            {
                ViewModel.MembersCommand.Execute();
            }
        }

        private void CommonGroups_Click(object sender, RoutedEventArgs e)
        {
            GetSharedMedia().SelectProfileTab();
            OpenSharedMedia();
        }

        private void GroupTopics_Click(object sender, RoutedEventArgs e)
        {
            var chat = ViewModel.Chat;
            if (chat != null)
            {
                ViewModel.NavigationService.Navigate(typeof(ForumTopicsPage), chat.Id);
            }
        }

        private void OpenSharedMedia()
        {
            if (_mediaFocused)
            {
                return;
            }

            _profileOffset = ScrollingHost.VerticalOffset;
            _mediaFocused = true;
            ScrollingHost.Visibility = Visibility.Collapsed;
            SharedMediaHost.Visibility = Visibility.Visible;
            ScrollingInfo.Visibility = Visibility.Collapsed;
            InfoPanel.Visibility = Visibility.Visible;
            if (_profileNavigation != null)
            {
                _sharedMedia.OnNavigatedTo(_profileNavigation);
            }
        }

        private void CloseSharedMedia()
        {
            if (!_mediaFocused)
            {
                return;
            }

            _mediaFocused = false;
            if (_profileNavigation != null)
            {
                _sharedMedia.OnNavigatedFrom(_profileNavigation);
            }
            SharedMediaHost.Visibility = Visibility.Collapsed;
            ScrollingHost.Visibility = Visibility.Visible;
            ScrollingInfo.Visibility = Visibility.Visible;
            InfoPanel.Visibility = Visibility.Collapsed;

            var chatId = _profileChatId;
            _ = Dispatcher.RunAsync(Windows.UI.Core.CoreDispatcherPriority.Low, () =>
            {
                if (!_mediaFocused && _profileChatId == chatId)
                {
                    ScrollingHost.ChangeView(null, _profileOffset, null, true);
                }
            });
        }

        public void OnBackRequested(HandledRoutedEventArgs args)
        {
            if (_mediaFocused)
            {
                _sharedMedia.OnBackRequested(args);
                if (!args.Handled)
                {
                    CloseSharedMedia();
                    args.Handled = true;
                }
            }
        }
    }
}
