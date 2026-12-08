using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using Telegram.Td.Api;
using Khoilegram.Collections;
using Khoilegram.Common;
using Khoilegram.Controls;
using Khoilegram.Navigation;
using Khoilegram.Services;
using Khoilegram.Views.Host;
using Windows.ApplicationModel.Resources.Core;
using Windows.UI.Xaml;
using Windows.UI.Xaml.Controls;
using Windows.UI.Xaml.Navigation;

namespace Khoilegram.ViewModels.Settings
{
    public class SettingsLanguageViewModel : TLViewModelBase
    {
        private readonly ILocaleService _localeService;
        private LanguagePackInfo[] _catalog = Array.Empty<LanguagePackInfo>();
        private string _query = string.Empty;
        private string _status;
        private bool _canRetry;
        private bool _installedOnly;
        private int _loadVersion;

        public SettingsLanguageViewModel(IProtoService protoService, ICacheService cacheService, ISettingsService settingsService, IEventAggregator aggregator, ILocaleService localeService)
            : base(protoService, cacheService, settingsService, aggregator)
        {
            _localeService = localeService;
            Items = new MvxObservableCollection<LanguageRow>();
            ChangeCommand = new RelayCommand<LanguageRow>(ChangeExecute);
            DeleteCommand = new RelayCommand<LanguageRow>(DeleteExecute);
            RetryCommand = new RelayCommand(async () => await LoadAsync());
        }

        public MvxObservableCollection<LanguageRow> Items { get; }
        public RelayCommand<LanguageRow> ChangeCommand { get; }
        public RelayCommand<LanguageRow> DeleteCommand { get; }
        public RelayCommand RetryCommand { get; }

        public string Status
        {
            get => _status;
            private set => Set(ref _status, value);
        }

        public bool CanRetry
        {
            get => _canRetry;
            private set => Set(ref _canRetry, value);
        }

        public override Task OnNavigatedToAsync(object parameter, NavigationMode mode, IDictionary<string, object> state)
        {
            return LoadAsync();
        }

        public override Task OnNavigatedFromAsync(IDictionary<string, object> pageState, bool suspending)
        {
            if (!suspending)
            {
                _loadVersion++;
                IsLoading = false;
            }
            return base.OnNavigatedFromAsync(pageState, suspending);
        }

        private async Task LoadAsync()
        {
            if (IsLoading)
            {
                return;
            }

            var version = ++_loadVersion;
            CanRetry = false;
            IsLoading = true;
            try
            {
                var local = await ProtoService.SendAsync(new GetLocalizationTargetInfo(true)) as LocalizationTargetInfo;
                if (version != _loadVersion)
                {
                    return;
                }
                if (local?.LanguagePacks?.Count > 0 && _catalog.Length == 0)
                {
                    SetCatalog(local.LanguagePacks);
                }

                var request = ProtoService.SendAsync(new GetLocalizationTargetInfo(false));
                var remote = await Task.WhenAny(request, Task.Delay(8000)) == request
                    ? await request as LocalizationTargetInfo : null;
                if (version != _loadVersion)
                {
                    return;
                }
                if (remote?.LanguagePacks?.Count > 0)
                {
                    SetCatalog(remote.LanguagePacks.Concat(local?.LanguagePacks ?? Array.Empty<LanguagePackInfo>()));
                    Logs.PushDiagnostics.Write("settings.languages", $"result=ok;total={_catalog.Length};official={_catalog.Count(item => item.IsOfficial)}");
                }
                else
                {
                    CanRetry = true;
                    UpdateResults();
                }
            }
            catch (Exception error)
            {
                if (version == _loadVersion)
                {
                    CanRetry = true;
                    UpdateResults();
                }
                Logs.PushDiagnostics.Write("settings.languages", $"result=error;hresult=0x{error.HResult:X8}");
            }
            finally
            {
                if (version == _loadVersion)
                {
                    IsLoading = false;
                }
            }
        }

        private void SetCatalog(IEnumerable<LanguagePackInfo> packs)
        {
            _catalog = packs.Where(pack => !string.IsNullOrWhiteSpace(pack?.Id))
                .GroupBy(pack => pack.Id, StringComparer.OrdinalIgnoreCase)
                .Select(group => group.First())
                .OrderByDescending(pack => pack.Id == _localeService.Language)
                .ThenByDescending(pack => pack.IsInstalled)
                .ThenByDescending(pack => pack.IsOfficial)
                .ThenBy(pack => pack.Name, StringComparer.CurrentCultureIgnoreCase)
                .ToArray();
            UpdateResults();
        }

