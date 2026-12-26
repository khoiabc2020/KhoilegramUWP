using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Telegram.Td.Api;
using Khoilegram.Common;
using Khoilegram.Controls;
using Khoilegram.Services;
using Khoilegram.Views.Popups;
using Windows.Devices.Input;
using Windows.Media.Capture;
using Windows.Storage;
using Windows.Storage.Pickers;
using Windows.UI.Xaml;
using Windows.UI.Xaml.Controls;
using Windows.UI.Xaml.Input;
using Windows.UI.Xaml.Media;
using Windows.UI.Xaml.Automation;

namespace Khoilegram.Views
{
    public sealed partial class MainPage
#if MODERN_TDLIB
        : IHandle<UpdateChatActiveStories>, IHandle<UpdateStoryPostSucceeded>, IHandle<UpdateStoryPostFailed>
#endif
    {
        private void InitializeStories()
        {
#if MODERN_TDLIB
            if (_storiesActive) return;
            _storiesActive = true;
            StoryTitleArea.Background = new SolidColorBrush(Windows.UI.Colors.Transparent);
            StoryTitleArea.ManipulationMode = ManipulationModes.TranslateY;
            StoryTitleArea.ManipulationCompleted += StoryTitleArea_ManipulationCompleted;
            ChatsList.AddHandler(PointerPressedEvent, new PointerEventHandler(StoryList_PointerPressed), true);
            ChatsList.AddHandler(PointerMovedEvent, new PointerEventHandler(StoryList_PointerMoved), true);
            ChatsList.AddHandler(PointerReleasedEvent, new PointerEventHandler(StoryList_PointerEnded), true);
            ChatsList.AddHandler(PointerCanceledEvent, new PointerEventHandler(StoryList_PointerEnded), true);
            UpdateStoryPresentation();
            _ = LoadStoryTrayAsync();
#else
            PostStoryOption.Visibility = Visibility.Collapsed;
            CaptureStoryOption.Visibility = Visibility.Collapsed;
            TextStoryOption.Visibility = Visibility.Collapsed;
#endif
        }

        private void StopStoryUpdates()
        {
#if MODERN_TDLIB
            if (!_storiesActive) return;
            _storiesActive = false;
            ++_storyFeedbackVersion;
            StoryTitleArea.ManipulationCompleted -= StoryTitleArea_ManipulationCompleted;
            ChatsList.RemoveHandler(PointerPressedEvent, new PointerEventHandler(StoryList_PointerPressed));
            ChatsList.RemoveHandler(PointerMovedEvent, new PointerEventHandler(StoryList_PointerMoved));
            ChatsList.RemoveHandler(PointerReleasedEvent, new PointerEventHandler(StoryList_PointerEnded));
            ChatsList.RemoveHandler(PointerCanceledEvent, new PointerEventHandler(StoryList_PointerEnded));
            _storyListPointerId = null;
            _storyScrollViewer = null;
            UpdateStoryPresentation();
#endif
        }

        private void StoryHeaderButton_Click(object sender, RoutedEventArgs e)
        {
#if MODERN_TDLIB
            SetStoryTrayExpanded(!_storyTrayExpanded);
#endif
        }

        private async void PostStory_Click(object sender, RoutedEventArgs e)
        {
#if MODERN_TDLIB
            var service = ViewModel?.ProtoService;
            if (_choosingStory || service == null)
            {
                return;
            }

            _choosingStory = true;
            try
            {
                var account = service.Options.MyId;
                if (account == 0 ||
                    !(await service.SendAsync(new CreatePrivateChat(account, false)) is Chat self))
                {
                    await MessagePopup.ShowAsync(Strings.Resources.Connecting, PostStoryPopup.Text("StoryPost"), Strings.Resources.OK);
                    return;
                }

                var permission = await service.SendAsync(new CanPostStory(self.Id));
                if (!(permission is CanPostStoryResultOk))
                {
                    var error = permission is Error failure && !string.IsNullOrEmpty(failure.Message) ? failure.Message
                        : permission is CanPostStoryResultPremiumNeeded ? PostStoryPopup.Text("StoryPremiumNeeded")
                        : PostStoryPopup.Text("StoryPostUnavailable");
                    await MessagePopup.ShowAsync(error, PostStoryPopup.Text("StoryPost"), Strings.Resources.OK);
                    return;
                }

                var mode = (sender as MenuFlyoutItem)?.Tag as string;
                var premium = service.GetUser(account)?.IsPremium == true;
                if (mode == "Text")
                {
                    var photoStory = new PostStoryPopup(service, self.Id, null, false, 0, premium);
                    await photoStory.ShowQueuedAsync();
                    return;
                }
                IReadOnlyList<StorageFile> files;
                if (mode == "Camera")
                {
                    var photo = await CaptureStoryPhotoAsync();
                    files = photo == null ? Array.Empty<StorageFile>() : new[] { photo };
                }
                else
                {
                    files = await PickStoryMediaAsync();
                }
                if (files.Count == 0 || !_storiesActive) return;

                var limit = 200;
                if (service.Execute(new GetOption("story_caption_length_max")) is OptionValueInteger length && length.Value > 0)
                {
                    limit = (int)Math.Min(2048, length.Value);
                }

                var first = files[0];
                var editor = new PostStoryPopup(service, self.Id, first,
                    string.Equals(first.FileType, ".mp4", StringComparison.OrdinalIgnoreCase), limit, premium, files);
                var feedbackVersion = _storyFeedbackVersion;
                if (await editor.ShowQueuedAsync() == ContentDialogResult.Primary && feedbackVersion == _storyFeedbackVersion)
                    ShowStoryFeedback(PostStoryPopup.Text("StoryPosting"));
            }
            catch (Exception ex)
            {
                Logs.PushDiagnostics.WriteException("stories.compose", ex);
                await MessagePopup.ShowAsync(Strings.Resources.ErrorOccurred, PostStoryPopup.Text("StoryPost"), Strings.Resources.OK);
            }
            finally
            {
                _choosingStory = false;
            }
#else
            await Task.CompletedTask;
#endif
        }

#if MODERN_TDLIB
        private bool _storiesActive;
        private bool _loadingStoryTray;
        private bool _storyListComplete;
        private const int StoryPageSize = 12;
        private int _storyTrayLimit = StoryPageSize;
        private bool _choosingStory;
        private int _storyRefreshQueued;
        private int _storyFeedbackVersion;
        private string _storyTrayKey;
        private bool _storyTrayExpanded;
        private uint? _storyListPointerId;
        private Windows.Foundation.Point _storyListPointerOrigin;
        private ScrollViewer _storyScrollViewer;

        private bool CanShowStoryTray => _storiesActive && rpMasterTitlebar?.SelectedIndex == 0 &&
            !(ViewModel?.Folder?.Items?.ChatList is ChatListArchive);

        private void UpdateStoryPresentation()
        {
            if (StoriesTray == null || StoryHeaderButton == null) return;
            var visible = CanShowStoryTray;
            if (!visible) _storyTrayExpanded = false;
            StoryHeaderButton.Visibility = visible ? Visibility.Visible : Visibility.Collapsed;
            StoriesTray.Visibility = visible && _storyTrayExpanded ? Visibility.Visible : Visibility.Collapsed;
            var label = PostStoryPopup.Text(_storyTrayExpanded ? "StoryCollapse" : "StoryExpand");
            AutomationProperties.SetName(StoryHeaderButton, label);
            ToolTipService.SetToolTip(StoryHeaderButton, label);
        }

        private void SetStoryTrayExpanded(bool expanded)
        {
            if (!CanShowStoryTray || _storyTrayExpanded == expanded) return;
            _storyTrayExpanded = expanded;
            UpdateStoryPresentation();
            RefreshStoryTray();
            if (expanded)
            {
                var scroller = _storyScrollViewer ?? (_storyScrollViewer = ChatsList.GetScrollViewer());
                if (scroller?.VerticalOffset > 1) scroller.ChangeView(null, 0, null, true);
            }
            Logs.PushDiagnostics.Write("stories.tray", $"expanded={expanded};rows={StoryItems.Children.Count}");
        }

        private void StoryTitleArea_ManipulationCompleted(object sender, ManipulationCompletedRoutedEventArgs e)
        {
            if (e.PointerDeviceType == PointerDeviceType.Mouse) return;
            var distance = e.Cumulative.Translation.Y;
            if (Math.Abs(distance) >= 28)
            {
                SetStoryTrayExpanded(distance > 0);
                e.Handled = true;
            }
        }

        private void StoryList_PointerPressed(object sender, PointerRoutedEventArgs e)
        {
            if (!CanShowStoryTray || _storyTrayExpanded || e.Pointer.PointerDeviceType != PointerDeviceType.Touch) return;
            var scroller = _storyScrollViewer ?? (_storyScrollViewer = ChatsList.GetScrollViewer());
            if (scroller?.VerticalOffset > 1) return;
            _storyListPointerId = e.Pointer.PointerId;
            _storyListPointerOrigin = e.GetCurrentPoint(ChatsList).Position;
        }

        private void StoryList_PointerMoved(object sender, PointerRoutedEventArgs e)
        {
            if (_storyListPointerId != e.Pointer.PointerId) return;
            var point = e.GetCurrentPoint(ChatsList).Position;
            var dy = point.Y - _storyListPointerOrigin.Y;
            var dx = Math.Abs(point.X - _storyListPointerOrigin.X);
            if (_storyScrollViewer?.VerticalOffset > 1 || dy < -12 || dx > 20 && dx > dy)
            {
                _storyListPointerId = null;
            }
            else if (dy >= 28 && dy >= 1.5 * dx)
            {
                _storyListPointerId = null;
                SetStoryTrayExpanded(true);
            }
        }

        private void StoryList_PointerEnded(object sender, PointerRoutedEventArgs e)
        {
            if (_storyListPointerId == e.Pointer.PointerId) _storyListPointerId = null;
        }

        private static async Task<StorageFile> CaptureStoryPhotoAsync()
        {
            var camera = new CameraCaptureUI();
            camera.PhotoSettings.Format = CameraCaptureUIPhotoFormat.Jpeg;
            camera.PhotoSettings.MaxResolution = CameraCaptureUIMaxPhotoResolution.HighestAvailable;
            camera.PhotoSettings.AllowCropping = false;
            return await camera.CaptureFileAsync(CameraCaptureUIMode.Photo);
        }

        private static async Task<IReadOnlyList<StorageFile>> PickStoryMediaAsync()
        {
            var picker = new FileOpenPicker
            {
                SuggestedStartLocation = PickerLocationId.PicturesLibrary,
                ViewMode = PickerViewMode.Thumbnail
            };
            foreach (var extension in new[] { ".jpg", ".jpeg", ".png", ".bmp", ".mp4" })
            {
                picker.FileTypeFilter.Add(extension);
            }

            return await picker.PickMultipleFilesAsync();
        }

        private async Task LoadStoryTrayAsync(bool startup = true)
        {
            if (_loadingStoryTray || _storyListComplete) return;

            _loadingStoryTray = true;
            try
            {
                if (startup) await Task.Delay(800);
                if (_storiesActive && ViewModel?.ProtoService is IProtoService service)
                {
                    BaseObject result = null;
                    for (var page = 0; page < 3 && _storiesActive && service.GetActiveStoryChats().Count <= _storyTrayLimit; page++)
                    {
                        result = await service.SendAsync(new LoadActiveStories(new StoryListMain()));
                        if (result is Error error && error.Code == 404) _storyListComplete = true;
                        if (!(result is Ok)) break;
                    }
                    if (_storiesActive)
                    {
                        RefreshStoryTray();
                        Logs.PushDiagnostics.Write("stories.tray", $"result={result?.GetType().Name};rows={StoryItems.Children.Count}");
                    }
                }
            }
            catch (Exception ex)
            {
                Logs.PushDiagnostics.WriteException("stories.load", ex);
            }
            finally
            {
                _loadingStoryTray = false;
            }
        }

        public void Handle(UpdateChatActiveStories update)
        {
            if (Interlocked.Exchange(ref _storyRefreshQueued, 1) != 0) return;
            _ = Dispatcher.RunAsync(Windows.UI.Core.CoreDispatcherPriority.Low, () =>
            {
                Interlocked.Exchange(ref _storyRefreshQueued, 0);
                if (_storiesActive) RefreshStoryTray();
            });
        }

        public void Handle(UpdateStoryPostSucceeded update)
        {
            this.BeginOnUIThread(() =>
            {
                if (_storiesActive) ShowStoryFeedback(PostStoryPopup.Text("StoryPosted"));
            });
        }

        public void Handle(UpdateStoryPostFailed update)
        {
            Logs.PushDiagnostics.Write("stories.post", $"result=failed;code={update.Error?.Code};type={update.ErrorType?.GetType().Name}");
            this.BeginOnUIThread(() =>
            {
                if (_storiesActive)
                {
                    var message = update.ErrorType is CanPostStoryResultPremiumNeeded ? PostStoryPopup.Text("StoryPremiumNeeded")
                        : update.ErrorType != null ? PostStoryPopup.Text("StoryPostUnavailable")
                        : PostStoryPopup.Text("StoryPostFailed");
                    ShowStoryFeedback(message);
                }
            });
        }

        private async void ShowStoryFeedback(string message)
        {
            var version = ++_storyFeedbackVersion;
            StoryFeedback.Text = message;
            StoryFeedback.Visibility = Visibility.Visible;
            await Task.Delay(4500);
            if (version == _storyFeedbackVersion)
            {
                StoryFeedback.Visibility = Visibility.Collapsed;
            }
        }

        private void RefreshStoryTray()
        {
            var service = ViewModel?.ProtoService;
            if (StoryItems == null || service == null) return;
            var stories = service.GetActiveStoryChats();
            var accountId = service.Options.MyId;
            var own = service.GetUser(accountId);
            var activeChats = stories.Select(story => (
                Chat: service.GetChat(story.ChatId),
                Unread: story.Stories.Any(item => item.StoryId > story.MaxReadStoryId)))
                .Where(item => item.Chat != null).ToArray();
            var ownChat = activeChats.FirstOrDefault(item => item.Chat.Type is ChatTypePrivate user && user.UserId == accountId).Chat;
            var hasOwnStory = ownChat != null;
            var otherChats = activeChats.Where(item => item.Chat.Id != ownChat?.Id).ToArray();
            var entries = otherChats.Take(_storyTrayLimit).ToArray();
            var hasMore = !_storyListComplete || otherChats.Length > entries.Length;
            var ownerSequence = entries.Select(item => item.Chat).ToArray();
            var key = _storyTrayExpanded + ":" + (own?.ProfilePhoto?.Small?.Id ?? 0) + ":" + hasOwnStory + ":" +
                hasMore + ":" + string.Join(",", entries.Select(item => item.Chat.Id + ":" + item.Unread));
            if (key == _storyTrayKey) return;
            _storyTrayKey = key;
            StoryItems.Children.Clear();
            StoryHeaderAvatars.Children.Clear();
            var ownPhoto = own?.ProfilePhoto?.Small;
            var ownSource = ownPhoto?.Local.IsDownloadingCompleted == true
                ? PlaceholderHelper.GetLocalAvatar(ownPhoto.Local.Path, 52)
                : own == null ? null : PlaceholderHelper.GetUser(own, 52);
            var compact = entries.Take(2).Select(entry => CreateStoryAvatar(GetStoryChatAvatar(entry.Chat, 30), 28, entry.Unread)).ToArray();
            if (compact.Length == 0) compact = new[] { CreateStoryAvatar(!hasOwnStory && own?.ProfilePhoto == null ? null : ownSource, 28, hasOwnStory) };
            for (var i = 0; i < compact.Length; i++)
            {
                compact[i].HorizontalAlignment = HorizontalAlignment.Left;
                compact[i].Margin = new Thickness(i * 14, 0, 0, 0);
                StoryHeaderAvatars.Children.Add(compact[i]);
            }

            if (!_storyTrayExpanded) return;
            var ownTitle = PostStoryPopup.Text("StoryMyStory");
            var ownButton = CreateStoryButton(ownTitle, CreateStoryAvatar(ownSource, 50, hasOwnStory));
            if (hasOwnStory)
            {
                ownButton.Click += async (sender, args) => await ProfileStoriesPopup.OpenAsync(service, ownChat);
            }
            else
            {
                ownButton.Click += PostStory_Click;
            }
            var add = new Button
            {
                Style = Application.Current.Resources["KhoilegramPillButtonStyle"] as Style,
                Background = Application.Current.Resources["KhoilegramActionBrush"] as Brush,
                Foreground = Application.Current.Resources["KhoilegramActionTextBrush"] as Brush,
                Content = new FontIcon { Glyph = "\uE710", FontSize = 12 },
                Width = 26, Height = 26, MinWidth = 0, MinHeight = 0, Padding = new Thickness(0),
                Margin = new Thickness(0, 34, 6, 0),
                HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top
            };
            AutomationProperties.SetName(add, PostStoryPopup.Text("StoryPost"));
            add.Click += PostStory_Click;
            StoryItems.Children.Add(new Grid { Children = { ownButton, add } });

            foreach (var entry in entries)
            {
                var chat = entry.Chat;
                var button = CreateStoryButton(chat.Title, CreateStoryAvatar(GetStoryChatAvatar(chat, 50), 50, entry.Unread));
                button.Click += async (sender, args) => await ProfileStoriesPopup.OpenAsync(service, chat, ownerSequence);
                StoryItems.Children.Add(button);
            }
            if (hasMore)
            {
                var more = CreateStoryButton(PostStoryPopup.Text("StoryMore"),
                    new Border { Height = 50, Child = new SymbolIcon(Symbol.More) });
                more.Click += async (sender, args) =>
                {
                    if (_loadingStoryTray) return;
                    _storyTrayLimit += StoryPageSize;
                    RefreshStoryTray();
                    await LoadStoryTrayAsync(startup: false);
                };
                StoryItems.Children.Add(more);
            }
        }

        private static ImageSource GetStoryChatAvatar(Chat chat, int size)
        {
            var photo = chat.Photo?.Small;
            return photo?.Local.IsDownloadingCompleted == true
                ? PlaceholderHelper.GetLocalAvatar(photo.Local.Path, size)
                : PlaceholderHelper.GetChat(chat, size);
        }

        private Border CreateStoryAvatar(ImageSource source, double size, bool unread)
        {
            var avatar = new Border
            {
                Width = size, Height = size, CornerRadius = new CornerRadius(size / 2),
                BorderThickness = new Thickness(2), Padding = new Thickness(1),
                Child = source == null ? (UIElement)new SymbolIcon(Symbol.Add) :
                    new ProfilePicture { Source = source, Width = size - 6, Height = size - 6, IsHitTestVisible = false, IsTabStop = false }
            };
            var key = unread ? "KhoilegramAccentBrush" : "KhoilegramOutlineBrush";
            if (Resources.TryGet(key, out Brush brush) || Application.Current.Resources.TryGet(key, out brush))
            {
                avatar.BorderBrush = brush;
            }
            return avatar;
        }

        private static void ScaleStoryButton(Button button, double scale)
        {
            if (button?.Content is StackPanel panel && panel.Children.Count == 2 && panel.Children[1] is TextBlock label)
            {
                button.Width = Math.Max(76, Math.Round(76 * scale));
                label.MaxWidth = button.Width - 9;
                label.FontSize = 11 * scale;
            }
        }

        private static Button CreateStoryButton(string title, Border avatar)
        {
            var label = new TextBlock
            {
                Text = title, MaxWidth = 67, TextTrimming = TextTrimming.CharacterEllipsis,
                HorizontalAlignment = HorizontalAlignment.Center, FontSize = 11, Margin = new Thickness(0, 3, 0, 0)
            };
            var button = new Button
            {
                Style = Application.Current.Resources["KhoilegramPillButtonStyle"] as Style,
                Background = new SolidColorBrush(Windows.UI.Colors.Transparent),
                Foreground = Application.Current.Resources["PageHeaderForegroundBrush"] as Brush,
                Width = 76, Padding = new Thickness(3),
                Content = new StackPanel { Children = { avatar, label } }
            };
            ScaleStoryButton(button, SettingsService.Current.Appearance.ChatListTextScale / 100d);
            AutomationProperties.SetName(button, title);
            return button;
        }
#endif
    }
}
