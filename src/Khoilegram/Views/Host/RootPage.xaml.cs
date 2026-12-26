using System;
using System.Collections.Generic;
using System.Collections.Specialized;
using System.Linq;
using System.Numerics;
using System.Threading.Tasks;
using Telegram.Td.Api;
using Khoilegram.Collections;
using Khoilegram.Common;
using Khoilegram.Controls;
using Khoilegram.Logs;
using Khoilegram.Navigation;
using Khoilegram.Navigation.Services;
using Khoilegram.Services;
using Khoilegram.ViewModels;
using Khoilegram.Views.SignIn;
using Windows.ApplicationModel.Core;
using Windows.ApplicationModel.DataTransfer;
using Windows.Devices.Input;
using Windows.Foundation;
using Windows.Foundation.Metadata;
using Windows.Storage;
using Windows.Storage.Pickers;
using Windows.UI.Composition;
using Windows.UI.Core;
using Windows.UI.ViewManagement;
using Windows.UI.Xaml;
using Windows.UI.Xaml.Controls;
using Windows.UI.Xaml.Input;
using Windows.UI.Xaml.Media;
using Windows.UI.Xaml.Navigation;
using Windows.UI.Xaml.Shapes;
using Point = Windows.Foundation.Point;

namespace Khoilegram.Views.Host
{
    public sealed partial class RootPage : Page
    {
        private ILifetimeService _lifetime;
        private NavigationService _navigationService;
        private readonly DispatcherTimer _startupTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(12) };
        private Action _retryStartup;

        private RootDestination _navigationViewSelected;
        private MvxObservableCollection<object> _navigationViewItems;
        private readonly Dictionary<int, User> _sessionUsers = new Dictionary<int, User>();
        private readonly HashSet<int> _pendingSessionUsers = new HashSet<int>();
        private readonly HashSet<long> _pendingSessionPhotos = new HashSet<long>();
        private int _accountSelectorDiagnosticBudget = 64;
        private long _accountSelectorSessionsHash = long.MinValue;
        private bool _accountSelectorWasExpanded;

        private const double EdgeBackDistance = 54;
        private Pointer _edgeBackPointer;
        private Point _edgeBackOrigin;
        private Point _edgeBackScrollPoint;
        private double _edgeBackScrollOffset;
        private ScrollViewer _edgeBackScroller;
        private bool _edgeBackDragging;
        private bool _edgeBackScrolling;

        public RootPage(NavigationService service)
        {
            if (SettingsService.Current.Appearance.RequestedTheme != ElementTheme.Default)
            {
                RequestedTheme = SettingsService.Current.Appearance.GetCalculatedElementTheme();
            }

            InitializeComponent();

            _lifetime = TLContainer.Current.Lifetime;
            _lifetime.Items.CollectionChanged += OnSessionsChanged;

            _navigationViewSelected = RootDestination.Chats;
            _navigationViewItems = new MvxObservableCollection<object>
            {
                //RootDestination.Separator,

                RootDestination.NewChat,
                RootDestination.NewSecretChat,
                RootDestination.NewChannel,

                RootDestination.Separator,

                RootDestination.Chats,
                RootDestination.Contacts,
                RootDestination.Calls,
                RootDestination.Settings,

                //RootDestination.Separator,

                //RootDestination.Wallet,

                RootDestination.Separator,

                RootDestination.SavedMessages
            };

            NavigationViewList.ItemsSource = _navigationViewItems;

            service.Frame.Navigating += OnNavigating;
            service.Frame.Navigated += OnNavigated;
            _navigationService = service;

            InitializeTitleBar();
            InitializeNavigation(service.Frame);
            InitializeLocalization();

            Navigation.Content = _navigationService.Frame;
            UpdateEdgeBackVisibility(_navigationService.Frame.Content);
            _startupTimer.Tick += StartupTimer_Tick;
            UpdateStartupStatus();
            Unloaded += (sender, args) =>
            {
                _startupTimer.Stop();
                ResetEdgeBack();
            };

            var shadow = DropShadowEx.Attach(ThemeShadow, 20, 0.25f);
            ThemeShadow.SizeChanged += (s, args) =>
            {
                shadow.Size = args.NewSize.ToVector2();
            };
        }

        public void UpdateComponent()
        {
            ResetEdgeBack();
            _contentLoaded = false;
            Resources.Clear();
            InitializeComponent();

            _navigationViewSelected = RootDestination.Chats;
            NavigationViewList.ItemsSource = _navigationViewItems;
            _accountSelectorSessionsHash = long.MinValue;

            InitializeTitleBar();
            InitializeNavigation(_navigationService.Frame);
            InitializeLocalization();

            Switch(_lifetime.ActiveItem);
        }

        private void InitializeTitleBar()
        {
            if (ApiInfo.IsFullExperience &&
                UIViewSettings.GetForCurrentView().UserInteractionMode == UserInteractionMode.Mouse) return;
            var sender = CoreApplication.GetCurrentView().TitleBar;
            Navigation.Padding = new Thickness(0, sender.IsVisible ? sender.Height : 0, 0, 0);
        }

