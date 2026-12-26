using libtgvoip;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Numerics;
using System.Threading.Tasks;
using Telegram.Td.Api;
using Khoilegram.Common;
using Khoilegram.Controls;
using Khoilegram.Services;
using Khoilegram.Views.Popups;
using Windows.Foundation;
using Windows.Foundation.Metadata;
using Windows.Phone.Media.Devices;
using Windows.UI;
using Windows.UI.Composition;
using Windows.UI.ViewManagement;
using Windows.UI.Xaml;
using Windows.UI.Xaml.Controls;
using Windows.UI.Xaml.Controls.Primitives;
using Windows.UI.Xaml.Hosting;
using Windows.UI.Xaml.Input;
using Windows.UI.Xaml.Media;
using Windows.UI.Xaml.Media.Imaging;
using Windows.UI.Xaml.Shapes;
using Point = Windows.Foundation.Point;
#if MODERN_TGCALLS
using ModernCalls = Unigram.Native.Calls.Proof;
#endif

namespace Khoilegram.Views
{
    public sealed partial class VoIPPage : Page, IDisposable
    {
        private const double LocalPreviewSideMargin = 12;
        private const double LocalPreviewBottomClearance = 112;
        private const double LocalPreviewTopClearance = 148;

        private Compositor _compositor;

        private readonly IProtoService _protoService;
        private readonly ICacheService _cacheService;
        private readonly IEventAggregator _aggregator;

        private VoIPControllerWrapper _controller;
        private Call _call;
        private int? _acceptingCallId;
        private int? _endingCallId;

        private libtgvoip.CallState _state;

        // The modern tgcalls bridge replaces VoIPControllerWrapper, so Connect() is never
        // called and OnCallStateChanged never fires. This tracks the bridge's transport
        // state instead, so the duration timer and the state label behave the same way.
        private bool _modernEstablished;
#if MODERN_TGCALLS
        private DateTime _modernConnectedAt;
#endif
        private IList<string> _emojis;
        private DateTime _started;

        private int _debugTapped;
        private ContentDialog _debugDialog;

        private DispatcherTimer _debugTimer;
        private DispatcherTimer _durationTimer;
        private AudioRoutingManager _audioRoutingManager;
#if MODERN_TGCALLS
        // AudioRoutingManager can acknowledge a request while leaving the TgCalls ADM on
        // another physical output. Once the native selector has queued an indexed output,
        // retain that known intent instead of letting the ineffective manager flip the
        // glyph back on its next endpoint notification.
        private bool? _modernAudioOutputSpeakerphone;
#endif

        private bool _disposed;
        private bool _isLoaded;
        private bool _remoteCameraActive;
        private string _avatarPath;
        private uint? _localVideoPointerId;
        private Point _localVideoPointerPosition;
#if MODERN_TGCALLS
        private SpriteVisual _localVideoVisual;
        private SpriteVisual _remoteVideoVisual;
        private string _modernCameraDeviceId;
#endif

        public OverlayPage Dialog { get; set; }

        public VoIPPage(IProtoService protoService, ICacheService cacheService, IEventAggregator aggregator, Call call, VoIPControllerWrapper controller, DateTime started)
        {
            Logs.PushDiagnostics.Write("voip.ui", "stage=construct_begin");
            this.InitializeComponent();
            Logs.PushDiagnostics.Write("voip.ui", "stage=initialized");

            _protoService = protoService;
            _cacheService = cacheService;
            _aggregator = aggregator;

            _durationTimer = new DispatcherTimer();
            _durationTimer.Interval = TimeSpan.FromMilliseconds(500);
            _durationTimer.Tick += DurationTimer_Tick;

            _debugTimer = new DispatcherTimer();
            _debugTimer.Interval = TimeSpan.FromMilliseconds(500);
            _debugTimer.Tick += DebugTimer_Tick;

            #region Reset

            LargeEmoji0.Source = null;
            LargeEmoji1.Source = null;
            LargeEmoji2.Source = null;
            LargeEmoji3.Source = null;
            SmallEmoji0.Source = null;
            SmallEmoji1.Source = null;
            SmallEmoji2.Source = null;
            SmallEmoji3.Source = null;

            #endregion

            #region Composition

            _compositor = ElementCompositionPreview.GetElementVisual(LargePanel).Compositor;
            Logs.PushDiagnostics.Write("voip.ui", "stage=composition_ready");

            #endregion

            var titleBar = ApplicationView.GetForCurrentView().TitleBar;
            if (titleBar != null)
            {
                titleBar.ButtonBackgroundColor = Colors.Transparent;
                titleBar.ButtonForegroundColor = Colors.White;
                titleBar.ButtonInactiveBackgroundColor = Colors.Transparent;
                titleBar.ButtonInactiveForegroundColor = Colors.White;
                Window.Current.SetTitleBar(BlurPanel);
            }
            else
            {
                Logs.PushDiagnostics.Write("voip.ui", "result=title_bar_unavailable");
            }

            Logs.PushDiagnostics.Write("voip.ui", "stage=chrome_ready");

            if (call != null)
            {
                Update(call, started);
                Logs.PushDiagnostics.Write("voip.ui", "stage=call_updated");
            }

            if (controller != null)
            {
                Connect(controller);
                Logs.PushDiagnostics.Write("voip.ui", "stage=controller_connected");
            }
        }

        private void OnLoaded(object sender, RoutedEventArgs e)
        {
            _isLoaded = true;
            UpdateCallLayout(ActualWidth, ActualHeight);
#if MODERN_TGCALLS
            ModernVideoHostLoaded?.Invoke();
#endif

            if (Routing == null)
            {
                Logs.PushDiagnostics.Write("voip.ui", "result=routing_skipped;reason=control_unavailable");
                return;
            }

            if (!ApiInfo.IsPhoneContractPresent)
            {
                Routing.Visibility = Visibility.Collapsed;
                Logs.PushDiagnostics.Write("voip.ui", "result=routing_skipped;reason=no_phone_contract");
                return;
            }

            try
            {
                _audioRoutingManager = AudioRoutingManager.GetDefault();
            }
            catch (Exception error)
            {
                Logs.PushDiagnostics.Write("voip.ui", $"result=routing_unavailable;hresult=0x{error.HResult:X8}");
            }
            if (_audioRoutingManager == null)
            {
                Routing.Visibility = Visibility.Collapsed;
                Logs.PushDiagnostics.Write("voip.ui", "result=routing_unavailable");
                return;
            }

            UpdateRoutingVisibility();
            _audioRoutingManager.AudioEndpointChanged += AudioEndpointChanged;
            Logs.PushDiagnostics.Write(
                "voip.ui",
                $"result=routing_ready;endpoint={_audioRoutingManager.GetAudioEndpoint()};available={_audioRoutingManager.AvailableAudioEndpoints}");

            // GetAudioEndpoint() reports Speakerphone on this handset while playout is
            // audibly in the earpiece, so the toggle began every call out of step with the
            // hardware and its first press appeared to do nothing. The starting endpoint is
            // asserted rather than merely read, which also matches how a voice call should
            // begin: in the earpiece, or a headset when one is connected.
            ApplyAudioEndpoint(_audioRoutingManager, SelectPrivateAudioEndpoint(_audioRoutingManager), "ready");
        }

