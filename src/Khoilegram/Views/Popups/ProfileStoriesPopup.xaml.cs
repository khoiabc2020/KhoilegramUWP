using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Khoilegram.Controls;
using Khoilegram.Navigation;
using Windows.UI.Core;
using Windows.UI.Xaml;
using Windows.UI.Xaml.Controls;
using Windows.UI.Xaml.Input;
using Windows.UI.Xaml.Media;
#if MODERN_TDLIB
using System.Diagnostics;
using Khoilegram.Common;
using Khoilegram.Converters;
using Khoilegram.Services;
using Telegram.Td.Api;
using Windows.Devices.Input;
using Windows.Storage;
using Windows.Storage.Streams;
using Windows.UI.ViewManagement;
using Windows.UI.Xaml.Automation;
using Windows.UI.Xaml.Media.Imaging;
#endif

namespace Khoilegram.Views.Popups
{
    public sealed partial class ProfileStoriesPopup : OverlayPage, INavigatingPage
    {
#if MODERN_TDLIB
        private const double PhotoSeconds = 6;
        private readonly IProtoService _service;
        private readonly Chat[] _owners;
        private readonly DispatcherTimer _progressTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(100) };
        private readonly Stopwatch _photoClock = new Stopwatch();
        private ScaleTransform[] _segments = Array.Empty<ScaleTransform>();
        private int[] _storyIds = Array.Empty<int>();
        private Chat _owner;
        private Story _story;
        private int _ownerIndex;
        private int _index;
        private int _version;
        private int _openedId;
        private int _videoId;
        private int _viewersVersion;
        private bool _closed;
        private bool _loaded;
        private bool _manualPause;
        private bool _finished;
        private uint? _heldPointer;
        private string _viewerOffset;
        private IRandomAccessStream _videoStream;

        private ProfileStoriesPopup(IProtoService service, Chat owner, IEnumerable<Chat> owners)
        {
            InitializeComponent();
            _service = service;
            _owners = owners?.Where(chat => chat != null).GroupBy(chat => chat.Id)
                .Select(group => group.First()).ToArray() ?? Array.Empty<Chat>();
            _ownerIndex = Array.FindIndex(_owners, chat => chat.Id == owner.Id);
            if (_ownerIndex < 0)
            {
                _owners = new[] { owner };
                _ownerIndex = 0;
            }

            _progressTimer.Tick += Progress_Tick;
        }

        private int _sharedStoryId;

        internal static async Task OpenAsync(IProtoService service, Chat owner, IEnumerable<Chat> owners = null, int sharedStoryId = 0)
        {
            if (!VisualTreeHelper.GetOpenPopups(Window.Current).Any(popup => popup.Child is ProfileStoriesPopup))
            {
                await new ProfileStoriesPopup(service, owner, owners) { _sharedStoryId = sharedStoryId }.ShowAsync();
            }
        }

        private static string Text(string key) => LocaleService.Current.GetString("Additional." + key);

        protected override void MaskTitleAndStatusBar()
        {
            var titleBar = ApplicationView.GetForCurrentView().TitleBar;
            titleBar.ForegroundColor = Windows.UI.Colors.White;
            titleBar.ButtonForegroundColor = Windows.UI.Colors.White;
            if (ApiInfo.HasStatusBar)
            {
                var statusBar = StatusBar.GetForCurrentView();
                statusBar.BackgroundColor = Windows.UI.Colors.Black;
                statusBar.ForegroundColor = Windows.UI.Colors.White;
            }
        }
#endif

        private async void Viewer_Loaded(object sender, RoutedEventArgs e)
        {
#if MODERN_TDLIB
            if (_loaded) return;
            _loaded = true;
            await LoadOwnerAsync(_ownerIndex);
#else
            await Task.CompletedTask;
#endif
        }

        private void Viewer_Unloaded(object sender, RoutedEventArgs e)
        {
#if MODERN_TDLIB
            _closed = true;
            ++_version;
            ++_viewersVersion;
            ResetMedia();
#endif
        }

        private void Close_Click(object sender, RoutedEventArgs e) => Hide();

