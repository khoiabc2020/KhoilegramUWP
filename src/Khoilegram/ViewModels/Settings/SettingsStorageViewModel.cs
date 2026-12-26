using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Telegram.Td.Api;
using Khoilegram.Common;
using Khoilegram.Controls;
using Khoilegram.Services;
using Khoilegram.Views.Popups;
using Khoilegram.Views.Settings;
using Windows.UI.Xaml.Controls;
using Windows.UI.Xaml.Navigation;

namespace Khoilegram.ViewModels.Settings
{
    public class SettingsStorageViewModel : TLViewModelBase
    {
        private const int ChatPageSize = 25;
        private const int KibibytesPerMegabyte = 1024;
        private const long NoAgeLimitSeconds = int.MaxValue;
        private int _chatLimit = ChatPageSize;
        private const int SecondsPerDay = 24 * 60 * 60;
        private int _pageVersion;
        private bool _clearing;
        private bool _changingRetention;
        private long? _cacheLimitKib;
        private bool _hasMoreChats;
        private string _status;
        private StorageStatisticsFast _statisticsFast;
        private StorageStatistics _statistics;
        private StorageStatisticsByChat _totalStatistics;

        public SettingsStorageViewModel(IProtoService protoService, ICacheService cacheService, ISettingsService settingsService, IEventAggregator aggregator)
            : base(protoService, cacheService, settingsService, aggregator)
        {
            ChangeTtlCommand = new RelayCommand(ChangeTtlExecute);
            ChangeCacheLimitCommand = new RelayCommand(ChangeCacheLimitExecute);
            ClearCacheCommand = new RelayCommand(() => Clear(_totalStatistics));
            DetailsCommand = new RelayCommand(async () =>
            {
                if (IsLoading || _clearing || !HasMoreChats) return;
                _chatLimit += ChatPageSize;
                await LoadAsync();
            });
            RefreshCommand = new RelayCommand(async () => await LoadAsync());
        }

        public RelayCommand ChangeTtlCommand { get; }
        public RelayCommand ChangeCacheLimitCommand { get; }
        public RelayCommand ClearCacheCommand { get; }
        public RelayCommand DetailsCommand { get; }
        public RelayCommand RefreshCommand { get; }

        public override Task OnNavigatedToAsync(object parameter, NavigationMode mode, IDictionary<string, object> state)
        {
            return LoadAsync();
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

        public int FilesTtl => CacheService.Options.UseStorageOptimizer &&
            CacheService.Options.StorageMaxTimeFromLastAccess < NoAgeLimitSeconds
            ? (int)(CacheService.Options.StorageMaxTimeFromLastAccess / SecondsPerDay) : 0;

        private long CacheLimitKib => _cacheLimitKib ?? CacheService.Options.StorageMaxFilesSize;

        public string CacheLimitLabel => FormatCacheLimit(CacheLimitKib);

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

        public bool HasMoreChats
        {
            get => _hasMoreChats;
            private set => Set(ref _hasMoreChats, value);
        }

        public bool HasRemovableCache => TotalStatistics?.Size > 0;

        public StorageStatisticsByChat TotalStatistics
        {
            get => _totalStatistics;
            private set => Set(ref _totalStatistics, value);
        }

        public string Status
        {
            get => _status;
            private set => Set(ref _status, value);
        }

        private async Task LoadAsync()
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
                }

                var detailed = await ProtoService.SendAsync(new GetStorageStatistics(_chatLimit)) as StorageStatistics;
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
                if (!_cacheLimitKib.HasValue)
                {
                    var limit = await ProtoService.SendAsync(new GetOption("storage_max_files_size"));
                    if (version != _pageVersion) return;
                    if (limit is OptionValueInteger configured)
                        _cacheLimitKib = configured.Value;
                    else if (limit is OptionValueEmpty)
                        _cacheLimitKib = 0;
                    RaisePropertyChanged(() => CacheLimitLabel);
                }
                Logs.PushDiagnostics.Write("settings.storage", $"fast={fast != null};details={detailed != null};elapsed_ms={watch.ElapsedMilliseconds}");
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

