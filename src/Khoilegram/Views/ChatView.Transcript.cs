#if MODERN_TDLIB
using System;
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
            if (!canStart && !(result is SpeechRecognitionResultPending) && !(result is SpeechRecognitionResultText))
            {
                return;
            }

            var action = new MenuFlyoutItem
            {
                Icon = MenuFlyoutHelper.CreateIosMenuIcon("Microphone"),
                Text = Strings.Additional.Resource.GetString(result is SpeechRecognitionResultText || result is SpeechRecognitionResultPending
                    ? "PremiumViewTranscript" : "PremiumTranscribe")
            };
            action.Click += async (sender, args) => await ShowTranscriptAsync(message, canStart);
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
                IsTextSelectionEnabled = true,
                FontSize = 16
            };
            AutomationProperties.SetLiveSetting(content, AutomationLiveSetting.Polite);
            var popup = new ContentPopup
            {
                Title = LocaleService.Current.GetString("Additional.PremiumViewTranscript"),
                PrimaryButtonText = Strings.Resources.OK,
                Content = new ScrollViewer { Content = content, MaxHeight = 320, VerticalScrollBarVisibility = ScrollBarVisibility.Auto }
            };
            var complete = false;
            var closed = false;

            void ShowResult(SpeechRecognitionResult result)
            {
                if (closed || complete)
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
                else if (result is SpeechRecognitionResultError)
                {
                    content.Text = Strings.Resources.ErrorOccurred;
                    complete = true;
                }
            }

            var listener = new TranscriptUpdates(message, async result =>
            {
                await dispatcher.RunAsync(CoreDispatcherPriority.Normal, () => ShowResult(result));
            });
            popup.Opened += async (sender, args) =>
            {
                aggregator.Subscribe(listener);
                var existing = ReadTranscript(message.Content);
                if (!(existing is SpeechRecognitionResultError) || !canStart)
                {
                    ShowResult(existing);
                }
                if (canStart && (existing == null || existing is SpeechRecognitionResultError))
                {
                    var response = await service.SendAsync(new RecognizeSpeech(message.ChatId, message.Id));
                    if (!closed && !complete && !(response is Ok))
                    {
                        content.Text = Strings.Resources.ErrorOccurred;
                        complete = true;
                    }
                }
            };

            try
            {
                await popup.ShowQueuedAsync();
            }
            finally
            {
                closed = true;
                aggregator.Unsubscribe(listener);
            }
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
