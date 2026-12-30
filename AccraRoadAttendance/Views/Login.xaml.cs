using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using MaterialDesignThemes.Wpf;
using MaterialDesignColors;
using AccraRoadAttendance.Models;
using Microsoft.AspNetCore.Identity;
using AccraRoadAttendance.Services;
using Microsoft.Extensions.DependencyInjection;

namespace AccraRoadAttendance.Views
{
    /// <summary>
    /// Interaction logic for Login.xaml
    /// </summary>
    public partial class Login : Window
    {
        public bool IsDarkTheme { get; set; }
        private readonly PaletteHelper paletteHelper = new PaletteHelper();
        private readonly UserManager<User> _userManager;
        private readonly CurrentUserService _currentUserService;
        private readonly IServiceProvider _serviceProvider;
        public Login(UserManager<User> userManager, CurrentUserService currentUserService, IServiceProvider serviceProvider)
        {
            InitializeComponent();
            _userManager = userManager;
            _currentUserService = currentUserService;
            _serviceProvider = serviceProvider;
            DataContext = this;

            Loaded += Login_Loaded;
        }

        private void Login_Loaded(object sender, RoutedEventArgs e)
        {
            // Get the current theme
            Theme theme = paletteHelper.GetTheme();
            IsDarkTheme = theme.GetBaseTheme() == BaseTheme.Dark;

            // Set the initial image source based on the theme
            logoImage.Source = new BitmapImage(new Uri(
                IsDarkTheme
                    ? "pack://application:,,,/AccraRoadAttendance;component/AppImages/CLogocw.png"
                    : "pack://application:,,,/AccraRoadAttendance;component/AppImages/CLogoc.png"));

            txtUsername.Focus();
        }

        private void TogglePasswordVisibility_Checked(object sender, RoutedEventArgs e)
        {
            // Copy password from PasswordBox to TextBox
            txtPasswordVisible.Text = txtPassword.Password;
            // Hide PasswordBox, show TextBox
            txtPassword.Visibility = Visibility.Collapsed;
            txtPasswordVisible.Visibility = Visibility.Visible;
            // Change icon to "EyeOff"
            if (togglePasswordVisibility.Content is PackIcon hideIcon)
                hideIcon.Kind = PackIconKind.EyeOff;
            // Set focus to TextBox
            txtPasswordVisible.Focus();
        }

        private void TogglePasswordVisibility_Unchecked(object sender, RoutedEventArgs e)
        {
            // Copy text from TextBox to PasswordBox
            txtPassword.Password = txtPasswordVisible.Text;
            // Hide TextBox, show PasswordBox
            txtPasswordVisible.Visibility = Visibility.Collapsed;
            txtPassword.Visibility = Visibility.Visible;
            // Change icon to "Eye"
            if (togglePasswordVisibility.Content is PackIcon showIcon)
                showIcon.Kind = PackIconKind.Eye;
            // Set focus to PasswordBox
            txtPassword.Focus();
        }

        private async void LoginBtn_Click(object sender, RoutedEventArgs e)
        {
            string email = txtUsername.Text;
            //string password = txtPassword.Password;
            // Use the password from the visible control
            string password = txtPassword.Visibility == Visibility.Visible ? txtPassword.Password : txtPasswordVisible.Text;

            if (string.IsNullOrWhiteSpace(email) || string.IsNullOrEmpty(password))
            {
                MessageBox.Show("Please enter both email and password.", "Sign in", MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }

            loginBtn.IsEnabled = false;
            loginBtn.Content = "SIGNING IN...";
            try
            {
                bool loginSuccessful = await _currentUserService.LoginAsync(email.Trim(), password);
                if (loginSuccessful)
                {
                    var mainWindow = _serviceProvider.GetRequiredService<MainWindow>();
                    mainWindow.Show();
                    Close();
                }
                else
                {
                    MessageBox.Show("Invalid email or password.", "Sign in failed", MessageBoxButton.OK, MessageBoxImage.Warning);
                    txtPassword.Focus();
                }
            }
            finally
            {
                loginBtn.IsEnabled = true;
                loginBtn.Content = "SIGN IN";
            }
        }


        private void toggleTheme(object sender, RoutedEventArgs e)
        {
            Theme theme = paletteHelper.GetTheme();

            if (IsDarkTheme = theme.GetBaseTheme() == BaseTheme.Dark)
            {
                IsDarkTheme = false;
                theme.SetBaseTheme(BaseTheme.Light);
                // Change image for light theme
                logoImage.Source = new BitmapImage(new Uri("pack://application:,,,/AccraRoadAttendance;component/AppImages/CLogoc.png"));
            }
            else
            {
                IsDarkTheme = true;
                theme.SetBaseTheme(BaseTheme.Dark);
                // Change image for light theme
                logoImage.Source = new BitmapImage(new Uri("pack://application:,,,/AccraRoadAttendance;component/AppImages/CLogocw.png"));
            }
            paletteHelper.SetTheme(theme);
        }

        private void exitApp(object sender, RoutedEventArgs e)
        {
            Application.Current.Shutdown();
        }

        private void CloseLogin(object sender, RoutedEventArgs e) => exitApp(sender, e);

        private void HelpMe_Click(object sender, RoutedEventArgs e)
        {
            MessageBox.Show(
                "Sign in with the email and password for your church account.\n\nIf you cannot sign in, ask an administrator to reset your password.",
                "Sign-in help",
                MessageBoxButton.OK,
                MessageBoxImage.Information);
        }

        private void TxtUsername_KeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Enter)
            {
                e.Handled = true;
                if (txtPassword.Visibility == Visibility.Visible)
                    txtPassword.Focus();
                else
                    txtPasswordVisible.Focus();
            }
        }

        protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
        {
            base.OnMouseLeftButtonDown(e);
            DragMove();
        }

        private void TxtPassword_KeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Enter)
            {
                // Prevent the "ding" sound
                e.Handled = true;

                // Reuse your existing LoginBtn_Click logic
                LoginBtn_Click(this, new RoutedEventArgs());
            }
        }

        private void TxtPasswordVisible_KeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Enter)
            {
                // Prevent the "ding" sound
                e.Handled = true;

                // Trigger the login process
                LoginBtn_Click(this, new RoutedEventArgs());
            }
        }

    }
}
