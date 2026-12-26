using Microsoft.Graphics.Canvas.Effects;
using System;
using System.Numerics;
using Telegram.Td.Api;
using Khoilegram.Common;
using Khoilegram.Controls.Brushes;
using Khoilegram.Services;
using Khoilegram.Views;
using Windows.UI.Composition;
using Windows.UI.Xaml;
using Windows.UI.Xaml.Controls;
using Windows.UI.Xaml.Hosting;
using Windows.UI.Xaml.Media;
using Windows.UI.Xaml.Media.Imaging;
using Windows.UI.Xaml.Shapes;

namespace Khoilegram.Controls.Chats
{
    public class ChatBackgroundPresenter : Grid, IHandle<Khoilegram.Services.UpdateSelectedBackground>
    {
        private int _session;
        private IProtoService _protoService;
        private IEventAggregator _aggregator;

        private Background _oldBackground = new Background();
        private bool? _oldDark;

        private Rectangle _imageBackground;
        private Rectangle _colorBackground;

        private SpriteVisual _blurVisual;
        private CompositionEffectBrush _blurBrush;

        private Visual _motionVisual;
        private Compositor _compositor;

        private readonly BackgroundParallaxEffect _parallaxEffect;
        private readonly DisposableMutex _motionLock = new DisposableMutex();
        private bool _wallpaperLoaded;
        private bool _motionRegistered;

        public ChatBackgroundPresenter()
        {
            _parallaxEffect = new BackgroundParallaxEffect();
            _imageBackground = new Rectangle();
            _colorBackground = new Rectangle();
            _colorBackground.SizeChanged += OnSizeChanged;

            Children.Add(_colorBackground);
            Children.Add(_imageBackground);
            _motionVisual = ElementCompositionPreview.GetElementVisual(_colorBackground);
            _compositor = _motionVisual?.Compositor;
            if (_compositor != null)
            {
                ElementCompositionPreview.GetElementVisual(this).Clip = _compositor.CreateInsetClip();
            }


            RegisterPropertyChangedCallback(OpacityProperty, OnOpacityChanged);
            Loaded += (sender, args) =>
            {
                _wallpaperLoaded = true;
                SettingsService.Current.Appearance.EffectsModeChanged += EffectsModeChanged;
                RefreshWallpaperEffects();
            };
            Unloaded += (sender, args) =>
            {
                _wallpaperLoaded = false;
                SettingsService.Current.Appearance.EffectsModeChanged -= EffectsModeChanged;
                UpdateMotion();
                UpdateBlurred(false);
            };
        }

        private void EffectsModeChanged(object sender, EventArgs e)
        {
            this.BeginOnUIThread(RefreshWallpaperEffects);
        }

        private void RefreshWallpaperEffects()
        {
            UpdateMotion();
            UpdateBlurred(_oldBackground?.Type is BackgroundTypeWallpaper wallpaper && wallpaper.IsBlurred);
        }

        private void OnOpacityChanged(DependencyObject sender, DependencyProperty dp)
        {
            UpdateMotion();
        }

        private void OnParallaxChanged(object sender, (int x, int y) e)
        {
            this.BeginOnUIThread(() =>
            {
                if (_motionRegistered && WantsMotion)
                {
                    _motionVisual.Offset = new Vector3(e.x, e.y, 0);
                }
            });
        }

        private void OnSizeChanged(object sender, SizeChangedEventArgs e)
        {
            if (_motionVisual == null) return;

            _motionVisual.Size = e.NewSize.ToVector2();
            if (_motionRegistered)
            {
                ApplyMotionLayout(e.NewSize.Width, e.NewSize.Height);
            }
        }

        public void Handle(Khoilegram.Services.UpdateSelectedBackground update)
        {
            this.BeginOnUIThread(() =>
            {
                if (update.ForDarkTheme == SettingsService.Current.Appearance.IsDarkTheme())
                {
                    Update(_session, _protoService.SelectedBackground, update.ForDarkTheme);
                }
            });
        }

        public void Update(int session, IProtoService protoService, IEventAggregator aggregator)
        {
            _session = session;
            _protoService = protoService;
            _aggregator = aggregator;

            aggregator.Subscribe(this);
            //Update(session, settings.Wallpaper);
            Update(session, protoService.SelectedBackground, SettingsService.Current.Appearance.IsDarkTheme());
        }

