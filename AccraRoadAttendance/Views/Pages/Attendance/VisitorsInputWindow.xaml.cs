using System;
using System.ComponentModel;
using System.Globalization;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace AccraRoadAttendance.Views.Pages.Attendance
{
    public partial class VisitorsInputWindow : Window, INotifyPropertyChanged, IDataErrorInfo
    {
        private int _visitors;
        private int _children;
        private decimal _offeringAmount;
        private string _serviceTheme = string.Empty;
        private string _visitorsText = "0";
        private string _childrenText = "0";
        private string _offeringText = "0";

        public VisitorsInputWindow()
        {
            InitializeComponent();
            DataContext = this;
            Loaded += (_, _) =>
            {
                VisitorsTextBox.Focus();
                VisitorsTextBox.SelectAll();
            };
        }

        /// <summary>
        /// Shows a read-only review of the roll counts before saving. Every active member
        /// defaults to Absent, so this is the main safety net against saving an incomplete roll.
        /// </summary>
        public void SetRollSummary(int presentCount, int absentCount, int excusedCount, int totalActive)
        {
            RollSummaryText.Text =
                $"{totalActive} active member{(totalActive == 1 ? "" : "s")}: " +
                $"{presentCount} Present, {absentCount} Absent, {excusedCount} Excused";
            RollCountsText.Text = "Every active member is saved with the status shown above.";

            if (presentCount == 0)
            {
                NoPresentWarningText.Text =
                    $"No member is marked Present. The roll will be saved with 0 Present " +
                    $"({absentCount} Absent, {excusedCount} Excused).";
                NoPresentWarningBorder.Visibility = Visibility.Visible;
                SaveButton.Content = "Save anyway";
            }
            else
            {
                NoPresentWarningBorder.Visibility = Visibility.Collapsed;
                SaveButton.Content = "Save attendance";
            }
        }

        /// <summary>
        /// Locks the numeric visitor field to the number of visitor details recorded for
        /// this service, so the summary count cannot drift from the visitor list.
        /// </summary>
        public void UseRecordedVisitors(int count)
        {
            Visitors = count;
            VisitorsTextBox.Text = _visitorsText;
            VisitorsLabel.Text = "Visitors (from details)";
            VisitorsTextBox.IsEnabled = false;
            VisitorsTextBox.ToolTip = "Visitor count is taken from the visitor details recorded for this service.";
        }

        public int Visitors
        {
            get => _visitors;
            set
            {
                if (value < 0)
                    throw new ArgumentException("Visitors cannot be negative");
                _visitors = value;
                if (_visitorsText != value.ToString(CultureInfo.InvariantCulture))
                {
                    _visitorsText = value.ToString(CultureInfo.InvariantCulture);
                    OnPropertyChanged(nameof(VisitorsText));
                }
                OnPropertyChanged(nameof(Visitors));
            }
        }

        public int Children
        {
            get => _children;
            set
            {
                if (value < 0)
                    throw new ArgumentException("Children cannot be negative");
                _children = value;
                if (_childrenText != value.ToString(CultureInfo.InvariantCulture))
                {
                    _childrenText = value.ToString(CultureInfo.InvariantCulture);
                    OnPropertyChanged(nameof(ChildrenText));
                }
                OnPropertyChanged(nameof(Children));
            }
        }

        public decimal OfferingAmount
        {
            get => _offeringAmount;
            set
            {
                if (value < 0)
                    throw new ArgumentException("Offering amount cannot be negative");
                _offeringAmount = value;
                // Match the culture used by validation and SaveButton_Click parsing so a
                // pre-filled amount round-trips instead of being read with swapped separators.
                var formatted = value.ToString("0.##", CultureInfo.CurrentCulture);
                if (_offeringText != formatted)
                {
                    _offeringText = formatted;
                    OnPropertyChanged(nameof(OfferingText));
                }
                OnPropertyChanged(nameof(OfferingAmount));
            }
        }

        // Text-backed bindings: allow blank (= 0) and report validation errors inline.
        public string VisitorsText
        {
            get => _visitorsText;
            set
            {
                var normalized = value ?? string.Empty;
                if (_visitorsText == normalized)
                    return;
                _visitorsText = normalized;
                OnPropertyChanged(nameof(VisitorsText));
            }
        }

        public string ChildrenText
        {
            get => _childrenText;
            set
            {
                var normalized = value ?? string.Empty;
                if (_childrenText == normalized)
                    return;
                _childrenText = normalized;
                OnPropertyChanged(nameof(ChildrenText));
            }
        }

        public string OfferingText
        {
            get => _offeringText;
            set
            {
                var normalized = value ?? string.Empty;
                if (_offeringText == normalized)
                    return;
                _offeringText = normalized;
                OnPropertyChanged(nameof(OfferingText));
            }
        }

        public string ServiceTheme
        {
            get => _serviceTheme;
            set
            {
                // Do not trim here: the TextBox binds with UpdateSourceTrigger=PropertyChanged,
                // so trimming while typing would swallow spaces between words.
                _serviceTheme = value ?? string.Empty;
                OnPropertyChanged(nameof(ServiceTheme));
            }
        }

        public event PropertyChangedEventHandler? PropertyChanged;

        protected virtual void OnPropertyChanged(string propertyName)
        {
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
        }

        public string Error => string.Empty;

        public string this[string columnName] => columnName switch
        {
            nameof(VisitorsText) => ValidateNonNegativeInt(VisitorsText, "Visitors"),
            nameof(ChildrenText) => ValidateNonNegativeInt(ChildrenText, "Children"),
            nameof(OfferingText) => ValidateNonNegativeDecimal(OfferingText),
            _ => string.Empty
        };

        private static string ValidateNonNegativeInt(string? text, string fieldName)
        {
            if (string.IsNullOrWhiteSpace(text))
                return string.Empty;
            if (!int.TryParse(text.Trim(), NumberStyles.Integer, CultureInfo.CurrentCulture, out int value) || value < 0)
                return $"{fieldName} must be a whole number of 0 or more.";
            return string.Empty;
        }

        private static string ValidateNonNegativeDecimal(string? text)
        {
            if (string.IsNullOrWhiteSpace(text))
                return string.Empty;
            if (!decimal.TryParse(text.Trim(), NumberStyles.Currency, CultureInfo.CurrentCulture, out decimal value) || value < 0)
                return "Offering must be an amount of 0 or more.";
            return string.Empty;
        }

        private void IntegerValidationTextBox(object sender, TextCompositionEventArgs e)
        {
            var regex = new Regex("[^0-9]+");
            e.Handled = regex.IsMatch(e.Text);
        }

        private void DecimalValidationTextBox(object sender, TextCompositionEventArgs e)
        {
            var textBox = sender as TextBox;
            var fullText = textBox?.Text.Insert(textBox.CaretIndex, e.Text) ?? string.Empty;
            e.Handled = !decimal.TryParse(fullText, NumberStyles.Currency, CultureInfo.CurrentCulture, out _);
        }

        private void SaveButton_Click(object sender, RoutedEventArgs e)
        {
            // Commit the LostFocus bindings and surface every inline error at once.
            VisitorsTextBox.GetBindingExpression(TextBox.TextProperty)?.UpdateSource();
            ChildrenTextBox.GetBindingExpression(TextBox.TextProperty)?.UpdateSource();
            OfferingTextBox.GetBindingExpression(TextBox.TextProperty)?.UpdateSource();

            if (Validation.GetHasError(VisitorsTextBox) || Validation.GetHasError(ChildrenTextBox) || Validation.GetHasError(OfferingTextBox))
            {
                if (Validation.GetHasError(VisitorsTextBox))
                    VisitorsTextBox.Focus();
                else if (Validation.GetHasError(ChildrenTextBox))
                    ChildrenTextBox.Focus();
                else
                    OfferingTextBox.Focus();
                return;
            }

            this.Visitors = ParseNonNegativeInt(VisitorsText, "Visitors");
            this.Children = ParseNonNegativeInt(ChildrenText, "Children");
            this.OfferingAmount = ParseNonNegativeDecimal(OfferingText);
            this.ServiceTheme = ThemeTextBox.Text.Trim();

            // Setting DialogResult closes a dialog shown with ShowDialog.
            DialogResult = true;
        }

        private static int ParseNonNegativeInt(string? text, string fieldName)
        {
            if (string.IsNullOrWhiteSpace(text))
                return 0;
            if (!int.TryParse(text.Trim(), NumberStyles.Integer, CultureInfo.CurrentCulture, out int value) || value < 0)
                throw new ArgumentException($"{fieldName} must be a whole number of 0 or more.");
            return value;
        }

        private static decimal ParseNonNegativeDecimal(string? text)
        {
            if (string.IsNullOrWhiteSpace(text))
                return 0;
            if (!decimal.TryParse(text.Trim(), NumberStyles.Currency, CultureInfo.CurrentCulture, out decimal value) || value < 0)
                throw new ArgumentException("Offering must be an amount of 0 or more.");
            return value;
        }

        private void CancelButton_Click(object sender, RoutedEventArgs e)
        {
            DialogResult = false;
        }

        private void Window_KeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key != Key.Escape)
                return;

            // The cancel button is IsCancel, so Escape may already have closed the dialog.
            // Setting DialogResult again after ShowDialog has finished throws.
            e.Handled = true;
            if (DialogResult is null)
                DialogResult = false;
        }

        private void Window_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            if (e.ButtonState == MouseButtonState.Pressed)
                DragMove();
        }
    }
}
