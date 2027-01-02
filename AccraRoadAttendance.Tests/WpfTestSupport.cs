using System.Windows;
using System.Windows.Media;
using System.Windows.Threading;
using AccraRoadAttendance.Services;
using AccraRoadAttendance.Views.Dialogs;

namespace AccraRoadAttendance.Tests;

/// <summary>
/// Runs WPF assertions on one dedicated STA dispatcher thread with the real App
/// resource dictionaries loaded, so views resolve the same styles as production.
/// </summary>
internal static class WpfTestHost
{
    private static readonly Lazy<Dispatcher> UiDispatcher =
        new(StartUiThread, LazyThreadSafetyMode.ExecutionAndPublication);

    public static void Run(Action action) => UiDispatcher.Value.Invoke(action);

    public static T Run<T>(Func<T> action) => UiDispatcher.Value.Invoke(action);

    private static Dispatcher StartUiThread()
    {
        using var ready = new ManualResetEventSlim();
        Dispatcher? dispatcher = null;
        Exception? startupError = null;

        var thread = new Thread(() =>
        {
            try
            {
                if (Application.ResourceAssembly == null)
                    Application.ResourceAssembly = typeof(AccraRoadAttendance.App).Assembly;

                var app = new AccraRoadAttendance.App
                {
                    ShutdownMode = ShutdownMode.OnExplicitShutdown
                };
                app.InitializeComponent();
                dispatcher = Dispatcher.CurrentDispatcher;
            }
            catch (Exception ex)
            {
                startupError = ex;
            }
            finally
            {
                ready.Set();
            }

            if (startupError == null)
                Dispatcher.Run();
        })
        {
            IsBackground = true
        };
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();

        ready.Wait();
        if (startupError != null)
            throw new InvalidOperationException("Could not start the WPF test dispatcher.", startupError);

        return dispatcher!;
    }

    public static IEnumerable<T> FindVisualChildren<T>(DependencyObject root) where T : DependencyObject
    {
        var count = VisualTreeHelper.GetChildrenCount(root);
        for (var i = 0; i < count; i++)
        {
            var child = VisualTreeHelper.GetChild(root, i);
            if (child is T match)
                yield return match;

            foreach (var descendant in FindVisualChildren<T>(child))
                yield return descendant;
        }
    }
}

internal sealed class RecordingDialogService : IDialogService
{
    public List<(string Title, string Message)> Errors { get; } = [];
    public bool ConfirmResult { get; set; }

    public Task<bool> ConfirmAsync(
        Window? owner,
        string title,
        string message,
        string confirmText = "Confirm",
        string cancelText = "Cancel",
        bool destructive = false) => Task.FromResult(ConfirmResult);

    public Task<DialogChoice> ConfirmThreeWayAsync(
        Window? owner,
        string title,
        string message,
        string primaryText,
        string secondaryText,
        string cancelText = "Cancel",
        bool destructiveSecondary = false) => Task.FromResult(DialogChoice.Cancel);

    public Task ShowMessageAsync(Window? owner, string title, string message, string closeText = "OK")
    {
        Errors.Add((title, message));
        return Task.CompletedTask;
    }

    public Task ShowErrorAsync(Window? owner, string title, string message)
    {
        Errors.Add((title, message));
        return Task.CompletedTask;
    }

    public Task ShowSuccessAsync(Window? owner, string title, string message) => Task.CompletedTask;
}