        private void OnUnloaded(object sender, RoutedEventArgs e)
        {
            Debug.WriteLine("Unloaded");
            _isLoaded = false;
#if MODERN_TGCALLS
            ModernVideoHostUnloaded?.Invoke();
#endif

            if (_audioRoutingManager != null)
            {
                _audioRoutingManager.AudioEndpointChanged -= AudioEndpointChanged;
            }
        }

        public void Dispose()
        {
            if (_disposed)
            {
                return;
            }

            Logs.PushDiagnostics.Write("voip.ui", "stage=dispose_begin");
            _debugTimer.Stop();
            _durationTimer.Stop();
#if MODERN_TGCALLS
            ClearModernVideoOutputVisualCore(true);
            ClearModernVideoOutputVisualCore(false);
#endif

            if (_controller != null)
            {
                //_controller.CallStateChanged -= OnCallStateChanged;
                //_controller.SignalBarsChanged -= OnSignalBarsChanged;
                _controller = null;
            }

            if (_audioRoutingManager != null)
            {
                _audioRoutingManager.AudioEndpointChanged -= AudioEndpointChanged;
                _audioRoutingManager = null;
            }

            _disposed = true;
            Logs.PushDiagnostics.Write("voip.ui", "stage=dispose_end");
        }

        private void OnSizeChanged(object sender, SizeChangedEventArgs e)
        {
            UpdateCallLayout(e.NewSize.Width, e.NewSize.Height);
            ClampLocalVideoPreview();
        }

        private void UpdateCallLayout(double width, double height)
        {
            if (_disposed || CallPortrait == null)
            {
                return;
            }

            var compact = height < 400;
            CallPortrait.Width = CallPortrait.Height = compact ? Math.Max(52, Math.Min(88, height - 166))
                : Math.Max(96, Math.Min(148, width * 0.42));
            CallPortrait.Margin = new Thickness(0, 0, 0, compact ? 5 : 14);
            CallPortrait.Visibility = _remoteCameraActive ? Visibility.Collapsed : Visibility.Visible;
            CallDetailsPanel.VerticalAlignment = _remoteCameraActive ? VerticalAlignment.Top : VerticalAlignment.Center;
            CallDetailsPanel.Margin = _remoteCameraActive ? new Thickness(54, 12, 54, 0) : new Thickness(12, 10, 12, 6);
            FromLabel.FontSize = compact || _remoteCameraActive ? 23 : 30;
            FromLabel.MaxWidth = Math.Max(80, Math.Min(310, width - (_remoteCameraActive ? 112 : 48)));

            if (width > 0 && height > 0 && LocalVideoPanel != null)
            {
                var landscape = width > height;
                var aspectRatio = landscape ? 0.75 : 1.3;
                var preferredWidth = Math.Max(104, Math.Min(146, width * (landscape ? 0.25 : 0.38)));
                var availableHeight = Math.Max(52, height - LocalPreviewBottomClearance - (compact ? 54 : 125));
                LocalVideoPanel.Width = Math.Min(preferredWidth, availableHeight / aspectRatio);
                LocalVideoPanel.Height = LocalVideoPanel.Width * aspectRatio;
            }
        }

        private void ShowRemoteCamera(bool active)
        {
            _remoteCameraActive = active;
            RemoteVideo.Opacity = active ? 1 : 0;
            VideoTopShade.Visibility = VideoBottomShade.Visibility = active ? Visibility.Visible : Visibility.Collapsed;
            UpdateCallLayout(ActualWidth, ActualHeight);
        }

        private void LocalVideoPanel_PointerPressed(object sender, PointerRoutedEventArgs e)
        {
            if (_disposed || _localVideoPointerId != null)
            {
                return;
            }

            if (!LocalVideoDragHandle.CapturePointer(e.Pointer))
            {
                return;
            }

            _localVideoPointerId = e.Pointer.PointerId;
            _localVideoPointerPosition = e.GetCurrentPoint(this).Position;
            Logs.PushDiagnostics.Write("voip.video", "result=preview_drag;state=pressed");
            e.Handled = true;
        }

        private void LocalVideoPanel_PointerMoved(object sender, PointerRoutedEventArgs e)
        {
            if (_disposed || _localVideoPointerId != e.Pointer.PointerId)
            {
                return;
            }

            var position = e.GetCurrentPoint(this).Position;
            LocalVideoTransform.X += position.X - _localVideoPointerPosition.X;
            LocalVideoTransform.Y += position.Y - _localVideoPointerPosition.Y;
            _localVideoPointerPosition = position;
            ClampLocalVideoPreview();
            e.Handled = true;
        }

        private void LocalVideoPanel_PointerReleased(object sender, PointerRoutedEventArgs e)
        {
            CompleteLocalVideoPointer(e);
        }

        private void LocalVideoPanel_PointerCanceled(object sender, PointerRoutedEventArgs e)
        {
            CompleteLocalVideoPointer(e);
        }

        private void LocalVideoPanel_PointerCaptureLost(object sender, PointerRoutedEventArgs e)
        {
            if (_localVideoPointerId != e.Pointer.PointerId)
            {
                return;
            }

            _localVideoPointerId = null;
            if (!_disposed)
            {
                Logs.PushDiagnostics.Write("voip.video", "result=preview_drag;state=capture_lost");
                SnapLocalVideoPreview();
            }
        }

