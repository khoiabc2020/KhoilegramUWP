using Microsoft.UI.Xaml.Controls;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading;
using Telegram.Td.Api;
using Khoilegram.Common;
using Khoilegram.Converters;
using Khoilegram.Services;
using Khoilegram.ViewModels;
using Windows.UI.Xaml;
using Windows.UI.Xaml.Controls;
using Windows.UI.Xaml.Media.Imaging;

namespace Khoilegram.Controls
{
    public sealed partial class InlineBotResultsView : UserControl
    {
        public DialogViewModel ViewModel => DataContext as DialogViewModel;

        private AnimatedRepeaterHandler<InlineQueryResult> _handler;
        private ZoomableRepeaterHandler _zoomer;

        private FileContext<InlineQueryResult> _files = new FileContext<InlineQueryResult>();
        private FileContext<InlineQueryResult> _thumbnails = new FileContext<InlineQueryResult>();
        private readonly Dictionary<Image, CancellationTokenSource> _pendingDecodes = new Dictionary<Image, CancellationTokenSource>();

        private void CancelDecode(Image image)
        {
            if (image != null && _pendingDecodes.TryGetValue(image, out var cts))
            {
                _pendingDecodes.Remove(image);
                cts.Cancel();
                cts.Dispose();
            }
        }

        private void ScheduleBitmap(Image image, ImageDecodePriority priority, int requestId, Func<BitmapImage> factory)
        {
            CancelDecode(image);
            image.Tag = requestId;
            var cts = new CancellationTokenSource();
            _pendingDecodes[image] = cts;
            var token = cts.Token;

            ImageDecodeQueue.Enqueue(Dispatcher, priority, token, () =>
            {
                if (token.IsCancellationRequested || !(image.Tag is int current) || current != requestId)
                {
                    return;
                }

                image.Source = factory();
                if (_pendingDecodes.TryGetValue(image, out var active) && ReferenceEquals(active, cts))
                {
                    _pendingDecodes.Remove(image);
                    cts.Dispose();
                }
            });
        }

        public InlineBotResultsView()
        {
            InitializeComponent();

            _handler = new AnimatedRepeaterHandler<InlineQueryResult>(Repeater, ScrollingHost);
            _handler.DownloadFile = (id, result) =>
            {
                DownloadFile(_files, id, result);
            };

            _zoomer = new ZoomableRepeaterHandler(Repeater);
            _zoomer.Opening = _handler.UnloadVisibleItems;
            _zoomer.Closing = _handler.ThrottleVisibleItems;
            _zoomer.DownloadFile = fileId => ViewModel.ProtoService.DownloadFile(fileId, 32);
            _zoomer.GetEmojisAsync = fileId => ViewModel.ProtoService.SendAsync(new GetStickerEmojis(new InputFileId(fileId)));
        }

        public void UpdateCornerRadius(double radius)
        {
            var min = Math.Max(4, radius - 2);

            Root.Padding = new Thickness(0, 0, 0, radius);
            SwitchPm.Radius = new CornerRadius(min, min, 4, 4);
        }

        private void OnDataContextChanged(FrameworkElement sender, DataContextChangedEventArgs args)
        {
            if (ViewModel != null) Bindings.Update();
            if (ViewModel == null) Bindings.StopTracking();
        }

        private void OnUnloaded(object sender, RoutedEventArgs e)
        {
            foreach (var cts in _pendingDecodes.Values)
            {
                cts.Cancel();
                cts.Dispose();
            }
            _pendingDecodes.Clear();

            Bindings.StopTracking();
        }

        private void OnSizeChanged(object sender, SizeChangedEventArgs e)
        {
            var layout = Resources["GridLayout"] as UniformGridLayout;
            if (layout == null)
            {
                return;
            }

            if (e.NewSize.Width <= 400)
            {
                layout.MaximumRowsOrColumns = 4;
            }
            else if (e.NewSize.Width <= 500)
            {
                layout.MaximumRowsOrColumns = 5;
            }
            else
            {
                layout.MaximumRowsOrColumns = (int)Math.Ceiling(e.NewSize.Width / 96);
            }
        }

