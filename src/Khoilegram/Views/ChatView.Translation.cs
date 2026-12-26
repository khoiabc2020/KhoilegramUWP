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
using Windows.UI.Core;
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
        private static readonly IReadOnlyDictionary<string, string> TranslationLanguageNames =
            TranslationLanguages.ToDictionary(code => code, code => new CultureInfo(code).NativeName);

        private TaskCompletionSource<bool?> _draftAiEditorCompletion;

        private bool CloseDraftAiEditor()
        {
            var completion = _draftAiEditorCompletion;
            if (completion == null)
            {
                return false;
            }

            completion.TrySetResult(null);
            return true;
        }

        private bool CanEditDraftWithAi()
        {
            var chat = ViewModel?.Chat;
            return chat != null && !(chat.Type is ChatTypeSecret) && ViewModel.Search == null &&
                !string.IsNullOrWhiteSpace(ViewModel.GetText(TextGetOptions.NoHidden));
        }

        private void UpdateAiEditorButton()
        {
            UpdateComposerDensity();
            UpdateComposerAutoRewrite();
        }

        private void UpdateComposerDensity()
        {
            // Keep the mobile composer focused on the draft and primary actions. The AI editor
            // remains available from the More menu, where it does not steal typing width.
            var compact = TextArea.ActualWidth < 520;
            TextField.MaxHeight = compact ? 144 : 192;
            ButtonAiEditor.Visibility = !compact && CanEditDraftWithAi()
                ? Visibility.Visible : Visibility.Collapsed;
        }

        private void UpdateComposerAutoRewrite()
        {
            var viewModel = ViewModel;
            var chat = viewModel?.Chat;
            var preference = chat != null && !(chat.Type is ChatTypeSecret) &&
                viewModel.ComposerHeader?.EditingMessage == null &&
                (viewModel.Type == DialogType.History || viewModel.Type == DialogType.Thread || viewModel.Type == DialogType.ScheduledMessages)
                ? viewModel.Settings.GetDraftRewrite(chat.Id) : null;
            var locale = LocaleService.Current;
            var autoTranslate = preference?.Mode == DraftRewriteMode.Translate;
            string label = null;
            if (autoTranslate)
            {
                label = string.Format(locale.GetString("Additional.AiDraftAutoLanguage"),
                    TranslationLanguageNames.TryGetValue(preference.Language, out var language) ? language : preference.Language);
            }
            var notice = preference != null ? TextField.DraftRewriteNotice : null;
            ComposerAutoRewriteStatus.Text = notice == null ? label ?? string.Empty : locale.GetString(notice);
            ComposerAutoRewriteStatus.Visibility = string.IsNullOrEmpty(ComposerAutoRewriteStatus.Text)
                ? Visibility.Collapsed : Visibility.Visible;
            AutomationProperties.SetName(btnSendMessage, label ?? Strings.Resources.Send);
            ToolTipService.SetToolTip(btnSendMessage, label ?? Strings.Resources.Send);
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
            AddDraftTranslationAction(flyout);
            if (viewModel.Settings.GetDraftRewrite(chatId) != null)
            {
                flyout.CreateFlyoutItem(new RelayCommand(() =>
                {
                    viewModel.Settings.SetDraftRewrite(chatId, null);
                    UpdateComposerAutoRewrite();
                }), locale.GetString(viewModel.Settings.GetDraftRewrite(chatId)?.Mode == DraftRewriteMode.Translate
                    ? "Additional.AiDraftAutoTranslateOff" : "Additional.AiDraftAutoOff"), MenuFlyoutHelper.CreateIosMenuIcon("ChatTranslate"));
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
            if (_draftAiEditorCompletion != null || !CanEditDraftWithAi())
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
            var choiceStyle = App.Current.Resources["PlainComboBoxStyle"] as Style;
            language.Style = choiceStyle;
            language.MinWidth = 0;
            language.MinHeight = 40;
            language.Margin = new Thickness(0);
            language.FontSize = 14;
            var styleButtons = new List<Button>();
            var styleStrip = new StackPanel { Orientation = Orientation.Horizontal };
            var styles = new ScrollViewer
            {
                HorizontalScrollMode = ScrollMode.Enabled,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Hidden,
                VerticalScrollMode = ScrollMode.Disabled,
                VerticalScrollBarVisibility = ScrollBarVisibility.Disabled,
                ZoomMode = ZoomMode.Disabled,
                Content = styleStrip
            };
            AutomationProperties.SetName(styles, modeLabels[1]);
            foreach (var option in viewModel.ProtoService.TextCompositionStyles)
            {
                if (!string.IsNullOrWhiteSpace(option?.Name) && !string.IsNullOrWhiteSpace(option.Title))
                {
                    var button = CreateAiEditorButton(option.Title);
                    button.Tag = option.Name;
                    button.MinHeight = 40;
                    button.Padding = new Thickness(10, 0, 10, 0);
                    button.Margin = new Thickness(0, 0, 4, 0);
                    styleButtons.Add(button);
                    styleStrip.Children.Add(button);
                }
            }
            var emojiLabel = locale.GetString("Additional.AiDraftAddEmoji");
            var emojis = new CheckBox
            {
                MinWidth = 0, MinHeight = 40, Padding = new Thickness(3, 0, 0, 0),
                Margin = new Thickness(8, 0, 0, 0),
                Content = new TextBlock { Text = emojiLabel, FontSize = 12, TextWrapping = TextWrapping.Wrap, MaxWidth = 84 }
            };
            AutomationProperties.SetName(emojis, emojiLabel);
            var resultText = new TextBlock
            {
                FontSize = 16, LineHeight = 22, Margin = new Thickness(0, 4, 4, 0),
                TextWrapping = TextWrapping.Wrap, IsTextSelectionEnabled = true,
                TextAlignment = TextAlignment.DetectFromContent
            };
            var status = new TextBlock { FontSize = 13, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 4, 0, 0) };
            AutomationProperties.SetLiveSetting(status, AutomationLiveSetting.Polite);
            var activity = new ProgressBar { Visibility = Visibility.Collapsed };
            var bodyBrush = App.Current.Resources["KhoilegramControlBrush"] as Brush;
            var selectionBrush = App.Current.Resources["KhoilegramSelectionBrush"] as Brush;
            var accentBrush = App.Current.Resources["KhoilegramAccentBrush"] as Brush;
            var transparent = new SolidColorBrush(Windows.UI.Colors.Transparent);

            var tabs = new Grid();
            var tabButtons = new Button[modeLabels.Length];
            for (var i = 0; i < modeLabels.Length; i++)
            {
                tabs.ColumnDefinitions.Add(new ColumnDefinition());
                var tab = CreateAiEditorButton(modeLabels[i]);
                tab.MinHeight = 44;
                tab.Content = new StackPanel
                {
                    Children =
                    {
                        i == 2 ? (IconElement)new FontIcon { Glyph = "\uE73E", FontSize = 16 } :
                            MenuFlyoutHelper.CreateIosMenuIcon(i == 0 ? "ChatTranslate" : "ChatEdit"),
                        new TextBlock
                        {
                            Text = modeLabels[i], FontSize = 11, MaxLines = 2, TextWrapping = TextWrapping.Wrap,
                            Margin = new Thickness(0, 2, 0, 0),
                            TextTrimming = TextTrimming.CharacterEllipsis, TextAlignment = TextAlignment.Center
                        }
                    }
                };
                AutomationProperties.SetName(tab, modeLabels[i]);
                tab.Margin = new Thickness(0, 0, i == modeLabels.Length - 1 ? 0 : 2, 0);
                Grid.SetColumn(tab, i);
                tabs.Children.Add(tab);
                tabButtons[i] = tab;
            }

            var retry = CreateAiEditorButton(Strings.Resources.Retry);
            retry.HorizontalAlignment = HorizontalAlignment.Left;
            retry.Margin = new Thickness(0, 6, 0, 0);
            var copy = CreateAiEditorIconButton("ChatCopy", Strings.Resources.Copy, 40);
            copy.MinHeight = 40;
            copy.Background = transparent;
            copy.Foreground = accentBrush;
            copy.VerticalAlignment = VerticalAlignment.Bottom;
            var send = CreateAiEditorIconButton("Send", Strings.Resources.Send, 44);
            var close = CreateAiEditorIconButton("NavClose", Strings.Resources.Close, 40);
            close.MinHeight = 40;
            close.Background = transparent;
            var canSend = (viewModel.Type == DialogType.History || viewModel.Type == DialogType.Thread) &&
                viewModel.ComposerHeader?.EditingMessage == null;
            send.Visibility = canSend ? Visibility.Visible : Visibility.Collapsed;
            var autoRewrite = new ToggleSwitch
            {
                OnContent = null, OffContent = null, MinWidth = 0
            };
            var autoLabel = new TextBlock { TextWrapping = TextWrapping.Wrap, FontSize = 13 };
            var saved = canSend ? viewModel.Settings.GetDraftRewrite(chatId) : null;
            var original = CreateTranslationOriginal(draft.Text, false);
            var targetLabel = new TextBlock
            {
                FontSize = 13, FontWeight = FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 0, 0, 2)
            };
            var picker = new Grid { Children = { language, styles } };
            var options = new Grid
            {
                Margin = new Thickness(0, 4, 0, 0),
                Children = { targetLabel, picker, emojis }
            };
            options.ColumnDefinitions.Add(new ColumnDefinition());
            options.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            options.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            options.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            options.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            Grid.SetColumnSpan(targetLabel, 2);
            Grid.SetRow(picker, 1);
            emojis.HorizontalAlignment = HorizontalAlignment.Right;
            emojis.VerticalAlignment = VerticalAlignment.Center;
            var autoCard = new Border
            {
                Background = bodyBrush, CornerRadius = new CornerRadius(12), Padding = new Thickness(10, 0, 4, 0),
                Margin = new Thickness(0, 0, 0, 6),
                Visibility = canSend ? Visibility.Visible : Visibility.Collapsed,
                Child = CreateAiEditorRow(autoLabel, autoRewrite)
            };
            autoLabel.VerticalAlignment = VerticalAlignment.Center;
            autoRewrite.HorizontalAlignment = HorizontalAlignment.Right;
            autoRewrite.HorizontalContentAlignment = HorizontalAlignment.Right;
            var resultCard = new Border
            {
                Background = bodyBrush, CornerRadius = new CornerRadius(12), Padding = new Thickness(10, 4, 10, 8),
                Child = new StackPanel
                {
                    Children =
                    {
                        activity, status, CreateAiEditorRow(resultText, copy), retry,
                        new Border { Height = 1, Background = selectionBrush, Margin = new Thickness(0, 8, 0, 6) },
                        original
                    }
                }
            };
            var apply = CreateAiEditorButton(locale.GetString("Additional.ApplyDraftTranslation"));
            apply.FontWeight = FontWeights.SemiBold;
            apply.MinHeight = send.MinHeight = 44;
            apply.Background = send.Background = App.Current.Resources["KhoilegramActionBrush"] as Brush;
            apply.Foreground = send.Foreground = App.Current.Resources["KhoilegramActionTextBrush"] as Brush;
            send.Margin = new Thickness(6, 0, 0, 0);
            var scroll = new ScrollViewer
            {
                Margin = new Thickness(0, 6, 0, 6),
                HorizontalScrollMode = ScrollMode.Disabled,
                VerticalContentAlignment = VerticalAlignment.Top,
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                Content = resultCard
            };
            var heading = new TextBlock
            {
                Text = caption, FontSize = 20, FontWeight = FontWeights.SemiBold,
                TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center
            };
            var editorHeader = new StackPanel
            {
                Children =
                {
                    CreateAiEditorRow(heading, close),
                    new Border { Child = tabs, Background = bodyBrush, CornerRadius = new CornerRadius(14), Padding = new Thickness(3) },
                    options
                }
            };
            var editorFooter = new StackPanel { Children = { autoCard, CreateAiEditorRow(apply, send) } };
            var panel = new Grid { Margin = new Thickness(12, 8, 12, 10) };
            panel.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            panel.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            panel.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            Grid.SetRow(scroll, 1);
            Grid.SetRow(editorFooter, 2);
            panel.Children.Add(editorHeader);
            panel.Children.Add(scroll);
            panel.Children.Add(editorFooter);
            var sheet = new Border
            {
                VerticalAlignment = VerticalAlignment.Bottom,
                HorizontalAlignment = HorizontalAlignment.Center,
                CornerRadius = new CornerRadius(20, 20, 0, 0),
                Background = App.Current.Resources["KhoilegramSurfaceBrush"] as Brush,
                Child = panel
            };
            AutomationProperties.SetName(sheet, caption);
            var backdrop = new Border
            {
                Background = new SolidColorBrush(Windows.UI.Color.FromArgb(137, 0, 0, 0))
            };
            var overlay = new Grid { Children = { backdrop, sheet } };
            Grid.SetRowSpan(overlay, LayoutRoot.RowDefinitions.Count);
            Grid.SetColumnSpan(overlay, LayoutRoot.ColumnDefinitions.Count);
            Canvas.SetZIndex(overlay, 2100);
            void ResizeEditor()
            {
                sheet.Width = Math.Max(1, Math.Min(520, LayoutRoot.ActualWidth));
                var availableHeight = LayoutRoot.ActualHeight;
                sheet.MaxHeight = Math.Max(1, availableHeight - (availableHeight >= 440 ? 48 : 4));
            }
            void OnEditorHostResized(object sender, SizeChangedEventArgs args) => ResizeEditor();
            var completion = new TaskCompletionSource<bool?>(TaskCreationOptions.RunContinuationsAsynchronously);
            backdrop.Tapped += (sender, args) =>
            {
                args.Handled = true;
                completion.TrySetResult(null);
            };
            overlay.KeyDown += (sender, args) =>
            {
                if (args.Key == Windows.System.VirtualKey.Escape)
                {
                    args.Handled = true;
                    completion.TrySetResult(null);
                }
            };

            var mode = saved?.Mode ?? (styleButtons.Count > 0 ? DraftRewriteMode.Restyle : DraftRewriteMode.Translate);
            string selectedStyle = null;
            if (saved != null)
            {
                var savedLanguage = language.Items.OfType<ComboBoxItem>().FirstOrDefault(item => Equals(item.Tag, saved.Language));
                if (savedLanguage != null) language.SelectedItem = savedLanguage;
                if (styleButtons.Any(button => Equals(button.Tag, saved.StyleName))) selectedStyle = saved.StyleName;
                emojis.IsChecked = saved.AddEmojis;
            }

            FormattedText result = null;
            FormattedText committed = null;
            var revision = 0;
            var previews = new Dictionary<DraftRewriteMode, (DraftRewritePreference Preference, FormattedText Text)>();
            var debounce = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(240) };

            DraftRewritePreference GetPreference() => new DraftRewritePreference(mode,
                (language.SelectedItem as ComboBoxItem)?.Tag as string,
                selectedStyle, emojis.IsChecked == true);

            var updatingAutoToggle = false;
            void UpdateAutoSwitch()
            {
                var preference = GetPreference();
                var active = viewModel.Settings.GetDraftRewrite(chatId);
                var appliesToTab = active?.Mode == mode;
                updatingAutoToggle = true;
                autoRewrite.IsOn = appliesToTab;
                autoRewrite.IsEnabled = preference.IsValid || appliesToTab;
                updatingAutoToggle = false;
                autoLabel.Text = locale.GetString(mode == DraftRewriteMode.Translate
                    ? "Additional.AiDraftAutoTranslate" : "Additional.AiDraftAuto");
                AutomationProperties.SetName(autoRewrite, autoLabel.Text);
            }

            void SaveAutoRewrite(bool toggleChanged)
            {
                if (!canSend || updatingAutoToggle || !IsDraftCurrent())
                {
                    return;
                }

                var preference = GetPreference();
                var active = viewModel.Settings.GetDraftRewrite(chatId);
                if (autoRewrite.IsOn && preference.IsValid && (toggleChanged || active?.Mode == mode) &&
                    !preference.Matches(active))
                {
                    viewModel.Settings.SetDraftRewrite(chatId, preference);
                }
                else if (toggleChanged && !autoRewrite.IsOn && active?.Mode == mode)
                {
                    viewModel.Settings.SetDraftRewrite(chatId, null);
                }

                UpdateAutoSwitch();
                UpdateComposerAutoRewrite();
            }

            void ShowResult(FormattedText value)
            {
                result = value;
                resultText.Text = value?.Text ?? string.Empty;
                resultText.Visibility = value == null ? Visibility.Collapsed : Visibility.Visible;
                copy.Visibility = resultText.Visibility;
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
                    response = await preference.RewriteAsync(viewModel.ProtoService, draft);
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
                styles.Visibility = mode == DraftRewriteMode.Restyle ? Visibility.Visible : Visibility.Collapsed;
                targetLabel.Visibility = language.Visibility;
                targetLabel.Text = locale.GetString("Additional.AiDraftTarget");
                var translating = mode == DraftRewriteMode.Translate;
                Grid.SetColumnSpan(picker, translating ? 1 : 2);
                Grid.SetRow(emojis, translating ? 1 : 2);
                Grid.SetColumn(emojis, translating ? 1 : 0);
                Grid.SetColumnSpan(emojis, translating ? 1 : 2);
                options.Visibility = mode == DraftRewriteMode.Proofread ? Visibility.Collapsed : Visibility.Visible;
                foreach (var button in styleButtons)
                {
                    var selected = Equals(button.Tag, selectedStyle);
                    button.Background = selected ? selectionBrush : bodyBrush;
                    button.ClearValue(Control.ForegroundProperty);
                    if (selected) button.Foreground = accentBrush;
                }
                for (var i = 0; i < tabButtons.Length; i++)
                {
                    var selected = i == (int)mode;
                    tabButtons[i].Background = selected ? selectionBrush : transparent;
                    tabButtons[i].ClearValue(Control.ForegroundProperty);
                    if (selected) tabButtons[i].Foreground = accentBrush;
                }

                UpdateAutoSwitch();
                SaveAutoRewrite(false);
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
                        ShowStatus(locale.GetString(styleButtons.Count == 0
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
            foreach (var button in styleButtons)
            {
                button.Click += (sender, args) =>
                {
                    if (!Equals(button.Tag, selectedStyle))
                    {
                        selectedStyle = (string)button.Tag;
                        OptionsChanged();
                    }
                };
            }
            emojis.Checked += (sender, args) => OptionsChanged();
            emojis.Unchecked += (sender, args) => OptionsChanged();
            autoRewrite.Toggled += (sender, args) => SaveAutoRewrite(true);
            close.Click += (sender, args) => completion.TrySetResult(null);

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
                    committed = result;
                    completion.TrySetResult(shouldSend);
                }
            }
            apply.Click += (sender, args) => CommitPreview(false);
            send.Click += (sender, args) => CommitPreview(true);

            ShowResult(null);
            ShowStatus(null);
            ResizeEditor();
            _draftAiEditorCompletion = completion;
            LayoutRoot.SizeChanged += OnEditorHostResized;
            var pane = InputPane.GetForCurrentView();
            var keyboardWasVisible = _keyboardVisible || pane.OccludedRect.Height > 0;
            var keyboardHiding = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            void OnKeyboardHiding(InputPane sender, InputPaneVisibilityEventArgs args) => keyboardHiding.TrySetResult(true);
            var composerWasEnabled = TextField.IsEnabled;
            bool? sendRequested;
            try
            {
                pane.Hiding += OnKeyboardHiding;
                overlay.Opacity = 0;
                LayoutRoot.Children.Add(overlay);
                TextField.IsEnabled = false;
                close.Focus(FocusState.Programmatic);
                // Let the flyout relinquish its focus before the final hide request.
                await Dispatcher.RunAsync(CoreDispatcherPriority.Low, () =>
                {
                    if (!completion.Task.IsCompleted)
                    {
                        close.Focus(FocusState.Programmatic);
                        pane.TryHide();
                    }
                });
                if (keyboardWasVisible && !keyboardHiding.Task.IsCompleted && (_keyboardVisible || pane.OccludedRect.Height > 0))
                {
                    await Task.WhenAny(keyboardHiding.Task, completion.Task, Task.Delay(320));
                    if (!completion.Task.IsCompleted && (_keyboardVisible || pane.OccludedRect.Height > 0))
                    {
                        pane.TryHide();
                    }
                }
                if (completion.Task.IsCompleted || !_isChatViewLoaded)
                {
                    return;
                }

                overlay.Opacity = 1;
                OptionsChanged();
                sendRequested = await completion.Task;
            }
            finally
            {
                pane.Hiding -= OnKeyboardHiding;
                LayoutRoot.SizeChanged -= OnEditorHostResized;
                LayoutRoot.Children.Remove(overlay);
                TextField.IsEnabled = composerWasEnabled;
                debounce.Stop();
                ++revision;
                _draftAiEditorCompletion = null;
            }
            if (sendRequested.HasValue && committed != null && IsDraftCurrent())
            {
                viewModel.SetText(committed, !sendRequested.Value);
                if (sendRequested.Value)
                {
                    await TextField.SendAsync(skipAutoRewrite: true);
                }
                else
                {
                    TextField.MarkDraftRewriteApplied(viewModel);
                }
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

        private static void FitTranslationSheet(ContentPopup popup, ScrollViewer scroll, double availableHeight,
            double headerHeight, double footerHeight)
        {
            // The dialog template also reserves space around its content.
            var chrome = headerHeight + footerHeight + scroll.Margin.Top + scroll.Margin.Bottom + 32;
            scroll.MaxHeight = Math.Max(1, availableHeight - chrome);
            popup.MaxHeight = availableHeight;
            if (scroll.Content is FrameworkElement body && body.ActualHeight > 0)
            {
                popup.Height = Math.Min(availableHeight, chrome + Math.Min(body.ActualHeight, scroll.MaxHeight));
            }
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
                language.Items.Add(new ComboBoxItem { Tag = code, Content = TranslationLanguageNames[code] });
            }

            var settings = SettingsService.Current;
            var initialIndex = Array.IndexOf(TranslationLanguages, settings.LanguagePackId?.Split('-')[0]);
            if (initialIndex < 0)
            {
                initialIndex = Array.IndexOf(TranslationLanguages, settings.LanguagePluralId?.Split('-')[0]);
            }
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
            expand.FontSize = 12;
            expand.MinHeight = 36;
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
            var heading = new TextBlock
            {
                Text = title, FontSize = 20, FontWeight = FontWeights.SemiBold,
                VerticalAlignment = VerticalAlignment.Center,
                TextWrapping = TextWrapping.Wrap, MaxLines = 2
            };
            AutomationProperties.SetName(heading, title);
            var close = CreateAiEditorIconButton("NavClose", Strings.Resources.Close, 44);

            var language = CreateTranslationLanguagePicker();
            language.Style = App.Current.Resources["PlainComboBoxStyle"] as Style;
            language.Margin = new Thickness(0, 2, 0, 8);

            var resultText = new TextBlock
            {
                TextWrapping = TextWrapping.Wrap,
                FontSize = 17,
                LineHeight = 23,
                TextAlignment = TextAlignment.DetectFromContent,
                IsTextSelectionEnabled = canCopy
            };
            AutomationProperties.SetLiveSetting(resultText, AutomationLiveSetting.Polite);

            var progress = new ProgressRing { Width = 18, Height = 18, Margin = new Thickness(0, 0, 8, 0) };
            var status = new TextBlock { FontSize = 13, TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center };
            AutomationProperties.SetLiveSetting(status, AutomationLiveSetting.Polite);
            var statusRow = new Grid { Children = { progress, status } };
            statusRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            statusRow.ColumnDefinitions.Add(new ColumnDefinition());
            Grid.SetColumn(status, 1);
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
                Padding = new Thickness(12, 10, 12, 10),
                Child = new StackPanel { Children = { resultText, statusRow, retry } }
            };
            var originalCard = new Border
            {
                Background = App.Current.Resources["KhoilegramControlBrush"] as Brush,
                CornerRadius = new CornerRadius(14), Padding = new Thickness(12, 2, 12, 12),
                Margin = new Thickness(0, 8, 0, 0), Child = CreateTranslationOriginal(original, canCopy)
            };
            var header = new StackPanel
            {
                Children =
                {
                    CreateAiEditorRow(heading, close),
                    new TextBlock { Text = LocaleService.Current.GetString("Additional.AiDraftTarget"), FontSize = 13, FontWeight = FontWeights.SemiBold },
                    language
                }
            };
            var scroll = new ScrollViewer
            {
                HorizontalScrollMode = ScrollMode.Disabled,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                VerticalContentAlignment = VerticalAlignment.Top,
                Content = new StackPanel { Children = { resultCard, originalCard } }
            };
            var copy = CreateAiEditorButton(Strings.Resources.Copy);
            copy.IsEnabled = false;
            copy.MinHeight = 44;
            copy.MinWidth = 88;
            copy.Background = App.Current.Resources["KhoilegramActionBrush"] as Brush;
            copy.Foreground = App.Current.Resources["KhoilegramActionTextBrush"] as Brush;
            var copyNotice = new TextBlock
            {
                FontSize = 13, TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 0, 8, 0)
            };
            AutomationProperties.SetLiveSetting(copyNotice, AutomationLiveSetting.Polite);
            var footer = CreateAiEditorRow(copyNotice, copy);
            footer.Margin = new Thickness(0, 8, 0, 0);
            footer.Visibility = canCopy ? Visibility.Visible : Visibility.Collapsed;
            var popup = new ContentPopup
            {
                TitleTemplate = null, VerticalAlignment = VerticalAlignment.Bottom, IsFullWindow = true,
                FocusPrimaryButton = false, MinHeight = 0,
                Content = new StackPanel
                {
                    Margin = new Thickness(10, 0, 10, 2),
                    Children = { header, scroll, footer }
                }
            };
            AutomationProperties.SetName(popup, title);
            close.Click += (sender, args) => popup.Hide();
            var appView = ApplicationView.GetForCurrentView();
            void ResizeTranslation(ApplicationView sender, object args)
            {
                var bounds = sender.VisibleBounds;
                var width = Math.Max(1, Math.Min(480, bounds.Width - 16));
                var height = Math.Max(1, bounds.Height - 16);
                popup.MinWidth = popup.Width = popup.MaxWidth = width;
                var headerHeight = Math.Max(104, header.ActualHeight);
                var footerHeight = canCopy ? Math.Max(52, footer.ActualHeight + 8) : 0;
                FitTranslationSheet(popup, scroll, height, headerHeight, footerHeight);
            }
            header.SizeChanged += (sender, args) => ResizeTranslation(appView, null);
            footer.SizeChanged += (sender, args) => ResizeTranslation(appView, null);
            ((FrameworkElement)scroll.Content).SizeChanged += (sender, args) => ResizeTranslation(appView, null);
            ResizeTranslation(appView, null);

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
                copy.IsEnabled = canCopy && value != null;
            }

            async Task LoadAsync()
            {
                var request = ++revision;
                var target = (language.SelectedItem as ComboBoxItem)?.Tag as string;
                if (target == null)
                {
                    return;
                }

                copyNotice.Text = string.Empty;
                scroll.ChangeView(null, 0, null, true);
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
                copy.IsEnabled = false;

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
                        var resultTextValue = (response as FormattedText)?.Text;
                        if (string.IsNullOrWhiteSpace(resultTextValue))
                        {
                            var sourceText = message.Content.GetCaption()?.Text;
                            if (!string.IsNullOrWhiteSpace(sourceText))
                            {
                                resultTextValue = await FreeTranslatorService.TranslateAsync(sourceText, target);
                            }
                        }
                        if (string.IsNullOrWhiteSpace(resultTextValue))
                        {
                            if (request == revision) ShowResult(null, target);
                            return;
                        }
                        translations.Add(resultTextValue);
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
                copy.Click += (sender, args) =>
                {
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
                        copyNotice.Text = Strings.Resources.TextCopied;
                    }
                    catch
                    {
                        copyNotice.Text = Strings.Resources.ErrorOccurred;
                    }
                };
            }

            popup.Opened += async (sender, args) => await LoadAsync();
            popup.Closed += (sender, args) => revision++;
            language.SelectionChanged += async (sender, args) => await LoadAsync();
            retry.Click += async (sender, args) => await LoadAsync();
            appView.VisibleBoundsChanged += ResizeTranslation;
            try
            {
                await popup.ShowQueuedAsync();
            }
            finally
            {
                appView.VisibleBoundsChanged -= ResizeTranslation;
            }
        }
    }
}
#endif
