using System;
using System.Linq;
using Khoilegram.Controls;
using Khoilegram.Converters;
using Windows.System.UserProfile;
using Windows.UI.Xaml.Controls;

namespace Khoilegram.Views.Popups
{
    public sealed partial class SupergroupEditRestrictedUntilPopup : ContentPopup
    {
        public SupergroupEditRestrictedUntilPopup(int until)
        {
            InitializeComponent();

            var date = until == 0 ? DateTime.Now.AddDays(1) : BindConvert.Current.DateTime(until);
            Date.Date = date.Date;
            Time.Time = date.TimeOfDay;

            Date.CalendarIdentifier = GlobalizationPreferences.Calendars.FirstOrDefault();
            Time.ClockIdentifier = GlobalizationPreferences.Clocks.FirstOrDefault();

            Date.Language = Unigram.Native.NativeUtils.GetCurrentCulture();
            Time.Language = Unigram.Native.NativeUtils.GetCurrentCulture();

            Date.MinYear = DateTime.Today;

            Title = Strings.Resources.UserRestrictionsUntil;
            PrimaryButtonText = Strings.Resources.OK;
            SecondaryButtonText = Strings.Resources.UserRestrictionsUntilForever;
            if (Khoilegram.Common.ApiInfo.IsUniversalApiContract5Present)
            {
                CloseButtonText = Strings.Resources.Cancel;
                DefaultButton = ContentDialogButton.Primary;
            }
        }

        public DateTime Value
        {
            get
            {
                return Date.Date.Add(Time.Time).UtcDateTime;
            }
        }

        private void ContentDialog_PrimaryButtonClick(ContentDialog sender, ContentDialogButtonClickEventArgs args)
        {
        }

        private void ContentDialog_SecondaryButtonClick(ContentDialog sender, ContentDialogButtonClickEventArgs args)
        {
        }
    }
}
