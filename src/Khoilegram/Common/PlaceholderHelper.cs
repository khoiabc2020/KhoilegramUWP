using RLottie;
using System.Runtime.InteropServices.WindowsRuntime;
using System;
using System.Collections.Generic;
using System.IO.Compression;
using System.Xml.Linq;
using Telegram.Td.Api;
using Khoilegram.Converters;
using Unigram.Native;
using Khoilegram.Services;
using Windows.Storage.Streams;
using Windows.UI;
using Windows.UI.Xaml.Media;
using Windows.UI.Xaml.Media.Imaging;

namespace Khoilegram.Common
{
    public static class PlaceholderHelper
    {
        private static volatile int _cacheGeneration;
        [ThreadStatic]
        private static int _threadCacheGeneration;

        [ThreadStatic]
        private static Dictionary<(string Path, int Side), LinkedListNode<((string Path, int Side) Key, BitmapImage Value)>> _avatarCache;
        [ThreadStatic]
        private static LinkedList<((string Path, int Side) Key, BitmapImage Value)> _avatarOrder;

        [ThreadStatic]
        private static Dictionary<(string Path, float Blur), LinkedListNode<((string Path, float Blur) Key, BitmapImage Value)>> _previews;
        [ThreadStatic]
        private static LinkedList<((string Path, float Blur) Key, BitmapImage Value)> _previewOrder;

        [ThreadStatic]
        private static Dictionary<(string, Color, int), LinkedListNode<((string, Color, int) Key, BitmapImage Value)>> _initials;
        [ThreadStatic]
        private static LinkedList<((string, Color, int) Key, BitmapImage Value)> _initialOrder;

        internal static void ClearAvatarCache()
        {
            System.Threading.Interlocked.Increment(ref _cacheGeneration);
            ResetThreadCaches();
        }

        private static void EnsureCacheGeneration()
        {
            var generation = _cacheGeneration;
            if (_threadCacheGeneration != generation)
            {
                ResetThreadCaches();
                _threadCacheGeneration = generation;
            }
        }

        private static void ResetThreadCaches()
        {
            _previews?.Clear();
            _previewOrder?.Clear();
            _initials?.Clear();
            _initialOrder?.Clear();
            _avatarCache?.Clear();
            _avatarOrder?.Clear();
        }

        private static bool TryGetLru<TKey>(
            Dictionary<TKey, LinkedListNode<(TKey Key, BitmapImage Value)>> cache,
            LinkedList<(TKey Key, BitmapImage Value)> order,
            TKey key,
            out BitmapImage value)
        {
            if (cache != null && order != null && cache.TryGetValue(key, out var node))
            {
                order.Remove(node);
                order.AddFirst(node);
                value = node.Value.Value;
                return true;
            }

            value = null;
            return false;
        }

        private static void SetLru<TKey>(
            ref Dictionary<TKey, LinkedListNode<(TKey Key, BitmapImage Value)>> cache,
            ref LinkedList<(TKey Key, BitmapImage Value)> order,
            TKey key,
            BitmapImage value,
            int limit)
        {
            if (limit <= 0)
            {
                return;
            }

            if (cache == null)
            {
                cache = new Dictionary<TKey, LinkedListNode<(TKey Key, BitmapImage Value)>>();
                order = new LinkedList<(TKey Key, BitmapImage Value)>();
            }

            if (cache.TryGetValue(key, out var existing))
            {
                order.Remove(existing);
                existing.Value = (key, value);
                order.AddFirst(existing);
                return;
            }

            while (cache.Count >= limit && order.Last != null)
            {
                var oldest = order.Last;
                order.RemoveLast();
                cache.Remove(oldest.Value.Key);
            }

            var node = order.AddFirst((key, value));
            cache[key] = node;
        }

