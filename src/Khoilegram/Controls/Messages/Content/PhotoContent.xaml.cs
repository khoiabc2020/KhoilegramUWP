using System;
using Telegram.Td.Api;
using Khoilegram.Common;
using Khoilegram.Services;
using Khoilegram.ViewModels;
using Windows.Foundation;
using Windows.UI.Xaml;
using Windows.UI.Xaml.Media;
using Windows.UI.Xaml.Media.Imaging;

namespace Khoilegram.Controls.Messages.Content
{
    public sealed partial class PhotoContent : AspectView, IContentWithFile
    {
        private MessageViewModel _message;

        public MessageViewModel Message => _message;

        public PhotoContent(MessageViewModel message)
        {
            InitializeComponent();
            UpdateMessage(message);
        }

        public PhotoContent()
        {
            InitializeComponent();
        }

        public void UpdateMessage(MessageViewModel message)
        {
            var retainImage = ReferenceEquals(message, _message) && !message.IsSecret() &&
                GetContent(message.Content)?.GetBig()?.Photo.Local.IsDownloadingCompleted == true;
            _message = message;

            var photo = GetContent(message.Content);
            if (photo == null)
            {
                return;
            }

            Constraint = message;
            var radius = SettingsService.Current.Appearance.BubbleRadius;
            var corners = new CornerRadius(message.MediaAlbumId == 0 ? radius : Math.Min(radius, 5));
            PreviewSurface.CornerRadius = corners;
            PreviewSurface.Background = null;
            PhotoSurface.CornerRadius = corners;
            if (!retainImage) PhotoSurface.Background = null;

            //UpdateMessageContentOpened(message);

            var small = photo.GetSmall();
            var big = photo.GetBig();

            if (!message.IsSecret() && big?.Photo.Local.IsDownloadingCompleted != true &&
                small?.Photo.Local.IsDownloadingCompleted != true && PlaceholderHelper.GetMiniPreview(photo.Minithumbnail) is ImageSource mini)
                PreviewSurface.Background = new ImageBrush { ImageSource = mini, Stretch = Stretch.UniformToFill };

            if (small != null && small.Photo.Id != big?.Photo.Id && (big?.Photo.Local.IsDownloadingCompleted != true || message.IsSecret()))
            {
                UpdateThumbnail(message, small.Photo);
            }

            if (big != null)
            {
                UpdateFile(message, big.Photo);
            }
        }

        public void Mockup(MessagePhoto photo)
        {
            var big = photo.Photo.GetBig();

            Constraint = photo;
            PhotoSurface.CornerRadius = new CornerRadius(SettingsService.Current.Appearance.BubbleRadius);
            PreviewSurface.CornerRadius = PhotoSurface.CornerRadius;
            SetPhotoSource(big, new Uri(big.Photo.Local.Path));

            Overlay.Opacity = 0;
            Button.Opacity = 0;
        }

        public void UpdateMessageContentOpened(MessageViewModel message)
        {
            if (message.Ttl > 0)
            {
                Timer.Maximum = message.Ttl;
                Timer.Value = DateTime.Now.AddSeconds(message.TtlExpiresIn);
            }
        }

        public void UpdateFile(MessageViewModel message, File file)
        {
            var photo = GetContent(message.Content);
            if (photo == null)
            {
                return;
            }

            var small = photo.GetSmall();
            var big = photo.GetBig();

            if (small != null && small.Photo.Id != big?.Photo.Id && small.Photo.Id == file.Id)
            {
                UpdateThumbnail(message, file);
                return;
            }
            else if (big == null || big.Photo.Id != file.Id)
            {
                return;
            }

            var size = Math.Max(file.Size, file.ExpectedSize);
            if (file.Local.IsDownloadingActive)
            {
                //Button.Glyph = Icons.Cancel;
                Button.SetGlyph(file.Id, MessageContentState.Downloading);
                Button.Progress = (double)file.Local.DownloadedSize / size;

                Button.Opacity = 1;
                Overlay.Opacity = 0;
            }
            else if (file.Remote.IsUploadingActive || message.SendingState is MessageSendingStateFailed)
            {
                //Button.Glyph = Icons.Cancel;
                Button.SetGlyph(file.Id, MessageContentState.Uploading);
                Button.Progress = (double)file.Remote.UploadedSize / size;

                Button.Opacity = 1;
                Overlay.Opacity = 0;
            }
            else if (file.Local.CanBeDownloaded && !file.Local.IsDownloadingCompleted)
            {
                //Button.Glyph = Icons.Download;
                Button.SetGlyph(file.Id, MessageContentState.Download);
                Button.Progress = 0;

                Button.Opacity = 1;
                Overlay.Opacity = 0;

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

                    Button.Opacity = 1;
                    Overlay.Opacity = 1;

                    Subtitle.Text = Locale.FormatTtl(message.Ttl, true);
                    if (PreviewSurface.Background == null && file.Local.IsDownloadingCompleted)
                    {
                        UpdateThumbnail(message, file);
                    }
                }
                else
                {
                    //Button.Glyph = message.SendingState is MessageSendingStatePending ? Icons.Confirm : Icons.Play;
                    Button.SetGlyph(file.Id, message.SendingState is MessageSendingStatePending && message.MediaAlbumId != 0 ? MessageContentState.Confirm : MessageContentState.Play);
                    Button.Progress = 1;

                    if (message.Content is MessageText text && text.WebPage.HasEmbedUrl() || (message.SendingState is MessageSendingStatePending && message.MediaAlbumId != 0))
                    {
                        Button.Opacity = 1;
                    }
                    else
                    {
                        Button.Opacity = 0;
                    }

                    Overlay.Opacity = 0;

                    SetPhotoSource(big, new Uri("file:///" + file.Local.Path));
                }
            }
        }

