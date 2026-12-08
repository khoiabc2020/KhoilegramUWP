using Khoilegram.Services;

namespace Khoilegram.ViewModels.Settings
{
    public class SettingsMasksViewModel : SettingsStickersViewModelBase
    {
        public SettingsMasksViewModel(IProtoService protoService, ICacheService cacheService, ISettingsService settingsService, IEventAggregator aggregator)
            : base(protoService, cacheService, settingsService, aggregator, true)
        {
        }
    }
}
