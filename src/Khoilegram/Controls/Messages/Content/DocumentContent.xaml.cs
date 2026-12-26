using System;
using Telegram.Td.Api;
using Khoilegram.Common;
using Khoilegram.Converters;
using Khoilegram.Services;
using Khoilegram.ViewModels;
using Windows.Storage;
using Windows.UI.Xaml;
using Windows.UI.Xaml.Automation;
using Windows.UI.Xaml.Controls;
using Windows.UI.Xaml.Media;
using Windows.UI.Xaml.Media.Imaging;

namespace Khoilegram.Controls.Messages.Content
{
    public enum MessageContentState
    {
        None,
        Download,
        Downloading,
        Uploading,
        Confirm,
        Document,
        Photo,
        Animation,
        Ttl,
        Play,
        Pause,
        Theme,
    }

    public sealed partial class DocumentContent : Grid, IContentWithFile
    {
        private MessageViewModel _message;
        private Document _overrideDocument;
        private File _file;
        private bool _fileActionPending;
        public MessageViewModel Message => _message;

        public DocumentContent(MessageViewModel message)
        {
            InitializeComponent();
            UpdateMessage(message);
        }

        public DocumentContent(MessageViewModel message, Document document)
        {
            _overrideDocument = document;
            InitializeComponent();
            UpdateMessage(message);
        }

        public void UpdateMessage(MessageViewModel message)
        {
            _message = message;

            var document = GetContent(message.Content);
            _file = document?.DocumentValue;
            FileOptions.Visibility = document == null ? Visibility.Collapsed : Visibility.Visible;
            AutomationProperties.SetName(FileOptions, IsVietnamese ? "Tùy chọn tệp" : "File options");
            if (document == null)
            {
                return;
            }

            Title.Text = document.FileName;

            if (document.Thumbnail != null)
            {
                UpdateThumbnail(message, document.Thumbnail, document.Thumbnail.File);
            }
            else
            {
                Texture.Background = null;
                Button.Style = App.Current.Resources["InlineFileButtonStyle"] as Style;
            }

            UpdateFile(message, document.DocumentValue);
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
            var document = GetContent(message.Content);
            if (document == null)
            {
                return;
            }

            if (document.Thumbnail != null && document.Thumbnail.File.Id == file.Id)
            {
                UpdateThumbnail(message, document.Thumbnail, file);
                return;
            }
            else if (document.DocumentValue.Id != file.Id)
            {
                return;
            }
            _file = file;

            var size = Math.Max(file.Size, file.ExpectedSize);
            if (file.Local.IsDownloadingActive)
            {
                //Button.Glyph = Icons.Cancel;
                Button.SetGlyph(file.Id, MessageContentState.Downloading);
                Button.Progress = (double)file.Local.DownloadedSize / size;

                Subtitle.Text = string.Format("{0} / {1}", FileSizeConverter.Convert(file.Local.DownloadedSize, size), FileSizeConverter.Convert(size));
            }
            else if (file.Remote.IsUploadingActive || message.SendingState is MessageSendingStateFailed)
            {
                //Button.Glyph = Icons.Cancel;
                Button.SetGlyph(file.Id, MessageContentState.Uploading);
                Button.Progress = (double)file.Remote.UploadedSize / size;

                Subtitle.Text = string.Format("{0} / {1}", FileSizeConverter.Convert(file.Remote.UploadedSize, size), FileSizeConverter.Convert(size));
            }
            else if (file.Local.CanBeDownloaded && !file.Local.IsDownloadingCompleted)
            {
                //Button.Glyph = Icons.Download;
                Button.SetGlyph(file.Id, MessageContentState.Download);
                Button.Progress = 0;

                Subtitle.Text = FileSizeConverter.Convert(size);

                if (_overrideDocument == null && message.Delegate.CanBeDownloaded(message))
                {
                    _message.ProtoService.DownloadFile(file.Id, 32);
                }
            }
            else
            {
                var theme = document.FileName.EndsWith(".unigram-theme");

                //Button.Glyph = Icons.Document;
                Button.SetGlyph(file.Id, theme ? MessageContentState.Theme : MessageContentState.Document);
                Button.Progress = 1;

                Subtitle.Text = FileSizeConverter.Convert(size);
            }
        }

        private void UpdateThumbnail(MessageViewModel message, Thumbnail thumbnail, File file)
        {
            if (file.Local.IsDownloadingCompleted)
            {
                double ratioX = (double)48 / thumbnail.Width;
                double ratioY = (double)48 / thumbnail.Height;
                double ratio = Math.Max(ratioX, ratioY);

                var width = (int)(thumbnail.Width * ratio);
                var height = (int)(thumbnail.Height * ratio);

                Texture.Background = new ImageBrush { ImageSource = new BitmapImage(new Uri("file:///" + file.Local.Path)) { DecodePixelWidth = width, DecodePixelHeight = height }, Stretch = Stretch.UniformToFill, AlignmentX = AlignmentX.Center, AlignmentY = AlignmentY.Center };
                Button.Style = App.Current.Resources["ImmersiveFileButtonStyle"] as Style;
            }
            else if (file.Local.CanBeDownloaded && !file.Local.IsDownloadingActive)
            {
                message.ProtoService.DownloadFile(file.Id, 1);

                Texture.Background = null;
                Button.Style = App.Current.Resources["InlineFileButtonStyle"] as Style;
            }
        }

