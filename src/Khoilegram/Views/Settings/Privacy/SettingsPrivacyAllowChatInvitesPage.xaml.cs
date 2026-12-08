using Khoilegram.ViewModels.Settings;
using Khoilegram.ViewModels.Settings.Privacy;
using Windows.UI.Xaml;

namespace Khoilegram.Views.Settings.Privacy
{
    public sealed partial class SettingsPrivacyAllowChatInvitesPage : HostedPage
    {
        public SettingsPrivacyAllowChatInvitesViewModel ViewModel => DataContext as SettingsPrivacyAllowChatInvitesViewModel;

        public SettingsPrivacyAllowChatInvitesPage()
        {
            InitializeComponent();
            DataContext = TLContainer.Current.Resolve<SettingsPrivacyAllowChatInvitesViewModel>();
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
