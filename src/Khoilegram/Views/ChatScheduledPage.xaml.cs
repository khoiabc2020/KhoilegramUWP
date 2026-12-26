using System;
using Khoilegram.Common;
using System.ComponentModel;
using Khoilegram.Navigation;
using Khoilegram.ViewModels;
using Khoilegram.ViewModels.Delegates;
using Windows.UI.Xaml.Navigation;

namespace Khoilegram.Views
{
    public sealed partial class ChatScheduledPage : HostedPage, INavigablePage, ISearchablePage, IActivablePage
    {
        public DialogScheduledViewModel ViewModel => DataContext as DialogScheduledViewModel;
        public ChatView View => Content as ChatView;

        public ChatScheduledPage()
        {
            InitializeComponent();

            Content = new ChatView(deleg => (DataContext = TLContainer.Current.Resolve<DialogScheduledViewModel, IDialogDelegate>(deleg)) as DialogScheduledViewModel);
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