        private void CompleteLocalVideoPointer(PointerRoutedEventArgs e)
        {
            if (_localVideoPointerId != e.Pointer.PointerId)
            {
                return;
            }

            LocalVideoDragHandle.ReleasePointerCapture(e.Pointer);
            _localVideoPointerId = null;
            if (!_disposed)
            {
                Logs.PushDiagnostics.Write("voip.video", "result=preview_drag;state=released");
                SnapLocalVideoPreview();
            }
            e.Handled = true;
        }

        private void SnapLocalVideoPreview()
        {
            ClampLocalVideoPreview();
            var minimumX = GetMinimumLocalPreviewTranslationX();
            var minimumY = GetMinimumLocalPreviewTranslationY();
            LocalVideoTransform.X = minimumX < 0 && LocalVideoTransform.X < minimumX / 2 ? minimumX : 0;
            LocalVideoTransform.Y = minimumY < 0 && LocalVideoTransform.Y < minimumY / 2 ? minimumY : 0;
        }

        private void ClampLocalVideoPreview()
        {
            if (LocalVideoTransform == null || LocalVideoPanel == null ||
                ActualWidth <= 0 || ActualHeight <= 0 ||
                LocalVideoPanel.ActualWidth <= 0 || LocalVideoPanel.ActualHeight <= 0)
            {
                return;
            }

            LocalVideoTransform.X = Math.Max(
                GetMinimumLocalPreviewTranslationX(),
                Math.Min(0, LocalVideoTransform.X));
            LocalVideoTransform.Y = Math.Max(
                GetMinimumLocalPreviewTranslationY(),
                Math.Min(0, LocalVideoTransform.Y));
        }

        private double GetMinimumLocalPreviewTranslationX()
        {
            return Math.Min(
                0,
                LocalPreviewSideMargin - (ActualWidth - LocalVideoPanel.ActualWidth - LocalPreviewSideMargin));
        }

        private double GetMinimumLocalPreviewTranslationY()
        {
            return Math.Min(
                0,
                LocalPreviewTopClearance - (ActualHeight - LocalVideoPanel.ActualHeight - LocalPreviewBottomClearance));
        }

#if MODERN_TGCALLS
        public SpriteVisual CreateModernVideoOutputVisual(bool local)
        {
            if (_disposed || !_isLoaded || _compositor == null)
            {
                return null;
            }

            if (_call == null || (local && !_call.IsVideo && !_hasCameraControls))
            {
                Logs.PushDiagnostics.Write("voip.video", "result=preview_skipped;reason=audio_call");
                return null;
            }

            ClearModernVideoOutputVisual(local);
            var visual = _compositor.CreateSpriteVisual();
            visual.RelativeSizeAdjustment = new Vector2(1.0f, 1.0f);

            if (local)
            {
                _localVideoVisual = visual;
                ElementCompositionPreview.SetElementChildVisual(LocalVideo, visual);
                LocalVideoPanel.Visibility = Visibility.Visible;
            }
            else
            {
                _remoteVideoVisual = visual;
                ElementCompositionPreview.SetElementChildVisual(RemoteVideo, visual);
                RemoteVideo.Visibility = Visibility.Visible;
            }

            return visual;
        }

        public void ClearModernVideoOutputVisual(bool local)
        {
            if (_disposed)
            {
                return;
            }

            ClearModernVideoOutputVisualCore(local);
        }

        private void ClearModernVideoOutputVisualCore(bool local)
        {
            if (local)
            {
                if (LocalVideo != null)
                {
                    ElementCompositionPreview.SetElementChildVisual(LocalVideo, null);
                }
                _localVideoVisual = null;
                if (LocalVideoPanel != null)
                {
                    LocalVideoPanel.Visibility = Visibility.Collapsed;
                }
            }
            else
            {
                if (RemoteVideo != null)
                {
                    ElementCompositionPreview.SetElementChildVisual(RemoteVideo, null);
                }
                _remoteVideoVisual = null;
                if (RemoteVideo != null)
                {
                    RemoteVideo.Visibility = Visibility.Collapsed;
                    ShowRemoteCamera(false);
                }
            }
        }

        public Func<bool, bool> ModernLocalPreviewRequested { get; set; }
        public Action ModernVideoHostLoaded { get; set; }
        public Action ModernVideoHostUnloaded { get; set; }
        public bool IsVideoHostLoaded => !_disposed && _isLoaded;
        public bool CanAutoShowLocalPreview => !_disposed && _isLoaded && _videoSending && !_localPreviewManuallyToggled
            && LocalVideoPanel.Visibility != Visibility.Visible;

        public void EnableLocalPreviewButton()
        {
            if (!_disposed)
            {
                SelfPreview.IsChecked = LocalVideoPanel.Visibility == Visibility.Visible;
                SelfPreview.Visibility = Visibility.Visible;
            }
        }

        private void SelfPreview_Click(object sender, RoutedEventArgs e)
        {
            if (!_disposed)
            {
                _localPreviewManuallyToggled = true;
                ModernLocalPreviewRequested?.Invoke(LocalVideoPanel.Visibility != Visibility.Visible);
                SelfPreview.IsChecked = LocalVideoPanel.Visibility == Visibility.Visible;
            }
        }

        public void EnableModernVideoControls()
        {
            if (_disposed || _call == null || _call.State is CallStateHangingUp || _call.State is CallStateDiscarded ||
                _call.State is CallStateError)
            {
                return;
            }

            _hasCameraControls = true;
            VideoToggle.Visibility = Visibility.Visible;
            VideoToggle.IsEnabled = true;
            CallModeLabel.Text = Strings.Resources.VideoCall;
            CallModeIcon.UriSource = new Uri("ms-appx:///Assets/TelegramIos/ProfileVideo.png");
            UpdateCameraControls();
        }

        private void UpdateVideoRequestControl()
        {
            if (_hasCameraControls || _call == null)
            {
                return;
            }

            VideoToggle.Visibility = _modernEstablished && ModernVideoStartRequested != null
                ? Visibility.Visible : Visibility.Collapsed;
            VideoToggleLabel.Text = Strings.Resources.VoipStartVideo;
            Windows.UI.Xaml.Automation.AutomationProperties.SetName(VideoToggle, VideoToggleLabel.Text);
            ToolTipService.SetToolTip(VideoToggle, VideoToggleLabel.Text);
            SetCameraActionStyle(false);
        }

