using LinqToVisualTree;
using System;
using System.Linq;
using System.Numerics;
using System.Collections.Generic;
using System.Globalization;
using System.Threading;
using System.Threading.Tasks;
using Telegram.Td.Api;
using Khoilegram.Collections;
using Khoilegram.Common;
using Khoilegram.Controls;
using Khoilegram.ViewModels;
using Khoilegram.Services;
using Windows.Devices.Geolocation;
using Windows.Foundation.Metadata;
using Windows.Services.Maps;
using Windows.Storage.Streams;
using Windows.UI.Xaml;
using Windows.UI.Xaml.Controls;
using Windows.UI.Xaml.Controls.Maps;
using Windows.UI.Xaml.Hosting;
using Windows.UI.Xaml.Input;

namespace Khoilegram.Views.Popups
{
    public sealed partial class SendLocationPopup : ContentPopup
    {
        public SendLocationViewModel ViewModel => DataContext as SendLocationViewModel;
        private ListView SearchResultsList => FindName("SearchResults") as ListView;

        private MapIcon userPos;
        private readonly DispatcherTimer _centerTimer;
        private readonly DispatcherTimer _searchTimer;
        private int _searchGeneration;
        private int _addressGeneration;
        private CancellationTokenSource _lifetime;
        private bool _mapInitialized;
        private bool _parallaxInitialized;
        private bool _locating;

        public InputMessageContent Media { get; private set; }

        //private bool? _liveLocation;
        //public bool? LiveLocation
        //{
        //    get
        //    {
        //        return _liveLocation;
        //    }
        //    set
        //    {
        //        _liveLocation = value;

        //        LiveLocationButton.Visibility = value.HasValue ? Visibility.Visible : Visibility.Collapsed;
        //        LiveLocationLabel.Text = value == true ? Strings.Resources.SendLiveLocation : Strings.Resources.StopLiveLocation;

        //        LiveLocationButton.Visibility = Visibility.Collapsed;
        //    }
        //}

