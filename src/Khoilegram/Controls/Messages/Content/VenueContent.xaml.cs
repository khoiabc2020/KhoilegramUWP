using System;
using System.Globalization;
using Telegram.Td.Api;
using Khoilegram.Common;
using Khoilegram.ViewModels;
using Windows.UI.Xaml;
using Windows.UI.Xaml.Controls;
using Windows.UI.Xaml.Media.Imaging;

// The User Control item template is documented at https://go.microsoft.com/fwlink/?LinkId=234236

namespace Khoilegram.Controls.Messages.Content
{
    public sealed partial class VenueContent : Grid, IContent
    {
        private MessageViewModel _message;
        private int _mapRequestId;
        public MessageViewModel Message => _message;

        public VenueContent(MessageViewModel message)
        {
            InitializeComponent();
            UpdateMessage(message);
        }

        public void UpdateMessage(MessageViewModel message)
        {
            _message = message;

            var venue = message.Content as MessageVenue;
            if (venue == null)
            {
                return;
            }

            Texture.Source = null;
            Texture.Constraint = message;
            LoadMapThumbnailAsync(message, venue.Venue.Location, ++_mapRequestId);

            if (string.IsNullOrEmpty(venue.Venue.Type))
            {
                VenueDot.Visibility = Visibility.Visible;
                VenueGlyph.UriSource = null;
            }
            else
            {
                VenueDot.Visibility = Visibility.Collapsed;
                VenueGlyph.UriSource = new Uri(string.Format("https://ss3.4sqi.net/img/categories_v2/{0}_88.png", venue.Venue.Type));
            }
        }

        private async void LoadMapThumbnailAsync(MessageViewModel message, Location location, int requestId)
        {
            try
            {
                var scale = ApiInfo.LimitedMediaBudget ? 1 : 2;
                var file = await message.ProtoService.SendAsync(new GetMapThumbnailFile(location, 15, 320, 200, scale, message.ChatId)) as File;
                if (file == null || requestId != _mapRequestId)
                {
                    return;
                }

                if (!file.Local.IsDownloadingCompleted)
                {
                    file = await message.ProtoService.SendAsync(new DownloadFile(file.Id, 1, 0, 0, true)) as File;
                    if (file == null || requestId != _mapRequestId || !file.Local.IsDownloadingCompleted)
                    {
                        return;
                    }
                }

                if (!string.IsNullOrEmpty(file.Local.Path))
                {
                    Texture.Source = new BitmapImage(new Uri("file:///" + file.Local.Path));
                }
            }
            catch (Exception ex)
            {
                Logs.PushDiagnostics.WriteException("venue.map", ex);
            }
        }

        public bool IsValid(MessageContent content, bool primary)
        {
            return content is MessageVenue;
        }

        private void Button_Click(object sender, RoutedEventArgs e)
        {
            var venue = _message.Content as MessageVenue;
            if (venue == null)
            {
                return;
            }

            User senderUser = null;
            Chat senderChat = null;
            _message.ProtoService.TryGetUser(_message.SenderId, out senderUser);
            if (senderUser == null)
            {
                _message.ProtoService.TryGetChat(_message.SenderId, out senderChat);
            }

            var title = !string.IsNullOrWhiteSpace(venue.Venue.Title)
                ? venue.Venue.Title
                : (senderUser != null ? senderUser.GetFullName() : (senderChat != null ? _message.ProtoService.GetTitle(senderChat) : null));

            if (!Views.LocationViewPage.Show(new Views.LocationViewArgs
            {
                Location = venue.Venue.Location,
                Title = title,
                Subtitle = venue.Venue.Address,
                SenderUser = senderUser,
                SenderChat = senderChat,
                ProtoService = _message.ProtoService
            }))
            {
                _message.Delegate.OpenLocation(venue.Venue.Location, title);
            }
        }
    }
}