        public void SetTopPadding(Thickness thickness)
        {
            Navigation.SetTopPadding(thickness);
        }

        public void Create()
        {
            Switch(_lifetime.Create());
        }

        public void Switch(ISessionService session)
        {
            _lifetime.ActiveItem = session;
            InitializeSessions(SettingsService.Current.IsAccountsSelectorExpanded, GetSessionsSnapshot());

            if (_navigationService != null)
            {
                Destroy(_navigationService);
            }

            Navigation.IsPaneOpen = false;
            Navigation.SetTopPadding(new Thickness());

            var service = WindowContext.GetForCurrentView().NavigationServices.GetByFrameId($"{session.Id}") as NavigationService;
            var needsInitialNavigation = service == null;
            if (needsInitialNavigation)
            {
                service = BootStrapper.Current.NavigationServiceFactory(BootStrapper.BackButton.Attach, BootStrapper.ExistingContent.Exclude, new Frame(), session.Id, $"{session.Id}", true) as NavigationService;
                service.Frame.Navigating += OnNavigating;
                service.Frame.Navigated += OnNavigated;
            }

            _navigationService = service;
            Navigation.Content = service.Frame;
            UpdateEdgeBackVisibility(service.Frame.Content);
            UpdateStartupStatus();

            if (needsInitialNavigation)
            {
                var authorization = session.ProtoService.GetAuthorizationState();
                switch (authorization)
                {
                    case AuthorizationStateReady ready:
                        service.NavigateToMain(null);
                        break;
                    case AuthorizationStateWaitPhoneNumber waitPhoneNumber:
                    case AuthorizationStateWaitOtherDeviceConfirmation waitOtherDeviceConfirmation:
                        service.Navigate(typeof(SignInPage));
                        service.Frame.BackStack.Add(new PageStackEntry(typeof(BlankPage), null, null));
                        break;
#if MODERN_TDLIB
                    case AuthorizationStateWaitEmailAddress _:
                    case AuthorizationStateWaitEmailCode _:
                        service.Navigate(typeof(SignInSentCodePage), authorization.GetType().Name);
                        break;
#endif
                    case AuthorizationStateWaitCode waitCode:
                        service.Navigate(typeof(SignInSentCodePage));
                        break;
                    case AuthorizationStateWaitRegistration waitRegistration:
                        service.Navigate(typeof(SignUpPage));
                        break;
                    case AuthorizationStateWaitPassword waitPassword:
                        service.Navigate(typeof(SignInPasswordPage));
                        break;
#if MODERN_TDLIB
                    case null:
                    case AuthorizationStateWaitTdlibParameters waitTdlibParameters:
                        if (session.Settings.UserId == 0)
                        {
                            service.Navigate(typeof(IntroPage));
                        }
                        break;
#endif
                }

                //WindowContext.GetForCurrentView().Handle(session, new UpdateConnectionState(session.ProtoService.GetConnectionState()));
                session.Aggregator.Publish(new UpdateConnectionState(session.ProtoService.GetConnectionState()));
            }
        }

        private void UpdateStartupStatus()
        {
            _startupTimer.Stop();
            _retryStartup = null;
            var waiting = _navigationService?.Frame.Content == null;
            StartupStatus.Visibility = waiting ? Visibility.Visible : Visibility.Collapsed;
            StartupProgress.IsActive = waiting;
            StartupProgress.Visibility = waiting ? Visibility.Visible : Visibility.Collapsed;
            StartupRetry.Visibility = Visibility.Collapsed;
            StartupExport.Visibility = Visibility.Collapsed;
            StartupExportStatus.Visibility = Visibility.Collapsed;
            if (waiting)
            {
                PushDiagnostics.Write("startup.waiting", DescribeStartupState());
                StartupStatusText.Text = Strings.Resources.Connecting;
                _startupTimer.Start();
            }
        }

        private void StartupTimer_Tick(object sender, object e)
        {
            _startupTimer.Stop();
            if (_navigationService?.Frame.Content == null)
            {
                ShowStartupFailure(_navigationService?.Frame, "timeout");
            }
        }

        internal bool OwnsStartupFrame(Frame frame) => frame != null && ReferenceEquals(_navigationService?.Frame, frame);

        internal void RouteBack(HandledRoutedEventArgs args)
        {
            var inputPane = InputPane.GetForCurrentView();
            if (inputPane.OccludedRect.Height > 0)
            {
                args.Handled = true;
                PushDiagnostics.Write("nav.back.route", $"handler=input_pane;hide_requested={inputPane.TryHide()}");
                return;
            }

            if (Navigation.IsPaneOpen)
            {
                Navigation.IsPaneOpen = false;
                args.Handled = true;
                return;
            }

            var service = _navigationService;
            if (service?.Frame.Content is MainPage mainPage)
            {
                mainPage.RouteBack(args);
            }
            else if (service?.Frame.Content is INavigablePage page)
            {
                page.OnBackRequested(args);
            }

            if (!args.Handled && service?.CanGoBack == true)
            {
                service.GoBack();
                args.Handled = true;
            }
        }

