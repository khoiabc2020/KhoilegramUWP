using System;
using System.Threading;
using Windows.System;
using Windows.UI.Xaml.Media.Imaging;

namespace Khoilegram.Common
{
    public enum PerformanceProfile
    {
        Low,
        Medium,
        High
    }

    public enum GalleryPreloadMode
    {
        None,
        NextOnly,
        Both
    }

    public static class PerformanceManager
    {
        private const ulong LowMemoryLimitBytes = 256UL * 1024 * 1024;
        private const ulong MediumMemoryLimitBytes = 512UL * 1024 * 1024;
        private static readonly long PressureClearCooldownTicks = TimeSpan.FromSeconds(5).Ticks;

        private static int _initialized;
        private static long _lastPressureClearTicks;

        public static event EventHandler MemoryPressure;

        public static void Initialize()
        {
            if (Interlocked.Exchange(ref _initialized, 1) != 0)
            {
                return;
            }

            try
            {
                MemoryManager.AppMemoryUsageIncreased += OnAppMemoryUsageIncreased;
                MemoryManager.AppMemoryUsageLimitChanging += OnAppMemoryUsageLimitChanging;
            }
            catch
            {
                // Keep defaults if the OS rejects memory monitoring hooks.
            }
        }

        public static PerformanceProfile CurrentProfile
        {
            get
            {
                if (ApiInfo.IsFullExperience)
                {
                    return PerformanceProfile.High;
                }

                var limit = GetAppMemoryUsageLimit();
                if (limit <= LowMemoryLimitBytes)
                {
                    return PerformanceProfile.Low;
                }

                if (limit <= MediumMemoryLimitBytes)
                {
                    return PerformanceProfile.Medium;
                }

                return PerformanceProfile.High;
            }
        }

        public static bool LimitedMediaBudget
        {
            get
            {
                if (ApiInfo.IsFullExperience)
                {
                    return false;
                }

                return GetAppMemoryUsageLimit() <= MediumMemoryLimitBytes;
            }
        }

        public static bool ShouldLimitChatAnimations
        {
            get
            {
                if (LimitedMediaBudget)
                {
                    return true;
                }

                if (ApiInfo.IsFullExperience)
                {
                    return false;
                }

                try
                {
                    var level = MemoryManager.AppMemoryUsageLevel;
                    return level == AppMemoryUsageLevel.High || level == AppMemoryUsageLevel.OverLimit;
                }
                catch
                {
                    return false;
                }
            }
        }

        public static int FeedImageMaxEdgePx
        {
            get
            {
                switch (CurrentProfile)
                {
                    case PerformanceProfile.Low:
                        return 576;
                    case PerformanceProfile.Medium:
                        return 800;
                    default:
                        return 1080;
                }
            }
        }

        public static int ThumbnailDecodeWidth
        {
            get
            {
                switch (CurrentProfile)
                {
                    case PerformanceProfile.Low:
                        return 240;
                    case PerformanceProfile.Medium:
                        return 320;
                    default:
                        return 360;
                }
            }
        }

        public static int WallpaperMaxEdgePx
        {
            get
            {
                switch (CurrentProfile)
                {
                    case PerformanceProfile.Low:
                        return 960;
                    case PerformanceProfile.Medium:
                        return 1280;
                    default:
                        return 1920;
                }
            }
        }

        public static int AvatarCacheLimit
        {
            get
            {
                switch (CurrentProfile)
                {
                    case PerformanceProfile.Low:
                        return 32;
                    case PerformanceProfile.Medium:
                        return 64;
                    default:
                        return 96;
                }
            }
        }

        public static int PreviewCacheLimit
        {
            get
            {
                switch (CurrentProfile)
                {
                    case PerformanceProfile.Low:
                        return 12;
                    case PerformanceProfile.Medium:
                        return 24;
                    default:
                        return 36;
                }
            }
        }

        public static int InitialsCacheLimit
        {
            get
            {
                switch (CurrentProfile)
                {
                    case PerformanceProfile.Low:
                        return 16;
                    case PerformanceProfile.Medium:
                        return 32;
                    default:
                        return 48;
                }
            }
        }

        public static double ListViewCacheLength
        {
            get
            {
                switch (CurrentProfile)
                {
                    case PerformanceProfile.Low:
                        return 2.0;
                    case PerformanceProfile.Medium:
                        return 3.0;
                    default:
                        return 4.0;
                }
            }
        }

