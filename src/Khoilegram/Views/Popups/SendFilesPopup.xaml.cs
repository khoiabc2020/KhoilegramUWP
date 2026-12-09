using System;
using System.Collections;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using Telegram.Td.Api;
using Khoilegram.Collections;
using Khoilegram.Common;
using Khoilegram.Controls;
using Khoilegram.Controls.Chats;
using Khoilegram.Converters;
using Khoilegram.Entities;
using Khoilegram.ViewModels;
using Windows.ApplicationModel.DataTransfer;
using Windows.Foundation;
using Windows.Foundation.Metadata;
using Windows.Graphics.Imaging;
using Windows.Storage;
using Windows.UI.Core;
using Windows.UI.Text;
using Windows.UI.ViewManagement;
using Windows.UI.Xaml;
using Windows.UI.Xaml.Controls;
using Windows.UI.Xaml.Controls.Primitives;
using Windows.UI.Xaml.Documents;
using Windows.UI.Xaml.Input;

namespace Khoilegram.Views.Popups
{
    public sealed partial class SendFilesPopup : ContentPopup, IViewWithAutocomplete, INotifyPropertyChanged
    {
        public DialogViewModel ViewModel { get; set; }
        public MvxObservableCollection<StorageMedia> Items { get; private set; }

        private ICollection _autocomplete;
        public ICollection Autocomplete
        {
            get
            {
                return _autocomplete;
            }
            set
            {
                if (_autocomplete != value)
                {
                    _autocomplete = value;
                    PropertyChanged?.Invoke(this, new PropertyChangedEventArgs("Autocomplete"));
                }
            }
        }

        public bool IsMediaOnly => Items.All(x => x is StoragePhoto || x is StorageVideo);
        public bool IsAlbumAvailable => IsMediaSelected && Items.Count > 1 && Items.Count <= 10 && Items.All(x => (x is StoragePhoto || x is StorageVideo) && x.Ttl == 0);
        public bool IsTtlAvailable { get; }

        private bool _isMediaSelected;
        public bool IsMediaSelected
        {
            get { return _isMediaSelected; }
            set
            {
                if (_isMediaSelected != value)
                {
                    _isMediaSelected = value;
                    PropertyChanged?.Invoke(this, new PropertyChangedEventArgs("IsMediaSelected"));
                }
            }
        }

        private bool _isFilesSelected;
        public bool IsFilesSelected
        {
            get { return _isFilesSelected; }
            set
            {
                if (_isFilesSelected != value)
                {
                    _isFilesSelected = value;
                    PropertyChanged?.Invoke(this, new PropertyChangedEventArgs("IsFilesSelected"));
                }
            }
        }

        private bool _wasAlbum;

        private bool _isAlbum;
        public bool IsAlbum
        {
            get { return _isAlbum; }
            set
            {
                if (_isAlbum != value)
                {
                    _isAlbum = IsMediaOnly ? value : false;
                    PropertyChanged?.Invoke(this, new PropertyChangedEventArgs("IsAlbum"));
                }
            }
        }

        private FormattedText _sentCaption;
        private bool _captionAccepted;

        public FormattedText Caption
        {
            get => _captionAccepted ? _sentCaption : CaptionInput.GetFormattedText();
            set
            {
                CaptionInput.SetText(value);
            }
        }

        public event PropertyChangedEventHandler PropertyChanged;

        public bool CanSchedule { get; set; }
        public bool IsSavedMessages { get; set; }

        public bool? Schedule { get; private set; }
        public bool? Silent { get; private set; }

        public SendFilesPopup(IEnumerable<StorageMedia> items, bool media, bool ttl, bool schedule, bool savedMessages)
        {
            InitializeComponent();

            IsTtlAvailable = ttl;
            IsSavedMessages = savedMessages;
            CanSchedule = schedule;

            Items = new MvxObservableCollection<StorageMedia>(items);
            Items.CollectionChanged += OnCollectionChanged;
            IsMediaSelected = media && IsMediaOnly;
            IsFilesSelected = !IsMediaSelected;
            IsAlbum = media;

            _wasAlbum = media;

            UpdateView();
            UpdatePanel();
        }