        internal void ShowStartupFailure(Frame frame, string reason, Action retry = null)
        {
            if (!OwnsStartupFrame(frame)) return;

            PushDiagnostics.Write("startup.failed", $"reason={reason};{DescribeStartupState()}");
            _startupTimer.Stop();
            _retryStartup = retry;
            StartupStatus.Visibility = Visibility.Visible;
            StartupProgress.IsActive = false;
            StartupProgress.Visibility = Visibility.Collapsed;
            StartupStatusText.Text = Strings.Resources.ErrorOccurred;
            StartupRetry.Visibility = Visibility.Visible;
            StartupExport.Visibility = Visibility.Visible;
            StartupExportStatus.Visibility = Visibility.Collapsed;
        }

        private string DescribeStartupState()
        {
            var state = _lifetime.ActiveItem?.ProtoService.GetAuthorizationState();
            var page = _navigationService?.Frame.Content?.GetType().Name ?? "none";
            return $"state={state?.GetType().Name ?? "none"};page={page}";
        }

        private async void StartupExport_Click(object sender, RoutedEventArgs e)
        {
            var button = (Button)sender;
            button.IsEnabled = false;
            StartupExportStatus.Visibility = Visibility.Collapsed;
            string report = null;
            try
            {
                report = await Task.Run(PushDiagnostics.CreateStartupReport);
                var picker = new FileSavePicker
                {
                    SuggestedStartLocation = PickerLocationId.DocumentsLibrary,
                    SuggestedFileName = $"Khoilegram-startup-{DateTime.Now:yyyyMMdd-HHmmss}"
                };
                picker.FileTypeChoices.Add("Text (.txt)", new List<string> { ".txt" });
                var file = await picker.PickSaveFileAsync();
                if (file == null)
                {
                    return;
                }

                await FileIO.WriteTextAsync(file, report);
                SetStartupExportStatus("Additional.StartupLogSaved");
            }
            catch (Exception ex)
            {
                PushDiagnostics.Write("startup.export", $"result=error;hresult=0x{ex.HResult:X8}");
                if (report != null && TryCopyStartupReport(report))
                {
                    SetStartupExportStatus("Additional.StartupLogCopied");
                }
                else
                {
                    SetStartupExportStatus("Additional.StartupLogExportFailed");
                }
            }
            finally
            {
                button.IsEnabled = true;
            }
        }

        private static bool TryCopyStartupReport(string report)
        {
            try
            {
                var package = new DataPackage();
                package.SetText(report);
                Clipboard.SetContent(package);
                Clipboard.Flush();
                return true;
            }
            catch (Exception)
            {
                return false;
            }
        }

        private void SetStartupExportStatus(string resource)
        {
            StartupExportStatus.Text = LocaleService.Current.GetString(resource);
            StartupExportStatus.Visibility = StartupExport.Visibility;
        }

        private void StartupRetry_Click(object sender, RoutedEventArgs e)
        {
            PushDiagnostics.Write("startup.retry", DescribeStartupState());
            if (_retryStartup != null)
            {
                _retryStartup.Invoke();
                return;
            }

            var proto = _lifetime.ActiveItem?.ProtoService;
            var state = proto?.GetAuthorizationState();
            if (state is AuthorizationStateClosed)
            {
                UpdateStartupStatus();
                proto.TryInitialize();
            }
            else if (state == null)
            {
                UpdateStartupStatus();
            }
            else if (_navigationService is TLRootNavigationService service)
            {
                if (state is AuthorizationStateWaitTdlibParameters)
                {
                    UpdateStartupStatus();
                }
                service.Handle(new UpdateAuthorizationState(state));
            }
        }

        private void Destroy(NavigationService master)
        {
            if (master.Frame.Content is IRootContentPage content)
            {
                content.Root = null;
                content.Dispose();
            }

            var detail = WindowContext.GetForCurrentView().NavigationServices.GetByFrameId($"Main{master.FrameFacade.FrameId}");
            if (detail != null)
            {
                detail.Navigate(typeof(BlankPage));
                detail.ClearCache();
            }

            master.Frame.Navigating -= OnNavigating;
            master.Frame.Navigated -= OnNavigated;
            master.Frame.Navigate(typeof(BlankPage));

            WindowContext.GetForCurrentView().NavigationServices.Remove(master);
            WindowContext.GetForCurrentView().NavigationServices.Remove(detail);
        }

        private void OnNavigating(object sender, NavigatingCancelEventArgs e)
        {
            if (_navigationService?.Frame?.Content is IRootContentPage content)
            {
                content.Root = null;
            }
        }

