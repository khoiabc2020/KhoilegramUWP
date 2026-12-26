using System;
using Windows.Foundation;

namespace Khoilegram.Common
{
    internal static class ChatMediaLayout
    {
        internal const double MaximumWidth = 320;
        internal const double MaximumHeight = 420;
        internal const double MinimumWidth = 96;

        internal static Size GetBounds(Size available, double scale)
        {
            return new Size(Math.Min(available.Width, MaximumWidth * scale),
                Math.Min(available.Height, MaximumHeight * scale));
        }

        internal static Size Fit(double width, double height, Size bounds)
        {
            if (width <= 0 || height <= 0)
            {
                width = height = Math.Max(MaximumWidth, MaximumHeight);
            }

            var ratio = Math.Min(1, Math.Min(bounds.Width / width, bounds.Height / height));
            return new Size(width * ratio, height * ratio);
        }
    }
}
