using System;

namespace Khoilegram.Common
{
    internal static class TouchMotion
    {
        private const double TapRadius = 10;
        private const double HorizontalLockDistance = 16;
        private const double HorizontalDominance = 1.5;

        public static bool OutsideTapRadius(double x, double y)
        {
            return x * x + y * y >= TapRadius * TapRadius;
        }

        public static bool IsHorizontal(double x, double y)
        {
            return Math.Abs(x) >= HorizontalLockDistance &&
                Math.Abs(x) >= Math.Abs(y) * HorizontalDominance;
        }

        public static double SwipeDistance(double distance, double limit)
        {
            return Math.Max(0, Math.Min(distance, limit));
        }

        public static bool ConfirmSwipe(double distance, double speed, double fullDistance, double flickDistance, double flickSpeed)
        {
            return distance >= fullDistance || (distance >= flickDistance && speed >= flickSpeed);
        }

        public static bool IsScroll(double x, double y)
        {
            var vertical = Math.Abs(y);
            return (vertical >= 12 && vertical >= Math.Abs(x)) ||
                (vertical >= 24 && !IsHorizontal(x, y));
        }
    }
}
