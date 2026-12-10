using System;
using Telegram.Td.Api;
using Khoilegram.Common;
using Khoilegram.Services;
using Khoilegram.ViewModels;
using Khoilegram.Views;
using Unigram.Native;
using Windows.UI.Composition;
using Windows.UI.Xaml;
using Windows.UI.Xaml.Controls;
using Windows.UI.Xaml.Media;
using Windows.UI.Xaml.Media.Imaging;

namespace Khoilegram.Controls.Messages.Content
{
    public sealed partial class StickerContent : ImageView, IContentWithFile, IContentWithMask, IPlayerView
    {
        private static readonly System.Lazy<bool> SupportsWebm = new System.Lazy<bool>(VideoAnimation.CanPlayWebm);
        private MessageViewModel _message;
        private AnimationView _videoPlayer;
        private ImageSource _videoThumbnail;
        private bool _playWhenDownloaded;
        public MessageViewModel Message => _message;
        public bool IsLoopingEnabled => true;
        internal bool CanPlayVideo => SupportsWebm.Value;

        public StickerContent(MessageViewModel message)
        {
            InitializeComponent();
            UpdateMessage(message);
        }

        public void UpdateMessage(MessageViewModel message)
        {
            Pause();
            _videoThumbnail = null;
            _message = message;

            var sticker = GetContent(message.Content);
            if (sticker == null)
            {
                return;
            }

            Background = null;
            Texture.Source = null;
            Texture.Constraint = message;

            if (sticker.GetIsVideo())
            {
                if (sticker.Thumbnail != null)
                {
                    UpdateVideoThumbnail(message, sticker.Thumbnail, sticker.Thumbnail.File);
                }
                if (CanPlayVideo && SettingsService.Current.Stickers.PlayStickers)
                {
                    DownloadVideo(message, sticker.StickerValue);
                }

                return;
            }

            if (sticker.Thumbnail != null && !sticker.StickerValue.Local.IsDownloadingCompleted)
            {
                UpdateThumbnail(message, sticker.Thumbnail, sticker.Thumbnail.File);
            }

            UpdateFile(message, sticker.StickerValue);
        }

        public void UpdateMessageContentOpened(MessageViewModel message) { }

        public void UpdateFile(MessageViewModel message, File file)
        {
            var sticker = GetContent(message.Content);
            if (sticker == null)
            {
                return;
            }

            if (sticker.GetIsVideo())
            {
                if (sticker.Thumbnail != null && sticker.Thumbnail.File.Id == file.Id)
                {
                    UpdateVideoThumbnail(message, sticker.Thumbnail, file);
                }
                else if (_playWhenDownloaded && file.Id == sticker.StickerValue.Id && file.Local.IsDownloadingCompleted)
                {
                    PlayVideo(file);
                }

                return;
            }

            if (sticker.Thumbnail != null && sticker.Thumbnail.File.Id == file.Id)
            {
                UpdateThumbnail(message, sticker.Thumbnail, file);
                return;
            }
            else if (sticker.StickerValue.Id != file.Id)
            {
                return;
            }

            if (file.Local.IsDownloadingCompleted)
            {
                Texture.Source = PlaceholderHelper.GetWebPFrame(file.Local.Path);
            }
            else if (file.Local.CanBeDownloaded && !file.Local.IsDownloadingActive)
            {
                message.ProtoService.DownloadFile(file.Id, 1);
            }
        }

        private void UpdateThumbnail(MessageViewModel message, Thumbnail thumbnail, File file)
        {
            if (file.Local.IsDownloadingCompleted && thumbnail.Format is ThumbnailFormatWebp)
            {
                Background = new ImageBrush { ImageSource = PlaceholderHelper.GetWebPFrame(file.Local.Path) };
            }
            else if (file.Local.CanBeDownloaded && !file.Local.IsDownloadingActive)
            {
                message.ProtoService.DownloadFile(file.Id, 1);
            }
        }

