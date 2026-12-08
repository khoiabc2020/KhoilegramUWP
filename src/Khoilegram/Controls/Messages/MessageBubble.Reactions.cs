using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using Telegram.Td.Api;
using Khoilegram.Common;
using Khoilegram.Logs;
using Khoilegram.Services;
using Khoilegram.ViewModels;
using Windows.UI.Text;
using Windows.UI.Xaml;
using Windows.UI.Xaml.Automation;
using Windows.UI.Xaml.Controls;
using Windows.UI.Xaml.Media;

namespace Khoilegram.Controls.Messages
{
    public sealed partial class MessageBubble
    {
        private int _reactionVersion;

        private void UpdateMessageReactions(MessageViewModel message)
        {
            var version = ++_reactionVersion;
            Reactions.Children.Clear();
            var reactions = message.InteractionInfo?.Reactions?.Reactions;
            if (reactions == null)
            {
                Reactions.Visibility = Visibility.Collapsed;
                return;
            }

#if MODERN_TDLIB
            var customIcons = new Dictionary<long, TextBlock>();
#endif
            foreach (var reaction in reactions)
            {
                if (reaction.TotalCount <= 0)
                {
                    continue;
                }

                bool paid = false;
                string label;
                switch (reaction.Type)
                {
                    case ReactionTypeEmoji emoji:
                        label = emoji.Emoji;
                        break;
#if MODERN_TDLIB
                    case ReactionTypeCustomEmoji _:
                        label = "✦";
                        break;
                    case ReactionTypePaid _:
                        label = "⭐";
                        paid = true;
                        break;
#endif
                    default:
                        continue;
                }

                var emojiLabel = new TextBlock
                {
                    Text = label,
                    FontFamily = Theme.Current?["EmojiThemeFontFamily"] as FontFamily ?? new FontFamily("Segoe UI Emoji"),
                    FontSize = 19,
                    VerticalAlignment = VerticalAlignment.Center
                };
                var content = new StackPanel { Orientation = Orientation.Horizontal };
                content.Children.Add(emojiLabel);
                var resources = App.Current.Resources;
                var button = new Button
                {
                    Content = content,
                    Tag = reaction,
                    Style = resources["KhoilegramPillButtonStyle"] as Style,
                    Padding = new Thickness(8, 1, 8, 1),
                    Margin = new Thickness(0, 0, 4, 4),
                    MinHeight = 30,
                    IsHitTestVisible = !paid,
                    IsTabStop = !paid
                };
                if (reaction.IsChosen && resources["SystemControlHighlightListAccentLowBrush"] is Brush selected)
                {
                    button.Background = selected;
                }
                if (!reaction.IsChosen && resources["MessageForegroundBrush"] is Brush foreground)
                {
                    button.Foreground = foreground;
                }
                AutomationProperties.SetName(button, $"{label} {reaction.TotalCount:N0}");
                if (!paid)
                {
                    button.Click += Reaction_Click;
                }
#if MODERN_TDLIB
                if (!paid)
                {
                    var counts = new StackPanel { Orientation = Orientation.Horizontal };
                    AddReactionCount(message, reaction, counts, true);
                    var details = new Button
                    {
                        Content = counts,
                        Style = button.Style,
                        MinHeight = 30,
                        Padding = new Thickness(2, 1, 8, 1),
                        Background = button.Background,
                        Tag = message
                    };
                    details.Click += ReactionDetails_Click;
                    AutomationProperties.SetName(details, LocaleService.Current.GetString("Additional.ReactionDetailsTitle"));
                    button.Margin = new Thickness();
                    button.Padding = new Thickness(8, 1, 2, 1);
                    var chip = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 4, 4) };
                    chip.Children.Add(button);
                    chip.Children.Add(details);
                    Reactions.Children.Add(chip);
                }
                else
#endif
                {
                    AddReactionCount(message, reaction, content, !paid);
                    Reactions.Children.Add(button);
                }

#if MODERN_TDLIB
                if (reaction.Type is ReactionTypeCustomEmoji customEmoji)
                {
                    customIcons[customEmoji.CustomEmojiId] = emojiLabel;
                }
#endif
            }

