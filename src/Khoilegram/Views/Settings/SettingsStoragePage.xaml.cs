using Telegram.Td.Api;
using Khoilegram.Common;
using System;
using System.ComponentModel;
using Khoilegram.Controls;
using Khoilegram.Converters;
using Khoilegram.ViewModels.Settings;
using Windows.UI.Xaml;
using Windows.UI.Xaml.Controls;

namespace Khoilegram.Views.Settings
{
    public sealed partial class SettingsStoragePage : HostedPage
    {
        public SettingsStorageViewModel ViewModel => DataContext as SettingsStorageViewModel;

        public SettingsStoragePage()
        {
            InitializeComponent();
            DataContext = TLContainer.Current.Resolve<SettingsStorageViewModel>();
            Loaded += (_, __) =>
            {
                ViewModel.PropertyChanged -= ViewModel_PropertyChanged;
                ViewModel.PropertyChanged += ViewModel_PropertyChanged;
                UpdateMediaBreakdown();
            };
            Unloaded += (_, __) => ViewModel.PropertyChanged -= ViewModel_PropertyChanged;
        }

        private void ViewModel_PropertyChanged(object sender, PropertyChangedEventArgs e)
        {
            if (e.PropertyName == nameof(SettingsStorageViewModel.TotalStatistics))
                UpdateMediaBreakdown();
        }

        private void UpdateMediaBreakdown()
        {
            var statistics = ViewModel.TotalStatistics?.ByFileType;
            var items = statistics == null ? Array.Empty<StorageChartItem>() : StorageChartItem.GroupByMedia(statistics);
            MediaTypes.ItemsSource = items;
            UsageChart.Items = items;
            UsageChart.Visibility = items.Count == 0 ? Visibility.Collapsed : Visibility.Visible;
        }

        private void MediaCategory_Click(object sender, RoutedEventArgs e)
        {
            if ((sender as FrameworkElement)?.DataContext is StorageChartItem category && ViewModel.TotalStatistics != null)
                ViewModel.Clear(ViewModel.TotalStatistics, category);
        }

        private void OnContainerContentChanging(ListViewBase sender, ContainerContentChangingEventArgs args)
        {
            if (args.InRecycleQueue)
            {
                return;
            }

            var content = args.ItemContainer.ContentTemplateRoot as Grid;
            var statistics = args.Item as StorageStatisticsByChat;
            if (content == null || statistics == null)
            {
                return;
            }

            var chat = ViewModel.ProtoService.GetChat(statistics.ChatId);

            if (args.Phase == 0)
            {
                var title = content.Children[1] as TextBlock;
                title.Text = chat == null ? Strings.Additional.SettingsStorageOtherChats : ViewModel.ProtoService.GetTitle(chat);
                var photo = content.Children[0] as ProfilePicture;
                photo.Source = null;
                photo.Visibility = chat == null ? Visibility.Collapsed : Visibility.Visible;
            }
            else if (args.Phase == 1)
            {
                var subtitle = content.Children[2] as TextBlock;
                subtitle.Text = FileSizeConverter.Convert(statistics.Size, true);
            }
            else if (args.Phase == 2)
            {
                var photo = content.Children[0] as ProfilePicture;
                photo.Source = chat == null ? null : PlaceholderHelper.GetChat(ViewModel.ProtoService, chat, 36);
                photo.Visibility = chat == null ? Visibility.Collapsed : Visibility.Visible;
            }

            if (args.Phase < 2)
            {
                args.RegisterUpdateCallback(OnContainerContentChanging);
            }

            args.Handled = true;

        }

        private void ListView_ItemClick(object sender, ItemClickEventArgs e)
        {
            ViewModel.Clear(e.ClickedItem as StorageStatisticsByChat);
        }

        #region Binding

        private string ConvertTtl(int days)
        {
            if (days < 1)
            {
                return Strings.Resources.KeepMediaForever;
            }
            if (days % 30 == 0) return Locale.Declension("Months", days / 30);
            if (days % 7 == 0) return Locale.Declension("Weeks", days / 7);
            return Locale.Declension("Days", days);
        }

        private string ConvertFastSize(StorageStatisticsFast value)
        {
            return value == null ? "—" : FileSizeConverter.Convert(value.FilesSize, true);
        }

        private string ConvertDatabaseSize(StorageStatisticsFast value)
        {
            return value == null ? "—" : FileSizeConverter.Convert(value.DatabaseSize, true);
        }

        #endregion
    }
}