        private void UpdateVideoThumbnail(MessageViewModel message, Thumbnail thumbnail, File file)
        {
            if (file.Local.IsDownloadingCompleted)
            {
                if (thumbnail.Format is ThumbnailFormatWebp)
                {
                    _videoThumbnail = PlaceholderHelper.GetWebPFrame(file.Local.Path);
                }
                else if (thumbnail.Format is ThumbnailFormatJpeg || thumbnail.Format is ThumbnailFormatPng)
                {
                    _videoThumbnail = new BitmapImage(UriEx.GetLocal(file.Local.Path));
                }

                if (_videoPlayer == null)
                {
                    Texture.Source = _videoThumbnail;
                }
            }
            else if (file.Local.CanBeDownloaded && !file.Local.IsDownloadingActive)
            {
                message.ProtoService.DownloadFile(file.Id, 1);
            }
        }

        public void Play()
        {
            var message = _message;
            var sticker = message != null ? GetContent(message.Content) : null;
            if (sticker?.GetIsVideo() != true || !CanPlayVideo)
            {
                return;
            }

            var file = sticker.StickerValue;
            if (file.Local.IsDownloadingCompleted)
            {
                PlayVideo(file);
            }
            else
            {
                _playWhenDownloaded = true;
                DownloadVideo(message, file);
            }
        }

        public void Pause()
        {
            _playWhenDownloaded = false;
            if (_videoPlayer != null)
            {
                _videoPlayer.FirstFrameDrawn -= VideoFirstFrameDrawn;
                _videoPlayer.Pause();
                Content = null;
                _videoPlayer = null;
                Texture.Source = _videoThumbnail;
            }
        }

        private void PlayVideo(File file)
        {
            _playWhenDownloaded = false;
            if (_videoPlayer != null || string.IsNullOrEmpty(file.Local.Path))
            {
                return;
            }

            _videoPlayer = new AnimationView
            {
                AutoPlay = true,
                IsLoopingEnabled = true,
                Thumbnail = _videoThumbnail
            };
            Logs.PushDiagnostics.Write("media.animation", "result=sticker_start;format=webm");
            _videoPlayer.FirstFrameDrawn += VideoFirstFrameDrawn;
            _videoPlayer.SetFileSource(file.Local.Path);
            Content = _videoPlayer;
        }

        private void VideoFirstFrameDrawn(object sender, EventArgs e)
        {
            if (ReferenceEquals(sender, _videoPlayer))
            {
                Texture.Source = null;
            }
        }

        private static void DownloadVideo(MessageViewModel message, File file)
        {
            if (!file.Local.IsDownloadingCompleted && file.Local.CanBeDownloaded && !file.Local.IsDownloadingActive)
            {
                message.ProtoService.DownloadFile(file.Id, 1);
            }
        }

        public bool IsValid(MessageContent content, bool primary)
        {
            if (content is MessageSticker sticker)
            {
                return !sticker.Sticker.GetIsAnimated();
            }
            else if (content is MessageText text && text.WebPage != null && !primary)
            {
                return text.WebPage.Sticker != null && !text.WebPage.Sticker.GetIsAnimated();
            }

            return false;
        }

        private Sticker GetContent(MessageContent content)
        {
            if (content is MessageSticker sticker)
            {
                return sticker.Sticker;
            }
            else if (content is MessageText text && text.WebPage != null)
            {
                return text.WebPage.Sticker;
            }

            return null;
        }

        public CompositionBrush GetAlphaMask()
        {
            if (Holder is Image image)
            {
                return image.GetAlphaMask();
            }

            return null;
        }

        private void Button_Click(object sender, RoutedEventArgs e)
        {
            var sticker = GetContent(_message.Content);
            if (sticker == null)
            {
                return;
            }

            if (sticker.GetIsVideo() && _videoPlayer == null)
            {
                Logs.PushDiagnostics.Write("media.animation", CanPlayVideo
                    ? "result=sticker_tapped;decoder=available"
                    : "result=sticker_tapped;decoder=unavailable");
                if (CanPlayVideo)
                {
                    Play();
                    return;
                }
            }

            _message.Delegate.OpenSticker(sticker);
        }
    }
}
