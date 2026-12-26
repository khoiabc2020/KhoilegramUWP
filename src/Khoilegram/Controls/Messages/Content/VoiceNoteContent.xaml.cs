using System;
using System.Threading;
using System.Threading.Tasks;
using Telegram.Td.Api;
using Khoilegram.Common;
using Khoilegram.Logs;
using Khoilegram.Services;
using Khoilegram.ViewModels;
using Windows.Media.Playback;
using Windows.UI.Xaml;
using Windows.UI.Xaml.Controls;

namespace Khoilegram.Controls.Messages.Content
{
    public sealed partial class VoiceNoteContent : Grid, IContentWithFile
    {
        private MessageViewModel _message;
        private CancellationTokenSource _transcriptCts;
        private long _transcriptMessageId;
        private bool _transcriptExpanded;
        private string _localTranscriptText;
        public MessageViewModel Message => _message;

        public VoiceNoteContent(MessageViewModel message)
        {
            InitializeComponent();
            UpdateMessage(message);
        }

        public VoiceNoteContent()
        {
            InitializeComponent();
        }

        private void OnUnloaded(object sender, RoutedEventArgs e)
        {
            CancelTranscript();

            var message = _message;
            if (message == null)
            {
                return;
            }

            message.PlaybackService.PropertyChanged -= OnCurrentItemChanged;
            message.PlaybackService.PlaybackStateChanged -= OnPlaybackStateChanged;
            message.PlaybackService.PositionChanged -= OnPositionChanged;
        }

        private void CancelTranscript()
        {
            if (_transcriptCts != null)
            {
                _transcriptCts.Cancel();
                _transcriptCts.Dispose();
                _transcriptCts = null;
            }
        }

        public void UpdateMessage(MessageViewModel message)
        {
            if (_transcriptMessageId != message.Id)
            {
                CancelTranscript();
                _transcriptMessageId = message.Id;
                _transcriptExpanded = false;
                _localTranscriptText = null;
            }

            _message = message;

            message.PlaybackService.PropertyChanged -= OnCurrentItemChanged;
            message.PlaybackService.PropertyChanged += OnCurrentItemChanged;
            message.PlaybackService.PlaybackStateChanged -= OnPlaybackStateChanged;
            message.PlaybackService.PlaybackStateChanged += OnPlaybackStateChanged;

            var voiceNote = GetContent(message.Content);
            if (voiceNote == null)
            {
                return;
            }

            Progress.UpdateWave(voiceNote);

            //UpdateDuration();
            UpdateFile(message, voiceNote.Voice);
            UpdateTranscriptUi(message, voiceNote);
        }

        public void Mockup(MessageVoiceNote voiceNote)
        {
            Progress.UpdateWave(voiceNote.VoiceNote);
            Progress.Minimum = 0;
            Progress.Maximum = 1;
            Progress.Value = 0.3;

            Subtitle.Text = FormatTime(TimeSpan.FromSeconds(1)) + " / " + FormatTime(TimeSpan.FromSeconds(3));

            Button.SetGlyph(0, MessageContentState.Pause);
        }

        #region Playback

        private void OnCurrentItemChanged(object sender, System.ComponentModel.PropertyChangedEventArgs e)
        {
            var voiceNote = GetContent(_message?.Content);
            if (voiceNote == null)
            {
                return;
            }

            this.BeginOnUIThread(() => UpdateFile(_message, voiceNote.Voice));
        }

        private void OnPlaybackStateChanged(MediaPlaybackSession sender, object args)
        {
            var voiceNote = GetContent(_message?.Content);
            if (voiceNote == null)
            {
                return;
            }

            this.BeginOnUIThread(() => UpdateFile(_message, voiceNote.Voice));
        }

        private void OnPositionChanged(MediaPlaybackSession sender, object args)
        {
            this.BeginOnUIThread(UpdatePosition);
        }

        private void UpdateDuration()
        {
            var message = _message;
            if (message == null)
            {
                return;
            }

            var voiceNote = GetContent(message.Content);
            if (voiceNote == null)
            {
                return;
            }

            if (message.Content is MessageVoiceNote voiceNoteMessage)
            {
                Subtitle.Text = voiceNote.GetDuration() + (voiceNoteMessage.IsListened ? string.Empty : " ●");
                Progress.Maximum = voiceNote.Duration;
                Progress.Value = message.IsOutgoing || voiceNoteMessage.IsListened ? 0 : voiceNote.Duration;
            }
            else
            {
                Subtitle.Text = voiceNote.GetDuration();
                Progress.Maximum = voiceNote.Duration;
                Progress.Value = 0;
            }
        }