        internal static BitmapImage GetLocalAvatar(string path, int side)
        {
            if (string.IsNullOrEmpty(path))
            {
                return null;
            }

            EnsureCacheGeneration();

            var key = (path, side);
            var cacheable = side > 0 && side <= 96;
            if (cacheable && TryGetLru(_avatarCache, _avatarOrder, key, out var cached))
            {
                return cached;
            }

            if (!Uri.TryCreate("file:///" + path, UriKind.Absolute, out var uri))
            {
                return null;
            }

            var bitmap = new BitmapImage
            {
                DecodePixelWidth = side,
                DecodePixelHeight = side,
                DecodePixelType = DecodePixelType.Logical,
                UriSource = uri
            };
            if (!cacheable)
            {
                return bitmap;
            }

            SetLru(ref _avatarCache, ref _avatarOrder, key, bitmap, PerformanceManager.AvatarCacheLimit);
            return bitmap;
        }

        private static Color[] _colors = new Color[7]
        {
            Color.FromArgb(0xFF, 0xE5, 0x65, 0x55),
            Color.FromArgb(0xFF, 0xF2, 0x8C, 0x48),
            Color.FromArgb(0xFF, 0x8E, 0x85, 0xEE),
            Color.FromArgb(0xFF, 0x76, 0xC8, 0x4D),
            Color.FromArgb(0xFF, 0x5F, 0xBE, 0xD5),
            Color.FromArgb(0xFF, 0x54, 0x9C, 0xDD),
            Color.FromArgb(0xFF, 0xF2, 0x74, 0x9A),
        };

        public static SolidColorBrush GetBrush(long i)
        {
            return new SolidColorBrush(_colors[Math.Abs(i % _colors.Length)]);
        }

        public static Color GetColor(Chat chat)
        {
            switch (chat.Type)
            {
                case ChatTypePrivate privata:
                    return _colors[Math.Abs(privata.UserId % _colors.Length)];
                case ChatTypeSecret secret:
                    return _colors[Math.Abs(secret.UserId % _colors.Length)];
                case ChatTypeBasicGroup basic:
                    return _colors[Math.Abs(basic.BasicGroupId % _colors.Length)];
                case ChatTypeSupergroup super:
                    return _colors[Math.Abs(super.SupergroupId % _colors.Length)];
                default:
                    return _colors[Math.Abs(chat.Id % _colors.Length)];
            }
        }

        public static ImageSource GetIdenticon(IList<byte> hash, int side)
        {
            var bitmap = new BitmapImage();
            using (var stream = new InMemoryRandomAccessStream())
            {
                try
                {
                    PlaceholderImageHelper.Current.DrawIdenticon(hash, side, stream);
                    bitmap.SetSource(stream);
                }
                catch { }
            }

            return bitmap;
        }

        public static ImageSource GetChat(Chat chat, int side)
        {
            return GetInitials(InitialNameStringConverter.Convert(chat), GetColor(chat), side);
        }

        public static ImageSource GetChat(ChatInviteLinkInfo chat, int side)
        {
            var bitmap = new BitmapImage { DecodePixelWidth = side, DecodePixelHeight = side, DecodePixelType = DecodePixelType.Logical };
            using (var stream = new InMemoryRandomAccessStream())
            {
                try
                {
                    PlaceholderImageHelper.Current.DrawProfilePlaceholder(_colors[0], InitialNameStringConverter.Convert(chat), stream);
                    bitmap.SetSource(stream);
                }
                catch { }
            }

            return bitmap;
        }

        public static ImageSource GetUser(User user, int side)
        {
            if (user.ProfilePhoto == null && !ApiInfo.IsFullExperience)
                return DrawDefaultAvatar(_colors[Math.Abs(user.Id % _colors.Length)], false);
            return GetInitials(InitialNameStringConverter.Convert(user), _colors[Math.Abs(user.Id % _colors.Length)], side);
        }

        [ThreadStatic]
        private static Dictionary<(Color, bool), WriteableBitmap> _defaultAvatars;

