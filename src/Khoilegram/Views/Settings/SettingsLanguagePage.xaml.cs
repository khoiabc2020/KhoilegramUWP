using Khoilegram.Common;
using Khoilegram.ViewModels.Settings;
using Windows.UI.Xaml;
using Windows.UI.Xaml.Controls;
using Windows.UI.Xaml.Input;

namespace Khoilegram.Views.Settings
{
    public sealed partial class SettingsLanguagePage : HostedPage
    {
        public SettingsLanguageViewModel ViewModel => DataContext as SettingsLanguageViewModel;

        public SettingsLanguagePage()
        {
            InitializeComponent();
            DataContext = TLContainer.Current.Resolve<SettingsLanguageViewModel>();
        }

        private void Query_TextChanged(object sender, TextChangedEventArgs e) => UpdateFilter();

        private void Filter_Changed(object sender, RoutedEventArgs e) => UpdateFilter();

        private void UpdateFilter()
        {
            ViewModel?.Filter(Query?.Text, InstalledOnly?.IsChecked == true);
        }

        private void List_ItemClick(object sender, ItemClickEventArgs e)
        {
            if (e.ClickedItem is LanguageRow row)
            {
                ViewModel.ChangeCommand.Execute(row);
            }
        }

        private void Language_ContextRequested(UIElement sender, ContextRequestedEventArgs args)
        {
            if (sender is ListViewItem container && List.ItemFromContainer(container) is LanguageRow row && row.CanDelete)
            {
                var flyout = new MenuFlyout();
                flyout.CreateFlyoutItem(ViewModel.DeleteCommand, row, Strings.Resources.Delete,
                    MenuFlyoutHelper.CreateIosMenuIcon("ChatDelete"));
                args.ShowAt(flyout, container);
            }
        }

        private void OnChoosingItemContainer(ListViewBase sender, ChoosingItemContainerEventArgs args)
        {
            if (args.ItemContainer == null)
            {
                args.ItemContainer = new ListViewItem { Style = sender.ItemContainerStyle, ContentTemplate = sender.ItemTemplate };
                args.ItemContainer.ContextRequested += Language_ContextRequested;
            }
            args.IsContainerPrepared = true;
        }
    }
}
