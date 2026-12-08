#if MODERN_TDLIB
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Threading.Tasks;
using Telegram.Td.Api;
using Khoilegram.Common;
using Khoilegram.Controls;
using Khoilegram.Services;
using Khoilegram.ViewModels;
using Windows.ApplicationModel.DataTransfer;
using Windows.UI.ViewManagement;
using Windows.UI.Text;
using Windows.UI.Xaml;
using Windows.UI.Xaml.Automation;
using Windows.UI.Xaml.Automation.Peers;
using Windows.UI.Xaml.Controls;
using Windows.UI.Xaml.Media;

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
                Icon = MenuFlyoutHelper.CreateIosMenuIcon("ChatTranslate")
            };
            item.Click += async (sender, args) =>
            {
                try
                {
                    await ShowTranslationAsync(message);
                }
                catch (Exception error)
                {
                    Logs.PushDiagnostics.Write("message.translate", $"stage=show_dialog;hresult=0x{error.HResult:X8}");
                }
            };
            flyout.Items.Add(item);
        }

        private async Task ShowTranslationAsync(MessageViewModel message)
        {
            var service = ViewModel.ProtoService;
            var original = message.Content.GetCaption()?.Text;
            if (string.IsNullOrWhiteSpace(original))
            {
                return;
            }

            var canCopy = message.CanBeSaved && ViewModel.Chat?.HasProtectedContent != true;
            var title = LocaleService.Current.GetString("Additional.MessageTranslate");
            var icon = MenuFlyoutHelper.CreateIosMenuIcon("ChatTranslate");
            icon.Margin = new Thickness(0, 0, 10, 0);
            icon.VerticalAlignment = VerticalAlignment.Center;
            var heading = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                Children =
                {
                    icon,
                    new TextBlock { Text = title, FontSize = 23, FontWeight = FontWeights.SemiBold, TextWrapping = TextWrapping.WrapWholeWords }
                }
            };

            var language = new ComboBox
            {
                HorizontalAlignment = HorizontalAlignment.Stretch,
                MinHeight = 44,
                Margin = new Thickness(0, 5, 0, 12)
            };
            AutomationProperties.SetName(language, Strings.Resources.Language);
            foreach (var code in TranslationLanguages)
            {
                language.Items.Add(new ComboBoxItem { Tag = code, Content = new CultureInfo(code).NativeName });
            }

            var appLanguage = SettingsService.Current.LanguagePluralId;
            var initialIndex = Array.IndexOf(TranslationLanguages, appLanguage?.Split('-')[0]);
            if (initialIndex < 0)
            {
                initialIndex = Array.IndexOf(TranslationLanguages, CultureInfo.CurrentUICulture.TwoLetterISOLanguageName);
            }
            language.SelectedIndex = Math.Max(0, initialIndex);

            var resultText = new TextBlock
            {
                TextWrapping = TextWrapping.Wrap,
                FontSize = 17,
                LineHeight = 24,
                IsTextSelectionEnabled = canCopy
            };
            AutomationProperties.SetLiveSetting(resultText, AutomationLiveSetting.Polite);

            var progress = new ProgressRing { Width = 18, Height = 18, Margin = new Thickness(0, 0, 8, 0) };
            var status = new TextBlock { FontSize = 13, TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center };
            AutomationProperties.SetLiveSetting(status, AutomationLiveSetting.Polite);
            var statusRow = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                Children = { progress, status }
            };
            var retry = new Button
            {
                Content = Strings.Resources.Retry,
                Visibility = Visibility.Collapsed,
                Margin = new Thickness(0, 10, 0, 0),
                MinHeight = 44
            };

            var accent = new UISettings().GetColorValue(UIColorType.Accent);
            accent.A = 31;
            var resultCard = new Border
            {
                Background = new SolidColorBrush(accent),
                CornerRadius = new CornerRadius(14),
                Padding = new Thickness(14, 12, 14, 12),
                Child = new StackPanel { Children = { resultText, statusRow, retry } }
            };
            var body = new StackPanel
            {
                Children =
                {
                    new TextBlock { Text = Strings.Resources.Language, FontSize = 13, FontWeight = FontWeights.SemiBold },
                    language,
                    resultCard,
                    new TextBlock
                    {
                        Text = Strings.Resources.MessagePreview, FontSize = 13, FontWeight = FontWeights.SemiBold,
                        Margin = new Thickness(0, 12, 0, 4)
                    },
                    new TextBlock
                    {
                        Text = original, FontSize = 14, Opacity = 0.79,
                        TextWrapping = TextWrapping.Wrap, TextTrimming = TextTrimming.CharacterEllipsis, MaxLines = 3
                    }
                }
            };

            var popup = new ContentPopup
            {
                Title = heading,
                PrimaryButtonText = canCopy ? Strings.Resources.Copy : Strings.Resources.Close,
                SecondaryButtonText = canCopy ? Strings.Resources.Close : string.Empty,
                IsPrimaryButtonEnabled = !canCopy,
                FocusPrimaryButton = false,
                Content = new ScrollViewer
                {
                    Content = body,
                    MaxHeight = 360,
                    VerticalScrollBarVisibility = ScrollBarVisibility.Auto
                }
            };

            string translation = null;
            var revision = 0;
            var cache = new Dictionary<string, string>();
            void ShowResult(string value, string target)
            {
                translation = value;
                resultText.Text = value ?? string.Empty;
                resultText.FlowDirection = new CultureInfo(target).TextInfo.IsRightToLeft
                    ? FlowDirection.RightToLeft : FlowDirection.LeftToRight;
                progress.IsActive = false;
                progress.Visibility = Visibility.Collapsed;
                status.Text = value == null ? Strings.Resources.ErrorOccurred : string.Empty;
                statusRow.Visibility = value == null ? Visibility.Visible : Visibility.Collapsed;
                retry.Visibility = value == null ? Visibility.Visible : Visibility.Collapsed;
                popup.IsPrimaryButtonEnabled = !canCopy || value != null;
            }

            async Task LoadAsync()
            {
                var request = ++revision;
                var target = (language.SelectedItem as ComboBoxItem)?.Tag as string;
                if (target == null)
                {
                    return;
                }

                if (cache.TryGetValue(target, out var translated))
                {
                    ShowResult(translated, target);
                    return;
                }

                translation = null;
                resultText.Text = string.Empty;
                status.Text = Strings.Resources.Loading;
                statusRow.Visibility = Visibility.Visible;
                progress.Visibility = Visibility.Visible;
                progress.IsActive = true;
                retry.Visibility = Visibility.Collapsed;
                popup.IsPrimaryButtonEnabled = !canCopy;

                await Task.Delay(240);
                if (request != revision)
                {
                    return;
                }

                BaseObject response;
                try
                {
                    response = await service.SendAsync(new TranslateMessageText
                    {
                        ChatId = message.ChatId, MessageId = message.Id, ToLanguageCode = target
                    });
                }
                catch (Exception error)
                {
                    Logs.PushDiagnostics.Write("message.translate", $"stage=load;hresult=0x{error.HResult:X8}");
                    response = null;
                }
                if (request != revision)
                {
                    return;
                }

                var result = response as FormattedText;
                translated = string.IsNullOrWhiteSpace(result?.Text) ? null : result.Text;
                if (translated != null)
                {
                    cache[target] = translated;
                }
                ShowResult(translated, target);
            }

            if (canCopy)
            {
                popup.PrimaryButtonClick += (sender, args) =>
                {
                    args.Cancel = true;
                    if (translation == null || !message.CanBeSaved || ViewModel.Chat?.HasProtectedContent == true)
                    {
                        return;
                    }
                    try
                    {
                        var data = new DataPackage();
                        data.SetText(translation);
                        Clipboard.SetContent(data);
                        Clipboard.Flush();
                        status.Text = Strings.Resources.TextCopied;
                    }
                    catch
                    {
                        status.Text = Strings.Resources.ErrorOccurred;
                    }
                    statusRow.Visibility = Visibility.Visible;
                };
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
