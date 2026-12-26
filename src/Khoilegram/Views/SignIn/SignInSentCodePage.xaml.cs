using Telegram.Td.Api;
using Khoilegram.Common;
using Khoilegram.Navigation;
using Khoilegram.ViewModels.SignIn;
using Windows.UI.Xaml;
using Windows.UI.Xaml.Controls;
using Windows.UI.Xaml.Input;
using Windows.UI.Xaml.Media;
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
            BootStrapper.BackRequested += OnBackRequested;
        }

        protected override void OnNavigatedFrom(NavigationEventArgs e)
        {
            ViewModel.PropertyChanged -= OnPropertyChanged;
            BootStrapper.BackRequested -= OnBackRequested;
        }

        private void OnBackRequested(object sender, HandledRoutedEventArgs e)
        {
            if (e.Handled || VisualTreeHelper.GetOpenPopups(Window.Current).Count > 0)
            {
                return;
            }

            e.Handled = true;
            ViewModel.GoBackToPhoneNumber();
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

            var formattedPhone = string.IsNullOrEmpty(codeInfo.PhoneNumber)
                ? string.Empty
                : PhoneNumber.Format(codeInfo.PhoneNumber);

            switch (codeInfo.Type)
            {
                case AuthenticationCodeTypeTelegramMessage _:
                    return string.IsNullOrEmpty(formattedPhone)
                        ? Strings.Resources.SentAppCode
                        : $"{Strings.Resources.SentAppCode}\n**{formattedPhone}**";
                case AuthenticationCodeTypeSms _:
                    return string.Format(Strings.Resources.SentSmsCode, formattedPhone);
                case AuthenticationCodeTypeCall _:
                case AuthenticationCodeTypeFlashCall _:
                case AuthenticationCodeTypeMissedCall _:
                    return string.IsNullOrEmpty(formattedPhone)
                        ? Strings.Resources.SentCallCode
                        : string.Format(Strings.Resources.SentCallCode, formattedPhone);
                default:
                    return string.IsNullOrEmpty(formattedPhone)
                        ? Strings.Resources.SentAppCode
                        : $"{Strings.Resources.SentAppCode}\n**{formattedPhone}**";
            }
        }

        #endregion
    }
}