        public void OnModernVideoCaptureFailed()
        {
            if (_disposed)
            {
                return;
            }

            _videoSending = false;
            UpdateCameraControls();
            HideLocalPreviewWhenVideoIsOff();
            ToolTipService.SetToolTip(VideoToggle, Strings.Resources.VoipVideoUnavailable);
        }

        public void SetRemoteMicrophoneMuted(bool muted)
        {
            if (!_disposed)
            {
                RemoteMutedLabel.Visibility = muted ? Visibility.Visible : Visibility.Collapsed;
            }
        }

        public void SetRemoteCameraActive(bool active)
        {
            if (!_disposed)
            {
                ShowRemoteCamera(active);
            }
        }

        private void UpdateCameraControls()
        {
            var label = _videoSending ? Strings.Resources.VoipStopVideo : Strings.Resources.VoipStartVideo;
            VideoToggleLabel.Text = label;
            Windows.UI.Xaml.Automation.AutomationProperties.SetName(VideoToggle, label);
            ToolTipService.SetToolTip(VideoToggle, label);
            SetCameraActionStyle(_videoSending);
            Camera.Visibility = _videoSending ? Visibility.Visible : Visibility.Collapsed;
            Camera.IsEnabled = _videoSending && !_modernCameraSwitchPending;
            SelfPreview.IsEnabled = _videoSending;
        }

        private void SetCameraActionStyle(bool active)
        {
            CameraOffSlash.Visibility = active ? Visibility.Collapsed : Visibility.Visible;
            VideoToggle.Background = (Brush)Resources[active ? "CallControlBrush" : "CameraOffBackgroundBrush"];
            VideoToggle.Foreground = (Brush)Resources[active ? "CallControlForegroundBrush" : "CameraOffForegroundBrush"];
        }

        private void HideLocalPreviewWhenVideoIsOff()
        {
            if (!_videoSending && LocalVideoPanel.Visibility == Visibility.Visible)
            {
                ModernLocalPreviewRequested?.Invoke(false);
                SelfPreview.IsChecked = LocalVideoPanel.Visibility == Visibility.Visible;
            }
        }

        public void SetModernVideoCaptureDevice(string deviceId)
        {
            _modernCameraDeviceId = deviceId;
        }

        public void CompleteModernVideoCaptureDeviceSwitch(string deviceId, bool succeeded)
        {
            _modernCameraSwitchPending = false;
            Camera.IsEnabled = !_disposed && _videoSending;
            if (succeeded)
            {
                _modernCameraDeviceId = deviceId;
            }
        }

        private async void Camera_Click(object sender, RoutedEventArgs e)
        {
            if (_disposed || !_videoSending || _modernCameraSwitchPending || !Camera.IsEnabled)
            {
                Logs.PushDiagnostics.Write("voip.video", "result=camera_switch;state=pending");
                return;
            }

            _modernCameraSwitchPending = true;
            Camera.IsEnabled = false;
            var queued = false;
            try
            {
                var devices = await Windows.Devices.Enumeration.DeviceInformation.FindAllAsync(
                    Windows.Devices.Enumeration.DeviceClass.VideoCapture);
                if (_disposed)
                {
                    return;
                }

                var current = devices.FirstOrDefault(x => x.Id == _modernCameraDeviceId);
                var targetPanel = current?.EnclosureLocation?.Panel == Windows.Devices.Enumeration.Panel.Front
                    ? Windows.Devices.Enumeration.Panel.Back
                    : Windows.Devices.Enumeration.Panel.Front;
                var target = devices.FirstOrDefault(x =>
                        x.Id != _modernCameraDeviceId &&
                        x.EnclosureLocation?.Panel == targetPanel)
                    ?? devices.FirstOrDefault(x => x.Id != _modernCameraDeviceId);
                if (target == null)
                {
                    Logs.PushDiagnostics.Write("voip.video", "result=camera_switch;state=no_alternate_camera");
                    return;
                }

                var targetIsFront = target.EnclosureLocation?.Panel == Windows.Devices.Enumeration.Panel.Front;
                queued = ModernVideoDeviceRequested?.Invoke(target.Id, targetIsFront) == true;
                if (!queued)
                {
                    Logs.PushDiagnostics.Write("voip.video", "result=camera_switch;state=not_ready");
                    return;
                }

                Logs.PushDiagnostics.Write("voip.video", $"result=camera_switch;front={(targetIsFront ? 1 : 0)}");
            }
            catch (Exception error)
            {
                Logs.PushDiagnostics.Write(
                    "voip.video",
                    $"result=camera_switch;state=failed;hresult=0x{error.HResult:X8}");
            }
            finally
            {
                if (!queued)
                {
                    _modernCameraSwitchPending = false;
                    Camera.IsEnabled = !_disposed && _videoSending;
                }
            }
        }
#endif

        private async void VideoToggle_Click(object sender, RoutedEventArgs e)
        {
#if MODERN_TGCALLS
            var call = _call;
            if (!_disposed && _modernEstablished && !_hasCameraControls && call != null && ModernVideoStartRequested != null)
            {
                VideoToggle.IsEnabled = false;
                try
                {
                    if (!await ModernVideoStartRequested() && !_disposed && _call?.Id == call.Id)
                    {
                        await MessagePopup.ShowAsync(Strings.Resources.VoipVideoUnavailable, VideoToggleLabel.Text, Strings.Resources.OK);
                    }
                }
                finally
                {
                    if (!_disposed && _call?.Id == call.Id)
                    {
                        VideoToggle.IsEnabled = true;
                    }
                }
                return;
            }

            if (!_disposed && !_modernCameraSwitchPending && ModernVideoSendingRequested?.Invoke(!_videoSending) == true)
            {
                _videoSending = !_videoSending;
                UpdateCameraControls();
                HideLocalPreviewWhenVideoIsOff();
            }
#else
            await Task.CompletedTask;
#endif
        }

#if !MODERN_TGCALLS
        private void Camera_Click(object sender, RoutedEventArgs e)
        {
        }

        private void SelfPreview_Click(object sender, RoutedEventArgs e)
        {
        }
#endif

