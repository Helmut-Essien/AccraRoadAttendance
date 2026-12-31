using System.Windows;
using System.Windows.Input;

namespace AccraRoadAttendance.Views.Dialogs
{
    /// <summary>
    /// Themed modal dialog used by DialogService for confirmations and messages.
    /// </summary>
    public partial class AppDialogWindow : Window
    {
        public AppDialogWindow(
            string title,
            string message,
            string confirmText,
            string cancelText,
            bool destructive,
            bool showCancel)
        {
            InitializeComponent();

            Title = title;
            TitleText.Text = title;
            MessageText.Text = message;
            ConfirmButton.Content = confirmText;
            CancelButton.Content = cancelText;
            CancelButton.Visibility = showCancel ? Visibility.Visible : Visibility.Collapsed;

            if (destructive)
                ConfirmButton.Style = (Style)FindResource("DangerButton");

            if (showCancel)
            {
                // For destructive prompts the safe action (Cancel) receives initial focus and Enter.
                CancelButton.IsCancel = true;
                CancelButton.IsDefault = destructive;
                ConfirmButton.IsDefault = !destructive;
            }
            else
            {
                ConfirmButton.IsDefault = true;
                ConfirmButton.IsCancel = true;
            }

            Loaded += (_, _) =>
            {
                if (showCancel && destructive)
                    CancelButton.Focus();
                else
                    ConfirmButton.Focus();
            };

            PreviewKeyDown += (_, e) =>
            {
                if (e.Key == Key.Escape && DialogResult != true)
                {
                    DialogResult = false;
                    e.Handled = true;
                }
            };
        }

        private void ConfirmButton_Click(object sender, RoutedEventArgs e)
        {
            DialogResult = true;
        }

        private void CancelButton_Click(object sender, RoutedEventArgs e)
        {
            DialogResult = false;
        }
    }
}
