using AccraRoadAttendance.Data;
using AccraRoadAttendance.Models;
using AccraRoadAttendance.Services;
using MaterialDesignThemes.Wpf;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;

namespace AccraRoadAttendance.Views.Pages.Users
{
    public partial class UsersManagement : UserControl
    {
        private readonly AttendanceDbContext _context;
        private readonly UserManager<User> _userManager;
        private readonly RoleManager<IdentityRole> _roleManager;
        private readonly System.Windows.Threading.DispatcherTimer _searchTimer;
        private CancellationTokenSource? _searchCts;
        private readonly ILogger<UsersManagement> _logger;
        private readonly IDialogService _dialogService;
        private readonly CurrentUserService _currentUserService;
        private Member? _selectedMember;
        private bool _applyingSelection;

        public UsersManagement(
            AttendanceDbContext context,
            UserManager<User> userManager,
            RoleManager<IdentityRole> roleManager,
            ILogger<UsersManagement> logger,
            IDialogService dialogService,
            CurrentUserService currentUserService)
        {
            InitializeComponent();
            _context = context;
            _userManager = userManager;
            _roleManager = roleManager;
            _logger = logger ?? throw new ArgumentNullException(nameof(logger));
            _dialogService = dialogService ?? throw new ArgumentNullException(nameof(dialogService));
            _currentUserService = currentUserService ?? throw new ArgumentNullException(nameof(currentUserService));

            _searchTimer = new System.Windows.Threading.DispatcherTimer
            {
                Interval = TimeSpan.FromMilliseconds(300)
            };
            _searchTimer.Tick += SearchTimer_Tick;

            _searchCts = new CancellationTokenSource();

            _ = LoadData();

            this.Unloaded += UsersManagement_Unloaded;
        }

        private Window? OwnerWindow => Window.GetWindow(this);

        private async Task<bool> EnsureAdminAsync(string title)
        {
            if (_currentUserService.IsInRole("Admin"))
                return true;

            await _dialogService.ShowErrorAsync(
                OwnerWindow,
                title,
                "You do not have permission to manage user accounts.");
            return false;
        }

        private async Task LoadData()
        {
            if (!await EnsureAdminAsync("Could not load users"))
                return;

            try
            {
                usersDataGrid.ItemsSource = null;

                var allRoles = await _roleManager.Roles.ToListAsync();
                roleComboBox.ItemsSource = allRoles;

                var users = await _context.Users
                    .Include(u => u.Member)
                    .ToListAsync();

                var userViewModels = new ObservableCollection<UserViewModel>();
                foreach (var user in users)
                {
                    var roles = await _userManager.GetRolesAsync(user);
                    var savedRoleName = roles.FirstOrDefault();
                    userViewModels.Add(new UserViewModel
                    {
                        User = user,
                        Roles = allRoles,
                        SavedRoleName = savedRoleName,
                        SelectedRole = allRoles.FirstOrDefault(r => r.Name == savedRoleName) ?? allRoles.First()
                    });
                }

                usersDataGrid.ItemsSource = userViewModels;
                usersDataGrid.Items.Refresh();
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine(ex);
                await _dialogService.ShowErrorAsync(OwnerWindow, "Could not load users", "Users could not be loaded.");
            }
        }

        private async void SearchTimer_Tick(object? sender, EventArgs e)
        {
            _searchTimer.Stop();

            if (_searchCts is null || _searchCts.IsCancellationRequested)
                return;

            var token = _searchCts.Token;
            if (string.IsNullOrWhiteSpace(searchTextBox.Text))
            {
                membersListBox.ItemsSource = null;
                membersListBox.Visibility = Visibility.Collapsed;
                noMembersMatchText.Visibility = Visibility.Collapsed;
                return;
            }

            var searchText = searchTextBox.Text.ToLower();

            try
            {
                var userMemberIds = await _context.Users.Select(u => u.MemberId).ToListAsync(token);
                var members = await _context.Members
                    .Where(m => !userMemberIds.Contains(m.Id) &&
                               (m.FirstName.ToLower().Contains(searchText) ||
                                m.LastName.ToLower().Contains(searchText) ||
                                (m.OtherNames != null && m.OtherNames.ToLower().Contains(searchText)) ||
                                (m.PhoneNumber != null && m.PhoneNumber.Contains(searchText)) ||
                                (m.Email != null && m.Email.Contains(searchText))))
                    .ToListAsync(token);

                membersListBox.ItemsSource = members;
                var hasMatches = members.Count > 0;
                membersListBox.Visibility = hasMatches ? Visibility.Visible : Visibility.Collapsed;
                noMembersMatchText.Visibility = hasMatches ? Visibility.Collapsed : Visibility.Visible;
            }
            catch (OperationCanceledException)
            {
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine(ex);
            }
        }