        public async void Clear(StorageStatisticsByChat byChat, StorageChartItem category = null)
        {
            if (_clearing || IsLoading)
            {
                return;
            }

            var version = _pageVersion;
            if (byChat == null)
            {
                await LoadAsync();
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
                var dialog = new SettingsStorageOptimizationPage(ProtoService, byChat, category, byChat == _totalStatistics);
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
                var response = await ProtoService.SendAsync(new OptimizeStorage
                {
                    Size = 0,
                    Ttl = 0,
                    Count = 0,
                    ImmunityDelay = 0,
                    FileTypes = dialog.SelectedItems,
                    ChatIds = chats,
                    ExcludeChatIds = excluded,
                    ReturnDeletedFileStatistics = false,
                    ChatLimit = _chatLimit
                });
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
                    if (entry.Size <= 0 || entry.FileType == null || entry.FileType is FileTypeProfilePhoto || entry.FileType is FileTypeWallpaper)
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
            Statistics = new StorageStatistics
            {
                Size = sizeTotal,
                Count = countTotal,
                ByChat = rows.OrderBy(row => row.ChatId == 0).ThenByDescending(row => row.Size).ToList()
            };
            HasMoreChats = _chatLimit < 250 && value.ByChat.Count(chat => chat.ChatId != 0) >= _chatLimit
                && rows.Any(chat => chat.ChatId == 0);
            RaisePropertyChanged(() => HasRemovableCache);
        }

        private async void ChangeTtlExecute()
        {
            if (_changingRetention || _clearing || IsLoading) return;
            _changingRetention = true;
            try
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
                if (await dialog.ShowQueuedAsync() != ContentDialogResult.Primary || !(dialog.SelectedIndex is int value))
                    return;

                CacheService.Options.StorageMaxTimeFromLastAccess = value > 0 ? value * SecondsPerDay : NoAgeLimitSeconds;
                CacheService.Options.UseStorageOptimizer = value > 0 || CacheLimitKib > 0;
                RaisePropertyChanged(() => FilesTtl);
            }
            catch (Exception exception)
            {
                Status = Text("StorageUnavailable");
                Logs.PushDiagnostics.WriteException("settings.storage_retention", exception);
            }
            finally
            {
                _changingRetention = false;
            }
        }

        private async void ChangeCacheLimitExecute()
        {
            if (_changingRetention || _clearing || IsLoading) return;
            _changingRetention = true;
            try
            {
                var current = CacheLimitKib;
                var choices = new[] { 256, 512, 1024, 2048, 5120, 0 };
                var dialog = new SelectRadioPopup(choices.Select(mb =>
                {
                    var kib = mb * KibibytesPerMegabyte;
                    return new SelectRadioItem(kib, FormatCacheLimit(kib), kib == current);
                }).ToArray())
                {
                    Title = Text("StorageCacheLimit"),
                    PrimaryButtonText = Strings.Resources.OK,
                    SecondaryButtonText = Strings.Resources.Cancel
                };
                if (await dialog.ShowQueuedAsync() != ContentDialogResult.Primary || !(dialog.SelectedIndex is int limit))
                    return;

                var days = FilesTtl;
                OptionValue option = limit > 0 ? (OptionValue)new OptionValueInteger(limit) : new OptionValueEmpty();
                if (!(await ProtoService.SendAsync(new SetOption("storage_max_files_size", option)) is Ok))
                {
                    Status = Text("StorageUnavailable");
                    return;
                }

                _cacheLimitKib = limit;
                if (days == 0)
                    CacheService.Options.StorageMaxTimeFromLastAccess = NoAgeLimitSeconds;
                CacheService.Options.UseStorageOptimizer = limit > 0 || days > 0;
                RaisePropertyChanged(() => CacheLimitLabel);
                RaisePropertyChanged(() => FilesTtl);
            }
            catch (Exception exception)
            {
                Status = Text("StorageUnavailable");
                Logs.PushDiagnostics.WriteException("settings.storage_limit", exception);
            }
            finally
            {
                _changingRetention = false;
            }
        }

        private static string FormatCacheLimit(long kib) => kib > 0
            ? Converters.FileSizeConverter.Convert(kib * 1024, true)
            : Text("StorageCacheLimitDefault");

        private static string Text(string key) => LocaleService.Current.GetString("Additional." + key);
    }
}
