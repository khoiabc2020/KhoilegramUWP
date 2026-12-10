using Khoilegram.Navigation;
using Windows.UI.Xaml;
using Windows.UI.Xaml.Controls;

namespace Khoilegram.Controls
{
    public class SearchTextBox : TextBox
    {
        private Button _clearButton;
        private Button _legacyDeleteButton;

        public ViewModelBase ViewModel => DataContext as ViewModelBase;

        public SearchTextBox()
        {
            DefaultStyleKey = typeof(SearchTextBox);
            TextChanged += (sender, args) => UpdateClearButton();
        }

        public event RoutedEventHandler Delete;

        protected override void OnApplyTemplate()
        {
            if (_clearButton != null)
            {
                _clearButton.Click -= Clear_Click;
            }
            if (_legacyDeleteButton != null)
            {
                _legacyDeleteButton.Click -= Clean_Click;
            }

            base.OnApplyTemplate();

            _clearButton = GetTemplateChild("ClearButton") as Button;
            if (_clearButton != null)
            {
                _clearButton.Click += Clear_Click;
                UpdateClearButton();
            }

            _legacyDeleteButton = GetTemplateChild("DeleteButton") as Button;
            if (_legacyDeleteButton != null)
            {
                _legacyDeleteButton.Click += Clean_Click;
            }
        }

        private void UpdateClearButton()
        {
            if (_clearButton != null)
            {
                _clearButton.Visibility = string.IsNullOrEmpty(Text) ? Visibility.Collapsed : Visibility.Visible;
            }
        }

        private void Clear_Click(object sender, RoutedEventArgs e)
        {
            Text = string.Empty;
            if (FocusState == FocusState.Unfocused)
            {
                Focus(FocusState.Programmatic);
            }
        }

        private void Clean_Click(object sender, RoutedEventArgs e)
        {
            if (string.IsNullOrEmpty(Text))
            {
                Delete?.Invoke(this, e);
            }
            else if (FocusState == FocusState.Unfocused)
            {
                Text = string.Empty;
            }
        }
    }
}