        private void SearchTextBox_TextChanged(object sender, TextChangedEventArgs e)
        {
            if (_applyingSelection)
                return;

            ClearAddError();

            _searchCts?.Cancel();
            _searchCts?.Dispose();
            _searchCts = new CancellationTokenSource();

            _searchTimer.Stop();
            _searchTimer.Start();
        }

        private void MembersListBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (membersListBox.SelectedItem is not Member selectedMember)
                return;

            _applyingSelection = true;
            try
            {
                _selectedMember = selectedMember;
                userFormPanel.Visibility = Visibility.Visible;
                emailTextBox.Text = _selectedMember.Email ?? string.Empty;
                emailTextBox.IsEnabled = string.IsNullOrEmpty(_selectedMember.Email);
                membersListBox.Visibility = Visibility.Collapsed;
                noMembersMatchText.Visibility = Visibility.Collapsed;
                selectedMemberChip.Content = selectedMember.FullName;
                selectedMemberChip.Visibility = Visibility.Visible;
                searchTextBox.Text = selectedMember.FullName ?? string.Empty;
                ClearAddError();
            }
            finally
            {
                _applyingSelection = false;
            }
        }

        private async void AddUser_Click(object sender, RoutedEventArgs e)
        {
            if (!await EnsureAdminAsync("Could not create user"))
                return;

            try
            {
                if (passwordTextBox.Visibility == Visibility.Visible)
                    passwordBox.Password = passwordTextBox.Text;

                if (_selectedMember == null)
                {
                    ShowAddError("Select a member.");
                    return;
                }

                if (roleComboBox.SelectedItem is not IdentityRole selectedRole)
                {
                    ShowAddError("Select a role.");
                    return;
                }

                if (string.IsNullOrWhiteSpace(passwordBox.Password))
                {
                    ShowAddError("Password is required.");
                    return;
                }

                var email = emailTextBox.Text.Trim();
                if (string.IsNullOrWhiteSpace(email))
                {
                    ShowAddError("Email is required.");
                    return;
                }

                System.Diagnostics.Debug.WriteLine($"Attempting to create user with email: {email}");
                System.Diagnostics.Debug.WriteLine($"Selected member ID: {_selectedMember.Id}");
                System.Diagnostics.Debug.WriteLine($"Selected role: {selectedRole.Name}");

                var user = new User
                {
                    UserName = email,
                    Email = email,
                    MemberId = _selectedMember.Id
                };

                System.Diagnostics.Debug.WriteLine("User object created:");
                System.Diagnostics.Debug.WriteLine($"UserName: {user.UserName}");
                System.Diagnostics.Debug.WriteLine($"Email: {user.Email}");
                System.Diagnostics.Debug.WriteLine($"MemberId: {user.MemberId}");

                var result = await _userManager.CreateAsync(user, passwordBox.Password);

                if (result.Succeeded)
                {
                    System.Diagnostics.Debug.WriteLine("User created successfully, adding role...");
                    if (string.IsNullOrEmpty(selectedRole.Name))
                    {
                        ShowAddError("The selected role is invalid.");
                        return;
                    }

                    var roleResult = await _userManager.AddToRoleAsync(user, selectedRole.Name);

                    if (roleResult.Succeeded)
                    {
                        System.Diagnostics.Debug.WriteLine("Role added successfully");
                        ShowSuccess("User created successfully");
                        ClearForm();
                        await LoadData();
                    }
                    else
                    {
                        System.Diagnostics.Debug.WriteLine("Failed to add role:");
                        foreach (var error in roleResult.Errors)
                        {
                            System.Diagnostics.Debug.WriteLine($"Code: {error.Code}, Description: {error.Description}");
                        }

                        ShowAddError(FormatIdentityErrors(roleResult.Errors));
                    }
                }
                else
                {
                    System.Diagnostics.Debug.WriteLine("User creation failed:");
                    foreach (var error in result.Errors)
                    {
                        System.Diagnostics.Debug.WriteLine($"Code: {error.Code}, Description: {error.Description}");
                    }

                    ShowAddError(FormatIdentityErrors(result.Errors));
                }
            }
            catch (DbUpdateException dbEx)
            {
                System.Diagnostics.Debug.WriteLine(dbEx);
                await _dialogService.ShowErrorAsync(
                    OwnerWindow,
                    "Could not create user",
                    "A database error occurred while creating the user.");
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine(ex);
                await _dialogService.ShowErrorAsync(
                    OwnerWindow,
                    "Could not create user",
                    "The user could not be created.");
            }
        }

