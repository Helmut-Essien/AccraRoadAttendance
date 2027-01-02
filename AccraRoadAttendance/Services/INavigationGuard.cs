namespace AccraRoadAttendance.Services
{
    /// <summary>
    /// Implemented by pages that may need to confirm before the user navigates away
    /// (for example, a page with unsaved changes).
    /// </summary>
    public interface INavigationGuard
    {
        /// <summary>
        /// Returns true when leaving the page is allowed, false to stay on the page.
        /// </summary>
        bool ConfirmLeave();
    }
}
