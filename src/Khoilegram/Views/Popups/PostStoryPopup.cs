#if MODERN_TDLIB
using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Microsoft.Graphics.Canvas;
using Microsoft.Graphics.Canvas.Text;
using Telegram.Td.Api;
using Khoilegram.Common;
using Khoilegram.Controls;
using Khoilegram.Services;
using Windows.Media.MediaProperties;
using Windows.Media.Editing;
using Windows.Media.Transcoding;
using Windows.Foundation;
using Windows.Storage;
using Windows.Storage.Pickers;
using Windows.UI;
using Windows.UI.Xaml;
using Windows.UI.Xaml.Controls;
using Windows.UI.Xaml.Media;
using Windows.UI.Xaml.Media.Imaging;

namespace Khoilegram.Views.Popups
{
    internal sealed class PostStoryPopup : ContentPopup
    {
        private readonly IProtoService _service;
        private StorageFile _file;
        private List<StorageFile> _batch;
        private readonly Dictionary<StorageFile, string> _captions = new Dictionary<StorageFile, string>();
        private StackPanel _strip;
        private Image _preview;
        private TextBlock _filename;
        private int _previewVersion;
        private bool _closed;
        private readonly long _chatId;
        private bool _video;
        private readonly TextBox _caption;
        private readonly TextBox _storyText;
        private StorageFile _music;
        private readonly ComboBox _privacy;
        private readonly ComboBox _activePeriod;
        private static readonly int[] ActiveHours = { 6, 12, 24, 48 };
        private readonly CheckBox _keepOnProfile;
        private readonly TextBlock _status;
        private bool _posting;

