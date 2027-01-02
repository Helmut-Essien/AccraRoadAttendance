using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using AccraRoadAttendance.Models;
using AccraRoadAttendance.Services;

namespace AccraRoadAttendance.Views.Pages.Attendance
{
    public partial class VisitorFormWindow : Window
    {
        private readonly DateTime _serviceDate;
        private readonly ServiceType _serviceType;
        private readonly Visitor? _existingVisitor;
        private bool _isInitializing;

        public VisitorFormWindow(DateTime serviceDate, ServiceType serviceType, Visitor? existingVisitor = null)
        {
            InitializeComponent();

            _serviceDate = serviceDate.Date;
            _serviceType = serviceType;
            _existingVisitor = existingVisitor;

            ServiceCaptionText.Text = $"{serviceType.GetDisplayName()} · {serviceDate:dd MMM yyyy}";

            _isInitializing = true;
            if (existingVisitor != null)
            {
                FormTitleText.Text = "Edit visitor";
                FullNameTextBox.Text = existingVisitor.FullName;
                AddressTextBox.Text = existingVisitor.ResidentialAddress ?? string.Empty;
                MemberYesRadio.IsChecked = existingVisitor.IsChurchMember;
                MemberNoRadio.IsChecked = !existingVisitor.IsChurchMember;
                CongregationTextBox.Text = existingVisitor.CongregationName ?? string.Empty;
                var attendsOther = existingVisitor.AttendsOtherChurch == true;
                OtherChurchYesRadio.IsChecked = attendsOther;
                OtherChurchNoRadio.IsChecked = !attendsOther;
                OtherChurchTextBox.Text = existingVisitor.OtherChurchName ?? string.Empty;
                VisitPurposeRadio.IsChecked = existingVisitor.Purpose == VisitorPurpose.ToVisit;
                WorshipPurposeRadio.IsChecked = existingVisitor.Purpose == VisitorPurpose.ToWorship;
                ContactTextBox.Text = existingVisitor.Contact ?? string.Empty;
            }
            else
            {
                MemberNoRadio.IsChecked = true;
                OtherChurchNoRadio.IsChecked = true;
                WorshipPurposeRadio.IsChecked = true;
            }
            _isInitializing = false;

            UpdateConditionalFields();

            Loaded += (_, _) =>
            {
                FullNameTextBox.Focus();
                FullNameTextBox.SelectAll();
            };
        }

        public VisitorSaveRequest? Request { get; private set; }

        private void MembershipRadio_Checked(object sender, RoutedEventArgs e)
        {
            if (_isInitializing)
                return;
            UpdateConditionalFields();
        }

        private void OtherChurchRadio_Checked(object sender, RoutedEventArgs e)
        {
            if (_isInitializing)
                return;
            UpdateConditionalFields();
        }

        private void UpdateConditionalFields()
        {
            if (CongregationPanel == null || OtherChurchSection == null || OtherChurchNamePanel == null)
                return;

            var isMember = MemberYesRadio.IsChecked == true;
            CongregationPanel.Visibility = isMember ? Visibility.Visible : Visibility.Collapsed;
            OtherChurchSection.Visibility = isMember ? Visibility.Collapsed : Visibility.Visible;
            OtherChurchNamePanel.Visibility = !isMember && OtherChurchYesRadio.IsChecked == true
                ? Visibility.Visible
                : Visibility.Collapsed;
        }

        private void SaveButton_Click(object sender, RoutedEventArgs e)
        {
            if (!TryBuildRequest(out var request, out var error))
            {
                ShowValidationError(error ?? "Please check the visitor details.");
                return;
            }

            Request = request;
            DialogResult = true;
        }

        private bool TryBuildRequest(out VisitorSaveRequest? request, out string? error)
        {
            request = null;
            error = null;

            var fullName = FullNameTextBox.Text.Trim();
            if (string.IsNullOrWhiteSpace(fullName))
            {
                FullNameTextBox.Focus();
                error = "Enter the visitor's full name.";
                return false;
            }

            var isMember = MemberYesRadio.IsChecked == true;
            var congregationName = CongregationTextBox.Text.Trim();
            if (isMember && string.IsNullOrWhiteSpace(congregationName))
            {
                CongregationTextBox.Focus();
                error = "Enter the name of the congregation.";
                return false;
            }

            bool? attendsOtherChurch = null;
            var otherChurchName = string.Empty;
            if (!isMember)
            {
                if (OtherChurchYesRadio.IsChecked != true && OtherChurchNoRadio.IsChecked != true)
                {
                    error = "Please indicate whether the visitor attends some other church.";
                    return false;
                }

                attendsOtherChurch = OtherChurchYesRadio.IsChecked == true;
                if (attendsOtherChurch.Value)
                {
                    otherChurchName = OtherChurchTextBox.Text.Trim();
                    if (string.IsNullOrWhiteSpace(otherChurchName))
                    {
                        OtherChurchTextBox.Focus();
                        error = "Enter the name of the church the visitor attends.";
                        return false;
                    }
                }
            }

            VisitorPurpose? purpose = VisitPurposeRadio.IsChecked == true
                ? VisitorPurpose.ToVisit
                : WorshipPurposeRadio.IsChecked == true
                    ? VisitorPurpose.ToWorship
                    : null;
            if (purpose == null)
            {
                error = "Select the purpose of the visit.";
                return false;
            }

            request = new VisitorSaveRequest
            {
                Id = _existingVisitor?.Id,
                ServiceDate = _serviceDate,
                ServiceType = _serviceType,
                FullName = fullName,
                ResidentialAddress = AddressTextBox.Text.Trim(),
                IsChurchMember = isMember,
                CongregationName = isMember ? congregationName : null,
                AttendsOtherChurch = isMember ? null : attendsOtherChurch,
                OtherChurchName = !isMember && attendsOtherChurch == true ? otherChurchName : null,
                Purpose = purpose.Value,
                Contact = ContactTextBox.Text.Trim()
            };
            return true;
        }

        private void ShowValidationError(string message)
        {
            ValidationErrorText.Text = message;
            ValidationErrorText.Visibility = Visibility.Visible;
        }

        private void CancelButton_Click(object sender, RoutedEventArgs e)
        {
            DialogResult = false;
        }

        private void Header_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            if (e.ButtonState == MouseButtonState.Pressed)
                DragMove();
        }

        private void Window_KeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key != Key.Escape)
                return;

            e.Handled = true;
            if (DialogResult is null)
                DialogResult = false;
        }
    }
}
