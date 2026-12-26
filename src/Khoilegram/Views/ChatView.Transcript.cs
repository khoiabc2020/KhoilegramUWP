#if MODERN_TDLIB
using System;
using System.Threading;
using System.Threading.Tasks;
using Telegram.Td.Api;
using Khoilegram.Common;
using Khoilegram.Controls;
using Khoilegram.Services;
using Khoilegram.ViewModels;
using Windows.UI.Core;
using Windows.UI.Xaml;
using Windows.UI.Xaml.Controls;
using Windows.UI.Xaml.Automation;
using Windows.UI.Xaml.Automation.Peers;

namespace Khoilegram.Views
{
    public sealed partial class ChatView
    {
        private void AddTranscriptAction(MenuFlyout flyout, MessageViewModel message, MessageProperties properties)
        {
            var result = ReadTranscript(message.Content);
            var canStart = properties?.CanRecognizeSpeech == true;
            var canGroq = message.Content is MessageVoiceNote && GroqWhisperService.IsConfigured;
            if (!canStart && !canGroq && !(result is SpeechRecognitionResultPending) && !(result is SpeechRecognitionResultText))
            {
                return;
            }

            var action = new MenuFlyoutItem
            {
                Icon = MenuFlyoutHelper.CreateIosMenuIcon("Microphone"),
                Text = LocaleService.Current.GetString(result is SpeechRecognitionResultText || result is SpeechRecognitionResultPending
                    ? "Additional.PremiumViewTranscript" : "Additional.PremiumTranscribe")
            };
            action.Click += async (sender, args) =>
            {
                try
                {
                    await ShowTranscriptAsync(message, canStart);
                }
                catch (Exception error)
                {
                    Logs.PushDiagnostics.WriteException("voice.transcript", error);
                }
            };
            flyout.Items.Add(action);
        }