        public PostStoryPopup(IProtoService service, long chatId, StorageFile file, bool video, int captionLimit, bool premium, IReadOnlyList<StorageFile> files = null)
        {
            _service = service;
            _file = file;
            _chatId = chatId;
            _video = video;
            Title = Text("StoryPost");
            PrimaryButtonText = Text("StoryPublish");
            SecondaryButtonText = Strings.Resources.Cancel;
            FocusPrimaryButton = false;
            IsLightDismissEnabled = false;

            HorizontalContentAlignment = HorizontalAlignment.Stretch;
            var content = new StackPanel { HorizontalAlignment = HorizontalAlignment.Stretch };
            if (file == null)
            {
                _storyText = new TextBox
                {
                    Header = Text("StoryText"),
                    MinHeight = 120,
                    AcceptsReturn = true,
                    MaxLength = 200,
                    TextWrapping = TextWrapping.Wrap
                };
                content.Children.Add(_storyText);
                IsPrimaryButtonEnabled = false;
                _storyText.TextChanged += (_, __) =>
                {
                    if (!_posting) IsPrimaryButtonEnabled = !string.IsNullOrWhiteSpace(_storyText.Text);
                };
            }
            else if (files?.Count > 1)
            {
                _batch = new List<StorageFile>(files);
                _preview = new Image { Height = 180, Stretch = Stretch.Uniform };
                _filename = new TextBlock { TextTrimming = TextTrimming.CharacterEllipsis };
                _strip = new StackPanel { Orientation = Orientation.Horizontal };
                content.Children.Add(_preview);
                content.Children.Add(_filename);
                content.Children.Add(new ScrollViewer { Content = _strip, HorizontalScrollMode = ScrollMode.Enabled,
                    HorizontalScrollBarVisibility = ScrollBarVisibility.Auto, VerticalScrollMode = ScrollMode.Disabled });
                foreach (var item in files)
                {
                    var image = new Image { Width = 68, Height = 68, Stretch = Stretch.UniformToFill };
                    var tile = new Button { Content = image, Padding = new Thickness(2), Margin = new Thickness(2), Tag = item };
                    tile.Click += (_, __) => SelectFile(item);
                    _strip.Children.Add(tile);
                }
                var remove = new Button { Content = Strings.Resources.Delete };
                remove.Click += (_, __) => { if (_batch.Count > 1) RemoveFile(_file); else Hide(); };
                content.Children.Add(remove);
                Opened += async (_, __) =>
                {
                    SelectFile(_file);
                    foreach (var tile in new List<UIElement>(_strip.Children))
                    {
                        if (_closed) break;
                        var button = (Button)tile;
                        await LoadTileAsync((StorageFile)button.Tag, (Image)button.Content, 96);
                    }
                };
                Closed += (_, __) => _closed = true;
            }
            else if (!video)
            {
                var preview = _preview = new Image { Width = 126, Height = 224, Stretch = Stretch.UniformToFill };
                content.Children.Add(preview);
                Opened += async (sender, args) => await LoadPreviewAsync(preview);
            }
            else
            {
                content.Children.Add(new TextBlock { Text = file.Name, TextTrimming = TextTrimming.CharacterEllipsis });
            }

            _caption = new TextBox
            {
                Header = Text("StoryCaption"),
                MaxLength = captionLimit,
                AcceptsReturn = true,
                TextWrapping = TextWrapping.Wrap,
                MinHeight = 64,
                MaxHeight = 112,
                Margin = new Thickness(0, 8, 0, 0)
            };
            _privacy = new ComboBox
            {
                Header = Text("StoryAudience"),
                HorizontalAlignment = HorizontalAlignment.Stretch,
                Margin = new Thickness(0, 8, 0, 0)
            };
            _privacy.Items.Add(Text("StoryContacts"));
            _privacy.Items.Add(Text("StoryCloseFriends"));
            _privacy.Items.Add(Text("StoryEveryone"));
            _privacy.SelectedIndex = 0;
            _keepOnProfile = new CheckBox { Content = Text("StoryKeepOnProfile") };
            _status = new TextBlock { TextWrapping = TextWrapping.Wrap };
            if (_storyText == null)
            {
                content.Children.Add(_caption);
            }
            if (!video && _batch == null)
            {
                var music = new Button { Content = Text("StoryAddMusic"), Margin = new Thickness(0, 8, 0, 0) };
                music.Click += async (_, __) => await PickMusicAsync(music);
                content.Children.Add(music);
            }
            content.Children.Add(_privacy);
            if (premium)
            {
                _activePeriod = new ComboBox
                {
                    Header = Text("StoryActivePeriod"),
                    HorizontalAlignment = HorizontalAlignment.Stretch,
                    Margin = new Thickness(0, 8, 0, 0)
                };
                foreach (var hours in ActiveHours)
                {
                    _activePeriod.Items.Add(Locale.FormatTtl(hours * 3600, true));
                }
                _activePeriod.SelectedIndex = 2;
                content.Children.Add(_activePeriod);
            }
            content.Children.Add(_keepOnProfile);
            content.Children.Add(_status);
            var scroll = new ScrollViewer { Content = content, HorizontalContentAlignment = HorizontalAlignment.Stretch,
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
            Content = scroll;
            if (!ApiInfo.IsFullExperience)
            {
                var pane = Windows.UI.ViewManagement.InputPane.GetForCurrentView();
                var view = Windows.UI.ViewManagement.ApplicationView.GetForCurrentView();
                var editor = _storyText ?? _caption;
                Action<double> resize = keyboardTop =>
                {
                    var bounds = view.VisibleBounds;
                    scroll.MaxHeight = Math.Max(84, Math.Min(bounds.Bottom, keyboardTop) - bounds.Top - 144);
                    if (_preview != null) _preview.Height = scroll.MaxHeight < 320 ? 80 : 180;
                    if (editor.FocusState != FocusState.Unfocused)
                        _ = Dispatcher.RunAsync(Windows.UI.Core.CoreDispatcherPriority.Low, () =>
                        {
                            scroll.UpdateLayout();
                            var y = editor.TransformToVisual(content).TransformPoint(new Windows.Foundation.Point()).Y;
                            scroll.ChangeView(null, Math.Max(0, y - 4), null, true);
                        });
                };
                Windows.Foundation.TypedEventHandler<Windows.UI.ViewManagement.InputPane, Windows.UI.ViewManagement.InputPaneVisibilityEventArgs> showing =
                    (sender, args) => resize(args.OccludedRect.Y);
                Windows.Foundation.TypedEventHandler<Windows.UI.ViewManagement.InputPane, Windows.UI.ViewManagement.InputPaneVisibilityEventArgs> hiding =
                    (sender, args) => resize(double.MaxValue);
                Loaded += (sender, args) => { pane.Showing += showing; pane.Hiding += hiding; resize(double.MaxValue); };
                Unloaded += (sender, args) => { pane.Showing -= showing; pane.Hiding -= hiding; };
            }
            PrimaryButtonClick += OnPublish;
            Closing += (sender, args) => args.Cancel = _posting;
        }

        internal static string Text(string key) => LocaleService.Current.GetString("Additional." + key);

        private async Task LoadTileAsync(StorageFile file, Image image, uint size)
        {
            var version = _previewVersion;
            try
            {
                using (var thumb = await file.GetThumbnailAsync(Windows.Storage.FileProperties.ThumbnailMode.SingleItem, size))
                {
                    var bitmap = new BitmapImage { DecodePixelWidth = (int)size };
                    if (thumb != null) await bitmap.SetSourceAsync(thumb);
                    else if (!string.Equals(file.FileType, ".mp4", StringComparison.OrdinalIgnoreCase))
                        using (var source = await file.OpenReadAsync()) await bitmap.SetSourceAsync(source);
                    if (!_closed && (image != _preview || version == _previewVersion)) image.Source = bitmap;
                }
            }
            catch (Exception ex) { Logs.PushDiagnostics.WriteException("stories.preview", ex); }
        }

        private void SelectFile(StorageFile file)
        {
            _captions[_file] = _caption.Text;
            _file = file;
            _video = string.Equals(file.FileType, ".mp4", StringComparison.OrdinalIgnoreCase);
            _caption.Text = _captions.TryGetValue(file, out var caption) ? caption : string.Empty;
            _filename.Text = $"{_batch.IndexOf(file) + 1}/{_batch.Count}  {file.Name}";
            foreach (Button tile in _strip.Children) tile.Opacity = ReferenceEquals(tile.Tag, file) ? 1 : 0.6;
            ++_previewVersion;
            _preview.Source = null;
            _ = LoadTileAsync(file, _preview, 384);
        }

        private void RemoveFile(StorageFile file)
        {
            var index = _batch.IndexOf(file);
            _batch.RemoveAt(index);
            _strip.Children.RemoveAt(index);
            SelectFile(_batch[Math.Min(index, _batch.Count - 1)]);
        }

        private async Task LoadPreviewAsync(Image preview)
        {
            try
            {
                using (var stream = await _file.OpenReadAsync())
                {
                    var bitmap = new BitmapImage { DecodePixelHeight = 384 };
                    await bitmap.SetSourceAsync(stream);
                    preview.Source = bitmap;
                }
            }
            catch (Exception ex)
            {
                Logs.PushDiagnostics.WriteException("stories.preview", ex);
                _status.Text = Strings.Resources.ErrorOccurred;
            }
        }

        private async void OnPublish(ContentDialog sender, ContentDialogButtonClickEventArgs args)
        {
            var deferral = args.GetDeferral();
            _posting = true;
            args.Cancel = true;
            IsPrimaryButtonEnabled = false;
            _status.Text = Strings.Resources.Loading;
            try
            {
                ((ScrollViewer)Content).IsEnabled = false;
                while (args.Cancel)
                {
                    if (_batch != null && _file != _batch[0]) SelectFile(_batch[0]);
                    var media = await PrepareMediaAsync();
                    if (media == null)
                    {
                        _status.Text = Text("StoryVideoFormat");
                        return;
                    }
    
                    StoryPrivacySettings privacy;
                    switch (_privacy.SelectedIndex)
                    {
                        case 1: privacy = new StoryPrivacySettingsCloseFriends(); break;
                        case 2: privacy = new StoryPrivacySettingsEveryone(Array.Empty<long>()); break;
                        default: privacy = new StoryPrivacySettingsContacts(Array.Empty<long>()); break;
                    }
                    var caption = _storyText == null ? _caption.Text.Trim() : string.Empty;
                    if (_storyText != null && Uri.TryCreate(_storyText.Text.Trim(), UriKind.Absolute, out var link) &&
                        (link.Scheme == "https" || link.Scheme == "http"))
                    {
                        caption = link.AbsoluteUri;
                    }
                    var entities = _service.Execute(new GetTextEntities(caption)) as TextEntities;
    
                    var response = await _service.SendAsync(new PostStory
                    {
                        ChatId = _chatId,
                        Content = media,
                        Caption = new FormattedText(caption, entities?.Entities ?? Array.Empty<TextEntity>()),
                        PrivacySettings = privacy,
                        AlbumIds = Array.Empty<int>(),
                        ActivePeriod = _activePeriod == null ? 86400 : ActiveHours[_activePeriod.SelectedIndex] * 3600,
                        IsPostedToChatPage = _keepOnProfile.IsChecked == true
                    });
                    if (response is Story)
                    {
                        if (_batch == null || _batch.Count == 1) args.Cancel = false;
                        else RemoveFile(_file);
                    }
                    else
                    {
                        var explanation = (response as Error)?.Message;
                        _status.Text = string.IsNullOrEmpty(explanation) ? Strings.Resources.ErrorOccurred : explanation;
                        return;
                    }
                }
            }
            catch (Exception ex)
            {
                Logs.PushDiagnostics.WriteException("stories.publish", ex);
                _status.Text = _music == null ? Strings.Resources.ErrorOccurred : Text("StoryMusicEncodingFailed");
            }
            finally
            {
                ((ScrollViewer)Content).IsEnabled = true;
                _posting = false;
                IsPrimaryButtonEnabled = true;
                deferral.Complete();
            }
        }

        private async Task<InputStoryContent> PrepareMediaAsync()
        {
            if (!_video)
            {
                var photo = _file ?? await RenderTextStoryAsync();
                if (_music != null)
                {
                    var videoFile = await RenderMusicStoryAsync(photo, _music);
                    return await PrepareVideoAsync(videoFile);
                }
                return new InputStoryContentPhoto(await photo.ToGeneratedAsync(ConversionType.StoryPhoto), Array.Empty<int>());
            }
            return await PrepareVideoAsync(_file);
        }

        private static async Task<InputStoryContent> PrepareVideoAsync(StorageFile source)
        {
            var video = await source.Properties.GetVideoPropertiesAsync();
            var file = await source.GetBasicPropertiesAsync();
            var profile = await MediaEncodingProfile.CreateFromFileAsync(source);
            var format = profile.Video;
            if (format == null || format.Width != 720 || format.Height != 1280 ||
                !string.Equals(format.Subtype, "HEVC", StringComparison.OrdinalIgnoreCase) ||
                video.Duration <= TimeSpan.Zero || video.Duration > TimeSpan.FromSeconds(60) ||
                file.Size > 30 * 1024 * 1024)
            {
                return null;
            }

            return new InputStoryContentVideo(await source.ToGeneratedAsync(), Array.Empty<int>(),
                video.Duration.TotalSeconds, 0, profile.Audio == null);
        }

        private async Task PickMusicAsync(Button button)
        {
            if (_posting) return;
            if (_music != null)
            {
                _music = null;
                button.Content = Text("StoryAddMusic");
                return;
            }
            button.IsEnabled = false;
            try
            {
                var picker = new FileOpenPicker { SuggestedStartLocation = PickerLocationId.MusicLibrary };
                foreach (var extension in new[] { ".mp3", ".m4a", ".aac", ".wav" })
                    picker.FileTypeFilter.Add(extension);
                _music = await picker.PickSingleFileAsync();
                if (_music != null) button.Content = Text("StoryRemoveMusic") + ": " + _music.Name;
            }
            catch (Exception error)
            {
                Logs.PushDiagnostics.WriteException("stories.music.pick", error);
                _status.Text = Strings.Resources.ErrorOccurred;
            }
            finally
            {
                button.IsEnabled = true;
            }
        }

        private async Task<StorageFile> RenderTextStoryAsync()
        {
            var target = await ApplicationData.Current.TemporaryFolder.CreateFileAsync("story-text.jpg", CreationCollisionOption.GenerateUniqueName);
            using (var canvas = new CanvasRenderTarget(CanvasDevice.GetSharedDevice(), 720, 1280, 96))
            using (var format = new CanvasTextFormat
            {
                FontFamily = "Segoe UI",
                FontSize = 48,
                HorizontalAlignment = CanvasHorizontalAlignment.Center,
                VerticalAlignment = CanvasVerticalAlignment.Center,
                WordWrapping = CanvasWordWrapping.Wrap
            })
            {
                using (var drawing = canvas.CreateDrawingSession())
                {
                    drawing.Clear(Color.FromArgb(255, 29, 64, 125));
                    drawing.DrawText(_storyText.Text.Trim(), new Rect(64, 96, 592, 1088), Colors.White, format);
                }
                using (var stream = await target.OpenAsync(FileAccessMode.ReadWrite))
                    await canvas.SaveAsync(stream, CanvasBitmapFileFormat.Jpeg, 0.9f);
            }
            return target;
        }

        private static async Task<StorageFile> RenderMusicStoryAsync(StorageFile photo, StorageFile source)
        {
            var track = await BackgroundAudioTrack.CreateFromFileAsync(source);
            var duration = track.OriginalDuration > TimeSpan.FromSeconds(15) ? TimeSpan.FromSeconds(15) : track.OriginalDuration;
            if (duration <= TimeSpan.Zero) throw new InvalidOperationException("The audio file has no duration.");
            track.TrimTimeFromEnd = track.OriginalDuration - duration;
            var composition = new MediaComposition();
            composition.Clips.Add(await MediaClip.CreateFromImageFileAsync(photo, duration));
            composition.BackgroundAudioTracks.Add(track);

            var profile = MediaEncodingProfile.CreateMp4(VideoEncodingQuality.HD720p);
            profile.Video.Subtype = "HEVC";
            profile.Video.Width = 720;
            profile.Video.Height = 1280;
            var target = await ApplicationData.Current.TemporaryFolder.CreateFileAsync("story-music.mp4", CreationCollisionOption.GenerateUniqueName);
            var result = await composition.RenderToFileAsync(target, MediaTrimmingPreference.Precise, profile);
            if (result != TranscodeFailureReason.None)
                throw new InvalidOperationException("Story encoding failed: " + result);
            return target;
        }
    }
}
#endif
