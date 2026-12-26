using System;
using Telegram.Td.Api;
using Khoilegram.Common;
using Khoilegram.Controls;
using Khoilegram.Converters;
using Khoilegram.Services;
using Khoilegram.ViewModels;
using Khoilegram.Views.Popups;
using Windows.ApplicationModel.DataTransfer;
using Windows.Networking.PushNotifications;
using Windows.Storage;
using Windows.UI.Xaml;

namespace Khoilegram.Views
{
    public sealed partial class DiagnosticsPage : HostedPage
    {
        public DiagnosticsViewModel ViewModel => DataContext as DiagnosticsViewModel;

        public DiagnosticsPage()
        {
            InitializeComponent();
            DataContext = TLContainer.Current.Resolve<DiagnosticsViewModel>();
        }

        #region Binding

        private string ConvertVerbosity(VerbosityLevel level)
        {
            return Enum.GetName(typeof(VerbosityLevel), level);
        }

        private string ConvertSize(ulong size)
        {
            return FileSizeConverter.Convert((long)size);
        }

        #endregion

        private async void Log_Click(object sender, RoutedEventArgs e)
        {
            var log = await ApplicationData.Current.LocalFolder.TryGetItemAsync("tdlib_log.txt") as StorageFile;
            if (log != null)
            {
                await SharePopup.GetForCurrentView().ShowAsync(ModernTdlibCompatibility.CreateInputMessageDocument(new InputFileLocal(log.Path), null, true, null));
            }
        }

        private async void LogOld_Click(object sender, RoutedEventArgs e)
        {
            var log = await ApplicationData.Current.LocalFolder.TryGetItemAsync("tdlib_log.txt.old") as StorageFile;
            if (log != null)
            {
                await SharePopup.GetForCurrentView().ShowAsync(ModernTdlibCompatibility.CreateInputMessageDocument(new InputFileLocal(log.Path), null, true, null));
            }
        }

        private async void PushLog_Click(object sender, RoutedEventArgs e)
        {
            // Native fault records are appended to a separate file, so fold them in
            // before sharing rather than leaving them for the next call to collect.
#if MODERN_TGCALLS
            Services.VoIPService.EnableModernCrashDiagnostics();
#endif
            Logs.PushDiagnostics.DrainFaultFile();

            var folder = await ApplicationData.Current.LocalFolder.TryGetItemAsync(Logs.PushDiagnostics.DirectoryName) as StorageFolder;
            var log = folder == null ? null : await folder.TryGetItemAsync(Logs.PushDiagnostics.FileName) as StorageFile;
            if (log != null)
            {
                await SharePopup.GetForCurrentView().ShowAsync(ModernTdlibCompatibility.CreateInputMessageDocument(new InputFileLocal(log.Path), null, true, null));
            }
        }

        private async void CopyChannel_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                // Returns the app's existing channel; the URI itself is never written to the log.
                var channel = await PushNotificationChannelManager.CreatePushNotificationChannelForApplicationAsync();
                var diagnostics = await ApplicationData.Current.LocalFolder.CreateFolderAsync(
                    Logs.PushDiagnostics.DirectoryName,
                    CreationCollisionOption.OpenIfExists);
                var channelFile = await diagnostics.CreateFileAsync(
                    "wns-channel.txt",
                    CreationCollisionOption.ReplaceExisting);
                await FileIO.WriteTextAsync(channelFile, channel.Uri);

                var package = new DataPackage();
                package.SetText(channel.Uri);
                ClipboardEx.TrySetContent(package);

                Logs.PushDiagnostics.Write("wns.channel.copied", $"uri_hash={Logs.PushDiagnostics.HashIdentifier(channel.Uri)};expires={channel.ExpirationTime:O}");
                await MessagePopup.ShowAsync("The WNS channel URI was saved to Diagnostics\\wns-channel.txt and copied to the clipboard. Retrieve the file through Device Portal, then close the app before sending a test push.", "Push Notification Diagnostics", "OK");
            }
            catch (Exception ex)
            {
                Logs.PushDiagnostics.WriteException("wns.channel.copied", ex);
                await MessagePopup.ShowAsync($"Unable to get the WNS channel (0x{ex.HResult:X8}).", "Push Notification Diagnostics", "OK");
            }
        }
    }
}