        private void OnNavigated(object sender, NavigationEventArgs e)
        {
            UpdateStartupStatus();
            UpdateEdgeBackVisibility(e.Content);
            if (e.Content is IRootContentPage content)
            {
                content.Root = this;
                InitializeNavigation(sender as Frame);
            }
        }

        private void UpdateEdgeBackVisibility(object content)
        {
            ResetEdgeBack();
            EdgeBackSurface.Visibility = !ApiInfo.IsFullExperience && content is MainPage
                ? Visibility.Visible : Visibility.Collapsed;
        }

        private void EdgeBack_PointerPressed(object sender, PointerRoutedEventArgs e)
        {
            var point = e.GetCurrentPoint(EdgeBackSurface);
            if (e.Pointer.PointerDeviceType != PointerDeviceType.Touch || !point.Properties.IsPrimary ||
                _edgeBackPointer != null || !EdgeBackZone.CapturePointer(e.Pointer))
            {
                return;
            }

            _edgeBackPointer = e.Pointer;
            _edgeBackOrigin = point.Position;
            var hostPoint = e.GetCurrentPoint(null).Position;
            _edgeBackScrollPoint = new Point(hostPoint.X + EdgeBackZone.Width - point.Position.X + 2, hostPoint.Y);
            EdgeBackPreviewOffset.Y = TouchMotion.SwipeDistance(
                point.Position.Y - EdgeBackPreview.Height / 2,
                Math.Max(0, EdgeBackSurface.ActualHeight - EdgeBackPreview.Height));
            e.Handled = true;
        }

        private void EdgeBack_PointerMoved(object sender, PointerRoutedEventArgs e)
        {
            if (_edgeBackPointer?.PointerId != e.Pointer.PointerId)
            {
                return;
            }

            e.Handled = true;
            var position = e.GetCurrentPoint(EdgeBackSurface).Position;
            var x = position.X - _edgeBackOrigin.X;
            var y = position.Y - _edgeBackOrigin.Y;

            if (!_edgeBackDragging && !_edgeBackScrolling && TouchMotion.IsScroll(x, y))
            {
                _edgeBackScrolling = true;
                var frame = _navigationService?.Frame;
                if (frame != null)
                {
                    _edgeBackScroller = VisualTreeHelper.FindElementsInHostCoordinates(_edgeBackScrollPoint, frame)
                        .OfType<ScrollViewer>()
                        .FirstOrDefault(scroller => scroller.VerticalScrollMode != ScrollMode.Disabled && scroller.ScrollableHeight > 0);
                    _edgeBackScrollOffset = _edgeBackScroller?.VerticalOffset ?? 0;
                }
            }

            if (_edgeBackScrolling)
            {
                _edgeBackScroller?.ChangeView(null, Math.Max(0, _edgeBackScrollOffset - y), null, true);
                return;
            }

            if (!_edgeBackDragging && x > 0 && TouchMotion.IsHorizontal(x, y))
            {
                _edgeBackDragging = true;
            }

            if (_edgeBackDragging)
            {
                var progress = TouchMotion.SwipeDistance(x, EdgeBackDistance) / EdgeBackDistance;
                EdgeBackPreviewOffset.X = -EdgeBackPreview.Width + progress * (EdgeBackPreview.Width + 10);
                EdgeBackPreview.Opacity = progress;
            }
        }

        private void EdgeBack_PointerReleased(object sender, PointerRoutedEventArgs e)
        {
            if (_edgeBackPointer?.PointerId != e.Pointer.PointerId)
            {
                return;
            }

            e.Handled = true;
            var position = e.GetCurrentPoint(EdgeBackSurface).Position;
            var x = position.X - _edgeBackOrigin.X;
            var y = position.Y - _edgeBackOrigin.Y;
            var goBack = !_edgeBackScrolling && x >= EdgeBackDistance && (_edgeBackDragging || TouchMotion.IsHorizontal(x, y));
            ResetEdgeBack();
            if (goBack)
            {
                Logs.PushDiagnostics.Write("gesture.edge_back", "stage=commit;scope=root");
                BootStrapper.Current.RaiseBackRequested();
            }
        }

        private void EdgeBack_PointerCanceled(object sender, PointerRoutedEventArgs e)
        {
            if (_edgeBackPointer?.PointerId == e.Pointer.PointerId)
            {
                ResetEdgeBack();
            }
        }

        private void ResetEdgeBack()
        {
            var pointer = _edgeBackPointer;
            _edgeBackPointer = null;
            _edgeBackScroller = null;
            _edgeBackDragging = false;
            _edgeBackScrolling = false;
            EdgeBackPreview.Opacity = 0;
            if (pointer != null)
            {
                EdgeBackZone.ReleasePointerCapture(pointer);
            }
        }

        private void InitializeLocalization()
        {
            AddAccountItem.Text = Strings.Resources.AddAccount;
            //NavigationChats.Text = Strings.Additional.Chats;
            //NavigationAbout.Content = Strings.Additional.About;
            //NavigationNews.Text = Strings.Additional.News;
        }

