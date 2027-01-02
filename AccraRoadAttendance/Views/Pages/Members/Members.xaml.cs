using AccraRoadAttendance.Data;
using AccraRoadAttendance.Models;
using AccraRoadAttendance.Services;
using Microsoft.EntityFrameworkCore;
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;

namespace AccraRoadAttendance.Views.Pages.Members
{
    public partial class Members : UserControl, INotifyPropertyChanged, IParameterReceiver
    {
        private readonly AttendanceDbContext _context;
        private readonly INavigationService _navigationService;
        private readonly IDialogService _dialogService;
        private readonly CurrentUserService _currentUserService;
        private List<Member> allMembers = [];
        private List<Member> displayedMembers = [];
        private List<Member> sourceMembers = [];
        private int pageSize = 12;
        private string _searchQuery = string.Empty;
        private string _statusFilter = "Active";
        private bool _loadFailed;
        private readonly Button _emptyAddButton;
        private readonly Button _emptyClearButton;

        public Members(
            AttendanceDbContext context,
            INavigationService navigationService,
            IDialogService dialogService,
            CurrentUserService currentUserService)
        {
            InitializeComponent();
            _context = context;
            _navigationService = navigationService;
            _dialogService = dialogService;
            _currentUserService = currentUserService ?? throw new ArgumentNullException(nameof(currentUserService));
            DataContext = this;
            IsPaginationVisible = false;
            //LoadMembers();

            // Subscribe to DataGrid events
            membersDataGrid.Loaded += DataGrid_Loaded;
            membersDataGrid.SizeChanged += DataGrid_SizeChanged;

            _emptyAddButton = new Button
            {
                Content = "Add member",
                Style = (Style)FindResource("PrimaryButton")
            };
            _emptyAddButton.Click += AddMember_Click;
            _emptyClearButton = new Button
            {
                Content = "Clear filters",
                Margin = new Thickness(8, 0, 0, 0),
                Style = (Style)FindResource("SecondaryButton"),
                Visibility = Visibility.Collapsed
            };
            _emptyClearButton.Click += ClearFilters_Click;
            var emptyActions = new StackPanel { Orientation = Orientation.Horizontal };
            emptyActions.Children.Add(_emptyAddButton);
            emptyActions.Children.Add(_emptyClearButton);
            MembersEmptyState.ActionContent = emptyActions;

            this.Loaded += Members_Loaded;
        }
        

        public event PropertyChangedEventHandler? PropertyChanged;

        protected virtual void OnPropertyChanged(string propertyName)
        {
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
        }

        private bool _isPaginationVisible;
        public bool IsPaginationVisible
        {
            get => _isPaginationVisible;
            set
            {
                _isPaginationVisible = value;
                OnPropertyChanged(nameof(IsPaginationVisible));
            }
        }

        private List<int> _pageNumbers = [];
        public List<int> PageNumbers
        {
            get => _pageNumbers;
            set
            {
                _pageNumbers = value;
                OnPropertyChanged(nameof(PageNumbers));
            }
        }

        private int _lastPageNumber;
        public int LastPageNumber
        {
            get => _lastPageNumber;
            set
            {
                _lastPageNumber = value;
                OnPropertyChanged(nameof(LastPageNumber));
            }
        }

        private int _currentPage = 1;
        public int CurrentPage
        {
             get => _currentPage;
            set
               {
        _currentPage = value;
        OnPropertyChanged(nameof(CurrentPage));
            }
        }

        // Helper method to find the ScrollViewer in the DataGrid
        private ScrollViewer? GetScrollViewer(DependencyObject depObj)
        {
            if (depObj is ScrollViewer scrollViewer)
                return scrollViewer;

            for (int i = 0; i < VisualTreeHelper.GetChildrenCount(depObj); i++)
            {
                var child = VisualTreeHelper.GetChild(depObj, i);
                var result = GetScrollViewer(child);
                if (result != null)
                    return result;
            }
            return null;
        }

        // Calculate the pageSize based on DataGrid's available space
        private void CalculatePageSize()
        {
            var scrollViewer = GetScrollViewer(membersDataGrid);
            if (scrollViewer != null)
            {
                double viewportHeight = scrollViewer.ActualHeight;
                double rowHeight = 0;

                if (membersDataGrid.Items.Count > 0)
                {
                    var firstItem = membersDataGrid.Items[0];
                    var row = (DataGridRow)membersDataGrid.ItemContainerGenerator.ContainerFromItem(firstItem);
                    if (row != null)
                    {
                        rowHeight = row.ActualHeight;
                    }
                }

                if (rowHeight == 0)
                {
                    rowHeight = 30; // Default row height
                }

                if (viewportHeight > 0 && rowHeight > 0)
                {
                    int newPageSize = (int)(viewportHeight / rowHeight);
                    pageSize = Math.Max(1, newPageSize);
                }
            }
        }

