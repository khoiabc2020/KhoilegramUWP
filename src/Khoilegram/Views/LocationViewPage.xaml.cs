using System;
using System.Globalization;
using System.Linq;
using System.Net;
using System.Threading;
using Khoilegram.Common;
using Khoilegram.Navigation;
using Khoilegram.Navigation.Services;
using Khoilegram.Services;
using Telegram.Td.Api;
using Windows.Devices.Geolocation;
using Windows.Foundation;
using Windows.Services.Maps;
using Windows.UI;
using Windows.UI.Xaml;
using Windows.UI.Xaml.Controls;
using Windows.UI.Xaml.Controls.Maps;
using Windows.UI.Xaml.Media;
using Windows.UI.Xaml.Navigation;
using Windows.UI.Xaml.Shapes;

namespace Khoilegram.Views
{
    public sealed class LocationViewArgs
    {
        public Location Location { get; set; }
        public string Title { get; set; }
        public string Subtitle { get; set; }
        public User SenderUser { get; set; }
        public Chat SenderChat { get; set; }
        public IProtoService ProtoService { get; set; }
    }

    public sealed partial class LocationViewPage : Page
    {
        private static LocationViewArgs _pendingArgs;
        private LocationViewArgs _args;
        private CancellationTokenSource _lifetime;
        private UIElement _userDot;
        private Geopoint _targetPoint;
        private Geopoint _userPoint;
        private bool _showingUser;

        public LocationViewPage()
        {
            InitializeComponent();
        }

        public static bool Show(LocationViewArgs args, INavigationService navigationService = null)
        {
            if (args?.Location == null)
            {
                return false;
            }

            var service = navigationService ?? WindowContext.GetForCurrentView()?.NavigationServices?.LastOrDefault();
            if (service == null)
            {
                return false;
            }

            _pendingArgs = args;
            service.Navigate(typeof(LocationViewPage));
            return true;
        }

        protected override void OnNavigatedTo(NavigationEventArgs e)
        {
            base.OnNavigatedTo(e);

            _args = _pendingArgs;
            _pendingArgs = null;
            _lifetime = new CancellationTokenSource();

            var vi = IsVietnamese();
            OpenMapsLabel.Text = vi ? "Mở Bản đồ" : "Open in Maps";
            DirectionsLabel.Text = vi ? "Phương hướng" : "Directions";

            ApplyTheme();

            if (_args?.Location == null)
            {
                return;
            }

            _targetPoint = new Geopoint(new BasicGeoposition
            {
                Latitude = _args.Location.Latitude,
                Longitude = _args.Location.Longitude
            });

            TitleLabel.Text = string.IsNullOrWhiteSpace(_args.Title)
                ? Strings.Resources.AttachLocation
                : _args.Title;

            var coords = FormatCoordinates(_args.Location.Latitude, _args.Location.Longitude);
            SubtitleLabel.Text = string.IsNullOrWhiteSpace(_args.Subtitle) ? coords : _args.Subtitle;

            if (_args.ProtoService != null && _args.SenderUser != null)
            {
                Avatar.Source = PlaceholderHelper.GetUser(_args.ProtoService, _args.SenderUser, 44);
                Avatar.Visibility = Visibility.Visible;
                FallbackPinBadge.Visibility = Visibility.Collapsed;
            }
            else if (_args.ProtoService != null && _args.SenderChat != null)
            {
                Avatar.Source = PlaceholderHelper.GetChat(_args.ProtoService, _args.SenderChat, 44);
                Avatar.Visibility = Visibility.Visible;
                FallbackPinBadge.Visibility = Visibility.Collapsed;
            }
            else
            {
                Avatar.Visibility = Visibility.Collapsed;
                FallbackPinBadge.Visibility = Visibility.Visible;
            }

            Map.Center = _targetPoint;
            Map.ZoomLevel = 16;
            AddTargetPin(_targetPoint);

            ResolveAddressAndDistanceAsync(_lifetime.Token);
        }

