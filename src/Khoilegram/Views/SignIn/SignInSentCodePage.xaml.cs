using Telegram.Td.Api;
using Khoilegram.Common;
using Khoilegram.ViewModels.SignIn;
using Windows.UI.Xaml;
using Windows.UI.Xaml.Controls;
using Windows.UI.Xaml.Input;
using Windows.UI.Xaml.Navigation;

namespace Khoilegram.Views.SignIn
{
    public sealed partial class SignInSentCodePage : Page
    {
        public SignInSentCodeViewModel ViewModel => DataContext as SignInSentCodeViewModel;

        public SignInSentCodePage()
        {
            InitializeComponent();
            DataContext = TLContainer.Current.Resolve<SignInSentCodeViewModel>();

            Transitions = ApiInfo.CreateSlideTransition();
        }

        protected override void OnNavigatedTo(NavigationEventArgs e)
        {
            ViewModel.PropertyChanged += OnPropertyChanged;
        }

        protected override void OnNavigatedFrom(NavigationEventArgs e)
        {
            ViewModel.PropertyChanged -= OnPropertyChanged;
        }

        private void OnPropertyChanged(object sender, System.ComponentModel.PropertyChangedEventArgs e)
        {
            switch (e.PropertyName)
            {
                case "SENT_CODE_INVALID":
                    VisualUtilities.ShakeView(PrimaryInput);
                    break;
                case nameof(SignInSentCodeViewModel.IsEmailAddress):
                    UpdateInputScope();
                    break;
            }
        }

        private void OnLoaded(object sender, RoutedEventArgs e)
        {
            UpdateInputScope();
            PrimaryInput.Focus(FocusState.Keyboard);
        }

        private void UpdateInputScope()
        {
            var scope = new InputScope();
            scope.Names.Add(new InputScopeName
            {
                NameValue = ViewModel.IsEmailAddress ? InputScopeNameValue.EmailSmtpAddress : InputScopeNameValue.Digits
            });
            PrimaryInput.InputScope = scope;
        }

        #region Binding

        private string ConvertType(AuthenticationCodeInfo codeInfo, string emailDescription)
        {
            if (codeInfo == null)
            {
                return emailDescription;
            }

            switch (codeInfo.Type)
            {
                case AuthenticationCodeTypeTelegramMessage appType:
                    return Strings.Resources.SentAppCode;
                case AuthenticationCodeTypeSms smsType:
                    return string.Format(Strings.Resources.SentSmsCode, PhoneNumber.Format(codeInfo.PhoneNumber));
            }

            return null;
        }

        #endregion
    }
}
