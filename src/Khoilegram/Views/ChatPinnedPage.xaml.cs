using System.ComponentModel;
using Khoilegram.Common;
using Khoilegram.Navigation;
using Khoilegram.ViewModels;
using Khoilegram.ViewModels.Delegates;
using Windows.UI.Xaml.Navigation;

namespace Khoilegram.Views
{
    public sealed partial class ChatPinnedPage : HostedPage, INavigablePage, ISearchablePage, IActivablePage
    {
        public DialogPinnedViewModel ViewModel => DataContext as DialogPinnedViewModel;
        public ChatView View => Content as ChatView;

        public ChatPinnedPage()
        {
            InitializeComponent();

            Transitions = ApiInfo.CreateSlideTransition();

            Content = new ChatView(deleg => (DataContext = TLContainer.Current.Resolve<DialogPinnedViewModel, IDialogDelegate>(deleg)) as DialogPinnedViewModel);
            Header = View.Header;
            NavigationCacheMode = ApiInfo.IsFullExperience ? NavigationCacheMode.Required : NavigationCacheMode.Disabled;
        }

        public void OnBackRequested(HandledRoutedEventArgs args)
        {
            View.OnBackRequested(args);
        }

        public void Search()
        {
            View.Search();
        }

        public void Dispose()
        {
            View.Dispose();
        }

        public void Activate()
        {
            View.Activate();
        }
    }
}
