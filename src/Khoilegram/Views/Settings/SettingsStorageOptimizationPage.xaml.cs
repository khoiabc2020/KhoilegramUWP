using System.Collections.Generic;
using System.Linq;
using Telegram.Td.Api;
using Khoilegram.Common;
using Khoilegram.Controls;
using Khoilegram.Converters;
using Khoilegram.Services;
using Windows.UI.Xaml;
using Windows.UI.Xaml.Controls;
using Windows.UI.Xaml.Media;

namespace Khoilegram.Views.Settings
{
    public sealed partial class SettingsStorageOptimizationPage : ContentPopup
    {
        public SettingsStorageOptimizationPage(IProtoService protoService, StorageStatisticsByChat statistics, StorageChartItem category = null, bool allChats = false)
        {
            InitializeComponent();

            PrimaryButtonText = Strings.Resources.CacheClear;
            SecondaryButtonText = Strings.Resources.Close;

            var chat = protoService.GetChat(statistics.ChatId);

            TitleChat.Text = allChats ? Strings.Resources.ClearMediaCache :
                chat == null ? Strings.Additional.SettingsStorageOtherChats : protoService.GetTitle(chat);
            Subtitle.Text = FileSizeConverter.Convert(statistics.Size, true);

            Photo.Source = chat == null ? null : PlaceholderHelper.GetChat(protoService, chat, (int)Photo.Width);
            Photo.Visibility = chat == null ? Visibility.Collapsed : Visibility.Visible;

            var items = StorageChartItem.GroupByMedia(statistics.ByFileType);
            if (category != null)
            {
                var types = new HashSet<System.Type>(category.Types.Select(type => type.GetType()));
                foreach (var item in items)
                    item.IsVisible = item.Types.Any(type => types.Contains(type.GetType()));
            }
            List.ItemsSource = items;
            Chart.Items = items;

            var size = Chart.Items.Where(x => x.IsVisible).Sum(x => x.Size);
            var readable = FileSizeConverter.Convert(size, true).Split(' ');

            SizeLabel.Text = readable[0];
            UnitLabel.Text = readable.Length > 1 ? readable[1] : string.Empty;
        }

        public IList<FileType> SelectedItems { get; private set; }

        private void OnContainerContentChanging(ListViewBase sender, ContainerContentChangingEventArgs args)
        {
            if (args.InRecycleQueue)
            {
                return;
            }

            var check = args.ItemContainer.ContentTemplateRoot as CheckBox;
            var item = args.Item as StorageChartItem;

            if (item == null)
            {
                return;
            }

            var content = check.Content as StackPanel;

            var title = content.Children[0] as TextBlock;
            var subtitle = content.Children[1] as TextBlock;

            check.Click -= CheckBox_Click;
            check.Click += CheckBox_Click;

            check.Background = new SolidColorBrush(item.Stroke);
            check.IsChecked = item.IsVisible;

            check.Tag = item;

            title.Text = item.Name;
            subtitle.Text = FileSizeConverter.Convert(item.Size, true);
        }

        private void ContentDialog_PrimaryButtonClick(ContentDialog sender, ContentDialogButtonClickEventArgs args)
        {
            var items = List.ItemsSource as IList<StorageChartItem>;
            if (items != null)
            {
                SelectedItems = items.Where(x => x.IsVisible).SelectMany(x => x.Types).ToList();
            }
            else
            {
                SelectedItems = null;
            }
        }

        private void ContentDialog_SecondaryButtonClick(ContentDialog sender, ContentDialogButtonClickEventArgs args)
        {
            SelectedItems = null;
        }

        private void CheckBox_Click(object sender, RoutedEventArgs e)
        {
            var check = sender as CheckBox;
            var item = check.Tag as StorageChartItem;

            var index = Chart.Items.IndexOf(item);
            if (index < 0)
            {
                return;
            }

            if (item.IsVisible && Chart.Items.Except(new[] { item }).Any(x => x.IsVisible))
            {
                item.IsVisible = false;
                check.IsChecked = false;

                Chart.Update(index, item.IsVisible);
            }
            else if (!item.IsVisible)
            {
                item.IsVisible = true;
                check.IsChecked = true;

                Chart.Update(index, item.IsVisible);
            }
            else
            {
                check.IsChecked = true;
            }

            var size = Chart.Items.Where(x => x.IsVisible).Sum(x => x.Size);
            var readable = FileSizeConverter.Convert(size, true).Split(' ');

            SizeLabel.Text = readable[0];
            UnitLabel.Text = readable.Length > 1 ? readable[1] : string.Empty;
        }
    }
}