        public SendLocationPopup()
        {
            InitializeComponent();
            DataContext = TLContainer.Current.Resolve<SendLocationViewModel>();

            //PrimaryButtonText = Strings.Resources.Send;
            //SecondaryButtonText = Strings.Resources.Cancel;

            Loaded += OnLoaded;
            Unloaded += OnUnloaded;
            Closed += (_, __) => StopLocationWork();

            _centerTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(500) };
            _centerTimer.Tick += CenterTimer_Tick;
            _searchTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(Constants.TypingTimeout) };
            _searchTimer.Tick += SearchTimer_Tick;
        }

        private void OnLoaded(object sender, RoutedEventArgs e)
        {
            if (_lifetime != null) return;
            _lifetime = new CancellationTokenSource();
            mMap.CenterChanged += Map_CenterChanged;
            SearchField.TextChanged += SearchField_TextChanged;
            if (!_mapInitialized)
            {
                _mapInitialized = true;
                InitializeMap();
            }
            else
            {
                LayoutMap();
            }
            FindLocation();
            SizeChanged += OnSizeChanged;
        }

        private void OnUnloaded(object sender, RoutedEventArgs e)
        {
            StopLocationWork();
        }

        private void StopLocationWork()
        {
            var lifetime = _lifetime;
            if (lifetime == null) return;
            _lifetime = null;
            lifetime.Cancel();
            lifetime.Dispose();
            _centerTimer.Stop();
            _searchTimer.Stop();
            ++_searchGeneration;
            ++_addressGeneration;
            mMap.CenterChanged -= Map_CenterChanged;
            SearchField.TextChanged -= SearchField_TextChanged;
            SizeChanged -= OnSizeChanged;
            if (_parallaxInitialized)
            {
                ElementCompositionPreview.GetElementVisual(MapPresenter).StopAnimation("Offset.Y");
                _parallaxInitialized = false;
            }
        }

        private void Map_CenterChanged(object sender, object e) => _centerTimer?.Start();

        private async void CenterTimer_Tick(object sender, object e)
        {
            _centerTimer.Stop();
            if (mMap.Center != null) await UpdateLocationAsync(mMap.Center);
        }

        private void SearchField_TextChanged(object sender, TextChangedEventArgs e)
        {
            _searchTimer.Stop();
            ++_searchGeneration;
            LocationSearchEmpty.Visibility = Visibility.Collapsed;
            ViewModel.Search = null;
            var query = SearchField.Text?.Trim();
            if (string.IsNullOrEmpty(query))
            {
                SearchResultsList.Visibility = Visibility.Collapsed;
                NearbyList.Visibility = Visibility.Visible;
                return;
            }

            SearchResultsList.Visibility = Visibility.Visible;
            NearbyList.Visibility = Visibility.Collapsed;
            _searchTimer.Start();
        }

        private async void SearchTimer_Tick(object sender, object e)
        {
            _searchTimer.Stop();
            var query = SearchField.Text?.Trim();
            var generation = ++_searchGeneration;
            if (string.IsNullOrWhiteSpace(query) || _lifetime == null) return;
            var token = _lifetime.Token;

            try
            {
                var venues = new MvxObservableCollection<Venue>();
                var parts = query.Split(',');
                if (parts.Length == 2 &&
                    double.TryParse(parts[0], NumberStyles.Float, CultureInfo.InvariantCulture, out var latitude) &&
                    double.TryParse(parts[1], NumberStyles.Float, CultureInfo.InvariantCulture, out var longitude) &&
                    latitude >= -90 && latitude <= 90 && longitude >= -180 && longitude <= 180)
                {
                    venues.Add(new Venue
                    {
                        Id = query,
                        Title = query,
                        Provider = "windows.maps",
                        Location = new Location(latitude, longitude, 0)
                    });
                    ViewModel.Search = venues;
                    return;
                }
                using (var request = CancellationTokenSource.CreateLinkedTokenSource(token))
                {
                    request.CancelAfter(TimeSpan.FromSeconds(8));
                    var response = await MapLocationFinder.FindLocationsAsync(query, mMap.Center, 10).AsTask(request.Token);
                if (token.IsCancellationRequested || generation != _searchGeneration) return;

                if (response.Status == MapLocationFinderStatus.Success)
                {
                    foreach (var item in response.Locations)
                    {
                        var position = item.Point.Position;
                        venues.Add(new Venue
                        {
                            Id = string.Format(CultureInfo.InvariantCulture, "{0:F6},{1:F6}", position.Latitude, position.Longitude),
                            Title = item.DisplayName,
                            Address = item.Address?.FormattedAddress ?? string.Empty,
                            Provider = "windows.maps",
                            Location = new Location(position.Latitude, position.Longitude, 0)
                        });
                    }
                }

                    ViewModel.Search = venues;
                    LocationSearchEmpty.Visibility = venues.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
                }
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested)
            {
            }
            catch (Exception error)
            {
                Logs.PushDiagnostics.Write("location.search", $"result=error;hresult=0x{error.HResult:X8}");
                if (!token.IsCancellationRequested && generation == _searchGeneration)
                {
                    ViewModel.Search = new MvxObservableCollection<Venue>();
                    LocationSearchEmpty.Visibility = Visibility.Visible;
                }
            }
        }

        private async void OpenLocationSearch_Click(object sender, RoutedEventArgs e)
        {
            var query = SearchField.Text?.Trim();
            if (string.IsNullOrWhiteSpace(query)) return;
            try
            {
                await Windows.System.Launcher.LaunchUriAsync(new Uri(
                    "https://www.google.com/maps/search/?api=1&query=" + Uri.EscapeDataString(query)));
            }
            catch (Exception error)
            {
                Logs.PushDiagnostics.WriteException("location.search.external", error);
            }
        }

        private void OnSizeChanged(object sender, SizeChangedEventArgs e)
        {
            LayoutMap();
        }

        private void BtnLayerChange_Click(object sender, RoutedEventArgs e)
        {
            if (mMap.Style == MapStyle.Road)
            {
                mMap.Style = MapStyle.AerialWithRoads;
            }
            else
            {
                mMap.Style = MapStyle.Road;
            }
        }

        // Init map
        private void InitializeMap()
        {
            mMap.Style = MapStyle.Road;
            mMap.ZoomLevel = 10;
            userPos = new MapIcon
            {
                ZIndex = 0,
                Image = RandomAccessStreamReference.CreateFromUri(new Uri("ms-appx:///Assets/Icons/userPos32.png")),
                Visible = false
            };
            mMap.MapElements.Add(userPos);
            LayoutMap();
        }

        private void LayoutMap()
        {
            if (ActualHeight <= 0)
            {
                return;
            }

            // Keep MapControl strictly within its header slot (negative margins cause its
            // DirectX swapchain to bleed behind the nearby places header and footer on Mobile).
            MapPresenter.Height = Math.Max(220, Math.Round(ActualHeight * 0.45));
            MapPresenter.Margin = new Thickness(0);
        }

        private async void FindLocation()
        {
            if (_locating || _lifetime == null) return;
            var token = _lifetime.Token;
            _locating = true;
            try
            {
                var accessStatus = await Geolocator.RequestAccessAsync();
                if (token.IsCancellationRequested || accessStatus != GeolocationAccessStatus.Allowed) return;

                var geolocator = new Geolocator { DesiredAccuracy = PositionAccuracy.Default };
                var position = await geolocator.GetGeopositionAsync(TimeSpan.FromMinutes(1), TimeSpan.FromSeconds(10)).AsTask(token);
                if (token.IsCancellationRequested) return;

                mMap.Center = position.Coordinate.Point;
                mMap.ZoomLevel = 15;
                userPos.Location = mMap.Center;
                userPos.Visible = true;
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested)
            {
            }
            catch (Exception error)
            {
                Logs.PushDiagnostics.Write("location.current", $"result=error;hresult=0x{error.HResult:X8}");
                if (!token.IsCancellationRequested && mMap.Center != null)
                    tblCurrentLocation.Text = FormatCoordinates(mMap.Center);
            }
            finally { _locating = false; }
        }

        private async Task UpdateLocationAsync(Geopoint point)
        {
            if (_lifetime == null) return;
            var token = _lifetime.Token;
            var generation = ++_addressGeneration;
            tblCurrentLocation.Text = FormatCoordinates(point);
            try
            {
                var result = await MapLocationFinder.FindLocationsAtAsync(point).AsTask(token);
                if (token.IsCancellationRequested || generation != _addressGeneration ||
                    result.Status != MapLocationFinderStatus.Success) return;

                var address = result.Locations.FirstOrDefault()?.Address?.FormattedAddress;
                if (!string.IsNullOrWhiteSpace(address)) tblCurrentLocation.Text = address;
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested)
            {
            }
            catch (Exception error)
            {
                Logs.PushDiagnostics.Write("location.address", $"result=error;hresult=0x{error.HResult:X8}");
            }
        }

        private static string FormatCoordinates(Geopoint point) =>
            string.Format(CultureInfo.InvariantCulture, "{0:F6}, {1:F6}", point.Position.Latitude, point.Position.Longitude);

        private void BtnLocate_Click(object sender, RoutedEventArgs e)
        {
            FindLocation();
        }

        private void CurrentLocation_Click(object sender, RoutedEventArgs e)
        {
            var center = mMap.Center;
            if (center == null) return;
            Media = ModernTdlibCompatibility.CreateInputMessageLocation(new Location(center.Position.Latitude, center.Position.Longitude, 0));
            Hide(ContentDialogResult.Primary);
        }

        //private async void LiveLocation_Click(object sender, RoutedEventArgs e)
        //{
        //    if (LiveLocation == true)
        //    {
        //        var dialog = new SelectLivePeriodView(false, null);
        //        var confirm = await dialog.ShowQueuedAsync();
        //        if (confirm == ContentDialogResult.Primary && _lastPosition != null)
        //        {
        //            Media = new InputMessageLocation(new Location(_lastPosition.Coordinate.Point.Position.Latitude, _lastPosition.Coordinate.Point.Position.Longitude), dialog.Period);
        //            Dialog.Hide(ContentDialogResult.Primary);
        //        }
        //    }
        //    else if (LiveLocation == false)
        //    {
        //        //Media = new TLMessageMediaGeoLive();
        //        Dialog.Hide(ContentDialogResult.Primary);
        //    }
        //}

        private void NearbyList_ItemClick(object sender, ItemClickEventArgs e)
        {
            if (e.ClickedItem is Venue venue)
            {
                Media = venue.Provider == "windows.maps"
                    ? ModernTdlibCompatibility.CreateInputMessageLocation(venue.Location)
                    : (InputMessageContent)new InputMessageVenue(venue);
                Hide(ContentDialogResult.Primary);
            }
        }

        #region Search

        private void Search_Click(object sender, RoutedEventArgs e)
        {
            MainHeader.Visibility = Visibility.Collapsed;
            SearchField.Visibility = Visibility.Visible;

            SearchField.Focus(FocusState.Keyboard);
        }

        private void Search_LostFocus(object sender, RoutedEventArgs e)
        {
            if (string.IsNullOrEmpty(SearchField.Text))
            {
                MainHeader.Visibility = Visibility.Visible;
                SearchField.Visibility = Visibility.Collapsed;

                NearbyList.Focus(FocusState.Programmatic);
            }

        }

        #endregion

        #region Recycle

        private void OnContainerContentChanging(ListViewBase sender, ContainerContentChangingEventArgs args)
        {
            if (args.InRecycleQueue)
            {
                return;
            }

            var content = args.ItemContainer.ContentTemplateRoot as Grid;
            var venue = args.Item as Venue;

            var border = content.Children[0] as Border;
            var bitmap = border.Child as BitmapIcon;

            border.Background = PlaceholderHelper.GetBrush(venue.Id.GetHashCode());
            bitmap.UriSource = string.IsNullOrEmpty(venue.Type)
                ? new Uri("ms-appx:///Assets/TelegramIos/AttachLocation.png")
                : new Uri(string.Format("https://ss3.4sqi.net/img/categories_v2/{0}_88.png", venue.Type));
        }

        #endregion
    }

    public class Poi
    {
        public string Name { get; set; }
        public string Address { get; set; }
        public Poi() { }
    }
}
