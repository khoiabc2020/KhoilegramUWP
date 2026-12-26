using System;
using Telegram.Td.Api;
using Khoilegram.Common;
using Khoilegram.Controls;
using Khoilegram.Controls.Gallery;
using Khoilegram.Entities;
using Khoilegram.Services;
using Khoilegram.ViewModels;
using Khoilegram.ViewModels.Delegates;
using Khoilegram.ViewModels.Users;
using Khoilegram.Views.Folders;
using Khoilegram.Views.Popups;
using Khoilegram.Views.Settings;
using Windows.ApplicationModel;
using Windows.Foundation.Metadata;
using Windows.Media.Capture;
using Windows.Storage.Pickers;
using Windows.UI.Xaml;
using Windows.UI.Xaml.Controls;
using Windows.UI.Xaml.Controls.Primitives;
using Windows.UI.Xaml.Navigation;

namespace Khoilegram.Views
{
    public sealed partial class SettingsPage : Page, ISettingsDelegate, IDisposable
    {
        public SettingsViewModel ViewModel => DataContext as SettingsViewModel;

        internal void SetNavigationInset(double height)
        {
            NavigationSpacer.Height = height;
        }

        internal void ApplyTextScale(double scale)
        {
            var metrics = new ChatListMetrics(scale);
            Photo.Width = Photo.Height = metrics.ProfileAvatarSize;
            Title.FontSize = 18 * scale;
            Subtitle.FontSize = metrics.PreviewSize;
            foreach (var section in SettingsSections.Children)
            {
                if (section is StackPanel panel)
                {
                    foreach (var child in panel.Children)
                    {
                        if (child is BadgeButtonWithImage row)
                        {
                            row.FontSize = metrics.TitleSize;
                            row.MinHeight = Math.Max(44, Math.Round(50 * scale));
                        }
                        else if (child is TextBlock heading)
                        {
                            heading.FontSize = metrics.PreviewSize;
                        }
                    }
                }
            }
        }

        public SettingsPage()
        {
            InitializeComponent();
            DataContext = TLContainer.Current.Resolve<SettingsViewModel, ISettingsDelegate>(this);

            NavigationCacheMode = NavigationCacheMode.Required;

            Diagnostics.Text = Package.Current.DisplayName + " " + GetVersion();
            ApplyTextScale(SettingsService.Current.Appearance.ChatListTextScale / 100d);

            if (ApiInfo.CanUseNewFlyoutPlacementMode)
            {
                PhotoFlyout.Placement = FlyoutPlacementMode.BottomEdgeAlignedRight;
            }
        }

        public void Dispose()
        {
            //DataContext = null;
            //Bindings?.Update();
            Bindings?.StopTracking();
        }

        private string GetVersion()
        {
            PackageVersion version = Services.SettingsService.GetAppVersion();
            return $"{version.Major}.{version.Minor}.{version.Build}.{version.Revision}";
        }

        private MasterDetailView _masterDetail;
        public MasterDetailView MasterDetail
        {
            get
            {
                return _masterDetail;
            }
            set
            {
                _masterDetail = value;
                ViewModel.NavigationService = value.NavigationService;
            }
        }

        private void Advanced_Click(object sender, RoutedEventArgs e)
        {
            MasterDetail.NavigationService.Navigate(typeof(SettingsAdvancedPage));
            MasterDetail.NavigationService.GoBackAt(0, false);
        }

        private void Premium_Click(object sender, RoutedEventArgs e)
        {
            MasterDetail.NavigationService.Navigate(typeof(SettingsPremiumPage));
            MasterDetail.NavigationService.GoBackAt(0, false);
        }

        private void Phone_Click(object sender, RoutedEventArgs e)
        {
            MasterDetail.NavigationService.Navigate(typeof(SettingsPhoneIntroPage));
            MasterDetail.NavigationService.GoBackAt(0, false);
        }

        private void Username_Click(object sender, RoutedEventArgs e)
        {
            MasterDetail.NavigationService.Navigate(typeof(SettingsUsernamePage));
            MasterDetail.NavigationService.GoBackAt(0, false);
        }

