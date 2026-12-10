using System;
using System.ComponentModel;
using Khoilegram.Controls.Cells;
using Khoilegram.Services;
using Telegram.Td.Api;
using Khoilegram.Common;
using Khoilegram.ViewModels;
using Khoilegram.ViewModels.Chats;
using Windows.Foundation.Metadata;
using Windows.UI.Core;
using Windows.UI.ViewManagement;
using Windows.UI.Xaml;
using Windows.UI.Xaml.Controls;
using Windows.UI.Xaml.Automation;
using Windows.UI.Xaml.Documents;
using Windows.UI.Xaml.Input;
using Windows.UI.Xaml.Media;
using static Khoilegram.Controls.Chats.ChatTextBox;

namespace Khoilegram.Controls.Chats
{
    public sealed partial class ChatSearchBar : UserControl
    {
        public ChatSearchViewModel ViewModel => DataContext as ChatSearchViewModel;
        private bool _updatingField;
        private string _queryBeforeMember;
        private MessageSender _senderBeforeMember;
        private bool _showResults;

        public ChatSearchBar()
        {
            InitializeComponent();

            if (ApiInfo.CanUsePreviewKeyDownEvent)
            {
                Field.PreviewKeyDown += OnKeyDown;
            }
            else
            {
                Field.AddHandler(UIElement.KeyDownEvent, new KeyEventHandler(OnKeyDown), true);
            }
        }

        public void MoveHeaderTo(ContentPresenter host)
        {
            SearchLayout.Children.Remove(SearchHeader);
            SearchHeader.Visibility = Visibility.Collapsed;
            host.Content = SearchHeader;
        }

        public void Update(ChatSearchViewModel viewModel)
        {
            var previous = ViewModel;
            if (ReferenceEquals(previous, viewModel))
            {
                return;
            }

            if (previous != null)
            {
                previous.PropertyChanged -= Search_PropertyChanged;
            }

            _showResults = false;
            _queryBeforeMember = null;
            _senderBeforeMember = null;
            DataContext = viewModel;
            Bindings.Update();

            _updatingField = true;
            Field.From = null;
            Field.Filter = null;
            Field.Header = null;
            Field.State = ChatSearchState.Text;
            Field.Text = viewModel?.Query ?? string.Empty;
            _updatingField = false;
            UpdateDeleteButton();

            var active = viewModel != null;
            Visibility = SearchHeader.Visibility = active ? Visibility.Visible : Visibility.Collapsed;
            ToolsPanel.Visibility = active && (viewModel.Dialog.Type == DialogType.History || viewModel.Dialog.Type == DialogType.Thread)
                ? Visibility.Visible : Visibility.Collapsed;
            UpdateResultMode();
            if (active)
            {
                viewModel.PropertyChanged += Search_PropertyChanged;
                Field.Focus(FocusState.Keyboard);
            }
        }

        private void Search_PropertyChanged(object sender, PropertyChangedEventArgs e)
        {
            if (e.PropertyName == nameof(ChatSearchViewModel.HasResults) ||
                e.PropertyName == nameof(ChatSearchViewModel.Autocomplete))
            {
                UpdateResultMode();
            }
        }

        private void UpdateResultMode()
        {
            var choosingFilter = ViewModel?.Autocomplete != null;
            ResultList.Visibility = _showResults && !choosingFilter ? Visibility.Visible : Visibility.Collapsed;
            ResultArrows.Visibility = !_showResults && !choosingFilter && ViewModel?.HasResults == true
                ? Visibility.Visible : Visibility.Collapsed;
            ToggleResults.IsEnabled = !choosingFilter && (_showResults || ViewModel?.HasResults == true);
            var toggleLabel = LocaleService.Current.GetString(_showResults ? "Additional.ChatSearchShowChat" : "Additional.ChatSearchViewList");
            ToggleResultsLabel.Text = toggleLabel;
            ToggleResultsIcon.Glyph = _showResults ? "\uE15F" : "\uE179";
            AutomationProperties.SetName(ToggleResults, toggleLabel);
            ToolTipService.SetToolTip(ToggleResults, toggleLabel);
        }

        private void ToolsPanel_SizeChanged(object sender, SizeChangedEventArgs e)
        {
            var compact = e.NewSize.Width < 282;
            ToggleResultsLabel.Visibility = compact ? Visibility.Collapsed : Visibility.Visible;
            ToggleResultsIcon.Visibility = compact ? Visibility.Visible : Visibility.Collapsed;
        }

        private void ShowResults(bool show)
        {
            _showResults = show;
            if (ViewModel != null)
            {
                ViewModel.IsListVisible = show;
            }
            UpdateResultMode();
        }

        private void ToggleResults_Click(object sender, RoutedEventArgs e)
        {
            if (!_showResults)
            {
                DismissKeyboard();
            }
            ShowResults(!_showResults);
            if (_showResults && ViewModel?.SelectedItem is Message selected)
            {
                ResultList.ScrollIntoView(selected);
            }
        }

