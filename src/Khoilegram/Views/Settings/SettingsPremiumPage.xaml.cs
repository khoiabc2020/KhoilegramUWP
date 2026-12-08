using System;
using System.Linq;
using System.Threading.Tasks;
using Telegram.Td.Api;
using Khoilegram.Common;
using Khoilegram.Navigation;
using Khoilegram.Controls;
using Khoilegram.Views.Popups;
using Khoilegram.Services;
using Windows.UI.Xaml;
using Windows.UI.Xaml.Controls;
using Windows.UI.Xaml.Navigation;

namespace Khoilegram.Views.Settings
{
    public sealed partial class SettingsPremiumPage : HostedPage
    {
        private static string Text(string key) => LocaleService.Current.GetString("Additional." + key);

#if MODERN_TDLIB
        private IProtoService _service;
        private User _account;
        private int _visit;
        private bool _savingStatus;
#endif

        public SettingsPremiumPage()
        {
            InitializeComponent();
        }

        protected override async void OnNavigatedTo(NavigationEventArgs e)
        {
            base.OnNavigatedTo(e);
#if MODERN_TDLIB
            _visit++;
            var navigation = WindowContext.GetForCurrentView().NavigationServices
                .OfType<TLNavigationService>().FirstOrDefault(service => ReferenceEquals(service.Frame, Frame));
            _service = navigation?.ProtoService;
            await LoadAsync();
#else
            await Task.CompletedTask;
            AccountStatus.Text = Text("PremiumUnavailable");
#endif
        }

        protected override void OnNavigatedFrom(NavigationEventArgs e)
        {
#if MODERN_TDLIB
            _visit++;
            EmojiChoices.ItemsSource = null;
#endif
            base.OnNavigatedFrom(e);
        }

        private async void Retry_Click(object sender, RoutedEventArgs e)
        {
#if MODERN_TDLIB
            await LoadAsync();
#else
            await Task.CompletedTask;
#endif
        }

#if MODERN_TDLIB
        private async Task LoadAsync()
        {
            var service = _service;
            if (service == null)
            {
                AccountStatus.Text = Text("PremiumUnavailable");
                return;
            }

            var visit = _visit;
            LoadingRing.IsActive = true;
            LoadingRing.Visibility = Visibility.Visible;
            LoadFailure.Visibility = Visibility.Collapsed;
            var accountRequest = service.SendAsync(new GetMe());
            var catalogRequest = service.SendAsync(new GetPremiumFeatures { Source = new PremiumSourceSettings() });
            var results = await Task.WhenAll(accountRequest, catalogRequest);
            if (visit != _visit)
            {
                return;
            }

            _account = results[0] as User;
            AccountStatus.Text = Text(_account == null ? "PremiumUnavailable" : _account.IsPremium ? "PremiumActive" : "PremiumFree");
            StatusSection.Visibility = _account?.IsPremium == true ? Visibility.Visible : Visibility.Collapsed;
            StarsSection.Visibility = _account != null ? Visibility.Visible : Visibility.Collapsed;
            ClearEmojiButton.Visibility = _account?.EmojiStatus != null ? Visibility.Visible : Visibility.Collapsed;

            if (results[1] is PremiumFeatures catalog)
            {
                var benefits = PremiumCatalog.Describe(catalog.Features);
                var limits = PremiumCatalog.Describe(catalog.Limits);
                FeatureList.ItemsSource = benefits;
                LimitList.ItemsSource = limits;
                FeatureSection.Visibility = benefits.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
                LimitSection.Visibility = limits.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
                Logs.PushDiagnostics.Write("premium.catalog", $"result=ok;features={benefits.Count};limits={limits.Count}");
            }
            if (_account == null || !(results[1] is PremiumFeatures))
            {
                LoadFailure.Visibility = Visibility.Visible;
                Logs.PushDiagnostics.Write("premium.catalog", "result=unavailable");
            }

            LoadingRing.IsActive = false;
            LoadingRing.Visibility = Visibility.Collapsed;
        }
#endif

