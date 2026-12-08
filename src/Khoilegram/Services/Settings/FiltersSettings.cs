using Windows.Storage;

namespace Khoilegram.Services.Settings
{
    public class FiltersSettings : SettingsServiceBase
    {
        public FiltersSettings(ApplicationDataContainer container = null)
            : base(container)
        {
        }
    }
}