        public void Filter(string query, bool installedOnly)
        {
            _query = query?.Trim() ?? string.Empty;
            _installedOnly = installedOnly;
            UpdateResults();
        }

        private void UpdateResults()
        {
            var current = _localeService.Language;
            var comparer = CultureInfo.CurrentCulture.CompareInfo;
            bool Matches(string value) => comparer.IndexOf(value ?? string.Empty, _query,
                CompareOptions.IgnoreCase | CompareOptions.IgnoreNonSpace) >= 0;

            Items.ReplaceWith(_catalog.Where(pack =>
                (pack.IsInstalled || pack.Id == current || !_installedOnly) &&
                (_query.Length == 0 || Matches(pack.Name) || Matches(pack.NativeName) || Matches(pack.Id)))
                .Select(pack => new LanguageRow(pack, pack.Id == current)));

            if (CanRetry)
            {
                Status = _catalog.Length > 0 ? Text("LanguageOffline") : Text("LanguageLoadFailed");
            }
            else
            {
                Status = Items.Count == 0 && (_query.Length > 0 || _installedOnly) ? Strings.Resources.NoResult : string.Empty;
            }
        }

        private async void ChangeExecute(LanguageRow row)
        {
            if (row == null || row.IsCurrent || IsLoading)
            {
                return;
            }

            IsLoading = true;
            try
            {
                if (!(await _localeService.SetLanguageAsync(row.Pack, true) is Ok))
                {
                    Status = Text("LanguageChangeFailed");
                    return;
                }

                SetCatalog(_catalog);
                foreach (var window in WindowContext.ActiveWrappers.ToArray())
                {
                    window.Dispatcher.Dispatch(() =>
                    {
                        ResourceContext.GetForCurrentView().Reset();
                        if (window.Content is RootPage root)
                        {
                            root.UpdateComponent();
                        }
                    });
                }
            }
            catch (Exception error)
            {
                Status = Text("LanguageChangeFailed");
                Logs.PushDiagnostics.Write("settings.language_change", $"result=error;hresult=0x{error.HResult:X8}");
            }
            finally
            {
                IsLoading = false;
            }
        }

        private async void DeleteExecute(LanguageRow row)
        {
            if (row?.CanDelete != true || IsLoading)
            {
                return;
            }

            IsLoading = true;
            try
            {
                var confirm = await MessagePopup.ShowAsync(Strings.Resources.DeleteLocalization, Strings.Resources.AppName, Strings.Resources.Delete, Strings.Resources.Cancel);
                if (confirm != ContentDialogResult.Primary)
                {
                    return;
                }
                if (await ProtoService.SendAsync(new DeleteLanguagePack(row.Pack.Id)) is Ok)
                {
                    SetCatalog(_catalog.Where(pack => pack.Id != row.Pack.Id));
                }
                else
                {
                    Status = Strings.Resources.ErrorOccurred;
                }
            }
            finally
            {
                IsLoading = false;
            }
        }

        internal static string Text(string key) => LocaleService.Current.GetString("Additional." + key);
    }

    public sealed class LanguageRow
    {
        internal LanguageRow(LanguagePackInfo pack, bool isCurrent)
        {
            Pack = pack;
            IsCurrent = isCurrent;
        }

        public LanguagePackInfo Pack { get; }
        public bool IsCurrent { get; }
        public string Title => string.IsNullOrWhiteSpace(Pack.NativeName) ? Pack.Name : Pack.NativeName;
        public bool CanDelete => Pack.IsInstalled && !IsCurrent;
        public Visibility SelectionVisibility => IsCurrent ? Visibility.Visible : Visibility.Collapsed;

        public string Detail
        {
            get
            {
                var code = Pack.Id;
                var name = string.Equals(Title, Pack.Name, StringComparison.CurrentCultureIgnoreCase) ? string.Empty : Pack.Name;
                var status = Pack.IsOfficial ? string.Empty : SettingsLanguageViewModel.Text("LanguageCommunity");
                if (Pack.TranslatedStringCount < Pack.TotalStringCount && Pack.TotalStringCount > 0)
                {
                    var percentage = (double)Pack.TranslatedStringCount / Pack.TotalStringCount;
                    status = string.Join(" · ", new[] { status, percentage.ToString("P0", CultureInfo.CurrentCulture) }
                        .Where(value => !string.IsNullOrEmpty(value)));
                }
                return string.Join(" · ", new[] { name, code, status }.Where(value => !string.IsNullOrEmpty(value)));
            }
        }
    }
}