        private static ImageSource DrawDefaultAvatar(Color color, bool bookmark)
        {
            if (_defaultAvatars == null) _defaultAvatars = new Dictionary<(Color, bool), WriteableBitmap>();
            if (_defaultAvatars.TryGetValue((color, bookmark), out var cached)) return cached;
            const int size = 128;
            var pixels = new byte[size * size * 4];
            for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                var dx = Math.Abs(x - 64);
                var dy = y - 46;
                var white = bookmark
                    ? dx <= 26 && y >= 29 && y <= 78 + dx * 3 / 4 &&
                      (dx >= 21 || y < 34 || y >= 72 + dx * 3 / 4)
                    : dx * dx + dy * dy <= 18 * 18 ||
                      (y <= 99 && dx * dx + (y - 108) * (y - 108) <= 38 * 38);
                int index = (y * size + x) * 4;
                pixels[index] = white ? (byte)255 : color.B;
                pixels[index + 1] = white ? (byte)255 : color.G;
                pixels[index + 2] = white ? (byte)255 : color.R;
                pixels[index + 3] = 255;
            }
            var image = new WriteableBitmap(size, size);
            using (var stream = image.PixelBuffer.AsStream()) stream.Write(pixels, 0, pixels.Length);
            image.Invalidate();
            _defaultAvatars[(color, bookmark)] = image;
            return image;
        }

        private static ImageSource GetInitials(string letters, Color color, int side)
        {
            if (string.IsNullOrWhiteSpace(letters)) return DrawDefaultAvatar(color, false);
            EnsureCacheGeneration();

            var key = (letters, color, side);
            if (TryGetLru(_initials, _initialOrder, key, out var cached)) return cached;

            var bitmap = new BitmapImage { DecodePixelWidth = side, DecodePixelHeight = side, DecodePixelType = DecodePixelType.Logical };
            using (var stream = new InMemoryRandomAccessStream())
            {
                try
                {
                    PlaceholderImageHelper.Current.DrawProfilePlaceholder(color, letters, stream);
                    stream.Seek(0);
                    bitmap.SetSource(stream);
                }
                catch { return DrawDefaultAvatar(color, false); }
            }

            if (side > 0 && side <= 96)
            {
                SetLru(ref _initials, ref _initialOrder, key, bitmap, PerformanceManager.InitialsCacheLimit);
            }
            return bitmap;
        }

        public static ImageSource GetNameForUser(string firstName, string lastName, int side, int color = 5)
        {
            var bitmap = new BitmapImage { DecodePixelWidth = side, DecodePixelHeight = side, DecodePixelType = DecodePixelType.Logical };
            using (var stream = new InMemoryRandomAccessStream())
            {
                try
                {
                    PlaceholderImageHelper.Current.DrawProfilePlaceholder(_colors[Math.Abs(color % _colors.Length)], InitialNameStringConverter.Convert(firstName, lastName), stream);
                    bitmap.SetSource(stream);
                }
                catch { }
            }

            return bitmap;
        }

        public static ImageSource GetNameForUser(string name, int side, int color = 5)
        {
            var bitmap = new BitmapImage { DecodePixelWidth = side, DecodePixelHeight = side, DecodePixelType = DecodePixelType.Logical };
            using (var stream = new InMemoryRandomAccessStream())
            {
                try
                {
                    PlaceholderImageHelper.Current.DrawProfilePlaceholder(_colors[Math.Abs(color % _colors.Length)], InitialNameStringConverter.Convert((object)name), stream);
                    bitmap.SetSource(stream);
                }
                catch { }
            }

            return bitmap;
        }