        public void OnBackRequesting(HandledRoutedEventArgs args)
        {
            args.Handled = true;
            OnBackRequestedOverride(this, args);
        }

        void INavigablePage.OnBackRequested(HandledRoutedEventArgs args) => OnBackRequesting(args);

        protected override void OnBackRequestedOverride(object sender, HandledRoutedEventArgs e)
        {
#if MODERN_TDLIB
            if (ViewersLayer.Visibility == Visibility.Visible)
            {
                e.Handled = true;
                CloseViewers();
                return;
            }
#endif
            base.OnBackRequestedOverride(sender, e);
        }

        protected override async void OnKeyDown(KeyRoutedEventArgs e)
        {
#if MODERN_TDLIB
            if (ViewersLayer.Visibility != Visibility.Visible &&
                (e.Key == Windows.System.VirtualKey.Left || e.Key == Windows.System.VirtualKey.Right))
            {
                e.Handled = true;
                await MoveAsync(e.Key == Windows.System.VirtualKey.Right ? 1 : -1);
                return;
            }
#endif
            base.OnKeyDown(e);
        }

        private async void Retry_Click(object sender, RoutedEventArgs e)
        {
#if MODERN_TDLIB
            if (_storyIds.Length == 0)
            {
                await LoadOwnerAsync(_ownerIndex);
            }
            else
            {
                await LoadStoryAsync(_index);
            }
#else
            await Task.CompletedTask;
#endif
        }

        private async void Surface_Tapped(object sender, TappedRoutedEventArgs e)
        {
#if MODERN_TDLIB
            var direction = e.GetPosition(StorySurface).X >= StorySurface.ActualWidth / 2 ? 1 : -1;
            await MoveAsync(direction);
#else
            await Task.CompletedTask;
#endif
        }

        private void Surface_PointerPressed(object sender, PointerRoutedEventArgs e)
        {
#if MODERN_TDLIB
            if (_story == null || e.Pointer.PointerDeviceType == PointerDeviceType.Mouse || _heldPointer.HasValue)
            {
                return;
            }

            _heldPointer = e.Pointer.PointerId;
            StorySurface.CapturePointer(e.Pointer);
            ApplyPlayback();
#endif
        }

        private void Surface_PointerEnded(object sender, PointerRoutedEventArgs e)
        {
#if MODERN_TDLIB
            if (_heldPointer != e.Pointer.PointerId) return;
            _heldPointer = null;
            ApplyPlayback();
#endif
        }

        private void Playback_Click(object sender, RoutedEventArgs e)
        {
#if MODERN_TDLIB
            if (_finished)
            {
                _finished = false;
                if (_videoId != 0)
                {
                    Video.Position = TimeSpan.Zero;
                }
                else
                {
                    _photoClock.Reset();
                }
                UpdateProgress(0);
            }
            _manualPause = !_manualPause;
            ApplyPlayback();
#endif
        }

        private void Video_Opened(object sender, RoutedEventArgs e)
        {
#if MODERN_TDLIB
            if (_closed || _videoId == 0) return;
            ShowMedia(_videoId);
#endif
        }

        private void Video_Failed(object sender, ExceptionRoutedEventArgs e)
        {
#if MODERN_TDLIB
            if (_closed || _videoId == 0) return;
            Logs.PushDiagnostics.Write("stories.viewer", "stage=video_failed");
            ResetMedia();
            ShowLoadError();
#endif
        }

        private async void Video_Ended(object sender, RoutedEventArgs e)
        {
#if MODERN_TDLIB
            if (!_closed && _videoId != 0) await AdvanceAsync();
#else
            await Task.CompletedTask;
#endif
        }

        private async void Views_Click(object sender, RoutedEventArgs e)
        {
#if MODERN_TDLIB
            if (_story?.CanGetInteractions != true) return;
            _viewerOffset = string.Empty;
            ViewerRows.Children.Clear();
            ViewersHeading.Text = ViewCount.Text;
            ViewersLayer.Visibility = Visibility.Visible;
            ApplyPlayback();
            await LoadViewersAsync();
#else
            await Task.CompletedTask;
#endif
        }

