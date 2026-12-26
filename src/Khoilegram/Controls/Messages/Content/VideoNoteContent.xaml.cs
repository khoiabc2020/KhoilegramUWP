using System;
using System.Threading.Tasks;
using Telegram.Td.Api;
using Khoilegram.Common;
using Khoilegram.ViewModels;
using Windows.Media.Core;
using Windows.Media.Playback;
using Windows.Storage;
using Windows.UI.Composition;
using Windows.UI.Core;
using Windows.UI.Xaml;
using Windows.UI.Xaml.Input;
using Windows.UI.Xaml.Media;
using Windows.UI.Xaml.Shapes;

namespace Khoilegram.Controls.Messages.Content
{
    public sealed partial class VideoNoteContent : AspectView, IContentWithFile, IContentWithMask
    {
        private MessageViewModel _message;
        private static WeakReference<VideoNoteContent> _activeMobileInstance;
        private MediaPlayer _mobilePlayer;
        private MediaSource _mobileSource;
        private int _playbackRequest;
        private bool _openingVideo;
        private bool _playAfterDownload;
        public MessageViewModel Message => _message;

        public VideoNoteContent(MessageViewModel message)
        {
            InitializeComponent();
            UpdateMessage(message);
            if (!ApiInfo.IsFullExperience)
            {
                MutedIcon.Visibility = Visibility.Collapsed;
                Unloaded += (sender, args) => StopMobilePlayback();
            }

            if (ApiInfo.IsUniversalApiContract7Present)
            {
                OldSDK.Background = null;
            } else
            {
                OldSDK.CornerRadius = new CornerRadius(Services.SettingsService.Current.Appearance.BubbleRadius);
            }
        }

        public void UpdateMessage(MessageViewModel message)
        {
            if (!ApiInfo.IsFullExperience && !ReferenceEquals(_message, message))
            {
                StopMobilePlayback();
            }

            _message = message;

            var videoNote = GetContent(message.Content);
            if (videoNote == null)
            {
                return;
            }

            Constraint = message;
            Texture.ImageSource = null;

            if (message.Content is MessageVideoNote videoNoteMessage)
            {
                Subtitle.Text = videoNote.GetDuration() + (videoNoteMessage.IsViewed ? string.Empty : " ●");
            }
            else
            {
                Subtitle.Text = videoNote.GetDuration();
            }

            if (videoNote.Thumbnail != null)
            {
                UpdateThumbnail(message, videoNote.Thumbnail, videoNote.Thumbnail.File);
            }

            UpdateFile(message, videoNote.Video);
        }

        public void UpdateMessageContentOpened(MessageViewModel message)
        {
            if (message.Content is MessageVideoNote videoNote)
            {
                Subtitle.Text = videoNote.VideoNote.GetDuration() + (videoNote.IsViewed ? string.Empty : " ●");
            }
        }

        public void UpdateFile(MessageViewModel message, File file)
        {
            var videoNote = GetContent(message.Content);
            if (videoNote == null)
            {
                return;
            }

            if (videoNote.Thumbnail != null && videoNote.Thumbnail.File.Id == file.Id)
            {
                UpdateThumbnail(message, videoNote.Thumbnail, file);
                return;
            }
            else if (videoNote.Video.Id != file.Id)
            {
                return;
            }

            var size = Math.Max(file.Size, file.ExpectedSize);
            if (file.Local.IsDownloadingActive)
            {
                //Button.Glyph = Icons.Cancel;
                Button.SetGlyph(file.Id, MessageContentState.Downloading);
                Button.Progress = size > 0 ? (double)file.Local.DownloadedSize / size : 0;
            }
            else if (file.Remote.IsUploadingActive || message.SendingState is MessageSendingStateFailed)
            {
                //Button.Glyph = Icons.Cancel;
                Button.SetGlyph(file.Id, MessageContentState.Uploading);
                Button.Progress = size > 0 ? (double)file.Remote.UploadedSize / size : 0;
            }
            else if (file.Local.CanBeDownloaded && !file.Local.IsDownloadingCompleted)
            {
                //Button.Glyph = Icons.Download;
                Button.SetGlyph(file.Id, MessageContentState.Download);
                Button.Progress = 0;

                if (message.Delegate.CanBeDownloaded(message))
                {
                    _message.ProtoService.DownloadFile(file.Id, 32);
                }
            }
            else
            {
                if (message.IsSecret())
                {
                    //Button.Glyph = Icons.Ttl;
                    Button.SetGlyph(file.Id, MessageContentState.Ttl);
                    Button.Progress = 1;
                }
                else
                {
                    //Button.Glyph = Icons.Play;
                    Button.SetGlyph(file.Id, MessageContentState.Play);
                    Button.Progress = 1;
                    if (file.Local.IsDownloadingCompleted && _playAfterDownload)
                    {
                        _playAfterDownload = false;
                        message.Delegate.OpenMedia(message, this);
                    }
                }
            }
        }