        public void Connect(VoIPControllerWrapper controller)
        {
            _controller = controller;

            // Let's avoid duplicated events
            _controller.CallStateChanged -= OnCallStateChanged;
            _controller.CallStateChanged += OnCallStateChanged;

            _controller.SignalBarsChanged -= OnSignalBarsChanged;
            _controller.SignalBarsChanged += OnSignalBarsChanged;

            _controller.SetMicMute(_isMuted);

            OnCallStateChanged(controller, controller.GetConnectionState());
            OnSignalBarsChanged(controller, controller.GetSignalBarsCount());
        }

        //private void CoreBar_IsVisibleChanged(CoreApplicationViewTitleBar sender, object args)
        //{
        //    Debug.WriteLine("TitleBar height: " + sender.Height);

        //    SmallEmojiLabel.Margin = new Thickness(sender.SystemOverlayLeftInset, 20, sender.SystemOverlayRightInset, 0);
        //}

        public void Update(Call call, DateTime started)
        {
            if (_disposed)
            {
                return;
            }

            if (_call?.Id != call.Id || !_modernEstablished)
            {
                _started = started;
            }
            if (_call?.Id != call.Id)
            {
                ShowRemoteCamera(false);
#if MODERN_TGCALLS
                _localPreviewManuallyToggled = false;
#endif
            }
#if MODERN_TGCALLS
            if (_call?.Id != call.Id)
            {
                _hasCameraControls = false;
                _videoSending = true;
                _localPreviewManuallyToggled = false;
                SetRemoteMicrophoneMuted(false);
            }
#endif
            _call = call;
            if (_endingCallId != call.Id)
            {
                _endingCallId = null;
                HangupButton.IsEnabled = true;
            }
            if (!(call.State is CallStatePending) || _acceptingCallId != call.Id)
            {
                _acceptingCallId = null;
            }
            AnswerButton.IsEnabled = !_acceptingCallId.HasValue;
            UpdateRoutingVisibility();
            CallModeLabel.Text = call.IsVideo ? Strings.Resources.VideoCall : Strings.Resources.ContactShortcutVoiceCall;
            CallModeIcon.UriSource = new Uri(call.IsVideo
                ? "ms-appx:///Assets/TelegramIos/ProfileVideo.png" : "ms-appx:///Assets/TelegramIos/ProfileCall.png");
            var connecting = call.State is CallStateExchangingKeys || _acceptingCallId.HasValue;
            CallProgress.IsActive = connecting;
            CallProgress.Visibility = connecting ? Visibility.Visible : Visibility.Collapsed;

#if MODERN_TGCALLS
            if (call.State is CallStateDiscarded || call.State is CallStateHangingUp || call.State is CallStateError)
            {
                _hasCameraControls = false;
                _videoSending = true;
                SetRemoteMicrophoneMuted(false);
                VideoToggle.Visibility = Visibility.Collapsed;
                Camera.Visibility = Visibility.Collapsed;
                SelfPreview.Visibility = Visibility.Collapsed;
                // CallsService releases the native sinks before detaching their visuals.
                LocalVideoPanel.Visibility = Visibility.Collapsed;
                ShowRemoteCamera(false);
            }
            else
            {
                UpdateVideoRequestControl();
            }
#endif

            //if (_state != call.State)
            //{
            //    Debug.WriteLine("[{0:HH:mm:ss.fff}] State changed in app: " + tuple.Item1, DateTime.Now);

            //    _state = tuple.Item1;
            //    StateLabel.Text = StateToLabel(tuple.Item1);

            //    if (tuple.Item1 == TLPhoneCallState.Established)
            //    {
            //        SignalBarsLabel.Visibility = Visibility.Visible;
            //        StartUpdatingCallDuration();

            //        if (_emojis != null)
            //        {
            //            for (int i = 0; i < _emojis.Length; i++)
            //            {
            //                var imageLarge = FindName($"LargeEmoji{i}") as Image;
            //                var source = Emoji.BuildUri(_emojis[i]);

            //                imageLarge.Source = new BitmapImage(new Uri(source));
            //            }
            //        }
            //    }
            //}

            //if (tuple.Item2 is TLPhoneCallRequested call)
            //{
            //}

            var user = _cacheService.GetUser(call.UserId);
            if (user != null)
            {
                var file = user.ProfilePhoto?.Big;
                var localPhoto = file?.Local;
                var photoPath = localPhoto?.IsDownloadingCompleted == true ? localPhoto.Path : null;
                if (photoPath != _avatarPath)
                {
                    _avatarPath = photoPath;
                    CallAvatarBrush.ImageSource = string.IsNullOrEmpty(photoPath) ? null :
                        new BitmapImage(new Uri("file:///" + photoPath)) { DecodePixelWidth = 288 };
                }
                if (string.IsNullOrEmpty(photoPath))
                {
                    AvatarFallback.Fill = PlaceholderHelper.GetBrush(user.Id);
                    if (localPhoto?.CanBeDownloaded == true && !localPhoto.IsDownloadingActive)
                    {
                        _protoService?.DownloadFile(file.Id, 1, 0);
                    }
                }

                FromLabel.Text = user.GetFullName();
                DescriptionLabel.Text = string.Format(Strings.Resources.CallEmojiKeyTooltip, user.FirstName);
            }

            if (call.State is CallStateReady ready && !ReferenceEquals(_emojis, ready.Emojis))
            {
                _emojis = ready.Emojis;
                var count = Math.Min(4, _emojis?.Count ?? 0);
                SmallEmojiLabel.Visibility = count == 4 ? Visibility.Visible : Visibility.Collapsed;
                for (int i = 0; i < count; i++)
                {
                    if (string.IsNullOrEmpty(_emojis[i]))
                    {
                        SmallEmojiLabel.Visibility = Visibility.Collapsed;
                        break;
                    }

                    var imageLarge = FindName($"LargeEmoji{i}") as Image;
                    var source = Emoji.BuildUri(_emojis[i]);
                    var imageSmall = FindName($"SmallEmoji{i}") as Image;
                    if (Uri.TryCreate(source, UriKind.Absolute, out var uri))
                    {
                        var image = new BitmapImage(uri);
                        imageLarge.Source = image;
                        imageSmall.Source = image;
                    }
                }
            }

            switch (call.State)
            {
                case CallStatePending pending:
                    if (call.IsOutgoing)
                    {
                        ResetUI();
                    }
                    else
                    {
                        Mute.Visibility = Visibility.Collapsed;
                        Camera.Visibility = Visibility.Collapsed;
                        AnswerLabel.Text = Strings.Resources.VoipAnswerCall;
                        EndLabel.Text = Strings.Resources.VoipDeclineCall;

                        Close.Visibility = Visibility.Collapsed;
                        Close.Margin = new Thickness();

                        Accept.Margin = new Thickness(0, 0, 6, 0);
                        Accept.Visibility = Visibility.Visible;

                        Discard.Margin = new Thickness(6, 0, 0, 0);
                        Discard.Visibility = Visibility.Visible;
                    }
                    break;
                case CallStateDiscarded discarded:
                    if (call.IsOutgoing && discarded.Reason is CallDiscardReasonDeclined)
                    {
                        Mute.Visibility = Visibility.Collapsed;
                        Camera.Visibility = Visibility.Collapsed;
                        AnswerLabel.Text = Strings.Resources.CallAgain;

                        Close.Margin = new Thickness(0, 0, 6, 0);
                        Close.Visibility = Visibility.Visible;

                        Accept.Margin = new Thickness(6, 0, 0, 0);
                        Accept.Visibility = Visibility.Visible;

                        Discard.Visibility = Visibility.Collapsed;
                        Discard.Margin = new Thickness();
                    }
                    break;
                default:
                    ResetUI();
                    break;
            }

            switch (call.State)
            {
                case CallStatePending pending:
                    StateLabel.Text = call.IsOutgoing
                        ? pending.IsReceived
                        ? Strings.Resources.VoipRinging
                        : pending.IsCreated
                        ? Strings.Resources.VoipWaiting
                        : Strings.Resources.VoipRequesting
                        : _acceptingCallId == call.Id ? Strings.Resources.VoipConnecting : Strings.Resources.VoipIncoming;
                    break;
                case CallStateExchangingKeys exchangingKeys:
                    StateLabel.Text = Strings.Resources.VoipExchangingKeys;
                    break;
                case CallStateReady readyState:
                    // TDLib has finished its part, but the transport is still being negotiated.
                    // Only the libtgvoip controller used to advance the label past this point,
                    // so without this the modern bridge leaves it on "exchanging keys" forever.
                    if (!_modernEstablished)
                    {
                        StateLabel.Text = Strings.Resources.VoipConnecting;
                    }
                    break;
                case CallStateHangingUp hangingUp:
                    _durationTimer.Stop();
                    _modernEstablished = false;
                    StateLabel.Text = Strings.Resources.VoipHangingUp;
                    break;
                case CallStateDiscarded discarded:
                    _durationTimer.Stop();
                    _modernEstablished = false;
                    StateLabel.Text = discarded.Reason is CallDiscardReasonDeclined
                        ? Strings.Resources.VoipBusy
                        : Strings.Resources.VoipCallEnded;
                    break;
            }
        }