        public static int MaxConcurrentMetadataRequests
        {
            get
            {
                switch (CurrentProfile)
                {
                    case PerformanceProfile.Low:
                        return 2;
                    case PerformanceProfile.Medium:
                        return 3;
                    default:
                        return 4;
                }
            }
        }

        public static int MaxConcurrentImageDecodes
        {
            get
            {
                switch (CurrentProfile)
                {
                    case PerformanceProfile.Low:
                        return 2;
                    case PerformanceProfile.Medium:
                        return 3;
                    default:
                        return 4;
                }
            }
        }

        public static GalleryPreloadMode GalleryPreloadMode
        {
            get
            {
                switch (CurrentProfile)
                {
                    case PerformanceProfile.Low:
                        return GalleryPreloadMode.None;
                    case PerformanceProfile.Medium:
                        return GalleryPreloadMode.NextOnly;
                    default:
                        return GalleryPreloadMode.Both;
                }
            }
        }

        public static bool CacheMainChatPage
        {
            get
            {
                return ApiInfo.IsFullExperience || CurrentProfile != PerformanceProfile.Low;
            }
        }

        public static int GetChatHistoryPageSize(bool init)
        {
            if (ApiInfo.IsFullExperience)
            {
                return 50;
            }

            switch (CurrentProfile)
            {
                case PerformanceProfile.Low:
                    return 30;
                case PerformanceProfile.Medium:
                    return 40;
                default:
                    return 50;
            }
        }

        public static int ChatHistoryCacheChats
        {
            get
            {
                switch (CurrentProfile)
                {
                    case PerformanceProfile.Low:
                        return 2;
                    case PerformanceProfile.Medium:
                        return 5;
                    default:
                        return 8;
                }
            }
        }

        public static int ChatHistoryCacheMessagesPerChat
        {
            get
            {
                switch (CurrentProfile)
                {
                    case PerformanceProfile.Low:
                        return 20;
                    case PerformanceProfile.Medium:
                        return 30;
                    default:
                        return 40;
                }
            }
        }

        public static BitmapImage CreateDownsampledBitmap(
            Uri uri,
            int decodePixelWidth,
            int decodePixelHeight = 0,
            DecodePixelType decodePixelType = DecodePixelType.Physical)
        {
            var bitmap = new BitmapImage
            {
                DecodePixelType = decodePixelType
            };

            if (decodePixelWidth > 0)
            {
                bitmap.DecodePixelWidth = decodePixelWidth;
            }

            if (decodePixelHeight > 0)
            {
                bitmap.DecodePixelHeight = decodePixelHeight;
            }

            bitmap.UriSource = uri;
            return bitmap;
        }

        public static BitmapImage CreateDownsampledBitmap(
            string localPath,
            int decodePixelWidth,
            int decodePixelHeight = 0,
            DecodePixelType decodePixelType = DecodePixelType.Physical)
        {
            if (string.IsNullOrEmpty(localPath) || !Uri.TryCreate("file:///" + localPath, UriKind.Absolute, out var uri))
            {
                return null;
            }

            return CreateDownsampledBitmap(uri, decodePixelWidth, decodePixelHeight, decodePixelType);
        }

        private static ulong GetAppMemoryUsageLimit()
        {
            try
            {
                return MemoryManager.AppMemoryUsageLimit;
            }
            catch
            {
                return ulong.MaxValue;
            }
        }

        private static void OnAppMemoryUsageIncreased(object sender, object e)
        {
            try
            {
                var level = MemoryManager.AppMemoryUsageLevel;
                if (level == AppMemoryUsageLevel.High || level == AppMemoryUsageLevel.OverLimit)
                {
                    NotifyMemoryPressure();
                }
            }
            catch
            {
            }
        }

        private static void OnAppMemoryUsageLimitChanging(object sender, AppMemoryUsageLimitChangingEventArgs e)
        {
            if (e.NewLimit < e.OldLimit)
            {
                NotifyMemoryPressure();
            }
        }

        private static void NotifyMemoryPressure()
        {
            var now = DateTime.UtcNow.Ticks;
            var previous = Interlocked.Read(ref _lastPressureClearTicks);
            if (now - previous < PressureClearCooldownTicks)
            {
                return;
            }

            if (Interlocked.CompareExchange(ref _lastPressureClearTicks, now, previous) != previous)
            {
                return;
            }

            ChatHistoryCache.Clear();
            ImageDecodeQueue.ClearLowPriority();
            PlaceholderHelper.ClearAvatarCache();
            MemoryPressure?.Invoke(null, EventArgs.Empty);
        }
    }
}
