using System;
using Khoilegram.Common;
using System.ComponentModel;
using Khoilegram.Navigation;
using Khoilegram.ViewModels;
using Khoilegram.ViewModels.Delegates;
using Windows.UI.Xaml.Navigation;

namespace Khoilegram.Views
{
    public sealed partial class ChatPage : HostedPage, INavigablePage, ISearchablePage, IActivablePage
    {
        public DialogViewModel ViewModel => DataContext as DialogViewModel;
        public ChatView View => Content as ChatView;

        public ChatPage()
        {
            if (!ApiInfo.IsFullExperience)
                Logs.PushDiagnostics.Write("chat.navigation", "phase=construct");
            InitializeComponent();

            Content = new ChatView(deleg => (DataContext = TLContainer.Current.Resolve<DialogViewModel, IDialogDelegate>(deleg)) as DialogViewModel);
            Header = View.Header;
            NavigationCacheMode = PerformanceManager.CacheMainChatPage ? NavigationCacheMode.Required : NavigationCacheMode.Disabled;
            if (!ApiInfo.IsFullExperience)
                Logs.PushDiagnostics.Write("chat.navigation", "phase=constructed");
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
            if (!ApiInfo.IsFullExperience)
                Logs.PushDiagnostics.Write("chat.navigation", "phase=activate");
            View.Activate();
            if (!ApiInfo.IsFullExperience)
                Logs.PushDiagnostics.Write("chat.navigation", "phase=activated");
        }
    }
}
