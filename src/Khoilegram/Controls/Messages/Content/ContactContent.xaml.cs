using System;
using Telegram.Td.Api;
using Khoilegram.Common;
using Khoilegram.ViewModels;
using Windows.Foundation;
using Windows.Storage.Streams;
using Windows.ApplicationModel.DataTransfer;
using Windows.ApplicationModel.Contacts;
using Windows.UI.Xaml;
using Windows.UI.Xaml.Controls;
using Point = Windows.Foundation.Point;

namespace Khoilegram.Controls.Messages.Content
{
    public sealed partial class ContactContent : Grid, IContent
    {
        private MessageViewModel _message;
        private readonly Button _copyPhoneButton;
        public MessageViewModel Message => _message;

        public ContactContent(MessageViewModel message)
        {
            InitializeComponent();
            _copyPhoneButton = new Button
            {
                Content = new FontIcon { Glyph = "\uE8C8", FontSize = 16 },
                Background = null,
                BorderThickness = new Thickness(0),
                Padding = new Thickness(8, 4, 8, 4),
                HorizontalAlignment = HorizontalAlignment.Right,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 0, 4, 0),
                Visibility = Visibility.Collapsed
            };
            _copyPhoneButton.Click += CopyPhone_Click;
            Grid.SetRow(_copyPhoneButton, 0);
            Grid.SetColumn(_copyPhoneButton, 1);
            Children.Add(_copyPhoneButton);
            UpdateMessage(message);
        }

        public void UpdateMessage(MessageViewModel message)
        {
            _message = message;

            var contact = message.Content as MessageContact;
            if (contact == null)
            {
                return;
            }

            var user = message.ProtoService.GetUser(contact.Contact.UserId);
            if (user != null)
            {
                Photo.Source = PlaceholderHelper.GetUser(message.ProtoService, user, 48);

                Title.Text = user.GetFullName();
                Subtitle.Text = PhoneNumber.Format(contact.Contact.PhoneNumber);
            }
            else
            {
                Photo.Source = PlaceholderHelper.GetNameForUser(contact.Contact.FirstName, contact.Contact.LastName, 48);

                Title.Text = contact.Contact.GetFullName();
                Subtitle.Text = PhoneNumber.Format(contact.Contact.PhoneNumber);
            }

            // A Telegram contact can be sent without a vCard. Keep the details
            // action available so the recipient can open the native contact card
            // populated from the name and phone number as well.
            Button.Visibility = !string.IsNullOrWhiteSpace(contact.Contact.Vcard)
                || !string.IsNullOrWhiteSpace(contact.Contact.FirstName)
                || !string.IsNullOrWhiteSpace(contact.Contact.LastName)
                || !string.IsNullOrWhiteSpace(contact.Contact.PhoneNumber)
                ? Visibility.Visible
                : Visibility.Collapsed;
            _copyPhoneButton.Visibility = string.IsNullOrWhiteSpace(contact.Contact.PhoneNumber) ? Visibility.Collapsed : Visibility.Visible;
        }

        public bool IsValid(MessageContent content, bool primary)
        {
            return content is MessageContact;
        }

        private void Photo_Click(object sender, RoutedEventArgs e)
        {
            var contact = _message.Content as MessageContact;
            if (contact == null)
            {
                return;
            }

            _message.Delegate.OpenUser(contact.Contact.UserId);
        }

        private async void Button_Click(object sender, RoutedEventArgs e)
        {
            var contact = _message.Content as MessageContact;
            if (contact == null)
            {
                return;
            }

            try
            {
                if (!ApiInfo.IsFullExperience)
                {
                    var file = await Windows.Storage.ApplicationData.Current.TemporaryFolder.CreateFileAsync(
                        "Contact.vcf", Windows.Storage.CreationCollisionOption.GenerateUniqueName);
                    var shared = contact.Contact;
                    var name = EscapeVCardField((shared.FirstName + " " + shared.LastName).Trim());
                    var data = "BEGIN:VCARD\r\nVERSION:3.0\r\n"
                        + "N:" + EscapeVCardField(shared.LastName) + ";" + EscapeVCardField(shared.FirstName) + ";;;\r\n"
                        + "FN:" + name + "\r\nTEL;TYPE=CELL:" + EscapeVCardField(shared.PhoneNumber) + "\r\nEND:VCARD\r\n";
                    await Windows.Storage.FileIO.WriteTextAsync(file, data);
                    if (await Windows.System.Launcher.LaunchFileAsync(file)) return;
                    await file.DeleteAsync();
                }
                else
                {
                    var shared = contact.Contact;
                    var system = new Windows.ApplicationModel.Contacts.Contact
                    {
                        FirstName = shared.FirstName,
                        LastName = shared.LastName
                    };
                    if (!string.IsNullOrWhiteSpace(shared.Vcard))
                    {
                        using (var stream = new InMemoryRandomAccessStream())
                        {
                            using (var writer = new DataWriter(stream.GetOutputStreamAt(0)))
                            {
                                writer.WriteString(shared.Vcard);
                                await writer.StoreAsync();
                                await writer.FlushAsync();
                            }
                            stream.Seek(0);
                            system = await ContactManager.ConvertVCardToContactAsync(
                                RandomAccessStreamReference.CreateFromStream(stream)) ?? system;
                        }
                    }
                    if (system.Phones.Count == 0 && !string.IsNullOrWhiteSpace(shared.PhoneNumber))
                        system.Phones.Add(new ContactPhone { Number = shared.PhoneNumber, Kind = ContactPhoneKind.Mobile });

                    var transform = TransformToVisual(Window.Current.Content as UIElement);
                    var point = transform.TransformPoint(new Point());
                    ContactManager.ShowContactCard(system, new Rect(point.X, point.Y, ActualWidth, ActualHeight));
                    return;
                }
            }
            catch (Exception error)
            {
                Logs.PushDiagnostics.WriteException("message.contact_card", error);
            }

            var number = contact.Contact.PhoneNumber;
            if (!string.IsNullOrWhiteSpace(number))
            {
                var result = await MessagePopup.ShowAsync(number, Strings.Resources.AddContactTitle,
                    Strings.Resources.Copy, Strings.Resources.Cancel);
                if (result == ContentDialogResult.Primary) CopyPhoneNumber(number);
            }
        }

        private static string EscapeVCardField(string value)
        {
            return (value ?? string.Empty).Replace("\\", "\\\\").Replace(";", "\\;").Replace(",", "\\,")
                .Replace("\r\n", "\\n").Replace("\r", "\\n").Replace("\n", "\\n");
        }

        private async void CopyPhone_Click(object sender, RoutedEventArgs e)
        {
            var contact = (_message?.Content as MessageContact)?.Contact;
            if (contact == null || string.IsNullOrWhiteSpace(contact.PhoneNumber)) return;

            CopyPhoneNumber(contact.PhoneNumber);
            await MessagePopup.ShowAsync(Strings.Resources.PhoneCopied, Strings.Resources.AppName, Strings.Resources.OK);
        }

        private static void CopyPhoneNumber(string number)
        {
            var package = new DataPackage();
            package.SetText(number);
            Clipboard.SetContent(package);
        }
    }
}