        private void OnCollectionChanged(object sender, System.Collections.Specialized.NotifyCollectionChangedEventArgs e)
        {
            if (Items.Count > 0)
            {
                UpdateView();
                UpdatePanel();
            }
            else
            {
                Hide();
            }
        }

        private void Send_Click(object sender, RoutedEventArgs e)
        {
            Accept();
        }

        private void Cancel_Click(object sender, RoutedEventArgs e)
        {
            SetResult(ContentDialogResult.Secondary);
            Hide();
        }

        private void Autocomplete_ItemClick(object sender, ItemClickEventArgs e)
        {
            var chat = ViewModel.Chat;
            if (chat == null)
            {
                return;
            }

            CaptionInput.Document.GetText(TextGetOptions.None, out string hidden);
            CaptionInput.Document.GetText(TextGetOptions.NoHidden, out string text);

            if (e.ClickedItem is User user && ChatTextBox.SearchByUsername(text.Substring(0, Math.Min(CaptionInput.Document.Selection.EndPosition, text.Length)), out string username, out int index))
            {
                var insert = string.Empty;
                var adjust = 0;

                if (string.IsNullOrEmpty(user.GetUsername()))
                {
                    insert = string.IsNullOrEmpty(user.FirstName) ? user.LastName : user.FirstName;
                    adjust = 1;
                }
                else
                {
                    insert = user.GetUsername();
                }

                var range = CaptionInput.Document.GetRange(CaptionInput.Document.Selection.StartPosition - username.Length - adjust, CaptionInput.Document.Selection.StartPosition);
                range.SetText(TextSetOptions.None, insert);

                if (string.IsNullOrEmpty(user.GetUsername()))
                {
                    range.Link = $"\"tg-user://{user.Id}\"";
                }

                CaptionInput.Document.GetRange(range.EndPosition, range.EndPosition).SetText(TextSetOptions.None, " ");
                CaptionInput.Document.Selection.StartPosition = range.EndPosition + 1;
            }
            else if (e.ClickedItem is EmojiData emoji && ChatTextBox.SearchByEmoji(text.Substring(0, Math.Min(CaptionInput.Document.Selection.EndPosition, text.Length)), out string replacement))
            {
                var insert = $"{emoji.Value} ";
                var start = CaptionInput.Document.Selection.StartPosition - 1 - replacement.Length + insert.Length;
                var range = CaptionInput.Document.GetRange(CaptionInput.Document.Selection.StartPosition - 1 - replacement.Length, CaptionInput.Document.Selection.StartPosition);
                range.SetText(TextSetOptions.None, insert);

                //TextField.Document.GetRange(start, start).SetText(TextSetOptions.None, " ");
                //TextField.Document.Selection.StartPosition = start + 1;
                CaptionInput.Document.Selection.StartPosition = start;
            }

            Autocomplete = null;
        }

        private void Autocomplete_ContainerContentChanging(ListViewBase sender, ContainerContentChangingEventArgs args)
        {
            if (args.InRecycleQueue)
            {
                return;
            }

            var content = args.ItemContainer.ContentTemplateRoot as Grid;

            if (args.Item is User user)
            {
                var photo = content.Children[0] as ProfilePicture;
                var title = content.Children[1] as TextBlock;

                var name = title.Inlines[0] as Run;
                var username = title.Inlines[1] as Run;

                name.Text = user.GetFullName();
                username.Text = string.IsNullOrEmpty(user.GetUsername()) ? string.Empty : $" @{user.GetUsername()}";

                photo.Source = PlaceholderHelper.GetUser(ViewModel.ProtoService, user, 36);
            }
        }

        private async void OnContainerContentChanging(ListViewBase sender, ContainerContentChangingEventArgs args)
        {
            if (args.InRecycleQueue)
            {
                return;
            }

            var storage = args.Item as StorageMedia;
            if (storage == null)
            {
                return;
            }

            var root = args.ItemContainer.ContentTemplateRoot as Grid;
            if (root == null)
            {
                return;
            }

            var glyph = root.FindName("Glyph") as TextBlock;
            glyph.Text = storage is StoragePhoto
                ? "\uEB9F"
                : storage is StorageVideo
                ? "\uE768"
                : "\uE160";

            var title = root.FindName("Title") as TextBlock;
            var subtitle = root.FindName("Subtitle") as TextBlock;

            if (title == null || subtitle == null)
            {
                return;
            }

            var props = await storage.File.GetBasicPropertiesAsync();

            title.Text = storage.File.Name;
            subtitle.Text = FileSizeConverter.Convert((int)props.Size);
        }

