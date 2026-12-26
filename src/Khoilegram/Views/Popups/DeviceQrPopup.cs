using System;
using System.Linq;
using System.Runtime.InteropServices.WindowsRuntime;
using System.Threading;
using System.Threading.Tasks;
using Khoilegram.Common;
using Khoilegram.Controls;
using Khoilegram.Services;
using Windows.Devices.Enumeration;
using Windows.Graphics.Display;
using Windows.Graphics.Imaging;
using Windows.Media;
using Windows.Media.Capture;
using Windows.Media.Devices;
using Windows.Media.MediaProperties;
using Windows.UI;
using Windows.UI.Core;
using Windows.UI.Xaml;
using Windows.UI.Xaml.Automation;
using Windows.UI.Xaml.Controls;
using Windows.UI.Xaml.Media;
using ZXing;

namespace Khoilegram.Views.Popups
{
    public sealed class DeviceQrPopup
    {
        private static readonly Guid PreviewRotationProperty = new Guid("C380465D-2271-428C-9B83-ECEA3B4A85C1");
        private readonly OverlayPage _overlay = new OverlayPage();
        private readonly CaptureElement _preview;
        private readonly ProgressRing _loading;
        private readonly TextBlock _status;
        private readonly Button _torch;
        private readonly CancellationTokenSource _closed = new CancellationTokenSource();
        private TorchControl _torchControl;
        private Task _scan = Task.CompletedTask;
        private string _link;
        private bool _isOpen;

        public DeviceQrPopup()
        {
            var chrome = new SolidColorBrush(Color.FromArgb(255, 15, 24, 36));
            var white = new SolidColorBrush(Colors.White);
            var title = LocaleService.Current.GetString("Additional.DeviceQrScan");
            _overlay.RequestedTheme = ElementTheme.Dark;
            _overlay.Background = chrome;

            _preview = new CaptureElement { Stretch = Stretch.UniformToFill };
            _loading = new ProgressRing
            {
                IsActive = true,
                Foreground = white,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            };
            var previewPanel = new Grid { Background = new SolidColorBrush(Colors.Black) };
            previewPanel.Children.Add(_preview);
            var guide = new Border
            {
                BorderBrush = new SolidColorBrush(Color.FromArgb(255, 125, 207, 255)),
                BorderThickness = new Thickness(2),
                CornerRadius = new CornerRadius(18),
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
                IsHitTestVisible = false
            };
            previewPanel.SizeChanged += (sender, args) =>
            {
                var edge = Math.Max(0, Math.Min(242, Math.Min(args.NewSize.Width, args.NewSize.Height) * 0.72));
                guide.Width = edge;
                guide.Height = edge;
            };
            previewPanel.Children.Add(guide);
            previewPanel.Children.Add(_loading);

            _status = new TextBlock
            {
                Text = LocaleService.Current.GetString("Additional.DeviceQrHint"),
                TextWrapping = TextWrapping.Wrap,
                TextAlignment = TextAlignment.Center,
                Foreground = white,
                MaxWidth = 440,
                Margin = new Thickness(8, 0, 8, 0)
            };

            var close = new Button
            {
                Content = new FontIcon { Glyph = "\uE72B", FontFamily = new FontFamily("Segoe MDL2 Assets") },
                Background = new SolidColorBrush(Colors.Transparent),
                Foreground = white,
                Width = 44,
                Height = 44
            };
            AutomationProperties.SetName(close, Strings.Resources.Close);
            close.Click += (sender, args) => _overlay.Hide();
            var header = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                Margin = new Thickness(6, 0, 12, 0),
                Children =
                {
                    close,
                    new TextBlock
                    {
                        Text = title, Foreground = white, FontSize = 19,
                        TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center,
                        Margin = new Thickness(6, 0, 0, 0)
                    }
                }
            };
            _torch = new Button
            {
                Content = Strings.Resources.AccDescrCameraFlashOn,
                HorizontalAlignment = HorizontalAlignment.Center,
                Margin = new Thickness(0, 8, 0, 0),
                Visibility = Visibility.Collapsed
            };
            _torch.Click += ToggleTorch;
            var footer = new StackPanel
            {
                Margin = new Thickness(12, 10, 12, 10),
                Children = { _status, _torch }
            };
            var layout = new Grid { Background = chrome };
            layout.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            layout.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            layout.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            Grid.SetRow(previewPanel, 1);
            Grid.SetRow(footer, 2);
            layout.Children.Add(header);
            layout.Children.Add(previewPanel);
            layout.Children.Add(footer);
            _overlay.Content = layout;
            _overlay.Loaded += OnOpened;
            _overlay.Unloaded += OnClosed;
        }