            Reactions.HorizontalAlignment = message.IsOutgoing ? HorizontalAlignment.Right : HorizontalAlignment.Left;
            Reactions.Visibility = Reactions.Children.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
#if MODERN_TDLIB
            if (customIcons.Count > 0)
            {
                _ = LoadCustomReactionIconsAsync(message, version, customIcons);
            }
#endif
        }

        private static void AddReactionCount(MessageViewModel message, MessageReaction reaction, StackPanel content, bool showAvatars)
        {
            var initialCount = content.Children.Count;
            var senders = reaction.RecentSenderIds;
            if (showAvatars && senders != null && senders.Count > 0 && senders.Count <= 3 && senders.Count == reaction.TotalCount)
            {
                foreach (var sender in senders)
                {
                    ImageSource source = null;
                    if (message.ProtoService.TryGetUser(sender, out User user))
                    {
                        source = PlaceholderHelper.GetUser(message.ProtoService, user, 18);
                    }
                    else if (message.ProtoService.TryGetChat(sender, out Chat chat))
                    {
                        source = PlaceholderHelper.GetChat(message.ProtoService, chat, 18);
                    }
                    if (source == null)
                    {
                        break;
                    }
                    content.Children.Add(new ProfilePicture
                    {
                        Source = source,
                        Width = 18,
                        Height = 18,
                        Margin = new Thickness(content.Children.Count == initialCount ? 4 : -5, 0, 0, 0),
                        VerticalAlignment = VerticalAlignment.Center,
                        IsHitTestVisible = false,
                        IsTabStop = false
                    });
                }
                if (content.Children.Count == senders.Count + initialCount)
                {
                    return;
                }
                while (content.Children.Count > initialCount)
                {
                    content.Children.RemoveAt(content.Children.Count - 1);
                }
            }

            content.Children.Add(new TextBlock
            {
                Text = reaction.TotalCount.ToString("N0", CultureInfo.CurrentCulture),
                FontSize = 13,
                FontWeight = FontWeights.SemiBold,
                Margin = new Thickness(5, 0, 0, 0),
                VerticalAlignment = VerticalAlignment.Center
            });
        }