        public async void EditName_Click(object sender, RoutedEventArgs e)
        {
            var chat = ViewModel.Chat;
            if (chat == null)
            {
                return;
            }

            if (chat.Type is ChatTypePrivate privata)
            {
                var user = ViewModel.ProtoService.GetUser(privata.UserId);
                if (user == null)
                {
                    return;
                }

                var dialog = new EditUserNamePopup(user.FirstName, user.LastName);

                var confirm = await dialog.ShowQueuedAsync();
                if (confirm == ContentDialogResult.Primary)
                {
                    ViewModel.ProtoService.Send(new SetName(dialog.FirstName, dialog.LastName));
                }
            }
        }

        private async void About_Click(object sender, RoutedEventArgs e)
        {
            var chat = ViewModel.Chat;
            if (chat == null)
            {
                return;
            }

            if (chat.Type is ChatTypePrivate privata)
            {
                var user = ViewModel.ProtoService.GetUserFull(privata.UserId);
                if (user == null)
                {
                    return;
                }

                var dialog = new EditYourAboutPopup(user.Bio?.Text);

                var confirm = await dialog.ShowQueuedAsync();
                if (confirm == ContentDialogResult.Primary)
                {
                    ViewModel.ProtoService.Send(new SetBio(dialog.About));
                }
            }
        }

        private void Privacy_Click(object sender, RoutedEventArgs e)
        {
            MasterDetail.NavigationService.Navigate(typeof(SettingsPrivacyAndSecurityPage));
            MasterDetail.NavigationService.GoBackAt(0, false);
        }

        //private void Stickers_Click(object sender, RoutedEventArgs e)
        //{
        //    MasterDetail.NavigationService.Navigate(typeof(SettingsStickersPage));
        //    MasterDetail.NavigationService.GoBackAt(0, false);
        //}

        private void Data_Click(object sender, RoutedEventArgs e)
        {
            MasterDetail.NavigationService.Navigate(typeof(SettingsDataAndStoragePage));
            MasterDetail.NavigationService.GoBackAt(0, false);
        }

        private void Folders_Click(object sender, RoutedEventArgs e)
        {
            MasterDetail.NavigationService.Navigate(typeof(FoldersPage));
            MasterDetail.NavigationService.GoBackAt(0, false);
        }

        private void Notifications_Click(object sender, RoutedEventArgs e)
        {
            MasterDetail.NavigationService.Navigate(typeof(SettingsNotificationsPage));
            MasterDetail.NavigationService.GoBackAt(0, false);
        }

        private void Appearance_Click(object sender, RoutedEventArgs e)
        {
            MasterDetail.NavigationService.Navigate(typeof(SettingsAppearancePage));
            MasterDetail.NavigationService.GoBackAt(0, false);
        }

        private void Devices_Click(object sender, RoutedEventArgs e)
        {
            MasterDetail.NavigationService.Navigate(typeof(SettingsSessionsPage));
            MasterDetail.NavigationService.GoBackAt(0, false);
        }

        private void Language_Click(object sender, RoutedEventArgs e)
        {
            MasterDetail.NavigationService.Navigate(typeof(SettingsLanguagePage));
            MasterDetail.NavigationService.GoBackAt(0, false);
        }

        private void Questions_Click(object sender, RoutedEventArgs e)
        {
            MasterDetail.NavigationService.NavigateToInstant(Strings.Resources.TelegramFaqUrl);
            MasterDetail.NavigationService.GoBackAt(0, false);
        }

        private void PrivacyPolicy_Click(object sender, RoutedEventArgs e)
        {
            MasterDetail.NavigationService.NavigateToInstant(Strings.Resources.PrivacyPolicyUrl);
            MasterDetail.NavigationService.GoBackAt(0, false);
        }

        private async void Photo_Click(object sender, RoutedEventArgs e)
        {
            var chat = ViewModel.Chat;
            if (chat == null)
            {
                return;
            }

            if (chat.Type is ChatTypePrivate)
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
        }

