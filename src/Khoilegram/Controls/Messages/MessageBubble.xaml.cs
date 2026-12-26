using Microsoft.UI.Xaml.Controls;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using Telegram.Td.Api;
using Khoilegram.Common;

#if MODERN_TDLIB
using MessageForwardOriginUser = Telegram.Td.Api.MessageOriginUser;
using MessageForwardOriginChat = Telegram.Td.Api.MessageOriginChat;
using MessageForwardOriginChannel = Telegram.Td.Api.MessageOriginChannel;
using MessageForwardOriginHiddenUser = Telegram.Td.Api.MessageOriginHiddenUser;
using MessageForwardOriginMessageImport = Telegram.Td.Api.MessageOriginHiddenUser;
#endif
using Khoilegram.Controls.Messages.Content;
using Khoilegram.Converters;
using Khoilegram.Logs;
using Khoilegram.Services;
using Khoilegram.ViewModels;
using Windows.Foundation;
using Windows.UI;
using Windows.UI.Composition;
using Windows.UI.Text;
using Windows.UI.ViewManagement;
using Windows.UI.Xaml;
using Windows.UI.Xaml.Controls;
using Windows.UI.Xaml.Documents;
using Windows.UI.Xaml.Hosting;
using Windows.UI.Xaml.Media;
using Point = Windows.Foundation.Point;

namespace Khoilegram.Controls.Messages
{
    public sealed partial class MessageBubble : StackPanel
    {
        private MessageViewModel _message;

        private bool _placeholder;
        private bool _placeholderVertical;
        private double _maxWidth;

        private string _query;
        private bool _hasSearchHighlight;
        private object _contextMenuHighlight;
        private Theme _layoutTheme;
        private double _messageFontSize;

        public MessageBubble()
        {
            InitializeComponent();
            if (!ApiInfo.IsFullExperience)
            {
                Message.IsTextSelectionEnabled = false;
            }

            _messageFontSize = Theme.Current?.MessageFontSize ?? Theme.DefaultMessageFontSize;
            Loaded += (sender, args) =>
            {
                if (_layoutTheme != null) return;
                _layoutTheme = Theme.Current;
                if (_layoutTheme != null)
                {
                    _layoutTheme.MessageSizeChanged += OnMessageSizeChanged;
                }
                ApplyMessageSize();
            };
            Unloaded += (sender, args) =>
            {
                if (_layoutTheme == null) return;
                _layoutTheme.MessageSizeChanged -= OnMessageSizeChanged;
                _layoutTheme = null;
            };
        }

        private void OnMessageSizeChanged(object sender, EventArgs e)
        {
            ApplyMessageSize();
        }

        private void ApplyMessageSize()
        {
            var size = Theme.Current?.MessageFontSize ?? Theme.DefaultMessageFontSize;
            if (size == _messageFontSize) return;

            if (_message == null || Span.FontSize == _messageFontSize)
            {
                Span.FontSize = size;
            }

            _messageFontSize = size;
            Media.Child?.InvalidateMeasure();
            InvalidateMeasure();
        }
        public void UpdateQuery(string text)
        {
            if (string.Equals(_query, text, StringComparison.Ordinal))
            {
                return;
            }

            _query = text;
            if (_message == null)
            {
                return;
            }

            if (_hasSearchHighlight)
            {
                UpdateMessageText(_message);
            }
            else
            {
                ApplySearchHighlights();
            }
        }

        public void UpdateKnockout(double top, double bottom)
        {
            var gradient = ContentPanel.Background as LinearGradientBrush;
            if (gradient == null)
            {
                ContentPanel.Background = gradient = new LinearGradientBrush();
                //gradient.GradientStops.Add(new GradientStop { Color = Color.FromArgb(0xFF, 0xF0, 0xFD, 0xDF), Offset = 0 });
                //gradient.GradientStops.Add(new GradientStop { Color = Color.FromArgb(0xFF, 0xF8, 0xEA, 0x8F), Offset = 1 });
                gradient.GradientStops.Add(new GradientStop { Color =Color.FromArgb(0xff, 0xea, 0x27, 0x39), Offset = 0d / 6d });
                gradient.GradientStops.Add(new GradientStop { Color =Color.FromArgb(0xff, 0xdb, 0x3a, 0xd2), Offset = 1d / 6d });
                gradient.GradientStops.Add(new GradientStop { Color =Color.FromArgb(0xff, 0x30, 0x51, 0xe3), Offset = 2d / 6d });
                gradient.GradientStops.Add(new GradientStop { Color =Color.FromArgb(0xff, 0x49, 0xc5, 0xed), Offset = 3d / 6d });
                gradient.GradientStops.Add(new GradientStop { Color =Color.FromArgb(0xff, 0x80, 0xc8, 0x64), Offset = 4d / 6d });
                gradient.GradientStops.Add(new GradientStop { Color =Color.FromArgb(0xff, 0xfc, 0xde, 0x65), Offset = 5d / 6d });
                gradient.GradientStops.Add(new GradientStop { Color =Color.FromArgb(0xff, 0xfc, 0x96, 0x4d), Offset = 6d / 6d });
            }

            gradient.StartPoint = new Point(0, top);
            gradient.EndPoint = new Point(0, bottom);
        }

        public void UpdateMessage(MessageViewModel message)
        {
            UpdateMessage(message, _query);
        }

        public void UpdateMessage(MessageViewModel message, string query)
        {
            if (_contextMenuHighlight != null && !ReferenceEquals(_message, message))
            {
                ClearContextHighlight(_contextMenuHighlight);
            }

            _message = message;
#if MODERN_TDLIB
            // Mobile uses the long-press selection dialog instead of selection handles on every row.
            if (ApiInfo.IsFullExperience)
            {
                Message.IsTextSelectionEnabled = message != null && message.GetChat()?.HasProtectedContent != true && message.CanBeSaved && !message.IsSecret() &&
                    (message.Content is MessageText || !string.IsNullOrEmpty(message.Content?.GetCaption()?.Text));
            }
#endif
            _query = message == null ? null : query;
            Tag = message;

            if (message != null)
            {
                UpdateAttach(message);
                UpdateMessageHeader(message);
                UpdateMessageReply(message);
                UpdateMessageContent(message);
                UpdateMessageInteractionInfo(message);

                Footer.UpdateMessage(message);
                Markup.Update(message, message.ReplyMarkup);
            }
            else
            {
                _hasSearchHighlight = false;
                ClearBands();
                Span.Inlines.Clear();
                Media.Child = null;
                Reactions.Children.Clear();
                Reactions.Visibility = Visibility.Collapsed;
                ForwardPanel.Visibility = Visibility.Collapsed;
                ForwardAvatar.Source = null;
                ForwardName.Inlines.Clear();
            }

            if (_highlight != null)
            {
                _highlight.StopAnimation("Opacity");
                _highlight.Opacity = 0;
            }
        }

        internal void ShowContextHighlight(object menu)
        {
            var outline = (Border)FindName(nameof(ContextOutline));
            var padding = ContentPanel.Padding;
            outline.Margin = new Thickness(-padding.Left, -padding.Top, -padding.Right, -padding.Bottom);
            outline.CornerRadius = ContentPanel.CornerRadius;
            outline.Visibility = Visibility.Visible;
            _contextMenuHighlight = menu;
        }

        internal void ClearContextHighlight(object menu)
        {
            if (ReferenceEquals(_contextMenuHighlight, menu))
            {
                _contextMenuHighlight = null;
                ContextOutline.Visibility = Visibility.Collapsed;
            }
        }

        public string GetAutomationName()
        {
            if (_message == null)
            {
                return null;
            }

            return UpdateAutomation(_message);
        }

        public string UpdateAutomation(MessageViewModel message)
        {
            var chat = message.GetChat();
            var content = message.GeneratedContent ?? message.Content;
            
            var title = string.Empty;
            var senderBot = false;

            if (message.IsSaved())
            {
                title = message.ProtoService.GetTitle(message.ForwardInfo);
            }
            else if (chat.Type is ChatTypeBasicGroup || chat.Type is ChatTypeSupergroup supergroup && !supergroup.IsChannel)
            {
                if (message.IsOutgoing)
                {
                    title = null;
                }
                else if (message.ProtoService.TryGetUser(message.SenderId, out User senderUser))
                {
                    senderBot = senderUser.Type is UserTypeBot;
                    title = senderUser.GetFullName();
                }
                else if (message.ProtoService.TryGetChat(message.SenderId, out Chat senderChat))
                {
                    title = message.ProtoService.GetTitle(senderChat);
                }
            }

            var builder = new StringBuilder();
            if (title?.Length > 0)
            {
                builder.AppendLine($"{title}. ");
            }

            if (message.ReplyToMessage != null)
            {
                if (message.ProtoService.TryGetUser(message.ReplyToMessage.SenderId, out User replyUser))
                {
                    builder.AppendLine($"{Strings.Resources.AccDescrReplying} {replyUser.GetFullName()}. ");
                }
                else if (message.ProtoService.TryGetChat(message.ReplyToMessage.SenderId, out Chat replyChat))
                {
                    builder.AppendLine($"{Strings.Resources.AccDescrReplying} {message.ProtoService.GetTitle(replyChat)}. ");
                }
            }

            builder.Append(Automation.GetSummary(message.ProtoService, message.Get(), true));

            if (message.AuthorSignature.Length > 0)
            {
                builder.Append($"{message.AuthorSignature}, ");
            }

            if (message.EditDate != 0 && message.ViaBotUserId == 0 && !senderBot && !(message.ReplyMarkup is ReplyMarkupInlineKeyboard))
            {
                builder.Append($"{Strings.Resources.EditedMessage}, ");
            }

            var date = string.Format(Strings.Resources.TodayAtFormatted, BindConvert.Current.ShortTime.Format(Utils.UnixTimestampToDateTime(message.Date)));
            if (message.IsOutgoing)
            {
                builder.Append(string.Format(Strings.Resources.AccDescrSentDate, date));
            }
            else
            {
                builder.Append(string.Format(Strings.Resources.AccDescrReceivedDate, date));
            }

            builder.Append(". ");

            var maxId = 0L;
            if (chat != null)
            {
                maxId = chat.LastReadOutboxMessageId;
            }

            if (message.SendingState is MessageSendingStateFailed)
            {
            }
            else if (message.SendingState is MessageSendingStatePending)
            {
            }
            else if (message.Id <= maxId)
            {
                builder.Append(Strings.Resources.AccDescrMsgRead);
            }
            else
            {
                builder.Append(Strings.Resources.AccDescrMsgUnread);
            }

            builder.Append(".");

            return builder.ToString();
        }

        public void UpdateAttach(MessageViewModel message, bool wide = false)
        {
            //var topLeft = 15d;
            //var topRight = 15d;
            //var bottomRight = 15d;
            //var bottomLeft = 15d;
            var radius = SettingsService.Current.Appearance.BubbleRadius;
            var small = radius < 4 ? radius : 4;

            var topLeft = radius;
            var topRight = radius;
            var bottomRight = radius;
            var bottomLeft = radius;

            if (message.IsOutgoing && !wide)
            {
                if (message.IsFirst && message.IsLast)
                {
                    bottomRight = Math.Min(radius, 8);
                }
                else if (message.IsFirst)
                {
                    bottomRight = small;
                }
                else if (message.IsLast)
                {
                    topRight = small;
                    bottomRight = Math.Min(radius, 8);
                }
                else
                {
                    topRight = small;
                    bottomRight = small;
                }
            }
            else
            {
                if (message.IsFirst && message.IsLast)
                {
                    bottomLeft = Math.Min(radius, 8);
                }
                else if (message.IsFirst)
                {
                    bottomLeft = small;
                }
                else if (message.IsLast)
                {
                    topLeft = small;
                    bottomLeft = Math.Min(radius, 8);
                }
                else
                {
                    topLeft = small;
                    bottomLeft = small;
                }
            }

            var content = message.GeneratedContent ?? message.Content;
            if (message.ReplyMarkup is ReplyMarkupInlineKeyboard)
            {
                if (content is MessageSticker || content is MessageDice || content is MessageVideoNote || content is MessageBigEmoji)
                {
                    ContentPanel.CornerRadius = new CornerRadius();
                }
                else
                {
                    ContentPanel.CornerRadius = new CornerRadius(topLeft, topRight, small, small);
                }

                if (Markup != null)
                {
                    Markup.CornerRadius = new CornerRadius(small, small, bottomRight, bottomLeft);
                }
            }
            else if (content is MessageSticker || content is MessageDice || content is MessageVideoNote || content is MessageBigEmoji)
            {
                ContentPanel.CornerRadius = new CornerRadius();
            }
            else
            {
                ContentPanel.CornerRadius = new CornerRadius(topLeft, topRight, bottomRight, bottomLeft);
            }

            Margin = new Thickness(0, message.IsFirst ? 2 : 1, 0, message.IsLast ? 2 : 1);


            //UpdateMessageContent(message, true);
        }