        private async void SaveRole_Click(object sender, RoutedEventArgs e)
        {
            if (!await EnsureAdminAsync("Could not update role"))
                return;

            if (((FrameworkElement)sender).DataContext is not UserViewModel viewModel ||
                viewModel.SelectedRole == null)
                return;

            try
            {
                _logger.LogInformation("Starting role update for user {UserId}", viewModel.User.Id);
                _logger.LogInformation("Selected role in UI: {SelectedRole}", viewModel.SelectedRole.Name);

                var user = await _userManager.FindByIdAsync(viewModel.User.Id);
                if (user == null)
                {
                    _logger.LogWarning("User {UserId} not found in database", viewModel.User.Id);
                    await _dialogService.ShowErrorAsync(OwnerWindow, "Could not update role", "That user could not be found.");
                    return;
                }

                var currentRoles = await _userManager.GetRolesAsync(user);
                _logger.LogInformation("Current roles for user {UserId}: {Roles}",
                    user.Id, string.Join(", ", currentRoles));

                if (string.IsNullOrEmpty(viewModel.SelectedRole.Name))
                {
                    ShowUsersError("The selected role is invalid.");
                    return;
                }

                var leavingAdmin = currentRoles.Any(role => string.Equals(role, "Admin", StringComparison.OrdinalIgnoreCase))
                    && !string.Equals(viewModel.SelectedRole.Name, "Admin", StringComparison.OrdinalIgnoreCase);
                if (leavingAdmin)
                {
                    var admins = await _userManager.GetUsersInRoleAsync("Admin");
                    if (admins.Count <= 1)
                    {
                        ShowUsersError("This is the last administrator. Assign another administrator before changing this role.");
                        return;
                    }
                }

                var removeResult = await _userManager.RemoveFromRolesAsync(user, currentRoles);
                if (!removeResult.Succeeded)
                {
                    _logger.LogError("Failed to remove roles for user {UserId}. Errors: {Errors}",
                        user.Id, string.Join(", ", removeResult.Errors.Select(error => error.Description)));
                    ShowUsersError(FormatIdentityErrors(removeResult.Errors));
                    return;
                }

                _logger.LogInformation("Successfully removed all roles for user {UserId}", user.Id);

                var addResult = await _userManager.AddToRoleAsync(user, viewModel.SelectedRole.Name);
                if (!addResult.Succeeded)
                {
                    _logger.LogError("Failed to add role {Role} to user {UserId}. Errors: {Errors}",
                        viewModel.SelectedRole.Name, user.Id,
                        string.Join(", ", addResult.Errors.Select(error => error.Description)));
                    ShowUsersError(FormatIdentityErrors(addResult.Errors));
                    return;
                }

                _logger.LogInformation("Successfully added role {Role} to user {UserId}",
                    viewModel.SelectedRole.Name, user.Id);

                var updatedRoles = await _userManager.GetRolesAsync(user);
                _logger.LogInformation("Roles after update for user {UserId}: {Roles}",
                    user.Id, string.Join(", ", updatedRoles));

                if (updatedRoles.Count == 1 && updatedRoles[0] == viewModel.SelectedRole.Name)
                {
                    _logger.LogInformation("Role update successful for user {UserId}", user.Id);
                    viewModel.SavedRoleName = viewModel.SelectedRole.Name;
                    ShowSuccess("Role updated successfully");
                    await LoadData();
                }
                else
                {
                    _logger.LogWarning("Role update verification failed for user {UserId}. " +
                        "Expected: {ExpectedRole}, Actual: {ActualRoles}",
                        user.Id, viewModel.SelectedRole.Name, string.Join(", ", updatedRoles));
                    ShowUsersError("The role change could not be verified.");
                }
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine(ex);
                await _dialogService.ShowErrorAsync(OwnerWindow, "Could not update role", "The role could not be updated.");
            }
        }