        private async Task ShowTranscriptAsync(MessageViewModel message, bool canStart)
        {
            var service = ViewModel.ProtoService;
            var aggregator = ViewModel.Aggregator;
            var dispatcher = Dispatcher;
            var content = new TextBlock
            {
                Text = Strings.Resources.Loading,
                TextWrapping = TextWrapping.Wrap,
                IsTextSelectionEnabled = message.CanBeSaved && ViewModel.Chat?.HasProtectedContent != true,
                FontSize = 16
            };
            AutomationProperties.SetLiveSetting(content, AutomationLiveSetting.Polite);
            var popup = CreateChatReadingPopup(LocaleService.Current.GetString("Additional.PremiumViewTranscript"), new ScrollViewer
            {
                Content = content, VerticalScrollBarVisibility = ScrollBarVisibility.Auto
            }, 380);
            popup.PrimaryButtonText = Strings.Resources.Close;
            var complete = false;
            var closed = false;
            var localStarted = false;
            var lifetime = new CancellationTokenSource();

            async Task<bool> TryLocalFallbackAsync(Error fallbackError)
            {
                if (localStarted || closed || complete || !(message.Content is MessageVoiceNote localVoice))
                {
                    return false;
                }

                if (fallbackError?.Message == null
                    || fallbackError.Message.IndexOf("PREMIUM_ACCOUNT_REQUIRED", StringComparison.OrdinalIgnoreCase) < 0)
                {
                    return false;
                }

                if (!LocalSpeechService.IsNativeAvailable())
                {
                    var reason = LocalSpeechService.LastUnavailableReason;
                    if (!string.IsNullOrEmpty(reason))
                    {
                        content.Text = FormatTranscriptError(fallbackError) + "\n[ASR: " + reason + "]";
                        complete = true;
                        return true;
                    }
                    return false;
                }

                localStarted = true;
                var localResult = await LocalSpeechService.TranscribeVoiceAsync(
                    service,
                    localVoice.VoiceNote,
                    status =>
                    {
                        var _ = dispatcher.RunAsync(CoreDispatcherPriority.Normal, () =>
                        {
                            if (!closed && !complete) content.Text = status;
                        });
                    },
                    lifetime.Token);
                if (!closed && !complete)
                {
                    content.Text = localResult.text;
                    complete = true;
                }
                return true;
            }

            void ShowResult(SpeechRecognitionResult result)
            {
                if (closed || complete || localStarted)
                {
                    return;
                }

                if (result is SpeechRecognitionResultText text)
                {
                    content.Text = string.IsNullOrWhiteSpace(text.Text) ? Strings.Resources.NoResult : text.Text;
                    complete = true;
                }
                else if (result is SpeechRecognitionResultPending pending)
                {
                    content.Text = string.IsNullOrEmpty(pending.PartialText) ? Strings.Resources.Loading : pending.PartialText;
                }
                else if (result is SpeechRecognitionResultError error)
                {
                    Logs.PushDiagnostics.Write("voice.transcript", $"result_error;code={error.Error?.Code};msg={error.Error?.Message};chat={message.ChatId};id={message.Id}");
                    if (error.Error?.Message != null
                        && error.Error.Message.IndexOf("PREMIUM_ACCOUNT_REQUIRED", StringComparison.OrdinalIgnoreCase) >= 0
                        && message.Content is MessageVoiceNote)
                    {
                        var _ = TryLocalFallbackAsync(error.Error);
                        return;
                    }
                    content.Text = FormatTranscriptError(error.Error);
                    complete = true;
                }
            }

            var listener = new TranscriptUpdates(message, async result =>
            {
                await dispatcher.RunAsync(CoreDispatcherPriority.Normal, () => ShowResult(result));
            });
            popup.Opened += async (sender, args) =>
            {
                var token = lifetime.Token;
                try
                {
                    aggregator.Subscribe(listener);
                    var existing = ReadTranscript(message.Content);
                    if (!(existing is SpeechRecognitionResultText)
                        && message.Content is MessageVoiceNote groqVoice
                        && GroqWhisperService.IsConfigured)
                    {
                        localStarted = true;
                        var groqResult = await GroqWhisperService.TranscribeVoiceAsync(
                            service,
                            groqVoice.VoiceNote,
                            status =>
                            {
                                var _ = dispatcher.RunAsync(CoreDispatcherPriority.Normal, () =>
                                {
                                    if (!closed && !complete) content.Text = status;
                                });
                            },
                            token);
                        if (!closed && !complete)
                        {
                            content.Text = groqResult.text;
                            complete = true;
                        }
                        return;
                    }

                    if (!(existing is SpeechRecognitionResultError) || !canStart)
                        ShowResult(existing);

                    if (canStart && !localStarted && (existing == null || existing is SpeechRecognitionResultError))
                    {
                        var response = await service.SendAsync(new RecognizeSpeech(message.ChatId, message.Id));
                        if (closed || complete || localStarted) return;
                        if (!(response is Ok))
                        {
                            var failure = response as Error;
                            Logs.PushDiagnostics.Write("voice.transcript", $"recognize_failed;code={failure?.Code};msg={failure?.Message};chat={message.ChatId};id={message.Id}");
                            if (await TryLocalFallbackAsync(failure))
                            {
                                return;
                            }
                            content.Text = FormatTranscriptError(failure);
                            complete = true;
                            return;
                        }
                    }

                    for (var attempt = 0; attempt < 8 && !closed && !complete && !localStarted; attempt++)
                    {
                        if (attempt > 0) await Task.Delay(TimeSpan.FromSeconds(4), token);
                        if (closed || complete) return;
                        if (await service.SendAsync(new GetMessage(message.ChatId, message.Id)) is Message latest)
                        {
                            ShowResult(ReadTranscript(latest.Content));
                        }
                    }
                    if (!closed && !complete && !localStarted)
                        content.Text = LocaleService.Current.GetString("Additional.TranscriptStillPending");
                }
                catch (OperationCanceledException) when (token.IsCancellationRequested)
                {
                }
                catch (Exception error)
                {
                    Logs.PushDiagnostics.WriteException("voice.transcript", error);
                    if (!closed && !complete) content.Text = Strings.Resources.ErrorOccurred;
                }
            };

            try
            {
                await popup.ShowQueuedAsync();
            }
            finally
            {
                closed = true;
                lifetime.Cancel();
                lifetime.Dispose();
                aggregator.Unsubscribe(listener);
            }
        }

        internal static string FormatTranscriptError(Error error)
        {
            var message = error?.Message;
            if (!string.IsNullOrEmpty(message) && message.IndexOf("PREMIUM_ACCOUNT_REQUIRED", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                var lang = LocaleService.Current?.Language;
                return lang != null && lang.StartsWith("vi", StringComparison.OrdinalIgnoreCase)
                    ? "Cần Telegram Premium hoặc đã hết lượt chép lời miễn phí trong tuần."
                    : "Telegram Premium is required, or your weekly free trial is used up.";
            }

            if (!string.IsNullOrWhiteSpace(message))
            {
                return message;
            }

            return Strings.Resources.ErrorOccurred;
        }

        private static SpeechRecognitionResult ReadTranscript(MessageContent content)
        {
            if (content is MessageVoiceNote voice)
            {
                return voice.VoiceNote?.SpeechRecognitionResult;
            }
            return (content as MessageVideoNote)?.VideoNote?.SpeechRecognitionResult;
        }

        private sealed class TranscriptUpdates : IHandle<UpdateMessageContent>
        {
            private readonly long _chatId;
            private readonly long _messageId;
            private readonly Action<SpeechRecognitionResult> _apply;

            public TranscriptUpdates(MessageViewModel message, Action<SpeechRecognitionResult> apply)
            {
                _chatId = message.ChatId;
                _messageId = message.Id;
                _apply = apply;
            }

            public void Handle(UpdateMessageContent update)
            {
                if (update.ChatId == _chatId && update.MessageId == _messageId)
                {
                    _apply(ReadTranscript(update.NewContent));
                }
            }
        }
    }
}
#endif