        public static ImageSource GetNameForChat(string title, int side, int color = 5)
        {
            var bitmap = new BitmapImage { DecodePixelWidth = side, DecodePixelHeight = side, DecodePixelType = DecodePixelType.Logical };
            using (var stream = new InMemoryRandomAccessStream())
            {
                try
                {
                    PlaceholderImageHelper.Current.DrawProfilePlaceholder(_colors[Math.Abs(color % _colors.Length)], InitialNameStringConverter.Convert(title), stream);
                    bitmap.SetSource(stream);
                }
                catch { }
            }

            return bitmap;
        }

        public static ImageSource GetSavedMessages(long id, int side)
        {
            return DrawDefaultAvatar(Color.FromArgb(255, 51, 156, 224), true);
        }

        public static ImageSource GetDeletedUser(User user, int side)
        {
            var bitmap = new BitmapImage { DecodePixelWidth = side, DecodePixelHeight = side, DecodePixelType = DecodePixelType.Logical };
            using (var stream = new InMemoryRandomAccessStream())
            {
                try
                {
                    PlaceholderImageHelper.Current.DrawDeletedUser(_colors[Math.Abs(user.Id % _colors.Length)], stream);
                    bitmap.SetSource(stream);
                }
                catch { }
            }

            return bitmap;
        }

        public static ImageSource GetGlyph(string glyph, int id, int side)
        {
            var bitmap = new BitmapImage { DecodePixelWidth = side, DecodePixelHeight = side, DecodePixelType = DecodePixelType.Logical };
            using (var stream = new InMemoryRandomAccessStream())
            {
                try
                {
                    PlaceholderImageHelper.Current.DrawGlyph(glyph, _colors[Math.Abs(id % _colors.Length)], stream);
                    bitmap.SetSource(stream);
                }
                catch { }
            }

            return bitmap;
        }

        public static ImageSource GetMessageSender(IProtoService protoService, MessageSender sender, int side)
        {
            if (protoService.TryGetUser(sender, out User user))
            {
                return GetUser(protoService, user, side);
            }
            else if (protoService.TryGetChat(sender, out Chat chat))
            {
                return GetChat(protoService, chat, side);
            }

            return null;
        }

        public static ImageSource GetChat(IProtoService protoService, Chat chat, int side)
        {
            return GetChatAvatar(protoService, chat, side, true);
        }

        internal static ImageSource GetChatAvatar(IProtoService protoService, Chat chat, int side, bool drawInitials)
        {
            if (protoService != null)
            {
                if (chat.Type is ChatTypePrivate privata && protoService.IsSavedMessages(chat))
                {
                    return GetSavedMessages(privata.UserId, side);
                }
                else if (protoService.IsRepliesChat(chat))
                {
                    return GetGlyph(Icons.Reply, 5, side);
                }
            }

            var file = chat.Photo?.Small;
            if (file != null)
            {
                if (file.Local.IsDownloadingCompleted)
                {
                    return GetLocalAvatar(file.Local.Path, side);
                }
                else if (file.Local.CanBeDownloaded && !file.Local.IsDownloadingActive)
                {
                    protoService?.DownloadFile(file.Id, 1);
                }
            }
            else if (protoService != null && protoService.TryGetUser(chat, out User user) && user.Type is UserTypeDeleted)
            {
                return GetDeletedUser(user, side);
            }
            return drawInitials ? GetChat(chat, side) : null;
        }

        public static ImageSource GetChat(IProtoService protoService, ChatInviteLinkInfo chat, int side)
        {
            var file = chat.Photo?.Small;
            if (file != null)
            {
                if (file.Local.IsDownloadingCompleted)
                {
                    return GetLocalAvatar(file.Local.Path, side);
                }
                else if (file.Local.CanBeDownloaded && !file.Local.IsDownloadingActive)
                {
                    protoService?.DownloadFile(file.Id, 1);
                }
            }
            else
            {
                return GetChat(chat, side);
            }

            return null;
        }