        public event ItemClickEventHandler ItemClick;

        public void UpdateChatPermissions(Chat chat)
        {
            var rights = ViewModel.VerifyRights(chat, x => x.CanSendOtherMessages, Strings.Resources.GlobalAttachInlineRestricted, Strings.Resources.AttachInlineRestrictedForever, Strings.Resources.AttachInlineRestricted, out string label);

            LayoutRoot.Visibility = rights ? Visibility.Collapsed : Visibility.Visible;
            PermissionsPanel.Visibility = rights ? Visibility.Visible : Visibility.Collapsed;
            PermissionsLabel.Text = label ?? string.Empty;
        }

        public void UpdateFile(File file)
        {
            if (!file.Local.IsDownloadingCompleted)
            {
                return;
            }

            if (_thumbnails.TryGetValue(file.Id, out List<InlineQueryResult> items) && items.Count > 0)
            {
                foreach (var result in items)
                {
                    result.UpdateFile(file);

                    var index = ViewModel.InlineBotResults?.IndexOf(result) ?? -1;
                    if (index < 0)
                    {
                        continue;
                    }

                    var button = Repeater.TryGetElement(index) as Button;
                    if (button == null)
                    {
                        continue;
                    }

                    var content = button.Content as Grid;
                    if (content.Children[0] is Image image)
                    {
                        if (result is InlineQueryResultAnimation || result is InlineQueryResultPhoto || result is InlineQueryResultVideo)
                        {
                            ScheduleBitmap(image, ImageDecodePriority.Low, file.Id,
                                () => PerformanceManager.CreateDownsampledBitmap(file.Local.Path, PerformanceManager.ThumbnailDecodeWidth));
                        }
                        else if (result is InlineQueryResultSticker)
                        {
                            ScheduleBitmap(image, ImageDecodePriority.High, file.Id,
                                () => PlaceholderHelper.GetWebPFrame(file.Local.Path) as BitmapImage);
                        }
                    }
                    else if (content.Children[0] is Grid presenter)
                    {
                        //var presenter = content.Children[0] as Grid;
                        var thumb = presenter.Children[0] as Image;
                        ScheduleBitmap(thumb, ImageDecodePriority.High, file.Id,
                            () => PerformanceManager.CreateDownsampledBitmap(file.Local.Path, 48, 48, DecodePixelType.Logical));
                    }
                }
            }

            if (_files.TryGetValue(file.Id, out List<InlineQueryResult> items2) && items2.Count > 0)
            {
                foreach (var result in items2)
                {
                    result.UpdateFile(file);

                    var index = ViewModel.InlineBotResults?.IndexOf(result) ?? -1;
                    if (index < 0)
                    {
                        continue;
                    }

                    var button = Repeater.TryGetElement(index) as Button;
                    if (button == null)
                    {
                        continue;
                    }

                    _handler.ThrottleVisibleItems();
                }
            }

            _zoomer.UpdateFile(file);
        }

        private void Item_Click(object item)
        {
            var collection = ViewModel.InlineBotResults;
            if (collection == null)
            {
                return;
            }

            var result = item as InlineQueryResult;
            if (result == null)
            {
                return;
            }

            ViewModel.SendBotInlineResult(result, collection.GetQueryId(result));
        }

        private void Result_Click(object sender, RoutedEventArgs e)
        {
            var button = sender as Button;
            var result = button.DataContext as InlineQueryResult;

            Item_Click(result);
        }

        private object ConvertSource(BotResultsCollection collection)
        {
            if (collection == null)
            {
                return null;
            }
            else if (collection.All(x => x.IsMedia()) /* animation, photo, video without title */)
            {
                Repeater.Layout = Resources["MosaicLayout"] as Layout;
                Repeater.ItemTemplate = Resources["MediaTemplate"];
            }
            else if (collection.All(x => x is InlineQueryResultSticker))
            {
                Repeater.Layout = Resources["GridLayout"] as Layout;
                Repeater.ItemTemplate = Resources["StickerTemplate"];
            }
            else
            {
                Repeater.Layout = Resources["StackLayout"] as Layout;
                Repeater.ItemTemplate = Resources["ResultTemplate"];
            }

