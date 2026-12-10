using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Telegram.Td.Api;
using Khoilegram.Common;
using Khoilegram.Services;
using Khoilegram.Views.Popups;
using Khoilegram.Views.Settings;
using Windows.UI.Xaml.Controls;
using Windows.UI.Xaml.Navigation;

namespace Khoilegram.ViewModels.Settings
{
    public class SettingsStorageViewModel : TLViewModelBase
    {
        private const int ChatLimit = 25;
        private const int SecondsPerDay = 24 * 60 * 60;
        private int _pageVersion;
        private bool _clearing;
        private bool _hasFastStatistics;
        private string _status;
        private StorageStatisticsFast _statisticsFast;
        private StorageStatistics _statistics;
        private StorageStatisticsByChat _totalStatistics;

        public SettingsStorageViewModel(IProtoService protoService, ICacheService cacheService, ISettingsService settingsService, IEventAggregator aggregator)
            : base(protoService, cacheService, settingsService, aggregator)
        {
            ChangeTtlCommand = new RelayCommand(ChangeTtlExecute);
            ClearCacheCommand = new RelayCommand(() => Clear(_totalStatistics));
            DetailsCommand = new RelayCommand(async () => await LoadAsync(true));
            RefreshCommand = new RelayCommand(async () => await LoadAsync(Statistics != null));
        }

        public RelayCommand ChangeTtlCommand { get; }
        public RelayCommand ClearCacheCommand { get; }
        public RelayCommand DetailsCommand { get; }
        public RelayCommand RefreshCommand { get; }

        public override Task OnNavigatedToAsync(object parameter, NavigationMode mode, IDictionary<string, object> state)
        {
            return LoadAsync(false);
        }

        public override Task OnNavigatedFromAsync(IDictionary<string, object> pageState, bool suspending)
        {
            if (!suspending)
            {
                _pageVersion++;
                IsLoading = false;
            }
            return base.OnNavigatedFromAsync(pageState, suspending);
        }

        public int FilesTtl => CacheService.Options.UseStorageOptimizer
            ? (int)(CacheService.Options.StorageMaxTimeFromLastAccess / SecondsPerDay) : 0;

        public StorageStatisticsFast StatisticsFast
        {
            get => _statisticsFast;
            private set => Set(ref _statisticsFast, value);
        }

        public StorageStatistics Statistics
        {
            get => _statistics;
            private set => Set(ref _statistics, value);
        }

        public StorageStatisticsByChat TotalStatistics
        {
            get => _totalStatistics;
            private set => Set(ref _totalStatistics, value);
        }

        public bool HasFastStatistics
        {
            get => _hasFastStatistics;
            private set => Set(ref _hasFastStatistics, value);
        }

        public string Status
        {
            get => _status;
            private set => Set(ref _status, value);
        }

        private async Task LoadAsync(bool includeDetails)
        {
            if (IsLoading || _clearing)
            {
                return;
            }
            IsLoading = true;
            Status = string.Empty;
            var version = _pageVersion;
            var watch = System.Diagnostics.Stopwatch.StartNew();
            try
            {
                var fast = await ProtoService.SendAsync(new GetStorageStatisticsFast()) as StorageStatisticsFast;
                if (version != _pageVersion)
                {
                    return;
                }
                if (fast != null)
                {
                    StatisticsFast = fast;
                    HasFastStatistics = true;
                }
                else
                {
                    Status = Text("StorageUnavailable");
                }

                if (includeDetails)
                {
                    var detailed = await ProtoService.SendAsync(new GetStorageStatistics(ChatLimit)) as StorageStatistics;
                    if (version != _pageVersion)
                    {
                        return;
                    }
                    if (detailed != null)
                    {
                        ApplyDetails(detailed);
                        Status = TotalStatistics.Size == 0 ? Strings.Resources.CacheEmpty : string.Empty;
                    }
                    else
                    {
                        Status = Text("StorageUnavailable");
                    }
                }
                Logs.PushDiagnostics.Write("settings.storage", $"fast={fast != null};details={includeDetails};elapsed_ms={watch.ElapsedMilliseconds}");
            }
            catch (Exception error)
            {
                if (version == _pageVersion)
                {
                    Status = Text("StorageUnavailable");
                }
                Logs.PushDiagnostics.Write("settings.storage", $"result=error;hresult=0x{error.HResult:X8}");
            }
            finally
            {
                if (version == _pageVersion)
                {
                    IsLoading = false;
                }
            }
        }