        private void Update(int session, Background background, bool dark)
        {
            if (BackgroundEquals(_oldBackground, background) && _oldDark == dark)
            {
                return;
            }

            _oldBackground = background;
            _oldDark = dark;

            if (background == null)
            {
                UpdateBlurred(false);

                Background = null;
                _colorBackground.Opacity = 1;

                if (SettingsService.Current.Appearance.IsLightTheme())
                {
                    _colorBackground.Fill = new TiledBrush { Source = new Uri("ms-appx:///Assets/Images/DefaultBackground.theme-light.png") };
                }
                else
                {
                    _colorBackground.Fill = new TiledBrush { Source = new Uri("ms-appx:///Assets/Images/DefaultBackground.theme-dark.png") };
                }
            }
            else if (background.Type is BackgroundTypeFill typeFill)
            {
                UpdateBlurred(false);

                Background = typeFill.ToBrush();
                _colorBackground.Opacity = 1;
                _colorBackground.Fill = null;
            }
            else if (background.Type is BackgroundTypePattern typePattern)
            {
                UpdateBlurred(false);

                Background = typePattern.ToBrush();
                _colorBackground.Opacity = typePattern.Intensity / 100d;

                var document = background.Document.DocumentValue;
                if (document.Local.IsDownloadingCompleted)
                {
                    if (string.Equals(background.Document.MimeType, "application/x-tgwallpattern", StringComparison.OrdinalIgnoreCase))
                    {
                        _colorBackground.Fill = new TiledBrush { SvgSource = PlaceholderHelper.GetVectorSurface(null, document, typePattern.GetForeground()) };
                    }
                    else
                    {
                        _colorBackground.Fill = new ImageBrush { ImageSource = PerformanceManager.CreateDownsampledBitmap(document.Local.Path, PerformanceManager.WallpaperMaxEdgePx), AlignmentX = AlignmentX.Center, AlignmentY = AlignmentY.Center, Stretch = Stretch.UniformToFill };
                    }
                }
            }
            else if (background.Type is BackgroundTypeWallpaper typeWallpaper)
            {
                UpdateBlurred(typeWallpaper.IsBlurred);

                Background = null;
                _colorBackground.Opacity = 1;

                var document = background.Document.DocumentValue;
                if (document.Local.IsDownloadingCompleted)
                {
                    _colorBackground.Fill = new ImageBrush { ImageSource = PerformanceManager.CreateDownsampledBitmap(document.Local.Path, PerformanceManager.WallpaperMaxEdgePx), AlignmentX = AlignmentX.Center, AlignmentY = AlignmentY.Center, Stretch = Stretch.UniformToFill };
                }
            }
            UpdateMotion();
        }

        private bool BackgroundEquals(Background prev, Background next)
        {
            return Equals(prev, next);

            if (prev == null)
            {
                return false;
            }

            if (prev.Type is BackgroundTypeFill prevFill && next.Type is BackgroundTypeFill nextFill)
            {

            }
            else if (prev.Type is BackgroundTypePattern prevPattern && next.Type is BackgroundTypePattern nextPattern)
            {

            }
            else if (prev.Type is BackgroundTypeWallpaper prevWallpaper && next.Type is BackgroundTypeWallpaper nextWallpaper)
            {

            }
        }

        private bool WantsMotion => _wallpaperLoaded && _motionVisual != null &&
            Opacity > 0 && (_oldBackground?.IsMoving() ?? false) &&
            !SettingsService.Current.Appearance.ReduceEffects;

        private void ApplyMotionLayout(double width, double height)
        {
            if (width <= 0 || height <= 0) return;

            _motionVisual.CenterPoint = new Vector3((float)width / 2, (float)height / 2, 0);
            _motionVisual.Scale = new Vector3(_parallaxEffect.getScale(width, height));
        }

        private async void UpdateMotion()
        {
            try
            {
                using (await _motionLock.WaitAsync())
                {
                    if (WantsMotion && !_motionRegistered && await _parallaxEffect.IsSupportedAsync() && WantsMotion)
                    {
                        await _parallaxEffect.RegisterAsync(OnParallaxChanged);
                        _motionRegistered = true;
                    }

                    if (_motionRegistered && WantsMotion)
                    {
                        ApplyMotionLayout(ActualWidth, ActualHeight);
                    }
                    else if (_motionRegistered)
                    {
                        await _parallaxEffect.UnregisterAsync(OnParallaxChanged);
                        _motionRegistered = false;
                        _motionVisual.CenterPoint = Vector3.Zero;
                        _motionVisual.Scale = Vector3.One;
                        _motionVisual.Offset = Vector3.Zero;
                    }
                }
            }
            catch (Exception ex)
            {
                Logs.PushDiagnostics.WriteException("wallpaper.motion", ex);
            }
        }

        private void UpdateBlurred(bool enabled)
        {
            var applyBlur = enabled && _compositor != null && !SettingsService.Current.Appearance.ReduceEffects;
            if (applyBlur == (_blurVisual != null))
            {
                return;
            }

            if (applyBlur)
            {
                var graphicsEffect = new GaussianBlurEffect
                {
                    Name = "Blur",
                    BlurAmount = 12,
                    BorderMode = EffectBorderMode.Hard,
                    Source = new CompositionEffectSourceParameter("backdrop")
                };

                var effectFactory = _compositor.CreateEffectFactory(graphicsEffect, new[] { "Blur.BlurAmount" });
                var effectBrush = effectFactory.CreateBrush();
                var backdrop = _compositor.CreateBackdropBrush();
                effectBrush.SetSourceParameter("backdrop", backdrop);

                _blurBrush = effectBrush;
                _blurVisual = _compositor.CreateSpriteVisual();
#if MODERN_TDLIB
                DropShadowEx.SetRelativeSize(_blurVisual, _imageBackground);
#else
                _blurVisual.RelativeSizeAdjustment = Vector2.One;
#endif
                _blurVisual.Brush = _blurBrush;

                ElementCompositionPreview.SetElementChildVisual(_imageBackground, _blurVisual);
            }
            else
            {
                ElementCompositionPreview.SetElementChildVisual(_imageBackground, null);

                _blurBrush?.Dispose();
                _blurBrush = null;

                _blurVisual?.Dispose();
                _blurVisual = null;
            }
        }
    }
}
