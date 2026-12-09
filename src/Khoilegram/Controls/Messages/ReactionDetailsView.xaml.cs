using System;
using System.Collections.ObjectModel;
using System.Globalization;
using System.Threading.Tasks;
using Khoilegram.Common;
using Khoilegram.Services;
using Khoilegram.ViewModels;
using Telegram.Td.Api;
using Windows.UI.ViewManagement;
using Windows.UI.Xaml;
using Windows.UI.Xaml.Controls;
using Windows.UI.Xaml.Controls.Primitives;
using Windows.UI.Xaml.Media;

namespace Khoilegram.Controls.Messages
{
    public sealed partial class ReactionDetailsView : UserControl
    {
        public ObservableCollection<ReactionDetailEntry> Entries { get; } = new ObservableCollection<ReactionDetailEntry>();

#if MODERN_TDLIB
        private readonly string _loadMore = LocaleService.Current.GetString("Additional.ReactionDetailsMore");
        private string _offset = string.Empty;
        private bool _closed;

        internal ReactionDetailsView()
        {
            InitializeComponent();
        }

        internal void ShowAt(Button anchor, MessageViewModel message, string emoji, ImageSource thumbnail)
        {
            var viewport = ApplicationView.GetForCurrentView().VisibleBounds;
            Width = Math.Max(184, Math.Min(348, viewport.Width - 32));
            Rows.MaxHeight = Math.Max(68, Math.Min(280, viewport.Height - 152));
            if (Window.Current.Content is FrameworkElement root)
            {
                RequestedTheme = root.RequestedTheme;
            }
            SummaryEmoji.Text = emoji;
            if (thumbnail != null)
            {
                SummaryEmoji.Visibility = Visibility.Collapsed;
                SummaryImage.Source = thumbnail;
                SummaryImage.Visibility = Visibility.Visible;
            }

            var reactions = message.InteractionInfo?.Reactions?.Reactions;
            var total = 0L;
            if (reactions != null)
            {
                foreach (var reaction in reactions)
                {
                    total += reaction.TotalCount;
                }
            }
            SummaryCount.Text = total.ToString("N0", CultureInfo.CurrentCulture);

            var flyout = new Flyout
            {
                Content = this,
                Placement = FlyoutPlacementMode.Top,
                FlyoutPresenterStyle = (Style)Resources["ReactionFlyoutPresenterStyle"]
            };
            var service = message.ProtoService;
            var chatId = message.ChatId;
            var messageId = message.Id;
            Close.Click += (sender, args) => flyout.Hide();
            More.Click += async (sender, args) => await LoadPageAsync(service, chatId, messageId);
            flyout.Opened += async (sender, args) => await LoadPageAsync(service, chatId, messageId);
            flyout.Closed += (sender, args) => _closed = true;
            flyout.ShowAt(anchor);
        }

        private async Task LoadPageAsync(IProtoService service, long chatId, long messageId)
        {
            More.IsEnabled = false;
            Feedback.Text = Strings.Resources.Loading;
            Feedback.Visibility = Visibility.Visible;
            try
            {
                var result = await service.SendAsync(new GetMessageAddedReactions
                {
                    ChatId = chatId,
                    MessageId = messageId,
                    Offset = _offset,
                    Limit = 20
                });
                if (_closed)
                {
                    return;
                }

                if (result is AddedReactions page)
                {
                    foreach (var reaction in page.Reactions)
                    {
                        Entries.Add(CreateEntry(service, reaction));
                    }
                    Rows.Visibility = Entries.Count == 0 ? Visibility.Collapsed : Visibility.Visible;
                    Feedback.Text = Strings.Resources.NoResult;
                    Feedback.Visibility = Entries.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
                    More.Content = _loadMore;
                    More.Visibility = !string.IsNullOrEmpty(page.NextOffset) && page.NextOffset != _offset
                        ? Visibility.Visible : Visibility.Collapsed;
                    _offset = page.NextOffset;
                    More.IsEnabled = true;
                    return;
                }
            }
            catch (Exception error)
            {
                Logs.PushDiagnostics.Write("message.reaction_details", $"result=failed;hresult=0x{error.HResult:X8}");
            }
            if (!_closed)
            {
                Feedback.Text = LocaleService.Current.GetString("Additional.ReactionDetailsUnavailable");
                More.Content = Strings.Resources.Retry;
                More.Visibility = Visibility.Visible;
                More.IsEnabled = true;
            }
        }

        private static ReactionDetailEntry CreateEntry(IProtoService service, AddedReaction reaction)
        {
            var name = LocaleService.Current.GetString("Additional.ReactionDetailsUnknownSender");
            ImageSource photo = null;
            if (service.TryGetUser(reaction.SenderId, out User user))
            {
                name = user.GetFullName();
                photo = PlaceholderHelper.GetUser(service, user, 38);
            }
            else if (service.TryGetChat(reaction.SenderId, out Chat chat))
            {
                name = chat.Title;
                photo = PlaceholderHelper.GetChat(service, chat, 38);
            }

            var emoji = reaction.Type is ReactionTypeEmoji standard ? standard.Emoji :
                reaction.Type is ReactionTypePaid ? "⭐" : "✦";
            var time = reaction.Date > 0 ? Locale.FormatDateAudio(reaction.Date) : string.Empty;
            return new ReactionDetailEntry(name, photo, emoji, time);
        }
#endif
    }

    public sealed class ReactionDetailEntry
    {
        public ReactionDetailEntry(string name, ImageSource photo, string emoji, string time)
        {
            Name = name;
            Photo = photo;
            Emoji = emoji;
            Time = time;
        }

        public string Name { get; }
        public ImageSource Photo { get; }
        public string Emoji { get; }
        public string Time { get; }
        public Visibility TimeVisibility => string.IsNullOrEmpty(Time) ? Visibility.Collapsed : Visibility.Visible;
    }
}