        // Adjust CurrentPage to stay valid after pageSize changes
        private void AdjustCurrentPage()
        {
            if (allMembers == null) return;

            int totalPages = (int)Math.Ceiling((double)allMembers.Count / pageSize);
            if (totalPages == 0)
            {
                CurrentPage = 1; // No pages available
            }
            else
            {
                CurrentPage = Math.Max(1, Math.Min(CurrentPage, totalPages)); // Keep within bounds
            }
        }

        private void DataGrid_Loaded(object sender, RoutedEventArgs e)
        {
            CalculatePageSize();
            if (allMembers != null)
            {
                AdjustCurrentPage();
                RefreshDataGrid();
                UpdatePagination();
            }
        }

        private void DataGrid_SizeChanged(object sender, SizeChangedEventArgs e)
        {
            CalculatePageSize();
            if (allMembers != null)
            {
                AdjustCurrentPage();
                RefreshDataGrid();
                UpdatePagination();
            }
        }

        private async void Members_Loaded(object sender, RoutedEventArgs e)
        {
            await LoadMembersAsync();
            await LoadImportIssuesBadgeAsync();
            RefreshDataGrid(); // Set initial ItemsSource to trigger rendering

            // Schedule pagination calculation after UI rendering
            _ = Dispatcher.InvokeAsync(() =>
            {
                CalculatePageSize();    // Calculate page size based on rendered dimensions
                AdjustCurrentPage();    // Adjust the current page if necessary
                RefreshDataGrid();      // Refresh the DataGrid with the correct page
                UpdatePagination();     // Update pagination controls
            }, DispatcherPriority.Render);
        }

        private async Task LoadMembersAsync()
        {
            try
            {
                _loadFailed = false;
                sourceMembers = await _context.Members.ToListAsync();
                ApplyMemberFilters();
                CurrentPage = 1;
            }
            catch (Exception ex)
            {
                _loadFailed = true;
                sourceMembers = [];
                allMembers = [];
                System.Diagnostics.Debug.WriteLine($"Member directory load failed: {ex}");
            }
        }

        private async Task LoadImportIssuesBadgeAsync()
        {
            try
            {
                var pendingCount = await MemberImportStagingService.CountPendingAsync(_context);
                ImportIssuesButton.Visibility = pendingCount > 0 ? Visibility.Visible : Visibility.Collapsed;
                ImportIssuesButtonText.Text = pendingCount == 1 ? "1 import issue" : $"{pendingCount:N0} import issues";
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"Import issues count failed: {ex}");
                ImportIssuesButton.Visibility = Visibility.Collapsed;
            }
        }

        private Window? OwnerWindow => Window.GetWindow(this);

        private void UpdateDirectoryChrome()
        {
            LoadErrorBanner.Visibility = _loadFailed ? Visibility.Visible : Visibility.Collapsed;
            var count = allMembers?.Count ?? 0;
            var noun = count == 1 ? "member" : "members";
            DirectorySubtitleText.Text = _loadFailed
                ? "The directory could not be loaded."
                : _statusFilter switch
                {
                    "Inactive" => $"{count:N0} inactive {noun}",
                    "All" => $"{count:N0} {noun}",
                    _ => $"{count:N0} active {noun}"
                };

            var hasRows = displayedMembers.Count > 0;
            membersDataGrid.Visibility = hasRows ? Visibility.Visible : Visibility.Collapsed;
            MembersEmptyState.Visibility = hasRows || _loadFailed ? Visibility.Collapsed : Visibility.Visible;
            if (!hasRows && !_loadFailed)
            {
                var filtered = !string.IsNullOrWhiteSpace(_searchQuery) || _statusFilter != "Active" || sourceMembers.Count > 0;
                var directoryEmpty = sourceMembers.Count == 0;
                if (directoryEmpty)
                {
                    MembersEmptyState.Kind = MaterialDesignThemes.Wpf.PackIconKind.AccountGroupOutline;
                    MembersEmptyState.Title = "No members yet";
                    MembersEmptyState.Message = "Add the first member to start the directory.";
                    _emptyAddButton.Visibility = Visibility.Visible;
                    _emptyClearButton.Visibility = Visibility.Collapsed;
                }
                else
                {
                    MembersEmptyState.Kind = MaterialDesignThemes.Wpf.PackIconKind.MagnifyClose;
                    MembersEmptyState.Title = "No members match your search";
                    MembersEmptyState.Message = "Try a different name, phone, email, or zone, or clear the filters.";
                    _emptyAddButton.Visibility = Visibility.Collapsed;
                    _emptyClearButton.Visibility = filtered ? Visibility.Visible : Visibility.Collapsed;
                }
            }
        }