#if MODERN_TDLIB
        private async void ReactionDetails_Click(object sender, RoutedEventArgs args)
        {
            if (!(sender is Button button) || !(button.Tag is MessageViewModel message) || message != _message || message.Id == 0)
            {
                return;
            }

            button.IsEnabled = false;
            var locale = LocaleService.Current;
            var rows = new StackPanel();
            var feedback = new TextBlock { Text = Strings.Resources.Loading, TextWrapping = TextWrapping.Wrap };
            var more = new Button
            {
                Content = locale.GetString("Additional.ReactionDetailsMore"),
                Visibility = Visibility.Collapsed
            };
            var body = new StackPanel { Children = { rows, feedback, more } };
            var popup = new ContentPopup
            {
                Title = locale.GetString("Additional.ReactionDetailsTitle"),
                PrimaryButtonText = Strings.Resources.Close,
                Content = new ScrollViewer { Content = body, MaxHeight = 360 }
            };
            var offset = string.Empty;
            var isOpen = false;
            async Task LoadPageAsync()
            {
                more.IsEnabled = false;
                feedback.Text = Strings.Resources.Loading;
                feedback.Visibility = Visibility.Visible;
                try
                {
                    var result = await message.ProtoService.SendAsync(new GetMessageAddedReactions
                    {
                        ChatId = message.ChatId,
                        MessageId = message.Id,
                        Offset = offset,
                        Limit = 20
                    });
                    if (!isOpen)
                    {
                        return;
                    }
                    if (result is AddedReactions page)
                    {
                        foreach (var item in page.Reactions)
                        {
                            rows.Children.Add(CreateReactionDetailsRow(message, item));
                        }
                        more.Visibility = !string.IsNullOrEmpty(page.NextOffset) && page.NextOffset != offset
                            ? Visibility.Visible : Visibility.Collapsed;
                        offset = page.NextOffset;
                        more.IsEnabled = true;
                        if (rows.Children.Count != 0)
                        {
                            feedback.Visibility = Visibility.Collapsed;
                            return;
                        }
                    }
                }
                catch (Exception error)
                {
                    PushDiagnostics.Write("message.reaction_details", $"result=failed;hresult=0x{error.HResult:X8}");
                    more.IsEnabled = true;
                }
                feedback.Text = locale.GetString("Additional.ReactionDetailsUnavailable");
            }

            more.Click += async (s, e) => await LoadPageAsync();
            popup.Opened += async (s, e) =>
            {
                isOpen = true;
                await LoadPageAsync();
            };
            popup.Closed += (s, e) => isOpen = false;
            try
            {
                await popup.ShowQueuedAsync();
            }
            catch (Exception error)
            {
                PushDiagnostics.Write("message.reaction_details", $"result=dialog_failed;hresult=0x{error.HResult:X8}");
            }
            finally
            {
                button.IsEnabled = true;
            }
        }

        private static Grid CreateReactionDetailsRow(MessageViewModel message, AddedReaction reaction)
        {
            var name = LocaleService.Current.GetString("Additional.ReactionDetailsUnknownSender");
            ImageSource photo = null;
            if (message.ProtoService.TryGetUser(reaction.SenderId, out User user))
            {
                name = user.GetFullName();
                photo = PlaceholderHelper.GetUser(message.ProtoService, user, 36);
            }
            else if (message.ProtoService.TryGetChat(reaction.SenderId, out Chat chat))
            {
                name = chat.Title;
                photo = PlaceholderHelper.GetChat(message.ProtoService, chat, 36);
            }
            var icon = reaction.Type is ReactionTypeEmoji emoji ? emoji.Emoji : reaction.Type is ReactionTypePaid ? "⭐" : "✦";
            var photoView = new ProfilePicture { Source = photo, Width = 36, Height = 36 };
            var title = new TextBlock { Text = name, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis, Margin = new Thickness(10, 0, 8, 0) };
            var glyph = new TextBlock
            {
                Text = icon, FontSize = 21, VerticalAlignment = VerticalAlignment.Center,
                FontFamily = Theme.Current?["EmojiThemeFontFamily"] as FontFamily ?? new FontFamily("Segoe UI Emoji")
            };
            var row = new Grid { MinHeight = 44, Margin = new Thickness(0, 0, 0, 4) };
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            Grid.SetColumn(title, 1);
            Grid.SetColumn(glyph, 2);
            row.Children.Add(photoView);
            row.Children.Add(title);
            row.Children.Add(glyph);
            return row;
        }

        private async Task LoadCustomReactionIconsAsync(MessageViewModel message, int version, Dictionary<long, TextBlock> labels)
        {
            try
            {
                var service = message.ProtoService;
                var result = await service.SendAsync(new GetCustomEmojiStickers { CustomEmojiIds = labels.Keys.ToArray() }) as Stickers;
                if (result == null)
                {
                    return;
                }
                foreach (var sticker in result.StickersValue)
                {
                    if (_message != message || version != _reactionVersion)
                    {
                        return;
                    }
                    if (!(sticker.FullType is StickerFullTypeCustomEmoji custom) || !labels.TryGetValue(custom.CustomEmojiId, out var label))
                    {
                        continue;
                    }

                    var item = new EmojiPickerItem(sticker);
                    label.Text = item.Label;
                    await item.LoadThumbnailAsync(service);
                    if (_message == message && version == _reactionVersion && item.Thumbnail != null && label.Parent is StackPanel panel)
                    {
                        panel.Children.RemoveAt(0);
                        panel.Children.Insert(0, new Image
                        {
                            Source = item.Thumbnail,
                            Width = 20,
                            Height = 20,
                            VerticalAlignment = VerticalAlignment.Center
                        });
                    }
                }
            }
            catch (Exception error)
            {
                PushDiagnostics.Write("message.reaction_icon", $"result=failed;hresult=0x{error.HResult:X8}");
            }
        }
#endif

        private void Reaction_Click(object sender, RoutedEventArgs e)
        {
            var message = _message;
            if (message == null || message.Id == 0 || !(sender is Button button) ||
                !(button.Tag is MessageReaction reaction))
            {
                return;
            }

#if MODERN_TDLIB
            if (message.Delegate is DialogViewModel dialog)
            {
                dialog.ToggleMessageReaction(message, reaction.Type, "chip");
                return;
            }
#endif
            var function = reaction.IsChosen
                ? (Function)new RemoveMessageReaction(message.ChatId, message.Id, reaction.Type)
                : new AddMessageReaction(message.ChatId, message.Id, reaction.Type, false, false);
            message.ProtoService.Send(function, result =>
            {
                if (result is Error error)
                {
                    PushDiagnostics.Write("message.reaction", $"result=failed;operation=chip;code={error.Code}");
                }
            });
        }
    }
}
