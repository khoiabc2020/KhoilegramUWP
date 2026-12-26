using Microsoft.Graphics.Canvas;
using Microsoft.Graphics.Canvas.UI;
using Microsoft.Graphics.Canvas.UI.Xaml;
using System;
using System.IO;
using System.Diagnostics;
using System.Linq;
using System.Threading.Tasks;
using Khoilegram.Common;
using Unigram.Native;
using Windows.Foundation;
using Windows.Graphics.DirectX;
using Windows.Storage;
using Windows.UI.Xaml;
using Windows.UI.Xaml.Controls;
using Windows.UI.Xaml.Media;

namespace Khoilegram.Controls
{
    [TemplatePart(Name = "Canvas", Type = typeof(CanvasControl))]
    [TemplatePart(Name = "Thumbnail", Type = typeof(Image))]
    public class AnimationView : Control
    {
        private readonly object _animationGate = new object();
        private CanvasControl _canvas;
        private bool _resourcesCreated;
        private int _loadVersion;
        private CanvasBitmap _bitmap;

        private Image _thumbnail;
        private bool? _hideThumbnail;

        private string _source;
        private string _filePath;
        private long _nextFrameAt;
        private static readonly Lazy<bool> SupportsGif = new Lazy<bool>(VideoAnimation.CanPlayGif);

        internal static bool CanPlayGif => SupportsGif.Value;
        internal event EventHandler FirstFrameDrawn;
        internal event EventHandler PlaybackFailed;

        internal void SetFileSource(string path)
        {
            _filePath = path;
            OnSourceChanged(path, _source);
        }
        private VideoAnimation _animation;

        private bool _shouldPlay;

        private bool _isLoopingEnabled = true;

        private LoopThread _thread = LoopThreadPool.Animations.Get();
        private bool _subscribed;

        public AnimationView()
        {
            DefaultStyleKey = typeof(AnimationView);
        }

        protected override void OnApplyTemplate()
        {
            base.OnApplyTemplate();

            _canvas = GetTemplateChild("Canvas") as CanvasControl;
            if (_canvas == null)
            {
                Logs.PushDiagnostics.Write("media.animation", "result=canvas_missing");
                PlaybackFailed?.Invoke(this, EventArgs.Empty);
                return;
            }

            _canvas.CreateResources += OnCreateResources;
            _canvas.Draw += OnDraw;
            _canvas.Unloaded += OnUnloaded;
            _thumbnail = GetTemplateChild("Thumbnail") as Image;

            OnSourceChanged(_filePath ?? UriToPath(Source), _source);
        }

        public void Dispose()
        {
            _loadVersion++;
            _source = null;
            ClearAnimation();
        }

        private void ClearAnimation()
        {
            lock (_animationGate)
            {
                _animation?.Dispose();
                _animation = null;
                _bitmap?.Dispose();
                _bitmap = null;
                _hideThumbnail = null;
                _nextFrameAt = 0;
            }
        }

        private void OnUnloaded(object sender, RoutedEventArgs e)
        {
            if (sender is CanvasControl canvas && ReferenceEquals(canvas, _canvas))
            {
                Subscribe(false);

                canvas.CreateResources -= OnCreateResources;
                canvas.Draw -= OnDraw;
                canvas.Unloaded -= OnUnloaded;
                _resourcesCreated = false;
                _canvas = null;
                canvas.RemoveFromVisualTree();

                Dispose();
            }
        }

        private void OnTick(object sender, EventArgs args)
        {
            try
            {
                Invalidate();
            }
            catch (Exception ex)
            {
                Logs.PushDiagnostics.Write("media.animation", $"result=render_failed;hresult=0x{ex.HResult:X8}");
                _ = Dispatcher.RunIdleAsync(idle =>
                {
                    Subscribe(false);
                    PlaybackFailed?.Invoke(this, EventArgs.Empty);
                });
            }
        }

        private void OnInvalidate(object sender, EventArgs e)
        {
            _canvas?.Invalidate();
        }

        [ThreadStatic]
        private static byte[] _emptyPixels;

        private void OnCreateResources(CanvasControl sender, CanvasCreateResourcesEventArgs args)
        {
            _resourcesCreated = true;
            if (!string.IsNullOrEmpty(_source))
            {
                args.TrackAsyncAction(LoadCanvasAsync(sender, _source).AsAsyncAction());
            }
        }