        public async void EditPhoto_Click(object sender, RoutedEventArgs e)
        {
            try {
                var picker = new FileOpenPicker();
                picker.ViewMode = PickerViewMode.Thumbnail;
                picker.SuggestedStartLocation = PickerLocationId.PicturesLibrary;
                picker.FileTypeFilter.AddRange(Constants.MediaTypes);

                var media = await picker.PickSingleMediaAsync();
                if (media != null)
                {
                    var dialog = new EditMediaPopup(media, ImageCropperMask.Ellipse);

                    var confirm = await dialog.ShowAsync();
                    if (confirm == ContentDialogResult.Primary)
                    {
                        ViewModel.EditPhotoCommand.Execute(media);
                    }
                }
            } catch { }
        }

        private async void EditCamera_Click(object sender, RoutedEventArgs e)
        {
            var capture = new CameraCaptureUI();
            capture.VideoSettings.AllowTrimming = true;
            capture.VideoSettings.Format = CameraCaptureUIVideoFormat.Mp4;
            capture.VideoSettings.MaxResolution = CameraCaptureUIMaxVideoResolution.StandardDefinition;
            capture.VideoSettings.MaxDurationInSeconds = 9f;
            capture.PhotoSettings.AllowCropping = true;
            capture.PhotoSettings.Format = CameraCaptureUIPhotoFormat.Jpeg;
            capture.PhotoSettings.MaxResolution = CameraCaptureUIMaxPhotoResolution.HighestAvailable;

            var file = await capture.CaptureFileAsync(CameraCaptureUIMode.PhotoOrVideo);
            if (file != null)
            {
                var media = await StorageMedia.CreateAsync(file);
                var dialog = new EditMediaPopup(media, ImageCropperMask.Ellipse);

                var confirm = await dialog.ShowAsync();
                if (confirm == ContentDialogResult.Primary)
                {
                    ViewModel.EditPhotoCommand.Execute(media);
                }
            }
        }

        #region Binding

        public void UpdateUser(Chat chat, User user, bool secret)
        {
            Photo.Source = PlaceholderHelper.GetUser(ViewModel.ProtoService, user, 64);
            Title.Text = user.GetFullName();

            PremiumBadge.Visibility = ModernTdlibCompatibility.GetUserIsPremium(user) ? Visibility.Visible : Visibility.Collapsed;

            Verified.Visibility = user.VerificationStatus != null ? Visibility.Visible : Visibility.Collapsed;

#if DEBUG
            PhoneNumber.Badge = "+42 --- --- ----";
#else
            if (ViewModel.Settings.UseTestDC)
            {
                PhoneNumber.Badge = "+42 --- --- ----";
            }
            else
            {
                PhoneNumber.Badge = Common.PhoneNumber.Format(user.PhoneNumber);
            }
#endif

            var username = user.Usernames?.EditableUsername;
            Username.Badge = string.IsNullOrEmpty(username) ? Strings.Resources.UsernameEmpty : username;
        }

        public void UpdateUserFullInfo(Chat chat, User user, UserFullInfo fullInfo, bool secret, bool accessToken)
        {
            Bio.Badge = string.IsNullOrEmpty(fullInfo.Bio?.Text) ? Strings.Resources.UserBioDetail : fullInfo.Bio.Text;
        }

        public void UpdateUserStatus(Chat chat, User user)
        {
        }

        public void UpdateChat(Chat chat)
        {
        }

        public void UpdateChatTitle(Chat chat)
        {
        }

        public void UpdateChatPhoto(Chat chat)
        {
        }



        public void UpdateFile(File file)
        {
            var chat = ViewModel.Chat;
            if (chat == null)
            {
                return;
            }

            var user = ViewModel.CacheService.GetUser(chat);
            if (user == null)
            {
                return;
            }

            if (user.UpdateFile(file))
            {
                Photo.Source = PlaceholderHelper.GetUser(ViewModel.ProtoService, user, 64);
            }
        }

        #endregion

        private int _advanced;

        private void Diagnostics_Click(object sender, RoutedEventArgs e)
        {
            _advanced++;

            if (_advanced >= 10)
            {
                _advanced = 0;

                MasterDetail.NavigationService.Navigate(typeof(DiagnosticsPage));
            }
        }
    }
}
