using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using AccraRoadAttendance.Models;

namespace AccraRoadAttendance.Controls
{
    /// <summary>
    /// Segmented one-click attendance status selector (Present | Absent | Excused).
    /// Bind <see cref="Status"/> two-way to an attendance record and listen to
    /// <see cref="StatusChanged"/> to react to user-initiated changes.
    /// </summary>
    public partial class StatusSelector : UserControl
    {
        public static readonly DependencyProperty StatusProperty = DependencyProperty.Register(
            nameof(Status),
            typeof(AttendanceStatus),
            typeof(StatusSelector),
            new FrameworkPropertyMetadata(
                AttendanceStatus.Absent,
                FrameworkPropertyMetadataOptions.BindsTwoWayByDefault,
                OnStatusChanged));

        public StatusSelector()
        {
            InitializeComponent();
            SyncToggles();
        }

        public AttendanceStatus Status
        {
            get => (AttendanceStatus)GetValue(StatusProperty);
            set => SetValue(StatusProperty, value);
        }

        /// <summary>Raised when the user picks a different status in the control.</summary>
        public event EventHandler? StatusChanged;

        private static void OnStatusChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
        {
            ((StatusSelector)d).SyncToggles();
        }

        private void SyncToggles()
        {
            var status = Status;
            PresentToggle.IsChecked = status == AttendanceStatus.Present;
            AbsentToggle.IsChecked = status == AttendanceStatus.Absent;
            ExcusedToggle.IsChecked = status == AttendanceStatus.Excused;
        }

        private void Segment_Click(object sender, RoutedEventArgs e)
        {
            if (sender is not ToggleButton { Tag: AttendanceStatus status })
                return;

            if (Status != status)
            {
                SetCurrentValue(StatusProperty, status);
                StatusChanged?.Invoke(this, EventArgs.Empty);
            }

            // ToggleButton flips its own IsChecked on click; re-derive from Status.
            SyncToggles();
        }
    }
}
