using System;
using System.Linq;
using System.Runtime.InteropServices.WindowsRuntime;
using System.Threading;
using System.Threading.Tasks;
using Khoilegram.Common;
using Khoilegram.Controls;
using Khoilegram.Services;
using Windows.Devices.Enumeration;
using Windows.Graphics.Imaging;
using Windows.Media;
using Windows.Media.Capture;
using Windows.Media.MediaProperties;
using Windows.UI;
using Windows.UI.Core;
using Windows.UI.Xaml;
using Windows.UI.Xaml.Controls;
using Windows.UI.Xaml.Media;
using ZXing;

namespace Khoilegram.Views.Popups
{
    public sealed class DeviceQrPopup : ContentPopup
    {
        private readonly Grid _previewPanel;
        private readonly CaptureElement _preview;
        private readonly ProgressRing _loading;
        private readonly TextBlock _status;
        private readonly CancellationTokenSource _closed = new CancellationTokenSource();
        private Task _scan = Task.CompletedTask;
        private string _link;
        private bool _isOpen;

        public DeviceQrPopup()
        {
            Title = LocaleService.Current.GetString("Additional.DeviceQrScan");
            PrimaryButtonText = Strings.Resources.Close;
            FocusPrimaryButton = false;

            _preview = new CaptureElement { Stretch = Stretch.UniformToFill };
            _loading = new ProgressRing
            {
                IsActive = true,
                Foreground = new SolidColorBrush(Colors.White),
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            };
            _previewPanel = new Grid { Height = 206, Background = new SolidColorBrush(Colors.Black) };
            _previewPanel.Children.Add(_preview);
            _previewPanel.Children.Add(new Border
            {
                BorderBrush = new SolidColorBrush(Color.FromArgb(204, 255, 255, 255)),
                BorderThickness = new Thickness(2),
                CornerRadius = new CornerRadius(10),
                Width = 116,
                Height = 116,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
                IsHitTestVisible = false
            });
            _previewPanel.Children.Add(_loading);
            _status = new TextBlock
            {
                Text = LocaleService.Current.GetString("Additional.DeviceQrHint"),
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 10, 0, 0)
            };
            Content = new StackPanel { Children = { _previewPanel, _status } };
            Opened += OnOpened;
            Closed += OnClosed;
        }

        public async Task<string> ScanAsync()
        {
            var window = Window.Current;
            window.VisibilityChanged += OnWindowVisibilityChanged;
            try
            {
                await this.ShowQueuedAsync();
            }
            finally
            {
                window.VisibilityChanged -= OnWindowVisibilityChanged;
                _closed.Cancel();
                await _scan;
                _closed.Dispose();
            }

            return _link;
        }

        private void OnOpened(ContentDialog sender, ContentDialogOpenedEventArgs args)
        {
            _isOpen = true;
            Logs.PushDiagnostics.Write("device.qr", "stage=popup_opened");
            _previewPanel.Height = Math.Max(120, Math.Min(206, Window.Current.Bounds.Height - 184));
            _scan = ScanCameraAsync(_closed.Token);
        }

        private void OnClosed(ContentDialog sender, ContentDialogClosedEventArgs args)
        {
            _isOpen = false;
            _closed.Cancel();
        }

        private void OnWindowVisibilityChanged(object sender, VisibilityChangedEventArgs args)
        {
            if (!args.Visible && _isOpen)
            {
                Hide();
            }
        }

