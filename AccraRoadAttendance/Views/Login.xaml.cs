using System;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using AccraRoadAttendance.Models;
using AccraRoadAttendance.Services;
using MaterialDesignThemes.Wpf;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;

namespace AccraRoadAttendance.Views
{
    /// <summary>
    /// Interaction logic for Login.xaml
    /// </summary>
    public partial class Login : Window
    {
        private readonly UserManager<User> _userManager;
        private readonly CurrentUserService _currentUserService;
        private readonly IServiceProvider _serviceProvider;
        private readonly ThemeService _themeService;
        private readonly IDialogService _dialogService;

        public Login(
            UserManager<User> userManager,
            CurrentUserService currentUserService,
            IServiceProvider serviceProvider,
            ThemeService themeService,
            IDialogService dialogService)
        {
            InitializeComponent();
            _userManager = userManager;
            _currentUserService = currentUserService;
            _serviceProvider = serviceProvider;
            _themeService = themeService;
            _dialogService = dialogService;

            Loaded += Login_Loaded;
            _themeService.ThemeChanged += OnThemeChanged;
            Closed += (_, _) => _themeService.ThemeChanged -= OnThemeChanged;
        }

        private void Login_Loaded(object sender, RoutedEventArgs e)
        {
            UpdateThemeButton();
            txtUsername.Focus();
        }

        private void OnThemeChanged(object? sender, EventArgs e) => UpdateThemeButton();

        private void UpdateThemeButton()
        {
            var isDark = _themeService.IsDarkTheme;
            ThemeIcon.Kind = isDark ? PackIconKind.WhiteBalanceSunny : PackIconKind.WeatherNight;
            var label = isDark ? "Switch to light theme" : "Switch to dark theme";
            ThemeButton.ToolTip = label;
            AutomationProperties.SetName(ThemeButton, label);
        }

        private void ToggleTheme_Click(object sender, RoutedEventArgs e) => _themeService.Toggle();

        private void TogglePasswordVisibility_Checked(object sender, RoutedEventArgs e)
        {
            // Copy password from PasswordBox to TextBox
            txtPasswordVisible.Text = txtPassword.Password;
            // Hide PasswordBox, show TextBox
            txtPassword.Visibility = Visibility.Collapsed;
            txtPasswordVisible.Visibility = Visibility.Visible;
            if (togglePasswordVisibility.Content is PackIcon openIcon)
                openIcon.Kind = PackIconKind.Eye;
            AutomationProperties.SetName(togglePasswordVisibility, "Hide password");
            togglePasswordVisibility.ToolTip = "Hide password";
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
            if (togglePasswordVisibility.Content is PackIcon closedIcon)
                closedIcon.Kind = PackIconKind.EyeOff;
            AutomationProperties.SetName(togglePasswordVisibility, "Show password");
            togglePasswordVisibility.ToolTip = "Show password";
            // Set focus to PasswordBox
            txtPassword.Focus();
        }

        private void ShowError(string message)
        {
            LoginErrorText.Text = message;
            LoginErrorBanner.Visibility = Visibility.Visible;
        }

        private void ClearError()
        {
            if (LoginErrorBanner.Visibility != Visibility.Visible)
                return;
            LoginErrorBanner.Visibility = Visibility.Collapsed;
            LoginErrorText.Text = string.Empty;
        }

        private void Credential_TextChanged(object sender, TextChangedEventArgs e) => ClearError();

        private void Credential_PasswordChanged(object sender, RoutedEventArgs e) => ClearError();

        private async void LoginBtn_Click(object sender, RoutedEventArgs e)
        {
            string email = txtUsername.Text;
            // Use the password from the visible control
            string password = txtPassword.Visibility == Visibility.Visible ? txtPassword.Password : txtPasswordVisible.Text;

            ClearError();

            if (string.IsNullOrWhiteSpace(email) || string.IsNullOrEmpty(password))
            {
                ShowError("Enter both your email and password.");
                (string.IsNullOrWhiteSpace(email) ? txtUsername : (txtPassword.Visibility == Visibility.Visible ? (Control)txtPassword : txtPasswordVisible)).Focus();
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
                    ShowError("Invalid email or password. Check your details and try again.");
                    (txtPassword.Visibility == Visibility.Visible ? (Control)txtPassword : txtPasswordVisible).Focus();
                }
            }
            catch (Exception)
            {
                ShowError("Sign-in failed. Check your connection and try again.");
            }
            finally
            {
                loginBtn.IsEnabled = true;
                loginBtn.Content = "SIGN IN";
            }
        }

        private void CloseLogin(object sender, RoutedEventArgs e)
        {
            Application.Current.Shutdown();
        }

        private async void SignInHelp_Click(object sender, RoutedEventArgs e)
        {
            await _dialogService.ShowMessageAsync(
                this,
                "Sign-in help",
                "Sign in with the email and password for your church account.\n\nIf you cannot sign in, ask an administrator to reset your password.");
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
            if (e.ButtonState == MouseButtonState.Pressed)
                DragMove();
        }

        private void TxtPassword_KeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Enter)
            {
                // Prevent the "ding" sound
                e.Handled = true;
                LoginBtn_Click(this, new RoutedEventArgs());
            }
        }

        private void TxtPasswordVisible_KeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Enter)
            {
                // Prevent the "ding" sound
                e.Handled = true;
                LoginBtn_Click(this, new RoutedEventArgs());
            }
        }
    }
}