        public void UpdateMessageReply(MessageViewModel message)
        {
            if (Reply == null && message.ReplyToMessageId != 0 && message.ReplyToMessageState != ReplyToMessageState.Hidden)
            {
                FindName("Reply");
            }

            if (Reply != null)
            {
                Reply.UpdateMessageReply(message);
            }
        }

        public void UpdateMessageHeader(MessageViewModel message)
        {
            var paragraph = HeaderLabel;
            var admin = AdminLabel;
            var parent = Header;

            paragraph.Inlines.Clear();
            ForwardPanel.Visibility = Visibility.Collapsed;
            ForwardAvatar.Source = null;
            ForwardAvatar.Visibility = Visibility.Collapsed;
            ForwardName.Inlines.Clear();

            if (message == null)
            {
                return;
            }

            var chat = message.GetChat();
            var content = message.GeneratedContent ?? message.Content;

            var singleLargeEmoji = SettingsService.Current.IsLargeEmojiEnabled && content is MessageText mt && Emoji.TryCountEmojis(mt.Text.Text, out int emojiCount, 3) && emojiCount > 0;
            var sticker = content is MessageSticker;
            var light = singleLargeEmoji || sticker || content is MessageDice || content is MessageVideoNote || content is MessageBigEmoji;
            var shown = false;

            if (!light && message.IsFirst && !message.IsOutgoing && !message.IsChannelPost && (chat.Type is ChatTypeBasicGroup || chat.Type is ChatTypeSupergroup))
            {
                if (message.IsSaved())
                {
                    var title = string.Empty;
                    var foreground = default(SolidColorBrush);

                    if (message.ForwardInfo?.Origin is MessageForwardOriginUser fromUser)
                    {
                        title = message.ProtoService.GetUser(fromUser.SenderUserId)?.GetFullName();
                        foreground = PlaceholderHelper.GetBrush(fromUser.SenderUserId);
                    }
                    else if (message.ForwardInfo?.Origin is MessageForwardOriginChat fromChat)
                    {
                        title = message.ProtoService.GetTitle(message.ProtoService.GetChat(fromChat.SenderChatId));
                    }
                    else if (message.ForwardInfo?.Origin is MessageForwardOriginChannel fromChannel)
                    {
                        title = message.ProtoService.GetTitle(message.ProtoService.GetChat(fromChannel.ChatId));
                    }
                    else if (message.ForwardInfo?.Origin is MessageForwardOriginMessageImport fromImport)
                    {
                        title = fromImport.SenderName;
                    }
                    else if (message.ForwardInfo?.Origin is MessageForwardOriginHiddenUser fromHiddenUser)
                    {
                        title = fromHiddenUser.SenderName;
                    }

                    var hyperlink = new Hyperlink();
                    hyperlink.Inlines.Add(new Run { Text = title ?? string.Empty });
                    hyperlink.UnderlineStyle = UnderlineStyle.None;
                    hyperlink.Click += (s, args) => FwdFrom_Click(message);

                    if (foreground != null)
                    {
                        hyperlink.Foreground = foreground;
                    }

                    paragraph.Inlines.Add(hyperlink);
                    shown = true;
                }
                else if (message.ProtoService.TryGetUser(message.SenderId, out User senderUser))
                {
                    var hyperlink = new Hyperlink();
                    hyperlink.Inlines.Add(new Run { Text = senderUser.GetFullName() });
                    hyperlink.UnderlineStyle = UnderlineStyle.None;
                    hyperlink.Foreground = PlaceholderHelper.GetBrush(senderUser.Id);
                    hyperlink.Click += (s, args) => From_Click(message);

                    paragraph.Inlines.Add(hyperlink);
                    shown = true;
                }
                else if (message.ProtoService.TryGetChat(message.SenderId, out Chat senderChat))
                {
                    var hyperlink = new Hyperlink();
                    hyperlink.Inlines.Add(new Run { Text = senderChat.Title });
                    hyperlink.UnderlineStyle = UnderlineStyle.None;
                    hyperlink.Foreground = PlaceholderHelper.GetBrush(senderChat.Id);
                    hyperlink.Click += (s, args) => From_Click(message);

                    paragraph.Inlines.Add(hyperlink);
                    shown = true;
                }
            }
            else if (!light && message.IsChannelPost && chat.Type is ChatTypeSupergroup && string.IsNullOrEmpty(message.ForwardInfo?.PublicServiceAnnouncementType))
            {
                var hyperlink = new Hyperlink();
                hyperlink.Inlines.Add(new Run { Text = message.ProtoService.GetTitle(chat) });
                hyperlink.UnderlineStyle = UnderlineStyle.None;
                //hyperlink.Foreground = Convert.Bubble(message.ChatId);
                hyperlink.Click += (s, args) => From_Click(message);

                paragraph.Inlines.Add(hyperlink);
                shown = false;
            }
            else if (!light && message.IsFirst && message.IsSaved())
            {
                var title = string.Empty;
                var foreground = default(SolidColorBrush);

                if (message.ForwardInfo?.Origin is MessageForwardOriginUser fromUser)
                {
                    title = message.ProtoService.GetUser(fromUser.SenderUserId)?.GetFullName();
                    foreground = PlaceholderHelper.GetBrush(fromUser.SenderUserId);
                }
                else if (message.ForwardInfo?.Origin is MessageForwardOriginChat fromChat)
                {
                    title = message.ProtoService.GetTitle(message.ProtoService.GetChat(fromChat.SenderChatId));
                }
                else if (message.ForwardInfo?.Origin is MessageForwardOriginChannel fromChannel)
                {
                    title = message.ProtoService.GetTitle(message.ProtoService.GetChat(fromChannel.ChatId));
                }
                else if (message.ForwardInfo?.Origin is MessageForwardOriginMessageImport fromImport)
                {
                    title = fromImport.SenderName;
                }
                else if (message.ForwardInfo?.Origin is MessageForwardOriginHiddenUser fromHiddenUser)
                {
                    title = fromHiddenUser.SenderName;
                }

                var hyperlink = new Hyperlink();
                hyperlink.Inlines.Add(new Run { Text = title ?? string.Empty });
                hyperlink.UnderlineStyle = UnderlineStyle.None;
                hyperlink.Click += (s, args) => FwdFrom_Click(message);

                if (foreground != null)
                {
                    hyperlink.Foreground = foreground;
                }

                paragraph.Inlines.Add(hyperlink);
                shown = true;
            }

            if (shown)
            {
                var title = message.Delegate.GetAdminTitle(message);
                if (title != null)
                {
                    if (admin != null && !message.IsOutgoing)
                    {
                        paragraph.Inlines.Add(new Run { Text = " " + title, Foreground = null });
                    }
                }
                else if (message.ForwardInfo != null && !message.IsChannelPost)
                {
                    paragraph.Inlines.Add(new Run { Text = " " + Strings.Resources.DiscussChannel, Foreground = null });
                }
            }

            var forward = false;

            if (message.ForwardInfo != null && !message.IsSaved())
            {
                if (paragraph.Inlines.Count > 0)
                {
                    paragraph.Inlines.Add(new LineBreak());
                }

                if (!string.IsNullOrEmpty(message.ForwardInfo.PublicServiceAnnouncementType))
                {
                    var type = LocaleService.Current.GetString("PsaMessage_" + message.ForwardInfo.PublicServiceAnnouncementType);
                    if (type.Length > 0)
                    {
                        paragraph.Inlines.Add(new Run { Text = type, FontWeight = FontWeights.Normal });
                    }
                    else
                    {
                        paragraph.Inlines.Add(new Run { Text = Strings.Resources.PsaMessageDefault, FontWeight = FontWeights.Normal });
                    }

                    FindName(nameof(PsaInfo));
                    PsaInfo.Visibility = Visibility.Visible;
                }
                else
                {
                    paragraph.Inlines.Add(new Run { Text = Strings.Resources.ForwardedMessage, FontWeight = FontWeights.Normal });

                    if (PsaInfo != null)
                    {
                        PsaInfo.Visibility = Visibility.Collapsed;
                    }
                }

                var title = string.Empty;
                var bold = true;
                ImageSource forwardAvatar = null;

                if (message.ForwardInfo?.Origin is MessageForwardOriginUser fromUser)
                {
                    var user = message.ProtoService.GetUser(fromUser.SenderUserId);
                    title = user?.GetFullName();
                    if (user != null)
                    {
                        forwardAvatar = PlaceholderHelper.GetUser(message.ProtoService, user, 18);
                    }
                }
                else if (message.ForwardInfo?.Origin is MessageForwardOriginChat fromChat)
                {
                    var forwardChat = message.ProtoService.GetChat(fromChat.SenderChatId);
                    title = message.ProtoService.GetTitle(forwardChat);
                    if (forwardChat != null)
                    {
                        forwardAvatar = PlaceholderHelper.GetChat(message.ProtoService, forwardChat, 18);
                    }
                }
                else if (message.ForwardInfo?.Origin is MessageForwardOriginChannel fromChannel)
                {
                    var forwardChat = message.ProtoService.GetChat(fromChannel.ChatId);
                    title = message.ProtoService.GetTitle(forwardChat);
                    if (forwardChat != null)
                    {
                        forwardAvatar = PlaceholderHelper.GetChat(message.ProtoService, forwardChat, 18);
                    }
                }
                else if (message.ForwardInfo?.Origin is MessageForwardOriginHiddenUser fromHiddenUser)
                {
                    title = fromHiddenUser.SenderName;
                    bold = false;
                }

                var headerBrush = light ? new SolidColorBrush(Colors.White) : GetBrush("MessageHeaderForegroundBrush");
                ForwardPrefix.Foreground = headerBrush;
                ForwardPrefix.Text = Strings.Resources.From + " ";
                ForwardName.Foreground = headerBrush;

                if (forwardAvatar != null)
                {
                    ForwardAvatar.Source = forwardAvatar;
                    ForwardAvatar.Visibility = Visibility.Visible;
                }

                var hyperlink = new Hyperlink();
                hyperlink.Inlines.Add(new Run { Text = title ?? string.Empty, FontWeight = bold ? FontWeights.SemiBold : FontWeights.Normal });
                hyperlink.UnderlineStyle = UnderlineStyle.None;
                hyperlink.Foreground = headerBrush;
                hyperlink.Click += (s, args) => FwdFrom_Click(message);

                ForwardName.Inlines.Add(hyperlink);
                ForwardPanel.Visibility = Visibility.Visible;
                forward = true;
            }
            else if (PsaInfo != null)
            {
                PsaInfo.Visibility = Visibility.Collapsed;
            }

            //if (message.HasViaBotId && message.ViaBot != null && !message.ViaBot.IsDeleted && message.ViaBot.HasUsername)
            var viaBot = message.ProtoService.GetUser(message.ViaBotUserId);
            if (viaBot != null && viaBot.Type is UserTypeBot && !string.IsNullOrEmpty(viaBot.GetUsername()))
            {
                var hyperlink = new Hyperlink();
                hyperlink.Inlines.Add(new Run { Text = (forward || paragraph.Inlines.Count > 0) ? " via @" : "via @", FontWeight = FontWeights.Normal });
                hyperlink.Inlines.Add(new Run { Text = viaBot.GetUsername() });
                hyperlink.UnderlineStyle = UnderlineStyle.None;
                hyperlink.Foreground = light ? new SolidColorBrush(Colors.White) : GetBrush("MessageHeaderForegroundBrush");
                hyperlink.Click += (s, args) => ViaBot_Click(message);

                if (forward)
                {
                    ForwardName.Inlines.Add(hyperlink);
                }
                else if (paragraph.Inlines.Count > 0)
                {
                    paragraph.Inlines.Insert(1, hyperlink);
                }
                else
                {
                    paragraph.Inlines.Add(hyperlink);
                }
            }

            if (paragraph.Inlines.Count > 0 || forward)
            {
                var title = message.Delegate.GetAdminTitle(message);
                if (admin != null && shown && !message.IsOutgoing && message.Delegate != null && !string.IsNullOrEmpty(title))
                {
                    admin.Visibility = Visibility.Visible;
                    admin.Text = title;
                }
                else if (admin != null && shown && !message.IsChannelPost && message.SenderId is MessageSenderChat && message.ForwardInfo != null)
                {
                    admin.Visibility = Visibility.Visible;
                    admin.Text = Strings.Resources.DiscussChannel;
                }
                else if (admin != null)
                {
                    admin.Visibility = Visibility.Collapsed;
                }

                if (paragraph.Inlines.Count > 0)
                {
                    paragraph.Inlines.Add(new Run { Text = " " });
                    paragraph.Visibility = Visibility.Visible;
                }
                else
                {
                    paragraph.Visibility = Visibility.Collapsed;
                }
                parent.Visibility = Visibility.Visible;
            }
            else
            {
                if (admin != null)
                {
                    admin.Visibility = Visibility.Collapsed;
                }

                paragraph.Visibility = Visibility.Collapsed;
                parent.Visibility = (message.ReplyToMessageId != 0 && message.ReplyToMessageState != ReplyToMessageState.Hidden) ? Visibility.Visible : Visibility.Collapsed;
            }
        }

