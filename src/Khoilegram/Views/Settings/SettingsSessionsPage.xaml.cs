using System.Linq;
using System;
using Telegram.Td.Api;
using Khoilegram.Controls;
using Khoilegram.Controls.Cells;
using Khoilegram.Services;
using Khoilegram.ViewModels.Settings;
using Khoilegram.Views.Popups;
using Windows.UI.Xaml;
using Windows.UI.Xaml.Controls;
using Windows.UI.Xaml.Controls.Primitives;
using Windows.UI.Xaml.Media;

namespace Khoilegram.Views.Settings
{
    public sealed partial class SettingsSessionsPage : HostedPage
    {
        private bool _isPageLoaded;

        public SettingsSessionsViewModel ViewModel => DataContext as SettingsSessionsViewModel;

        public SettingsSessionsPage()
        {
            InitializeComponent();
            DataContext = TLContainer.Current.Resolve<SettingsSessionsViewModel>();
            Loaded += (sender, args) => _isPageLoaded = true;
            Unloaded += (sender, args) => _isPageLoaded = false;
        }

        private void ListView_ItemClick(object sender, ItemClickEventArgs e)
        {
            ViewModel.TerminateCommand.Execute(e.ClickedItem);
        }

        private async void ScanDeviceQr_Click(object sender, RoutedEventArgs e)
        {
            var button = (Button)sender;
            button.IsEnabled = false;
            try
            {
                Logs.PushDiagnostics.Write("device.qr", "stage=open_requested");
                var code = await new DeviceQrPopup().ScanAsync();
                Logs.PushDiagnostics.Write("device.qr", code == null ? $"stage=scan_complete;result=closed;loaded={_isPageLoaded}" : $"stage=scan_complete;result=decoded;loaded={_isPageLoaded}");
                if (code == null || !_isPageLoaded)
                {
                    return;
                }

                var locale = LocaleService.Current;
                var result = await MessagePopup.ShowAsync(locale.GetString("Additional.DeviceQrConfirm"),
                    Strings.Resources.Devices, locale.GetString("Additional.DeviceQrLink"), Strings.Resources.Cancel);
                if (result == ContentDialogResult.Primary && _isPageLoaded)
                {
                    var linked = await ViewModel.LinkDeviceAsync(code);
                    if (_isPageLoaded)
                    {
                        var message = linked.success
                            ? locale.GetString("Additional.DeviceQrLinked")
                            : (!string.IsNullOrWhiteSpace(linked.error)
                                ? locale.GetString("Additional.DeviceQrFailed") + "\n(" + linked.error + ")"
                                : locale.GetString("Additional.DeviceQrFailed"));
                        await MessagePopup.ShowAsync(message, Strings.Resources.Devices, Strings.Resources.OK);
                    }
                }
            }
            catch (Exception error)
            {
                Logs.PushDiagnostics.Write("device.qr", $"stage=show_dialog;result=failed;hresult=0x{error.HResult:X8}");
                if (_isPageLoaded)
                {
                    await MessagePopup.ShowAsync(LocaleService.Current.GetString("Additional.DeviceQrCameraUnavailable"),
                        Strings.Resources.Devices, Strings.Resources.OK);
                }
            }
            finally
            {
                button.IsEnabled = true;
            }
        }

        private void OnContainerContentChanging(ListViewBase sender, ContainerContentChangingEventArgs args)
        {
            if (args.InRecycleQueue)
            {
                return;
            }

            if (args.ItemContainer.ContentTemplateRoot is SessionCell cell)
            {
                cell.UpdateSession(args.Item as Session);
            }

            // Table layout
            var first = false;
            var last = false;

            if (args.Item is Session session)
            {
                var list = session.IsPasswordPending ? ViewModel.Items.FirstOrDefault() : ViewModel.Items.LastOrDefault();
                if (list == null)
                {
                    return;
                }

                var index = list.IndexOf(session);
                first = index == 0;
                last = index == list.Count - 1;
            }

            var presenter = VisualTreeHelper.GetChild(args.ItemContainer, 0) as ListViewItemPresenter;
            if (presenter != null)
            {
                presenter.CornerRadius = new CornerRadius(first ? 8 : 0, first ? 8 : 0, last ? 8 : 0, last ? 8 : 0);
            }
        }
    }
}