        protected override void OnNavigatedFrom(NavigationEventArgs e)
        {
            base.OnNavigatedFrom(e);

            var lifetime = _lifetime;
            if (lifetime != null)
            {
                _lifetime = null;
                lifetime.Cancel();
                lifetime.Dispose();
            }
        }

        private void ApplyTheme()
        {
            var isDark = SettingsService.Current.Appearance.GetCalculatedElementTheme() != ElementTheme.Light;
            Map.ColorScheme = isDark ? MapColorScheme.Dark : MapColorScheme.Light;

            if (!isDark)
            {
                var pillBg = new SolidColorBrush(Color.FromArgb(220, 255, 255, 255));
                var pillBorder = new SolidColorBrush(Color.FromArgb(40, 0, 0, 0));
                var fg = new SolidColorBrush(Color.FromArgb(255, 24, 34, 45));

                BackPill.Background = pillBg;
                BackPill.BorderBrush = pillBorder;
                OpenMapsPill.Background = pillBg;
                OpenMapsPill.BorderBrush = pillBorder;
                LayerPill.Background = pillBg;
                LayerPill.BorderBrush = pillBorder;
                LocatePill.Background = pillBg;
                LocatePill.BorderBrush = pillBorder;

                CardBorder.Background = new SolidColorBrush(Color.FromArgb(245, 255, 255, 255));
                CardBorder.BorderBrush = pillBorder;
                TitleLabel.Foreground = fg;
                SubtitleLabel.Foreground = new SolidColorBrush(Color.FromArgb(255, 100, 114, 128));
                OpenMapsLabel.Foreground = fg;

                SetPillIconForeground(BackPill, fg);
                SetPillIconForeground(LayerPill, fg);
            }
        }

        private static void SetPillIconForeground(Border border, Brush brush)
        {
            if (border.Child is Button button && button.Content is FontIcon icon)
            {
                icon.Foreground = brush;
            }
        }

        private void AddTargetPin(Geopoint point)
        {
            var pin = new Grid
            {
                Width = 38,
                Height = 46,
                IsHitTestVisible = false
            };

            pin.Children.Add(new Ellipse
            {
                Width = 14,
                Height = 6,
                Fill = new SolidColorBrush(Color.FromArgb(90, 0, 0, 0)),
                VerticalAlignment = VerticalAlignment.Bottom,
                HorizontalAlignment = HorizontalAlignment.Center
            });

            var canvas = new Canvas { Width = 38, Height = 45, VerticalAlignment = VerticalAlignment.Top };
            var pinShape = (Path)Windows.UI.Xaml.Markup.XamlReader.Load(
                "<Path xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' Width='38' Height='45' Stretch='Fill' Fill='#EA4335' Stroke='White' StrokeThickness='1.5' Data='F1M20,47.691C20,47.691 0,33.847 0,20 0,8.955 8.955,0 20,0 31.044,0 40,8.955 40,20 40,33.847 20,47.691 20,47.691'/>");
            canvas.Children.Add(pinShape);

            var dot = new Ellipse
            {
                Width = 14,
                Height = 14,
                Fill = new SolidColorBrush(Colors.White)
            };
            Canvas.SetLeft(dot, 12);
            Canvas.SetTop(dot, 12);
            canvas.Children.Add(dot);

            pin.Children.Add(canvas);
            Map.Children.Add(pin);
            MapControl.SetLocation(pin, point);
            MapControl.SetNormalizedAnchorPoint(pin, new Windows.Foundation.Point(0.5, 1.0));
        }

        private void EnsureUserDot(Geopoint point)
        {
            if (_userDot == null)
            {
                var outer = new Border
                {
                    Width = 18,
                    Height = 18,
                    CornerRadius = new CornerRadius(9),
                    Background = new SolidColorBrush(Colors.White),
                    Padding = new Thickness(3),
                    IsHitTestVisible = false,
                    Child = new Ellipse
                    {
                        Fill = new SolidColorBrush(Color.FromArgb(255, 42, 171, 238))
                    }
                };
                _userDot = outer;
                Map.Children.Add(outer);
                MapControl.SetNormalizedAnchorPoint(outer, new Windows.Foundation.Point(0.5, 0.5));
            }

            MapControl.SetLocation(_userDot, point);
        }

