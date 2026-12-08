using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Globalization;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using Telegram.Td.Api;
using Khoilegram.Common;
using Khoilegram.Controls;
using Khoilegram.Converters;
using Khoilegram.Services;
using Windows.UI.Xaml;
using Windows.UI.Xaml.Controls;
using Windows.UI.Xaml.Media;

namespace Khoilegram.Views.Popups
{
    public sealed partial class AccountActivityPopup : ContentPopup
    {
        public ObservableCollection<AccountActivityRow> Rows { get; } = new ObservableCollection<AccountActivityRow>();

#if MODERN_TDLIB
        private readonly IProtoService _service;
        private readonly MessageSender _owner;
        private readonly bool _showGifts;
        private readonly HashSet<string> _offsets = new HashSet<string>(StringComparer.Ordinal) { string.Empty };
        private string _offset = string.Empty;
        private bool _busy;
        private bool _closed;

        internal AccountActivityPopup(IProtoService service, MessageSender owner, bool showGifts)
        {
            InitializeComponent();
            _service = service;
            _owner = owner;
            _showGifts = showGifts;
            Title = Text(showGifts ? "ProfileGifts" : "StarsHistory");
            PrimaryButtonText = Strings.Resources.OK;
        }
#endif

        private static string Text(string key) => LocaleService.Current.GetString("Additional." + key);

        private async void Popup_Opened(ContentDialog sender, ContentDialogOpenedEventArgs args)
        {
#if MODERN_TDLIB
            await LoadAsync();
#else
            await Task.CompletedTask;
#endif
        }

        private void Popup_Closed(ContentDialog sender, ContentDialogClosedEventArgs args)
        {
#if MODERN_TDLIB
            _closed = true;
#endif
        }

        private async void More_Click(object sender, RoutedEventArgs e)
        {
#if MODERN_TDLIB
            await LoadAsync();
#else
            await Task.CompletedTask;
#endif
        }

#if MODERN_TDLIB
        private async Task LoadAsync()
        {
            if (_busy || _closed || _offset == null)
            {
                return;
            }

            _busy = true;
            More.Visibility = Visibility.Collapsed;
            Status.Text = Strings.Resources.Loading;
            Function request = _showGifts ? (Function)new GetReceivedGifts
            {
                OwnerId = _owner, BusinessConnectionId = string.Empty, Offset = _offset, Limit = 16, ExcludeUnsaved = true
            } : new GetStarTransactions
            {
                OwnerId = _owner, SubscriptionId = string.Empty, Offset = _offset, Limit = 30
            };
            var response = await _service.SendAsync(request);
            if (_closed)
            {
                return;
            }

            var thumbnails = new List<AccountActivityRow>();
            if (response is StarTransactions stars)
            {
                Summary.Text = string.Format(CultureInfo.CurrentCulture, Text("PremiumStarsBalance"), ToStars(stars.StarAmount));
                Summary.Visibility = Visibility.Visible;
                foreach (var transaction in stars.Transactions)
                {
                    var typeName = transaction.Type?.GetType().Name ?? "";
                    var suffix = typeName.StartsWith("StarTransactionType", StringComparison.Ordinal) ? typeName.Substring(19) : string.Empty;
                    var title = string.IsNullOrEmpty(suffix) || suffix == "Unsupported" ? Text("StarsTransaction")
                        : Regex.Replace(suffix, "(?<=[a-z])(?=[A-Z])", " ");
                    var date = BindConvert.Current.DateExtended(transaction.Date);
                    var amount = ToStars(transaction.StarAmount).ToString("+0.#########;-0.#########;0", CultureInfo.CurrentCulture);
                    var detail = transaction.IsRefund ? Text("StarsRefund") + " · " + date : date;
                    Rows.Add(new AccountActivityRow(title + "  " + amount, detail));
                }
                FinishPage(stars.NextOffset);
            }
            else if (response is ReceivedGifts gifts)
            {
                foreach (var received in gifts.Gifts)
                {
                    var upgraded = (received.Gift as SentGiftUpgraded)?.Gift;
                    var sticker = upgraded?.Model?.Sticker ?? (received.Gift as SentGiftRegular)?.Gift?.Sticker;
                    var title = upgraded == null ? Text("ProfileGift") : $"{upgraded.Title} #{upgraded.Number}";
                    var date = BindConvert.Current.DateExtended(received.Date);
                    var caption = received.Text?.Text;
                    var row = new AccountActivityRow(title, string.IsNullOrEmpty(caption) ? date : date + "\n" + caption, sticker?.Thumbnail?.File);
                    Rows.Add(row);
                    if (row.File != null)
                    {
                        thumbnails.Add(row);
                    }
                }
                FinishPage(gifts.NextOffset);
            }
            else
            {
                Status.Text = Strings.Resources.ErrorOccurred;
                More.Content = Strings.Resources.Retry;
                More.Visibility = Visibility.Visible;
            }
            _busy = false;

            foreach (var row in thumbnails)
            {
                if (_closed)
                {
                    break;
                }
                var file = row.File;
                if (!file.Local.IsDownloadingCompleted && file.Local.CanBeDownloaded)
                {
                    file = await _service.SendAsync(new DownloadFile(file.Id, 1, 0, 0, true)) as File;
                }
                if (!_closed && file?.Local.IsDownloadingCompleted == true)
                {
                    row.SetThumbnail(PlaceholderHelper.GetWebPFrame(file.Local.Path));
                }
            }
        }

        private void FinishPage(string nextOffset)
        {
            _offset = !string.IsNullOrEmpty(nextOffset) && _offsets.Add(nextOffset) ? nextOffset : null;
            Status.Text = Rows.Count == 0 && _offset == null ? Text(_showGifts ? "ProfileNoGifts" : "StarsNoTransactions") : string.Empty;
            More.Content = Text("AccountLoadMore");
            More.Visibility = _offset != null ? Visibility.Visible : Visibility.Collapsed;
        }

        private static decimal ToStars(StarAmount amount) => amount == null ? 0 : amount.StarCount + amount.NanostarCount / 1000000000m;
#endif
    }

    public sealed class AccountActivityRow : INotifyPropertyChanged
    {
        internal AccountActivityRow(string title, string detail, File file = null)
        {
            Title = title;
            Detail = detail;
            File = file;
        }

        public string Title { get; }
        public string Detail { get; }
        internal File File { get; }
        public ImageSource Thumbnail { get; private set; }

        internal void SetThumbnail(ImageSource image)
        {
            Thumbnail = image;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Thumbnail)));
        }

        public event PropertyChangedEventHandler PropertyChanged;
    }
}