            return new object();
        }

        private void OnElementPrepared(ItemsRepeater sender, ItemsRepeaterElementPreparedEventArgs args)
        {
            var button = args.Element as Button;
            var result = button.DataContext as InlineQueryResult;

            var content = button.Content as Grid;
            if (content.Children[0] is Image image)
            {
                _zoomer.ElementPrepared(args.Element);

                if (result is InlineQueryResultAnimation || result is InlineQueryResultPhoto || result is InlineQueryResultVideo)
                {
                    File file = null;
                    if (result is InlineQueryResultAnimation animation)
                    {
                        file = animation.Animation.Thumbnail?.File;
                    }
                    else if (result is InlineQueryResultPhoto photo)
                    {
                        file = photo.Photo.GetSmall().Photo;
                    }
                    else if (result is InlineQueryResultVideo video)
                    {
                        file = video.Video.Thumbnail?.File;
                    }

                    if (file == null)
                    {
                        return;
                    }

                    if (file.Local.IsDownloadingCompleted)
                    {
                        ScheduleBitmap(image, ImageDecodePriority.Low, file.Id,
                            () => PerformanceManager.CreateDownsampledBitmap(file.Local.Path, PerformanceManager.ThumbnailDecodeWidth));
                    }
                    else if (file.Local.CanBeDownloaded && !file.Local.IsDownloadingActive)
                    {
                        CancelDecode(image);
                        image.Tag = file.Id;
                        image.Source = null;
                        DownloadFile(_thumbnails, file.Id, result);
                    }
                }
                else if (result is InlineQueryResultSticker sticker)
                {
                    var file = sticker.Sticker.Thumbnail.File;
                    if (file == null)
                    {
                        return;
                    }

                    if (file.Local.IsDownloadingCompleted)
                    {
                        image.Source = PlaceholderHelper.GetWebPFrame(file.Local.Path);
                    }
                    else if (file.Local.CanBeDownloaded && !file.Local.IsDownloadingActive)
                    {
                        image.Source = null;
                        DownloadFile(_thumbnails, file.Id, result);
                    }
                }
            }
            else if (content.Children[0] is Grid presenter)
            {
                _zoomer.ElementClearing(args.Element);

                //var presenter = content.Children[0] as Grid;
                var thumb = presenter.Children[0] as Image;

                var title = content.Children[1] as TextBlock;
                var description = content.Children[2] as TextBlock;

                File file = null;
                Uri uri = null;

                if (result is InlineQueryResultArticle article)
                {
                    file = article.Thumbnail?.File;
                    title.Text = article.Title;
                    description.Text = article.Description;
                }
                else if (result is InlineQueryResultAudio audio)
                {
                    file = audio.Audio.AlbumCoverThumbnail?.File;
                    title.Text = audio.Audio.GetTitle();
                    description.Text = audio.Audio.GetDuration();
                }
                else if (result is InlineQueryResultContact contact)
                {
                    file = contact.Thumbnail?.File;
                    title.Text = contact.Contact.GetFullName();
                    description.Text = PhoneNumber.Format(contact.Contact.PhoneNumber);
                }
                else if (result is InlineQueryResultDocument document)
                {
                    file = document.Document.Thumbnail?.File;
                    title.Text = document.Title;

                    if (string.IsNullOrEmpty(document.Description))
                    {
                        description.Text = FileSizeConverter.Convert(document.Document.DocumentValue.Size);
                    }
                    else
                    {
                        description.Text = document.Description;
                    }
                }
                else if (result is InlineQueryResultGame game)
                {
                    file = game.Game.Animation?.Thumbnail?.File ?? game.Game.Photo.GetSmall().Photo;
                    title.Text = game.Game.Title;
                    description.Text = game.Game.Description;
                }
                else if (result is InlineQueryResultLocation location)
                {
                    file = location.Thumbnail?.File;
                    title.Text = location.Title;
                    description.Text = $"{location.Location.Latitude};{location.Location.Longitude}";
                }
                else if (result is InlineQueryResultPhoto photo)
                {
                    file = photo.Photo.GetSmall().Photo;
                    title.Text = photo.Title;
                    description.Text = photo.Description;
                }
                else if (result is InlineQueryResultVenue venue)
                {
                    file = venue.Thumbnail?.File;

                    title.Text = venue.Venue.Title;
                    description.Text = venue.Venue.Address;
                }
                else if (result is InlineQueryResultVideo video)
                {
                    file = video.Video.Thumbnail?.File;
                    title.Text = video.Title;
                    description.Text = video.Description;
                }
                else if (result is InlineQueryResultVoiceNote voiceNote)
                {
                    title.Text = voiceNote.Title;
                    description.Text = voiceNote.VoiceNote.GetDuration();
                }

                if (file != null)
                {
                    if (file.Local.IsDownloadingCompleted)
                    {
                        ScheduleBitmap(thumb, ImageDecodePriority.High, file.Id,
                            () => PerformanceManager.CreateDownsampledBitmap(file.Local.Path, 48, 48, DecodePixelType.Logical));
                    }
                    else if (file.Local.CanBeDownloaded && !file.Local.IsDownloadingActive)
                    {
                        CancelDecode(thumb);
                        thumb.Tag = file.Id;
                        thumb.Source = null;
                        DownloadFile(_thumbnails, file.Id, result);
                    }
                }
                else if (uri != null)
                {
                    ScheduleBitmap(thumb, ImageDecodePriority.High, uri.GetHashCode(),
                        () => PerformanceManager.CreateDownsampledBitmap(uri, 48, 48, DecodePixelType.Logical));
                }
                else
                {
                    CancelDecode(thumb);
                    thumb.Tag = null;
                    thumb.Source = PlaceholderHelper.GetNameForChat(title.Text, 96, title.Text.GetHashCode());
                }
            }
        }