        private void ViaBot_Click(MessageViewModel message)
        {
            message.Delegate.OpenViaBot(message.ViaBotUserId);
        }

        private void FwdFrom_Click(MessageViewModel message)
        {
            if (message.ForwardInfo?.Origin is MessageForwardOriginUser fromUser)
            {
                message.Delegate.OpenUser(fromUser.SenderUserId);
            }
            else if (message.ForwardInfo?.Origin is MessageForwardOriginChat fromChat)
            {
                message.Delegate.OpenChat(fromChat.SenderChatId, true);
            }
            else if (message.ForwardInfo?.Origin is MessageForwardOriginChannel fromChannel)
            {
                // TODO: verify if this is sufficient
                message.Delegate.OpenChat(fromChannel.ChatId, fromChannel.MessageId);
            }
            else if (message.ForwardInfo?.Origin is MessageForwardOriginHiddenUser fromHiddenUser)
            {
                Window.Current.ShowTeachingTip(HeaderLabel, Strings.Resources.HidAccount);
                //await MessagePopup.ShowAsync(Strings.Resources.HidAccount, Strings.Resources.AppName, Strings.Resources.OK);
            }
        }

        private void From_Click(MessageViewModel message)
        {
            if (message.ProtoService.TryGetChat(message.SenderId, out Chat senderChat))
            {
                if (senderChat.Type is ChatTypeSupergroup supergroup && supergroup.IsChannel)
                {
                    message.Delegate.OpenChat(senderChat.Id);
                }
                else
                {
                    message.Delegate.OpenChat(senderChat.Id, true);
                }
            }
            else if (message.SenderId is MessageSenderUser senderUser)
            {
                message.Delegate.OpenUser(senderUser.UserId);
            }
        }

        public void UpdateMessageState(MessageViewModel message)
        {
            Footer.UpdateMessageState(message);
        }

        public void UpdateMessageEdited(MessageViewModel message)
        {
            Footer.UpdateMessageEdited(message);
            Markup.Update(message, message.ReplyMarkup);
        }

        public void UpdateMessageIsPinned(MessageViewModel message)
        {
            Footer.UpdateMessageIsPinned(message);
        }

        public void UpdateMessageInteractionInfo(MessageViewModel message)
        {
            var info = message.InteractionInfo?.ReplyInfo;
#if MODERN_TDLIB
            if (info != null && message.IsChannelPost && !message.HasMessageProperties)
            {
                LoadThreadAvailability(message);
            }

            if (info == null || !message.IsChannelPost || !message.HasMessageProperties || !message.CanGetMessageThread)
#else
            if (info == null || !message.IsChannelPost || !message.CanGetMessageThread)
#endif
            {
                if (Thread != null)
                {
                    Thread.Visibility = Visibility.Collapsed;
                }
            }
            else
            {
                if (Thread == null)
                {
                    FindName(nameof(Thread));
                    UpdateLightLayout();
                }

                RecentRepliers.Children.Clear();

                foreach (var sender in info.RecentReplierIds)
                {
                    var picture = new ProfilePicture();
                    picture.Width = 24;
                    picture.Height = 24;
                    picture.IsEnabled = false;

                    if (message.ProtoService.TryGetUser(sender, out User user))
                    {
                        picture.Source = PlaceholderHelper.GetUser(message.ProtoService, user, 24);
                    }
                    else if (message.ProtoService.TryGetChat(sender, out Chat chat))
                    {
                        picture.Source = PlaceholderHelper.GetChat(message.ProtoService, chat, 24);
                    }

                    if (RecentRepliers.Children.Count > 0)
                    {
                        picture.Margin = new Thickness(-10, 0, 0, 0);
                    }

                    Canvas.SetZIndex(picture, -RecentRepliers.Children.Count);
                    RecentRepliers.Children.Add(picture);
                }

                ThreadGlyph.Visibility = RecentRepliers.Children.Count > 0
                    ? Visibility.Collapsed
                    : Visibility.Visible;

                ThreadLabel.Text = info.ReplyCount > 0
                    ? Locale.Declension("Comments", info.ReplyCount)
                    : Strings.Resources.LeaveAComment;

                Thread.Visibility = Visibility.Visible;
            }

            UpdateMessageReactions(message);
            Footer.UpdateMessageInteractionInfo(message);
        }

#if MODERN_TDLIB
        private async void LoadThreadAvailability(MessageViewModel message)
        {
            if (await message.LoadMessagePropertiesAsync() && _message == message)
            {
                UpdateMessageInteractionInfo(message);
            }
        }
#endif

        public void UpdateMessageContentOpened(MessageViewModel message)
        {
            if (Media.Child is IContentWithFile content && content.IsValid(message.GeneratedContent ?? message.Content, true))
            {
                content.UpdateMessageContentOpened(message);
            }
        }

        public void UpdateMessageContent(MessageViewModel message, bool padding = false)
        {
            string display = null;

            //if (message == null || message.Media == null || message.Media is TLMessageMediaEmpty || empty)
            var content = message.GeneratedContent ?? message.Content;
            if (content is MessageText text && text.WebPage == null)
            {
                display = text.Text.Text;

                Media.Margin = new Thickness(0);
                _placeholder = true;
                var singleLargeEmoji = SettingsService.Current.IsLargeEmojiEnabled && content is MessageText mt && Emoji.TryCountEmojis(mt.Text.Text, out int emojiCount, 3) && emojiCount > 0;
                if (singleLargeEmoji)
                    FooterToLightMedia(message.IsOutgoing && !message.IsChannelPost);
                else
                    FooterToNormal();
                Grid.SetRow(Footer, 2);
                Grid.SetRow(Message, 2);
            }
#if MODERN_TDLIB
            else if (content is MessageRichMessage richLayout)
            {
                Media.Margin = new Thickness(0);
                _placeholder = true;
                FooterToNormal();
                var endsWithDocument = richLayout.Message?.Blocks != null
                    && richLayout.Message.Blocks.Count > 0
                    && richLayout.Message.Blocks[richLayout.Message.Blocks.Count - 1] is PageBlockDocument;
                Grid.SetRow(Footer, endsWithDocument ? 4 : 2);
                Grid.SetRow(Message, 2);
            }
#endif
            else if (IsFullMedia(content))
            {
                var left = -10;
                var top = -4;
                var right = -10;
                var bottom = -6;

                var chat = message.GetChat();
                if (message.IsFirst && !message.IsOutgoing && !message.IsChannelPost && (chat.Type is ChatTypeBasicGroup || chat.Type is ChatTypeSupergroup))
                {
                    top = 4;
                }
                if (message.IsFirst && message.IsSaved())
                {
                    top = 4;
                }
                if ((message.ForwardInfo != null && !message.IsSaved()) || message.ViaBotUserId != 0 || (message.ReplyToMessageId != 0 && message.ReplyToMessageState != ReplyToMessageState.Hidden) || message.IsChannelPost)
                {
                    top = 4;
                }

                var caption = content is MessageVenue || content.HasCaption();
                if (caption)
                {
                    FooterToNormal();
                    bottom = 4;
                }
                else if (content is MessageCall || (content is MessageLocation location && location.GetLivePeriod() > 0 && BindConvert.Current.DateTime(message.Date + location.GetLivePeriod()) > DateTime.Now))
                {
                    FooterToHidden();
                }
                else
                {
                    FooterToMedia();
                }

                Media.Margin = new Thickness(left, top, right, bottom);
                _placeholder = caption;
                Grid.SetRow(Footer, caption ? 4 : 3);
                Grid.SetRow(Message, caption ? 4 : 2);
            }
            else if (content is MessageSticker || content is MessageDice || content is MessageVideoNote || content is MessageBigEmoji)
            { //TODO: Test new stuff => I left out the XAML-changes of this commit!
            //    ContentPanel.Padding = new Thickness(0);
            //    Media.Margin = new Thickness(0);

            //    if (message.IsOutgoing && !message.IsChannelPost)
            //    {
            //        FooterToLightMedia(true);
            //        Grid.SetRow(Footer, 3);
            //        Grid.SetRow(Message, 2);
            //        Panel.Placeholder = false;
            //    }
            //    else
            //    {
            //        FooterToLightMedia(false);
            //        Grid.SetRow(Footer, content is MessageBigEmoji ? 2 : 3);
            //        Grid.SetRow(Message, 2);
            //        Panel.Placeholder = content is MessageBigEmoji;
            //    }
            //}
                Media.Margin = new Thickness(-10, -4, -10, -6);
                _placeholder = false;
                FooterToLightMedia(message.IsOutgoing && !message.IsChannelPost);
                Grid.SetRow(Footer, 3);
                Grid.SetRow(Message, 2);
            }
            else if ((content is MessageText webPage && webPage.WebPage != null) || content is MessageGame || (content is MessageContact contact && !string.IsNullOrEmpty(contact.Contact.Vcard)))
            {
                Media.Margin = new Thickness(0);
                _placeholder = false;
                FooterToNormal();
                Grid.SetRow(Footer, 4);
                Grid.SetRow(Message, 2);
            }
#if MODERN_TDLIB
            else if (content is MessageChecklist)
            {
                Media.Margin = new Thickness(0);
                _placeholder = false;
                FooterToNormal();
                Grid.SetRow(Footer, 4);
                Grid.SetRow(Message, 2);
            }
#endif
            else if (content is MessagePoll)
            {
                Media.Margin = new Thickness(0);
                _placeholder = false;
                FooterToNormal();
                Grid.SetRow(Footer, 3);
                Grid.SetRow(Message, 2);
            }
            else if (content is MessageInvoice invoice)
            {
                var caption = invoice.GetPhoto() == null;

                Media.Margin = new Thickness(0);
                _placeholder = caption;
                FooterToNormal();
                Grid.SetRow(Footer, caption ? 3 : 4);
                Grid.SetRow(Message, 2);
            }
            else if (content is MessageAudio)
            {
                // Audio cards are compact (about one toolbar row high). Placing the footer
                // in the media row overlays its duration/title and reactions on imported
                // channel audio. Give the footer its own row, as with web previews and games.
                var caption = content.HasCaption();
                Media.Margin = new Thickness(0, 4, 0, 4);
                _placeholder = caption;
                FooterToNormal();
                Grid.SetRow(Footer, 4);
                Grid.SetRow(Message, caption ? 4 : 2);
            }
            else /*if (IsInlineMedia(message.Media))*/
            {
                var caption = content.HasCaption();
                //if (message.Media is ITLMessageMediaCaption captionMedia)
                //{
                //    display = captionMedia.Caption;
                //    caption = !string.IsNullOrWhiteSpace(captionMedia.Caption);
                //}

                if (content is MessageCall)
                {
                    FooterToHidden();
                }
                else
                {
                    FooterToNormal();
                }

                Media.Margin = new Thickness(0, 4, 0, caption ? 8 : 2);
                _placeholder = caption;
                Grid.SetRow(Footer, caption ? 4 : 3);
                Grid.SetRow(Message, caption ? 4 : 2);
            }

            //if (display != null)
            //{
            //    var direction = NativeUtils.GetDirectionality(display);
            //    if (direction == 2)
            //    {
            //        Message.FlowDirection = FlowDirection.RightToLeft;
            //        Footer.HorizontalAlignment = HorizontalAlignment.Left;
            //    }
            //    else
            //    {
            //        Message.FlowDirection = FlowDirection.LeftToRight;
            //        Footer.HorizontalAlignment = HorizontalAlignment.Right;
            //    }
            //}

            if (padding)
            {
                return;
            }

            UpdateMessageText(message);

            if (Media.Child is IContent media && media.IsValid(content, true))
            {
                media.UpdateMessage(message);
            }
            else
            {
                if (content is MessageText textMessage && textMessage.WebPage != null)
                {
                    if (textMessage.WebPage.IsSmallPhoto())
                    {
                        Media.Child = new WebPageSmallPhotoContent(message);
                    }
                    else
                    {
                        Media.Child = new WebPageContent(message);
                    }
                }
                else if (content is MessageAlbum)
                {
                    Media.Child = new AlbumContent(message);
                }
                else if (content is MessageAnimation)
                {
                    Media.Child = new AnimationContent(message);
                }
                else if (content is MessageAudio)
                {
                    Media.Child = new AudioContent(message);
                }
                else if (content is MessageCall)
                {
                    Media.Child = new CallContent(message);
                }
                else if (content is MessageContact)
                {
                    Media.Child = new ContactContent(message);
                }
                else if (content is MessageDice)
                {
                    Media.Child = new DiceContent(message);
                }
                else if (content is MessageDocument)
                {
                    Media.Child = new DocumentContent(message);
                }
                else if (content is MessageGame)
                {
                    Media.Child = new GameContent(message);
                }
                else if (content is MessageInvoice invoice)
                {
                    if (invoice.GetPhoto() == null)
                    {
                        Media.Child = new InvoiceContent(message);
                    }
                    else
                    {
                        Media.Child = new InvoicePhotoContent(message);
                    }
                }
                else if (content is MessageLocation)
                {
                    Media.Child = new LocationContent(message);
                }
                else if (content is MessagePhoto)
                {
                    Media.Child = new PhotoContent(message);
                }
#if MODERN_TDLIB
                else if (content is MessageChecklist)
                {
                    Media.Child = new ChecklistContent(message);
                }
#endif
                else if (content is MessagePoll)
                {
                    Media.Child = new PollContent(message);
                }
                else if (content is MessageSticker sticker)
                {
                    if (sticker.Sticker.GetIsAnimated())
                    {
                        Media.Child = new AnimatedStickerContent(message);
                    }
                    else
                    {
                        Media.Child = new StickerContent(message);
                    }
                }
                else if (content is MessageVenue)
                {
                    Media.Child = new VenueContent(message);
                }
                else if (content is MessageVideo)
                {
                    Media.Child = new VideoContent(message);
                }
                else if (content is MessageVideoNote)
                {
                    Media.Child = new VideoNoteContent(message);
                }
                else if (content is MessageVoiceNote)
                {
                    Media.Child = new VoiceNoteContent(message);
                }
                else
                {
                    Media.Child = null;
                }
            }
        }

