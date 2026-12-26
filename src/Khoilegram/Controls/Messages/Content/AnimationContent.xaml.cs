using System;
using System.Linq;
using Telegram.Td.Api;
using Khoilegram.Common;
using Khoilegram.Converters;
using Khoilegram.ViewModels;
using Windows.UI.Xaml;

namespace Khoilegram.Controls.Messages.Content
{
    public sealed partial class AnimationContent : AspectView, IContentWithFile
    {
        private MessageViewModel _message;
        private AnimationView _manualPlayer;
        private bool _playWhenDownloaded;
        public MessageViewModel Message => _message;

        public AnimationContent(MessageViewModel message)
        {
            InitializeComponent();
            Unloaded += (_, __) => StopManualPlayback();
            UpdateMessage(message);
        }

        public void UpdateMessage(MessageViewModel message)
        {
            StopManualPlayback();
            _message = message;

            var animation = GetContent(message.Content);
            if (animation == null)
            {
                return;
            }

            Constraint = message;
            Texture.Source = null;

            if (animation.Thumbnail != null)
            {
                UpdateThumbnail(message, animation.Thumbnail, animation.Thumbnail.File);
            }

            UpdateFile(message, animation.AnimationValue);
        }

        public void UpdateMessageContentOpened(MessageViewModel message)
        {
            if (message.Ttl > 0)
            {
                //Timer.Maximum = message.Ttl;
                //Timer.Value = DateTime.Now.AddSeconds(message.TtlExpiresIn);
            }
        }

        public void UpdateFile(MessageViewModel message, File file)
        {
            var animation = GetContent(message.Content);
            if (animation == null)
            {
                return;
            }

            if (animation.Thumbnail != null && animation.Thumbnail.File.Id == file.Id)
            {
                UpdateThumbnail(message, animation.Thumbnail, file);
                return;
            }
            else if (animation.AnimationValue.Id != file.Id)
            {
                return;
            }

            var size = Math.Max(file.Size, file.ExpectedSize);
            if (file.Local.IsDownloadingActive)
            {
                //Button.Glyph = Icons.Cancel;
                Button.SetGlyph(file.Id, MessageContentState.Downloading);
                Button.Progress = (double)file.Local.DownloadedSize / size;

                Subtitle.Text = string.Format("{0} / {1}", FileSizeConverter.Convert(file.Local.DownloadedSize, size), FileSizeConverter.Convert(size));
                Overlay.Opacity = 1;
            }
            else if (file.Remote.IsUploadingActive || message.SendingState is MessageSendingStateFailed)
            {
                //Button.Glyph = Icons.Cancel;
                Button.SetGlyph(file.Id, MessageContentState.Uploading);
                Button.Progress = (double)file.Remote.UploadedSize / size;

                Subtitle.Text = string.Format("{0} / {1}", FileSizeConverter.Convert(file.Remote.UploadedSize, size), FileSizeConverter.Convert(size));
                Overlay.Opacity = 1;
            }
            else if (file.Local.CanBeDownloaded && !file.Local.IsDownloadingCompleted)
            {
                //Button.Glyph = Icons.Download;
                Button.SetGlyph(file.Id, MessageContentState.Download);
                Button.Progress = 0;

                Subtitle.Text = Strings.Resources.AttachGif + ", " + FileSizeConverter.Convert(size);
                Overlay.Opacity = 1;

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

                    Subtitle.Text = Locale.FormatTtl(Math.Max(message.Ttl, animation.Duration), true);
                    Overlay.Opacity = 1;
                }
                else
                {
                    //Button.Glyph = Icons.Animation;
                    Button.SetGlyph(file.Id, MessageContentState.Animation);
                    Button.Progress = 1;

                    Subtitle.Text = Strings.Resources.AttachGif;
                    Overlay.Opacity = 1;
                    if (_playWhenDownloaded && file.Local.IsDownloadingCompleted)
                    {
                        _playWhenDownloaded = false;
                        if (!TryPlayAnimation(file, animation.MimeType))
                            message.Delegate.OpenMedia(message, this);
                    }
                }
            }
        }

