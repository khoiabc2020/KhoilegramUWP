#if MODERN_TDLIB
using System;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using Telegram.Td.Api;
using Khoilegram.Common;
using Khoilegram.Controls;
using Khoilegram.ViewModels;
using Windows.UI.Xaml;
using Windows.UI.Xaml.Automation;
using Windows.UI.Xaml.Automation.Peers;
using Windows.UI.Xaml.Controls;

using Khoilegram.Services;

namespace Khoilegram.Views
{
    public sealed partial class ChatView
    {
        private static readonly string[] TranslationLanguages =
        {
            "en", "vi", "de", "es", "fr", "id", "it", "ja", "ko", "pt", "ru", "th", "tr", "uk", "zh"
        };

        private void AddTranslationAction(MenuFlyout flyout, MessageViewModel message)
        {
            if (ViewModel.Chat?.Type is ChatTypeSecret || message.Id == 0 || string.IsNullOrWhiteSpace(message.Content.GetCaption()?.Text))
            {
                return;
            }

            var item = new MenuFlyoutItem
            {
                Text = LocaleService.Current.GetString("Additional.MessageTranslate"),
                Icon = MenuFlyoutHelper.CreateIosMenuIcon("SettingsLanguage")
            };
            item.Click += async (sender, args) => await ShowTranslationAsync(message);
            flyout.Items.Add(item);
        }

        private async Task ShowTranslationAsync(MessageViewModel message)
        {
            var service = ViewModel.ProtoService;
            var language = new ComboBox { HorizontalAlignment = HorizontalAlignment.Stretch, Margin = new Thickness(0, 0, 0, 10) };
            AutomationProperties.SetName(language, Strings.Resources.Language);
            foreach (var code in TranslationLanguages)
            {
                language.Items.Add(new ComboBoxItem { Tag = code, Content = new CultureInfo(code).NativeName });
            }

            var deviceLanguage = CultureInfo.CurrentUICulture.TwoLetterISOLanguageName;
            var initialIndex = Array.IndexOf(TranslationLanguages, deviceLanguage);
            language.SelectedIndex = Math.Max(0, initialIndex);
            var text = new TextBlock { TextWrapping = TextWrapping.Wrap, FontSize = 16, IsTextSelectionEnabled = true };
            AutomationProperties.SetLiveSetting(text, AutomationLiveSetting.Polite);
            var retry = new Button { Content = Strings.Resources.Retry, Visibility = Visibility.Collapsed, MinHeight = 44 };
            var panel = new StackPanel();
            panel.Children.Add(language);
            panel.Children.Add(new ScrollViewer { Content = text, MaxHeight = 250, VerticalScrollBarVisibility = ScrollBarVisibility.Auto });
            panel.Children.Add(retry);
            var popup = new ContentPopup
            {
                Title = LocaleService.Current.GetString("Additional.MessageTranslate"),
                PrimaryButtonText = Strings.Resources.OK,
                Content = panel
            };

            var revision = 0;
            async Task LoadAsync()
            {
                var token = ++revision;
                var target = (language.SelectedItem as ComboBoxItem)?.Tag as string;
                text.Text = Strings.Resources.Loading;
                retry.Visibility = Visibility.Collapsed;
                await Task.Delay(240);
                if (token != revision || string.IsNullOrEmpty(target))
                {
                    return;
                }

                var response = await service.SendAsync(new TranslateMessageText
                {
                    ChatId = message.ChatId, MessageId = message.Id, ToLanguageCode = target
                });
                if (token != revision)
                {
                    return;
                }

                if (response is FormattedText result && !string.IsNullOrWhiteSpace(result.Text))
                {
                    text.Text = result.Text;
                }
                else
                {
                    text.Text = Strings.Resources.ErrorOccurred;
                    retry.Visibility = Visibility.Visible;
                }
            }

            popup.Opened += async (sender, args) => await LoadAsync();
            popup.Closed += (sender, args) => revision++;
            language.SelectionChanged += async (sender, args) => await LoadAsync();
            retry.Click += async (sender, args) => await LoadAsync();
            await popup.ShowQueuedAsync();
        }
    }
}
#endif