        private void OnElementClearing(ItemsRepeater sender, ItemsRepeaterElementClearingEventArgs args)
        {
            _zoomer.ElementClearing(args.Element);

            if (args.Element is Button button && button.Content is Grid content)
            {
                if (content.Children[0] is Image image)
                {
                    if (content.Children.Count > 1)
                    {
                        content.Children.RemoveAt(1);
                    }

                    CancelDecode(image);
                    image.Tag = null;
                    image.Source = null;
                }
                else if (content.Children[0] is Grid presenter && presenter.Children.Count > 0 && presenter.Children[0] is Image thumb)
                {
                    CancelDecode(thumb);
                    thumb.Tag = null;
                    thumb.Source = null;
                }
            }
        }

        private void DownloadFile<T>(FileContext<T> context, int id, T result)
        {
            context[id].Add(result);
            ViewModel.ProtoService.DownloadFile(id, 1);
        }

        private DisposableMutex _loadMoreLock = new DisposableMutex();
        private bool _loadMoreDrop;

        private async void OnViewChanged(object sender, ScrollViewerViewChangedEventArgs e)
        {
            var results = ViewModel.InlineBotResults;
            if (results == null || !results.HasMoreItems)
            {
                return;
            }

            if (_loadMoreDrop)
            {
                return;
            }

            using (await _loadMoreLock.WaitAsync())
            {
                _loadMoreDrop = true;

                if (ScrollingHost.ScrollableHeight - ScrollingHost.VerticalOffset < 200 && ScrollingHost.ScrollableHeight > 0 && !e.IsIntermediate)
                {
                    await results.LoadMoreItemsAsync(0);
                }

                _loadMoreDrop = false;
            }
        }
    }
}
