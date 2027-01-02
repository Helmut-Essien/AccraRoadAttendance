using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using AccraRoadAttendance.Views.Dialogs;

namespace AccraRoadAttendance.Services
{
    /// <summary>
    /// Themed, owner-aware replacement for MessageBox. Keep calls on the UI thread.
    /// </summary>
    public interface IDialogService
    {
        Task<bool> ConfirmAsync(
            Window? owner,
            string title,
            string message,
            string confirmText = "Confirm",
            string cancelText = "Cancel",
            bool destructive = false);

        /// <summary>
        /// Shows a dialog with a primary action, an optional destructive secondary action,
        /// and Cancel (Escape / close). Used when leaving a page with unsaved draft work.
        /// </summary>
        Task<DialogChoice> ConfirmThreeWayAsync(
            Window? owner,
            string title,
            string message,
            string primaryText,
            string secondaryText,
            string cancelText = "Cancel",
            bool destructiveSecondary = false);

        Task ShowMessageAsync(Window? owner, string title, string message, string closeText = "OK");

        Task ShowErrorAsync(Window? owner, string title, string message);

        Task ShowSuccessAsync(Window? owner, string title, string message);
    }

    public sealed class DialogService : IDialogService
    {
        public Task<bool> ConfirmAsync(
            Window? owner,
            string title,
            string message,
            string confirmText = "Confirm",
            string cancelText = "Cancel",
            bool destructive = false)
        {
            var dialog = CreateDialog(owner, title, message, confirmText, cancelText, destructive, showCancel: true);
            dialog.ShowDialog();
            return Task.FromResult(dialog.Choice == DialogChoice.Primary);
        }

        public Task<DialogChoice> ConfirmThreeWayAsync(
            Window? owner,
            string title,
            string message,
            string primaryText,
            string secondaryText,
            string cancelText = "Cancel",
            bool destructiveSecondary = false)
        {
            var dialog = CreateDialog(
                owner,
                title,
                message,
                primaryText,
                cancelText,
                destructive: false,
                showCancel: true,
                secondaryText: secondaryText,
                destructiveSecondary: destructiveSecondary);
            dialog.ShowDialog();
            return Task.FromResult(dialog.Choice);
        }

        public Task ShowMessageAsync(Window? owner, string title, string message, string closeText = "OK")
        {
            var dialog = CreateDialog(owner, title, message, closeText, string.Empty, destructive: false, showCancel: false);
            dialog.ShowDialog();
            return Task.CompletedTask;
        }

        public Task ShowErrorAsync(Window? owner, string title, string message) =>
            ShowMessageAsync(owner, title, message, "OK");

        public Task ShowSuccessAsync(Window? owner, string title, string message) =>
            ShowMessageAsync(owner, title, message, "OK");

        private static AppDialogWindow CreateDialog(
            Window? owner,
            string title,
            string message,
            string confirmText,
            string cancelText,
            bool destructive,
            bool showCancel,
            string? secondaryText = null,
            bool destructiveSecondary = false)
        {
            var resolvedOwner = owner ?? ResolveActiveWindow();
            var dialog = new AppDialogWindow(
                title,
                message,
                confirmText,
                cancelText,
                destructive,
                showCancel,
                secondaryText,
                destructiveSecondary);

            if (resolvedOwner is not null && !ReferenceEquals(resolvedOwner, dialog) && resolvedOwner.IsVisible)
            {
                dialog.Owner = resolvedOwner;
                dialog.WindowStartupLocation = WindowStartupLocation.CenterOwner;
            }
            else
            {
                dialog.WindowStartupLocation = WindowStartupLocation.CenterScreen;
            }

            return dialog;
        }

        private static Window? ResolveActiveWindow()
        {
            var app = Application.Current;
            if (app is null)
                return null;

            return app.Windows.OfType<Window>().FirstOrDefault(window => window.IsActive)
                ?? app.MainWindow;
        }
    }
}
