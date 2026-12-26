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
        private TLCallGroup _call;

        public CallCell()
        {
            InitializeComponent();
        }

        public void ApplyTextScale(double scale)
        {
            var metrics = new ChatListMetrics(scale);
            CallRow.MinHeight = metrics.RowHeight();
            CallRow.Padding = new Thickness(12, metrics.VerticalPadding, 12, metrics.VerticalPadding);
            Photo.Width = Photo.Height = metrics.AvatarSize;
            DisplayLabel.FontSize = metrics.TitleSize;
            TypeLabel.FontSize = metrics.PreviewSize;
            DateLabel.FontSize = metrics.TimeSize;
        }

        public void UpdateCall(IProtoService protoService, TLCallGroup call)
        {
            _call = call;

            DisplayLabel.Text = ConvertCount(call);
            DateLabel.Text = BindConvert.Current.DateExtended(call.Message.Date);
            TypeLabel.Text = call.DisplayType;

            Photo.Source = PlaceholderHelper.GetUser(protoService, call.Peer, (int)Photo.Width);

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
