using Telegram.Td.Api;
using Khoilegram.Services;

namespace Khoilegram.ViewModels.Settings.Privacy
{
    public class SettingsPrivacyAllowFindingByPhoneNumberViewModel : SettingsPrivacyViewModelBase
    {
        public SettingsPrivacyAllowFindingByPhoneNumberViewModel(IProtoService protoService, ICacheService cacheService, ISettingsService settingsService, IEventAggregator aggregator)
            : base(protoService, cacheService, settingsService, aggregator, new UserPrivacySettingAllowFindingByPhoneNumber())
        {
        }
    }
}
