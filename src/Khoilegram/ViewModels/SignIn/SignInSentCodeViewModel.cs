using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Telegram.Td.Api;
using Khoilegram.Common;
using Khoilegram.Controls;
using Khoilegram.Services;
using Windows.UI.Xaml;
using Windows.UI.Xaml.Navigation;

namespace Khoilegram.ViewModels.SignIn
{
    public class SignInSentCodeViewModel : TLViewModelBase, IHandle<UpdateAuthorizationState>
    {
        private Task<BaseObject> _codeRequest;
        private DispatcherTimer _resendTimer;
        private int _resendTimeout;
        private string _status;

        public SignInSentCodeViewModel(IProtoService protoService, ICacheService cacheService, ISettingsService settingsService, IEventAggregator aggregator)
            : base(protoService, cacheService, settingsService, aggregator)
        {
            SendCommand = new RelayCommand(SendExecute, () => !IsLoading);
            ResendCommand = new RelayCommand(ResendExecute, () => !IsLoading && _codeRequest == null && CanResendCode && _resendTimeout <= 0);
            ChangePhoneCommand = new RelayCommand(GoBackToPhoneNumber);
        }

        public override Task OnNavigatedToAsync(object parameter, NavigationMode mode, IDictionary<string, object> state)
        {
            Aggregator.Subscribe(this);
            ApplyAuthorizationState(ProtoService.GetAuthorizationState());
            return Task.CompletedTask;
        }

        public override Task OnNavigatedFromAsync(IDictionary<string, object> pageState, bool suspending)
        {
            Aggregator.Unsubscribe(this);
            StopResendTimer();
            return Task.CompletedTask;
        }

        public void Handle(UpdateAuthorizationState update)
        {
            BeginOnUIThread(() => ApplyAuthorizationState(update.AuthorizationState));
        }

        private void ApplyAuthorizationState(AuthorizationState authState)
        {
            CodeInfo = (authState as AuthorizationStateWaitCode)?.CodeInfo;
#if MODERN_TDLIB
            IsEmailAddress = authState is AuthorizationStateWaitEmailAddress;
            _emailCode = (authState as AuthorizationStateWaitEmailCode)?.CodeInfo;
#endif
            UpdateResendTimer();
            RaisePropertyChanged(() => IsEmailAddress);
            RaisePropertyChanged(() => PromptTitle);
            RaisePropertyChanged(() => PromptPlaceholder);
            RaisePropertyChanged(() => EmailDescription);
            RaisePropertyChanged(() => CanResendCode);
            RaisePropertyChanged(() => ResendLabel);
            ResendCommand.RaiseCanExecuteChanged();
        }

        private void UpdateResendTimer()
        {
            StopResendTimer();
            _resendTimeout = _codeInfo?.NextType != null && _codeInfo.Timeout > 0 ? _codeInfo.Timeout : 0;
            if (_resendTimeout > 0)
            {
                _resendTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
                _resendTimer.Tick += ResendTimer_Tick;
                _resendTimer.Start();
            }
        }

        private void StopResendTimer()
        {
            if (_resendTimer != null)
            {
                _resendTimer.Stop();
                _resendTimer.Tick -= ResendTimer_Tick;
                _resendTimer = null;
            }
        }

        private void ResendTimer_Tick(object sender, object e)
        {
            if (_resendTimeout > 0)
            {
                _resendTimeout--;
            }

            if (_resendTimeout <= 0)
            {
                _resendTimeout = 0;
                StopResendTimer();
            }

            RaisePropertyChanged(() => ResendLabel);
            ResendCommand.RaiseCanExecuteChanged();
        }

        public bool IsEmailAddress { get; private set; }

        public string Status
        {
            get => _status;
            private set => Set(ref _status, value);
        }

        public override bool IsLoading
        {
            get => base.IsLoading;
            set
            {
                base.IsLoading = value;
                SendCommand.RaiseCanExecuteChanged();
                ResendCommand.RaiseCanExecuteChanged();
            }
        }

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
        public string ResendLabel => _resendTimeout > 0
            ? $"{Strings.Resources.DidNotGetTheCode} ({_resendTimeout}s)"
            : Strings.Resources.DidNotGetTheCode;

        public RelayCommand ChangePhoneCommand { get; }
        public void GoBackToPhoneNumber()
        {
            StopResendTimer();
            var frame = NavigationService?.Frame;
            if (frame != null && frame.BackStackDepth > 0 && frame.BackStack[frame.BackStackDepth - 1].SourcePageType == typeof(Views.SignIn.SignInPage))
            {
                NavigationService.GoBack();
            }
            else if (NavigationService != null)
            {
                NavigationService.Navigate(typeof(Views.SignIn.SignInPage));
                frame?.BackStack.Clear();
            }
        }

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
                if (!Set(ref _phoneCode, value)) return;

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
                var emailResult = await VerifyCodeAsync(request);
                if (emailResult is Error emailError)
                {
                    await ShowCodeRequestErrorAsync(emailError);
                }
                return;
            }
#endif
            if (_codeInfo == null)
            {
                Status = Strings.Resources.ErrorOccurred;
                return;
            }

            var response = await VerifyCodeAsync(new CheckAuthenticationCode(input));
            if (response is Error error)
            {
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
                else if (error.Code == 406)
                {
                    await MessagePopup.ShowAsync(Strings.Resources.InvalidCode, Strings.Resources.AppName, Strings.Resources.OK);
                }
                else if (error.Code != -1000)
                {
                    await MessagePopup.ShowAsync(error.Message, Strings.Resources.AppName, Strings.Resources.OK);
                }

                Logs.Logger.Error(Logs.Target.API, $"account.signIn error {error.Code}");
            }
        }

        private async Task<BaseObject> VerifyCodeAsync(Function request)
        {
            if (_codeRequest != null)
            {
                Status = Strings.Resources.Connecting;
                return null;
            }

            IsLoading = true;
            Status = null;
            var authorization = ProtoService.GetAuthorizationState();
            try
            {
                _codeRequest = ProtoService.SendAsync(request);
                if (await Task.WhenAny(_codeRequest, Task.Delay(TimeSpan.FromSeconds(25))) != _codeRequest)
                {
                    IsLoading = false;
                    Status = Strings.Resources.Connecting;
                    Logs.PushDiagnostics.Write("signin.verify", "result=waiting");
                }

                var result = await _codeRequest;
                Status = null;
                if (ProtoService.GetAuthorizationState()?.GetType() != authorization?.GetType())
                {
                    return null;
                }

                Logs.PushDiagnostics.Write("signin.verify", result is Error failure
                    ? $"result=error;code={failure.Code}"
                    : $"result={result?.GetType().Name ?? "null"}");
                return result;
            }
            catch (Exception ex)
            {
                Logs.PushDiagnostics.WriteException("signin.verify", ex);
                Status = Strings.Resources.ErrorOccurred;
                return null;
            }
            finally
            {
                _codeRequest = null;
                IsLoading = false;
            }
        }

        public RelayCommand ResendCommand { get; }
        private async void ResendExecute()
        {
            if (IsLoading || _codeRequest != null || !CanResendCode) return;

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
