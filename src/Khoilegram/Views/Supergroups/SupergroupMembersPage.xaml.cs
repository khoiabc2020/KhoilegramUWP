using System.ComponentModel;
using Khoilegram.Common;
using Khoilegram.Navigation;
using Khoilegram.ViewModels.Delegates;
using Khoilegram.ViewModels.Supergroups;

namespace Khoilegram.Views.Supergroups
{
    public sealed partial class SupergroupMembersPage : HostedPage, INavigablePage, ISearchablePage
    {
        public SupergroupMembersPage()
        {
            InitializeComponent();
            DataContext = View.DataContext = TLContainer.Current.Resolve<SupergroupMembersViewModel, ISupergroupDelegate>(View);

            Header = View.Header;
        }

        public void OnBackRequested(HandledRoutedEventArgs args)
        {
            View.OnBackRequested(args);
        }

        public void Search()
        {
            View.Search();
        }
    }
}