        private void UpdateThumbnail(MessageViewModel message, Thumbnail thumbnail, File file)
        {
            if (file.Local.IsDownloadingCompleted)
            {
                //Texture.Source = new BitmapImage(new Uri("file:///" + file.Local.Path));
                Texture.ImageSource = PlaceholderHelper.GetBlurred(file.Local.Path);
            }
            else if (file.Local.CanBeDownloaded && !file.Local.IsDownloadingActive)
            {
                message.ProtoService.DownloadFile(file.Id, 1);
            }
        }

        public bool IsValid(MessageContent content, bool primary)
        {
            if (content is MessageVideoNote)
            {
                return true;
            }
            else if (content is MessageText text && text.WebPage != null && !primary)
            {
                return text.WebPage.VideoNote != null;
            }

            return false;
        }

        private VideoNote GetContent(MessageContent content)
        {
            if (content is MessageVideoNote videoNote)
            {
                return videoNote.VideoNote;
            }
            else if (content is MessageText text && text.WebPage != null)
            {
                return text.WebPage.VideoNote;
            }

            return null;
        }

        public CompositionBrush GetAlphaMask()
        {
            if (Holder is Shape shape)
            {
                return shape.GetAlphaMask();
            }

            return null;
        }

        private void Button_Click(object sender, RoutedEventArgs e)
        {
            var videoNote = GetContent(_message.Content);
            if (videoNote == null)
            {
                return;
            }

            var file = videoNote.Video;
            if (file.Local.IsDownloadingActive)
            {
                _playAfterDownload = false;
                _message.ProtoService.CancelDownloadFile(file.Id);
            }
            else if (file.Remote.IsUploadingActive || _message.SendingState is MessageSendingStateFailed)
            {
                _message.ProtoService.Send(new DeleteMessages(_message.ChatId, new[] { _message.Id }, true));
            }
            else if (file.Local.CanBeDownloaded && !file.Local.IsDownloadingActive && !file.Local.IsDownloadingCompleted)
            {
                _playAfterDownload = !ApiInfo.IsFullExperience && !_message.IsSecret();
                _message.ProtoService.DownloadFile(file.Id, 32);
            }
            else
            {
                _message.Delegate.OpenMedia(_message, this);
            }
        }

        private void Video_Tapped(object sender, TappedRoutedEventArgs e)
        {
            var source = e.OriginalSource as DependencyObject;
            while (source is UIElement && !ReferenceEquals(source, OldSDK))
            {
                if (ReferenceEquals(source, Button))
                {
                    return;
                }

                source = VisualTreeHelper.GetParent(source);
            }

            e.Handled = true;
            Button_Click(sender, e);
        }

        internal static void StopActiveMobilePlayback()
        {
            var activeRef = _activeMobileInstance;
            if (activeRef != null && activeRef.TryGetTarget(out var active))
            {
                active.StopMobilePlayback();
            }
        }