        private void RefreshDataGrid()
        {
            if (allMembers == null) return;

            displayedMembers = allMembers
                .Skip((CurrentPage - 1) * pageSize)
                .Take(pageSize)
                .ToList();

            membersDataGrid.ItemsSource = displayedMembers;
            UpdateDirectoryChrome();
        }

        private void UpdatePagination()
        {
            if (allMembers == null) return;
            int totalPages = (int)Math.Ceiling((double)allMembers.Count / pageSize);
            IsPaginationVisible = totalPages > 1;
            PaginationBorder.Visibility = IsPaginationVisible ? Visibility.Visible : Visibility.Collapsed;
            if (allMembers.Count == 0)
                RangeTextBlock.Text = "Showing 0 members";
            else
            {
                var start = (CurrentPage - 1) * pageSize + 1;
                var end = Math.Min(CurrentPage * pageSize, allMembers.Count);
                RangeTextBlock.Text = $"Showing {start:N0}–{end:N0} of {allMembers.Count:N0}";
            }

            if (IsPaginationVisible)
            {
                int maxPagesToShow = 4;
                int startPage = 1;
                int endPage;

                if (totalPages > maxPagesToShow)
                {
                    // Logic to determine visible pages when there are many pages
                    if (CurrentPage <= maxPagesToShow / 2)
                    {
                        startPage = 1;
                        endPage = maxPagesToShow;
                    }
                    else if (CurrentPage > totalPages - maxPagesToShow / 2)
                    {
                        startPage = totalPages - maxPagesToShow + 1;
                        endPage = totalPages;
                    }
                    else
                    {
                        startPage = CurrentPage - maxPagesToShow / 2;
                        endPage = CurrentPage + maxPagesToShow / 2 - 1;
                    }

                    // Ensure endPage doesn't overlap with the last page button
                    if (endPage >= totalPages)
                    {
                        endPage = totalPages - 1;
                    }
                }
                else
                {
                    // Show pages 1 to (totalPages - 1) to avoid duplication with the last page button
                    endPage = totalPages - 1;
                }

                List<int> pages = new List<int>();

                // Add visible page numbers
                for (int i = startPage; i <= endPage; i++)
                {
                    pages.Add(i);
                }

                // Add ellipsis if there's a gap between the visible pages and the last page
                if (endPage < totalPages - 1)
                {
                    pages.Add(-1); // -1 represents the ellipsis
                }

                PageNumbers = pages;
                LastPageNumber = totalPages; // Last page is handled by the dedicated button
            }
        }



        private void AddMember_Click(object sender, RoutedEventArgs e)
        {
            _navigationService.NavigateTo<AddMembers>();
        }

        private async void ImportMembers_Click(object sender, RoutedEventArgs e)
        {
            var window = new ImportMembersWindow(_context, _dialogService)
            {
                Owner = Window.GetWindow(this)
            };

            if (window.ShowDialog() != true)
                return;

            await LoadMembersAsync();
            await LoadImportIssuesBadgeAsync();
            AdjustCurrentPage();
            RefreshDataGrid();
            UpdatePagination();
            var resultParts = new List<string>();
            if (window.ImportedCount > 0)
                resultParts.Add($"{window.ImportedCount:N0} member(s) imported.");
            if (window.StagedCount > 0)
                resultParts.Add($"{window.StagedCount:N0} new issue(s) saved to import issues.");
            if (window.UpdatedIssueCount > 0)
                resultParts.Add($"{window.UpdatedIssueCount:N0} existing import issue(s) updated.");
            if (window.ResolvedIssueCount > 0)
                resultParts.Add($"{window.ResolvedIssueCount:N0} existing import issue(s) resolved.");
            if (window.SkippedExistingCount > 0)
                resultParts.Add($"{window.SkippedExistingCount:N0} row(s) already saved as members skipped.");
            DirectorySubtitleText.Text = resultParts.Count > 0
                ? string.Join(" ", resultParts)
                : "Nothing new to import.";
        }

        private void ImportIssues_Click(object sender, RoutedEventArgs e)
        {
            _navigationService.NavigateTo<ImportIssues>();
        }

        private static Member? MemberFromSender(object sender) => sender switch
        {
            FrameworkElement element => element.Tag as Member ?? (element as Button)?.CommandParameter as Member,
            _ => null
        };