        //private void Grid_DataContextChanged(FrameworkElement sender, DataContextChangedEventArgs args)
        //{
        //var storage = args.NewValue as StorageMedia;
        //if (storage == null)
        //{
        //    return;
        //}

        //var root = sender.Parent as Grid;
        //if (root == null)
        //{
        //    return;
        //}

        //var overlay = root.FindName("Overlay") as Border;

        //var mute = root.FindName("Mute") as ToggleButton;
        //var crop = root.FindName("Crop") as ToggleButton;
        //var ttl = root.FindName("Ttl") as ToggleButton;

        //overlay.Visibility = storage is StorageVideo || storage.Ttl > 0 ? Visibility.Visible : Visibility.Collapsed;

        //if (storage is StorageVideo video)
        //{
        //    mute.IsChecked = video.IsMuted;
        //    mute.Visibility = Visibility.Visible;
        //}
        //else
        //{
        //    mute.Visibility = Visibility.Collapsed;
        //}

        //crop.Visibility = storage is StoragePhoto ? Visibility.Visible : Visibility.Collapsed;
        //ttl.Visibility = IsTtlAvailable ? Visibility.Visible : Visibility.Collapsed;
        //}

        public void Accept()
        {
            if (ApiInfo.IsFullExperience && CaptionInput.HandwritingView.IsOpen)
            {
                RoutedEventHandler handler = null;
                handler = (s, args) =>
                {
                    CaptionInput.HandwritingView.Unloaded -= handler;

                    CompleteSend();
                };

                CaptionInput.HandwritingView.Unloaded += handler;
                CaptionInput.HandwritingView.TryClose();
            }
            else
            {
                CompleteSend();
            }
        }

        private void CompleteSend()
        {
            if (_captionAccepted || Items.Count == 0)
            {
                return;
            }

            var caption = CaptionInput.GetFormattedText();
            if (!UpdateCaptionLimit(caption?.Text ?? string.Empty))
            {
                Schedule = null;
                Silent = null;
                CaptionInput.Focus(FocusState.Programmatic);
                return;
            }

            _sentCaption = caption;
            _captionAccepted = true;
            SetResult(ContentDialogResult.Primary);
            Hide();
        }

        private async void OnPaste(object sender, TextControlPasteEventArgs e)
        {
            var content = Clipboard.GetContent();
            if (content.AvailableFormats.Contains(StandardDataFormats.Text))
            {
                e.Handled = false;
            }
            else
            {
                e.Handled = true;
                await HandlePackageAsync(content);
            }
        }

        private async void OnPasteMobile(object sender, EventArgs e)
        {
            var content = Clipboard.GetContent();
            if (!content.AvailableFormats.Contains(StandardDataFormats.Text))
            {
                await HandlePackageAsync(content);
            }
        }

        private void ListView_DragEnter(object sender, DragEventArgs e)
        {
            e.Handled = true;
            e.AcceptedOperation = DataPackageOperation.Copy;
        }

        private async void ListView_Drop(object sender, DragEventArgs e)
        {
            await HandlePackageAsync(e.DataView);
        }

        public async Task HandlePackageAsync(DataPackageView package)
        {
            try
            {
                if (package.AvailableFormats.Contains(StandardDataFormats.Bitmap))
                {
                    var bitmap = await package.GetBitmapAsync();

                    var fileName = string.Format("image_{0:yyyy}-{0:MM}-{0:dd}_{0:HH}-{0:mm}-{0:ss}.png", DateTime.Now);
                    var cache = await ApplicationData.Current.TemporaryFolder.CreateFileAsync(fileName, CreationCollisionOption.GenerateUniqueName);

                    using (var stream = await bitmap.OpenReadAsync())
                    {
                        var result = await ImageHelper.TranscodeAsync(stream, cache, BitmapEncoder.PngEncoderId);
                        var photo = await StoragePhoto.CreateAsync(result);
                        if (photo == null)
                        {
                            return;
                        }

                        Items.Add(photo);

                        UpdateView();
                        UpdatePanel();
                    }
                }
                else if (package.AvailableFormats.Contains(StandardDataFormats.StorageItems))
                {
                    var items = await package.GetStorageItemsAsync();
                    var results = await StorageMedia.CreateAsync(items);

                    foreach (var item in results)
                    {
                        Items.Add(item);
                    }

                    UpdateView();
                    UpdatePanel();
                }
            }
            catch { }
        }