        internal async Task ToggleMobilePlayback()
        {
            if (_openingVideo)
            {
                return;
            }

            if (_mobilePlayer != null)
            {
                var state = _mobilePlayer.PlaybackSession.PlaybackState;
                if (state == MediaPlaybackState.Playing)
                {
                    _mobilePlayer.Pause();
                    Button.Visibility = Visibility.Visible;
                }
                else if (state == MediaPlaybackState.Paused)
                {
                    _message?.PlaybackService?.Pause();
                    _mobilePlayer.Play();
                    Button.Visibility = Visibility.Collapsed;
                }

                return;
            }

            var file = GetContent(_message.Content)?.Video;
            if (file?.Local.IsDownloadingCompleted != true || string.IsNullOrEmpty(file.Local.Path))
            {
                return;
            }

            var prevRef = _activeMobileInstance;
            if (prevRef != null && prevRef.TryGetTarget(out var prev) && !ReferenceEquals(prev, this))
            {
                prev.StopMobilePlayback();
            }

            _message?.PlaybackService?.Pause();
            _activeMobileInstance = new WeakReference<VideoNoteContent>(this);

            var request = ++_playbackRequest;
            _openingVideo = true;
            try
            {
                var storageFile = await StorageFile.GetFileFromPathAsync(file.Local.Path);
                if (request != _playbackRequest)
                {
                    return;
                }

                _mobileSource = MediaSource.CreateFromStorageFile(storageFile);
                _mobilePlayer = new MediaPlayer();
                _mobilePlayer.CommandManager.IsEnabled = false;
                _mobilePlayer.MediaOpened += OnMobileMediaOpened;
                _mobilePlayer.MediaEnded += OnMobileMediaEnded;
                _mobilePlayer.MediaFailed += OnMobileMediaFailed;
                _mobilePlayer.PlaybackSession.PositionChanged += OnMobilePositionChanged;
                Presenter.Children.Add(new MediaPlayerView { MediaPlayer = _mobilePlayer, Stretch = Stretch.UniformToFill });
                _mobilePlayer.Source = _mobileSource;
                _mobilePlayer.Play();
            }
            catch (Exception error)
            {
                if (request == _playbackRequest)
                {
                    Logs.PushDiagnostics.Write("video.note.failed", $"stage=open;hresult=0x{error.HResult:X8}");
                    await ShowMobilePlaybackError();
                }
            }
        }

        private async void OnMobileMediaOpened(MediaPlayer player, object args)
        {
            await Dispatcher.RunAsync(CoreDispatcherPriority.Normal, () =>
            {
                if (!ReferenceEquals(player, _mobilePlayer))
                {
                    return;
                }

                _openingVideo = false;
                Button.Visibility = Visibility.Collapsed;
                Progress.Maximum = Math.Max(1, player.PlaybackSession.NaturalDuration.TotalSeconds);
                if (_message.Content is MessageVideoNote note && !note.IsViewed && !_message.IsOutgoing)
                {
                    _message.ProtoService.Send(new OpenMessageContent(_message.ChatId, _message.Id));
                }
            });
        }

        private async void OnMobilePositionChanged(MediaPlaybackSession session, object args)
        {
            await Dispatcher.RunAsync(CoreDispatcherPriority.Low, () =>
            {
                if (ReferenceEquals(session, _mobilePlayer?.PlaybackSession))
                {
                    Progress.Value = session.Position.TotalSeconds;
                }
            });
        }

        private async void OnMobileMediaEnded(MediaPlayer player, object args)
        {
            await Dispatcher.RunAsync(CoreDispatcherPriority.Normal, () =>
            {
                if (ReferenceEquals(player, _mobilePlayer))
                {
                    StopMobilePlayback();
                }
            });
        }

        private async void OnMobileMediaFailed(MediaPlayer player, MediaPlayerFailedEventArgs args)
        {
            var error = args.Error;
            await Dispatcher.RunAsync(CoreDispatcherPriority.Normal, async () =>
            {
                if (ReferenceEquals(player, _mobilePlayer))
                {
                    Logs.PushDiagnostics.Write("video.note.failed", $"stage=decode;error={error}");
                    await ShowMobilePlaybackError();
                }
            });
        }

        private async Task ShowMobilePlaybackError()
        {
            StopMobilePlayback();
            await MessagePopup.ShowAsync(Strings.Resources.ErrorOccurred, Strings.Resources.AppName, Strings.Resources.OK);
        }

        internal void StopMobilePlayback()
        {
            var activeRef = _activeMobileInstance;
            if (activeRef != null && activeRef.TryGetTarget(out var active) && ReferenceEquals(active, this))
            {
                _activeMobileInstance = null;
            }

            _playbackRequest++;
            _openingVideo = false;
            _playAfterDownload = false;
            var player = _mobilePlayer;
            _mobilePlayer = null;
            if (player != null)
            {
                player.MediaOpened -= OnMobileMediaOpened;
                player.MediaEnded -= OnMobileMediaEnded;
                player.MediaFailed -= OnMobileMediaFailed;
                player.PlaybackSession.PositionChanged -= OnMobilePositionChanged;
                Presenter.Children.Clear();
                player.Dispose();
            }
            _mobileSource?.Dispose();
            _mobileSource = null;
            Button.Visibility = Visibility.Visible;
            Progress.Value = 0;
        }
    }
}