        public static ImageSource GetUser(IProtoService protoService, User user, int side)
        {
            var file = user.ProfilePhoto?.Small;
            if (file != null)
            {
                if (file.Local.IsDownloadingCompleted)
                {
                    return GetLocalAvatar(file.Local.Path, side);
                }
                else if (file.Local.CanBeDownloaded && !file.Local.IsDownloadingActive)
                {
                    protoService?.DownloadFile(file.Id, 1);
                }
            }
            else if (user.Type is UserTypeDeleted)
            {
                return GetDeletedUser(user, side);
            }
            else
            {
                return GetUser(user, side);
            }

            return GetUser(user, side);
        }

        public static ImageSource GetBitmap(IProtoService protoService, PhotoSize photoSize)
        {
            return GetBitmap(protoService, photoSize.Photo, photoSize.Width, photoSize.Height);
        }

        public static ImageSource GetBitmap(IProtoService protoService, File file, int width, int height)
        {
            if (file.Local.IsDownloadingCompleted)
            {
                return new BitmapImage
                {
                    DecodePixelType = DecodePixelType.Logical,
                    DecodePixelWidth = Math.Max(0, width),
                    DecodePixelHeight = Math.Max(0, height),
                    UriSource = new Uri("file:///" + file.Local.Path)
                };
            }
            else if (file.Local.CanBeDownloaded && !file.Local.IsDownloadingActive)
            {
                protoService.DownloadFile(file.Id, 1);
            }

            return null;
        }

        public static ImageSource GetVector(IProtoService protoService, File file, Color foreground)
        {
            if (file.Local.IsDownloadingCompleted)
            {
                var text = GetSvgXml(file);

                var bitmap = new BitmapImage();
                using (var stream = new InMemoryRandomAccessStream())
                {
                    try
                    {
                        PlaceholderImageHelper.Current.DrawSvg(text, foreground, stream);
                        bitmap.SetSource(stream);
                    }
                    catch { }
                }

                return bitmap;
            }
            else if (file.Local.CanBeDownloaded && !file.Local.IsDownloadingActive)
            {
                protoService.DownloadFile(file.Id, 1);
            }

            return null;
        }

        public static LoadedImageSurface GetVectorSurface(IProtoService protoService, File file, Color foreground)
        {
            if (file.Local.IsDownloadingCompleted)
            {
                var text = GetSvgXml(file);

                var bitmap = default(LoadedImageSurface);
                using (var stream = new InMemoryRandomAccessStream())
                {
                    try
                    {
                        var size = PlaceholderImageHelper.Current.DrawSvg(text, foreground, stream);
                        bitmap = LoadedImageSurface.StartLoadFromStream(stream, new Windows.Foundation.Size(size.Width / 3, size.Height / 3));
                    }
                    catch { }
                }

                return bitmap;
            }
            else if (file.Local.CanBeDownloaded && !file.Local.IsDownloadingActive && protoService != null)
            {
                protoService.DownloadFile(file.Id, 1);
            }

            return null;
        }

        private static string GetSvgXml(File file)
        {
            var styles = new Dictionary<string, string>();
            var text = string.Empty;

            using (var source = System.IO.File.OpenRead(file.Local.Path))
            using (var decompress = new GZipStream(source, CompressionMode.Decompress))
            using (var reader = new System.IO.StreamReader(decompress))
            {
                text = reader.ReadToEnd();
            }

            var document = XDocument.Parse(text);
            var svg = XNamespace.Get("http://www.w3.org/2000/svg");

            foreach (var styleNode in document.Root.Descendants(svg + "style"))
            {
                var currentStyleString = styleNode.Value;
                int currentClassNameStartIndex = -1;
                int currentClassContentsStartIndex = -1;

                string currentClassName = null;

                for (int i = 0; i < currentStyleString.Length; i++)
                {
                    var c = currentStyleString[i];
                    if (currentClassNameStartIndex != -1)
                    {
                        if (!char.IsLetterOrDigit(c))
                        {
                            currentClassName = currentStyleString.Substring(currentClassNameStartIndex, i - currentClassNameStartIndex);
                            currentClassNameStartIndex = -1;
                        }
                    }
                    else if (currentClassContentsStartIndex != -1)
                    {
                        if (c == '}')
                        {
                            var classContents = currentStyleString.Substring(currentClassContentsStartIndex, i - currentClassContentsStartIndex);
                            if (currentClassName != null && classContents != null)
                            {
                                styles[currentClassName] = classContents;
                                currentClassName = null;
                            }
                            currentClassContentsStartIndex = -1;
                        }
                    }

                    if (currentClassNameStartIndex == -1 && currentClassContentsStartIndex == -1)
                    {
                        if (c == '.')
                        {
                            currentClassNameStartIndex = i + 1;
                        }
                        else if (c == '{')
                        {
                            currentClassContentsStartIndex = i + 1;
                        }
                    }
                }

            }

            foreach (var styleName in styles)
            {
                text = text.Replace($"class=\"{styleName.Key}\"", $"style=\"{styleName.Value}\"");
            }

            return text;
        }

