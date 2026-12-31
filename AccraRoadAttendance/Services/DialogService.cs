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
            var result = dialog.ShowDialog() == true;
            return Task.FromResult(result);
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
            bool showCancel)
        {
            var resolvedOwner = owner ?? ResolveActiveWindow();
            var dialog = new AppDialogWindow(title, message, confirmText, cancelText, destructive, showCancel);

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
