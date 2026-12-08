using System.Collections.Generic;
using System.Threading.Tasks;
using Telegram.Td.Api;
using Khoilegram.Common;
using Khoilegram.Controls;
using Khoilegram.Services;
using Windows.UI.Xaml.Navigation;

namespace Khoilegram.ViewModels.SignIn
{
    public class SignInSentCodeViewModel : TLViewModelBase
    {
        public SignInSentCodeViewModel(IProtoService protoService, ICacheService cacheService, ISettingsService settingsService, IEventAggregator aggregator)
            : base(protoService, cacheService, settingsService, aggregator)
        {
            SendCommand = new RelayCommand(SendExecute, () => !IsLoading);
            ResendCommand = new RelayCommand(ResendExecute, () => !IsLoading);
        }

        public override Task OnNavigatedToAsync(object parameter, NavigationMode mode, IDictionary<string, object> state)
        {
            var authState = ProtoService.GetAuthorizationState();
            CodeInfo = (authState as AuthorizationStateWaitCode)?.CodeInfo;
#if MODERN_TDLIB
            IsEmailAddress = authState is AuthorizationStateWaitEmailAddress;
            _emailCode = (authState as AuthorizationStateWaitEmailCode)?.CodeInfo;
#endif
            RaisePropertyChanged(() => IsEmailAddress);
            RaisePropertyChanged(() => PromptTitle);
            RaisePropertyChanged(() => PromptPlaceholder);
            RaisePropertyChanged(() => EmailDescription);
            RaisePropertyChanged(() => CanResendCode);

            return Task.CompletedTask;
        }

        public bool IsEmailAddress { get; private set; }

#if MODERN_TDLIB
        private EmailAddressAuthenticationCodeInfo _emailCode;
        private bool IsEmailCode => _emailCode != null;
#else
        private bool IsEmailCode => false;
#endif

        public string PromptTitle => IsEmailAddress ? Strings.Resources.YourEmail
            : IsEmailCode ? Strings.Resources.YourEmailCode : Strings.Resources.YourCode;
        public string PromptPlaceholder => IsEmailAddress ? Strings.Resources.YourEmail : Strings.Resources.Code;
        public bool CanResendCode => IsEmailCode || _codeInfo?.NextType != null;

        public string EmailDescription
        {
            get
            {
#if MODERN_TDLIB
                if (_emailCode != null)
                    return string.Format(Strings.Resources.YourEmailCodeInfo, _emailCode.EmailAddressPattern);
#endif
                return IsEmailAddress ? "Enter an email address to receive a Telegram sign-in code." : null;
            }
        }

        private AuthenticationCodeInfo _codeInfo;
        public AuthenticationCodeInfo CodeInfo
        {
            get
            {
                return _codeInfo;
            }
            set
            {
                Set(ref _codeInfo, value);
            }
        }

        private string _phoneCode;
        public string PhoneCode
        {
            get
            {
                return _phoneCode;
            }
            set
            {
                Set(ref _phoneCode, value);

                var length = 0;

                if (_codeInfo != null && _codeInfo.Type is AuthenticationCodeTypeTelegramMessage appType)
                {
                    length = appType.Length;
                }
                else if (_codeInfo != null && _codeInfo.Type is AuthenticationCodeTypeSms smsType)
                {
                    length = smsType.Length;
                }

                if (length > 0 && _phoneCode?.Length == length)
                {
                    SendExecute();
                }
            }
        }

        public string PhoneNumber
        {
            get
            {
                return _codeInfo?.PhoneNumber;
            }
        }

        public RelayCommand SendCommand { get; }
        private async void SendExecute()
        {
            if (IsLoading) return;

            var input = _phoneCode?.Trim();
            if (string.IsNullOrEmpty(input))
            {
                RaisePropertyChanged("SENT_CODE_INVALID");
                return;
            }

#if MODERN_TDLIB
            if (IsEmailAddress || IsEmailCode)
            {
                Function request = IsEmailAddress
                    ? (Function)new SetAuthenticationEmailAddress(input)
                    : new CheckAuthenticationEmailCode(new EmailAddressAuthenticationCode(input));
                IsLoading = true;
                var emailResult = await ProtoService.SendAsync(request);
                if (emailResult is Error emailError)
                {
                    IsLoading = false;
                    await ShowCodeRequestErrorAsync(emailError);
                }
                return;
            }
#endif
            if (_codeInfo == null) return;

            IsLoading = true;
            var response = await ProtoService.SendAsync(new CheckAuthenticationCode(input));
            if (response is Error error)
            {
                IsLoading = false;

                if (error.TypeEquals(ErrorType.PHONE_NUMBER_INVALID))
                {
                    await MessagePopup.ShowAsync(error.Message, Strings.Resources.InvalidPhoneNumber, Strings.Resources.OK);
                }
                else if (error.TypeEquals(ErrorType.PHONE_CODE_EMPTY) || error.TypeEquals(ErrorType.PHONE_CODE_INVALID))
                {
                    await MessagePopup.ShowAsync(error.Message, Strings.Resources.InvalidCode, Strings.Resources.OK);
                }
                else if (error.TypeEquals(ErrorType.PHONE_CODE_EXPIRED))
                {
                    NavigationService.GoBack();
                    NavigationService.Frame.ForwardStack.Clear();

                    await MessagePopup.ShowAsync(error.Message, Strings.Resources.CodeExpired, Strings.Resources.OK);
                }
                else if (error.TypeEquals(ErrorType.FIRSTNAME_INVALID))
                {
                    NavigationService.GoBack();
                    NavigationService.Frame.ForwardStack.Clear();

                    await MessagePopup.ShowAsync(error.Message, Strings.Resources.InvalidFirstName, Strings.Resources.OK);
                }
                else if (error.TypeEquals(ErrorType.LASTNAME_INVALID))
                {
                    NavigationService.GoBack();
                    NavigationService.Frame.ForwardStack.Clear();

                    await MessagePopup.ShowAsync(error.Message, Strings.Resources.InvalidLastName, Strings.Resources.OK);
                }
                else if (error.Message.StartsWith("FLOOD_WAIT"))
                {
                    await MessagePopup.ShowAsync(Strings.Resources.FloodWait, Strings.Resources.AppName, Strings.Resources.OK);
                }
                else if (error.Code != -1000 && error.Code != 406)
                {
                    await MessagePopup.ShowAsync(error.Message, Strings.Resources.AppName, Strings.Resources.OK);
                }

                Logs.Logger.Error(Logs.Target.API, $"account.signIn error {error.Code}");
            }
        }

        public RelayCommand ResendCommand { get; }
        private async void ResendExecute()
        {
            if (IsLoading || !CanResendCode) return;

            IsLoading = true;
            var response = await ProtoService.SendAsync(new ResendAuthenticationCode());
            IsLoading = false;
            if (response is Error error)
            {
                await ShowCodeRequestErrorAsync(error);
            }
        }

        private async Task ShowCodeRequestErrorAsync(Error error)
        {
            if (error.Code == -1000) return;
            var message = error.Code == 406 ? Strings.Resources.InvalidCode
                : error.Message?.StartsWith("FLOOD_WAIT") == true ? Strings.Resources.FloodWait : error.Message;
            await MessagePopup.ShowAsync(message, PromptTitle, Strings.Resources.OK);
        }
    }
}