        private async void MoreViewers_Click(object sender, RoutedEventArgs e)
        {
#if MODERN_TDLIB
            await LoadViewersAsync();
#else
            await Task.CompletedTask;
#endif
        }

        private void CloseViewers_Click(object sender, RoutedEventArgs e)
        {
#if MODERN_TDLIB
            CloseViewers();
#endif
        }

#if MODERN_TDLIB
        private async Task LoadOwnerAsync(int index, bool fromEnd = false)
        {
            var version = ++_version;
            ResetMedia();
            _ownerIndex = index;
            _owner = _owners[index];
            _index = 0;
            _storyIds = Array.Empty<int>();
            OwnerName.Text = _service.IsSavedMessages(_owner) ? Text("StoryMyStory") : _owner.Title;
            OwnerAvatar.Source = GetAvatar(_owner, 34);
            StoryDate.Text = string.Empty;
            SetupSegments();
            ShowLoading();
            try
            {
                if (_sharedStoryId > 0)
                {
                    _storyIds = new[] { _sharedStoryId };
                    SetupSegments();
                    await LoadStoryAsync(0);
                    return;
                }
                var response = await _service.SendAsync(new GetChatActiveStories(_owner.Id));
                if (!IsCurrent(version)) return;

                if (!(response is ChatActiveStories active))
                {
                    ShowLoadError();
                    return;
                }

                _storyIds = active.Stories.Select(item => item.StoryId).Distinct().ToArray();
                if (_storyIds.Length == 0)
                {
                    Status.Text = Text("ProfileNoStories");
                    return;
                }

                SetupSegments();
                var firstUnread = Array.FindIndex(_storyIds, id => id > active.MaxReadStoryId);
                await LoadStoryAsync(fromEnd ? _storyIds.Length - 1 : Math.Max(0, firstUnread));
            }
            catch (Exception error)
            {
                if (IsCurrent(version)) ShowLoadError(error);
            }
        }

        private async Task LoadStoryAsync(int index)
        {
            var version = ++_version;
            ResetMedia();
            _index = index;
            StoryDate.Text = string.Empty;
            UpdateProgress(0);
            ShowLoading();
            try
            {
                var id = _storyIds[index];
                var response = await _service.SendAsync(new GetStory(_owner.Id, id, false));
                if (!IsCurrent(version)) return;

                if (!(response is Story story))
                {
                    ShowLoadError();
                    return;
                }

                var isVideo = story.Content is StoryContentVideo;
                var file = (story.Content as StoryContentVideo)?.Video?.Video;
                if (story.Content is StoryContentPhoto photo)
                {
                    file = photo.Photo?.Sizes?.OrderBy(size => Math.Abs(Math.Max(size.Width, size.Height) - 1080))
                        .FirstOrDefault()?.Photo;
                }

                if (file == null)
                {
                    Status.Text = Text("StoryUnsupported");
                    return;
                }

                if (file.Local?.IsDownloadingCompleted != true && file.Local?.CanBeDownloaded == true)
                {
                    file = await _service.SendAsync(new DownloadFile(file.Id, 20, 0, 0, true)) as Telegram.Td.Api.File;
                }
                if (!IsCurrent(version)) return;

                if (file?.Local?.IsDownloadingCompleted != true)
                {
                    ShowLoadError();
                    return;
                }

                var local = await StorageFile.GetFileFromPathAsync(file.Local.Path);
                if (!IsCurrent(version)) return;

                if (isVideo)
                {
                    var stream = await local.OpenAsync(FileAccessMode.Read);
                    if (!IsCurrent(version))
                    {
                        stream.Dispose();
                        return;
                    }
                    _videoStream = stream;
                    _videoId = id;
                    _manualPause = SettingsService.Current.Appearance.ReduceEffects;
                    SetStoryDetails(story);
                    Video.Visibility = Visibility.Visible;
                    Video.SetSource(stream, local.ContentType);
                }
                else
                {
                    using (var stream = await local.OpenReadAsync())
                    {
                        var image = new BitmapImage { DecodePixelHeight = 1080 };
                        await image.SetSourceAsync(stream);
                        if (!IsCurrent(version)) return;

                        Photo.Source = image;
                    }
                    SetStoryDetails(story);
                    ShowMedia(id);
                }
            }
            catch (Exception error)
            {
                if (IsCurrent(version))
                {
                    ResetMedia();
                    ShowLoadError(error);
                }
            }
        }

