using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using Khoilegram.Common;
using Khoilegram.ViewModels;
using Khoilegram.Services;
using Windows.ApplicationModel.Contacts;
using Windows.ApplicationModel.DataTransfer;
using Windows.System;
using Windows.UI.Xaml;
using Windows.UI.Xaml.Controls;
using Windows.UI.Xaml.Navigation;

namespace Khoilegram.Views
{
    public sealed partial class InvitePage : Page
    {
        private readonly InviteViewModel _viewModel;
        private Uri _profileLink;
        private DateTimeOffset? _profileLinkExpiresAt;
        private readonly List<InviteRecipient> _contacts = new List<InviteRecipient>();
        private DataTransferManager _shareManager;
        private int _loadVersion;
        private bool _loading;
        private bool _contactsUnavailable;

        public InvitePage()
        {
            InitializeComponent();
            _viewModel = TLContainer.Current.Resolve<InviteViewModel>();
        }

        protected override async void OnNavigatedTo(NavigationEventArgs e)
        {
            base.OnNavigatedTo(e);
            var version = ++_loadVersion;
            var loadLink = LoadProfileLinkAsync();
            _loading = true;
            _contactsUnavailable = false;
            _contacts.Clear();
            RefreshContacts();

            try
            {
                var store = await ContactManager.RequestStoreAsync(ContactStoreAccessType.AllContactsReadOnly);
                var contacts = store == null ? null : await store.FindContactsAsync();
                if (version != _loadVersion)
                {
                    return;
                }

                _contactsUnavailable = contacts == null;
                if (contacts != null)
                {
                    var numbers = new HashSet<string>();
                    foreach (var contact in contacts.OrderBy(item => item.DisplayName, StringComparer.CurrentCultureIgnoreCase))
                    {
                        foreach (var phone in contact.Phones)
                        {
                            var number = phone.Number?.Trim();
                            var digits = NormalizeNumber(number);
                            if (digits.Length > 0 && numbers.Add(digits))
                            {
                                _contacts.Add(new InviteRecipient(contact.DisplayName, number, digits));
                            }
                        }
                    }
                }
            }
            catch (Exception)
            {
                if (version == _loadVersion)
                {
                    _contactsUnavailable = true;
                }
            }
            finally
            {
                if (version == _loadVersion)
                {
                    _loading = false;
                    RefreshContacts();
                }
            }
            await loadLink;
        }

        private async Task<Uri> LoadProfileLinkAsync()
        {
            if (_profileLink != null && (_profileLinkExpiresAt == null || _profileLinkExpiresAt > DateTimeOffset.UtcNow))
            {
                return _profileLink;
            }

            var version = _loadVersion;
            ProfileLink.Text = Strings.Resources.Loading;
            SetLinkActionsEnabled(false);
            RetryLinkButton.Visibility = Visibility.Collapsed;

            try
            {
                var profile = await _viewModel.GetProfileLinkAsync();
                if (version != _loadVersion)
                {
                    return null;
                }

                _profileLink = profile.Url;
                _profileLinkExpiresAt = profile.ExpiresAt;
            }
            catch (Exception)
            {
                if (version != _loadVersion)
                {
                    return null;
                }
                _profileLink = null;
            }

            ProfileLink.Text = _profileLink?.AbsoluteUri ?? Text("InviteProfileLinkUnavailable");
            RetryLinkButton.Visibility = _profileLink == null ? Visibility.Visible : Visibility.Collapsed;
            SetLinkActionsEnabled(_profileLink != null);
            return _profileLink;
        }

        private void SetLinkActionsEnabled(bool enabled)
        {
            ShareButton.IsEnabled = CopyButton.IsEnabled = enabled;
            UpdateSelection();
        }

        private async void RetryLink_Click(object sender, RoutedEventArgs e)
        {
            await LoadProfileLinkAsync();
        }

        protected override void OnNavigatedFrom(NavigationEventArgs e)
        {
            _loadVersion++;
            _profileLink = null;
            _profileLinkExpiresAt = null;
            if (_shareManager != null)
            {
                _shareManager.DataRequested -= InviteDataRequested;
                _shareManager = null;
            }
            base.OnNavigatedFrom(e);
        }

        private void ContactQuery_TextChanged(object sender, TextChangedEventArgs e)
        {
            if (ContactList != null)
            {
                RefreshContacts();
            }
        }