        private async void DeleteUser_Click(object sender, RoutedEventArgs e)
        {
            if (!await EnsureAdminAsync("Delete user"))
                return;

            if (((FrameworkElement)sender).DataContext is not UserViewModel viewModel)
                return;

            try
            {
                var user = await _userManager.FindByIdAsync(viewModel.User.Id);
                if (user == null)
                {
                    await _dialogService.ShowErrorAsync(OwnerWindow, "Delete user", "That user could not be found.");
                    return;
                }

                if (IsSignedInUser(user))
                {
                    await _dialogService.ShowErrorAsync(
                        OwnerWindow,
                        "Delete user",
                        "You cannot delete the account you are signed in with.");
                    return;
                }

                var roles = await _userManager.GetRolesAsync(user);
                if (roles.Any(role => string.Equals(role, "Admin", StringComparison.OrdinalIgnoreCase)))
                {
                    var admins = await _userManager.GetUsersInRoleAsync("Admin");
                    if (admins.Count <= 1)
                    {
                        await _dialogService.ShowErrorAsync(
                            OwnerWindow,
                            "Delete user",
                            "This is the last administrator. Assign another administrator before deleting this account.");
                        return;
                    }
                }

                var confirmed = await _dialogService.ConfirmAsync(
                    OwnerWindow,
                    "Delete user",
                    "Delete this user? This cannot be undone.",
                    confirmText: "Delete",
                    destructive: true);
                if (!confirmed)
                    return;

                var result = await _userManager.DeleteAsync(user);
                if (result.Succeeded)
                {
                    ShowSuccess("User deleted successfully");
                    await LoadData();
                }
                else
                {
                    ShowUsersError(FormatIdentityErrors(result.Errors));
                }
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine(ex);
                await _dialogService.ShowErrorAsync(OwnerWindow, "Could not delete user", "The user could not be deleted.");
            }
        }

        private void TogglePasswordVisibility_Checked(object sender, RoutedEventArgs e)
        {
            passwordTextBox.Text = passwordBox.Password;
            passwordBox.Visibility = Visibility.Collapsed;
            passwordTextBox.Visibility = Visibility.Visible;
            if (togglePasswordVisibility.Content is PackIcon openIcon)
                openIcon.Kind = PackIconKind.Eye;
            AutomationProperties.SetName(togglePasswordVisibility, "Hide password");
            togglePasswordVisibility.ToolTip = "Hide password";
            passwordTextBox.Focus();
        }

        private void TogglePasswordVisibility_Unchecked(object sender, RoutedEventArgs e)
        {
            passwordBox.Password = passwordTextBox.Text;
            passwordTextBox.Visibility = Visibility.Collapsed;
            passwordBox.Visibility = Visibility.Visible;
            if (togglePasswordVisibility.Content is PackIcon closedIcon)
                closedIcon.Kind = PackIconKind.EyeOff;
            AutomationProperties.SetName(togglePasswordVisibility, "Show password");
            togglePasswordVisibility.ToolTip = "Show password";
            passwordBox.Focus();
        }

        private void PasswordBox_KeyDown(object sender, KeyEventArgs e)
        {
            if (passwordTextBox.Visibility == Visibility.Visible)
                passwordTextBox.Text = passwordBox.Password;
        }

        private void PasswordTextBox_KeyDown(object sender, KeyEventArgs e)
        {
            if (passwordBox.Visibility == Visibility.Visible)
                passwordBox.Password = passwordTextBox.Text;
        }

        private void AddField_TextChanged(object sender, TextChangedEventArgs e) => ClearAddError();

        private void PasswordBox_PasswordChanged(object sender, RoutedEventArgs e) => ClearAddError();