        private void InitializeNavigation(Frame frame)
        {
            if (frame?.Content is MainPage main)
            {
                InitializeUser(main.ViewModel);
            }

            InitializeSessions(SettingsService.Current.IsAccountsSelectorExpanded, GetSessionsSnapshot());
        }

        private async void OnSessionsChanged(object sender, NotifyCollectionChangedEventArgs e)
        {
            if (Dispatcher.HasThreadAccess)
            {
                InitializeSessions(SettingsService.Current.IsAccountsSelectorExpanded, GetSessionsSnapshot());
                return;
            }

            await Dispatcher.RunAsync(CoreDispatcherPriority.Normal, () =>
            {
                InitializeSessions(SettingsService.Current.IsAccountsSelectorExpanded, GetSessionsSnapshot());
            });
        }

        private async void InitializeUser(MainViewModel viewModel)
        {
            var user = viewModel.CacheService.GetUser(viewModel.CacheService.Options.MyId);
            if (user == null)
            {
                user = await viewModel.ProtoService.SendAsync(new GetMe()) as User;
            }

            if (user == null)
            {
                return;
            }

            NameLabel.Text = user.GetFullName();
#if DEBUG
            PhoneLabel.Text = "+42 --- --- ----";
#else
            if (viewModel.Chats.Settings.UseTestDC)
            {
                PhoneLabel.Text = "+42 --- --- ----";
            }
            else
            {
                PhoneLabel.Text = PhoneNumber.Format(user.PhoneNumber);
            }
#endif
            Expanded.IsChecked = SettingsService.Current.IsAccountsSelectorExpanded;
            Automation.SetToolTip(Accounts, SettingsService.Current.IsAccountsSelectorExpanded ? Strings.Resources.AccDescrHideAccounts : Strings.Resources.AccDescrShowAccounts);
        }

        private static IList<ISessionService> GetSessionsSnapshot()
        {
            return TLContainer.Current.GetSessions().OrderBy(session => session.Id).ToList();
        }

        private static long GetSessionsHash(IList<ISessionService> sessions)
        {
            unchecked
            {
                var hash = 17L;
                foreach (var session in sessions)
                {
                    hash = hash * 31 + session.Id;
                }

                return hash;
            }
        }

        private User GetSessionUser(ISessionService session)
        {
            var user = session.ProtoService.GetUser(session.UserId);
            if (user == null)
            {
                _sessionUsers.TryGetValue(session.Id, out user);
            }

            return user;
        }

        private void RefreshSessionContainers()
        {
            foreach (var child in AccountSelectorPanel.Children)
            {
                var container = child as ListViewItem;
                var session = container?.Tag as ISessionService;
                var content = container?.ContentTemplateRoot as Grid;
                if (session == null || content == null)
                {
                    continue;
                }

                var user = GetSessionUser(session);
                if (user == null)
                {
                    RequestSessionUser(session);
                    continue;
                }

                var title = content.Children[2] as TextBlock;
                title.Text = user.GetFullName();
                Automation.SetToolTip(content, title.Text);

                var indicator = content.Children[1] as Rectangle;
                indicator.Visibility = session == _lifetime.ActiveItem ? Visibility.Visible : Visibility.Collapsed;

                var photo = content.Children[0] as ProfilePicture;
                photo.Source = GetSessionPhoto(session, user);
            }
        }

        // Like upstream's ProfilePictureSource: show initials until the photo is downloaded, then refresh.
        private ImageSource GetSessionPhoto(ISessionService session, User user)
        {
            var source = PlaceholderHelper.GetUser(session.ProtoService, user, 28);
            if (source != null)
            {
                return source;
            }

            var file = user.ProfilePhoto?.Small;
            if (file != null && file.Local.CanBeDownloaded && _pendingSessionPhotos.Add(((long)session.Id << 32) | (uint)file.Id))
            {
                session.ProtoService.Send(new DownloadFile(file.Id, 1, 0, 0, true), response =>
                {
                    _ = Dispatcher.RunAsync(CoreDispatcherPriority.Normal, () =>
                    {
                        _pendingSessionPhotos.Remove(((long)session.Id << 32) | (uint)file.Id);

                        if (response is File downloaded && downloaded.Local.IsDownloadingCompleted)
                        {
                            user.UpdateFile(downloaded);
                            TraceAccountSelector($"stage=photo;slot={session.Id};result=downloaded");
                            RefreshSessionContainers();
                        }
                        else
                        {
                            TraceAccountSelector($"stage=photo;slot={session.Id};result={response?.GetType().Name ?? "null"}");
                        }
                    });
                });
            }

            return PlaceholderHelper.GetUser(user, 28);
        }

