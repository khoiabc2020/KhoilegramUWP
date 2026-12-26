using Windows.Media;
using Windows.Storage;

namespace Khoilegram.Services.Settings
{
    public class PlaybackSettings : SettingsServiceBase
    {
        public PlaybackSettings(ApplicationDataContainer container)
            : base(container)
        {

        }

        private int? _repeatMode;
        public MediaPlaybackAutoRepeatMode RepeatMode
        {
            get
            {
                if (_repeatMode == null)
                {
                    var stored = GetValueOrDefault<object>("RepeatMode", null);
                    _repeatMode = stored is int mode && (mode == (int)MediaPlaybackAutoRepeatMode.Track || mode == (int)MediaPlaybackAutoRepeatMode.List)
                        ? mode : (int)MediaPlaybackAutoRepeatMode.None;
                }

                return (MediaPlaybackAutoRepeatMode)(_repeatMode ?? 0);
            }
            set
            {
                _repeatMode = (int)value;
                AddOrUpdateValue("RepeatMode", (int)value);
            }
        }
    }
}