        internal Border MediaPresenter => Media;

        public void UpdateFile(MessageViewModel message, File file)
        {
            if (Media.Child is IContentWithFile content)
            {
                content.UpdateFile(message, file);
            }

            if (Reply != null)
            {
                Reply.UpdateFile(message, file);
            }

#if MODERN_TDLIB
            if ((message.GeneratedContent ?? message.Content) is MessageRichMessage)
            {
                RichMessageRenderer.UpdateFile(Span, message, file);
            }
#endif
        }

        private void UpdateMessageText(MessageViewModel message)
        {
            ClearBands();
            Span.Inlines.Clear();

            var result = false;
            var adjust = false;

            var content = message.GeneratedContent ?? message.Content;
            if (content is MessageText text)
            {
                result = ReplaceEntities(message, Span, text.Text, out adjust);
            }
            else if (content is MessageAlbum album)
            {
                result = ReplaceEntities(message, Span, album.Caption, out adjust);
            }
            else if (content is MessageAnimation animation)
            {
                result = ReplaceEntities(message, Span, animation.Caption, out adjust);
            }
            else if (content is MessageAudio audio)
            {
                result = ReplaceEntities(message, Span, audio.Caption, out adjust);
            }
            else if (content is MessageDocument document)
            {
                result = ReplaceEntities(message, Span, document.Caption, out adjust);
            }
            else if (content is MessagePhoto photo)
            {
                result = ReplaceEntities(message, Span, photo.Caption, out adjust);
            }
            else if (content is MessageVideo video)
            {
                result = ReplaceEntities(message, Span, video.Caption, out adjust);
            }
            else if (content is MessageVoiceNote voiceNote)
            {
                result = ReplaceEntities(message, Span, voiceNote.Caption, out adjust);
            }
            else if (content is MessageUnsupported unsupported)
            {
                if (!message.IsSecret()) PushDiagnostics.Write("message.unsupported", "type=" + content?.GetType().Name);
                result = GetEntities(message, Span, Strings.Resources.UnsupportedMedia, out adjust);
#if MODERN_TDLIB
                if (!message.IsSecret() && message.Id > 0)
                {
                    Span.Inlines.Add(new LineBreak());
                    var retry = new Hyperlink { Foreground = GetBrush("MessageForegroundLinkBrush") };
                    retry.Inlines.Add(new Run { Text = Strings.Resources.Retry });
                    retry.Click += async (_, __) =>
                    {
                        if (!ReferenceEquals(_message, message)) return;
                        try
                        {
                            var response = await message.ProtoService.SendAsync(new GetMessage(message.ChatId, message.Id));
                            if (!ReferenceEquals(_message, message) || !(message.Content is MessageUnsupported)) return;
                            if (response is Telegram.Td.Api.Message fresh && fresh.Id == message.Id &&
                                fresh.ChatId == message.ChatId && fresh.Content != null && !(fresh.Content is MessageUnsupported))
                            {
                                message.Content = fresh.Content;
                                message.UpdateWith(fresh);
                                UpdateMessage(message);
                                return;
                            }
                        }
                        catch (Exception error) { PushDiagnostics.WriteException("message.retry_unsupported", error); }
                        if (ReferenceEquals(_message, message))
                            await MessagePopup.ShowAsync(Strings.Resources.UnsupportedMedia, Strings.Resources.AppName, Strings.Resources.OK);
                    };
                    Span.Inlines.Add(retry);
                    Span.Inlines.Add(new Run { Text = "   " });
                    var link = new Hyperlink { Foreground = GetBrush("MessageForegroundLinkBrush") };
                    link.Inlines.Add(new Run { Text = LocaleService.Current.GetString("Additional.OpenTelegramMessage") });
                    link.Click += async (_, __) => await OpenUnsupportedMessageAsync(message);
                    Span.Inlines.Add(link);
                }
#endif
            }
            else if (content is MessageVenue venue)
            {
                Span.Inlines.Add(new Run { Text = venue.Venue.Title, FontWeight = FontWeights.SemiBold });
                Span.Inlines.Add(new LineBreak());
                Span.Inlines.Add(new Run { Text = venue.Venue.Address });
                result = true;
            }
            else if (content is MessageBigEmoji bigEmoji)
            {
                Span.Inlines.Add(new Run { Text = bigEmoji.Text.Text, FontSize = 32 });
                result = true;
            }
#if MODERN_TDLIB
            else if (content is MessageRichMessage richMessage)
            {
                result = RichMessageRenderer.Render(message, Span, richMessage.Message, GetBrush("MessageForegroundLinkBrush"));
                var isRtl = richMessage.Message?.IsRtl == true;
                Message.FlowDirection = isRtl ? FlowDirection.RightToLeft : FlowDirection.LeftToRight;
                adjust = isRtl != (ApiInfo.FlowDirection == FlowDirection.RightToLeft);
            }
            else if (content is MessageAnimatedEmoji animatedEmoji)
            {
                // Safety net for the TDLib 1.8.66 content type: if ProcessEmojiAsync has not
                // already replaced this with a sticker or a MessageBigEmoji, draw the emoji
                // itself so the bubble is never rendered empty.
                Span.Inlines.Add(new Run { Text = animatedEmoji.Emoji ?? string.Empty, FontSize = 32 });
                result = true;
            }
            else if (content is MessageLiveLocation)
            {
                result = GetEntities(message, Span, Strings.Resources.AttachLiveLocation, out adjust);
            }
            else if (content is MessageStory sharedStory)
            {
                var storyLink = new Hyperlink { Foreground = GetBrush("MessageForegroundLinkBrush") };
                storyLink.Inlines.Add(new Run { Text = content.ModernSummary() });
                storyLink.Click += async (_, __) =>
                {
                    if (!ReferenceEquals(_message, message)) return;
                    var owner = message.ProtoService.GetChat(sharedStory.StoryPosterChatId);
                    if (owner != null && sharedStory.StoryId > 0)
                        await Khoilegram.Views.Popups.ProfileStoriesPopup.OpenAsync(message.ProtoService, owner, sharedStoryId: sharedStory.StoryId);
                    else if (!message.IsSecret())
                        await OpenUnsupportedMessageAsync(message);
                };
                Span.Inlines.Add(storyLink);
                result = true;
            }
            else if (content.ModernSummary() is string summary)
            {
                result = GetEntities(message, Span, summary, out adjust);
                if (!message.IsSecret() && message.Id > 0 && (content is MessagePaidMedia || content is MessageGiveaway || content is MessageGiveawayWinners))
                {
                    Span.Inlines.Add(new LineBreak());
                    var open = new Hyperlink { Foreground = GetBrush("MessageForegroundLinkBrush") };
                    open.Inlines.Add(new Run { Text = LocaleService.Current.GetString("Additional.OpenTelegramMessage") });
                    open.Click += async (_, __) => await OpenUnsupportedMessageAsync(message);
                    Span.Inlines.Add(open);
                }
            }
            else if (!result && Media.Child == null && !message.IsService()
                && !(content is MessageText)
                && !(content is MessagePhoto)
                && !(content is MessageVideo)
                && !(content is MessageDocument)
                && !(content is MessageAudio)
                && !(content is MessageVoiceNote)
                && !(content is MessageVideoNote)
                && !(content is MessageSticker)
                && !(content is MessageAnimation)
                && !(content is MessageDice)
                && !(content is MessageCall)
                && !(content is MessagePoll)
                && !(content is MessageContact)
                && !(content is MessageLocation)
                && !(content is MessageInvoice)
                && !(content is MessageGame)
                && !(content is MessageAlbum))
            {
                if (!message.IsSecret()) PushDiagnostics.Write("message.unsupported", "type=" + content?.GetType().Name);
                result = GetEntities(message, Span, Strings.Resources.UnsupportedMedia, out adjust);
                if (!message.IsSecret() && message.Id > 0)
                {
                    Span.Inlines.Add(new LineBreak());
                    var link = new Hyperlink { Foreground = GetBrush("MessageForegroundLinkBrush") };
                    link.Inlines.Add(new Run { Text = LocaleService.Current.GetString("Additional.OpenTelegramMessage") });
                    link.Click += async (_, __) => await OpenUnsupportedMessageAsync(message);
                    Span.Inlines.Add(link);
                }
            }
#endif

            Message.Visibility = result ? Visibility.Visible : Visibility.Collapsed;
            //Footer.HorizontalAlignment = adjust ? HorizontalAlignment.Left : HorizontalAlignment.Right;

            _placeholderVertical = adjust;
            if (adjust)
            {
                Span.Inlines.Add(new LineBreak());
            }

            ApplySearchHighlights();
        }