        private void ResetUI()
        {
            Mute.Visibility = Visibility.Visible;
            EndLabel.Text = Strings.Resources.VoipEndCall;

            Close.Visibility = Visibility.Collapsed;
            Close.Margin = new Thickness();

            Accept.Visibility = Visibility.Collapsed;
            Accept.Margin = new Thickness();

            Discard.Margin = new Thickness();
            Discard.Visibility = Visibility.Visible;
        }

        private void UpdateRoutingVisibility()
        {
            Routing.Visibility = _audioRoutingManager != null
                && _call != null
                && (_call.IsOutgoing || !(_call.State is CallStatePending))
                && !(_call.State is CallStateDiscarded)
                ? Visibility.Visible : Visibility.Collapsed;
        }

        private void OnCallStateChanged(VoIPControllerWrapper sender, libtgvoip.CallState newState)
        {
            this.BeginOnUIThread(() =>
            {
                switch (newState)
                {
                    case libtgvoip.CallState.WaitInit:
                    case libtgvoip.CallState.WaitInitAck:
                        _state = newState;
                        StateLabel.Text = Strings.Resources.VoipConnecting;
                        break;
                    case libtgvoip.CallState.Established:
                        _state = newState;
                        StateLabel.Text = "00:00";

                        SignalBarsLabel.Visibility = Visibility.Visible;
                        StartUpdatingCallDuration();
                        break;
                    case libtgvoip.CallState.Failed:
                        switch (sender.GetLastError())
                        {
                            case libtgvoip.Error.Incompatible:
                            case libtgvoip.Error.Timeout:
                            case libtgvoip.Error.Unknown:
                                _state = newState;
                                StateLabel.Text = Strings.Resources.VoipFailed;
                                break;
                        }
                        break;
                }
            });
        }

        private void OnSignalBarsChanged(VoIPControllerWrapper sender, int newCount)
        {
            this.BeginOnUIThread(() =>
            {
                SetSignalBars(newCount);
            });
        }

        public void SetSignalBars(int count)
        {
            if (_disposed)
            {
                return;
            }

            for (int i = 1; i < 5; i++)
            {
                var bar = FindName($"Signal{i}") as Rectangle;
                if (bar != null)
                {
                    bar.Fill = Resources[count >= i ? "SignalBarForegroundBrush" : "SignalBarForegroundDisabledBrush"] as SolidColorBrush;
                }
            }
        }

#if MODERN_TGCALLS
        // Modern tgcalls replacement for OnCallStateChanged. CallsService routes the bridge's
        // transport state here because VoIPControllerWrapper, which used to drive this, is
        // never created when the modern engine is in use.
        public void UpdateModernTransportState(ModernCalls.CallState state)
        {
            this.BeginOnUIThread(() =>
            {
                if (_disposed)
                {
                    return;
                }

                switch (state)
                {
                    case ModernCalls.CallState.WaitInit:
                    case ModernCalls.CallState.WaitInitAck:
                        if (!_modernEstablished)
                        {
                            StateLabel.Text = Strings.Resources.VoipConnecting;
                            CallProgress.Visibility = Visibility.Visible;
                        }
                        break;
                    case ModernCalls.CallState.Reconnecting:
                        _modernEstablished = false;
                        _durationTimer.Stop();
                        StateLabel.Text = Strings.Resources.VoipReconnecting;
                        CallProgress.Visibility = Visibility.Visible;
                        UpdateVideoRequestControl();
                        break;
                    case ModernCalls.CallState.Established:
                        CallProgress.Visibility = Visibility.Collapsed;
                        if (!_modernEstablished)
                        {
                            _modernEstablished = true;
                            // VoIPService._callStarted is never reset between calls, so the
                            // value passed into Update() can belong to a previous call. Take
                            // the establishment time directly instead.
                            if (_modernConnectedAt == DateTime.MinValue)
                            {
                                _modernConnectedAt = DateTime.Now;
                            }
                            _started = _modernConnectedAt;
                            SignalBarsLabel.Visibility = Visibility.Visible;
                            DurationTimer_Tick(null, null);
                            StartUpdatingCallDuration();
                        }
                        UpdateVideoRequestControl();
                        break;
                    case ModernCalls.CallState.Failed:
                        _modernEstablished = false;
                        _durationTimer.Stop();
                        StateLabel.Text = Strings.Resources.VoipFailed;
                        CallProgress.Visibility = Visibility.Collapsed;
                        UpdateVideoRequestControl();
                        break;
                }
            });
        }
#endif

