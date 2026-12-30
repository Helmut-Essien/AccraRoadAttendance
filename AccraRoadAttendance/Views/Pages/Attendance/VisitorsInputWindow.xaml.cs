using System;
using System.ComponentModel;
using System.Globalization;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace AccraRoadAttendance.Views.Pages.Attendance
{
    public partial class VisitorsInputWindow : Window, INotifyPropertyChanged
    {
        private int _visitors;
        private int _children;
        private decimal _offeringAmount;
        private string _serviceTheme = string.Empty;

        public VisitorsInputWindow()
        {
            InitializeComponent();
            DataContext = this;
            Loaded += (_, _) => VisitorsTextBox.Focus();
        }

        /// <summary>
        /// Shows a read-only review of the roll counts before saving. Every active member
        /// defaults to Absent, so this is the main safety net against saving an incomplete roll.
        /// </summary>
        public void SetRollSummary(int presentCount, int absentCount, int excusedCount, int totalActive)
        {
            RollSummaryText.Text =
                $"Roll: {totalActive} active member{(totalActive == 1 ? "" : "s")} — " +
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
                SaveButton.Content = "Save summary";
            }
        }

        public int Visitors
        {
            get => _visitors;
            set
            {
                if (value < 0)
                    throw new ArgumentException("Visitors cannot be negative");
                _visitors = value;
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
                OnPropertyChanged(nameof(OfferingAmount));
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
            try
            {
                this.Visitors = ParseNonNegativeInt(VisitorsTextBox.Text, "Visitors");
                this.Children = ParseNonNegativeInt(ChildrenTextBox.Text, "Children");
                this.OfferingAmount = ParseNonNegativeDecimal(OfferingTextBox.Text);
                this.ServiceTheme = ThemeTextBox.Text.Trim();

                // Setting DialogResult closes a dialog shown with ShowDialog.
                DialogResult = true;
            }
            catch (Exception ex)
            {
                MessageBox.Show(
                    $"Please fix the highlighted values.\n{ex.Message}",
                    "Check service details",
                    MessageBoxButton.OK,
                    MessageBoxImage.Warning);
            }
        }

        private static int ParseNonNegativeInt(string? text, string fieldName)
        {
            if (string.IsNullOrWhiteSpace(text))
                return 0;
            if (!int.TryParse(text, out int value) || value < 0)
                throw new ArgumentException($"{fieldName} must be a whole number of 0 or more.");
            return value;
        }

        private static decimal ParseNonNegativeDecimal(string? text)
        {
            if (string.IsNullOrWhiteSpace(text))
                return 0;
            if (!decimal.TryParse(text, NumberStyles.Currency, CultureInfo.CurrentCulture, out decimal value) || value < 0)
                throw new ArgumentException("Offering amount must be 0 or more.");
            return value;
        }

        private void CancelButton_Click(object sender, RoutedEventArgs e)
        {
            DialogResult = false;
        }

        private void Window_KeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Escape)
            {
                DialogResult = false;
            }
        }

        private void Window_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            if (e.ButtonState == MouseButtonState.Pressed)
                DragMove();
        }
    }
}