        private void Result_ContainerContentChanging(ListViewBase sender, ContainerContentChangingEventArgs e)
        {
            if (!e.InRecycleQueue && e.Item is Message message &&
                e.ItemContainer.ContentTemplateRoot is ChatCell cell && ViewModel is ChatSearchViewModel viewModel)
            {
                cell.UpdateMessage(viewModel.ProtoService, null, message, viewModel.Query);
            }
        }

        private async void Result_ItemClick(object sender, ItemClickEventArgs e)
        {
            if (e.ClickedItem is Message message && ViewModel is ChatSearchViewModel viewModel &&
                viewModel.Items?.Contains(message) == true)
            {
                DismissKeyboard();
                ShowResults(false);
                await viewModel.SelectResultAsync(message);
            }
        }

        private async void Date_Click(object sender, RoutedEventArgs e)
        {
            if (ViewModel is ChatSearchViewModel viewModel)
            {
                DismissKeyboard();
                await viewModel.Dialog.JumpToDateAsync(() =>
                {
                    if (!ReferenceEquals(ViewModel, viewModel))
                    {
                        return false;
                    }
                    ShowResults(false);
                    return true;
                });
            }
        }

        #region Recycle

        private void OnContainerContentChanging(ListViewBase sender, ContainerContentChangingEventArgs args)
        {
            if (args.InRecycleQueue)
            {
                return;
            }

            var content = args.ItemContainer.ContentTemplateRoot as Grid;

            if (args.Item is User user)
            {
                var photo = content.Children[0] as ProfilePicture;
                var title = content.Children[1] as TextBlock;

                var name = title.Inlines[0] as Run;
                var username = title.Inlines[1] as Run;

                name.Text = user.GetFullName();
                username.Text = string.IsNullOrEmpty(user.GetUsername()) ? string.Empty : $" @{user.GetUsername()}";

                photo.Source = PlaceholderHelper.GetUser(ViewModel?.ProtoService, user, 36);
            }
            else if (args.Item is ChatSearchMediaFilter filter)
            {
                var child = content.Children[0] as Border;
                var glyph = child.Child as TextBlock;
                var title = content.Children[1] as TextBlock;

                glyph.Text = filter.Glyph;
                title.Text = filter.Text;

                if (filter.Filter is SearchMessagesFilterVideoNote)
                {
                    glyph.FontFamily = App.Current.Resources["TelegramThemeFontFamily"] as FontFamily;
                }
                else
                {
                    glyph.FontFamily = App.Current.Resources["SymbolThemeFontFamily"] as FontFamily;
                }
            }
        }

        #endregion

        private void OnTextChanged(object sender, TextChangedEventArgs e)
        {
            if (_updatingField)
            {
                return;
            }

            if (ViewModel != null && Field.State != ChatSearchState.Members && Field.Text.Trim() != (ViewModel.Query ?? string.Empty))
            {
                ViewModel.InvalidateResults();
            }
            if (string.Equals(Field.Text, Strings.Resources.SearchFrom) && ViewModel?.IsFromEnabled == true && Field.State == ChatSearchState.Text)
            {
                StartChoosingMember(string.Empty);
                return;
            }

            if (Field.State == ChatSearchState.Members && ViewModel?.Dialog.Chat is Chat chat)
            {
                ViewModel.Autocomplete = new UsernameCollection(ViewModel.ProtoService, chat.Id, 0, Field.Text, false, true);
            }

            if (string.IsNullOrWhiteSpace(Field.Text) && Field.State == ChatSearchState.Text)
            {
                ShowResults(false);
            }

            UpdateDeleteButton();
        }

        private void UpdateDeleteButton()
        {
            var label = string.IsNullOrEmpty(Field.Text) && Field.State == ChatSearchState.Text
                ? Strings.Resources.Close : Strings.Resources.ClearSearch;
            AutomationProperties.SetName(DeleteButton, label);
            ToolTipService.SetToolTip(DeleteButton, label);
        }

        private void OnKeyDown(object sender, Windows.UI.Xaml.Input.KeyRoutedEventArgs e)
        {
            var shift = Window.Current.CoreWindow.GetKeyState(Windows.System.VirtualKey.Shift).HasFlag(CoreVirtualKeyStates.Down);

            if (e.Key == Windows.System.VirtualKey.Enter && !shift && Field.State != ChatSearchState.Members)
            {
                e.Handled = true;
                SubmitSearch();
            }
            else if (e.Key == Windows.System.VirtualKey.Enter && shift && Field.State != ChatSearchState.Members)
            {
                ViewModel?.NextCommand.Execute();
                e.Handled = true;
            }
            else if (e.Key == Windows.System.VirtualKey.Back && string.IsNullOrEmpty(Field.Text))
            {
                Delete();
                e.Handled = true;
            }
        }