        private void StartUpdatingCallDuration()
        {
            _started = _started == DateTime.MinValue ? DateTime.Now : _started;
            _durationTimer.Start();
        }

        private void DurationTimer_Tick(object sender, object e)
        {
            if (_state == libtgvoip.CallState.Established || _modernEstablished)
            {
                var duration = DateTime.Now - _started;
                StateLabel.Text = duration.ToString(duration.TotalHours >= 1 ? "hh\\:mm\\:ss" : "mm\\:ss");
            }
            else
            {
                _durationTimer.Stop();
            }
        }

        private void SmallEmojiLabel_Tapped(object sender, TappedRoutedEventArgs e)
        {
            CallDetailsPanel.Visibility = Visibility.Collapsed;
            EmojifyPanel.Visibility = Visibility.Visible;
        }

        private void LargeEmojiLabel_Tapped(object sender, TappedRoutedEventArgs e)
        {
            EmojifyPanel.Visibility = Visibility.Collapsed;
            CallDetailsPanel.Visibility = Visibility.Visible;
        }

        private void Close_Click(object sender, RoutedEventArgs e)
        {
            _aggregator.Publish(new UpdateCall(new Call { State = new CallStateDiscarded { Reason = new CallDiscardReasonEmpty() } }));
        }

        private async void Accept_Click(object sender, RoutedEventArgs e)
        {
            var call = _call;
            if (call == null || _acceptingCallId.HasValue)
            {
                return;
            }

            var retry = call.IsOutgoing && call.State is CallStateDiscarded discarded && discarded.Reason is CallDiscardReasonDeclined;
            if (!retry && (call.IsOutgoing || !(call.State is CallStatePending)))
            {
                return;
            }

            _acceptingCallId = call.Id;
            AnswerButton.IsEnabled = false;
            StateLabel.Text = retry ? Strings.Resources.VoipRequesting : Strings.Resources.VoipConnecting;
            CallProgress.Visibility = Visibility.Visible;
            var accepted = false;
            try
            {
                var protocol = ModernTdlibCompatibility.CreateAudioCallProtocol();
                Function request = retry
                    ? ModernTdlibCompatibility.CreateCall(call.UserId, protocol, call.IsVideo)
                    : ModernTdlibCompatibility.CreateAcceptCall(call.Id, protocol);
                var response = await _protoService.SendAsync(request);
                ModernTdlibCompatibility.LogAudioCallRequestResult(retry ? "retry" : "accept", response);
                accepted = response != null && !(response is Telegram.Td.Api.Error);
                if (!accepted && !_disposed && _call?.Id == call.Id)
                {
                    StateLabel.Text = Strings.Resources.VoipFailed;
                }
            }
            catch (Exception ex)
            {
                ModernTdlibCompatibility.LogAudioCallRequestException("accept_exception", ex);
                if (!_disposed && _call?.Id == call.Id)
                {
                    StateLabel.Text = Strings.Resources.VoipFailed;
                }
            }
            finally
            {
                if (!accepted && !_disposed && _acceptingCallId == call.Id)
                {
                    _acceptingCallId = null;
                    AnswerButton.IsEnabled = true;
                    CallProgress.Visibility = Visibility.Collapsed;
                }
            }
        }

        private async void Hangup_Click(object sender, RoutedEventArgs e)
        {
            var call = _call;
            if (_disposed || call == null || _endingCallId == call.Id)
            {
                return;
            }

            _endingCallId = call.Id;
            HangupButton.IsEnabled = false;
            var relay = _controller?.GetPreferredRelayID() ?? 0;
            var duration = _state == libtgvoip.CallState.Established || _modernEstablished ? DateTime.Now - _started : TimeSpan.Zero;
            var accepted = false;
            try
            {
                var reply = await _protoService.SendAsync(
                    ModernTdlibCompatibility.CreateDiscardCall(call.Id, false, Math.Max(0, (int)duration.TotalSeconds), relay));
                accepted = reply is Ok;
                ModernTdlibCompatibility.LogAudioCallRequestResult("hangup", reply);
            }
            catch (Exception error)
            {
                ModernTdlibCompatibility.LogAudioCallRequestException("hangup", error);
            }
            finally
            {
                if (!accepted && !_disposed && _call?.Id == call.Id && _endingCallId == call.Id)
                {
                    _endingCallId = null;
                    HangupButton.IsEnabled = true;
                }
            }
        }

        private void Routing_Click(object sender, RoutedEventArgs e)
        {
            var routingManager = _audioRoutingManager;
            if (routingManager == null || Routing == null)
            {
                return;
            }

            // GlyphToggleButton suppresses the base OnToggle unless IsOneWay is false, and
            // this instance sets neither that nor an IsChecked binding, so the control does
            // not flip itself when clicked. The handler owns the checked state, and every
            // path below re-reads the endpoint afterwards so the glyph cannot drift away
            // from the endpoint actually in force.
            var requested = Routing.IsChecked == true
                ? SelectPrivateAudioEndpoint(routingManager)
                : AudioRoutingEndpoint.Speakerphone;

            ApplyAudioEndpoint(routingManager, requested, "toggle");
        }

        /// <summary>
        /// The endpoint a call falls back to when the loudspeaker is switched off: a
        /// connected headset if there is one, otherwise the earpiece.
        /// </summary>
        private static AudioRoutingEndpoint SelectPrivateAudioEndpoint(AudioRoutingManager manager)
        {
            return manager.AvailableAudioEndpoints.HasFlag(AvailableAudioRoutingEndpoints.Bluetooth)
                ? AudioRoutingEndpoint.Bluetooth
                : AudioRoutingEndpoint.Earpiece;
        }

