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
                    Background = resources["SystemControlTransparentBrush"] as Brush,
                    Padding = new Thickness(8, 1, 8, 1),
                    Margin = new Thickness(0, 0, 4, 4),
                    MinHeight = 30,
                    IsHitTestVisible = !paid,
                    IsTabStop = !paid
                };
                var chip = new Border
                {
                    Background = resources[reaction.IsChosen ? "KhoilegramSelectionBrush" : "KhoilegramReactionChipBrush"] as Brush,
                    BorderBrush = resources[reaction.IsChosen ? "KhoilegramAccentBrush" : "SystemControlTransparentBrush"] as Brush,
                    BorderThickness = new Thickness(1),
                    CornerRadius = new CornerRadius(15),
                    Margin = new Thickness(0, 0, 4, 3)
                };
                button.Margin = new Thickness();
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
                        Tag = (message, reaction, content)
                    };
                    details.Click += ReactionDetails_Click;
                    AutomationProperties.SetName(details, $"{LocaleService.Current.GetString("Additional.ReactionDetailsTitle")} · {label} {reaction.TotalCount:N0}");
                    button.Padding = new Thickness(8, 1, 2, 1);
                    chip.Child = new StackPanel { Orientation = Orientation.Horizontal, Children = { button, details } };
                }
                else
#endif
                {
                    AddReactionCount(message, reaction, content, !paid);
                    chip.Child = button;
                }
                Reactions.Children.Add(chip);

#if MODERN_TDLIB
                if (reaction.Type is ReactionTypeCustomEmoji customEmoji)
                {
                    customIcons[customEmoji.CustomEmojiId] = emojiLabel;
                }
#endif
            }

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
        private void ReactionDetails_Click(object sender, RoutedEventArgs args)
        {
            if (!(sender is Button button) ||
                !(button.Tag is ValueTuple<MessageViewModel, MessageReaction, StackPanel> entry) ||
                entry.Item1 != _message || entry.Item1.Id == 0)
            {
                return;
            }

            var icon = entry.Item3.Children.FirstOrDefault();
            var emoji = (icon as TextBlock)?.Text ?? (entry.Item2.Type as ReactionTypeEmoji)?.Emoji ?? "?";
            try
            {
                new ReactionDetailsView().ShowAt(button, entry.Item1, emoji, (icon as Image)?.Source);
            }
            catch (Exception error)
            {
                PushDiagnostics.Write("message.reaction_details", $"result=flyout_failed;hresult=0x{error.HResult:X8}");
            }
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