        private async Task LoadCanvasAsync(CanvasControl canvas, string source)
        {
            var version = ++_loadVersion;
            var extension = Path.GetExtension(source);
            VideoAnimation animation = null;
            CanvasBitmap bitmap = null;
            var stage = "decoder_open";
            try
            {
                animation = await Task.Run(() => VideoAnimation.LoadFromFile(source, false, true));
                if (!ReferenceEquals(canvas, _canvas) || version != _loadVersion)
                {
                    return;
                }
                if (animation == null)
                {
                    Logs.PushDiagnostics.Write("media.animation", $"result=decoder_unavailable;extension={extension}");
                    PlaybackFailed?.Invoke(this, EventArgs.Empty);
                    return;
                }

                stage = "canvas_create";
                var byteCount = checked(animation.PixelWidth * animation.PixelHeight * 4);
                var pixels = _emptyPixels;
                if (pixels == null || pixels.Length != byteCount)
                {
                    pixels = new byte[byteCount];
                    _emptyPixels = byteCount <= 1024 * 1024 ? pixels : null;
                }

                bitmap = CanvasBitmap.CreateFromBytes(canvas.Device, pixels, animation.PixelWidth,
                    animation.PixelHeight, DirectXPixelFormat.B8G8R8A8UIntNormalized);
                ClearAnimation();
                lock (_animationGate)
                {
                    _bitmap = bitmap;
                    _animation = animation;
                    bitmap = null;
                    animation = null;
                }

                Logs.PushDiagnostics.Write("media.animation", $"result=canvas_ready;extension={extension}");
                if (_shouldPlay)
                {
                    Play();
                }
                if (!_subscribed)
                {
                    Invalidate();
                    canvas.Invalidate();
                }
            }
            catch (Exception error)
            {
                Logs.PushDiagnostics.Write("media.animation", $"result={stage}_failed;extension={extension};hresult=0x{error.HResult:X8}");
                if (version == _loadVersion && ReferenceEquals(canvas, _canvas))
                    PlaybackFailed?.Invoke(this, EventArgs.Empty);
            }
            finally
            {
                bitmap?.Dispose();
                animation?.Dispose();
            }
        }

        private void OnDraw(CanvasControl sender, CanvasDrawEventArgs args)
        {
            var drawnFirstFrame = false;
            lock (_animationGate)
            {
                if (_animation == null || _bitmap == null || _hideThumbnail == null)
                {
                    return;
                }

                var width = _animation.PixelWidth;
                var height = _animation.PixelHeight;
                var scale = Math.Min(sender.Size.Width / width, sender.Size.Height / height);
                var targetWidth = width * scale;
                var targetHeight = height * scale;
                args.DrawingSession.DrawImage(_bitmap, new Rect((sender.Size.Width - targetWidth) / 2,
                    (sender.Size.Height - targetHeight) / 2, targetWidth, targetHeight));

                drawnFirstFrame = _hideThumbnail == true;
                if (drawnFirstFrame)
                {
                    _hideThumbnail = false;
                }
            }

            if (drawnFirstFrame)
            {
                if (_thumbnail != null)
                {
                    _thumbnail.Opacity = 0;
                }
                Logs.PushDiagnostics.Write("media.animation", $"result=first_draw;extension={Path.GetExtension(_source)}");
                FirstFrameDrawn?.Invoke(this, EventArgs.Empty);
            }
        }

        public void Invalidate()
        {
            lock (_animationGate)
            {
                if (_animation == null || _canvas == null || _bitmap == null)
                {
                    return;
                }

                var now = Stopwatch.GetTimestamp();
                if (now < _nextFrameAt || _animation.RenderSync(_bitmap, false) == 0)
                {
                    return;
                }

                if (_hideThumbnail == null)
                {
                    _hideThumbnail = true;
                    Logs.PushDiagnostics.Write("media.animation", $"result=first_frame;extension={Path.GetExtension(_source)}");
                }

                var delay = _animation.FrameDelay;
                if (delay > 0)
                {
                    var ticks = Stopwatch.Frequency * delay / 1000;
                    _nextFrameAt = (_nextFrameAt == 0 ? now : Math.Max(now - ticks / 2, _nextFrameAt)) + ticks;
                }
            }
        }

