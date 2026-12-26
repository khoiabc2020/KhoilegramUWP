using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using Telegram.Td.Api;
using Khoilegram.Controls;
using Khoilegram.Services;
using Windows.UI.Xaml;
using Windows.UI.Xaml.Controls;

namespace Khoilegram.Views.Popups
{
    public sealed partial class ReactionPickerPopup : ContentPopup
    {
        public ReactionPickerPopup(IList<string> emojis, IList<long> customIds, IProtoService service)
        {
            InitializeComponent();

            Title = Strings.Resources.Emoji1;
            if (Khoilegram.Common.ApiInfo.IsUniversalApiContract5Present)
            {
                CloseButtonText = Strings.Resources.Cancel;
            }
            else
            {
                SecondaryButtonText = Strings.Resources.Cancel;
            }
            FocusPrimaryButton = false;
            var items = new ObservableCollection<EmojiPickerItem>(emojis.Select(emoji => new EmojiPickerItem(emoji)));
            ReactionList.ItemsSource = items;
#if MODERN_TDLIB
            if (customIds.Count > 0)
            {
                var closed = false;
                Closed += (sender, args) => closed = true;
                Opened += async (sender, args) =>
                {
                    Status.Text = Strings.Resources.Loading;
                    Status.Visibility = Visibility.Visible;
                    var result = await service.SendAsync(new GetCustomEmojiStickers { CustomEmojiIds = customIds.ToArray() });
                    if (closed)
                    {
                        return;
                    }

                    var byId = (result as Stickers)?.StickersValue?.Where(sticker => sticker.FullType is StickerFullTypeCustomEmoji)
                        .Select(sticker => new EmojiPickerItem(sticker)).GroupBy(item => item.Id).ToDictionary(group => group.Key, group => group.First());
                    if (byId == null || byId.Count == 0)
                    {
                        Status.Text = Strings.Resources.ErrorOccurred;
                        return;
                    }

                    var custom = customIds.Where(byId.ContainsKey).Select(id => byId[id]).ToArray();
                    foreach (var item in custom)
                    {
                        items.Add(item);
                    }
                    Status.Visibility = Visibility.Collapsed;
                    foreach (var item in custom)
                    {
                        if (closed)
                        {
                            break;
                        }
                        await item.LoadThumbnailAsync(service);
                    }
                };
            }
#endif
        }

        public event EventHandler<EmojiPickerItem> ReactionSelected;

        private void ReactionList_ItemClick(object sender, ItemClickEventArgs e)
        {
            if (e.ClickedItem is EmojiPickerItem emoji)
            {
                ReactionSelected?.Invoke(this, emoji);
                Hide(ContentDialogResult.None);
            }
        }
    }
}
