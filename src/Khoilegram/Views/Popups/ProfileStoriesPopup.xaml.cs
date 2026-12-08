using System;
using System.Linq;
using System.Threading.Tasks;
using Telegram.Td.Api;
using Khoilegram.Controls;
using Khoilegram.Services;
using Windows.Storage;
using Windows.Storage.Streams;
using Windows.UI.Xaml;
using Windows.UI.Xaml.Controls;
using Windows.UI.Xaml.Media.Imaging;

namespace Khoilegram.Views.Popups
{
    public sealed partial class ProfileStoriesPopup : ContentPopup
    {
#if MODERN_TDLIB
        private readonly IProtoService _service;
        private readonly long _chatId;
        private int[] _storyIds = Array.Empty<int>();
        private int _index;
        private int _version;
        private int _openedId;
        private int _videoId;
        private bool _closed;
        private IRandomAccessStream _videoStream;

        internal ProfileStoriesPopup(IProtoService service, Chat chat)
        {
            InitializeComponent();
            Video.AutoPlay = !SettingsService.Current.Appearance.ReduceEffects;
            _service = service;
            _chatId = chat.Id;
            Title = chat.Title;
            PrimaryButtonText = Strings.Resources.OK;
        }
#endif

        private static string Text(string key) => LocaleService.Current.GetString("Additional." + key);

        private async void Popup_Opened(ContentDialog sender, ContentDialogOpenedEventArgs args)
        {
#if MODERN_TDLIB
            await LoadStoriesAsync();
#else
            await Task.CompletedTask;
#endif
        }

        private void Popup_Closed(ContentDialog sender, ContentDialogClosedEventArgs args)
        {
#if MODERN_TDLIB
            _closed = true;
            ++_version;
            ResetMedia();
#endif
        }

        private async void Previous_Click(object sender, RoutedEventArgs e)
        {
#if MODERN_TDLIB
            if (_index > 0)
            {
                await LoadStoryAsync(_index - 1);
            }
#else
            await Task.CompletedTask;
#endif
        }

        private async void Next_Click(object sender, RoutedEventArgs e)
        {
#if MODERN_TDLIB
            if (_index + 1 < _storyIds.Length)
            {
                await LoadStoryAsync(_index + 1);
            }
#else
            await Task.CompletedTask;
#endif
        }

        private async void Retry_Click(object sender, RoutedEventArgs e)
        {
#if MODERN_TDLIB
            if (_storyIds.Length == 0)
            {
                await LoadStoriesAsync();
            }
            else
            {
                await LoadStoryAsync(_index);
            }
#else
            await Task.CompletedTask;
#endif
        }

        private void Video_Opened(object sender, RoutedEventArgs e)
        {
#if MODERN_TDLIB
            if (!_closed && _videoId != 0)
            {
                MarkOpened(_videoId);
                Status.Text = string.Empty;
            }
#endif
        }

        private void Video_Failed(object sender, ExceptionRoutedEventArgs e)
        {
#if MODERN_TDLIB
            if (!_closed && _videoId != 0)
            {
                ResetMedia();
                ShowLoadError();
            }
#endif
        }

#if MODERN_TDLIB
        private async Task LoadStoriesAsync()
        {
            Retry.Visibility = Visibility.Collapsed;
            Status.Text = Strings.Resources.Loading;
            var response = await _service.SendAsync(new GetChatActiveStories(_chatId));
            if (_closed)
            {
                return;
            }
            if (!(response is ChatActiveStories active))
            {
                ShowLoadError();
                return;
            }

            _storyIds = active.Stories.Select(story => story.StoryId).Distinct().ToArray();
            if (_storyIds.Length == 0)
            {
                Status.Text = Text("ProfileNoStories");
                return;
            }

            var firstUnread = Array.FindIndex(_storyIds, id => id > active.MaxReadStoryId);
            await LoadStoryAsync(Math.Max(0, firstUnread));
        }

        private async Task LoadStoryAsync(int index)
        {
            var version = ++_version;
            _index = index;
            ResetMedia();
            NavigationButtons.Visibility = Visibility.Visible;
            Previous.IsEnabled = index > 0;
            Next.IsEnabled = index + 1 < _storyIds.Length;
            Counter.Text = $"{index + 1} / {_storyIds.Length}";
            Retry.Visibility = Visibility.Collapsed;
            Status.Text = Strings.Resources.Loading;
            var id = _storyIds[index];
            var response = await _service.SendAsync(new GetStory(_chatId, id, false));
            if (!IsCurrent(version))
            {
                return;
            }
            if (!(response is Story story))
            {
                ShowLoadError();
                return;
            }

            var isVideo = story.Content is StoryContentVideo;
            var file = (story.Content as StoryContentVideo)?.Video?.Video;
            if (story.Content is StoryContentPhoto photo)
            {
                file = photo.Photo?.Sizes?.OrderBy(size => Math.Abs(Math.Max(size.Width, size.Height) - 900))
                    .FirstOrDefault()?.Photo;
            }
            if (file == null)
            {
                Status.Text = Text("StoryUnsupported");
                return;
            }

            if (!file.Local.IsDownloadingCompleted && file.Local.CanBeDownloaded)
            {
                file = await _service.SendAsync(new DownloadFile(file.Id, 16, 0, 0, true)) as File;
            }
            if (!IsCurrent(version))
            {
                return;
            }
            if (file?.Local.IsDownloadingCompleted != true)
            {
                ShowLoadError();
                return;
            }

            try
            {
                var local = await StorageFile.GetFileFromPathAsync(file.Local.Path);
                if (!IsCurrent(version))
                {
                    return;
                }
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
                    Video.Visibility = Visibility.Visible;
                    Video.SetSource(stream, local.ContentType);
                }
                else
                {
                    using (var stream = await local.OpenReadAsync())
                    {
                        var image = new BitmapImage { DecodePixelHeight = 760 };
                        await image.SetSourceAsync(stream);
                        if (!IsCurrent(version))
                        {
                            return;
                        }
                        Photo.Source = image;
                    }
                    MarkOpened(id);
                    Status.Text = string.Empty;
                }
                Caption.Text = story.Caption?.Text ?? string.Empty;
                CaptionScroll.Visibility = string.IsNullOrEmpty(Caption.Text) ? Visibility.Collapsed : Visibility.Visible;
                MediaFrame.Visibility = Visibility.Visible;
            }
            catch (Exception)
            {
                if (IsCurrent(version))
                {
                    ResetMedia();
                    ShowLoadError();
                }
            }
        }

        private bool IsCurrent(int version) => !_closed && _version == version;

        private void MarkOpened(int id)
        {
            if (_openedId == 0)
            {
                _openedId = id;
                _service.Send(new OpenStory(_chatId, id));
            }
        }

        private void ResetMedia()
        {
            _videoId = 0;
            Video.Stop();
            Video.Source = null;
            _videoStream?.Dispose();
            _videoStream = null;
            Video.Visibility = Visibility.Collapsed;
            Photo.Source = null;
            MediaFrame.Visibility = Visibility.Collapsed;
            CaptionScroll.Visibility = Visibility.Collapsed;
            if (_openedId != 0)
            {
                _service.Send(new CloseStory(_chatId, _openedId));
                _openedId = 0;
            }
        }

        private void ShowLoadError()
        {
            Status.Text = Strings.Resources.ErrorOccurred;
            Retry.Visibility = Visibility.Visible;
        }
#endif
    }
}
