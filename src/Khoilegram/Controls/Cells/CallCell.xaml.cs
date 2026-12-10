using System;
using Khoilegram.Common;
using Khoilegram.Converters;
using Khoilegram.Services;
using Khoilegram.ViewModels;
using Windows.UI.Xaml;
using Windows.UI.Xaml.Controls;

namespace Khoilegram.Controls.Cells
{
    public sealed partial class CallCell : StackPanel
    {
        private const int AvatarSize = 46;
        private TLCallGroup _call;

        public CallCell()
        {
            InitializeComponent();
        }

        public void ApplyTextScale(double scale)
        {
            CallRow.MinHeight = Math.Max(44, Math.Round(66 * scale));
            Photo.Width = Photo.Height = Math.Round(AvatarSize * scale);
            DisplayLabel.FontSize = 18 * scale;
            TypeLabel.FontSize = 15 * scale;
            DateLabel.FontSize = 12 * scale;
        }

        public void UpdateCall(IProtoService protoService, TLCallGroup call)
        {
            _call = call;

            DisplayLabel.Text = ConvertCount(call);
            DateLabel.Text = BindConvert.Current.DateExtended(call.Message.Date);
            TypeLabel.Text = call.DisplayType;

            Photo.Source = PlaceholderHelper.GetUser(protoService, call.Peer, AvatarSize);

            VisualStateManager.GoToState(LayoutRoot, call.IsFailed ? "Missed" : "Default", false);
        }

        private string ConvertCount(TLCallGroup call)
        {
            var title = call.Peer.GetFullName();
            if (call.Items.Count > 1)
            {
                return $"{title} ({call.Items.Count})";
            }

            return title;
        }

        private void ToolTip_Opened(object sender, RoutedEventArgs e)
        {
            var tooltip = sender as ToolTip;
            if (tooltip != null && _call != null)
            {
                var date = BindConvert.Current.DateTime(_call.Message.Date);
                var text = $"{BindConvert.Current.LongDate.Format(date)} {BindConvert.Current.LongTime.Format(date)}";

                tooltip.Content = text;
            }
        }
    }
}
