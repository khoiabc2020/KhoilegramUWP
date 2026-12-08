using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using System.Threading.Tasks;
using Khoilegram.Common;
using Khoilegram.Entities;
using Windows.Storage;
using Windows.Storage.Search;
using Windows.UI.Core;
using Windows.UI.ViewManagement;
using Windows.UI.Xaml;
using Windows.UI.Xaml.Data;

namespace Khoilegram.Collections
{
    public class MediaLibraryCollection : IncrementalCollection<StorageMedia>, ISupportIncrementalLoading
    {
        private readonly CoreDispatcher _dispatcher;
        private readonly DisposableMutex _loadMoreLock;

        private StorageFileQueryResult _query;
        private uint _startIndex;
        private bool _hasMoreFiles = true;

        private MediaLibraryCollection()
        {
            _dispatcher = Window.Current.Dispatcher;
            _loadMoreLock = new DisposableMutex();
        }

        private static Dictionary<int, WeakReference<MediaLibraryCollection>> _windowContext = new Dictionary<int, WeakReference<MediaLibraryCollection>>();
        public static MediaLibraryCollection GetForCurrentView()
        {
            var id = ApplicationView.GetApplicationViewIdForWindow(Window.Current.CoreWindow);
            if (_windowContext.TryGetValue(id, out WeakReference<MediaLibraryCollection> reference) && reference.TryGetTarget(out MediaLibraryCollection value))
            {
                return value;
            }

            var context = new MediaLibraryCollection();
            _windowContext[id] = new WeakReference<MediaLibraryCollection>(context);

            return context;
        }

        public static void ResetForCurrentView()
        {
            GetForCurrentView().OnContentsChanged(null, null);
        }

        private async void OnContentsChanged(IStorageQueryResultBase sender, object args)
        {
            await _dispatcher.RunAsync(CoreDispatcherPriority.Normal, () =>
            {
                _startIndex = 0;
                _hasMoreFiles = true;
                HasMoreItems = true;
                Clear();
            });
        }

        protected override bool GetHasMoreItems() => _hasMoreFiles;

        public override async Task<IList<StorageMedia>> LoadDataAsync()
        {
            if (IsLoading || !_hasMoreFiles)
            {
                return Array.Empty<StorageMedia>();
            }

            IsLoading = true;
            try
            {
                return await Task.Run<IList<StorageMedia>>(async () =>
                {
                    using (await _loadMoreLock.WaitAsync())
                    {
                        if (_query == null)
                        {
                            var queryOptions = new QueryOptions(CommonFileQuery.OrderByDate, Constants.MediaTypes);
                            queryOptions.FolderDepth = FolderDepth.Deep;

                            _query = KnownFolders.PicturesLibrary.CreateFileQueryWithOptions(queryOptions);
                            _query.ContentsChanged += OnContentsChanged;
                            _startIndex = 0;
                        }

                        var items = new List<StorageMedia>();
                        const uint pageSize = 10;
                        var result = await _query.GetFilesAsync(_startIndex, pageSize);
                        _startIndex += (uint)result.Count;
                        _hasMoreFiles = result.Count == pageSize;

                        foreach (var file in result)
                        {
                            if (await StorageMedia.CreateAsync(file) is StorageMedia storage)
                                items.Add(storage);
                        }

                        Logs.PushDiagnostics.Write("media.library", $"result=ok;count={items.Count}");
                        return items;
                    }
                });
            }
            catch (Exception error)
            {
                _hasMoreFiles = false;
                Logs.PushDiagnostics.Write("media.library", $"result=unavailable;hresult=0x{error.HResult:X8}");
                return Array.Empty<StorageMedia>();
            }
            finally
            {
                IsLoading = false;
            }
        }
    }
}