        private async void ResolveAddressAndDistanceAsync(CancellationToken token)
        {
            try
            {
                var access = await Geolocator.RequestAccessAsync();
                if (token.IsCancellationRequested)
                {
                    return;
                }

                if (access == GeolocationAccessStatus.Allowed)
                {
                    var geolocator = new Geolocator { DesiredAccuracy = PositionAccuracy.Default };
                    var pos = await geolocator.GetGeopositionAsync(TimeSpan.FromMinutes(2), TimeSpan.FromSeconds(8)).AsTask(token);
                    if (token.IsCancellationRequested || pos == null)
                    {
                        return;
                    }

                    _userPoint = pos.Coordinate.Point;
                    EnsureUserDot(_userPoint);

                    if (string.IsNullOrWhiteSpace(_args?.Subtitle))
                    {
                        var meters = HaversineMeters(_userPoint.Position, _targetPoint.Position);
                        SubtitleLabel.Text = FormatDistance(meters);
                    }
                    return;
                }
            }
            catch (OperationCanceledException)
            {
                return;
            }
            catch (Exception ex)
            {
                Logs.PushDiagnostics.Write("location.view.gps", $"hresult=0x{ex.HResult:X8}");
            }

            if (!string.IsNullOrWhiteSpace(_args?.Subtitle) || token.IsCancellationRequested)
            {
                return;
            }

            try
            {
                var result = await MapLocationFinder.FindLocationsAtAsync(_targetPoint).AsTask(token);
                if (!token.IsCancellationRequested && result.Status == MapLocationFinderStatus.Success)
                {
                    var address = result.Locations.FirstOrDefault()?.Address?.FormattedAddress;
                    if (!string.IsNullOrWhiteSpace(address))
                    {
                        SubtitleLabel.Text = address;
                    }
                }
            }
            catch (OperationCanceledException)
            {
            }
            catch (Exception ex)
            {
                Logs.PushDiagnostics.Write("location.view.address", $"hresult=0x{ex.HResult:X8}");
            }
        }

        private static double HaversineMeters(BasicGeoposition a, BasicGeoposition b)
        {
            const double R = 6371000.0;
            var dLat = (b.Latitude - a.Latitude) * Math.PI / 180.0;
            var dLon = (b.Longitude - a.Longitude) * Math.PI / 180.0;
            var lat1 = a.Latitude * Math.PI / 180.0;
            var lat2 = b.Latitude * Math.PI / 180.0;
            var h = Math.Sin(dLat / 2) * Math.Sin(dLat / 2) +
                    Math.Cos(lat1) * Math.Cos(lat2) * Math.Sin(dLon / 2) * Math.Sin(dLon / 2);
            return 2 * R * Math.Asin(Math.Min(1.0, Math.Sqrt(h)));
        }

        private static string FormatDistance(double meters)
        {
            var vi = IsVietnamese();
            if (meters < 1000)
            {
                var m = (int)Math.Round(meters);
                return vi ? $"{m} m cách đây" : $"{m} m away";
            }

            var km = meters / 1000.0;
            return vi ? $"{km:F1} km cách đây" : $"{km:F1} km away";
        }

        private static string FormatCoordinates(double lat, double lon) =>
            string.Format(CultureInfo.InvariantCulture, "{0:F6}, {1:F6}", lat, lon);

        private static bool IsVietnamese()
        {
            try
            {
                var lang = Windows.Globalization.ApplicationLanguages.Languages.FirstOrDefault() ??
                           CultureInfo.CurrentUICulture.Name;
                return lang.StartsWith("vi", StringComparison.OrdinalIgnoreCase);
            }
            catch
            {
                return false;
            }
        }

        private void Back_Click(object sender, RoutedEventArgs e)
        {
            BootStrapper.Current.RaiseBackRequested();
        }

