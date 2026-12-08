using System.ComponentModel;
using System.Threading.Tasks;
using Telegram.Td.Api;
using Khoilegram.Common;
using Khoilegram.Services;
using Windows.UI.Xaml.Media;

namespace Khoilegram.Controls
{
    public sealed class EmojiPickerItem : INotifyPropertyChanged
    {
        public long Id { get; }
        public string Label { get; }
        public ImageSource Thumbnail { get; private set; }

        internal EmojiPickerItem(string label)
        {
            Label = label;
        }

#if MODERN_TDLIB
        private readonly File _file;

        internal EmojiPickerItem(Sticker sticker)
        {
            Id = ((StickerFullTypeCustomEmoji)sticker.FullType).CustomEmojiId;
            Label = string.IsNullOrEmpty(sticker.Emoji) ? "✦" : sticker.Emoji;
            _file = sticker.Thumbnail?.File;
        }

        internal async Task LoadThumbnailAsync(IProtoService service)
        {
            if (_file == null)
            {
                return;
            }

            var file = _file;
            if (!file.Local.IsDownloadingCompleted && file.Local.CanBeDownloaded)
            {
                file = await service.SendAsync(new DownloadFile(file.Id, 1, 0, 0, true)) as File;
            }

            if (file?.Local.IsDownloadingCompleted == true)
            {
                Thumbnail = PlaceholderHelper.GetWebPFrame(file.Local.Path);
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Thumbnail)));
            }
        }
#endif

        public event PropertyChangedEventHandler PropertyChanged;
    }
}
