using Khoilegram.ViewModels.Settings;
using Khoilegram.ViewModels.Settings.Privacy;
using Windows.UI.Xaml;

namespace Khoilegram.Views.Settings.Privacy
{
    public sealed partial class SettingsPrivacyShowStatusPage : HostedPage
    {
        public SettingsPrivacyShowStatusViewModel ViewModel => DataContext as SettingsPrivacyShowStatusViewModel;

        public SettingsPrivacyShowStatusPage()
        {
            InitializeComponent();
            DataContext = TLContainer.Current.Resolve<SettingsPrivacyShowStatusViewModel>();
        }

        #region Binding

        private Visibility ConvertNever(PrivacyValue value)
        {
            return value == PrivacyValue.AllowAll || value == PrivacyValue.AllowContacts ? Visibility.Visible : Visibility.Collapsed;
        }

        private Visibility ConvertAlways(PrivacyValue value)
        {
            return value == PrivacyValue.AllowContacts || value == PrivacyValue.DisallowAll ? Visibility.Visible : Visibility.Collapsed;
        }

        #endregion

    }
}