        private void Layer_Click(object sender, RoutedEventArgs e)
        {
            var menu = new MenuFlyout();
            AddLayer(menu, IsVietnamese() ? "Đường phố" : "Road", MapStyle.Road);
            AddLayer(menu, IsVietnamese() ? "Vệ tinh" : "Satellite", MapStyle.AerialWithRoads);
            AddLayer(menu, "CARTO Voyager", MapStyle.None, "https://basemaps.cartocdn.com/rastertiles/voyager/{zoomlevel}/{x}/{y}.png");
            AddLayer(menu, "CARTO Dark Matter", MapStyle.None, "https://basemaps.cartocdn.com/dark_all/{zoomlevel}/{x}/{y}.png");
            AddLayer(menu, "OpenStreetMap", MapStyle.None, "https://tile.openstreetmap.org/{zoomlevel}/{x}/{y}.png");
            menu.ShowAt((FrameworkElement)sender);
        }

        private void AddLayer(MenuFlyout menu, string name, MapStyle style, string template = null)
        {
            var item = new MenuFlyoutItem { Text = name };
            item.Click += (sender, args) =>
            {
                Map.TileSources.Clear();
                Map.Style = style;
                TileCredit.Visibility = template == null ? Visibility.Collapsed : Visibility.Visible;
                if (template == null) return;
                var source = new HttpMapTileDataSource(template) { AllowCaching = true };
                source.AdditionalRequestHeaders["User-Agent"] = "KhoilegramMobile/2027.1";
                Map.TileSources.Add(new MapTileSource(source) { Layer = MapTileLayer.BackgroundReplacement });
                TileCredit.Text = name == "OpenStreetMap" ? "© OpenStreetMap contributors" : "© OpenStreetMap contributors · © CARTO";
            };
            menu.Items.Add(item);
        }

        private async void Locate_Click(object sender, RoutedEventArgs e)
        {
            if (_targetPoint == null)
            {
                return;
            }

            if (_userPoint != null && !_showingUser)
            {
                _showingUser = true;
                await Map.TrySetViewAsync(_userPoint, 16, 0, 0, MapAnimationKind.Bow);
            }
            else
            {
                _showingUser = false;
                await Map.TrySetViewAsync(_targetPoint, 16, 0, 0, MapAnimationKind.Bow);
            }
        }

        private async void OpenMaps_Click(object sender, RoutedEventArgs e)
        {
            if (_args?.Location == null)
            {
                return;
            }

            var lat = _args.Location.Latitude;
            var lon = _args.Location.Longitude;
            var fallback = string.Format(CultureInfo.InvariantCulture, "https://www.google.com/maps/search/?api=1&query={0},{1}", lat, lon);
            var uri = !string.IsNullOrEmpty(_args.Title)
                ? new Uri(string.Format(CultureInfo.InvariantCulture, "bingmaps:?collection=point.{0}_{1}_{2}", lat, lon, WebUtility.UrlEncode(_args.Title)))
                : new Uri(string.Format(CultureInfo.InvariantCulture, "bingmaps:?collection=point.{0}_{1}", lat, lon));
            try
            {
                await Windows.System.Launcher.LaunchUriAsync(uri, new Windows.System.LauncherOptions { FallbackUri = new Uri(fallback) });
            }
            catch (Exception ex)
            {
                Logs.PushDiagnostics.Write("location.view.open", $"hresult=0x{ex.HResult:X8}");
            }
        }

        private async void Directions_Click(object sender, RoutedEventArgs e)
        {
            if (_args?.Location == null)
            {
                return;
            }

            var lat = _args.Location.Latitude;
            var lon = _args.Location.Longitude;
            var fallback = string.Format(CultureInfo.InvariantCulture, "https://www.google.com/maps/dir/?api=1&destination={0},{1}", lat, lon);
            var uri = new Uri(string.Format(CultureInfo.InvariantCulture, "bingmaps:?rtp=~pos.{0}_{1}_{2}", lat, lon, WebUtility.UrlEncode(_args.Title ?? string.Empty)));
            try
            {
                await Windows.System.Launcher.LaunchUriAsync(uri, new Windows.System.LauncherOptions { FallbackUri = new Uri(fallback) });
            }
            catch (Exception ex)
            {
                Logs.PushDiagnostics.Write("location.view.directions", $"hresult=0x{ex.HResult:X8}");
            }
        }
    }
}