        private void RefreshContacts()
        {
            var query = ContactQuery.Text.Trim();
            var digits = NormalizeNumber(query);
            var comparison = CultureInfo.CurrentCulture.CompareInfo;
            var rows = _contacts.Where(contact => query.Length == 0 ||
                comparison.IndexOf(contact.Name, query, CompareOptions.IgnoreCase | CompareOptions.IgnoreNonSpace) >= 0 ||
                digits.Length > 0 && contact.Digits.Contains(digits)).ToArray();

            ContactList.ItemsSource = rows;
            ContactsProgress.IsActive = _loading;
            ContactsStatus.Text = _loading || rows.Length > 0 ? string.Empty
                : _contactsUnavailable ? Text("InviteContactsUnavailable")
                : query.Length > 0 ? Strings.Resources.NoResult : Strings.Resources.NoContacts;
            UpdateSelection();
        }

        private void ContactSelectionChanged(object sender, RoutedEventArgs e)
        {
            if (sender is CheckBox checkBox && checkBox.DataContext is InviteRecipient recipient)
            {
                recipient.Selected = checkBox.IsChecked == true;
            }
            UpdateSelection();
        }

        private void UpdateSelection()
        {
            if (SmsButton == null)
            {
                return;
            }
            var count = _contacts.Count(contact => contact.Selected);
            SmsButton.IsEnabled = count > 0 && ShareButton.IsEnabled;
            SmsButton.Content = count > 0 ? string.Format(Text("InviteSmsCount"), count) : Text("InviteSms");
        }

        private async void InviteSms_Click(object sender, RoutedEventArgs e)
        {
            var link = await LoadProfileLinkAsync();
            if (link == null)
            {
                return;
            }

            var numbers = _contacts.Where(contact => contact.Selected)
                .Select(contact => (contact.Number.StartsWith("+", StringComparison.Ordinal) ? "+" : string.Empty) + contact.Digits);
            var recipients = string.Join(";", numbers);
            if (recipients.Length == 0)
            {
                return;
            }

            try
            {
                var uri = new Uri("ms-chat:?Addresses=" + Uri.EscapeDataString(recipients) + "&Body=" + Uri.EscapeDataString(FormatInvite(link)));
                if (await Launcher.LaunchUriAsync(uri))
                {
                    return;
                }
            }
            catch (Exception)
            {
            }
            ShareInvite(link);
        }

        private async void ShareInvite_Click(object sender, RoutedEventArgs e)
        {
            var link = await LoadProfileLinkAsync();
            if (link != null)
            {
                ShareInvite(link);
            }
        }

        private void ShareInvite(Uri link)
        {
            try
            {
                if (_shareManager == null)
                {
                    _shareManager = DataTransferManager.GetForCurrentView();
                    _shareManager.DataRequested += InviteDataRequested;
                }
                DataTransferManager.ShowShareUI();
            }
            catch (Exception)
            {
                CopyInvite(link);
            }
        }

        private void InviteDataRequested(DataTransferManager sender, DataRequestedEventArgs args)
        {
            var link = _profileLink;
            if (link == null)
            {
                args.Request.FailWithDisplayText(Text("InviteProfileLinkUnavailable"));
                return;
            }

            args.Request.Data.Properties.Title = Strings.Resources.InviteFriends;
            args.Request.Data.SetWebLink(link);
            args.Request.Data.SetText(FormatInvite(link));
        }

        private async void CopyInvite_Click(object sender, RoutedEventArgs e)
        {
            var link = await LoadProfileLinkAsync();
            if (link != null)
            {
                CopyInvite(link);
            }
        }

        private void CopyInvite(Uri link)
        {
            InviteStatus.Visibility = Visibility.Visible;
            try
            {
                var data = new DataPackage();
                data.SetText(link.AbsoluteUri);
                Clipboard.SetContent(data);
                InviteStatus.Text = Strings.Resources.TextCopied;
            }
            catch (Exception)
            {
                InviteStatus.Text = Strings.Resources.ErrorOccurred;
            }
        }

        private static string FormatInvite(Uri link) => string.Format(Text("InviteMessage"), link.AbsoluteUri);
        private static string Text(string key) => LocaleService.Current.GetString("Additional." + key);
        private static string NormalizeNumber(string number) =>
            new string((number ?? string.Empty).Where(character => character >= '0' && character <= '9').ToArray());

        public sealed class InviteRecipient
        {
            public string Name { get; }
            public string Number { get; }
            public string Digits { get; }
            public bool Selected { get; set; }

            public InviteRecipient(string name, string number, string digits)
            {
                Name = string.IsNullOrWhiteSpace(name) ? number : name;
                Number = number;
                Digits = digits;
            }
        }
    }
}