        private async void Emoji_Click(object sender, RoutedEventArgs e)
        {
#if MODERN_TDLIB
            var visit = _visit;
            var service = _service;
            LoadEmojiButton.IsEnabled = false;
            EmojiFeedback.Text = Strings.Resources.Loading;
            var response = await service.SendAsync(new GetDefaultEmojiStatuses());
            if (visit != _visit)
            {
                return;
            }

            var ids = (response as EmojiStatusCustomEmojis)?.CustomEmojiIds?.Take(24).ToArray();
            if (ids == null || ids.Length == 0)
            {
                EmojiFeedback.Text = Text("PremiumEmojiUnavailable");
                LoadEmojiButton.IsEnabled = true;
                return;
            }

            var stickers = await service.SendAsync(new GetCustomEmojiStickers { CustomEmojiIds = ids }) as Stickers;
            if (visit != _visit)
            {
                return;
            }

            var choices = stickers?.StickersValue?.Where(sticker => sticker.FullType is StickerFullTypeCustomEmoji)
                .Select(sticker => new EmojiPickerItem(sticker)).ToArray();
            if (choices == null || choices.Length == 0)
            {
                EmojiFeedback.Text = Text("PremiumEmojiUnavailable");
                LoadEmojiButton.IsEnabled = true;
                return;
            }

            EmojiChoices.ItemsSource = choices;
            EmojiChoices.Visibility = Visibility.Visible;
            ApplyEmojiButton.Visibility = Visibility.Visible;
            LoadEmojiButton.Visibility = Visibility.Collapsed;
            EmojiFeedback.Text = string.Empty;
            foreach (var choice in choices)
            {
                if (visit != _visit)
                {
                    break;
                }

                await choice.LoadThumbnailAsync(service);
            }
#else
            await Task.CompletedTask;
#endif
        }

        private void EmojiSelection_Changed(object sender, SelectionChangedEventArgs e)
        {
#if MODERN_TDLIB
            ApplyEmojiButton.IsEnabled = !_savingStatus && EmojiChoices.SelectedItem is EmojiPickerItem;
#endif
        }

        private async void ApplyEmoji_Click(object sender, RoutedEventArgs e)
        {
#if MODERN_TDLIB
            if (EmojiChoices.SelectedItem is EmojiPickerItem choice)
            {
                await SaveEmojiAsync(new EmojiStatus { Type = new EmojiStatusTypeCustomEmoji { CustomEmojiId = choice.Id } });
            }
#else
            await Task.CompletedTask;
#endif
        }

        private async void ClearEmoji_Click(object sender, RoutedEventArgs e)
        {
#if MODERN_TDLIB
            await SaveEmojiAsync(null);
#else
            await Task.CompletedTask;
#endif
        }

#if MODERN_TDLIB
        private async Task SaveEmojiAsync(EmojiStatus status)
        {
            if (_savingStatus || _account?.IsPremium != true)
            {
                return;
            }

            var visit = _visit;
            _savingStatus = true;
            ApplyEmojiButton.IsEnabled = false;
            ClearEmojiButton.IsEnabled = false;
            var response = await _service.SendAsync(new SetEmojiStatus { EmojiStatus = status });
            _savingStatus = false;
            if (visit != _visit)
            {
                return;
            }

            if (response is Ok)
            {
                ClearEmojiButton.Visibility = status == null ? Visibility.Collapsed : Visibility.Visible;
                EmojiFeedback.Text = Text(status == null ? "PremiumEmojiCleared" : "PremiumEmojiSaved");
            }
            else
            {
                EmojiFeedback.Text = Strings.Resources.ErrorOccurred;
            }

            ApplyEmojiButton.IsEnabled = EmojiChoices.SelectedItem is EmojiPickerItem;
            ClearEmojiButton.IsEnabled = true;
            Logs.PushDiagnostics.Write("premium.emoji_status", response is Ok ? "result=ok" : "result=error");
        }
#endif

        private async void Stars_Click(object sender, RoutedEventArgs e)
        {
#if MODERN_TDLIB
            if (_account == null)
            {
                return;
            }

            await new AccountActivityPopup(_service, new MessageSenderUser(_account.Id), false).ShowQueuedAsync();
#else
            await Task.CompletedTask;
#endif
        }
    }
}