        private void RequestSessionUser(ISessionService session)
        {
            if (session.UserId == 0 || !_pendingSessionUsers.Add(session.Id))
            {
                TraceAccountSelector($"stage=request;slot={session.Id};queued=0");
                return;
            }

            TraceAccountSelector($"stage=request;slot={session.Id};queued=1");
            session.ProtoService.Send(new GetUser(session.UserId), response =>
            {
                _ = Dispatcher.RunAsync(CoreDispatcherPriority.Normal, () =>
                {
                    _pendingSessionUsers.Remove(session.Id);

                    if (response is User user && user.Id == session.UserId)
                    {
                        _sessionUsers[session.Id] = user;
                        TraceAccountSelector($"stage=response;slot={session.Id};result=user");
                        InitializeSessions(SettingsService.Current.IsAccountsSelectorExpanded, GetSessionsSnapshot());
                    }
                    else
                    {
                        TraceAccountSelector($"stage=response;slot={session.Id};result={response?.GetType().Name ?? "null"}");
                    }
                });
            });
        }

        private void TraceAccountSelector(string value)
        {
            if (System.Threading.Interlocked.Decrement(ref _accountSelectorDiagnosticBudget) >= 0)
            {
                Logs.PushDiagnostics.Write("account_selector", value);
            }
        }

        private void InitializeSessions(bool show, IList<ISessionService> items)
        {
            var visibility = show ? Visibility.Visible : Visibility.Collapsed;
            AccountSelectorPanel.Visibility = visibility;
            AddAccountItem.Visibility = visibility;
            AccountSelectorSeparator.Visibility = visibility;

            var sessionsHash = GetSessionsHash(items);
            if (_accountSelectorSessionsHash == long.MinValue)
            {
                TraceAccountSelector($"stage=origin;stored={CountStoredSessions()};containers={items?.Count ?? 0}");
            }

            if (_accountSelectorSessionsHash == sessionsHash && _accountSelectorWasExpanded == show
                && AccountSelectorPanel.Children.Count == (show ? items.Count : 0))
            {
                RefreshSessionContainers();
                TraceAccountSelector($"stage=refresh;expanded={(show ? 1 : 0)};source={items.Count};rows={AccountSelectorPanel.Children.Count}");
                return;
            }

            var desiredSessions = show ? items : new List<ISessionService>();

            AccountSelectorPanel.Children.Clear();

            foreach (var session in desiredSessions)
            {
                AccountSelectorPanel.Children.Add(CreateSessionRow(session));
            }

            _accountSelectorSessionsHash = sessionsHash;
            _accountSelectorWasExpanded = show;
            TraceAccountSelector($"stage=update;expanded={(show ? 1 : 0)};source={items?.Count ?? 0};rows={AccountSelectorPanel.Children.Count}");

            RefreshSessionContainers();
            TraceAccountSelectorLayout();
        }

        private static int CountStoredSessions()
        {
            try
            {
                return SessionStorage.EnumerateStoredSessions().Count();
            }
            catch
            {
                return -1;
            }
        }

        private ListViewItem CreateSessionRow(ISessionService session)
        {
            var container = new ListViewItem
            {
                Content = session,
                Tag = session,
                ContentTemplate = Resources["SessionItemTemplate"] as DataTemplate,
                HorizontalContentAlignment = HorizontalAlignment.Stretch,
                VerticalContentAlignment = VerticalAlignment.Center,
                Padding = new Thickness(0)
            };

            container.Tapped += OnSessionRowTapped;
            container.Loaded += OnSessionRowLoaded;
            return container;
        }

        private void OnSessionRowLoaded(object sender, RoutedEventArgs e)
        {
            if (sender is ListViewItem container && container.Tag is ISessionService)
            {
                RefreshSessionContainers();
            }
        }

        private void OnSessionRowTapped(object sender, Windows.UI.Xaml.Input.TappedRoutedEventArgs e)
        {
            if (sender is ListViewItem container && container.Tag is ISessionService session && !session.IsActive)
            {
                Switch(session);
            }
        }

        private void TraceAccountSelectorLayout()
        {
            AccountSelectorPanel.UpdateLayout();

            var built = AccountSelectorPanel.Children.Count;
            var realized = 0;
            var heights = 0.0;

            foreach (var child in AccountSelectorPanel.Children)
            {
                var element = child as FrameworkElement;
                if (element == null)
                {
                    continue;
                }

                if (element.Visibility == Visibility.Visible && element.ActualHeight > 0)
                {
                    realized++;
                }

                heights += element.ActualHeight;
            }

            TraceAccountSelector($"stage=layout;built={built};realized={realized};rowsum={(int)heights};panel={(int)AccountSelectorPanel.ActualHeight};vis={(AccountSelectorPanel.Visibility == Visibility.Visible ? 1 : 0)}");
        }

        #region Recycling