        private bool TryPlayAnimation(File file, string mimeType)
        {
            var gif = file.IsGif(mimeType);
            var mp4 = string.Equals(mimeType, "video/mp4", StringComparison.OrdinalIgnoreCase)
                || file.Local.Path?.EndsWith(".mp4", StringComparison.OrdinalIgnoreCase) == true;
            if (_message.IsSecret() || (!gif && !mp4) || (gif && !AnimationView.CanPlayGif) ||
                string.IsNullOrEmpty(file.Local.Path) || Children.OfType<AnimationView>().Any())
            {
                return false;
            }

            Logs.PushDiagnostics.Write("media.animation", $"result=manual_start;gif={gif}");
            _manualPlayer = new AnimationView { AutoPlay = true, IsHitTestVisible = false };
            _manualPlayer.PlaybackFailed += ManualPlaybackFailed;
            _manualPlayer.SetFileSource(file.Local.Path);
            Children.Insert(1, _manualPlayer);
            return true;
        }

        private async void ManualPlaybackFailed(object sender, EventArgs e)
        {
            await Dispatcher.RunIdleAsync(_ =>
            {
                if (!ReferenceEquals(_manualPlayer, sender) || _message == null) return;
                var message = _message;
                StopManualPlayback();
                message.Delegate.OpenMedia(message, this);
            });
        }

        private void StopManualPlayback()
        {
            _playWhenDownloaded = false;
            if (_manualPlayer != null)
            {
                _manualPlayer.PlaybackFailed -= ManualPlaybackFailed;
                _manualPlayer.Pause();
                _manualPlayer.Dispose();
                Children.Remove(_manualPlayer);
                _manualPlayer = null;
            }
        }

        private void UpdateThumbnail(MessageViewModel message, Thumbnail thumbnail, File file)
        {
            if (file.Local.IsDownloadingCompleted)
            {
                if (thumbnail.Format is ThumbnailFormatJpeg)
                    //Texture.Source = new BitmapImage(new Uri("file:///" + file.Local.Path));
                    Texture.Source = PlaceholderHelper.GetBlurred(file.Local.Path);
                else if (!Services.SettingsService.Current.Diagnostics.SoftwareDecoderEnabled)
                    this.BeginOnUIThread(async () => { Texture.Source = await PlaceholderHelper.GetFirstVideoFrameAsBlurredTumbnailAsync(file.Local.Path); });
            }
            else if (file.Local.CanBeDownloaded && !file.Local.IsDownloadingActive)
            {
                message.ProtoService.DownloadFile(file.Id, 1);
            }
        }

        public bool IsValid(MessageContent content, bool primary)
        {
            if (content is MessageAnimation)
            {
                return true;
            }
            else if (content is MessageGame game && !primary)
            {
                return game.Game.Animation != null;
            }
            else if (content is MessageText text && text.WebPage != null && !primary)
            {
                return text.WebPage.Animation != null;
            }

            return false;
        }

        private Animation GetContent(MessageContent content)
        {
            if (content is MessageAnimation animation)
            {
                return animation.Animation;
            }
            else if (content is MessageGame game)
            {
                return game.Game.Animation;
            }
            else if (content is MessageText text && text.WebPage != null)
            {
                return text.WebPage.Animation;
            }

            return null;
        }

        private void Button_Click(object sender, RoutedEventArgs e)
        {
            var animation = GetContent(_message.Content);
            if (animation == null)
            {
                return;
            }

            var file = animation.AnimationValue;
            if (file.Local.IsDownloadingActive)
            {
                _playWhenDownloaded = false;
                _message.ProtoService.CancelDownloadFile(file.Id);
            }
            else if (file.Remote.IsUploadingActive || _message.SendingState is MessageSendingStateFailed)
            {
                _message.ProtoService.Send(new DeleteMessages(_message.ChatId, new[] { _message.Id }, true));
            }
            else if (file.Local.CanBeDownloaded && !file.Local.IsDownloadingActive && !file.Local.IsDownloadingCompleted)
            {
                _playWhenDownloaded = !Message.IsSecret();
                _message.ProtoService.DownloadFile(file.Id, 32);
            }
            else if (_manualPlayer != null)
            {
                StopManualPlayback();
            }
            else if (!TryPlayAnimation(file, animation.MimeType))
            {
                _message.Delegate.OpenMedia(_message, this);
            }
        }
    }
}