        private void ClearForm()
        {
            _selectedMember = null;
            membersListBox.SelectedItem = null;
            membersListBox.Visibility = Visibility.Collapsed;
            noMembersMatchText.Visibility = Visibility.Collapsed;
            selectedMemberChip.Content = null;
            selectedMemberChip.Visibility = Visibility.Collapsed;
            userFormPanel.Visibility = Visibility.Collapsed;
            passwordBox.Password = string.Empty;
            passwordTextBox.Text = string.Empty;
            if (togglePasswordVisibility.IsChecked == true)
                togglePasswordVisibility.IsChecked = false;
            searchTextBox.Text = string.Empty;
            roleComboBox.Text = string.Empty;
            emailTextBox.Clear();
            emailTextBox.IsEnabled = true;
            ClearAddError();
        }

        private bool IsSignedInUser(User user)
        {
            var signedInEmail = _currentUserService.GetUserEmail();
            if (string.IsNullOrWhiteSpace(signedInEmail))
                return false;

            return EmailEquals(user.Email, signedInEmail) || EmailEquals(user.UserName, signedInEmail);
        }

        private static bool EmailEquals(string? candidate, string signedInEmail) =>
            !string.IsNullOrWhiteSpace(candidate) &&
            string.Equals(candidate.Trim(), signedInEmail.Trim(), StringComparison.OrdinalIgnoreCase);

        private static string FormatIdentityErrors(IEnumerable<IdentityError> errors)
        {
            var text = string.Join(" ", errors
                .Select(error => error.Description)
                .Where(description => !string.IsNullOrWhiteSpace(description)));
            return string.IsNullOrWhiteSpace(text) ? "The change could not be saved." : text;
        }

        private void ShowAddError(string message)
        {
            addErrorText.Text = message;
            addErrorBanner.Visibility = Visibility.Visible;
            successBanner.Visibility = Visibility.Collapsed;
            successText.Text = string.Empty;
        }

        private void ClearAddError()
        {
            if (addErrorBanner.Visibility != Visibility.Visible)
                return;

            addErrorBanner.Visibility = Visibility.Collapsed;
            addErrorText.Text = string.Empty;
        }

        private void ShowUsersError(string message)
        {
            usersErrorText.Text = message;
            usersErrorBanner.Visibility = Visibility.Visible;
            successBanner.Visibility = Visibility.Collapsed;
            successText.Text = string.Empty;
        }

        private void ShowSuccess(string message)
        {
            successText.Text = message;
            successBanner.Visibility = Visibility.Visible;
            ClearAddError();
            usersErrorBanner.Visibility = Visibility.Collapsed;
            usersErrorText.Text = string.Empty;
        }

        public class UserViewModel : INotifyPropertyChanged
        {
            private User _user = null!;
            private IdentityRole _selectedRole = null!;
            private string? _savedRoleName;
            private bool _isRoleDirty;

            public User User
            {
                get => _user;
                set
                {
                    _user = value;
                    OnPropertyChanged(nameof(User));
                }
            }

            public List<IdentityRole> Roles { get; set; } = [];

            public string? SavedRoleName
            {
                get => _savedRoleName;
                set
                {
                    _savedRoleName = value;
                    OnPropertyChanged(nameof(SavedRoleName));
                    UpdateRoleDirty();
                }
            }

            public IdentityRole SelectedRole
            {
                get => _selectedRole;
                set
                {
                    _selectedRole = value;
                    OnPropertyChanged(nameof(SelectedRole));
                    UpdateRoleDirty();
                }
            }

            public bool IsRoleDirty => _isRoleDirty;

            public event PropertyChangedEventHandler? PropertyChanged;

            protected virtual void OnPropertyChanged(string propertyName)
            {
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
            }

            private void UpdateRoleDirty()
            {
                _isRoleDirty = !string.Equals(_selectedRole?.Name, _savedRoleName, StringComparison.Ordinal);
                OnPropertyChanged(nameof(IsRoleDirty));
            }
        }

        private void UsersManagement_Unloaded(object sender, RoutedEventArgs e)
        {
            _searchTimer.Stop();
            _searchTimer.Tick -= SearchTimer_Tick;
            _searchCts?.Cancel();
            _searchCts?.Dispose();
            _searchCts = null;
        }
    }
}