        internal static BitmapImage GetMiniPreview(Minithumbnail thumbnail)
        {
            if (thumbnail?.Data == null) return null;
            var bitmap = new BitmapImage { DecodePixelWidth = 64 };
            LoadMiniPreview(bitmap, thumbnail);
            return bitmap;
        }

        private static async void LoadMiniPreview(BitmapImage bitmap, Minithumbnail thumbnail)
        {
            try
            {
                using (var bytes = new System.IO.MemoryStream(System.Linq.Enumerable.ToArray(thumbnail.Data)))
                using (var stream = System.IO.WindowsRuntimeStreamExtensions.AsRandomAccessStream(bytes))
                    await bitmap.SetSourceAsync(stream);
            }
            catch (Exception ex) { System.Diagnostics.Debug.WriteLine(ex.HResult); }
        }

        internal static ImageSource GetChatPreview(string path)
        {
            if (ApiInfo.IsFullExperience) return GetBlurred(path);
            EnsureCacheGeneration();
            // Decode small JPEG previews off the UI thread. Never use this for secret media.
            var key = (path, 0f);
            if (TryGetLru(_previews, _previewOrder, key, out var cached)) return cached;
            if (!Uri.TryCreate("file:///" + path, UriKind.Absolute, out var uri)) return null;
            var image = new BitmapImage { DecodePixelWidth = 48, DecodePixelType = DecodePixelType.Physical, UriSource = uri };
            SetLru(ref _previews, ref _previewOrder, key, image, PerformanceManager.PreviewCacheLimit);
            return image;
        }

        public static ImageSource GetBlurred(string path, float amount = 3)
        {
            EnsureCacheGeneration();
            // Keep only small, ordinary previews. Exclude stronger privacy blurs.
            var key = (path, amount);
            if (amount == 3 && TryGetLru(_previews, _previewOrder, key, out var preview))
                return preview;
            var bitmap = new BitmapImage();
            using (var stream = new InMemoryRandomAccessStream())
            {
                try
                {
                    PlaceholderImageHelper.Current.DrawThumbnailPlaceholder(path, amount, stream);
                    stream.Seek(0);
                    bitmap.SetSource(stream);
                    if (amount == 3 && bitmap.PixelWidth > 0 && bitmap.PixelHeight > 0 &&
                        bitmap.PixelWidth <= 320 && bitmap.PixelHeight <= 320)
                    {
                        SetLru(ref _previews, ref _previewOrder, key, bitmap, PerformanceManager.PreviewCacheLimit);
                    }
                }
                catch { }
            }

            return bitmap;
        }

        public static ImageSource GetQr(string data, Color foreground, Color background)
        {
            var bitmap = new BitmapImage();
            using (var stream = new InMemoryRandomAccessStream())
            {
                try
                {
                    PlaceholderImageHelper.Current.DrawQr(data, foreground, background, stream);
                    bitmap.SetSource(stream);
                }
                catch { }
            }

            return bitmap;
        }