        private void OnChoosingItemContainer(ListViewBase sender, ChoosingItemContainerEventArgs args)
        {
            if (args.Item is ISessionService && (args.ItemContainer == null || args.ItemContainer is Controls.NavigationViewItem || args.ItemContainer is Controls.NavigationViewItemSeparator))
            {
                args.ItemContainer = new ListViewItem();
                args.ItemContainer.Style = sender.ItemContainerStyle;
                args.ItemContainer.ContentTemplate = Resources["SessionItemTemplate"] as DataTemplate;
            }
            else if (args.Item is RootDestination destination)
            {
                if (destination == RootDestination.Separator && !(args.ItemContainer is Controls.NavigationViewItemSeparator))
                {
                    args.ItemContainer = new Controls.NavigationViewItemSeparator();
                }
                else if (destination != RootDestination.Separator && !(args.ItemContainer is Controls.NavigationViewItem))
                {
                    args.ItemContainer = new Controls.NavigationViewItem();
                    args.ItemContainer.ContextRequested += OnContextRequested;
                }
            }

            args.IsContainerPrepared = true;
        }

        private void OnContextRequested(UIElement sender, Windows.UI.Xaml.Input.ContextRequestedEventArgs args)
        {
            var container = sender as Controls.NavigationViewItem;
            if (container is ISessionService session && !session.IsActive)
            {

            }
            else if (container.Content is RootDestination destination && destination == RootDestination.AddAccount)
            {
                var alt = Window.Current.CoreWindow.GetKeyState(Windows.System.VirtualKey.Menu).HasFlag(CoreVirtualKeyStates.Down);
                var ctrl = Window.Current.CoreWindow.GetKeyState(Windows.System.VirtualKey.Control).HasFlag(CoreVirtualKeyStates.Down);
                var shift = Window.Current.CoreWindow.GetKeyState(Windows.System.VirtualKey.Shift).HasFlag(CoreVirtualKeyStates.Down);

                if (alt && !ctrl && shift)
                {
                    var flyout = new MenuFlyout();

                    flyout.CreateFlyoutItem(new RelayCommand(() => Switch(_lifetime.Create(test: false))), "Production Server", new FontIcon { Glyph = "\uE774" });
                    flyout.CreateFlyoutItem(new RelayCommand(() => Switch(_lifetime.Create(test: true))), "Test Server", new FontIcon { Glyph = "\uE825" });

                    args.ShowAt(flyout, container);
                }
            }
        }

        private void OnContainerContentChanging(ListViewBase sender, ContainerContentChangingEventArgs args)
        {
            if (args.InRecycleQueue)
            {
                return;
            }

            if (args.Item is ISessionService session)
            {
                var content = args.ItemContainer.ContentTemplateRoot as Grid;
                if (content == null)
                {
                    return;
                }

                var user = GetSessionUser(session);

                if (user == null)
                {
                    RequestSessionUser(session);
                }

                TraceAccountSelector($"stage=container;slot={session.Id};phase={args.Phase};profile={(user != null ? 1 : 0)}");

                if (args.Phase == 0)
                {
                    var title = content.Children[2] as TextBlock;
                    title.Text = user?.GetFullName() ?? Strings.Resources.Loading;

                    Automation.SetToolTip(content, title.Text);

                    var indicator = content.Children[1] as Rectangle;
                    indicator.Visibility = session == _lifetime.ActiveItem ? Visibility.Visible : Visibility.Collapsed;
                }
                else if (args.Phase == 2 && user != null)
                {
                    var photo = content.Children[0] as ProfilePicture;
                    photo.Source = GetSessionPhoto(session, user);
                }

                if (args.Phase < 2)
                {
                    args.RegisterUpdateCallback(OnContainerContentChanging);
                }
            }
            else if (args.Item is RootDestination destination)
            {
                var content = args.ItemContainer as Controls.NavigationViewItem;
                if (content != null)
                {
                    content.IsChecked = destination == _navigationViewSelected;

                    if (destination == RootDestination.SavedMessages)
                    {
                        content.FontFamily = new FontFamily("ms-appx:///Assets/Fonts/Telegram.ttf#Telegram");
                    }
                    else
                    {
                        content.FontFamily = new FontFamily("Segoe MDL2 Assets");
                    }
                }

                switch (destination)
                {
                    case RootDestination.AddAccount:
                        content.Text = Strings.Resources.AddAccount;
                        content.Glyph = "\uE109";
                        break;

                    case RootDestination.NewChat:
                        content.Text = Strings.Resources.NewGroup;
                        content.Glyph = "\uE902";
                        break;
                    case RootDestination.NewSecretChat:
                        content.Text = Strings.Resources.NewSecretChat;
                        content.Glyph = "\uE1F6";
                        break;
                    case RootDestination.NewChannel:
                        content.Text = Strings.Resources.NewChannel;
                        content.Glyph = "\uE789";
                        break;

                    case RootDestination.Chats:
                        content.Text = Strings.Resources.FilterChats;
                        content.Glyph = "\uE8BD";
                        break;
                    case RootDestination.Contacts:
                        content.Text = Strings.Resources.Contacts;
                        content.Glyph = "\uE716";
                        break;
                    case RootDestination.Calls:
                        content.Text = Strings.Resources.Calls;
                        content.Glyph = "\uE717";
                        break;
                    case RootDestination.Settings:
                        content.Text = Strings.Resources.Settings;
                        content.Glyph = "\uE115";
                        break;

                    case RootDestination.SavedMessages:
                        content.Text = Strings.Resources.SavedMessages;
                        content.Glyph = "\uE907";
                        break;

                }
            }
        }