        private void SetStoryDetails(Story story)
        {
            _story = story;
            StoryDate.Text = FormatStoryDate(story.Date);
            Caption.Text = story.Caption?.Text ?? string.Empty;
            CaptionScroll.ChangeView(null, 0, null, true);
            CaptionPanel.Visibility = string.IsNullOrWhiteSpace(Caption.Text) ? Visibility.Collapsed : Visibility.Visible;

            StoryFooter.Visibility = _service.IsSavedMessages(_owner) ? Visibility.Visible : Visibility.Collapsed;
            if (StoryFooter.Visibility != Visibility.Visible) return;

            var privacy = story.PrivacySettings;
            PrivacyLabel.Text = privacy is StoryPrivacySettingsEveryone ? Text("StoryEveryone")
                : privacy is StoryPrivacySettingsContacts ? Text("StoryContacts")
                : privacy is StoryPrivacySettingsCloseFriends ? Text("StoryCloseFriends")
                : privacy is StoryPrivacySettingsSelectedUsers ? Text("StorySelectedViewers") : string.Empty;
            PrivacyChip.Visibility = string.IsNullOrEmpty(PrivacyLabel.Text) ? Visibility.Collapsed : Visibility.Visible;
            ViewCount.Text = Locale.Declension("Views", story.InteractionInfo?.ViewCount ?? 0);
            ViewsButton.IsEnabled = story.CanGetInteractions;
            RecentViewers.Children.Clear();
            var viewers = story.InteractionInfo?.RecentViewerUserIds;
            if (viewers == null) return;
            foreach (var userId in viewers.Take(3))
            {
                var user = _service.GetUser(userId);
                if (user == null) continue;
                RecentViewers.Children.Add(new ProfilePicture
                {
                    Width = 21, Height = 21, Source = GetAvatar(user, 21),
                    Margin = new Thickness(0, 0, 3, 0), IsHitTestVisible = false, IsTabStop = false
                });
            }
        }

        private void ShowMedia(int id)
        {
            if (_openedId == 0)
            {
                _openedId = id;
                _service.Send(new OpenStory(_owner.Id, id));
            }
            PlaybackButton.Visibility = Visibility.Visible;
            Status.Text = string.Empty;
            ApplyPlayback();
        }

        private static string FormatStoryDate(int value)
        {
            if (value <= 0) return string.Empty;
            var date = Utils.UnixTimestampToDateTime(value);
            var age = DateTime.Now - date;
            if (age.TotalMinutes < 1) return Text("StoryJustNow");
            if (age.TotalHours < 1)
            {
                return string.Format(Text("StoryTimeAgo"), Locale.Declension("Minutes", (int)age.TotalMinutes));
            }
            if (age.TotalHours < 24)
            {
                return string.Format(Text("StoryTimeAgo"), Locale.Declension("Hours", (int)age.TotalHours));
            }
            return string.Format(Strings.Resources.formatDateAtTime,
                BindConvert.Current.ShortDate.Format(date), BindConvert.Current.ShortTime.Format(date));
        }

        private void SetupSegments()
        {
            StoryProgress.Children.Clear();
            StoryProgress.ColumnDefinitions.Clear();
            _segments = new ScaleTransform[_storyIds.Length];
            for (var i = 0; i < _segments.Length; i++)
            {
                StoryProgress.ColumnDefinitions.Add(new ColumnDefinition());
                var transform = new ScaleTransform { ScaleX = 0 };
                var fill = new Border { Background = new SolidColorBrush(Windows.UI.Colors.White), RenderTransform = transform };
                var track = new Border
                {
                    Background = new SolidColorBrush(Windows.UI.Color.FromArgb(102, 255, 255, 255)),
                    Child = fill, Margin = new Thickness(0, 0, i == _segments.Length - 1 ? 0 : 3, 0)
                };
                Grid.SetColumn(track, i);
                StoryProgress.Children.Add(track);
                _segments[i] = transform;
            }
        }