        public bool IsValid(MessageContent content, bool primary)
        {
            if (content is MessageDocument document)
            {
                return true;
            }
            else if (content is MessageText text && text.WebPage != null && !primary)
            {
                return text.WebPage.Document != null && !string.Equals(ModernTdlibCompatibility.GetWebPageTypeName(text.WebPage), "telegram_background", StringComparison.OrdinalIgnoreCase);
            }

            return false;
        }

        private Document GetContent(MessageContent content)
        {
            if (_overrideDocument != null)
            {
                return _overrideDocument;
            }
            if (content is MessageDocument document)
            {
                return document.Document;
            }
            else if (content is MessageText text && text.WebPage != null)
            {
                return text.WebPage.Document;
            }

            return null;
        }

        private static bool IsVietnamese =>
            LocaleService.Current?.Language?.StartsWith("vi", StringComparison.OrdinalIgnoreCase) == true;

        private void FileOptions_Click(object sender, RoutedEventArgs e)
        {
            var message = _message;
            var document = GetContent(message.Content);
            var file = _file;
            if (document == null || file == null) return;

            bool vi = IsVietnamese;
            var menu = new MenuFlyout();
            void Add(string title, RoutedEventHandler handler)
            {
                var item = new MenuFlyoutItem { Text = title };
                item.Click += handler;
                menu.Items.Add(item);
            }

            if (file.Local.IsDownloadingActive)
                Add(vi ? "Hủy tải xuống" : "Cancel download",
                    (_, __) => message.ProtoService.CancelDownloadFile(file.Id));
            else if (!file.Local.IsDownloadingCompleted && file.Local.CanBeDownloaded)
                Add(vi ? "Tải xuống" : "Download", (_, __) => message.ProtoService.DownloadFile(file.Id, 32));

            if (file.Local.IsDownloadingCompleted)
                Add(Strings.Resources.Open, (_, __) => OpenDocument(message, document, file));

            if (message.CanBeSaved && message.Ttl <= 0 && !message.IsSecret() &&
                (file.Local.IsDownloadingCompleted || file.Local.CanBeDownloaded || file.Local.IsDownloadingActive))
            {
                Add(Strings.Additional.SaveAs, (_, __) => RunFileAction(message, document, file, true));
                Add(Strings.Resources.OpenInExternalApp, (_, __) => RunFileAction(message, document, file, false));
            }

            if (message.CanBeForwarded && message.Delegate is DialogViewModel dialog)
                Add(Strings.Resources.Forward, (_, __) => dialog.MessageForwardCommand.Execute(message));

            if (menu.Items.Count > 0) menu.ShowAt((FrameworkElement)sender);
        }

        private async void RunFileAction(MessageViewModel message, Document document, File file, bool save)
        {
            if (_fileActionPending) return;
            _fileActionPending = true;
            try
            {
                if (!file.Local.IsDownloadingCompleted)
                    file = await message.ProtoService.SendAsync(new DownloadFile(file.Id, 32, 0, 0, true)) as File;

                if (file?.Local?.IsDownloadingCompleted != true)
                {
                    await ShowFileActionError();
                    return;
                }
                if (save)
                    await DialogViewModel.SaveMessageFileAsync(message.ProtoService, file, document.FileName);
                else
                    await DialogViewModel.OpenMessageFileWithAsync(message.ProtoService, file);
            }
            catch (Exception error)
            {
                Logs.PushDiagnostics.WriteException("message.file_menu", error);
                await ShowFileActionError();
            }
            finally
            {
                _fileActionPending = false;
            }
        }

        private static System.Threading.Tasks.Task<ContentDialogResult> ShowFileActionError() =>
            MessagePopup.ShowAsync(IsVietnamese ? "Không thể hoàn tất thao tác với tệp." :
                "Couldn't complete the file action.", Strings.Resources.AppName, Strings.Resources.OK);

        private void OpenDocument(MessageViewModel message, Document document, File file)
        {
            if (message.Content is MessageDocument && file.IsGif(document.MimeType))
                message.Delegate.OpenMedia(message, this);
            else
                message.Delegate.OpenFile(file);
        }

        private void Button_Click(object sender, RoutedEventArgs e)
        {
            var document = GetContent(_message.Content);
            if (document == null)
            {
                return;
            }

            var file = document.DocumentValue;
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
                OpenDocument(_message, document, file);
            }
        }

        private async void Button_DragStarting(UIElement sender, DragStartingEventArgs args)
        {
            var document = GetContent(_message.Content);
            if (document == null)
            {
                return;
            }

            var file = document.DocumentValue;
            if (file.Local.IsDownloadingCompleted)
            {
                var item = await StorageFile.GetFileFromPathAsync(file.Local.Path);

                args.AllowedOperations = Windows.ApplicationModel.DataTransfer.DataPackageOperation.Copy;
                args.Data.SetStorageItems(new[] { item });
                args.DragUI.SetContentFromDataPackage();
            }
        }
    }
}
