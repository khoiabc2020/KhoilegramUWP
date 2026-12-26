using System;
using Khoilegram.Common;
using Khoilegram.Controls;
using Khoilegram.Services;
using Khoilegram.ViewModels.Settings;
using Windows.ApplicationModel;
using Windows.UI.Xaml;
using Windows.UI.Xaml.Controls;
using Windows.Storage;
using Windows.Storage.Pickers;

namespace Khoilegram.Views.Settings
{
    public sealed partial class SettingsAdvancedPage : HostedPage
    {
        public SettingsAdvancedViewModel ViewModel => DataContext as SettingsAdvancedViewModel;

        public SettingsAdvancedPage()
        {
            InitializeComponent();
            DataContext = TLContainer.Current.Resolve<SettingsAdvancedViewModel>();
            UpdateGroqBadge();
            MediaLogButton.Content = IsVietnamese ? "Xuất log âm thanh và chép lời" : "Export audio and transcription log";
#if CLOUDUPDATES
            if (Package.Current.SignatureKind != PackageSignatureKind.Store)
            {
                FindName(nameof(UpdatePanel));
            }
#endif
#if DESKTOP_BRIDGE
            FindName(nameof(TraySwitch));

            if (ApiInformation.IsTypePresent("Windows.ApplicationModel.FullTrustProcessLauncher"))
            {
                TraySwitch.Visibility = Windows.UI.Xaml.Visibility.Visible;
            }
            else
            {
                TraySwitch.Visibility = Windows.UI.Xaml.Visibility.Collapsed;
            }
#endif
        }

        private static bool IsVietnamese =>
            LocaleService.Current?.Language?.StartsWith("vi", StringComparison.OrdinalIgnoreCase) == true;

        private async void MediaLog_Click(object sender, RoutedEventArgs e)
        {
            MediaLogButton.IsEnabled = false;
            MediaLogStatus.Text = string.Empty;
            try
            {
                var picker = new FileSavePicker
                {
                    SuggestedStartLocation = PickerLocationId.DocumentsLibrary,
                    SuggestedFileName = $"Khoilegram-media-{DateTime.Now:yyyyMMdd-HHmmssfff}"
                };
                picker.FileTypeChoices.Add("Text", new[] { ".txt" });
                var file = await picker.PickSaveFileAsync();
                if (file == null) return;

                var report = await System.Threading.Tasks.Task.Run(Logs.PushDiagnostics.CreateMediaReport);
                await FileIO.WriteTextAsync(file, report);
                MediaLogStatus.Text = IsVietnamese ? "Đã lưu log." : "Log saved.";
            }
            catch (Exception error)
            {
                MediaLogStatus.Text = IsVietnamese
                    ? $"Không lưu được log (0x{error.HResult:X8})."
                    : $"Could not save the log (0x{error.HResult:X8}).";
            }
            finally
            {
                MediaLogButton.IsEnabled = true;
            }
        }

        private void UpdateGroqBadge()
        {
#if MODERN_TDLIB
            var vi = LocaleService.Current?.Language?.StartsWith("vi", StringComparison.OrdinalIgnoreCase) == true;
            GroqKeyButton.Badge = GroqWhisperService.HasCustomApiKey
                ? (vi ? "Key riêng" : "Custom key")
                : (vi ? "Mặc định" : "Default");
#else
            GroqKeyButton.Visibility = Visibility.Collapsed;
#endif
        }

        private async void GroqKey_Click(object sender, RoutedEventArgs e)
        {
#if MODERN_TDLIB
            var vi = LocaleService.Current?.Language?.StartsWith("vi", StringComparison.OrdinalIgnoreCase) == true;
            var box = new PasswordBox
            {
                Password = GroqWhisperService.GetApiKey(),
                PlaceholderText = "gsk_..."
            };
            var hint = new TextBlock
            {
                Text = vi
                    ? "Mặc định app dùng Cloudflare proxy miễn phí. Có thể nhập Groq API key riêng (console.groq.com) nếu muốn."
                    : "Uses the built-in Cloudflare proxy by default. Optionally enter your own Groq API key.",
                TextWrapping = TextWrapping.Wrap,
                Opacity = 0.75,
                FontSize = 13,
                Margin = new Thickness(0, 8, 0, 0)
            };
            var panel = new StackPanel();
            panel.Children.Add(box);
            panel.Children.Add(hint);

            var popup = new ContentPopup
            {
                Title = "Groq Whisper API key",
                Content = panel,
                PrimaryButtonText = vi ? "Lưu" : Strings.Resources.Save,
                SecondaryButtonText = Strings.Resources.Cancel
            };

            if (GroqWhisperService.HasCustomApiKey)
            {
                var clearButton = new HyperlinkButton
                {
                    Content = vi ? "Xóa key riêng (dùng mặc định)" : "Clear custom key (use default)",
                    Margin = new Thickness(0, 6, 0, 0),
                    Padding = new Thickness(0)
                };
                clearButton.Click += (s, args) =>
                {
                    GroqWhisperService.SetApiKey(string.Empty);
                    UpdateGroqBadge();
                    popup.Hide();
                };
                panel.Children.Add(clearButton);
            }

            var result = await popup.ShowQueuedAsync();
            if (result == ContentDialogResult.Primary)
            {
                GroqWhisperService.SetApiKey(box.Password);
                UpdateGroqBadge();
            }
#endif
        }

        private void Shortcuts_Click(object sender, Windows.UI.Xaml.RoutedEventArgs e)
        {
            Frame.Navigate(typeof(SettingsShortcutsPage));
        }

        private void VoIP_Click(object sender, Windows.UI.Xaml.RoutedEventArgs e)
        {
            Frame.Navigate(typeof(SettingsVoIPPage));
        }
    }
}