        private void UpdatePosition()
        {
            var message = _message;
            if (message == null)
            {
                return;
            }

            if (message.Equals(message.PlaybackService.CurrentItem) /*&& !_pressed*/)
            {
                Subtitle.Text = FormatTime(message.PlaybackService.Position) + " / " + FormatTime(message.PlaybackService.Duration);
                Progress.Maximum = /*Slider.Maximum =*/ message.PlaybackService.Duration.TotalMilliseconds;
                Progress.Value = /*Slider.Value =*/ message.PlaybackService.Position.TotalMilliseconds;
            }
        }

        private string FormatTime(TimeSpan span)
        {
            if (span.TotalHours >= 1)
            {
                return span.ToString("h\\:mm\\:ss");
            }
            else
            {
                return span.ToString("mm\\:ss");
            }
        }

        #endregion

        public void UpdateMessageContentOpened(MessageViewModel message)
        {
            UpdateDuration();
        }

        public void UpdateFile(MessageViewModel message, File file)
        {
            message.PlaybackService.PositionChanged -= OnPositionChanged;

            var voiceNote = GetContent(message.Content);
            if (voiceNote == null)
            {
                return;
            }

            else if (voiceNote.Voice.Id != file.Id)
            {
                return;
            }

            var size = Math.Max(file.Size, file.ExpectedSize);
            if (file.Local.IsDownloadingActive)
            {
                //Button.Glyph = Icons.Cancel;
                Button.SetGlyph(file.Id, MessageContentState.Downloading);
                Button.Progress = (double)file.Local.DownloadedSize / size;
            }
            else if (file.Remote.IsUploadingActive || message.SendingState is MessageSendingStateFailed)
            {
                //Button.Glyph = Icons.Cancel;
                Button.SetGlyph(file.Id, MessageContentState.Uploading);
                Button.Progress = (double)file.Remote.UploadedSize / size;
            }
            else if (file.Local.CanBeDownloaded && !file.Local.IsDownloadingCompleted)
            {
                //Button.Glyph = Icons.Download;
                Button.SetGlyph(file.Id, MessageContentState.Download);
                Button.Progress = 0;

                if (message.Delegate.CanBeDownloaded(message))
                {
                    _message.ProtoService.DownloadFile(file.Id, 32);
                }
            }
            else
            {
                if (Equals(message, message.PlaybackService.CurrentItem))
                {
                    if (message.PlaybackService.PlaybackState == MediaPlaybackState.Playing)
                    {
                        //Button.Glyph = Icons.Pause;
                        Button.SetGlyph(file.Id, MessageContentState.Pause);
                    }
                    else
                    {
                        //Button.Glyph = Icons.Play;
                        Button.SetGlyph(file.Id, MessageContentState.Play);
                    }

                    UpdatePosition();
                    message.PlaybackService.PositionChanged += OnPositionChanged;
                }
                else
                {
                    //Button.Glyph = Icons.Play;
                    Button.SetGlyph(file.Id, MessageContentState.Play);
                    UpdateDuration();
                }

                Button.Progress = 1;
            }
        }

        public bool IsValid(MessageContent content, bool primary)
        {
            if (content is MessageVoiceNote)
            {
                return true;
            }
            else if (content is MessageText text && text.WebPage != null && !primary)
            {
                return text.WebPage.VoiceNote != null;
            }

            return false;
        }

        private VoiceNote GetContent(MessageContent content)
        {
            if (content is MessageVoiceNote voiceNote)
            {
                return voiceNote.VoiceNote;
            }
            else if (content is MessageText text && text.WebPage != null)
            {
                return text.WebPage.VoiceNote;
            }

            return null;
        }