        private void OnSourceChanged(Uri newValue, Uri oldValue)
        {
            OnSourceChanged(UriToPath(newValue), UriToPath(oldValue));
        }

        private void OnSourceChanged(string newValue, string oldValue)
        {
            var canvas = _canvas;
            if (canvas == null || string.Equals(newValue, _source, StringComparison.OrdinalIgnoreCase))
            {
                return;
            }

            _loadVersion++;
            _source = newValue;
            ClearAnimation();
            Subscribe(false);

            if (_thumbnail != null)
            {
                _thumbnail.Opacity = 1;
            }
            if (string.IsNullOrEmpty(newValue))
            {
                return;
            }

            if (AutoPlay || _shouldPlay)
            {
                _shouldPlay = false;
                Subscribe(true);
            }
            if (_resourcesCreated)
            {
                _ = LoadCanvasAsync(canvas, newValue);
            }
        }

        public void Play()
        {
            if (_canvas == null || _animation == null)
            {
                _shouldPlay = true;
                return;
            }

            _shouldPlay = false;
            lock (_animationGate)
            {
                _nextFrameAt = 0;
            }
            Subscribe(true);
        }

        public void Pause()
        {
            _shouldPlay = false;
            if (_canvas != null)
            {
                Subscribe(false);
            }
        }

        private void Subscribe(bool subscribe)
        {
            _subscribed = subscribe;

            _thread.Tick -= OnTick;
            LoopThread.Animations.Invalidate -= OnInvalidate;

            if (subscribe)
            {
                _thread.Tick += OnTick;
                LoopThread.Animations.Invalidate += OnInvalidate;
            }
        }

        private string UriToPath(Uri uri)
        {
            if (uri == null)
            {
                return null;
            }

            switch (uri.Scheme)
            {
                case "ms-appx":
                    return Path.Combine(uri.Segments.Select(x => x.Trim('/')).ToArray());
                case "ms-appdata":
                    switch (uri.Host)
                    {
                        case "local":
                            return Path.Combine(new[] { ApplicationData.Current.LocalFolder.Path }.Union(uri.Segments.Select(x => x.Trim('/'))).ToArray());
                        case "temp":
                            return Path.Combine(new[] { ApplicationData.Current.TemporaryFolder.Path }.Union(uri.Segments.Select(x => x.Trim('/'))).ToArray());
                    }
                    break;
                case "file":
                    return uri.LocalPath;
            }

            return null;
        }

        #region IsLoopingEnabled

        public bool IsLoopingEnabled
        {
            get { return (bool)GetValue(IsLoopingEnabledProperty); }
            set { SetValue(IsLoopingEnabledProperty, value); }
        }

        public static readonly DependencyProperty IsLoopingEnabledProperty =
            DependencyProperty.Register("IsLoopingEnabled", typeof(bool), typeof(AnimationView), new PropertyMetadata(true, OnLoopingEnabledChanged));

        private static void OnLoopingEnabledChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
        {
            ((AnimationView)d)._isLoopingEnabled = (bool)e.NewValue;
        }

        #endregion

        #region AutoPlay

        public bool AutoPlay
        {
            get { return (bool)GetValue(AutoPlayProperty); }
            set { SetValue(AutoPlayProperty, value); }
        }

        public static readonly DependencyProperty AutoPlayProperty =
            DependencyProperty.Register("AutoPlay", typeof(bool), typeof(AnimationView), new PropertyMetadata(true));

        #endregion

        #region Source

        public Uri Source
        {
            get { return (Uri)GetValue(SourceProperty); }
            set { SetValue(SourceProperty, value); }
        }

        public static readonly DependencyProperty SourceProperty =
            DependencyProperty.Register("Source", typeof(Uri), typeof(AnimationView), new PropertyMetadata(null, OnSourceChanged));

        private static void OnSourceChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
        {
            ((AnimationView)d).OnSourceChanged((Uri)e.NewValue, (Uri)e.OldValue);
        }

        #endregion

        #region Thumbnail

        public ImageSource Thumbnail
        {
            get { return (ImageSource)GetValue(ThumbnailProperty); }
            set { SetValue(ThumbnailProperty, value); }
        }

        public static readonly DependencyProperty ThumbnailProperty =
            DependencyProperty.Register("Thumbnail", typeof(ImageSource), typeof(AnimationView), new PropertyMetadata(null));

        #endregion

    }
}
