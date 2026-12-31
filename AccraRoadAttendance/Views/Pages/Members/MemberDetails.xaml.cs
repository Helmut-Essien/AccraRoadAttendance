using AccraRoadAttendance.Models;
using AccraRoadAttendance.Services;
using AccraRoadAttendance.Views.Pages.Reports;
using Microsoft.Win32;
using System;
using System.Diagnostics;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;

namespace AccraRoadAttendance.Views.Pages.Members
{
    /// <summary>
    /// Interaction logic for MemberDetails.xaml
    /// </summary>
    public partial class MemberDetails : UserControl, IParameterReceiver
    {
        // DependencyProperty for Member
        public static readonly DependencyProperty MemberProperty = DependencyProperty.Register(
            nameof(Member),
            typeof(Member),
            typeof(MemberDetails),
            new PropertyMetadata(null));

        public Member Member
        {
            get { return (Member)GetValue(MemberProperty); }
            set { SetValue(MemberProperty, value); }
        }

        public void ReceiveParameter(object parameter)
        {
            if (parameter is Member member)
            {
                Member = member; // Set the Member property when receiving the parameter
            }
        }

        private readonly INavigationService _navigationService;
        private readonly IDialogService _dialogService;

        public MemberDetails(INavigationService navigationService, IDialogService dialogService)
        {
            InitializeComponent();
            _navigationService = navigationService;
            _dialogService = dialogService;
            DataContext = this; // Bind to the UserControl itself
        }

        private void Back_Click(object sender, RoutedEventArgs e)
        {
            _navigationService.NavigateTo<Members>();
        }

        private async void PrintToPdf_Click(object sender, RoutedEventArgs e)
        {
            if (Member == null)
            {
                await _dialogService.ShowErrorAsync(Window.GetWindow(this), "Print profile", "There is no member to print.");
                return;
            }

            var saveFileDialog = new SaveFileDialog
            {
                Filter = "PDF files (*.pdf)|*.pdf",
                FileName = $"{Member.FullName}_Details_{DateTime.Now:yyyyMMdd}.pdf"
            };

            if (saveFileDialog.ShowDialog() == true)
            {
                try
                {
                    var generator = new ReportGenerator();
                    generator.GenerateMemberDetailsReport(Member, saveFileDialog.FileName);
                    await _dialogService.ShowSuccessAsync(Window.GetWindow(this), "Profile saved.", saveFileDialog.FileName);
                }
                catch (Exception ex)
                {
                    Debug.WriteLine(ex);
                    await _dialogService.ShowErrorAsync(Window.GetWindow(this), "Print profile", "The profile could not be saved.");
                }
            }
        }
    }

    public sealed class NotProvidedConverter : IValueConverter
    {
        public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
        {
            var text = value as string ?? value?.ToString();
            return string.IsNullOrWhiteSpace(text) ? "Not provided" : text;
        }

        public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
            => Binding.DoNothing;
    }
}