        private void UpdateThumbnail(MessageViewModel message, File file)
        {
            if (file.Local.IsDownloadingCompleted)
            {
                PreviewSurface.Background = new ImageBrush
                {
                    ImageSource = message.IsSecret() ? PlaceholderHelper.GetBlurred(file.Local.Path, 15) : PlaceholderHelper.GetChatPreview(file.Local.Path),
                    Stretch = Stretch.UniformToFill
                };
            }
            else if (file.Local.CanBeDownloaded && !file.Local.IsDownloadingActive)
            {
                message.ProtoService.DownloadFile(file.Id, 1);
            }
        }

        private void SetPhotoSource(PhotoSize photo, Uri uri)
        {
            if (PhotoSurface.Background is ImageBrush existing && existing.ImageSource is BitmapImage current && current.UriSource == uri)
            {
                return;
            }

            // Allow the largest text setting without re-decoding when the slider moves.
            var scale = Theme.MaximumMessageFontSize / Theme.DefaultMessageFontSize;
            var bounds = ChatMediaLayout.GetBounds(new Size(double.PositiveInfinity, double.PositiveInfinity), scale);
            var bitmap = new BitmapImage { DecodePixelType = DecodePixelType.Logical };
            var size = ChatMediaLayout.Fit(photo.Width, photo.Height, bounds);
            if (ApiInfo.LimitedMediaBudget)
            {
                var pixels = Windows.Graphics.Display.DisplayInformation.GetForCurrentView().RawPixelsPerViewPixel;
                var edge = PerformanceManager.FeedImageMaxEdgePx;
                bitmap.DecodePixelType = DecodePixelType.Physical;
                size = ChatMediaLayout.Fit(photo.Width, photo.Height,
                    new Size(Math.Min(edge, ChatMediaLayout.MaximumWidth * pixels),
                             Math.Min(edge, ChatMediaLayout.MaximumHeight * pixels)));
            }
            if (size.Width >= size.Height)
            {
                bitmap.DecodePixelWidth = Math.Max(1, (int)Math.Ceiling(size.Width));
            }
            else
            {
                bitmap.DecodePixelHeight = Math.Max(1, (int)Math.Ceiling(size.Height));
            }

            bitmap.UriSource = uri;
            PhotoSurface.Background = new ImageBrush { ImageSource = bitmap, Stretch = Stretch.UniformToFill };
        }

        public bool IsValid(MessageContent content, bool primary)
        {
            if (content is MessagePhoto photo)
            {
                return true;
            }
            else if (content is MessageGame game && !primary)
            {
                return game.Game.Photo != null;
            }
            else if (content is MessageText text && text.WebPage != null && !primary)
            {
                return text.WebPage.IsPhoto();
            }

            return false;
        }

        private Photo GetContent(MessageContent content)
        {
            if (content is MessagePhoto photo)
            {
                return photo.Photo;
            }
            else if (content is MessageGame game)
            {
                return game.Game.Photo;
            }
            else if (content is MessageText text && text.WebPage != null)
            {
                return text.WebPage.Photo;
            }

            return null;
        }

        private void Button_Click(object sender, RoutedEventArgs e)
        {
            var photo = GetContent(_message?.Content);
            if (photo == null)
            {
                return;
            }

            var big = photo.GetBig();
            if (big == null)
            {
                return;
            }

            if (_message.SendingState is MessageSendingStatePending)
            {
                return;
            }

            var file = big.Photo;
            if (file.Local.IsDownloadingActive)
            {
                _message.ProtoService.CancelDownloadFile(file.Id);
            }
            else if (file.Remote.IsUploadingActive || _message.SendingState is MessageSendingStateFailed)
            {
                _message.ProtoService.Send(new DeleteMessages(_message.ChatId, new[] { _message.Id }, true));
            }
            else if (file.Local.CanBeDownloaded && !file.Local.IsDownloadingActive && !file.Local.IsDownloadingCompleted)
            {
                _message.ProtoService.DownloadFile(file.Id, 32);
            }
            else
            {
                if (_message.Content is MessageText text && text.WebPage.HasEmbedUrl())
                {
                    _message.Delegate.OpenUrl(text.WebPage.Url, false);
                }
                else
                {
                    _message.Delegate.OpenMedia(_message, this);
                }
            }
        }
    }
}
