using System;

namespace Khoilegram.Common
{
    internal readonly struct ChatListMetrics
    {
        public const int DefaultAvatarSize = 44;
        public const int DefaultProfileAvatarSize = 56;

        private readonly double _textScale;
        private readonly double _avatarScale;
        private readonly double _rowScale;

        public ChatListMetrics(double textScale)
        {
            _textScale = textScale;
            // Keep enough room for names and status when the text scale is raised.
            _avatarScale = 1 + (textScale - 1) * 0.6;
            _rowScale = 1 + (textScale - 1) * 0.65;
        }

        public double AvatarSize => Math.Round(DefaultAvatarSize * _avatarScale);
        public double ProfileAvatarSize => Math.Round(DefaultProfileAvatarSize * _avatarScale);
        public double TitleSize => 16 * _textScale;
        public double PreviewSize => 14 * _textScale;
        public double TimeSize => Math.Max(10, 12 * _textScale);
        public double UnreadTextSize => Math.Max(11, 13 * _textScale);
        public double UnreadHeight => Math.Round(20 * _rowScale);
        public double VerticalPadding => Math.Round(7 * _textScale);

        public double RowHeight(bool threeLines = false) => Math.Round((threeLines ? 76 : 62) * _rowScale);
    }
}