        private void ApplySearchHighlights()
        {
            _hasSearchHighlight = false;
            if (string.IsNullOrEmpty(_query) || Message.Visibility != Visibility.Visible)
            {
                return;
            }

            var text = new StringBuilder();
            var runs = new List<(InlineCollection Inlines, Run Run, int Offset)>();
            CollectSearchRuns(Span.Inlines, text, runs);
            var visibleText = text.ToString();
            var match = visibleText.IndexOf(_query, StringComparison.OrdinalIgnoreCase);
            if (match < 0)
            {
                return;
            }

            // Windows 10 Mobile lacks TextHighlighters. Keep each highlighted run
            // inside its original span or hyperlink so formatting and actions survive.
            var foreground = (Message.Foreground as SolidColorBrush)?.Color ?? Colors.White;
            var lightText = 299 * foreground.R + 587 * foreground.G + 114 * foreground.B >= 128000;
            var accent = new SolidColorBrush(lightText ? Color.FromArgb(255, 255, 224, 125) : Color.FromArgb(255, 131, 70, 0));
            _hasSearchHighlight = true;
            foreach (var entry in runs)
            {
                while (match >= 0 && match + _query.Length <= entry.Offset)
                {
                    match = visibleText.IndexOf(_query, match + _query.Length, StringComparison.OrdinalIgnoreCase);
                }

                var original = entry.Run.Text;
                var end = entry.Offset + original.Length;
                if (match < 0 || match >= end)
                {
                    continue;
                }

                var index = entry.Inlines.IndexOf(entry.Run);
                var cursor = 0;
                while (match >= 0 && match < end)
                {
                    var start = Math.Max(match - entry.Offset, 0);
                    var matchEnd = match + _query.Length;
                    var stop = Math.Min(matchEnd, end) - entry.Offset;
                    if (start > cursor)
                    {
                        entry.Inlines.Insert(index++, CopySearchRun(entry.Run, original.Substring(cursor, start - cursor)));
                    }

                    var highlighted = CopySearchRun(entry.Run, original.Substring(start, stop - start));
                    highlighted.Foreground = accent;
                    highlighted.TextDecorations = entry.Run.TextDecorations | TextDecorations.Underline;
                    entry.Inlines.Insert(index++, highlighted);
                    cursor = stop;
                    if (matchEnd > end)
                    {
                        break;
                    }

                    match = visibleText.IndexOf(_query, matchEnd, StringComparison.OrdinalIgnoreCase);
                }

                if (cursor < original.Length)
                {
                    entry.Inlines.Insert(index++, CopySearchRun(entry.Run, original.Substring(cursor)));
                }

                entry.Inlines.RemoveAt(index);
            }
        }

        private static void CollectSearchRuns(InlineCollection inlines, StringBuilder text,
            List<(InlineCollection Inlines, Run Run, int Offset)> runs)
        {
            foreach (var inline in inlines)
            {
                if (inline is Run run && !string.IsNullOrEmpty(run.Text))
                {
                    runs.Add((inlines, run, text.Length));
                    text.Append(run.Text);
                }
                else if (inline is Span span)
                {
                    CollectSearchRuns(span.Inlines, text, runs);
                }
                else if (inline is LineBreak)
                {
                    text.Append('\n');
                }
                else if (inline is InlineUIContainer)
                {
                    text.Append('\uFFFC');
                }
            }
        }

        private static Run CopySearchRun(Run original, string text)
        {
            var copy = new Run { Text = text };
            CopyLocalValue(TextElement.ForegroundProperty);
            CopyLocalValue(TextElement.FontFamilyProperty);
            CopyLocalValue(TextElement.FontSizeProperty);
            CopyLocalValue(TextElement.FontStretchProperty);
            CopyLocalValue(TextElement.FontStyleProperty);
            CopyLocalValue(TextElement.FontWeightProperty);
            CopyLocalValue(TextElement.CharacterSpacingProperty);
            CopyLocalValue(TextElement.TextDecorationsProperty);
            return copy;

            void CopyLocalValue(DependencyProperty property)
            {
                var value = original.ReadLocalValue(property);
                if (value != DependencyProperty.UnsetValue)
                {
                    copy.SetValue(property, value);
                }
            }
        }

        private bool GetEntities(MessageViewModel message, Span span, string text, out bool adjust)
        {
            if (string.IsNullOrEmpty(text))
            {
                //Message.Visibility = Visibility.Collapsed;
                adjust = false;
                return false;
            }
            else
            {
                //Message.Visibility = Visibility.Visible;

                var response = message.ProtoService.Execute(new GetTextEntities(text));
                if (response is TextEntities entities)
                {
                    return ReplaceEntities(message, span, text, entities.Entities, out adjust);
                }

                Span.Inlines.Add(new Run { Text = text });

                adjust = false;
                return true;
            }
        }

        private Canvas _bands;
        private List<TextEntity> _quotes;

        private void ClearBands()
        {
            if (_quotes == null) return;
            Message.LayoutUpdated -= DrawBands;
            _quotes = null;
            _bands?.Children.Clear();
        }

        private void DrawBands(object sender, object args)
        {
            Message.LayoutUpdated -= DrawBands;
            if (_quotes == null || Message.ActualWidth <= 0 || Message.Visibility != Visibility.Visible) return;
            try
            {
                if (_bands == null)
                {
                    _bands = new Canvas { IsHitTestVisible = false };
                    Grid.SetColumn(_bands, 1);
                    ContentPanel.Children.Insert(0, _bands);
                }
                Grid.SetRow(_bands, Grid.GetRow(Message));
                _bands.Children.Clear();
                var runs = new List<(InlineCollection Inlines, Run Run, int Offset)>();
                CollectSearchRuns(Span.Inlines, new StringBuilder(), runs);
                foreach (var q in _quotes)
                {
                    var first = runs.FirstOrDefault(x => x.Offset + x.Run.Text.Length > q.Offset).Run;
                    var last = runs.LastOrDefault(x => x.Offset < q.Offset + q.Length).Run;
                    if (first == null || last == null) continue;
                    var top = first.ContentStart.GetCharacterRect(LogicalDirection.Forward).Top;
                    var bottom = last.ContentEnd.GetCharacterRect(LogicalDirection.Backward).Bottom;
                    if (bottom <= top) continue;
                    var band = new Border
                    {
                        Width = Message.ActualWidth + 8, Height = bottom - top + 2,
                        Background = new SolidColorBrush(Color.FromArgb(32, 72, 180, 144)),
                        BorderBrush = new SolidColorBrush(Color.FromArgb(255, 69, 187, 152)),
                        BorderThickness = new Thickness(3, 0, 0, 0), CornerRadius = new CornerRadius(4)
                    };
                    Canvas.SetTop(band, top - 1);
                    Canvas.SetLeft(band, -6);
                    _bands.Children.Add(band);
                }
            }
            catch (Exception ex) { _bands?.Children.Clear(); System.Diagnostics.Debug.WriteLine(ex); }
        }

        [ThreadStatic] private static FontFamily _flagFont;
        private static void AddMessageRun(Span target, Run run)
        {
            var text = run.Text;
            int start = 0;
            for (var i = text.IndexOf('\uD83C'); i >= 0 && i + 3 < text.Length; i = text.IndexOf('\uD83C', i + 1))
            {
                if (text[i + 1] < '\uDDE6' || text[i + 1] > '\uDDFF' || text[i + 2] != '\uD83C'
                    || text[i + 3] < '\uDDE6' || text[i + 3] > '\uDDFF') continue;
                if (i > start)
                    target.Inlines.Add(new Run { Text = text.Substring(start, i - start), FontStyle = run.FontStyle,
                        FontWeight = run.FontWeight, TextDecorations = run.TextDecorations });
                if (_flagFont == null) _flagFont = new FontFamily("ms-appx:///Assets/Emoji/apple.ttf#Segoe UI Emoji");
                target.Inlines.Add(new Run { Text = text.Substring(i, 4), FontFamily = _flagFont });
                start = i + 4;
                i += 3;
            }
            if (start == text.Length) return;
            if (start > 0) run.Text = text.Substring(start);
            target.Inlines.Add(run);
        }

        private bool ReplaceEntities(MessageViewModel message, Span span, FormattedText text, out bool adjust)
        {
            if (text == null)
            {
                adjust = false;
                return false;
            }

            var ok = ReplaceEntities(message, span, text.Text, text.Entities, out adjust);
#if MODERN_TDLIB
            if (ok && text.Entities != null)
            {
                foreach (var e in text.Entities)
                {
                    if (!(e.Type is TextEntityTypeBlockQuote || e.Type is TextEntityTypeExpandableBlockQuote)) continue;
                    if (_quotes == null) _quotes = new List<TextEntity>();
                    _quotes.Add(e);
                }
                if (_quotes != null) Message.LayoutUpdated += DrawBands;
            }
#endif
            return ok;
        }