        #endregion

        private void Expand_Click(object sender, RoutedEventArgs e)
        {
            SettingsService.Current.IsAccountsSelectorExpanded = !SettingsService.Current.IsAccountsSelectorExpanded;

            InitializeSessions(SettingsService.Current.IsAccountsSelectorExpanded, GetSessionsSnapshot());
            Expanded.IsChecked = SettingsService.Current.IsAccountsSelectorExpanded;

            Automation.SetToolTip(Accounts, SettingsService.Current.IsAccountsSelectorExpanded ? Strings.Resources.AccDescrHideAccounts : Strings.Resources.AccDescrShowAccounts);
        }

        private void OnAddAccountTapped(object sender, Windows.UI.Xaml.Input.TappedRoutedEventArgs e)
        {
            Switch(_lifetime.Create());
        }

        private void OnItemClick(object sender, ItemClickEventArgs e)
        {
            if (e.ClickedItem is ISessionService session)
            {
                if (session.IsActive)
                {
                    return;
                }

                Switch(session);
            }
            else if (e.ClickedItem is RootDestination destination)
            {
                if (destination == RootDestination.AddAccount)
                {
                    Switch(_lifetime.Create());
                }
                else if (_navigationService?.Frame?.Content is IRootContentPage content)
                {
                    content.NavigationView_ItemClick(destination);
                }
            }

            Navigation.IsPaneOpen = false;

            var scroll = NavigationViewList.GetScrollViewer();
            if (scroll != null)
            {
                scroll.ChangeView(null, 0, null, true);
            }
        }

        #region Exposed

        public void ShowAccountSwitcher(FrameworkElement anchor)
        {
            var flyout = new MenuFlyout();
            var sessions = GetSessionsSnapshot();
            for (var index = 0; index < sessions.Count; index++)
            {
                var session = sessions[index];
                var name = GetSessionUser(session)?.GetFullName();
                var text = string.IsNullOrWhiteSpace(name) ? $"{Strings.Resources.Account} {index + 1}" : name;
                flyout.CreateFlyoutItem(new RelayCommand(() =>
                {
                    if (!session.IsActive && _lifetime.Items.Contains(session))
                    {
                        Switch(session);
                    }
                }), text, new FontIcon { Glyph = session.IsActive ? "\uE73E" : "\uE77B" });
            }

            flyout.CreateFlyoutSeparator();
            flyout.CreateFlyoutItem(new RelayCommand(() => Switch(_lifetime.Create())), Strings.Resources.AddAccount, new FontIcon { Glyph = "\uE710" });
            flyout.ShowAt(anchor);
        }

        public void SetSelectedIndex(RootDestination value)
        {
            _navigationViewSelected = value;

            void SetChecked(RootDestination destination, RootDestination target)
            {
                var selector = NavigationViewList.ContainerFromItem(_navigationViewItems.FirstOrDefault(x => x is RootDestination y && y == destination)) as Controls.NavigationViewItem;
                if (selector != null)
                {
                    selector.IsChecked = destination == target;
                }
            }

            SetChecked(RootDestination.Chats, value);
            SetChecked(RootDestination.Contacts, value);
            SetChecked(RootDestination.Calls, value);
            SetChecked(RootDestination.Settings, value);
        }

        #endregion

        public void ShowEditor(ThemeCustomInfo theme)
        {
            var resize = ThemePage == null;

            FindName("ThemePage");
            ThemePage.Load(theme);

            if (resize)
            {
                MainColumn.Width = new GridLength(ActualWidth, GridUnitType.Pixel);

                var view = ApplicationView.GetForCurrentView();
                var size = view.VisibleBounds;

                view.TryResizeView(new Size(size.Width + 320, size.Height));
                ApplicationView.PreferredLaunchViewSize = new Size(size.Width, size.Height);

                MainColumn.Width = new GridLength(1, GridUnitType.Star);
            }
        }

        public void HideEditor()
        {
            UnloadObject(ThemePage);

            var view = ApplicationView.GetForCurrentView();
            view.TryResizeView(ApplicationView.PreferredLaunchViewSize);
        }
    }

    public interface IRootContentPage
    {
        RootPage Root { get; set; }

        void NavigationView_ItemClick(RootDestination destination);

        void Dispose();
    }

    public enum RootDestination
    {
        AddAccount,

        NewChat,
        NewSecretChat,
        NewChannel,

        Chats,
        Contacts,
        Calls,
        Settings,

        InviteFriends,

        SavedMessages,
        Separator
    }
}