        private void UpdateProgress(double fraction)
        {
            for (var i = 0; i < _segments.Length; i++)
            {
                var value = i < _index ? 1d : i == _index ? Math.Max(0, Math.Min(1, fraction)) : 0d;
                if (_segments[i].ScaleX != value) _segments[i].ScaleX = value;
            }
        }

        private void ApplyPlayback()
        {
            if (_closed || _openedId == 0) return;
            var paused = _manualPause || _finished || _heldPointer.HasValue || ViewersLayer.Visibility == Visibility.Visible;
            if (paused)
            {
                _progressTimer.Stop();
                _photoClock.Stop();
                if (_videoId != 0 && Video.CurrentState == MediaElementState.Playing) Video.Pause();
            }
            else
            {
                if (_videoId == 0)
                {
                    _photoClock.Start();
                }
                else
                {
                    Video.Play();
                }
                _progressTimer.Start();
            }

            PlaybackGlyph.Glyph = paused ? "\uE768" : "\uE769";
            AutomationProperties.SetName(PlaybackButton, paused ? Strings.Resources.AccActionPlay : Strings.Resources.AccActionPause);
        }

        private async void Progress_Tick(object sender, object e)
        {
            if (_closed) return;
            if (_videoId != 0)
            {
                if (Video.NaturalDuration.HasTimeSpan && Video.NaturalDuration.TimeSpan.TotalSeconds > 0)
                {
                    UpdateProgress(Video.Position.TotalSeconds / Video.NaturalDuration.TimeSpan.TotalSeconds);
                }
                return;
            }
            var fraction = _photoClock.Elapsed.TotalSeconds / PhotoSeconds;
            UpdateProgress(fraction);
            if (fraction >= 1) await AdvanceAsync();
        }

        private async Task AdvanceAsync()
        {
            _progressTimer.Stop();
            _photoClock.Stop();
            if (_closed) return;

            if (_index + 1 < _storyIds.Length || _ownerIndex + 1 < _owners.Length)
            {
                await MoveAsync(1);
            }
            else
            {
                _finished = true;
                _manualPause = true;
                UpdateProgress(1);
                ApplyPlayback();
            }
        }

        private Task MoveAsync(int direction)
        {
            if (_closed || ViewersLayer.Visibility == Visibility.Visible) return Task.CompletedTask;
            var index = _index + direction;
            if (index >= 0 && index < _storyIds.Length)
            {
                return LoadStoryAsync(index);
            }

            var owner = _ownerIndex + direction;
            return owner >= 0 && owner < _owners.Length
                ? LoadOwnerAsync(owner, fromEnd: direction < 0)
                : Task.CompletedTask;
        }

        private async Task LoadViewersAsync()
        {
            var story = _story;
            if (story == null || _closed) return;
            var version = ++_viewersVersion;
            ViewersStatus.Text = Strings.Resources.Loading;
            MoreViewers.Visibility = Visibility.Collapsed;
            try
            {
                var response = await _service.SendAsync(new GetStoryInteractions
                {
                    StoryId = story.Id, Query = string.Empty, Offset = _viewerOffset, Limit = 30
                });
                if (_closed || _viewersVersion != version) return;
                if (!(response is StoryInteractions viewers))
                {
                    ViewersStatus.Text = Strings.Resources.ErrorOccurred;
                    MoreViewers.Visibility = Visibility.Visible;
                    return;
                }

                foreach (var interaction in viewers.Interactions)
                {
                    AddViewer(interaction);
                }
                _viewerOffset = viewers.NextOffset;
                ViewersStatus.Text = ViewerRows.Children.Count == 0 ? Text("StoryNoViewers") : string.Empty;
                MoreViewers.Visibility = string.IsNullOrEmpty(_viewerOffset) ? Visibility.Collapsed : Visibility.Visible;
            }
            catch (Exception error)
            {
                if (_closed || _viewersVersion != version) return;
                Logs.PushDiagnostics.WriteException("stories.viewers", error);
                ViewersStatus.Text = Strings.Resources.ErrorOccurred;
                MoreViewers.Visibility = Visibility.Visible;
            }
        }