        private void EditMember_Click(object sender, RoutedEventArgs e)
        {
            var member = MemberFromSender(sender);
            if (member != null)
                _navigationService.NavigateTo<EditMembers>(member);
        }

        private void MemberDetails_Click(object sender, RoutedEventArgs e)
        {
            var member = MemberFromSender(sender);
            if (member != null)
                _navigationService.NavigateTo<MemberDetails>(member);
        }

        private void ShowMemberActions_Click(object sender, RoutedEventArgs e)
        {
            if (sender is not Button button || button.Tag is not Member member)
                return;

            var menu = CreateMemberActionsMenu(member);
            menu.PlacementTarget = button;
            button.ContextMenu = menu;
            menu.IsOpen = true;
        }

        internal ContextMenu CreateMemberActionsMenu(Member member)
        {
            var menu = new ContextMenu();
            menu.Items.Add(ActionItem("View details", member, MemberDetails_Click));
            menu.Items.Add(ActionItem(member.IsActive ? "Deactivate" : "Activate", member, ToggleMemberActive_Click));
            if (_currentUserService.IsInRole("Admin"))
            {
                var delete = ActionItem("Delete", member, DeleteMember_Click);
                delete.SetResourceReference(ForegroundProperty, "DangerBrush");
                menu.Items.Add(delete);
            }
            return menu;
        }

        private static MenuItem ActionItem(string header, Member member, RoutedEventHandler handler)
        {
            var item = new MenuItem { Header = header, Tag = member };
            item.Click += handler;
            return item;
        }

        private void ClearFilters_Click(object sender, RoutedEventArgs e)
        {
            _searchQuery = string.Empty;
            SearchTextBox.Text = string.Empty;
            _statusFilter = "Active";
            StatusFilterComboBox.SelectedIndex = 0;
            ApplyMemberFilters();
            CurrentPage = 1;
            AdjustCurrentPage();
            RefreshDataGrid();
            UpdatePagination();
        }

        private async void RetryLoad_Click(object sender, RoutedEventArgs e)
        {
            await LoadMembersAsync();
            AdjustCurrentPage();
            RefreshDataGrid();
            UpdatePagination();
        }


        private async void DeleteMember_Click(object sender, RoutedEventArgs e)
        {
            var member = MemberFromSender(sender);
            if (member == null)
                return;

            await DeleteMemberAsync(member);
        }

        internal async Task DeleteMemberAsync(Member member)
        {
            ArgumentNullException.ThrowIfNull(member);

            if (!_currentUserService.IsInRole("Admin"))
            {
                await _dialogService.ShowErrorAsync(
                    OwnerWindow,
                    "Access denied",
                    "You do not have permission to delete members.");
                return;
            }

            bool hasAttendance;
            try
            {
                hasAttendance = await _context.Attendances.AnyAsync(a => a.MemberId == member.Id);
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine(ex);
                await _dialogService.ShowErrorAsync(OwnerWindow, "Could not delete", "The member's attendance history could not be checked.");
                return;
            }

            if (hasAttendance)
            {
                var deactivate = await _dialogService.ConfirmAsync(
                    OwnerWindow,
                    "Member has attendance history",
                    $"{member.FullName} has attendance history and cannot be deleted without losing it. Deactivate this member instead? Their attendance history will be preserved.",
                    confirmText: "Deactivate",
                    cancelText: "Cancel");
                if (!deactivate)
                    return;

                var previousActive = member.IsActive;
                var previousModified = member.LastModified;
                var previousSync = member.SyncStatus;
                try
                {
                    member.IsActive = false;
                    member.LastModified = DateTime.UtcNow;
                    member.SyncStatus = false;
                    await _context.SaveChangesAsync();
                    await LoadMembersAsync();
                    AdjustCurrentPage();
                    RefreshDataGrid();
                    UpdatePagination();
                    DirectorySubtitleText.Text = $"{member.FullName} was deactivated. Attendance history is preserved.";
                }
                catch (Exception ex)
                {
                    member.IsActive = previousActive;
                    member.LastModified = previousModified;
                    member.SyncStatus = previousSync;
                    System.Diagnostics.Debug.WriteLine(ex);
                    await _dialogService.ShowErrorAsync(OwnerWindow, "Could not deactivate", "The member could not be deactivated.");
                }
                return;
            }

            var confirmed = await _dialogService.ConfirmAsync(
                OwnerWindow,
                "Delete member",
                $"Delete {member.FirstName} {member.LastName}? This cannot be undone.",
                confirmText: "Delete",
                cancelText: "Cancel",
                destructive: true);
            if (confirmed)
            {
                try
                {
                    _context.Members.Remove(member);
                    await _context.SaveChangesAsync();
                    await LoadMembersAsync();
                    AdjustCurrentPage();
                    RefreshDataGrid();
                    UpdatePagination();
                }
                catch (Exception ex)
                {
                    System.Diagnostics.Debug.WriteLine(ex);
                    await _dialogService.ShowErrorAsync(OwnerWindow, "Could not delete", "The member could not be deleted.");
                }
            }
        }