        public async Task<string> ScanAsync()
        {
            var window = Window.Current;
            window.VisibilityChanged += OnWindowVisibilityChanged;
            try
            {
                await _overlay.ShowAsync();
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

        private void OnOpened(object sender, RoutedEventArgs args)
        {
            _isOpen = true;
            Logs.PushDiagnostics.Write("device.qr", "stage=popup_opened");
            _scan = ScanCameraAsync(_closed.Token);
        }

        private void OnClosed(object sender, RoutedEventArgs args)
        {
            _isOpen = false;
            _closed.Cancel();
        }

        private void OnWindowVisibilityChanged(object sender, VisibilityChangedEventArgs args)
        {
            if (!args.Visible && _isOpen)
            {
                _overlay.Hide();
            }
        }

        private async Task ScanCameraAsync(CancellationToken cancellationToken)
        {
            MediaCapture camera = null;
            var previewStarted = false;
            var stage = "enumerate_camera";
            try
            {
                camera = new MediaCapture();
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
                    StreamingCaptureMode = StreamingCaptureMode.Video,
                    MemoryPreference = MediaCaptureMemoryPreference.Cpu
                });
                cancellationToken.ThrowIfCancellationRequested();
                stage = "start_preview";
                var builtInCamera = !CameraRotationHelper.IsEnclosureLocationExternal(device.EnclosureLocation);
                var rotationHelper = builtInCamera
                    ? new CameraRotationHelper(device.EnclosureLocation, observeChanges: false)
                    : null;
                _preview.FlowDirection = device.EnclosureLocation?.Panel == Windows.Devices.Enumeration.Panel.Front
                    ? FlowDirection.RightToLeft : FlowDirection.LeftToRight;
                _preview.Source = camera;
                await camera.StartPreviewAsync();
                previewStarted = true;
                cancellationToken.ThrowIfCancellationRequested();
                _loading.IsActive = false;
                Logs.PushDiagnostics.Write("device.qr", "stage=start_preview;result=ready");
                await ConfigureCameraControlsAsync(camera, cancellationToken);

                stage = "scan_frames";
                await DecodePreviewAsync(camera, rotationHelper, cancellationToken);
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
                _torch.Visibility = Visibility.Collapsed;
                _torchControl = null;
                if (previewStarted)
                {
                    try
                    {
                        await camera.StopPreviewAsync();
                    }
                    catch (Exception error)
                    {
                        Logs.PushDiagnostics.Write("device.qr", $"stage=stop_preview;hresult=0x{error.HResult:X8}");
                    }
                }

                try
                {
                    _preview.Source = null;
                }
                catch (Exception error)
                {
                    Logs.PushDiagnostics.Write("device.qr", $"stage=detach_preview;hresult=0x{error.HResult:X8}");
                }
                finally
                {
                    try
                    {
                        camera?.Dispose();
                    }
                    catch (Exception error)
                    {
                        Logs.PushDiagnostics.Write("device.qr", $"stage=release_camera;hresult=0x{error.HResult:X8}");
                    }
                }
            }
        }

        private async Task ConfigureCameraControlsAsync(MediaCapture camera, CancellationToken cancellationToken)
        {
            try
            {
                var torch = camera.VideoDeviceController.TorchControl;
                if (torch.Supported)
                {
                    _torchControl = torch;
                    _torch.Visibility = Visibility.Visible;
                }

                var focus = camera.VideoDeviceController.FocusControl;
                if (focus.Supported && focus.SupportedFocusModes.Contains(FocusMode.Continuous))
                {
                    focus.Configure(new FocusSettings { Mode = FocusMode.Continuous, AutoFocusRange = AutoFocusRange.FullRange });
                    await focus.FocusAsync();
                }
            }
            catch (Exception error)
            {
                Logs.PushDiagnostics.Write("device.qr", $"stage=camera_controls;hresult=0x{error.HResult:X8}");
            }
            cancellationToken.ThrowIfCancellationRequested();
        }