        private bool ReplaceEntities(MessageViewModel message, Span span, string text, IList<TextEntity> entities, out bool adjust)
        {
            if (string.IsNullOrEmpty(text))
            {
                adjust = false;
                return false;
            }

            var runs = entities == null || entities.Count == 0 ? Array.Empty<TextStyleRun>() : TextStyleRun.GetRuns(text, entities);
            var previous = 0;
#if MODERN_TDLIB
            List<(long Id, InlineUIContainer Container, TextBlock Fallback, Image Image)> customEmoji = null;
#endif

            foreach (var entity in runs)
            {
                if (entity.Offset > previous)
                {
                    AddMessageRun(span, new Run { Text = text.Substring(previous, entity.Offset - previous) });
                }

                if (entity.Length + entity.Offset > text.Length)
                {
                    previous = entity.Offset + entity.Length;
                    continue;
                }

#if MODERN_TDLIB
                if (entity.Type is TextEntityTypeCustomEmoji emoji && emoji.CustomEmojiId != 0 &&
                    (customEmoji?.Count ?? 0) < 32 &&
                    entities.Any(source => ReferenceEquals(source.Type, emoji) &&
                        source.Offset == entity.Offset && source.Length == entity.Length) &&
                    !entities.Any(source => source.Type is TextEntityTypeSpoiler &&
                        source.Offset < entity.End && source.Offset + source.Length > entity.Offset))
                {
                    var fallback = new TextBlock
                    {
                        Text = text.Substring(entity.Offset, entity.Length),
                        FontFamily = Message.FontFamily,
                        IsHitTestVisible = false
                    };
                    var image = new Image { Visibility = Visibility.Collapsed, IsHitTestVisible = false };
                    var face = new Grid { IsHitTestVisible = false };
                    face.Children.Add(fallback);
                    face.Children.Add(image);
                    Windows.UI.Xaml.Automation.AutomationProperties.SetName(face, fallback.Text);
                    var container = new InlineUIContainer { Child = face };
                    span.Inlines.Add(container);
                    if (customEmoji == null)
                        customEmoji = new List<(long, InlineUIContainer, TextBlock, Image)>();
                    customEmoji.Add((emoji.CustomEmojiId, container, fallback, image));
                }
                else
#endif
                if (entity.HasFlag(TextStyle.Monospace))
                {
                    var data = text.Substring(entity.Offset, entity.Length);
                    var hyperlink = new Hyperlink();
                    hyperlink.Click += (s, args) => Entity_Click(message, entity.Type, data);
                    hyperlink.Foreground = GetBrush("MessageForegroundBrush");
                    hyperlink.UnderlineStyle = UnderlineStyle.None;
                    //hyperlink.Foreground = foreground;

                    span.Inlines.Add(hyperlink);
                    hyperlink.Inlines.Add(new Run { Text = data, FontFamily = new FontFamily("Consolas") });
                }
                else
                {
                    var local = span;

                    if (entity.HasFlag(TextStyle.Mention) || entity.HasFlag(TextStyle.Url))
                    {
                        if (entity.Type is TextEntityTypeMentionName || entity.Type is TextEntityTypeTextUrl)
                        {
                            var hyperlink = new Hyperlink();
                            object data;
                            if (entity.Type is TextEntityTypeTextUrl textUrl)
                            {
                                data = textUrl.Url;
                                MessageHelper.SetEntityData(hyperlink, textUrl.Url);
                                MessageHelper.SetEntityType(hyperlink, entity.Type);

                                ToolTipService.SetToolTip(hyperlink, textUrl.Url);
                            }
                            else if (entity.Type is TextEntityTypeMentionName mentionName)
                            {
                                data = mentionName.UserId;
                            }

                            hyperlink.Click += (s, args) => Entity_Click(message, entity.Type, null);
                            hyperlink.Foreground = GetBrush("MessageForegroundLinkBrush");
                            //hyperlink.Foreground = foreground;

                            span.Inlines.Add(hyperlink);
                            local = hyperlink;
                        }
                        else
                        {
                            var hyperlink = new Hyperlink();
                            var original = entities.FirstOrDefault(x => x.Offset <= entity.Offset && x.Offset + x.Length >= entity.End);

                            var data = text.Substring(entity.Offset, entity.Length);

                            if (original != null)
                            {
                                data = text.Substring(original.Offset, original.Length);
                            }

                            hyperlink.Click += (s, args) => Entity_Click(message, entity.Type, data);
                            hyperlink.Foreground = GetBrush("MessageForegroundLinkBrush");
                            //hyperlink.Foreground = foreground;

                            //if (entity.Type is TextEntityTypeUrl || entity.Type is TextEntityTypeEmailAddress || entity.Type is TextEntityTypeBankCardNumber)
                            {
                                MessageHelper.SetEntityData(hyperlink, data);
                                MessageHelper.SetEntityType(hyperlink, entity.Type);
                            }

                            span.Inlines.Add(hyperlink);
                            local = hyperlink;
                        }
                    }

                    var run = new Run { Text = text.Substring(entity.Offset, entity.Length) };

                    if (entity.HasFlag(TextStyle.Bold))
                    {
                        run.FontWeight = FontWeights.SemiBold;
                    }
                    if (entity.HasFlag(TextStyle.Italic))
                    {
                        run.FontStyle |= FontStyle.Italic;
                    }
                    if (entity.HasFlag(TextStyle.Underline))
                    {
                        run.TextDecorations |= TextDecorations.Underline;
                    }
                    if (entity.HasFlag(TextStyle.Strikethrough))
                    {
                        run.TextDecorations |= TextDecorations.Strikethrough;
                    }

                    AddMessageRun(local, run);

                    if (entity.Type is TextEntityTypeHashtag)
                    {
                        var data = text.Substring(entity.Offset, entity.Length);
                        var hex = data.TrimStart('#');

                        if ((hex.Length == 6 || hex.Length == 8) && int.TryParse(hex, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out int rgba))
                        {
                            byte r, g, b, a;
                            if (hex.Length == 8)
                            {
                                r = (byte)((rgba & 0xff000000) >> 24);
                                g = (byte)((rgba & 0x00ff0000) >> 16);
                                b = (byte)((rgba & 0x0000ff00) >> 8);
                                a = (byte)(rgba & 0x000000ff);
                            }
                            else
                            {
                                r = (byte)((rgba & 0xff0000) >> 16);
                                g = (byte)((rgba & 0x00ff00) >> 8);
                                b = (byte)(rgba & 0x0000ff);
                                a = 0xFF;
                            }

                            var color = Color.FromArgb(a, r, g, b);
                            var border = new Border
                            {
                                Width = 12,
                                Height = 12,
                                Margin = new Thickness(4, 4, 0, -2),
                                Background = new SolidColorBrush(color)
                            };

                            span.Inlines.Add(new InlineUIContainer { Child = border });
                        }
                    }
                }

                previous = entity.Offset + entity.Length;
            }

            if (text.Length > previous)
            {
                AddMessageRun(span, new Run { Text = text.Substring(previous) });
            }

            bool largeEmoji = AdjustEmojis(span, text);
#if MODERN_TDLIB
            if (customEmoji != null)
            {
                foreach (var entry in customEmoji)
                {
                    entry.Fallback.FontSize = span.FontSize;
                    entry.Image.Width = span.FontSize;
                    entry.Image.Height = span.FontSize;
                }
                _ = LoadInlineCustomEmojiAsync(message, span, customEmoji);
            }
#endif
            if (largeEmoji)
            {
                Message.FlowDirection = FlowDirection.LeftToRight;
                adjust = (message.ReplyToMessageId == 0 || message.ReplyToMessageState == ReplyToMessageState.Hidden) && message.Content is MessageText;
            }
            else if (ApiInfo.FlowDirection == FlowDirection.LeftToRight && MessageHelper.IsAnyCharacterRightToLeft(text))
            {
                //Footer.HorizontalAlignment = HorizontalAlignment.Left;
                //span.Inlines.Add(new LineBreak());
                Message.FlowDirection = FlowDirection.RightToLeft;
                adjust = true;
            }
            else if (ApiInfo.FlowDirection == FlowDirection.RightToLeft && !MessageHelper.IsAnyCharacterRightToLeft(text))
            {
                //Footer.HorizontalAlignment = HorizontalAlignment.Left;
                //span.Inlines.Add(new LineBreak());
                Message.FlowDirection = FlowDirection.LeftToRight;
                adjust = true;
            }
            else
            {
                //Footer.HorizontalAlignment = HorizontalAlignment.Right;
                Message.FlowDirection = ApiInfo.FlowDirection;
                adjust = false;
            }

            return true;
        }

#if MODERN_TDLIB
        private async System.Threading.Tasks.Task LoadInlineCustomEmojiAsync(MessageViewModel message, Span span,
            List<(long Id, InlineUIContainer Container, TextBlock Fallback, Image Image)> entries)
        {
            bool IsCurrent() => ReferenceEquals(_message, message) && span.Inlines.Contains(entries[0].Container);
            try
            {
                var service = message.ProtoService;
                var stickers = await service.SendAsync(new GetCustomEmojiStickers
                {
                    CustomEmojiIds = entries.Select(entry => entry.Id).Distinct().ToArray()
                }) as Stickers;
                if (stickers == null || !IsCurrent()) return;

                foreach (var sticker in stickers.StickersValue)
                {
                    if (!(sticker.FullType is StickerFullTypeCustomEmoji custom)) continue;
                    var item = new EmojiPickerItem(sticker);
                    await item.LoadThumbnailAsync(service);
                    if (!IsCurrent()) return;
                    if (item.Thumbnail == null) continue;

                    foreach (var entry in entries)
                    {
                        if (entry.Id != custom.CustomEmojiId || !span.Inlines.Contains(entry.Container)) continue;
                        entry.Image.Source = item.Thumbnail;
                        entry.Image.Visibility = Visibility.Visible;
                        entry.Fallback.Visibility = Visibility.Collapsed;
                    }
                }
            }
            catch (Exception error)
            {
                PushDiagnostics.Write("message.inline_custom_emoji", $"result=failed;hresult=0x{error.HResult:X8}");
            }
        }
#endif

        private bool AdjustEmojis(Span span, string text)
        {
            if (SettingsService.Current.IsLargeEmojiEnabled && Emoji.TryCountEmojis(text, out int count, 3))
            {
                switch (count)
                {
                    case 1:
                        //Message.TextAlignment = TextAlignment.Center;
                        span.FontSize = 32;
                        return true;
                    case 2:
                        //Message.TextAlignment = TextAlignment.Center;
                        span.FontSize = 28;
                        return true;
                    case 3:
                        //Message.TextAlignment = TextAlignment.Center;
                        span.FontSize = 24;
                        return true;
                }
            }

            _messageFontSize = Theme.Current?.MessageFontSize ?? Theme.DefaultMessageFontSize;
            span.FontSize = _messageFontSize;
            return false;
        }

        private Brush GetBrush(string key)
        {
            if (Resources.TryGetValue(key, out object value))
            {
                return value as SolidColorBrush;
            }

            return App.Current.Resources[key] as SolidColorBrush;
        }

        private void Entity_Click(MessageViewModel message, TextEntityType type, string data)
        {
            if (type is TextEntityTypeBotCommand)
            {
                message.Delegate.SendBotCommand(data);
            }
            else if (type is TextEntityTypeEmailAddress)
            {
                message.Delegate.OpenUrl("mailto:" + data, false);
            }
            else if (type is TextEntityTypePhoneNumber)
            {
                message.Delegate.OpenUrl("tel:" + data, false);
            }
            else if (type is TextEntityTypeHashtag || type is TextEntityTypeCashtag)
            {
                message.Delegate.OpenHashtag(data);
            }
            else if (type is TextEntityTypeMention)
            {
                message.Delegate.OpenUsername(data);
            }
            else if (type is TextEntityTypeMentionName mentionName)
            {
                message.Delegate.OpenUser(mentionName.UserId);
            }
            else if (type is TextEntityTypeTextUrl textUrl)
            {
                message.Delegate.OpenUrl(textUrl.Url, true);
            }
            else if (type is TextEntityTypeUrl)
            {
                message.Delegate.OpenUrl(data, false);
            }
            else if (type is TextEntityTypeBankCardNumber)
            {
                message.Delegate.OpenBankCardNumber(data);
            }
            else if (type is TextEntityTypeCode || type is TextEntityTypePre || type is TextEntityTypePreCode)
            {
                MessageHelper.CopyText(data);
            }
        }

        private void FooterToLightMedia(bool isOut)
        {
            if (ContentPanel.Background != null)
            {
                _bubbleBackground = ContentPanel.Background;
            }

            VisualStateManager.GoToState(LayoutRoot, "LightState" + (isOut ? "Out" : string.Empty), false);
            _isLightState = true;
            _isLightStateOut = isOut;
            UpdateLightLayout();

            if (Reply != null)
            {
                VisualStateManager.GoToState(Reply.Content as UserControl, "LightState", false);
            }
        }

        private bool _isLightState;
        private bool _isLightStateOut;
        private Brush _bubbleBackground;

        // Bubble-less content (stickers, round videos) moves Media to an outer
        // column with a -10 edge margin; keep reactions and the comments row
        // aligned with it instead of the empty middle column.
        private void UpdateLightLayout()
        {
            var column = _isLightState ? 0 : 1;
            var span = _isLightState ? 3 : 1;

            Grid.SetColumn(Reactions, column);
            Grid.SetColumnSpan(Reactions, span);
            Reactions.Margin = !_isLightState
                ? new Thickness(0, 4, 0, 0)
                : _isLightStateOut
                    ? new Thickness(0, 4, -10, 0)
                    : new Thickness(-10, 4, 0, 0);

            if (Thread != null)
            {
                Grid.SetColumn(Thread, column);
                Grid.SetColumnSpan(Thread, span);
                Thread.Margin = _isLightState ? new Thickness(-10, 4, -10, 0) : new Thickness(-10, 4, -10, -6);
                ThreadPanel.Background = _isLightState ? _bubbleBackground : null;
            }
        }

