using Telegram.Td.Api;
using Khoilegram.Common;
using Khoilegram.Controls;
using Khoilegram.ViewModels.Delegates;
using Khoilegram.ViewModels.Users;
using Khoilegram.Views.Chats;
using Windows.UI.Xaml;
using Windows.UI.Xaml.Controls;

namespace Khoilegram.Views.Users
{
    public sealed partial class UserCommonChatsView : UserControl, IProfileTab, IFileDelegate
    {
        public UserCommonChatsViewModel ViewModel => DataContext as UserCommonChatsViewModel;

        public UserCommonChatsView()
        {
            InitializeComponent();
        }

        public int Index { get => 5; }
        public string Text { get => Strings.Resources.SharedGroupsTab2; }

        public ListViewBase GetSelector()
        {
            return List;
        }

        public ScrollViewer GetScrollViewer()
        {
            return List.GetScrollViewer();
        }

        private bool _isLocked;

        private bool _isEmbedded;
        public bool IsEmbedded
        {
            get => _isEmbedded;
            set
            {
                Update(value, _isLocked);
            }
        }

        public int GroupInCommonCount { get; internal set; }

        public void Update(bool embedded, bool locked)
        {
            _isEmbedded = embedded;
            _isLocked = locked;

            ListHeader.Height = embedded ? 12 : 16;
            List.ItemsPanelCornerRadius = new CornerRadius(embedded ? 0 : 8, embedded ? 0 : 8, 8, 8);
        }

        private void ListView_ItemClick(object sender, ItemClickEventArgs e)
        {
            if (e.ClickedItem is Chat chat)
            {
                ViewModel.NavigationService.NavigateToChat(chat);
            }
        }

        private async void Retry_Click(object sender, RoutedEventArgs e)
        {
            if (ViewModel?.Items is UserCommonChatsViewModel.ItemsCollection items)
            {
                await items.RetryAsync();
            }
        }

        private void OnChoosingItemContainer(ListViewBase sender, ChoosingItemContainerEventArgs args)
        {
            if (args.ItemContainer == null)
            {
                args.ItemContainer = new TextListViewItem();
                args.ItemContainer.Style = List.ItemContainerStyle;
            }

            args.ItemContainer.ContentTemplate = List.ItemTemplate;

            args.IsContainerPrepared = true;
        }

        private void OnContainerContentChanging(ListViewBase sender, ContainerContentChangingEventArgs args)
        {
            if (args.InRecycleQueue || !(args.ItemContainer.ContentTemplateRoot is Grid content) || !(args.Item is Chat chat))
            {
                return;
            }

            if (args.Phase == 0)
            {
                var title = content.Children[1] as TextBlock;
                title.Text = ViewModel.ProtoService.GetTitle(chat);
            }
            else if (args.Phase == 1)
            {
                var photo = content.Children[0] as ProfilePicture;
                photo.Source = PlaceholderHelper.GetChat(ViewModel.ProtoService, chat, 36);
            }

            if (args.Phase == 0)
            {
                args.RegisterUpdateCallback(OnContainerContentChanging);
            }

            args.Handled = true;
        }

        public void UpdateFile(File file)
        {
            this.BeginOnUIThread(() =>
            {
                var items = ViewModel?.Items;
                if (items == null || !(List.ItemsPanelRoot is ItemsStackPanel panel) || panel.FirstCacheIndex < 0)
                {
                    return;
                }

                for (int i = panel.FirstCacheIndex; i <= panel.LastCacheIndex && i < items.Count; i++)
                {
                    var chat = items[i];
                    if (chat.UpdateFile(file) && List.ContainerFromItem(chat) is ListViewItem container &&
                        container.ContentTemplateRoot is Grid content && content.Children[0] is ProfilePicture photo)
                    {
                        photo.Source = PlaceholderHelper.GetChat(null, chat, 36);
                    }
                }
            });
        }
    }
}