        private void Button_Click(object sender, RoutedEventArgs e)
        {
            var voiceNote = GetContent(_message?.Content);
            if (voiceNote == null)
            {
                return;
            }

            var file = voiceNote.Voice;
            if (file.Local.IsDownloadingActive)
            {
                _message.ProtoService.CancelDownloadFile(file.Id);
            }
            else if (file.Remote.IsUploadingActive || _message.SendingState is MessageSendingStateFailed)
            {
                _message.ProtoService.Send(new DeleteMessages(_message.ChatId, new[] { _message.Id }, true));
            }
            else if (file.Local.CanBeDownloaded && !file.Local.IsDownloadingActive && !file.Local.IsDownloadingCompleted)
            {
                //_message.ProtoService.DownloadFile(file.Id, 32);
                _message.PlaybackService.Enqueue(_message.Get());
            }
            else
            {
                if (_message.Equals(_message.PlaybackService.CurrentItem))
                {
                    if (_message.PlaybackService.PlaybackState == MediaPlaybackState.Playing)
                    {
                        _message.PlaybackService.Pause();
                    }
                    else
                    {
                        _message.PlaybackService.Play();
                    }
                }
                else
                {
                    _message.Delegate.PlayMessage(_message);
                }
            }
        }

        private void UpdateTranscriptUi(MessageViewModel message, VoiceNote voiceNote)
        {
#if MODERN_TDLIB
            var showButton = message != null
                && message.Content is MessageVoiceNote
                && message.SendingState == null
                && message.SchedulingState == null;
            TranscribeContainer.Visibility = showButton ? Visibility.Visible : Visibility.Collapsed;
            if (!showButton)
            {
                TranscriptText.Visibility = Visibility.Collapsed;
                TranscriptText.Text = string.Empty;
                return;
            }

            UpdateTranscribeGlyph(voiceNote);
            if (!_transcriptExpanded)
            {
                TranscriptText.Visibility = Visibility.Collapsed;
                return;
            }

            TranscriptText.IsTextSelectionEnabled = message.CanBeSaved && message.GetChat()?.HasProtectedContent != true;
            if (!string.IsNullOrEmpty(_localTranscriptText))
            {
                TranscriptText.Text = _localTranscriptText;
                TranscriptText.Visibility = Visibility.Visible;
                return;
            }
            ApplyTranscriptResult(voiceNote?.SpeechRecognitionResult, false);
#else
            TranscribeContainer.Visibility = Visibility.Collapsed;
            TranscriptText.Visibility = Visibility.Collapsed;
#endif
        }

#if MODERN_TDLIB
        private void UpdateTranscribeGlyph(VoiceNote voiceNote)
        {
            var hasText = !string.IsNullOrEmpty(_localTranscriptText)
                || voiceNote?.SpeechRecognitionResult is SpeechRecognitionResultText;
            TranscribeIcon.Visibility = !_transcriptExpanded && !hasText ? Visibility.Visible : Visibility.Collapsed;
            ChevronUpIcon.Visibility = _transcriptExpanded ? Visibility.Visible : Visibility.Collapsed;
            ChevronDownIcon.Visibility = !_transcriptExpanded && hasText ? Visibility.Visible : Visibility.Collapsed;
        }

        private bool ApplyTranscriptResult(SpeechRecognitionResult result, bool showErrors)
        {
            if (result is SpeechRecognitionResultText text)
            {
                TranscriptText.Text = string.IsNullOrWhiteSpace(text.Text) ? Strings.Resources.NoResult : text.Text;
                TranscriptText.Visibility = Visibility.Visible;
                return true;
            }
            if (result is SpeechRecognitionResultPending pending)
            {
                TranscriptText.Text = string.IsNullOrEmpty(pending.PartialText) ? Strings.Resources.Loading : pending.PartialText;
                TranscriptText.Visibility = Visibility.Visible;
                return false;
            }
            if (result is SpeechRecognitionResultError error && showErrors)
            {
                var detail = error.Error != null
                    ? $"{error.Error.Code}: {error.Error.Message}"
                    : "unknown";
                PushDiagnostics.Write("voice.transcript", "inline_error=" + detail);
                TranscriptText.Text = Views.ChatView.FormatTranscriptError(error.Error);
                TranscriptText.Visibility = Visibility.Visible;
                return true;
            }

            return false;
        }
#endif

