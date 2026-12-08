using Khoilegram.Common;
using Khoilegram.ViewModels.Settings.Password;

namespace Khoilegram.Views.Settings.Password
{
    public sealed partial class SettingsPasswordConfirmPage : HostedPage
    {
        public SettingsPasswordConfirmViewModel ViewModel => DataContext as SettingsPasswordConfirmViewModel;

        public SettingsPasswordConfirmPage()
        {
            InitializeComponent();
            DataContext = TLContainer.Current.Resolve<SettingsPasswordConfirmViewModel>();

            Transitions = ApiInfo.CreateSlideTransition();
        }
    }
}