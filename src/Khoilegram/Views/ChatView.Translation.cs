#if MODERN_TDLIB
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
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

        private bool _draftAiEditorOpen;

        private bool CanEditDraftWithAi()
        {
            var chat = ViewModel?.Chat;
            return chat != null && !(chat.Type is ChatTypeSecret) && ViewModel.Search == null &&
                !string.IsNullOrWhiteSpace(ViewModel.GetText(TextGetOptions.NoHidden));
        }

        private void UpdateAiEditorButton()
        {
            ButtonAiEditor.Visibility = CanEditDraftWithAi() ? Visibility.Visible : Visibility.Collapsed;
        }

        private void AddDraftTranslationAction(MenuFlyout flyout)
        {
            if (!CanEditDraftWithAi())
            {
                return;
            }

            var item = new MenuFlyoutItem
            {
                Text = LocaleService.Current.GetString("Additional.AiDraftEditor"),
                Icon = MenuFlyoutHelper.CreateIosMenuIcon("ChatTranslate")
            };
            item.Click += async (sender, args) => await ShowDraftTranslationAsync();
            flyout.Items.Add(item);
        }

        private void AddAutoRewriteSendActions(MenuFlyout flyout)
        {
            if (!CanEditDraftWithAi() || ViewModel.ComposerHeader?.EditingMessage != null)
            {
                return;
            }

            var viewModel = ViewModel;
            var chatId = viewModel.Chat.Id;
            var locale = LocaleService.Current;
            if (viewModel.Settings.GetDraftRewrite(chatId) == null)
            {
                var configure = new MenuFlyoutItem
                {
                    Text = locale.GetString("Additional.AiDraftEditor"),
                    Icon = MenuFlyoutHelper.CreateIosMenuIcon("ChatTranslate")
                };
                configure.Click += async (sender, args) => await ShowDraftTranslationAsync();
                flyout.Items.Add(configure);
            }
            else
            {
                flyout.CreateFlyoutItem(new RelayCommand(() => viewModel.Settings.SetDraftRewrite(chatId, null)),
                    locale.GetString("Additional.AiDraftAutoOff"), MenuFlyoutHelper.CreateIosMenuIcon("ChatTranslate"));
                flyout.CreateFlyoutItem(new RelayCommand(async () =>
                {
                    if (ViewModel == viewModel && viewModel.Chat?.Id == chatId)
                    {
                        await TextField.SendAsync(skipAutoRewrite: true);
                    }
                }), locale.GetString("Additional.AiDraftSendOriginal"), MenuFlyoutHelper.CreateIosMenuIcon("Send"));
            }
            flyout.CreateFlyoutSeparator();
        }

        private async Task ShowDraftTranslationAsync()
        {
            if (_draftAiEditorOpen || !CanEditDraftWithAi())
            {
                return;
            }

            var viewModel = ViewModel;
            var chatId = viewModel.Chat.Id;
            var threadId = viewModel.ThreadId;
            var draft = viewModel.GetFormattedText();
            if (string.IsNullOrWhiteSpace(draft?.Text))
            {
                return;
            }

            bool IsDraftCurrent() => ViewModel == viewModel && viewModel.Chat?.Id == chatId &&
                viewModel.ThreadId == threadId && viewModel.GetFormattedText()?.Text == draft.Text;

            var locale = LocaleService.Current;
            var caption = locale.GetString("Additional.AiDraftEditor");
            var modeLabels = new[]
            {
                locale.GetString("Additional.MessageTranslate"),
                locale.GetString("Additional.AiDraftRestyle"),
                locale.GetString("Additional.AiDraftProofread")
            };
            var language = CreateTranslationLanguagePicker();
            var style = new ComboBox
            {
                HorizontalAlignment = HorizontalAlignment.Stretch, MinHeight = 44,
                Margin = new Thickness(0, 5, 0, 8)
            };
            AutomationProperties.SetName(style, modeLabels[1]);
            foreach (var option in viewModel.ProtoService.TextCompositionStyles)
            {
                if (!string.IsNullOrWhiteSpace(option?.Name) && !string.IsNullOrWhiteSpace(option.Title))
                {
                    style.Items.Add(new ComboBoxItem { Tag = option.Name, Content = option.Title });
                }
            }
            var emojis = new CheckBox { Content = locale.GetString("Additional.AiDraftAddEmoji") };
            var resultText = new TextBlock
            {
                FontSize = 17, LineHeight = 23, Margin = new Thickness(0, 6, 0, 0),
                TextWrapping = TextWrapping.Wrap, IsTextSelectionEnabled = true,
                TextAlignment = TextAlignment.DetectFromContent
            };
            var status = new TextBlock { FontSize = 13, TextWrapping = TextWrapping.Wrap };
            AutomationProperties.SetLiveSetting(status, AutomationLiveSetting.Polite);
            var activity = new ProgressBar { Visibility = Visibility.Collapsed };
            var bodyBrush = App.Current.Resources["KhoilegramControlBrush"] as Brush;

            var tabs = new Grid();
            var tabButtons = new Button[modeLabels.Length];
            for (var i = 0; i < modeLabels.Length; i++)
            {
                tabs.ColumnDefinitions.Add(new ColumnDefinition());
                var tab = CreateAiEditorButton(modeLabels[i]);
                tab.MinHeight = 52;
                tab.Content = new StackPanel
                {
                    Children =
                    {
                        i == 2 ? (IconElement)new SymbolIcon(Symbol.Accept) :
                            MenuFlyoutHelper.CreateIosMenuIcon(i == 0 ? "ChatTranslate" : "ChatEdit"),
                        new TextBlock
                        {
                            Text = modeLabels[i], FontSize = 12, MaxLines = 2, TextWrapping = TextWrapping.Wrap,
                            Margin = new Thickness(0, 3, 0, 0),
                            TextTrimming = TextTrimming.CharacterEllipsis, TextAlignment = TextAlignment.Center
                        }
                    }
                };
                AutomationProperties.SetName(tab, modeLabels[i]);
                tab.Margin = new Thickness(0, 0, i == modeLabels.Length - 1 ? 0 : 4, 0);
                Grid.SetColumn(tab, i);
                tabs.Children.Add(tab);
                tabButtons[i] = tab;
            }

            var retry = CreateAiEditorButton(Strings.Resources.Retry);
            retry.HorizontalAlignment = HorizontalAlignment.Left;
            retry.Margin = new Thickness(0, 6, 0, 0);
            var copy = CreateAiEditorIconButton("ChatCopy", Strings.Resources.Copy, 40);
            var send = CreateAiEditorIconButton("Send", Strings.Resources.Send, 50);
            var close = CreateAiEditorIconButton("NavClose", Strings.Resources.Close, 40);
            var canSend = (viewModel.Type == DialogType.History || viewModel.Type == DialogType.Thread) &&
                viewModel.ComposerHeader?.EditingMessage == null;
            send.Visibility = canSend ? Visibility.Visible : Visibility.Collapsed;
            var autoRewrite = new ToggleSwitch
            {
                OnContent = null, OffContent = null, MinWidth = 0
            };
            var autoLabel = locale.GetString("Additional.AiDraftAuto");
            AutomationProperties.SetName(autoRewrite, autoLabel);
            var saved = canSend ? viewModel.Settings.GetDraftRewrite(chatId) : null;
            var original = CreateTranslationOriginal(draft.Text, false);
            var resultTitle = new TextBlock { FontWeight = FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center };
            var autoSummary = new TextBlock
            {
                TextWrapping = TextWrapping.Wrap, FontSize = 12, Margin = new Thickness(0, 3, 0, 0),
                Foreground = App.Current.Resources["PageHeaderDisabledBrush"] as Brush
            };
            var autoCard = new Border
            {
                Background = bodyBrush, CornerRadius = new CornerRadius(12), Padding = new Thickness(12, 4, 6, 4),
                Margin = new Thickness(0, 10, 0, 0),
                Visibility = canSend ? Visibility.Visible : Visibility.Collapsed,
                Child = CreateAiEditorRow(new StackPanel
                {
                    VerticalAlignment = VerticalAlignment.Center,
                    Children = { new TextBlock { Text = autoLabel, TextWrapping = TextWrapping.Wrap }, autoSummary }
                }, autoRewrite)
            };
            var resultCard = new Border
            {
                Background = bodyBrush, CornerRadius = new CornerRadius(14), Padding = new Thickness(12, 2, 12, 10),
                Child = new StackPanel
                {
                    Children =
                    {
                        original,
                        new Border { Height = 1, Background = App.Current.Resources["KhoilegramSelectionBrush"] as Brush, Margin = new Thickness(0, 8, 0, 2) },
                        CreateAiEditorRow(resultTitle, copy), language, style, emojis, activity, status, resultText, retry
                    }
                }
            };
            language.Margin = style.Margin = new Thickness(0);
            var apply = CreateAiEditorButton(locale.GetString("Additional.ApplyDraftTranslation"));
            apply.MinHeight = send.MinHeight = 44;
            apply.Background = send.Background = App.Current.Resources["KhoilegramActionBrush"] as Brush;
            apply.Foreground = send.Foreground = App.Current.Resources["KhoilegramActionTextBrush"] as Brush;
            send.Margin = new Thickness(8, 0, 0, 0);
            var scroll = new ScrollViewer
            {
                Margin = new Thickness(0, 10, 0, 10),
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                Content = new StackPanel { Children = { resultCard, autoCard } }
            };
            var heading = new TextBlock
            {
                Text = caption, FontSize = 22, FontWeight = FontWeights.SemiBold,
                TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center
            };
            var popup = new ContentPopup
            {
                TitleTemplate = null, VerticalAlignment = VerticalAlignment.Bottom, IsFullWindow = true,
                FocusPrimaryButton = false,
                Content = new StackPanel
                {
                    Margin = new Thickness(10, 0, 10, 0),
                    Children =
                    {
                        CreateAiEditorRow(heading, close),
                        new Border { Child = tabs, Background = bodyBrush, CornerRadius = new CornerRadius(14), Padding = new Thickness(4) },
                        scroll, CreateAiEditorRow(apply, send)
                    }
                }
            };
            var appView = ApplicationView.GetForCurrentView();
            void ResizeEditor(ApplicationView sender, object args)
            {
                var bounds = sender.VisibleBounds;
                var width = Math.Min(520, Math.Max(1, bounds.Width - 12));
                popup.MinWidth = Math.Min(280, width);
                popup.Width = popup.MaxWidth = width;
                popup.MaxHeight = bounds.Height;
                scroll.MaxHeight = Math.Max(72, bounds.Height - 202);
            }

            var mode = saved?.Mode ?? DraftRewriteMode.Translate;
            if (saved != null)
            {
                var savedLanguage = language.Items.OfType<ComboBoxItem>().FirstOrDefault(item => Equals(item.Tag, saved.Language));
                var savedStyle = style.Items.OfType<ComboBoxItem>().FirstOrDefault(item => Equals(item.Tag, saved.StyleName));
                if (savedLanguage != null) language.SelectedItem = savedLanguage;
                if (savedStyle != null) style.SelectedItem = savedStyle;
                emojis.IsChecked = saved.AddEmojis;
                autoRewrite.IsOn = true;
            }

            FormattedText result = null;
            var revision = 0;
            var applyRequested = false;
            var sendRequested = false;
            var previews = new Dictionary<DraftRewriteMode, (DraftRewritePreference Preference, FormattedText Text)>();
            var debounce = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(240) };

            DraftRewritePreference GetPreference() => new DraftRewritePreference(mode,
                (language.SelectedItem as ComboBoxItem)?.Tag as string,
                (style.SelectedItem as ComboBoxItem)?.Tag as string, emojis.IsChecked == true);

            void SaveAutoRewrite()
            {
                if (!canSend || !IsDraftCurrent())
                {
                    return;
                }

                var preference = GetPreference();
                if (autoRewrite.IsOn && preference.IsValid)
                {
                    viewModel.Settings.SetDraftRewrite(chatId, preference);
                }
                else if (!autoRewrite.IsOn && viewModel.Settings.GetDraftRewrite(chatId) != null)
                {
                    viewModel.Settings.SetDraftRewrite(chatId, null);
                }

                autoRewrite.IsEnabled = preference.IsValid || autoRewrite.IsOn;
                var active = viewModel.Settings.GetDraftRewrite(chatId);
                var detail = active?.Mode == DraftRewriteMode.Translate
                    ? language.Items.OfType<ComboBoxItem>().FirstOrDefault(item => Equals(item.Tag, active.Language))?.Content as string
                    : active?.Mode == DraftRewriteMode.Restyle
                        ? style.Items.OfType<ComboBoxItem>().FirstOrDefault(item => Equals(item.Tag, active.StyleName))?.Content as string
                        : null;
                autoSummary.Text = active == null ? string.Empty :
                    modeLabels[(int)active.Mode] + (string.IsNullOrEmpty(detail) ? string.Empty : " · " + detail);
                autoSummary.Visibility = active == null ? Visibility.Collapsed : Visibility.Visible;
            }

            void ShowResult(FormattedText value)
            {
                result = value;
                resultText.Text = value?.Text ?? string.Empty;
                resultText.Visibility = value == null ? Visibility.Collapsed : Visibility.Visible;
                apply.IsEnabled = copy.IsEnabled = send.IsEnabled = value != null;
            }

            void ShowStatus(string message, bool loading = false, bool canRetry = false)
            {
                status.Text = message ?? string.Empty;
                status.Visibility = string.IsNullOrEmpty(message) ? Visibility.Collapsed : Visibility.Visible;
                var animate = loading && !SettingsService.Current.Appearance.ReduceEffects;
                activity.IsIndeterminate = animate;
                activity.Visibility = animate ? Visibility.Visible : Visibility.Collapsed;
                retry.Visibility = canRetry ? Visibility.Visible : Visibility.Collapsed;
            }

            async Task LoadPreviewAsync()
            {
                var preference = GetPreference();
                if (!preference.IsValid || !IsDraftCurrent())
                {
                    return;
                }

                var request = ++revision;
                ShowStatus(Strings.Resources.Loading, loading: true);
                BaseObject response = null;
                try
                {
                    response = await viewModel.ProtoService.SendAsync(preference.CreateRequest(draft));
                }
                catch (Exception error)
                {
                    Logs.PushDiagnostics.Write("draft.ai", $"hresult=0x{error.HResult:X8}");
                }

                if (request != revision || !IsDraftCurrent())
                {
                    return;
                }

                var edited = DraftRewritePreference.GetResult(response);
                if (!string.IsNullOrWhiteSpace(edited?.Text))
                {
                    previews[mode] = (preference, edited);
                    ShowResult(edited);
                    ShowStatus(edited.Text == draft.Text ? locale.GetString("Additional.AiDraftUnchanged") : null);
                }
                else
                {
                    Logs.PushDiagnostics.Write("draft.ai", $"mode={preference.Mode};code={(response as Error)?.Code}");
                    var premiumLimit = response is Error error &&
                        (error.Message == "AICOMPOSE_FLOOD_PREMIUM" || error.Message == "SUMMARY_FLOOD_PREMIUM");
                    ShowStatus(premiumLimit ? locale.GetString("Additional.DraftAiLimitReached") : Strings.Resources.ErrorOccurred,
                        canRetry: !premiumLimit);
                }
            }

            void OptionsChanged()
            {
                ++revision;
                debounce.Stop();
                var preference = GetPreference();
                language.Visibility = mode == DraftRewriteMode.Translate ? Visibility.Visible : Visibility.Collapsed;
                style.Visibility = mode == DraftRewriteMode.Restyle ? Visibility.Visible : Visibility.Collapsed;
                emojis.Visibility = mode == DraftRewriteMode.Proofread ? Visibility.Collapsed : Visibility.Visible;
                resultTitle.Text = locale.GetString(mode == DraftRewriteMode.Translate
                    ? "Additional.AiDraftTarget" : "Additional.AiDraftPreview");
                for (var i = 0; i < tabButtons.Length; i++)
                {
                    var selected = i == (int)mode;
                    tabButtons[i].Background = selected
                        ? App.Current.Resources["KhoilegramSelectionBrush"] as Brush
                        : bodyBrush;
                    tabButtons[i].Foreground = selected ? App.Current.Resources["KhoilegramAccentBrush"] as Brush : popup.Foreground;
                }

                SaveAutoRewrite();
                if (previews.TryGetValue(mode, out var cached) && preference.Matches(cached.Preference))
                {
                    ShowResult(cached.Text);
                    ShowStatus(cached.Text.Text == draft.Text ? locale.GetString("Additional.AiDraftUnchanged") : null);
                }
                else
                {
                    ShowResult(null);
                    if (preference.IsValid)
                    {
                        ShowStatus(Strings.Resources.Loading, loading: true);
                        debounce.Start();
                    }
                    else
                    {
                        ShowStatus(locale.GetString(style.Items.Count == 0
                            ? "Additional.AiDraftStylesUnavailable" : "Additional.AiDraftChooseStyle"));
                    }
                }
            }

            for (var i = 0; i < tabButtons.Length; i++)
            {
                var tabMode = (DraftRewriteMode)i;
                tabButtons[i].Click += (sender, args) =>
                {
                    if (mode != tabMode)
                    {
                        mode = tabMode;
                        OptionsChanged();
                    }
                };
            }

            debounce.Tick += async (sender, args) => { debounce.Stop(); await LoadPreviewAsync(); };
            retry.Click += async (sender, args) => await LoadPreviewAsync();
            language.SelectionChanged += (sender, args) => OptionsChanged();
            style.SelectionChanged += (sender, args) => OptionsChanged();
            emojis.Checked += (sender, args) => OptionsChanged();
            emojis.Unchecked += (sender, args) => OptionsChanged();
            autoRewrite.Toggled += (sender, args) => SaveAutoRewrite();
            popup.Opened += (sender, args) => OptionsChanged();
            popup.Closed += (sender, args) => { ++revision; debounce.Stop(); };
            close.Click += (sender, args) => popup.Hide();

            copy.Click += (sender, args) =>
            {
                if (result == null) return;
                try
                {
                    var data = new DataPackage();
                    data.SetText(result.Text);
                    Clipboard.SetContent(data);
                    Clipboard.Flush();
                    ShowStatus(Strings.Resources.TextCopied);
                }
                catch (Exception)
                {
                    ShowStatus(Strings.Resources.ErrorOccurred);
                }
            };
            void CommitPreview(bool shouldSend)
            {
                if (result != null && IsDraftCurrent())
                {
                    applyRequested = true;
                    sendRequested = shouldSend;
                    popup.Hide();
                }
            }
            apply.Click += (sender, args) => CommitPreview(false);
            send.Click += (sender, args) => CommitPreview(true);

            ShowResult(null);
            ShowStatus(null);
            ResizeEditor(appView, null);
            appView.VisibleBoundsChanged += ResizeEditor;
            _draftAiEditorOpen = true;
            try
            {
                InputPane.GetForCurrentView().TryHide();
                await popup.ShowQueuedAsync();
                if (applyRequested && result != null && IsDraftCurrent())
                {
                    viewModel.SetText(result, !sendRequested);
                    if (sendRequested)
                    {
                        await TextField.SendAsync(skipAutoRewrite: true);
                    }
                }
            }
            finally
            {
                appView.VisibleBoundsChanged -= ResizeEditor;
                debounce.Stop();
                ++revision;
                _draftAiEditorOpen = false;
            }
        }

        private static Grid CreateAiEditorRow(FrameworkElement content, Control action)
        {
            var grid = new Grid();
            grid.ColumnDefinitions.Add(new ColumnDefinition());
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            Grid.SetColumn(action, 1);
            grid.Children.Add(content);
            grid.Children.Add(action);
            return grid;
        }

        private static Button CreateAiEditorIconButton(string icon, string label, int width)
        {
            var button = CreateAiEditorButton(null);
            button.Content = MenuFlyoutHelper.CreateIosMenuIcon(icon);
            button.Width = width;
            AutomationProperties.SetName(button, label);
            ToolTipService.SetToolTip(button, label);
            return button;
        }

        private static Button CreateAiEditorButton(string label)
        {
            return new Button
            {
                Content = label, MinHeight = 42, Padding = new Thickness(6, 0, 6, 0),
                HorizontalAlignment = HorizontalAlignment.Stretch,
                Style = App.Current.Resources["KhoilegramPillButtonStyle"] as Style
            };
        }

        private static ComboBox CreateTranslationLanguagePicker()
        {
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
            return language;
        }

        private static StackPanel CreateTranslationOriginal(string text, bool canCopy)
        {
            var locale = LocaleService.Current;
            var content = new TextBlock
            {
                Text = text, FontSize = 16, LineHeight = 22, MaxLines = 2,
                TextWrapping = TextWrapping.Wrap, TextTrimming = TextTrimming.CharacterEllipsis,
                TextAlignment = TextAlignment.DetectFromContent, IsTextSelectionEnabled = canCopy
            };
            var expand = CreateAiEditorButton(locale.GetString("Additional.AiDraftExpand"));
            expand.Visibility = text.Length > 44 || text.IndexOfAny(new[] { '\r', '\n' }) >= 0
                ? Visibility.Visible : Visibility.Collapsed;
            expand.Click += (sender, args) =>
            {
                content.MaxLines = content.MaxLines == 2 ? 0 : 2;
                expand.Content = locale.GetString(content.MaxLines == 2 ? "Additional.AiDraftExpand" : "Additional.AiDraftCollapse");
            };
            var heading = new TextBlock
            {
                Text = locale.GetString("Additional.AiDraftOriginal"), TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 4, 6, 4), FontWeight = FontWeights.SemiBold,
                VerticalAlignment = VerticalAlignment.Center
            };
            return new StackPanel { Children = { CreateAiEditorRow(heading, expand), content } };
        }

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

        private void AddChatTranslationAction(MenuFlyout flyout, Chat chat)
        {
            var viewModel = ViewModel;
            var action = new MenuFlyoutItem
            {
                Text = LocaleService.Current.GetString("Additional.TranslateChat"),
                Icon = MenuFlyoutHelper.CreateIosMenuIcon("ChatTranslate")
            };
            action.Click += async (sender, args) =>
            {
                if (ViewModel != viewModel || viewModel.Chat?.Id != chat.Id) return;
                var recent = viewModel.Items.Reverse()
                    .Where(message => message.ChatId == chat.Id && message.Id != 0 && message.SendingState == null &&
                        !message.IsService() && !string.IsNullOrWhiteSpace(message.Content.GetCaption()?.Text))
                    .Take(8).Reverse().ToArray();
                if (recent.Length == 0)
                {
                    await new ContentPopup
                    {
                        Title = action.Text, PrimaryButtonText = Strings.Resources.Close,
                        Content = new TextBlock { Text = LocaleService.Current.GetString("Additional.TranslateChatEmpty"), TextWrapping = TextWrapping.Wrap }
                    }.ShowQueuedAsync();
                    return;
                }
                try { await ShowTranslationAsync(recent, true); }
                catch (Exception error) { Logs.PushDiagnostics.Write("chat.translate", $"hresult=0x{error.HResult:X8}"); }
            };
            flyout.Items.Add(action);
        }

        private Task ShowTranslationAsync(MessageViewModel message) => ShowTranslationAsync(new[] { message }, false);

        private async Task ShowTranslationAsync(IReadOnlyList<MessageViewModel> messages, bool chatPreview)
        {
            var viewModel = ViewModel;
            var service = viewModel.ProtoService;
            var original = string.Join(Environment.NewLine + Environment.NewLine, messages.Select(item => item.Content.GetCaption()?.Text));
            if (string.IsNullOrWhiteSpace(original))
            {
                return;
            }

            var canCopy = messages.All(message => message.CanBeSaved) && viewModel.Chat?.HasProtectedContent != true;
            var title = LocaleService.Current.GetString(chatPreview ? "Additional.TranslateRecentMessages" : "Additional.MessageTranslate");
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

            var language = CreateTranslationLanguagePicker();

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
            var originalCard = new Border
            {
                Background = App.Current.Resources["KhoilegramControlBrush"] as Brush,
                CornerRadius = new CornerRadius(14), Padding = new Thickness(12, 2, 12, 12),
                Margin = new Thickness(0, 0, 0, 10), Child = CreateTranslationOriginal(original, canCopy)
            };
            var body = new StackPanel
            {
                Children =
                {
                    originalCard,
                    new TextBlock { Text = LocaleService.Current.GetString("Additional.AiDraftTarget"), FontSize = 13, FontWeight = FontWeights.SemiBold },
                    language,
                    resultCard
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

                var translations = new List<string>(messages.Count);
                try
                {
                    foreach (var message in messages)
                    {
                        if (request != revision || viewModel != ViewModel || viewModel.Chat?.Id != message.ChatId) return;
                        var response = await service.SendAsync(new TranslateMessageText
                        {
                            ChatId = message.ChatId, MessageId = message.Id, ToLanguageCode = target
                        });
                        var result = response as FormattedText;
                        if (string.IsNullOrWhiteSpace(result?.Text))
                        {
                            if (request == revision) ShowResult(null, target);
                            return;
                        }
                        translations.Add(result.Text);
                    }
                }
                catch (Exception error)
                {
                    Logs.PushDiagnostics.Write("message.translate", $"stage=load;hresult=0x{error.HResult:X8}");
                    translations.Clear();
                }
                if (request != revision || viewModel != ViewModel || viewModel.Chat?.Id != messages[0].ChatId)
                {
                    return;
                }

                translated = translations.Count == 0 ? null : string.Join(Environment.NewLine + Environment.NewLine, translations);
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
                    if (translation == null || viewModel != ViewModel || messages.Any(message => !message.CanBeSaved) ||
                        ViewModel.Chat?.HasProtectedContent == true)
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
