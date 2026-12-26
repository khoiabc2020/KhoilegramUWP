using Telegram.Td.Api;
using Khoilegram.Common;
using Khoilegram.Converters;
using Windows.UI.Xaml.Controls;

namespace Khoilegram.Controls.Cells
{
    public sealed partial class SessionCell : Grid
    {
        public SessionCell()
        {
            InitializeComponent();
        }

        public void UpdateSession(Session session)
        {
            if (session.IsCurrent)
            {
                var version = Windows.ApplicationModel.Package.Current.Id.Version;
                NameApp.Text = $"Khoilegram Mobile {version.Major}.{version.Minor}.{version.Build}";
            }
            else if (session.IsOfficialApplication)
            {
                NameApp.Text = string.Format("{0} {1}", session.ApplicationName, session.ApplicationVersion);
            }
            else
            {
                NameApp.Text = string.Format("{0} {1} (ID: {2})", session.ApplicationName, session.ApplicationVersion, session.ApiId);
            }

            if (string.IsNullOrEmpty(session.Platform))
            {
                Title.Text = string.Format("{0}, {1}", session.DeviceModel, session.SystemVersion);
            }
            else
            {
                Title.Text = string.Format("{0}, {1} {2}", session.DeviceModel, session.Platform, session.SystemVersion);
            }

            Subtitle.Text = string.Format("{0} — {1}", session.GetIpAddress(), session.GetLocation());

            LastActiveDate.Text = BindConvert.Current.DateExtended(session.LastActiveDate);
        }
    }
}
