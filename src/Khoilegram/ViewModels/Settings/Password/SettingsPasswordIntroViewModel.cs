using Khoilegram.Common;
using Khoilegram.Services;
using Khoilegram.Views.Settings.Password;

namespace Khoilegram.ViewModels.Settings.Password
{
    public class SettingsPasswordIntroViewModel : TLViewModelBase
    {
        public SettingsPasswordIntroViewModel(IProtoService protoService, ICacheService cacheService, ISettingsService settingsService, IEventAggregator aggregator)
            : base(protoService, cacheService, settingsService, aggregator)
        {
            SendCommand = new RelayCommand(SendExecute);
        }

        public RelayCommand SendCommand { get; }
        private void SendExecute()
        {
            NavigationService.Navigate(typeof(SettingsPasswordCreatePage));
        }
    }
}