        private void Search_Click(object sender, RoutedEventArgs e)
        {
            SubmitSearch();
        }

        private void SubmitSearch()
        {
            if (ViewModel == null || Field.State == ChatSearchState.Members)
            {
                return;
            }

            DismissKeyboard();
            ViewModel.Search(Field.Text, Field.From, Field.Filter?.Filter);
        }

        private void DismissKeyboard()
        {
            if (Field.FocusState != FocusState.Unfocused)
            {
                QueryButton.Focus(FocusState.Programmatic);
            }
            InputPane.GetForCurrentView().TryHide();
        }

        private void Delete_Click(object sender, RoutedEventArgs e)
        {
            if (string.IsNullOrEmpty(Field.Text) && Field.State == ChatSearchState.Text)
            {
                CloseSearch();
                return;
            }
            Delete();
            if (ViewModel != null && Field.FocusState == FocusState.Unfocused)
            {
                Field.Focus(FocusState.Programmatic);
            }
        }

        private void FilterByMember_Click(object sender, RoutedEventArgs e)
        {
            if (Field.State == ChatSearchState.Members)
            {
                CancelChoosingMember();
                return;
            }

            StartChoosingMember(Field.Text);
            Field.Focus(FocusState.Keyboard);
        }

        private void StartChoosingMember(string query)
        {
            _queryBeforeMember = query;
            _senderBeforeMember = Field.From;
            SetState(ChatSearchState.Members);
        }

        private void CancelChoosingMember()
        {
            var from = _senderBeforeMember;
            SetState(from == null ? ChatSearchState.Text : ChatSearchState.TextByMember, from, text: _queryBeforeMember, keepResults: true);
            _queryBeforeMember = null;
            _senderBeforeMember = null;
        }

        private void Autocomplete_ItemClick(object sender, ItemClickEventArgs e)
        {
            if (e.ClickedItem is User from)
            {
                SetState(ChatSearchState.TextByMember, new MessageSenderUser(from.Id), text: _queryBeforeMember);
                _queryBeforeMember = null;
                _senderBeforeMember = null;
                SubmitSearch();
            }
            else if (e.ClickedItem is ChatSearchMediaFilter filter)
            {
                SetState(ChatSearchState.TextByMedia, null, filter);
            }
        }

        private void SetState(ChatSearchState state, MessageSender from = null, ChatSearchMediaFilter filter = null, string text = null, bool keepResults = false)
        {
            var viewModel = ViewModel;
            if (viewModel == null)
            {
                return;
            }

            if (from != null)
            {
                Field.Filter = null;
                Field.From = from;

                if (viewModel.CacheService.TryGetUser(from, out User user))
                {
                    Field.Header = user.GetFullName();
                }
                else if (viewModel.CacheService.TryGetChat(from, out Chat chat))
                {
                    Field.Header = chat.Title;
                }
            }
            else
            {
                Field.From = null;
                Field.Filter = filter;

                Field.Header = filter?.Text;
            }

            if (!keepResults && state != ChatSearchState.Members)
            {
                viewModel.InvalidateResults();
            }

            _updatingField = true;
            Field.State = state;
            Field.Text = text ?? string.Empty;
            _updatingField = false;

            switch (state)
            {
                case ChatSearchState.Members:
                    viewModel.Autocomplete = new UsernameCollection(viewModel.ProtoService, viewModel.Dialog.Chat.Id, 0, string.Empty, false, true);
                    break;
                case ChatSearchState.Media:
                    viewModel.Autocomplete = viewModel.Filters;
                    break;
                case ChatSearchState.TextByMember:
                case ChatSearchState.TextByMedia:
                    viewModel.Autocomplete = null;
                    break;
                default:
                    viewModel.Autocomplete = null;
                    break;
            }

            UpdateDeleteButton();
            UpdateResultMode();
        }

        private void Delete()
        {
            if (!string.IsNullOrEmpty(Field.Text))
            {
                Field.Text = string.Empty;
            }
            else if (Field.State == ChatSearchState.TextByMember)
            {
                SetState(ChatSearchState.Text);
                ShowResults(false);
            }
            else if (Field.State == ChatSearchState.TextByMedia)
            {
                SetState(ChatSearchState.Media);
            }
            else if (Field.State == ChatSearchState.Members)
            {
                CancelChoosingMember();
            }
            else if (Field.State == ChatSearchState.Media)
            {
                SetState(ChatSearchState.Text);
            }
        }

        public bool OnBackRequested()
        {
            if (Field.State == ChatSearchState.Members)
            {
                CancelChoosingMember();
            }
            else if (_showResults)
            {
                ShowResults(false);
            }
            else
            {
                CloseSearch();
            }
            return true;
        }

        private void CloseSearch()
        {
            DismissKeyboard();
            ViewModel?.Dialog.DisposeSearch();
        }
    }
}