        /// <summary>
        /// Applies a routing request and reconciles the toggle with the endpoint the
        /// platform actually reports afterwards. The request is never assumed to have
        /// succeeded: a switch that is silently refused is the failure being chased, and
        /// it is only visible by reading the endpoint back.
        /// </summary>
        private void ApplyAudioEndpoint(AudioRoutingManager manager, AudioRoutingEndpoint requested, string stage)
        {
            AudioRoutingEndpoint actual;

            try
            {
                manager.SetAudioEndpoint(requested);
                actual = manager.GetAudioEndpoint();
            }
            catch (Exception ex)
            {
                Logs.PushDiagnostics.Write(
                    "voip.ui",
                    $"result=routing_failed;stage={stage};requested={requested}" +
                    $";error={Logs.PushDiagnostics.SanitizeErrorMessage(ex.Message)}");
                return;
            }

#if MODERN_TGCALLS
            var nativeQueued = false;
            if (requested == AudioRoutingEndpoint.Earpiece || requested == AudioRoutingEndpoint.Speakerphone)
            {
                nativeQueued = ModernAudioOutputEndpointRequested?.Invoke(
                    requested == AudioRoutingEndpoint.Speakerphone) == true;
                _modernAudioOutputSpeakerphone = nativeQueued
                    ? requested == AudioRoutingEndpoint.Speakerphone
                    : (bool?)null;
            }
#endif

            if (Routing != null)
            {
#if MODERN_TGCALLS
                Routing.IsChecked = nativeQueued
                    ? requested == AudioRoutingEndpoint.Speakerphone
                    : actual == AudioRoutingEndpoint.Speakerphone;
#else
                Routing.IsChecked = actual == AudioRoutingEndpoint.Speakerphone;
#endif
            }

            Logs.PushDiagnostics.Write(
                "voip.ui",
                $"result=routing_changed;stage={stage};requested={requested};actual={actual}" +
                $";available={manager.AvailableAudioEndpoints}"
#if MODERN_TGCALLS
                + $";native_queued={(nativeQueued ? 1 : 0)}"
#endif
                );
        }

        private bool _isMuted;
        public bool IsMuted
        {
            get
            {
                return _isMuted;
            }
            set
            {
                _isMuted = value;
                if (MuteActionLabel != null && Mute != null)
                {
                    var label = value ? Strings.Resources.VoipUnmute : Strings.Resources.VoipMute;
                    MuteActionLabel.Text = label;
                    Windows.UI.Xaml.Automation.AutomationProperties.SetName(Mute, label);
                }

                if (_controller != null)
                {
                    _controller.SetMicMute(value);
                }
#if MODERN_TGCALLS
                else
                {
                    // The modern bridge owns the microphone instead of VoIPControllerWrapper,
                    // and CallsService owns the session, so the toggle is forwarded there.
                    ModernMuteRequested?.Invoke(value);
                }
#endif
            }
        }

#if MODERN_TGCALLS
        private bool _modernCameraSwitchPending;
        private bool _hasCameraControls;
        private bool _localPreviewManuallyToggled;
        private bool _videoSending = true;
        public Func<bool, bool> ModernVideoSendingRequested { get; set; }
        public Func<Task<bool>> ModernVideoStartRequested { get; set; }
        /// <summary>
        /// Supplied by CallsService so the mute toggle can reach the modern tgcalls session.
        /// </summary>
        public Action<bool> ModernMuteRequested { get; set; }

        /// <summary>
        /// Supplied by CallsService to select a physical earpiece or loudspeaker through
        /// the active modern TgCalls session when AudioRoutingManager rejects the request.
        /// A true return means the native media queue accepted the selection.
        /// </summary>
        public Func<bool, bool> ModernAudioOutputEndpointRequested { get; set; }

        public Func<string, bool, bool> ModernVideoDeviceRequested { get; set; }
#endif

        private async void AudioEndpointChanged(AudioRoutingManager sender, object args)
        {
            if (_disposed)
            {
                return;
            }

            await Dispatcher.RunAsync(Windows.UI.Core.CoreDispatcherPriority.Normal, () =>
            {
                if (!_disposed && Routing != null && sender != null)
                {
#if MODERN_TGCALLS
                    Routing.IsChecked = _modernAudioOutputSpeakerphone
                        ?? sender.GetAudioEndpoint() == AudioRoutingEndpoint.Speakerphone;
#else
                    Routing.IsChecked = sender.GetAudioEndpoint() == AudioRoutingEndpoint.Speakerphone;
#endif
                }
            });
        }

        private void DebugString_Tapped(object sender, TappedRoutedEventArgs e)
        {
            if (_debugTapped == 9)
            {
                _debugTapped = 0;
                ShowDebugString();
            }
            else
            {
                _debugTapped++;
            }
        }

        private async void ShowDebugString()
        {
            if (_controller == null)
            {
                return;
            }

            var debug = _controller.GetDebugString();
            var version = VoIPControllerWrapper.GetVersion();

            var text = new TextBlock();
            text.Text = debug;
            text.Margin = new Thickness(12, 16, 12, 0);
            text.Style = Application.Current.Resources["BodyTextBlockStyle"] as Style;

            var scroll = new ScrollViewer();
            scroll.VerticalScrollBarVisibility = ScrollBarVisibility.Auto;
            scroll.VerticalScrollMode = ScrollMode.Auto;
            scroll.Content = text;

            var dialog = new ContentPopup();
            dialog.Title = $"libtgvoip v{version}";
            dialog.Content = scroll;
            dialog.PrimaryButtonText = "OK";
            dialog.Closed += (s, args) =>
            {
                _debugDialog = null;
                _debugTimer.Stop();
            };

            _debugDialog = dialog;
            _debugTimer.Start();

            await dialog.ShowQueuedAsync();
        }

        private void DebugTimer_Tick(object sender, object e)
        {
            if (_debugDialog == null || _controller == null)
            {
                _debugTimer.Stop();
                return;
            }

            if (_debugDialog.Content is ScrollViewer scroll && scroll.Content is TextBlock text)
            {
                text.Text = _controller.GetDebugString();
            }
        }
    }
}