        private void ToggleTorch(object sender, RoutedEventArgs args)
        {
            var torch = _torchControl;
            if (torch == null)
            {
                return;
            }

            try
            {
                var enable = !torch.Enabled;
                torch.Enabled = enable;
                _torch.Content = enable ? Strings.Resources.AccDescrCameraFlashOff : Strings.Resources.AccDescrCameraFlashOn;
            }
            catch (Exception error)
            {
                Logs.PushDiagnostics.Write("device.qr", $"stage=torch;hresult=0x{error.HResult:X8}");
                _torch.Visibility = Visibility.Collapsed;
            }
        }

        private async Task DecodePreviewAsync(MediaCapture camera, CameraRotationHelper rotationHelper, CancellationToken cancellationToken)
        {
            if (rotationHelper != null)
            {
                await UpdatePreviewRotationAsync(camera, rotationHelper);
                cancellationToken.ThrowIfCancellationRequested();
            }

            var properties = camera.VideoDeviceController.GetMediaStreamProperties(MediaStreamType.VideoPreview)
                as VideoEncodingProperties;
            var sourceWidth = Math.Max(1, properties?.Width ?? 640);
            var sourceHeight = Math.Max(1, properties?.Height ?? 480);
            var scale = Math.Min(1, 720d / Math.Max(sourceWidth, sourceHeight));
            var width = Math.Max(2, (int)(sourceWidth * scale));
            var height = Math.Max(2, (int)(sourceHeight * scale));
            var pixels = new byte[width * height * 4];
            var buffer = pixels.AsBuffer();
            var decoder = new BarcodeReaderGeneric();
            decoder.AutoRotate = true;
            decoder.Options.PossibleFormats = new[] { BarcodeFormat.QR_CODE };
            decoder.Options.TryInverted = true;
            decoder.Options.TryHarder = true;
            decoder.Options.PureBarcode = false;

            Logs.PushDiagnostics.Write("device.qr", $"stage=scan_init;src={sourceWidth}x{sourceHeight};dst={width}x{height}");

            var useDirectFrame = true;
            var frameFailures = 0;

            using (var frame = new VideoFrame(BitmapPixelFormat.Bgra8, width, height))
            {
                while (!cancellationToken.IsCancellationRequested)
                {
                    VideoFrame captured = null;
                    SoftwareBitmap bitmap = null;
                    SoftwareBitmap converted = null;
                    var frameWidth = width;
                    var frameHeight = height;
                    try
                    {
                        captured = useDirectFrame
                            ? await camera.GetPreviewFrameAsync(frame)
                            : await camera.GetPreviewFrameAsync();
                        cancellationToken.ThrowIfCancellationRequested();
                        bitmap = captured?.SoftwareBitmap;
                        if (bitmap == null)
                        {
                            frameFailures++;
                            if (useDirectFrame && frameFailures >= 2)
                            {
                                useDirectFrame = false;
                                Logs.PushDiagnostics.Write("device.qr", "stage=scan_frames;fallback=default_frame");
                            }
                            await Task.Delay(200, cancellationToken);
                            continue;
                        }

                        if (bitmap.BitmapPixelFormat != BitmapPixelFormat.Bgra8 || bitmap.BitmapAlphaMode == BitmapAlphaMode.Straight)
                        {
                            converted = SoftwareBitmap.Convert(bitmap, BitmapPixelFormat.Bgra8, BitmapAlphaMode.Ignore);
                            bitmap = converted;
                        }

                        frameWidth = bitmap.PixelWidth;
                        frameHeight = bitmap.PixelHeight;
                        var requiredBytes = frameWidth * frameHeight * 4;
                        if (pixels.Length != requiredBytes)
                        {
                            pixels = new byte[requiredBytes];
                            buffer = pixels.AsBuffer();
                        }

                        bitmap.CopyToBuffer(buffer);
                        frameFailures = 0;
                    }
                    catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
                    {
                        throw;
                    }
                    catch (Exception error)
                    {
                        frameFailures++;
                        Logs.PushDiagnostics.Write("device.qr", $"stage=get_frame;direct={useDirectFrame};fails={frameFailures};hresult=0x{error.HResult:X8}");
                        if (useDirectFrame && frameFailures >= 2)
                        {
                            useDirectFrame = false;
                            Logs.PushDiagnostics.Write("device.qr", "stage=scan_frames;fallback=default_frame");
                        }
                        if (frameFailures >= 8)
                        {
                            throw;
                        }
                        await Task.Delay(250, cancellationToken);
                        continue;
                    }
                    finally
                    {
                        converted?.Dispose();
                        if (captured != null && !ReferenceEquals(captured, frame))
                        {
                            captured.Dispose();
                        }
                    }

                    var decodeW = frameWidth;
                    var decodeH = frameHeight;
                    var decodePixels = pixels;
                    var code = await Task.Run(() => decoder.Decode(decodePixels, decodeW, decodeH,
                        RGBLuminanceSource.BitmapFormat.BGRA32)?.Text, cancellationToken);
                    cancellationToken.ThrowIfCancellationRequested();
                    if (!string.IsNullOrEmpty(code))
                    {
                        var trimmed = code.Trim();
                        if (IsTelegramLoginCode(trimmed))
                        {
                            Logs.PushDiagnostics.Write("device.qr", $"stage=decoded;len={trimmed.Length};valid=true");
                            _link = trimmed;
                            _overlay.Hide();
                            return;
                        }

                        var preview = trimmed.Length > 12 ? trimmed.Substring(0, 12) : trimmed;
                        Logs.PushDiagnostics.Write("device.qr", $"stage=decoded;len={trimmed.Length};valid=false;prefix={preview}");
                        _status.Text = LocaleService.Current.GetString("Additional.DeviceQrWrongCode");
                    }

                    await Task.Delay(180, cancellationToken);
                }
            }
        }