        private int _itemsState = -1;
        private int _panelState = -1;

        private void UpdateView()
        {
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs("IsMediaOnly"));
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs("IsAlbumAvailable"));

            if (IsMediaSelected && !IsMediaOnly)
            {
                IsMediaSelected = false;
                IsFilesSelected = true;
            }

            var state = IsMediaSelected ? 1 : 0;
            if (state != _itemsState)
            {
                List.ItemTemplate = Resources[state == 1 ? "MediaItemTemplate" : "FileItemTemplate"] as DataTemplate;
            }

            _itemsState = state;
        }

        private void UpdatePanel()
        {
            if (IsAlbum && !IsAlbumAvailable)
            {
                IsAlbum = false;
            }
            else if (_wasAlbum && IsAlbumAvailable)
            {
                IsAlbum = true;
            }

            var state = IsAlbum && IsAlbumAvailable && IsMediaSelected ? 1 : 0;
            if (state != _panelState)
            {
                if (state == 1)
                {
                    FindName(nameof(Album));
                    Album.Visibility = Visibility.Visible;
                    List.Visibility = Visibility.Collapsed;
                }
                else
                {
                    if (Album != null)
                    {
                        Album.Visibility = Visibility.Collapsed;
                    }

                    List.Visibility = Visibility.Visible;
                }
            }

            _panelState = state;

            if (Album?.ItemsPanelRoot is SendFilesAlbumPanel panel && IsAlbum)
            {
                var layout = new List<Size>();

                foreach (var item in Items)
                {
                    layout.Add(new Size(item.Width, item.Height));
                }

                panel.Sizes = layout;
                panel.Invalidate();
            }
        }

        private void PivotRadioButton_Click(object sender, RoutedEventArgs e)
        {
            UpdateView();
            UpdatePanel();
        }

        private void Album_Click(object sender, RoutedEventArgs e)
        {
            _wasAlbum = !IsAlbum;
            IsAlbum = _wasAlbum;

            UpdateView();
            UpdatePanel();
        }

        private void SendFilesAlbumPanel_Loading(FrameworkElement sender, object args)
        {
            UpdatePanel();
        }
        /*
        private void Ttl_Click(object sender, RoutedEventArgs e)
        {
            var button = sender as ToggleButton;
            var media = button.Tag as StorageMedia;

            var slider = new Slider();
            slider.IsThumbToolTipEnabled = false;
            slider.Header = MessageTtlConverter.Convert(MessageTtlConverter.ConvertSeconds(media.Ttl));
            slider.Minimum = 0;
            slider.Maximum = 28;
            slider.StepFrequency = 1;
            slider.SmallChange = 1;
            slider.LargeChange = 1;
            slider.Value = MessageTtlConverter.ConvertSeconds(media.Ttl);
            slider.ValueChanged += (s, args) =>
            {
                var index = (int)args.NewValue;
                var label = MessageTtlConverter.Convert(index);

                slider.Header = label;
                media.Ttl = MessageTtlConverter.ConvertBack(index);
            };

            var text = new TextBlock();
            text.Style = App.Current.Resources["InfoCaptionTextBlockStyle"] as Style;
            text.TextWrapping = TextWrapping.Wrap;
            text.Text = media is StoragePhoto
                ? Strings.Resources.MessageLifetimePhoto
                : Strings.Resources.MessageLifetimeVideo;

            var stack = new StackPanel();
            stack.Width = 260;
            stack.Children.Add(slider);
            stack.Children.Add(text);

            var flyout = new Flyout();
            flyout.Content = stack;

            if (ApiInfo.CanUseNewFlyoutPlacementMode)
            {
                flyout.ShowAt(button.Parent as UIElement, new FlyoutShowOptions { Placement = FlyoutPlacementMode.TopEdgeAlignedRight });
            }
            else
            {
                flyout.ShowAt(button.Parent as FrameworkElement);
            }
        }

        private void Mute_Click(object sender, RoutedEventArgs e)
        {
            var button = sender as ToggleButton;
            if (button.Tag is StorageVideo video)
            {
                button.IsChecked = !button.IsChecked == true;
                video.IsMuted = button.IsChecked == true;
            }
        }

        private async void Crop_Click(object sender, RoutedEventArgs e)
        {
            var button = sender as ToggleButton;
            if (button.Tag is StorageMedia media)
            {
                var dialog = new EditMediaPopup(media);

                var confirm = await dialog.ShowAsync();
                if (confirm == ContentDialogResult.Primary)
                {
                    media.Refresh();
                }
            }
        }
        */

        // Used to verify the current media edit state
        public EditMediaPopup Popup
        {
            get; private set;
        }

        private async void Preview_TappedAsync(object sender, TappedRoutedEventArgs e)
        {
            var fe = sender as FrameworkElement;
            if (fe.Tag is StorageMedia media)
            {
                var editingCaption = Items.FirstOrDefault() == media;
                var originalCaption = media.Caption;
                if (editingCaption)
                    media.Caption = Caption;
                Popup = new EditMediaPopup(media, ttl: IsTtlAvailable);

                var confirm = await Popup.ShowAsync();
                if (confirm == ContentDialogResult.Primary)
                {
                    media.Refresh();
                    if (editingCaption)
                        CaptionInput.SetText(media.Caption);
                    if (fe.FindName("OverlayTtl") is FrameworkElement overlayTtl)
                        overlayTtl.Visibility = media.IsSecret ? Visibility.Visible : Visibility.Collapsed;
                    if (fe.FindName("Glyph") is TextBlock glyph)
                        glyph.Visibility = media.IsAnimation ? Visibility.Collapsed : Visibility.Visible;
                    if (fe.FindName("GlyphTelegram") is FrameworkElement glyphTelegram)
                        glyphTelegram.Visibility = media.IsAnimation ? Visibility.Visible : Visibility.Collapsed;
                }
                if (editingCaption)
                    media.Caption = originalCaption;
                Popup = null;
            }
        }

        private void Remove_Click(object sender, RoutedEventArgs e)
        {
            var button = sender as Button;
            if (button.Tag is StorageMedia media)
            {
                Items.Remove(media);
            }
        }

        private void PrimaryButton_ContextRequested(UIElement sender, ContextRequestedEventArgs args)
        {
            if (!CanSchedule || !SendButton.IsEnabled)
            {
                return;
            }
            var self = IsSavedMessages;

            var flyout = new MenuFlyout();
            flyout.CreateFlyoutItem(new RelayCommand(() => { Silent = true; Accept(); }), Strings.Resources.SendWithoutSound,
                new BitmapIcon { UriSource = new Uri("ms-appx:///Assets/TelegramIos/ActionMute.png") });
            flyout.CreateFlyoutItem(new RelayCommand(() => { Schedule = true; Accept(); }), self ? Strings.Resources.SetReminder : Strings.Resources.ScheduleMessage,
                new BitmapIcon { UriSource = new Uri("ms-appx:///Assets/TelegramIos/ActionSchedule.png") });

            if (ApiInformation.IsEnumNamedValuePresent("Windows.UI.Xaml.Controls.Primitives.FlyoutPlacementMode", "TopEdgeAlignedRight"))
            {
                flyout.ShowAt(sender, new FlyoutShowOptions { Placement = FlyoutPlacementMode.BottomEdgeAlignedLeft });
            }
            else
            {
                flyout.ShowAt(sender as FrameworkElement);
            }
        }

        private void OnLoaded(object sender, RoutedEventArgs e)
        {
            Window.Current.CoreWindow.CharacterReceived += OnCharacterReceived;
            InputPane.GetForCurrentView().Showing += CaptionKeyboardShowing;
            InputPane.GetForCurrentView().Hiding += CaptionKeyboardHiding;
            ApplicationView.GetForCurrentView().VisibleBoundsChanged += CaptionWindowChanged;
            CaptionInput.TextChanged += CaptionInput_TextChanged;
            CaptionInput_TextChanged(CaptionInput, e);
            UpdateCaptionHeight(InputPane.GetForCurrentView().OccludedRect);
        }

        private void OnUnloaded(object sender, RoutedEventArgs e)
        {
            Window.Current.CoreWindow.CharacterReceived -= OnCharacterReceived;
            InputPane.GetForCurrentView().Showing -= CaptionKeyboardShowing;
            InputPane.GetForCurrentView().Hiding -= CaptionKeyboardHiding;
            ApplicationView.GetForCurrentView().VisibleBoundsChanged -= CaptionWindowChanged;
            CaptionInput.TextChanged -= CaptionInput_TextChanged;
        }

        private void CaptionInput_TextChanged(object sender, RoutedEventArgs e)
        {
            CaptionInput.Document.GetText(TextGetOptions.NoHidden, out var text);
            UpdateCaptionLimit(text.TrimEnd('\v', '\r'));
        }

        private bool UpdateCaptionLimit(string text)
        {
            var limit = ViewModel?.CacheService.Options.MessageCaptionLengthMax ?? 0;
            var remaining = CaptionTextBox.GetRemainingCharacters(text, limit);
            var visibility = remaining <= 100 ? Visibility.Visible : Visibility.Collapsed;
            if (visibility == Visibility.Visible)
            {
                CaptionLimitLabel.Text = remaining.ToString();
            }
            if (CaptionLimitLabel.Visibility != visibility)
            {
                CaptionLimitLabel.Visibility = visibility;
                UpdateCaptionHeight(InputPane.GetForCurrentView().OccludedRect);
            }

            SendButton.IsEnabled = remaining >= 0;
            return SendButton.IsEnabled;
        }

        private void CaptionKeyboardShowing(InputPane sender, InputPaneVisibilityEventArgs e)
        {
            UpdateCaptionHeight(e.OccludedRect);
        }

        private void CaptionKeyboardHiding(InputPane sender, InputPaneVisibilityEventArgs e)
        {
            UpdateCaptionHeight(default(Rect));
        }

        private void CaptionWindowChanged(ApplicationView sender, object args)
        {
            UpdateCaptionHeight(InputPane.GetForCurrentView().OccludedRect);
        }

        private void UpdateCaptionHeight(Rect keyboard)
        {
            var height = ApplicationView.GetForCurrentView().VisibleBounds.Height;
            if (keyboard.Height > 0)
            {
                height = Math.Min(height, Math.Max(0, Window.Current.Bounds.Height - keyboard.Height));
            }

            // Reserve the toolbar, action row and margins before giving space to the caption.
            var dialogChrome = ApiInfo.IsFullExperience ? 160 : 62;
            var actionsWithMargins = 64 + (CaptionLimitLabel.Visibility == Visibility.Visible ? 18 : 0);
            var body = Math.Max(actionsWithMargins + 40, Math.Min(460, height - dialogChrome));
            var previewRoom = body >= 230 ? 46 : 0;
            CaptionInput.MaxHeight = Math.Max(40, Math.Min(220, body - actionsWithMargins - previewRoom));
            PreviewRow.MaxHeight = body >= 190 ? 320 : 0;

            if (!ApiInfo.IsFullExperience)
            {
                SendBody.MaxHeight = body;
            }
        }

        private void OnCharacterReceived(CoreWindow sender, CharacterReceivedEventArgs args)
        {
            var character = Encoding.UTF32.GetString(BitConverter.GetBytes(args.KeyCode));
            if (character.Length == 0)
            {
                return;
            }
            else if (character != "\u0016" && character != "\r" && char.IsControl(character[0]))
            {
                return;
            }
            else if (character != "\u0016" && character != "\r" && char.IsWhiteSpace(character[0]))
            {
                return;
            }

            var focused = FocusManager.GetFocusedElement();
            if (focused == null || (focused is TextBox == false && focused is RichEditBox == false))
            {
                if (character == "\u0016" && CaptionInput.Document.Selection.CanPaste(0))
                {
                    CaptionInput.Focus(FocusState.Keyboard);
                    CaptionInput.Document.Selection.Paste(0);
                }
                else if (character == "\r")
                {
                    Accept();
                }
                else
                {
                    CaptionInput.Focus(FocusState.Keyboard);
                    CaptionInput.InsertText(character);
                }

                args.Handled = true;
            }
        }

        private async void Add_ClickAsync(object sender, RoutedEventArgs e)
        {
            var picker = new Windows.Storage.Pickers.FileOpenPicker();
            picker.ViewMode = Windows.Storage.Pickers.PickerViewMode.Thumbnail;

            if (IsFilesSelected)
            {
                picker.SuggestedStartLocation = Windows.Storage.Pickers.PickerLocationId.DocumentsLibrary;
                picker.FileTypeFilter.Add("*");

            } else //if (IsMediaSelected)
            {
                picker.SuggestedStartLocation = Windows.Storage.Pickers.PickerLocationId.PicturesLibrary;
                picker.FileTypeFilter.AddRange(Constants.MediaTypes);
            }

            foreach (var item in await StorageMedia.CreateAsync(await picker.PickMultipleFilesAsync()))
            {
                Items.Add(item);
            }
        }

        private void DeleteFile_Tapped(object sender, TappedRoutedEventArgs e)
        {
            Items.Remove((sender as FrameworkElement).DataContext as StorageMedia);
        }
    }

    public class SendFilesAlbumPanel : Grid
    {
        public const double ITEM_MARGIN = 2;
        public const double MAX_WIDTH = 320 + ITEM_MARGIN;
        public const double MAX_HEIGHT = 420 + ITEM_MARGIN;

        private (Rect[], Size) _positions;
        private ((Rect, MosaicItemPosition)[], Size)? _positionsBase;

        public List<Size> Sizes;

        protected override Size MeasureOverride(Size availableSize)
        {
            var sizes = Sizes;
            if (sizes == null || sizes.Count == 1)
            {
                return base.MeasureOverride(availableSize);
            }

            var positions = GetPositionsForWidth(availableSize.Width);

            for (int i = 0; i < Math.Min(positions.Item1.Length, Children.Count); i++)
            {
                Children[i].Measure(new Size(positions.Item1[i].Width, positions.Item1[i].Height));
            }

            _positions = positions;
            return positions.Item2;
        }

        protected override Size ArrangeOverride(Size finalSize)
        {
            var positions = _positions;
            if (positions.Item1 == null || positions.Item1.Length == 1)
            {
                return base.ArrangeOverride(finalSize);
            }

            for (int i = 0; i < Math.Min(positions.Item1.Length, Children.Count); i++)
            {
                Children[i].Arrange(positions.Item1[i]);
            }

            return positions.Item2;
        }

        public void Invalidate()
        {
            _positionsBase = null;

            InvalidateMeasure();
            InvalidateArrange();
        }

        private (Rect[], Size) GetPositionsForWidth(double w)
        {
            var positions = _positionsBase = _positionsBase ?? MosaicAlbumLayout.chatMessageBubbleMosaicLayout(new Size(MAX_WIDTH, MAX_HEIGHT), Sizes);

            var ratio = w / MAX_WIDTH;
            var rects = new Rect[positions.Value.Item1.Length];

            for (int i = 0; i < rects.Length; i++)
            {
                var rect = positions.Value.Item1[i].Item1;
                rects[i] = new Rect(rect.X * ratio, rect.Y * ratio, rect.Width * ratio, rect.Height * ratio);
            }

            return (rects, new Size(positions.Value.Item2.Width * ratio, positions.Value.Item2.Height * ratio));
        }
    }
    
    public class AttachDestructingMediaToolTipConverter : Windows.UI.Xaml.Data.IValueConverter
    {
        public object Convert(object value, Type targetType, object parameter, string language)
        {
            return System.Convert.ToBoolean(value) ? Strings.Resources.AttachDestructingPhoto : Strings.Resources.AttachDestructingVideo;
        }

        public object ConvertBack(object value, Type targetType, object parameter, string language)
        {
            throw new NotImplementedException();
        }
    }
}