        private void AddViewer(StoryInteraction interaction)
        {
            var user = interaction.ActorId is MessageSenderUser sender ? _service.GetUser(sender.UserId) : null;
            var chat = interaction.ActorId is MessageSenderChat channel ? _service.GetChat(channel.ChatId) : null;
            var name = user?.GetFullName() ?? chat?.Title ?? Text("StoryUnknownViewer");
            var picture = new ProfilePicture
            {
                Width = 32, Height = 32, Source = user != null ? GetAvatar(user, 32) : chat != null ? GetAvatar(chat, 32) : null,
                Margin = new Thickness(0, 0, 10, 0), IsHitTestVisible = false, IsTabStop = false
            };
            var detail = new StackPanel
            {
                VerticalAlignment = VerticalAlignment.Center,
                Children =
                {
                    new TextBlock { Text = name, Foreground = new SolidColorBrush(Windows.UI.Colors.White), TextTrimming = TextTrimming.CharacterEllipsis },
                    new TextBlock { Text = FormatStoryDate(interaction.InteractionDate), FontSize = 12,
                        Foreground = new SolidColorBrush(Windows.UI.Color.FromArgb(200, 255, 255, 255)) }
                }
            };
            var row = new Grid { MinHeight = 46 };
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            row.ColumnDefinitions.Add(new ColumnDefinition());
            Grid.SetColumn(detail, 1);
            row.Children.Add(picture);
            row.Children.Add(detail);
            ViewerRows.Children.Add(row);
        }

        private void CloseViewers()
        {
            ++_viewersVersion;
            ViewersLayer.Visibility = Visibility.Collapsed;
            ViewerRows.Children.Clear();
            ApplyPlayback();
        }

        private static ImageSource GetAvatar(Chat chat, int size)
        {
            var file = chat.Photo?.Small;
            return file?.Local?.IsDownloadingCompleted == true
                ? PlaceholderHelper.GetLocalAvatar(file.Local.Path, size) : PlaceholderHelper.GetChat(chat, size);
        }

        private static ImageSource GetAvatar(User user, int size)
        {
            var file = user.ProfilePhoto?.Small;
            return file?.Local?.IsDownloadingCompleted == true
                ? PlaceholderHelper.GetLocalAvatar(file.Local.Path, size) : PlaceholderHelper.GetUser(user, size);
        }

        private bool IsCurrent(int version) => !_closed && _version == version;

        private void ResetMedia()
        {
            _progressTimer.Stop();
            _photoClock.Reset();
            _manualPause = false;
            _heldPointer = null;
            _finished = false;
            _story = null;
            _videoId = 0;
            Video.Stop();
            Video.Source = null;
            _videoStream?.Dispose();
            _videoStream = null;
            Video.Visibility = Visibility.Collapsed;
            PlaybackButton.Visibility = Visibility.Collapsed;
            Photo.Source = null;
            CaptionPanel.Visibility = Visibility.Collapsed;
            StoryFooter.Visibility = Visibility.Collapsed;
            CloseViewers();
            if (_openedId != 0)
            {
                _service.Send(new CloseStory(_owner.Id, _openedId));
                _openedId = 0;
            }
        }

        private void ShowLoading()
        {
            Retry.Visibility = Visibility.Collapsed;
            Status.Text = Strings.Resources.Loading;
        }

        private void ShowLoadError(Exception error = null)
        {
            if (error != null) Logs.PushDiagnostics.WriteException("stories.viewer", error);
            Status.Text = Strings.Resources.ErrorOccurred;
            Retry.Visibility = Visibility.Visible;
        }
#endif
    }
}
