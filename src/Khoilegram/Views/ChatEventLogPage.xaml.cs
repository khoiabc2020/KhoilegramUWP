using System.ComponentModel;
using Khoilegram.Common;
using Khoilegram.Navigation;
using Khoilegram.ViewModels;
using Khoilegram.ViewModels.Delegates;
using Windows.UI.Xaml.Navigation;

namespace Khoilegram.Views
{
    public sealed partial class ChatEventLogPage : HostedPage, INavigablePage, ISearchablePage, IActivablePage
    {
        public DialogEventLogViewModel ViewModel => DataContext as DialogEventLogViewModel;
        public ChatView View => Content as ChatView;

        public ChatEventLogPage()
        {
            InitializeComponent();

            Transitions = ApiInfo.CreateSlideTransition();

            Content = new ChatView(deleg => (DataContext = TLContainer.Current.Resolve<DialogEventLogViewModel, IDialogDelegate>(deleg)) as DialogEventLogViewModel);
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
