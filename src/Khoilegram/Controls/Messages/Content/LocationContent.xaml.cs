using System;
using System.Globalization;
using Telegram.Td.Api;
using Khoilegram.Common;
using Khoilegram.Converters;
using Khoilegram.ViewModels;
using Windows.UI.Xaml;
using Windows.UI.Xaml.Controls;
using Windows.UI.Xaml.Media.Imaging;

namespace Khoilegram.Controls.Messages.Content
{
    public sealed partial class LocationContent : StackPanel, IContent
    {
        private MessageViewModel _message;
        private int _mapRequestId;
        public MessageViewModel Message => _message;

        public LocationContent(MessageViewModel message)
        {
            InitializeComponent();
            UpdateMessage(message);
        }

        public void UpdateMessage(MessageViewModel message)
        {
            _message = message;

            var location = message.Content as MessageLocation;
            if (location == null)
            {
                return;
            }

            Texture.Source = null;
            Texture.Constraint = message;
            LoadMapThumbnailAsync(message, location.Location, ++_mapRequestId);

            //VenueDot.Visibility = Visibility.Visible;
            //VenueGlyph.UriSource = null;

            if (location.GetLivePeriod() > 0)
            {
                var expired = BindConvert.Current.DateTime(message.Date + location.GetLivePeriod()) < DateTime.Now;
                if (expired)
                {
                    LivePanel.Visibility = Visibility.Collapsed;
                    PinDot.Visibility = Visibility.Visible;
                    PinPhoto.Source = null;
                }
                else
                {
                    LivePanel.Visibility = Visibility.Visible;
                    PinDot.Visibility = Visibility.Collapsed;

                    if (_message.ProtoService.TryGetUser(message.SenderId, out User senderUser))
                    {
                        PinPhoto.Source = PlaceholderHelper.GetUser(message.ProtoService, senderUser, 32);
                    }
                    else if (_message.ProtoService.TryGetChat(message.SenderId, out Chat senderChat))
                    {
                        PinPhoto.Source = PlaceholderHelper.GetChat(message.ProtoService, senderChat, 32);
                    }

                    Title.Text = Strings.Resources.AttachLiveLocation;
                    Subtitle.Text = Locale.FormatLocationUpdateDate(message.EditDate > 0 ? message.EditDate : message.Date);
                }
            }
            else
            {
                LivePanel.Visibility = Visibility.Collapsed;
                PinDot.Visibility = Visibility.Visible;
                PinPhoto.Source = null;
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
                Logs.PushDiagnostics.WriteException("location.map", ex);
            }
        }

        public bool IsValid(MessageContent content, bool primary)
        {
            return content is MessageLocation;
        }

        private void Button_Click(object sender, RoutedEventArgs e)
        {
            var location = _message.Content as MessageLocation;
            if (location == null)
            {
                return;
            }

            if (location.GetLivePeriod() > 0)
            {
                _message.Delegate.OpenLiveLocation(_message);
            }
            else
            {
                User senderUser = null;
                Chat senderChat = null;
                string title = null;
                if (_message.ProtoService.TryGetUser(_message.SenderId, out senderUser))
                {
                    title = senderUser.GetFullName();
                }
                else if (_message.ProtoService.TryGetChat(_message.SenderId, out senderChat))
                {
                    title = _message.ProtoService.GetTitle(senderChat);
                }

                if (!Views.LocationViewPage.Show(new Views.LocationViewArgs
                {
                    Location = location.Location,
                    Title = title,
                    SenderUser = senderUser,
                    SenderChat = senderChat,
                    ProtoService = _message.ProtoService
                }))
                {
                    _message.Delegate.OpenLocation(location.Location, title);
                }
            }
        }
    }
}