        public static ImageSource GetWebPFrame(string path)
        {
            //return null;
            //return new BitmapImage(new Uri("file:///" + path));
            //return WebPImage.DecodeFromPath(path);

            var bitmap = new BitmapImage();
            using (var stream = new InMemoryRandomAccessStream())
            {
                try
                {
                    PlaceholderImageHelper.Current.DrawWebP(path, stream);
                    bitmap.SetSource(stream);
                }
                catch { }
            }

            return bitmap;
        }

        public static async System.Threading.Tasks.Task<ImageSource> GetFirstVideoFrameAsBlurredTumbnailAsync(string file)
        {
            const string fileExtension = ".jpg";

            if (await GetFirstVideoFrameAsTumbnailAsync(file) is string tumbnailPath)
                return GetBlurred(tumbnailPath);
            return null;


            async System.Threading.Tasks.Task<string> GetFirstVideoFrameAsTumbnailAsync(string filePath)
            {
                var originalFile = await Windows.Storage.StorageFile.GetFileFromPathAsync(filePath);
                var cacheDirectory = await originalFile.GetParentAsync();
                var fileName = filePath.Substring(filePath.LastIndexOf('\\') + 1);

                //Return path to cached thumbnail:
                if (await cacheDirectory.TryGetItemAsync(fileName + fileExtension) is Windows.Storage.StorageFile oldThumbnail)
                    return oldThumbnail.Path;

                if (!SettingsService.Current.CreateAndSaveGifThumbnails) return null;

                //No cached thumbnail found; create one:
                await CreateThumbnailWorkaround(originalFile, fileName, cacheDirectory);

                if ((await cacheDirectory.TryGetItemAsync(fileName + fileExtension) is Windows.Storage.StorageFile thumbnail))
                    return thumbnail.Path;
                return null;
            }

            async System.Threading.Tasks.Task CreateThumbnailWorkaround(Windows.Storage.StorageFile storageFile, string storageFileName, Windows.Storage.StorageFolder storageFolder)
            {
                //Note: copy file, as GetThumbnailAsync only works for public folders; this seems to be a workaround for now (only works for newly copied files)
                var copiedFile = await storageFile.CopyAsync(Windows.Storage.ApplicationData.Current.TemporaryFolder, storageFileName,
                    Windows.Storage.NameCollisionOption.GenerateUniqueName);
                try
                {
                    using (var stream = await copiedFile.GetThumbnailAsync(Windows.Storage.FileProperties.ThumbnailMode.SingleItem))
                    {
                        var saveFile = await storageFolder.CreateFileAsync(storageFileName + fileExtension,
                            Windows.Storage.CreationCollisionOption.ReplaceExisting);
                        var inputBuffer = new Windows.Storage.Streams.Buffer(2048);

                        using (var destFileStream = await saveFile.OpenAsync(Windows.Storage.FileAccessMode.ReadWrite))
                        {
                            IBuffer buf;
                            while ((buf = (await stream.ReadAsync(inputBuffer, inputBuffer.Capacity, InputStreamOptions.None)))
                                .Length > 0)
                                await destFileStream.WriteAsync(buf);
                        }
                    }
                }
                catch (Exception)
                {
                    //do nothing
                }
                finally
                {
                    if (copiedFile != null)
                        await copiedFile.DeleteAsync();
                }
            }
        }

        public static ImageSource GetLottieFrame(string path, int frame, int width, int height, bool webp = true)
        {
            var animation = LottieAnimation.LoadFromFile(path, false, null);
            if (animation == null)
            {
                if (webp)
                {
                    return GetWebPFrame(path);
                }

                return null;
            }

            var bitmap = new WriteableBitmap(width, height);
            animation.RenderSync(bitmap, frame);
            animation.Dispose();

            return bitmap;
        }
    }
}