        private static async Task UpdatePreviewRotationAsync(MediaCapture camera, CameraRotationHelper rotationHelper)
        {
            int degrees;
            try
            {
                var orientation = rotationHelper.GetCameraPreviewOrientation();
                degrees = CameraRotationHelper.ConvertSimpleOrientationToClockwiseDegrees(orientation);
            }
            catch (Exception error)
            {
                Logs.PushDiagnostics.Write("device.qr", $"stage=preview_orientation;result=failed;hresult=0x{error.HResult:X8}");
                return;
            }

            try
            {
                var properties = camera.VideoDeviceController.GetMediaStreamProperties(MediaStreamType.VideoPreview);
                properties.Properties[PreviewRotationProperty] = degrees;
                await camera.SetEncodingPropertiesAsync(MediaStreamType.VideoPreview, properties, null);
                Logs.PushDiagnostics.Write("device.qr", $"stage=preview_rotation;result=applied;degrees={degrees}");
            }
            catch (Exception error)
            {
                Logs.PushDiagnostics.Write("device.qr", $"stage=preview_rotation;result=failed;hresult=0x{error.HResult:X8}");
            }
        }

        private static bool IsTelegramLoginCode(string code)
        {
            if (string.IsNullOrEmpty(code) || code.Length > 1024)
            {
                return false;
            }

            string prefix = null;
            if (code.StartsWith("tg://login?token=", StringComparison.OrdinalIgnoreCase))
            {
                prefix = "tg://login?token=";
            }
            else if (code.StartsWith("tg:login?token=", StringComparison.OrdinalIgnoreCase))
            {
                prefix = "tg:login?token=";
            }

            if (prefix == null || code.Length <= prefix.Length)
            {
                return false;
            }

            var token = code.Substring(prefix.Length);
            var amp = token.IndexOf('&');
            if (amp >= 0)
            {
                token = token.Substring(0, amp);
            }

            return token.Length > 0 && token.All(character =>
                (character >= 'A' && character <= 'Z') || (character >= 'a' && character <= 'z')
                || (character >= '0' && character <= '9') || character == '-' || character == '_' || character == '=');
        }
    }
}