        private async Task ScanCameraAsync(CancellationToken cancellationToken)
        {
            using (var camera = new MediaCapture())
            {
                var previewStarted = false;
                var stage = "enumerate_camera";
                try
                {
                    var cameras = await DeviceInformation.FindAllAsync(DeviceClass.VideoCapture);
                    cancellationToken.ThrowIfCancellationRequested();
                    var device = cameras.FirstOrDefault(item => item.EnclosureLocation?.Panel == Windows.Devices.Enumeration.Panel.Back)
                        ?? cameras.FirstOrDefault();
                    if (device == null)
                    {
                        Logs.PushDiagnostics.Write("device.qr", "stage=enumerate_camera;result=no_device");
                        _status.Text = LocaleService.Current.GetString("Additional.DeviceQrCameraUnavailable");
                        return;
                    }

                    stage = "initialize_camera";
                    await camera.InitializeAsync(new MediaCaptureInitializationSettings
                    {
                        VideoDeviceId = device.Id,
                        StreamingCaptureMode = StreamingCaptureMode.Video
                    });
                    cancellationToken.ThrowIfCancellationRequested();
                    stage = "start_preview";
                    _preview.Source = camera;
                    await camera.StartPreviewAsync();
                    previewStarted = true;
                    cancellationToken.ThrowIfCancellationRequested();
                    _loading.IsActive = false;
                    Logs.PushDiagnostics.Write("device.qr", "stage=start_preview;result=ready");

                    stage = "scan_frames";
                    await DecodePreviewAsync(camera, cancellationToken);
                }
                catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
                {
                }
                catch (UnauthorizedAccessException error)
                {
                    if (!cancellationToken.IsCancellationRequested)
                    {
                        Logs.PushDiagnostics.Write("device.qr", $"stage={stage};result=access_denied;hresult=0x{error.HResult:X8}");
                        _status.Text = Strings.Resources.QRCodePermissionNoCamera;
                    }
                }
                catch (Exception error)
                {
                    if (!cancellationToken.IsCancellationRequested)
                    {
                        Logs.PushDiagnostics.Write("device.qr", $"stage={stage};result=failed;hresult=0x{error.HResult:X8}");
                        _status.Text = LocaleService.Current.GetString("Additional.DeviceQrCameraUnavailable");
                    }
                }
                finally
                {
                    _loading.IsActive = false;
                    _preview.Source = null;
                    if (previewStarted)
                    {
                        try
                        {
                            await camera.StopPreviewAsync();
                        }
                        catch (Exception)
                        {
                            // Device loss and app suspension can already have stopped the preview.
                        }
                    }
                }
            }
        }

        private async Task DecodePreviewAsync(MediaCapture camera, CancellationToken cancellationToken)
        {
            var properties = camera.VideoDeviceController.GetMediaStreamProperties(MediaStreamType.VideoPreview)
                as VideoEncodingProperties;
            var sourceWidth = Math.Max(1, properties?.Width ?? 480);
            var sourceHeight = Math.Max(1, properties?.Height ?? 360);
            var scale = Math.Min(1, 480d / Math.Max(sourceWidth, sourceHeight));
            var width = Math.Max(2, (int)(sourceWidth * scale));
            var height = Math.Max(2, (int)(sourceHeight * scale));
            var pixels = new byte[width * height * 4];
            var buffer = pixels.AsBuffer();
            var decoder = new BarcodeReaderGeneric();
            decoder.Options.PossibleFormats = new[] { BarcodeFormat.QR_CODE };

            using (var frame = new VideoFrame(BitmapPixelFormat.Bgra8, width, height))
            {
                while (!cancellationToken.IsCancellationRequested)
                {
                    var captured = await camera.GetPreviewFrameAsync(frame);
                    try
                    {
                        cancellationToken.ThrowIfCancellationRequested();
                        captured.SoftwareBitmap.CopyToBuffer(buffer);
                    }
                    finally
                    {
                        if (!ReferenceEquals(captured, frame))
                        {
                            captured.Dispose();
                        }
                    }

                    var code = await Task.Run(() => decoder.Decode(pixels, width, height,
                        RGBLuminanceSource.BitmapFormat.BGRA32)?.Text, cancellationToken);
                    cancellationToken.ThrowIfCancellationRequested();
                    if (IsTelegramLoginCode(code))
                    {
                        _link = code;
                        Hide();
                        return;
                    }

                    if (!string.IsNullOrEmpty(code))
                    {
                        _status.Text = LocaleService.Current.GetString("Additional.DeviceQrWrongCode");
                    }

                    await Task.Delay(300, cancellationToken);
                }
            }
        }

        private static bool IsTelegramLoginCode(string code)
        {
            const string prefix = "tg://login?token=";
            return !string.IsNullOrEmpty(code) && code.Length > prefix.Length && code.Length <= 1024
                && code.StartsWith(prefix, StringComparison.Ordinal)
                && code.Skip(prefix.Length).All(character =>
                    (character >= 'A' && character <= 'Z') || (character >= 'a' && character <= 'z')
                    || (character >= '0' && character <= '9') || character == '-' || character == '_');
        }
    }
}