        private void LeaveLightState()
        {
            if (_isLightState)
            {
                _isLightState = false;
                UpdateLightLayout();
            }
        }

        private void FooterToMedia()
        {
            LeaveLightState();
            VisualStateManager.GoToState(LayoutRoot, "MediaState", false);

            if (Reply != null)
            {
                VisualStateManager.GoToState(Reply.Content as UserControl, "Normal", false);
            }
        }

        private void FooterToHidden()
        {
            LeaveLightState();
            VisualStateManager.GoToState(LayoutRoot, "HiddenState", false);

            if (Reply != null)
            {
                VisualStateManager.GoToState(Reply.Content as UserControl, "Normal", false);
            }
        }

        private void FooterToNormal()
        {
            LeaveLightState();
            VisualStateManager.GoToState(LayoutRoot, "Normal", false);

            if (Reply != null)
            {
                VisualStateManager.GoToState(Reply.Content as UserControl, "Normal", false);
            }
        }

        private void OnSizeChanged(object sender, SizeChangedEventArgs e)
        {
            if (_quotes != null)
            {
                Message.LayoutUpdated -= DrawBands;
                Message.LayoutUpdated += DrawBands;
            }
            if (!SettingsService.Current.Diagnostics.BubbleMeasureAlpha)
            {
                return;
            }

            var message = _message;
            if (message == null && !_placeholder)
            {
                return;
            }

            // Mockups (settings previews) have no message, but still need room for the footer.
            var content = message?.GeneratedContent ?? message?.Content;
            if (content is MessageSticker || content is MessageDice || content is MessageVideoNote || content is MessageBigEmoji || _placeholder) //TODO: check & also ignored changes...
            {
                var footerWidth = Footer.ActualWidth - 5;

                // For some reason ActualWidth isn't reporting the correct value:
                // it seems instead to report the width of the inner text.
                var width = Message.RenderSize.Width;
                var rect = Message.ContentEnd.GetCharacterRect(LogicalDirection.Forward);

                var diff = width - rect.Right;
                if (diff < footerWidth /*|| _placeholderVertical*/)
                {
                    // Sometimes rect.Right is slightly higher than width, because of layout rounding.
                    // This, in some (not so) rare conditions causes a layout cycle.
                    width = Math.Max(width, rect.Right);

                    if (Message.ActualHeight < rect.Height * 2 && width + footerWidth < _maxWidth - ContentPanel.Padding.Left - ContentPanel.Padding.Right /*&& !_placeholderVertical*/)
                    {
                        Message.Margin = new Thickness(0, 0, footerWidth, 0);
                    }
                    else
                    {
                        Message.Margin = new Thickness(0, 0, 0, Footer.ActualHeight);
                    }

                    return;
                }
            }

            Message.Margin = new Thickness();
        }

        private SpriteVisual _highlight;

        public void Highlight()
        {
            var message = _message;
            if (message == null)
            {
                return;
            }

            var overlay = _highlight;
            if (overlay == null)
            {
                _highlight = overlay = Window.Current.Compositor.CreateSpriteVisual();
            }

            FrameworkElement target;
            if (Media.Child is IContentWithMask)
            {
                ElementCompositionPreview.SetElementChildVisual(ContentPanel, null);
                ElementCompositionPreview.SetElementChildVisual(Media, overlay);
                target = Media;
            }
            else
            {
                ElementCompositionPreview.SetElementChildVisual(Media, null);
                ElementCompositionPreview.SetElementChildVisual(ContentPanel, overlay);
                target = ContentPanel;
            }

            //Media.Content is IContentWithMask ? Media : (FrameworkElement)ContentPanel;

            //var overlay = ElementCompositionPreview.GetElementChildVisual(target) as SpriteVisual;
            //if (overlay == null)
            //{
            //    overlay = ElementCompositionPreview.GetElementVisual(this).Compositor.CreateSpriteVisual();
            //    ElementCompositionPreview.SetElementChildVisual(target, overlay);
            //}

            var settings = new UISettings();
            var fill = overlay.Compositor.CreateColorBrush(settings.GetColorValue(UIColorType.Accent));
            var brush = (CompositionBrush)fill;

            if (Media.Child is IContentWithMask withMask)
            {
                var alpha = withMask.GetAlphaMask();
                if (alpha != null)
                {
                    var mask = overlay.Compositor.CreateMaskBrush();
                    mask.Source = brush;
                    mask.Mask = alpha;

                    brush = mask;
                }
            }

            overlay.Size = new System.Numerics.Vector2((float)target.ActualWidth, (float)target.ActualHeight);
            overlay.Opacity = 0f;
            overlay.Brush = brush;

            var animation = overlay.Compositor.CreateScalarKeyFrameAnimation();
            animation.Duration = TimeSpan.FromSeconds(2);
            animation.InsertKeyFrame(300f / 2000f, 0.4f);
            animation.InsertKeyFrame(1700f / 2000f, 0.4f);
            animation.InsertKeyFrame(1, 0);

            overlay.StartAnimation("Opacity", animation);
        }

        #region Actions

        private void PsaInfo_Click(object sender, RoutedEventArgs e)
        {
            var message = _message;
            if (message == null)
            {
                return;
            }

            var type = LocaleService.Current.GetString("PsaMessageInfo_" + message.ForwardInfo.PublicServiceAnnouncementType);
            if (string.IsNullOrEmpty(type))
            {
                type = Strings.Resources.PsaMessageInfoDefault;
            }

            var entities = message.ProtoService.Execute(new GetTextEntities(type)) as TextEntities;
            Window.Current.ShowTeachingTip(PsaInfo, new FormattedText(type, entities.Entities), TeachingTipPlacementMode.TopLeft);
        }

        private void Thread_Click(object sender, RoutedEventArgs e)
        {
            var message = _message;
            if (message == null)
            {
                return;
            }

            message.Delegate.OpenThread(message);
        }

        private void Reply_Click(object sender, RoutedEventArgs e)
        {
            var message = _message;
            if (message == null)
            {
                return;
            }

            message.Delegate.OpenReply(message);
        }

        private void ReplyMarkup_ButtonClick(object sender, ReplyMarkupInlineButtonClickEventArgs e)
        {
            var message = _message;
            if (message == null)
            {
                return;
            }

            message.Delegate.OpenInlineButton(message, e.Button);
        }

        #endregion

        public void Mockup(string message, bool outgoing, DateTime date, bool first = true, bool last = true)
        {
            UpdateMockup(outgoing, first, last);

            Header.Visibility = Visibility.Collapsed;

            Footer.Mockup(outgoing, date);

            Media.Margin = new Thickness(0);
            _placeholder = true;
            FooterToNormal();
            Grid.SetRow(Footer, 2);
            Grid.SetRow(Message, 2);

            Span.Inlines.Clear();
            Span.Inlines.Add(new Run { Text = message });

            if (ApiInfo.FlowDirection == FlowDirection.LeftToRight && MessageHelper.IsAnyCharacterRightToLeft(message))
            {
                Span.Inlines.Add(new LineBreak());
            }
            else if (ApiInfo.FlowDirection == FlowDirection.RightToLeft && !MessageHelper.IsAnyCharacterRightToLeft(message))
            {
                Span.Inlines.Add(new LineBreak());
            }

            UpdateMockup();
        }

        public void Mockup(string message, string forwarded, bool link, bool outgoing, DateTime date, bool first = true, bool last = true)
        {
            UpdateMockup(outgoing, first, last);

            Header.Visibility = Visibility.Collapsed;

            Footer.Mockup(outgoing, date);

            Media.Margin = new Thickness(0);
            _placeholder = true;
            FooterToNormal();
            Grid.SetRow(Footer, 2);
            Grid.SetRow(Message, 2);

            Span.Inlines.Clear();
            Span.Inlines.Add(new Run { Text = message });

            if (ApiInfo.FlowDirection == FlowDirection.LeftToRight && MessageHelper.IsAnyCharacterRightToLeft(message))
            {
                Span.Inlines.Add(new LineBreak());
            }
            else if (ApiInfo.FlowDirection == FlowDirection.RightToLeft && !MessageHelper.IsAnyCharacterRightToLeft(message))
            {
                Span.Inlines.Add(new LineBreak());
            }

            HeaderLabel.Inlines.Add(new Run { Text = Strings.Resources.ForwardedMessage, FontWeight = FontWeights.Normal });
            HeaderLabel.Inlines.Add(new LineBreak());
            HeaderLabel.Inlines.Add(new Run { Text = Strings.Resources.From + " ", FontWeight = FontWeights.Normal });

            var hyperlink = new Hyperlink();
            hyperlink.Inlines.Add(new Run { Text = forwarded });
            hyperlink.UnderlineStyle = UnderlineStyle.None;
            hyperlink.Foreground = GetBrush("MessageHeaderForegroundBrush");
            //hyperlink.Click += (s, args) => FwdFrom_Click(message);

            HeaderLabel.Inlines.Add(hyperlink);

            Header.Visibility = Visibility.Visible;
            HeaderLabel.Visibility = Visibility.Visible;

            UpdateMockup();
        }

        public void Mockup(string message, string sender, string reply, bool outgoing, DateTime date, bool first = true, bool last = true)
        {
            UpdateMockup(outgoing, first, last);

            Header.Visibility = Visibility.Visible;
            HeaderLabel.Visibility = Visibility.Collapsed;
            AdminLabel.Visibility = Visibility.Collapsed;

            FindName("Reply");

            Reply.Visibility = Visibility.Visible;
            Reply.Mockup(sender, reply);

            Footer.Mockup(outgoing, date);

            Media.Margin = new Thickness(0);
            _placeholder = true;
            FooterToNormal();
            Grid.SetRow(Footer, 2);
            Grid.SetRow(Message, 2);

            Span.Inlines.Clear();
            Span.Inlines.Add(new Run { Text = message });

            if (ApiInfo.FlowDirection == FlowDirection.LeftToRight && MessageHelper.IsAnyCharacterRightToLeft(message))
            {
                Span.Inlines.Add(new LineBreak());
            }
            else if (ApiInfo.FlowDirection == FlowDirection.RightToLeft && !MessageHelper.IsAnyCharacterRightToLeft(message))
            {
                Span.Inlines.Add(new LineBreak());
            }

            UpdateMockup();
        }

        public void Mockup(MessageContent content, bool outgoing, DateTime date, bool first = true, bool last = true)
        {
            UpdateMockup(outgoing, first, last);

            Header.Visibility = Visibility.Collapsed;
            Message.Visibility = Visibility.Collapsed;

            Footer.Mockup(outgoing, date);

            Media.Margin = new Thickness(0, 4, 0, 2);
            _placeholder = false;
            FooterToNormal();
            Grid.SetRow(Footer, 3);
            Grid.SetRow(Message, 2);

            if (content is MessageVoiceNote voiceNote)
            {
                var presenter = new VoiceNoteContent();
                presenter.Mockup(voiceNote);

                Media.Child = presenter;
            }
            else if (content is MessageAudio audio)
            {
                var presenter = new AudioContent();
                presenter.Mockup(audio);

                Media.Child = presenter;
            }

            Span.Inlines.Clear();

            UpdateMockup();
        }

        public void Mockup(MessageContent content, string caption, bool outgoing, DateTime date, bool first = true, bool last = true)
        {
            UpdateMockup(outgoing, first, last);

            Header.Visibility = Visibility.Collapsed;

            Footer.Mockup(outgoing, date);

            Media.Margin = new Thickness(-10, -4, -10, 4);
            _placeholder = true;
            FooterToNormal();
            Grid.SetRow(Footer, 4);
            Grid.SetRow(Message, 4);

            if (content is MessagePhoto photo)
            {
                Tag = content;
                var presenter = new PhotoContent();
                presenter.Mockup(photo);

                Media.Child = presenter;
            }

            Span.Inlines.Clear();
            Span.Inlines.Add(new Run { Text = caption });

            if (ApiInfo.FlowDirection == FlowDirection.LeftToRight && MessageHelper.IsAnyCharacterRightToLeft(caption))
            {
                Span.Inlines.Add(new LineBreak());
            }
            else if (ApiInfo.FlowDirection == FlowDirection.RightToLeft && !MessageHelper.IsAnyCharacterRightToLeft(caption))
            {
                Span.Inlines.Add(new LineBreak());
            }

            UpdateMockup();
        }