        private void SearchMembers_TextChanged(object sender, TextChangedEventArgs e)
        {
            _searchQuery = (sender as TextBox)?.Text?.Trim() ?? string.Empty;
            ApplyMemberFilters();
            CurrentPage = 1;
            AdjustCurrentPage();
            RefreshDataGrid();
            UpdatePagination();
        }

        private void StatusFilterComboBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (!IsLoaded)
                return;

            _statusFilter = (StatusFilterComboBox.SelectedItem as ComboBoxItem)?.Content?.ToString() ?? "Active";
            ApplyMemberFilters();
            CurrentPage = 1;
            AdjustCurrentPage();
            RefreshDataGrid();
            UpdatePagination();
        }

        private void ApplyMemberFilters()
        {
            IEnumerable<Member> query = sourceMembers;

            query = _statusFilter switch
            {
                "Inactive" => query.Where(m => !m.IsActive),
                "All" => query,
                _ => query.Where(m => m.IsActive)
            };

            if (!string.IsNullOrWhiteSpace(_searchQuery))
            {
                query = query.Where(m => MemberMatchesSearch(m, _searchQuery));
            }

            allMembers = query.ToList();
        }

        private static bool MemberMatchesSearch(Member member, string search)
        {
            var zoneName = member.zone?.GetDisplayName() ?? string.Empty;
            return Contains(member.FirstName, search) ||
                   Contains(member.LastName, search) ||
                   Contains(member.OtherNames, search) ||
                   Contains(member.FullName, search) ||
                   Contains(member.PhoneNumber, search) ||
                   Contains(member.Email, search) ||
                   Contains(zoneName, search) ||
                   Contains(member.zone?.ToString(), search);
        }

        private static bool Contains(string? value, string search) =>
            !string.IsNullOrWhiteSpace(value) &&
            value.Contains(search, StringComparison.OrdinalIgnoreCase);

        private async void ToggleMemberActive_Click(object sender, RoutedEventArgs e)
        {
            var member = MemberFromSender(sender);
            if (member == null)
                return;

            var action = member.IsActive ? "Deactivate" : "Activate";
            var confirmed = await _dialogService.ConfirmAsync(
                OwnerWindow,
                $"{action} member",
                $"{action} {member.FullName}?",
                confirmText: action,
                cancelText: "Cancel",
                destructive: member.IsActive);
            if (!confirmed)
                return;

            var previousActive = member.IsActive;
            var previousModified = member.LastModified;
            var previousSync = member.SyncStatus;
            try
            {
                member.IsActive = !previousActive;
                member.LastModified = DateTime.UtcNow;
                member.SyncStatus = false;
                await _context.SaveChangesAsync();
                ApplyMemberFilters();
                AdjustCurrentPage();
                RefreshDataGrid();
                UpdatePagination();
            }
            catch (Exception ex)
            {
                member.IsActive = previousActive;
                member.LastModified = previousModified;
                member.SyncStatus = previousSync;
                System.Diagnostics.Debug.WriteLine(ex);
                await _dialogService.ShowErrorAsync(OwnerWindow, "Could not update status", "The member's status could not be changed.");
            }
        }

        private void PreviousPage_Click(object sender, RoutedEventArgs e)
        {
            if (CurrentPage > 1)
            {
                CurrentPage--;
                RefreshDataGrid();
                UpdatePagination();
            }
        }

        private void NextPage_Click(object sender, RoutedEventArgs e)
        {
            int totalPages = (int)Math.Ceiling((double)allMembers.Count / pageSize);
            if (CurrentPage < totalPages)
            {
                CurrentPage++;
                RefreshDataGrid();
                UpdatePagination();
            }
        }

        private void PageNumberButton_Click(object sender, RoutedEventArgs e)
        {
            if (sender is Button btn && int.TryParse(btn.Content.ToString(), out int pageNumber))
            {
                if (pageNumber != -1) // -1 represents the ellipsis, not clickable
                {
                    CurrentPage = pageNumber;
                    RefreshDataGrid();
                    UpdatePagination();
                }
            }
        }

        public void ReceiveParameter(object parameter)
        {
            throw new NotImplementedException();
        }
    }
}