using System;
using System.Runtime.InteropServices.WindowsRuntime;
using System.Threading;
using System.Threading.Tasks;
using Telegram.Td.Api;
using Khoilegram.Services;
using Windows.Foundation;
using Windows.Storage;
using Windows.Storage.Streams;

namespace Khoilegram.Common
{
    public class RemoteFileStream : IRandomAccessStream
    {
        private sealed class DownloadState
        {
            internal File File;
            internal TaskCompletionSource<bool> Changed;
        }

        private readonly DownloadState _state;
        private readonly IProtoService _protoService;
        private readonly SemaphoreSlim _reader = new SemaphoreSlim(1, 1);
        private readonly CancellationTokenSource _closed = new CancellationTokenSource();
        private IRandomAccessStream _fileStream;
        private string _path;
        private long _offset;

        public RemoteFileStream(IProtoService service, File file, TimeSpan duration)
            : this(service, new DownloadState { File = file }, 0) { }

        private RemoteFileStream(IProtoService service, DownloadState state, ulong position)
        {
            _protoService = service;
            _state = state;
            Seek(position);
        }

        public int FileId => _state.File.Id;
        public bool CanRead => true;
        public bool CanWrite => false;
        public ulong Position => (ulong)Interlocked.Read(ref _offset);
        public ulong Size
        {
            get => (ulong)(_state.File.Size > 0 ? _state.File.Size : _state.File.ExpectedSize);
            set => throw new NotSupportedException();
        }

        public void Seek(ulong position) => Interlocked.Exchange(ref _offset, checked((long)position));

        private async Task<string> WaitForDataAsync(long offset, uint count, CancellationToken token)
        {
            bool requested = false;
            using (var deadline = CancellationTokenSource.CreateLinkedTokenSource(token))
            {
                deadline.CancelAfter(TimeSpan.FromSeconds(30));
                var timeout = Task.Delay(Timeout.Infinite, deadline.Token);
                try
                {
                    while (true)
                    {
                        token.ThrowIfCancellationRequested();
                        Task changed;
                        int id;
                        lock (_state)
                        {
                            var file = _state.File;
                            id = file.Id;
                            var local = file.Local;
                            var end = local.DownloadOffset + local.DownloadedPrefixSize;
                            if (!string.IsNullOrEmpty(local.Path) && (local.IsDownloadingCompleted ||
                                (local.DownloadOffset <= offset && (end >= offset + count ||
                                 (file.Size > 0 && end >= file.Size)))))
                                return local.Path;

                            if (_state.Changed == null)
                                _state.Changed = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
                            changed = _state.Changed.Task;
                        }
                        if (!requested)
                        {
                            requested = true;
                            _protoService.Send(new DownloadFile(id, 32, checked((int)offset), 0, false));
                        }
                        if (await Task.WhenAny(changed, timeout).ConfigureAwait(false) == timeout)
                        {
                            token.ThrowIfCancellationRequested();
                            Logs.PushDiagnostics.Write("media.stream", "result=timeout");
                            throw new TimeoutException();
                        }
                    }
                }
                finally { deadline.Cancel(); }
            }
        }

        public IAsyncOperationWithProgress<IBuffer, uint> ReadAsync(IBuffer buffer, uint count, InputStreamOptions options)
        {
            return AsyncInfo.Run<IBuffer, uint>(async (token, progress) =>
            {
                using (var linked = CancellationTokenSource.CreateLinkedTokenSource(token, _closed.Token))
                {
                    await _reader.WaitAsync(linked.Token).ConfigureAwait(false);
                    try
                    {
                        var offset = Interlocked.Read(ref _offset);
                        if (count == 0 || (_state.File.Size > 0 && offset >= _state.File.Size))
                        {
                            buffer.Length = 0;
                            return buffer;
                        }
                        var path = await WaitForDataAsync(offset, count, linked.Token).ConfigureAwait(false);
                        if (_fileStream == null || _path != path)
                        {
                            var file = await StorageFile.GetFileFromPathAsync(path);
                            var opened = await file.OpenAsync(FileAccessMode.Read, StorageOpenOptions.AllowReadersAndWriters);
                            _fileStream?.Dispose();
                            _fileStream = opened;
                            _path = path;
                        }
                        _fileStream.Seek((ulong)offset);
                        var result = await _fileStream.ReadAsync(buffer, count, options).AsTask(linked.Token);
                        Interlocked.CompareExchange(ref _offset, offset + result.Length, offset);
                        return result;
                    }
                    finally
                    {
                        if (_closed.IsCancellationRequested) _fileStream?.Dispose();
                        _reader.Release();
                    }
                }
            });
        }

        public void UpdateFile(File file)
        {
            lock (_state)
            {
                if (file.Id != _state.File.Id) return;
                _state.File = file;
                _state.Changed?.TrySetResult(true);
                _state.Changed = null;
            }
        }

        public void Dispose()
        {
            _closed.Cancel();
            if (_reader.Wait(0))
            {
                try { _fileStream?.Dispose(); _fileStream = null; }
                finally { _reader.Release(); }
            }
        }

        public IRandomAccessStream CloneStream() => new RemoteFileStream(_protoService, _state, Position);

        public IInputStream GetInputStreamAt(ulong position) => new RemoteFileStream(_protoService, _state, position);

        public IOutputStream GetOutputStreamAt(ulong position)
        {
            throw new NotImplementedException();
        }

        public IAsyncOperationWithProgress<uint, uint> WriteAsync(IBuffer buffer)
        {
            throw new NotImplementedException();
        }

        public IAsyncOperation<bool> FlushAsync()
        {
            throw new NotImplementedException();
        }


    }
}