        public void UpdateMockup()
        {
            _messageFontSize = Theme.Current?.MessageFontSize ?? Theme.DefaultMessageFontSize;
            Span.FontSize = _messageFontSize;
            ContentPanel.CornerRadius = new CornerRadius(SettingsService.Current.Appearance.BubbleRadius);
        }

        private void UpdateMockup(bool outgoing, bool first, bool last)
        {
            var topLeft = 15d;
            var topRight = 15d;
            var bottomRight = 15d;
            var bottomLeft = 15d;

            if (outgoing)
            {
                if (first && last)
                {
                }
                else if (first)
                {
                    bottomRight = 4;
                }
                else if (last)
                {
                    topRight = 4;
                }
                else
                {
                    topRight = 4;
                    bottomRight = 4;
                }
            }
            else
            {
                if (first && last)
                {
                }
                else if (first)
                {
                    bottomLeft = 4;
                }
                else if (last)
                {
                    topLeft = 4;
                }
                else
                {
                    topLeft = 4;
                    bottomLeft = 4;
                }
            }

            ContentPanel.CornerRadius = new CornerRadius(topLeft, topRight, bottomRight, bottomLeft);
            Margin = new Thickness(outgoing ? 50 : 12, first ? 2 : 1, outgoing ? 12 : 50, last ? 2 : 1);
        }





        protected override Size MeasureOverride(Size availableSize)
        {
            var maxWidth = Math.Min(availableSize.Width, Math.Min(double.IsNaN(Width) ? double.PositiveInfinity : Width, MaxWidth));

            var maximum = new Size(maxWidth, Math.Min(availableSize.Height, double.IsNaN(Height) ? double.PositiveInfinity : Height));
            var scale = Theme.ChatMediaScale;
            var bounds = ChatMediaLayout.GetBounds(maximum, scale);
            var dimensionsAlreadyScaled = false;

            var ttl = false;
            var width = 0.0;
            var height = 0.0;

            var constraint = Tag;
            if (constraint is MessageViewModel viewModel)
            {
                ttl = viewModel.Ttl > 0;
                constraint = viewModel.GeneratedContent ?? viewModel.Content;
            }
            else if (constraint is Message message)
            {
                ttl = ModernTdlibCompatibility.GetMessageTtl(message) > 0;
                constraint = message.Content;
            }

            if (constraint is MessageAnimation animationMessage)
            {
                constraint = animationMessage.Animation;
            }
            else if (constraint is MessageInvoice invoiceMessage)
            {
                constraint = invoiceMessage.GetPhoto();
            }
            else if (constraint is MessageLocation locationMessage)
            {
                constraint = locationMessage.Location;
            }
            else if (constraint is MessagePhoto photoMessage)
            {
                constraint = photoMessage.Photo;
            }
            else if (constraint is MessageSticker stickerMessage)
            {
                constraint = stickerMessage.Sticker;
            }
            else if (constraint is MessageVenue venueMessage)
            {
                constraint = venueMessage.Venue;
            }
            else if (constraint is MessageVideo videoMessage)
            {
                constraint = videoMessage.Video;
            }
            else if (constraint is MessageVideoNote videoNoteMessage)
            {
                constraint = videoNoteMessage.VideoNote;
            }
            else if (constraint is MessageChatChangePhoto chatChangePhoto)
            {
                constraint = chatChangePhoto.Photo;
            }
            else if (constraint is MessageAlbum album)
            {
                if (album.Messages.Count == 1)
                {
                    if (album.Messages[0].Content is MessagePhoto photoContent)
                    {
                        constraint = photoContent.Photo;
                    }
                    else if (album.Messages[0].Content is MessageVideo videoContent)
                    {
                        constraint = videoContent.Video;
                    }
                }
                else if (album.IsMedia)
                {
                    var margin = MessageAlbum.ITEM_MARGIN;
                    var size = album.GetSize(new Size(bounds.Width + margin, bounds.Height + margin));
                    width = Math.Max(0, size.Width - margin);
                    height = Math.Max(0, size.Height - margin);
                    dimensionsAlreadyScaled = true;

                    goto Calculate; //goto...
                }
            }

            if (constraint is Animation animation)
            {
                width = animation.Width;
                height = animation.Height;

                goto Calculate;
            }
            else if (constraint is Location location)
            {
                width = 320;
                height = 200;
                scale = 1;
                bounds = ChatMediaLayout.GetBounds(maximum, scale);

                goto Calculate;
            }
            else if (constraint is Photo photo)
            {
                if (ttl)
                {
                    width = 240;
                    height = 240;
                }
                else if (photo.GetBig() is PhotoSize image)
                {
                    width = image.Width;
                    height = image.Height;
                }

                goto Calculate;
            }
            else if (constraint is Sticker sticker)
            {
                // We actually don't have to calculate bubble width for stickers,
                // As it might be wider due to reply
                //width = sticker.Width;
                //height = sticker.Height;

                //goto Calculate;
            }
            else if (constraint is Venue venue)
            {
                width = 320;
                height = 200;
                scale = 1;
                bounds = ChatMediaLayout.GetBounds(maximum, scale);

                goto Calculate;
            }
            else if (constraint is Video video)
            {
                if (ttl)
                {
                    width = 240;
                    height = 240;
                }
                else
                {
                    width = video.Width;
                    height = video.Height;
                }

                goto Calculate;
            }
            else if (constraint is VideoNote videoNote)
            {
                // We actually don't have to calculate bubble width for video notes,
                // As it might be wider due to reply/forward
                //width = 200;
                //height = 200;

                //goto Calculate;
            }

            //if (constraint is MessageText)
            //{
            //    Message.Measure(new Size(availableSize.Width - 20, availableSize.Height));
            //    return base.MeasureOverride(new Size(Message.DesiredSize.Width + 20, availableSize.Height));
            //}

            _maxWidth = maxWidth;
            return base.MeasureOverride(availableSize);

            Calculate:

            if (Footer.DesiredSize.IsEmpty)
                Footer.Measure(availableSize);

            var mediaScale = dimensionsAlreadyScaled ? 1 : scale;
            var fitted = ChatMediaLayout.Fit(width * mediaScale, height * mediaScale, bounds);
            var minimum = Math.Max(ChatMediaLayout.MinimumWidth, Footer.DesiredSize.Width + 20);
            _maxWidth = Math.Min(bounds.Width, Math.Max(minimum, fitted.Width));
            return base.MeasureOverride(new Size(_maxWidth, availableSize.Height));
        }

        private void Message_ContextMenuOpening(object sender, ContextMenuEventArgs e)
        {
            e.Handled = true;
#if MODERN_TDLIB
            var message = _message;
            var selected = Message.SelectedText;
            if (message == null || !message.CanBeSaved || message.IsSecret() || string.IsNullOrWhiteSpace(selected)) return;

            var menu = new MenuFlyout();
            var copy = new MenuFlyoutItem { Text = Strings.Resources.Copy };
            copy.Click += (_, __) =>
            {
                if (!ReferenceEquals(_message, message)) return;
                var data = new Windows.ApplicationModel.DataTransfer.DataPackage();
                data.SetText(selected);
                Windows.ApplicationModel.DataTransfer.Clipboard.SetContent(data);
            };
            menu.Items.Add(copy);

            var source = message.Content.GetCaption();
            if (message.Delegate is DialogViewModel dialog && dialog.CanReplyToMessage(message) &&
                !string.IsNullOrEmpty(source?.Text))
            {
                var text = Khoilegram.Views.ChatView.NormalizeQuoteLineBreaks(source.Text);
                var quote = Khoilegram.Views.ChatView.NormalizeQuoteLineBreaks(selected);
                var start = text.IndexOf(quote, StringComparison.Ordinal);
                if (start >= 0)
                {
                    var exact = text.IndexOf(quote, start + 1, StringComparison.Ordinal) < 0;
                    if (!exact && Message.SelectionStart != null)
                    {
                        var prefix = new StringBuilder();
                        if (TryReadQuotePrefix(Span.Inlines, Message.SelectionStart.Offset, prefix))
                        {
                            var before = Khoilegram.Views.ChatView.NormalizeQuoteLineBreaks(prefix.ToString());
                            exact = text.StartsWith(before + quote, StringComparison.Ordinal);
                            if (exact) start = before.Length;
                        }
                    }

                    var offset = Khoilegram.Views.ChatView.GetQuoteSourceOffset(source.Text, start);
                    var length = Khoilegram.Views.ChatView.GetQuoteSourceOffset(source.Text, start + quote.Length) - offset;
                    var reply = new MenuFlyoutItem { Text = LocaleService.Current.GetString("Additional.QuoteSelection") };
                    reply.Click += async (_, __) =>
                    {
                        if (!ReferenceEquals(_message, message) || dialog.Chat?.Id != message.ChatId) return;
                        if (exact && length <= Khoilegram.Views.ChatView.GetQuoteLengthLimit(dialog))
                            Khoilegram.Views.ChatView.ReplyWithQuote(dialog, message, source, offset, length);
                        else if (dialog.Delegate is Khoilegram.Views.ChatView view)
                            await view.SelectQuoteAsync(dialog, message, source);
                    };
                    menu.Items.Add(reply);
                }
            }
            menu.ShowAt(Message);
#endif
        }

#if MODERN_TDLIB
        private static bool TryReadQuotePrefix(InlineCollection inlines, int selection, StringBuilder prefix)
        {
            foreach (var element in inlines)
            {
                if (selection <= element.ElementStart.Offset) return true;

                if (element is Run run)
                {
                    var length = Math.Max(0, Math.Min(run.Text.Length, selection - run.ContentStart.Offset));
                    prefix.Append(run.Text, 0, length);
                    if (selection <= run.ElementEnd.Offset) return true;
                }
                else if (element is LineBreak)
                {
                    if (selection >= element.ElementEnd.Offset) prefix.Append('\n');
                    else return true;
                }
                else if (element is Span span)
                {
                    if (!TryReadQuotePrefix(span.Inlines, selection, prefix)) return false;
                    if (selection <= span.ElementEnd.Offset) return true;
                }
                else
                {
                    // An embedded control can stand in for source text, for example a custom emoji.
                    return false;
                }
            }
            return true;
        }

        private static async System.Threading.Tasks.Task OpenUnsupportedMessageAsync(MessageViewModel message)
        {
            try
            {
                var request = ModernTdlibCompatibility.CreateGetMessageLink(message.ChatId, message.Id, 0, 0, string.Empty, false, false);
                if (await message.ProtoService.SendAsync(request) is MessageLink link &&
                    Uri.TryCreate(link.Link, UriKind.Absolute, out var uri) && uri.Scheme == "https" && uri.Host == "t.me" &&
                    await Windows.System.Launcher.LaunchUriAsync(uri)) return;
            }
            catch (Exception error)
            {
                PushDiagnostics.WriteException("message.open_unsupported", error);
            }
            await MessagePopup.ShowAsync(Strings.Resources.UnsupportedMedia, Strings.Resources.AppName, Strings.Resources.OK);
        }
#endif

        private static bool IsFullMedia(MessageContent content, bool width = false)
        {
            switch (content)
            {
                case MessageLocation location:
                case MessageVenue venue:
                case MessagePhoto photo:
                case MessageVideo video:
                case MessageAnimation animation:
                    return true;
                case MessageAlbum album:
                    return album.IsMedia;
                case MessageInvoice invoice:
                    return width && invoice.GetPhoto() != null;
                default:
                    return false;
            }
        }
    }
}