        public async void Clear(StorageStatisticsByChat byChat)
        {
            if (_clearing || IsLoading)
            {
                return;
            }

            var version = _pageVersion;
            if (byChat == null)
            {
                await LoadAsync(true);
                if (IsLoading || _clearing || version != _pageVersion)
                {
                    return;
                }
                byChat = TotalStatistics;
            }
            if (byChat?.ByFileType == null || byChat.ByFileType.Count == 0)
            {
                Status = Text("StorageNoRemovableCache");
                return;
            }

            _clearing = true;
            try
            {
                var dialog = new SettingsStorageOptimizationPage(ProtoService, byChat);
                if (await dialog.ShowQueuedAsync() != ContentDialogResult.Primary || dialog.SelectedItems.IsEmpty() || version != _pageVersion)
                {
                    return;
                }

                var chats = byChat.ChatId != 0 ? new[] { byChat.ChatId } : Array.Empty<long>();
                var excluded = byChat.ChatId == 0 && byChat != _totalStatistics
                    ? Statistics.ByChat.Where(chat => chat.ChatId != 0).Select(chat => chat.ChatId).ToArray()
                    : Array.Empty<long>();

                IsLoading = true;
                Status = string.Empty;
                var originalFilesSize = StatisticsFast?.FilesSize;
                var response = await ProtoService.SendAsync(new OptimizeStorage(0, 0, 0, 0, dialog.SelectedItems, chats, excluded, false, ChatLimit));
                if (version != _pageVersion)
                {
                    return;
                }
                if (response is StorageStatistics stats)
                {
                    ApplyDetails(stats);
                    PlaceholderHelper.ClearAvatarCache();
                    var fast = await ProtoService.SendAsync(new GetStorageStatisticsFast()) as StorageStatisticsFast;
                    if (version == _pageVersion)
                    {
                        StatisticsFast = fast;
                        HasFastStatistics = fast != null;
                        Status = fast == null || !originalFilesSize.HasValue ? Strings.Resources.CacheWasCleared :
                            fast.FilesSize < originalFilesSize.Value
                                ? string.Format(Text("StorageFreed"), Converters.FileSizeConverter.Convert(originalFilesSize.Value - fast.FilesSize, true))
                                : Text("StorageNoRemovableCache");
                    }
                }
                else
                {
                    Status = Text("StorageUnavailable");
                }
            }
            catch (Exception error)
            {
                if (version == _pageVersion)
                {
                    Status = Text("StorageUnavailable");
                }
                Logs.PushDiagnostics.Write("settings.storage_clear", $"result=error;hresult=0x{error.HResult:X8}");
            }
            finally
            {
                _clearing = false;
                if (version == _pageVersion)
                {
                    IsLoading = false;
                }
            }
        }

        private void ApplyDetails(StorageStatistics value)
        {
            var total = new Dictionary<Type, StorageStatisticsByFileType>();
            var rows = new List<StorageStatisticsByChat>();
            foreach (var chat in value.ByChat)
            {
                var selected = new List<StorageStatisticsByFileType>();
                long size = 0;
                var count = 0;

                foreach (var entry in chat.ByFileType)
                {
                    if (entry.FileType == null || entry.FileType is FileTypeProfilePhoto || entry.FileType is FileTypeWallpaper)
                    {
                        continue;
                    }
                    selected.Add(entry);
                    size += entry.Size;
                    count += entry.Count;

                    var kind = entry.FileType.GetType();
                    if (!total.TryGetValue(kind, out var aggregate))
                    {
                        aggregate = new StorageStatisticsByFileType(entry.FileType, 0, 0);
                        total.Add(kind, aggregate);
                    }
                    aggregate.Size += entry.Size;
                    aggregate.Count += entry.Count;
                }

                if (selected.Count > 0)
                {
                    rows.Add(new StorageStatisticsByChat { ChatId = chat.ChatId, Size = size, Count = count, ByFileType = selected });
                }
            }

            var sizeTotal = total.Values.Sum(entry => entry.Size);
            var countTotal = total.Values.Sum(entry => entry.Count);
            TotalStatistics = new StorageStatisticsByChat { Size = sizeTotal, Count = countTotal, ByFileType = total.Values.ToList() };
            Statistics = new StorageStatistics { Size = sizeTotal, Count = countTotal, ByChat = rows };
        }

        private async void ChangeTtlExecute()
        {
            var days = FilesTtl;
            var options = new[]
            {
                new SelectRadioItem(3, Locale.Declension("Days", 3), days == 3),
                new SelectRadioItem(7, Locale.Declension("Weeks", 1), days == 7),
                new SelectRadioItem(30, Locale.Declension("Months", 1), days == 30),
                new SelectRadioItem(0, Strings.Resources.KeepMediaForever, days == 0)
            };

            var dialog = new SelectRadioPopup(options)
            {
                Title = Strings.Resources.KeepMedia,
                PrimaryButtonText = Strings.Resources.OK,
                SecondaryButtonText = Strings.Resources.Cancel
            };
            if (await dialog.ShowQueuedAsync() == ContentDialogResult.Primary && dialog.SelectedIndex is int value)
            {
                CacheService.Options.StorageMaxTimeFromLastAccess = value * SecondsPerDay;
                CacheService.Options.UseStorageOptimizer = value > 0;
                RaisePropertyChanged(() => FilesTtl);
            }
        }

        private static string Text(string key) => LocaleService.Current.GetString("Additional." + key);
    }
}