        private async void TranscribeButton_Click(object sender, RoutedEventArgs e)
        {
#if MODERN_TDLIB
            var message = _message;
            if (message == null || !(message.Content is MessageVoiceNote voiceMessage) || voiceMessage.VoiceNote == null)
            {
                return;
            }

            if (_transcriptExpanded)
            {
                CancelTranscript();
                _transcriptExpanded = false;
                UpdateTranscriptUi(message, voiceMessage.VoiceNote);
                return;
            }

            _transcriptExpanded = true;
            UpdateTranscribeGlyph(voiceMessage.VoiceNote);
            TranscriptText.IsTextSelectionEnabled = message.CanBeSaved && message.GetChat()?.HasProtectedContent != true;
            TranscriptText.Visibility = Visibility.Visible;

            var existing = voiceMessage.VoiceNote.SpeechRecognitionResult;
            if (existing is SpeechRecognitionResultText)
            {
                ApplyTranscriptResult(existing, false);
                return;
            }

            if (!string.IsNullOrEmpty(_localTranscriptText))
            {
                TranscriptText.Text = _localTranscriptText;
                return;
            }

            CancelTranscript();
            var cts = new CancellationTokenSource();
            _transcriptCts = cts;
            var token = cts.Token;
            var messageId = message.Id;
            var service = message.ProtoService;
            var dispatcher = Dispatcher;

            async Task<bool> TryLocalAsync()
            {
                if (!LocalSpeechService.IsNativeAvailable())
                {
                    return false;
                }

                var result = await LocalSpeechService.TranscribeVoiceAsync(
                    service,
                    voiceMessage.VoiceNote,
                    status =>
                    {
                        var _ = dispatcher.RunAsync(Windows.UI.Core.CoreDispatcherPriority.Normal, () =>
                        {
                            if (!token.IsCancellationRequested && _message?.Id == messageId && _transcriptExpanded)
                            {
                                TranscriptText.Text = status;
                                TranscriptText.Visibility = Visibility.Visible;
                            }
                        });
                    },
                    token);

                if (token.IsCancellationRequested || _message?.Id != messageId)
                {
                    return true;
                }

                if (result.success)
                {
                    _localTranscriptText = result.text;
                }
                TranscriptText.Text = result.text;
                TranscriptText.Visibility = Visibility.Visible;
                return true;
            }

            try
            {
                if (existing is SpeechRecognitionResultPending)
                {
                    ApplyTranscriptResult(existing, false);
                }
                else if (existing is SpeechRecognitionResultError existingErr
                    && existingErr.Error?.Message != null
                    && existingErr.Error.Message.IndexOf("PREMIUM_ACCOUNT_REQUIRED", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    if (await TryLocalAsync())
                    {
                        return;
                    }
                    var reason = LocalSpeechService.LastUnavailableReason;
                    TranscriptText.Text = !string.IsNullOrEmpty(reason)
                        ? Views.ChatView.FormatTranscriptError(existingErr.Error) + "\n[ASR: " + reason + "]"
                        : Views.ChatView.FormatTranscriptError(existingErr.Error);
                    return;
                }
                else
                {
                    if (GroqWhisperService.IsConfigured)
                    {
                        var groqResult = await GroqWhisperService.TranscribeVoiceAsync(
                            service,
                            voiceMessage.VoiceNote,
                            status =>
                            {
                                var _ = dispatcher.RunAsync(Windows.UI.Core.CoreDispatcherPriority.Normal, () =>
                                {
                                    if (!token.IsCancellationRequested && _message?.Id == messageId && _transcriptExpanded)
                                    {
                                        TranscriptText.Text = status;
                                        TranscriptText.Visibility = Visibility.Visible;
                                    }
                                });
                            },
                            token);
                        if (!token.IsCancellationRequested && _message?.Id == messageId)
                        {
                            if (groqResult.success)
                            {
                                _localTranscriptText = groqResult.text;
                            }
                            TranscriptText.Text = groqResult.text;
                            TranscriptText.Visibility = Visibility.Visible;
                        }
                        return;
                    }

                    var isPremium = ModernTdlibCompatibility.GetUserIsPremium(service.GetUser(service.Options.MyId));
                    var isSupergroup = message.GetChat()?.Type is ChatTypeSupergroup;
                    if (!isPremium && !isSupergroup && LocalSpeechService.IsNativeAvailable())
                    {
                        await TryLocalAsync();
                        return;
                    }

                    TranscriptText.Text = Strings.Resources.Loading;
                    await message.LoadMessagePropertiesAsync();
                    if (token.IsCancellationRequested || _message?.Id != messageId)
                    {
                        return;
                    }

                    var canStart = message.LoadedMessageProperties?.CanRecognizeSpeech == true;
                    if (!canStart)
                    {
                        PushDiagnostics.Write("voice.transcript", $"can_recognize=false;chat={message.ChatId};msg={messageId}");
                        if (await TryLocalAsync())
                        {
                            return;
                        }
                        var lang = LocaleService.Current?.Language;
                        TranscriptText.Text = lang != null && lang.StartsWith("vi", StringComparison.OrdinalIgnoreCase)
                            ? "Không thể chép lời tin nhắn này (có thể cần Telegram Premium)."
                            : "Transcription is not available for this message.";
                        return;
                    }

                    var response = await service.SendAsync(new RecognizeSpeech(message.ChatId, messageId));
                    if (token.IsCancellationRequested || _message?.Id != messageId)
                    {
                        return;
                    }

                    if (!(response is Ok))
                    {
                        var failure = response as Error;
                        PushDiagnostics.Write("voice.transcript", $"recognize_failed;code={failure?.Code};msg={failure?.Message};chat={message.ChatId};id={messageId}");
                        if (failure?.Message != null && failure.Message.IndexOf("PREMIUM_ACCOUNT_REQUIRED", StringComparison.OrdinalIgnoreCase) >= 0)
                        {
                            if (await TryLocalAsync())
                            {
                                return;
                            }
                            var reason = LocalSpeechService.LastUnavailableReason;
                            if (!string.IsNullOrEmpty(reason))
                            {
                                TranscriptText.Text = Views.ChatView.FormatTranscriptError(failure) + "\n[ASR: " + reason + "]";
                                return;
                            }
                        }
                        TranscriptText.Text = Views.ChatView.FormatTranscriptError(failure);
                        return;
                    }
                }

                for (var attempt = 0; attempt < 10 && !token.IsCancellationRequested && _message?.Id == messageId; attempt++)
                {
                    if (attempt > 0)
                    {
                        await Task.Delay(TimeSpan.FromSeconds(3), token);
                    }
                    if (token.IsCancellationRequested || _message?.Id != messageId)
                    {
                        return;
                    }

                    if (await service.SendAsync(new GetMessage(message.ChatId, messageId)) is Message latest
                        && latest.Content is MessageVoiceNote latestVoice)
                    {
                        var latestResult = latestVoice.VoiceNote?.SpeechRecognitionResult;
                        if (latestResult is SpeechRecognitionResultError latestErr
                            && latestErr.Error?.Message != null
                            && latestErr.Error.Message.IndexOf("PREMIUM_ACCOUNT_REQUIRED", StringComparison.OrdinalIgnoreCase) >= 0)
                        {
                            PushDiagnostics.Write("voice.transcript", $"result_premium_fallback;chat={message.ChatId};id={messageId}");
                            if (await TryLocalAsync())
                            {
                                return;
                            }
                            var reason = LocalSpeechService.LastUnavailableReason;
                            TranscriptText.Text = !string.IsNullOrEmpty(reason)
                                ? Views.ChatView.FormatTranscriptError(latestErr.Error) + "\n[ASR: " + reason + "]"
                                : Views.ChatView.FormatTranscriptError(latestErr.Error);
                            return;
                        }
                        if (ApplyTranscriptResult(latestResult, true))
                        {
                            return;
                        }
                    }
                }

                if (!token.IsCancellationRequested && _message?.Id == messageId)
                {
                    TranscriptText.Text = LocaleService.Current.GetString("Additional.TranscriptStillPending");
                }
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested)
            {
            }
            catch (Exception error)
            {
                PushDiagnostics.WriteException("voice.transcript", error);
                if (!token.IsCancellationRequested && _message?.Id == messageId)
                {
                    TranscriptText.Text = Strings.Resources.ErrorOccurred;
                }
            }
            finally
            {
                if (ReferenceEquals(_transcriptCts, cts))
                {
                    _transcriptCts = null;
                }
                cts.Dispose();
            }
#endif
        }
    }
}
