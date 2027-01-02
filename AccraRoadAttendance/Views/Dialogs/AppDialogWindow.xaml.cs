using System.Windows;
using System.Windows.Input;

namespace AccraRoadAttendance.Views.Dialogs
{
    public enum DialogChoice
    {
        Primary,
        Secondary,
        Cancel
    }

    /// <summary>
    /// Themed modal dialog used by DialogService for confirmations and messages.
    /// </summary>
    public partial class AppDialogWindow : Window
    {
        public DialogChoice Choice { get; private set; } = DialogChoice.Cancel;

        public AppDialogWindow(
            string title,
            string message,
            string confirmText,
            string cancelText,
            bool destructive,
            bool showCancel,
            string? secondaryText = null,
            bool destructiveSecondary = false)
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

            bool hasSecondary = !string.IsNullOrEmpty(secondaryText);
            if (hasSecondary)
            {
                SecondaryButton.Content = secondaryText;
                SecondaryButton.Visibility = Visibility.Visible;
                if (destructiveSecondary)
                    SecondaryButton.Style = (Style)FindResource("DangerButton");
            }

            bool focusSafeCancel = showCancel && destructive && !hasSecondary;

            if (showCancel)
            {
                // For destructive prompts the safe action (Cancel) receives initial focus and Enter,
                // unless a recommended primary action exists alongside a destructive secondary one.
                CancelButton.IsCancel = true;
                CancelButton.IsDefault = focusSafeCancel;
                ConfirmButton.IsDefault = !focusSafeCancel;
            }
            else
            {
                ConfirmButton.IsDefault = true;
                ConfirmButton.IsCancel = true;
            }

            Loaded += (_, _) =>
            {
                if (focusSafeCancel)
                    CancelButton.Focus();
                else
                    ConfirmButton.Focus();
            };

            PreviewKeyDown += (_, e) =>
            {
                if (e.Key == Key.Escape && DialogResult != true)
                {
                    Choice = DialogChoice.Cancel;
                    DialogResult = false;
                    e.Handled = true;
                }
            };
        }

        private void ConfirmButton_Click(object sender, RoutedEventArgs e)
        {
            Choice = DialogChoice.Primary;
            DialogResult = true;
        }

        private void SecondaryButton_Click(object sender, RoutedEventArgs e)
        {
            Choice = DialogChoice.Secondary;
            DialogResult = true;
        }

        private void CancelButton_Click(object sender, RoutedEventArgs e)
        {
            Choice = DialogChoice.Cancel;
            DialogResult = false;
        }
    }
}
