using AccraRoadAttendance.Data;
using AccraRoadAttendance.Models;
using AccraRoadAttendance.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Win32;
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.ComponentModel.DataAnnotations;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using static AccraRoadAttendance.Models.Member;
using static System.Runtime.InteropServices.JavaScript.JSType;

namespace AccraRoadAttendance.Views.Pages.Members
{
    public partial class EditMembers : UserControl, INotifyPropertyChanged, INotifyDataErrorInfo, IParameterReceiver
    {
        private Member _currentMember = null!;
        private readonly AttendanceDbContext _context;
        private readonly INavigationService _navigationService;
        private readonly Dictionary<string, List<string>> _errors = new();
        private bool _pictureChanged = false;
        private readonly ILogger<EditMembers> _logger;
        private readonly IDialogService _dialogService;

        public EditMembers(AttendanceDbContext context, INavigationService navigationService, ILogger<EditMembers> logger, IDialogService dialogService)
        {
            InitializeComponent();
            _context = context;
            _navigationService = navigationService;
            _dialogService = dialogService;
            DataContext = this;
            _logger = logger ?? throw new ArgumentNullException(nameof(logger));
            InitializeComboBoxes();
            InitializeVisibility();
        }

        #region Initialization Methods

        private void InitializeComboBoxes()
        {
            // Initialize Gender ComboBox
            var genderItems = Enum.GetValues(typeof(Gender))
                .Cast<Gender>()
                .Select(g => new
                {
                    Value = g,
                    DisplayName = GetEnumDisplayName(g)
                }).ToList();
            GenderComboBox.ItemsSource = genderItems;
            GenderComboBox.DisplayMemberPath = "DisplayName";
            GenderComboBox.SelectedValuePath = "Value";

            // Initialize MaritalStatus ComboBox
            var maritalStatusItems = Enum.GetValues(typeof(MaritalStatus))
                .Cast<MaritalStatus>()
                .Select(s => new
                {
                    Value = s,
                    DisplayName = GetEnumDisplayName(s)
                }).ToList();
            MaritalStatusComboBox.ItemsSource = maritalStatusItems;
            MaritalStatusComboBox.DisplayMemberPath = "DisplayName";
            MaritalStatusComboBox.SelectedValuePath = "Value";

            // Initialize OccupationType ComboBox
            var occupationTypeItems = Enum.GetValues(typeof(OccupationType))
                .Cast<OccupationType>()
                .Select(ot => new
                {
                    Value = ot,
                    DisplayName = GetEnumDisplayName(ot)
                }).ToList();
            OccupationTypeComboBox.ItemsSource = occupationTypeItems;
            OccupationTypeComboBox.DisplayMemberPath = "DisplayName";
            OccupationTypeComboBox.SelectedValuePath = "Value";

            // Initialize Education ComboBox
            var educationItems = Enum.GetValues(typeof(EducationalLevel))
                .Cast<EducationalLevel>()
                .Select(el => new
                {
                    Value = el,
                    DisplayName = GetEnumDisplayName(el)
                }).ToList();
            EducationComboBox.ItemsSource = educationItems;
            EducationComboBox.DisplayMemberPath = "DisplayName";
            EducationComboBox.SelectedValuePath = "Value";

            // Initialize Zone ComboBox
            var zoneItems = Enum.GetValues(typeof(Member.Zone))
                .Cast<Member.Zone>()
                .Select(g => new
                {
                    Value = (Member.Zone?)g,
                    DisplayName = GetEnumDisplayName(g)
                }).ToList();

            zoneItems.Insert(0, new { Value = (Member.Zone?)null, DisplayName = "-- Select Zone --" });
            ZoneComboBox.ItemsSource = zoneItems;
            ZoneComboBox.DisplayMemberPath = "DisplayName";
            ZoneComboBox.SelectedValuePath = "Value";
        }


        private void InitializeVisibility()
        {
            BaptismDatePicker.Visibility = Visibility.Collapsed;
            BaptismPlaceTextBox.Visibility = Visibility.Collapsed;
            FamilyMemberNameTextBox.Visibility = Visibility.Collapsed;
            FamilyMemberContactTextBox.Visibility = Visibility.Collapsed;
        }

        #endregion

        #region IParameterReceiver Implementation

        public void ReceiveParameter(object parameter)
        {
            if (parameter is Member member)
            {
                LoadMember(member);
            }
        }

        public void LoadMember(Member member)
        {
            _currentMember = member ?? throw new ArgumentNullException(nameof(member));
            FirstName = member.FirstName;
            LastName = member.LastName;
            OtherNames = member.OtherNames ?? string.Empty;
            Gender = member.Sex;
            PhoneNumber = member.PhoneNumber ?? string.Empty;
            Email = member.Email ?? string.Empty;
            DateOfBirth = member.DateOfBirth;
            Nationality = member.Nationality ?? string.Empty;
            maritalStatus = member.maritalStatus;
            occupationType = member.occupationType;
            OccupationDescription = member.OccupationDescription;
            Address = member.Address ?? string.Empty;
            Location = member.Location ?? string.Empty;
            MotherName = member.MotherName;
            MotherContact = member.MotherContact;
            FatherName = member.FatherName;
            FatherContact = member.FatherContact;
            NextOfKinName = member.NextOfKinName ?? string.Empty;
            NextOfKinContact = member.NextOfKinContact ?? string.Empty;
            Hometown = member.Hometown ?? string.Empty;
            Skills = member.Skills ?? string.Empty;
            educationalLevel = member.educationalLevel;
            IsBaptized = member.IsBaptized;
            BaptismDate = member.BaptismDate;
            PlaceOfBaptism = member.PlaceOfBaptism;
            HasFamilyMemberInChurch = member.HasFamilyMemberInChurch;
            FamilyMemberName = member.FamilyMemberName ?? string.Empty;
            FamilyMemberContact = member.FamilyMemberContact ?? string.Empty;
            SelectedPicturePath = member.PicturePath ?? string.Empty;
            SpouseName = member.SpouseName ?? string.Empty;
            SpouseContact = member.SpouseContact ?? string.Empty;
            PreviousCongregation = member.PreviousCongregation ?? string.Empty;
            zone = member.zone;
            //ImagePreview.Source = string.IsNullOrEmpty(SelectedPicturePath) ? null : new BitmapImage(new Uri(SelectedPicturePath));
            if (!string.IsNullOrEmpty(SelectedPicturePath) && File.Exists(SelectedPicturePath))
            {
                ImagePreview.Source = new BitmapImage(new Uri(SelectedPicturePath));
            }
            else
            {
                ImagePreview.Source = null;
            }
            _pictureChanged = false;

            // Notify UI of all property changes
            OnPropertyChanged(string.Empty);
        }

        #endregion

        #region INotifyPropertyChanged Implementation

        public event PropertyChangedEventHandler? PropertyChanged;

        protected virtual void OnPropertyChanged(string propertyName)
        {
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
        }

        #endregion

        #region INotifyDataErrorInfo Implementation

        public bool HasErrors => _errors.Any();

        public event EventHandler<DataErrorsChangedEventArgs>? ErrorsChanged;

        public System.Collections.IEnumerable GetErrors(string? propertyName)
        {
            if (string.IsNullOrEmpty(propertyName))
                return _errors.SelectMany(e => e.Value);
            return _errors.GetValueOrDefault(propertyName, new List<string>());
        }

        private void UpdateErrors(string propertyName, List<string> errors)
        {
            if (errors.Any())
                _errors[propertyName] = errors;
            else
                _errors.Remove(propertyName);
            ErrorsChanged?.Invoke(this, new DataErrorsChangedEventArgs(propertyName));
            OnPropertyChanged(nameof(HasErrors));
        }

        #endregion

        #region Property Implementations with Validation

        private string _firstName = string.Empty;
        public string FirstName
        {
            get => _firstName;
            set
            {
                if (_firstName == value) return;
                _firstName = value;
                ValidateFirstName();
                OnPropertyChanged(nameof(FirstName));
            }
        }

        private string _lastName = string.Empty;
        public string LastName
        {
            get => _lastName;
            set
            {
                if (_lastName == value) return;
                _lastName = value;
                ValidateLastName();
                OnPropertyChanged(nameof(LastName));
            }
        }

        private string _otherNames = string.Empty;
        public string OtherNames
        {
            get => _otherNames;
            set
            {
                if (_otherNames == value) return;
                _otherNames = value;
                OnPropertyChanged(nameof(OtherNames));
            }
        }

        private Gender? _gender;
        public Gender? Gender
        {
            get => _gender;
            set
            {
                if (_gender == value) return;
                _gender = value;
                ValidateGender();
                OnPropertyChanged(nameof(Gender));
            }
        }

        private string _phoneNumber = string.Empty;
        public string PhoneNumber
        {
            get => _phoneNumber;
            set
            {
                if (_phoneNumber == value) return;
                _phoneNumber = value;
                ValidatePhoneNumber();
                OnPropertyChanged(nameof(PhoneNumber));
            }
        }

        private string _email = string.Empty;
        public string Email
        {
            get => _email;
            set
            {
                if (_email == value) return;
                _email = value;
                ValidateEmail();
                OnPropertyChanged(nameof(Email));
            }
        }

        private DateTime? _dateOfBirth;
        public DateTime? DateOfBirth
        {
            get => _dateOfBirth;
            set
            {
                if (_dateOfBirth == value) return;
                _dateOfBirth = value;
                ValidateDateOfBirth();
                OnPropertyChanged(nameof(DateOfBirth));
            }
        }

        private string _nationality = string.Empty;
        public string Nationality
        {
            get => _nationality;
            set
            {
                if (_nationality == value) return;
                _nationality = value;
                ValidateNationality();
                OnPropertyChanged(nameof(Nationality));
            }
        }

        private MaritalStatus? _maritalStatus;
        public MaritalStatus? maritalStatus
        {
            get => _maritalStatus;
            set
            {
                if (_maritalStatus == value) return;
                _maritalStatus = value;
                ValidateMaritalStatus();
                OnPropertyChanged(nameof(maritalStatus));
            }
        }

        private string _spouseName = string.Empty;
        public string SpouseName
        {
            get => _spouseName;
            set
            {
                if (_spouseName == value) return;
                _spouseName = value;
                ValidateMaritalStatus();
                OnPropertyChanged(nameof(SpouseName));
            }
        }

        private string _spouseContact = string.Empty;
        public string SpouseContact
        {
            get => _spouseContact;
            set
            {
                if (_spouseContact == value) return;
                _spouseContact = value;
                ValidateMaritalStatus();
                OnPropertyChanged(nameof(SpouseContact));
            }
        }

        private OccupationType? _occupationType;
        public OccupationType? occupationType
        {
            get => _occupationType;
            set
            {
                if (_occupationType == value) return;
                _occupationType = value;
                ValidateOccupation();
                OnPropertyChanged(nameof(occupationType));
            }
        }

        private string? _occupationDescription;
        public string? OccupationDescription
        {
            get => _occupationDescription;
            set
            {
                _occupationDescription = value;
                //ValidateOccupation();
                OnPropertyChanged(nameof(OccupationDescription));
            }
        }

        private string _address = string.Empty;
        public string Address
        {
            get => _address;
            set
            {
                if (_address == value) return;
                _address = value;
                ValidateAddress();
                OnPropertyChanged(nameof(Address));
            }
        }

        private string? _location = string.Empty;
        public string? Location
        {
            get => _location;
            set
            {
                if (_location == value) return;
                _location = value;
                //ValidateAddress();
                OnPropertyChanged(nameof(Location));
            }
        }

        private string? _motherName;
        public string? MotherName
        {
            get => _motherName;
            set
            {
                if (_motherName == value) return;
                _motherName = value;
                //ValidateNextOfKinName();
                OnPropertyChanged(nameof(MotherName));
            }
        }

        private string? _motherContact;
        public string? MotherContact
        {
            get => _motherContact;
            set
            {
                if (_motherContact == value) return;
                _motherContact = value;
                //ValidateNextOfKinName();
                OnPropertyChanged(nameof(MotherContact));
            }
        }

        private string? _fatherName;
        public string? FatherName
        {
            get => _fatherName;
            set
            {
                if (_fatherName == value) return;
                _fatherName = value;
                //ValidateNextOfKinName();
                OnPropertyChanged(nameof(FatherName));
            }
        }

        private string? _fatherContact;
        public string? FatherContact
        {
            get => _fatherContact;
            set
            {
                if (_fatherContact == value) return;
                _fatherContact = value;
                //ValidateNextOfKinName();
                OnPropertyChanged(nameof(FatherContact));
            }
        }

        // 20. Previous Congregation
        private string _previousCongregation = string.Empty;
        public string PreviousCongregation
        {
            get => _previousCongregation;
            set
            {
                if (_previousCongregation == value) return;
                _previousCongregation = value;
                OnPropertyChanged(nameof(PreviousCongregation));
            }
        }

        // 4. Zone (Enum)
        private Zone? _zone;
        public Zone? zone
        {
            get => _zone;
            set
            {
                _zone = value;

                OnPropertyChanged(nameof(zone));
            }
        }

        private string _nextOfKinName = string.Empty;
        public string NextOfKinName
        {
            get => _nextOfKinName;
            set
            {
                if (_nextOfKinName == value) return;
                _nextOfKinName = value;
                ValidateNextOfKinName();
                OnPropertyChanged(nameof(NextOfKinName));
            }
        }

        private string _nextOfKinContact = string.Empty;
        public string NextOfKinContact
        {
            get => _nextOfKinContact;
            set
            {
                if (_nextOfKinContact == value) return;
                _nextOfKinContact = value;
                ValidateNextOfKinContact();
                OnPropertyChanged(nameof(NextOfKinContact));
            }
        }

        private string _hometown = string.Empty;
        public string Hometown
        {
            get => _hometown;
            set
            {
                if (_hometown == value) return;
                _hometown = value;
                OnPropertyChanged(nameof(Hometown));
            }
        }

        private string _skills = string.Empty;
        public string Skills
        {
            get => _skills;
            set
            {
                if (_skills == value) return;
                _skills = value;
                OnPropertyChanged(nameof(Skills));
            }
        }

        private EducationalLevel? _educationalLevel;
        public EducationalLevel? educationalLevel
        {
            get => _educationalLevel;
            set
            {
                if (_educationalLevel == value) return;
                _educationalLevel = value;
                ValidateEducationLevel();
                OnPropertyChanged(nameof(educationalLevel));
            }
        }

        private bool _isBaptized;
        public bool IsBaptized
        {
            get => _isBaptized;
            set
            {
                if (_isBaptized == value) return;
                _isBaptized = value;
                ValidateBaptism();
                OnPropertyChanged(nameof(IsBaptized));
            }
        }

        private DateTime? _baptismDate;
        public DateTime? BaptismDate
        {
            get => _baptismDate;
            set
            {
                if (_baptismDate == value) return;
                _baptismDate = value;
                ValidateBaptism();
                OnPropertyChanged(nameof(BaptismDate));
            }
        }

        // 9. Place of Baptism (Textbox?)
        private string? _placeOfBaptism;
        public string? PlaceOfBaptism
        {
            get => _placeOfBaptism;
            set
            {
                if (_placeOfBaptism == value) return;
                _placeOfBaptism = value;
                ValidateBaptism();
                OnPropertyChanged(nameof(PlaceOfBaptism));
            }
        }

        private bool _hasFamilyMemberInChurch;
        public bool HasFamilyMemberInChurch
        {
            get => _hasFamilyMemberInChurch;
            set
            {
                if (_hasFamilyMemberInChurch == value) return;
                _hasFamilyMemberInChurch = value;
                ValidateFamilyMember();
                OnPropertyChanged(nameof(HasFamilyMemberInChurch));
            }
        }

        private string _familyMemberName = string.Empty;
        public string FamilyMemberName
        {
            get => _familyMemberName;
            set
            {
                if (_familyMemberName == value) return;
                _familyMemberName = value;
                ValidateFamilyMember();
                OnPropertyChanged(nameof(FamilyMemberName));
            }
        }

        private string _familyMemberContact = string.Empty;
        public string FamilyMemberContact
        {
            get => _familyMemberContact;
            set
            {
                if (_familyMemberContact == value) return;
                _familyMemberContact = value;
                ValidateFamilyMember();
                OnPropertyChanged(nameof(FamilyMemberContact));
            }
        }

        private string _selectedPicturePath = string.Empty;
        public string SelectedPicturePath
        {
            get => _selectedPicturePath;
            set
            {
                if (_selectedPicturePath == value) return;
                _selectedPicturePath = value;
                //ValidateProfilePicture();
                OnPropertyChanged(nameof(SelectedPicturePath));
                UpdatePhotoChrome();
            }
        }

        #endregion

        #region Validation Methods

        private void ValidateAll()
        {
            ValidateFirstName();
            ValidateLastName();
            ValidateGender();
            ValidatePhoneNumber();
            ValidateEmail();
            ValidateDateOfBirth();
            ValidateNationality();
            ValidateMaritalStatus();
            ValidateOccupation();
            ValidateAddress();
            ValidateNextOfKinName();
            ValidateNextOfKinContact();
            ValidateEducationLevel();
            ValidateBaptism();
            ValidateFamilyMember();
            //ValidateProfilePicture();
        }

        private void ValidateFirstName()
        {
            var errors = new List<string>();
            if (string.IsNullOrWhiteSpace(FirstName))
                errors.Add("First Name is required.");
            UpdateErrors(nameof(FirstName), errors);
        }

        private void ValidateLastName()
        {
            var errors = new List<string>();
            if (string.IsNullOrWhiteSpace(LastName))
                errors.Add("Last Name is required.");
            UpdateErrors(nameof(LastName), errors);
        }

        private void ValidateGender()
        {
            var errors = new List<string>();
            if (Gender == null)
                errors.Add("Gender is required.");
            UpdateErrors(nameof(Gender), errors);
        }

        private void ValidatePhoneNumber()
        {
            var errors = new List<string>();
            if (string.IsNullOrWhiteSpace(PhoneNumber))
                errors.Add("Phone Number is required.");
            else if (!Regex.IsMatch(PhoneNumber, @"^\d{10}$"))
                errors.Add("Phone Number must be 10 digits.");
            UpdateErrors(nameof(PhoneNumber), errors);
        }

        private void ValidateEmail()
        {
            var errors = new List<string>();
            if (!string.IsNullOrWhiteSpace(Email) && !Regex.IsMatch(Email, @"^[^@\s]+@[^@\s]+\.[^@\s]+$"))
                errors.Add("Invalid Email format.");
            UpdateErrors(nameof(Email), errors);
        }

        private void ValidateDateOfBirth()
        {
            var errors = new List<string>();
            if (DateOfBirth == null || DateOfBirth > DateTime.Today)
                errors.Add("Date of Birth must be a valid past date.");
            UpdateErrors(nameof(DateOfBirth), errors);
        }

        private void ValidateNationality()
        {
            var errors = new List<string>();
            if (string.IsNullOrWhiteSpace(Nationality))
                errors.Add("Nationality is required.");
            UpdateErrors(nameof(Nationality), errors);
        }

        private void ValidateMaritalStatus()
        {
            var errors = new List<string>();
            var nameError = new List<string>();
            var contactError = new List<string>();
            if (maritalStatus == null)
                errors.Add("Marital Status is required.");
            if (maritalStatus == 0 && (string.IsNullOrWhiteSpace(SpouseName)))
                nameError.Add("Name of spouse is required");
            if (maritalStatus == 0 && (string.IsNullOrWhiteSpace(SpouseContact)))
                contactError.Add("Contact of spouse is required");

            UpdateErrors(nameof(maritalStatus), errors);
            UpdateErrors(nameof(SpouseName), nameError);
            UpdateErrors(nameof(SpouseContact), contactError);
        }

        private void ValidateOccupation()
        {
            var errors = new List<string>();
            if (occupationType == null)
                errors.Add("Occupation is required.");
            UpdateErrors(nameof(occupationType), errors);
        }

        private void ValidateAddress()
        {
            var errors = new List<string>();
            if (string.IsNullOrWhiteSpace(Address))
                errors.Add("Address is required.");
            UpdateErrors(nameof(Address), errors);
        }

        private void ValidateNextOfKinName()
        {
            var errors = new List<string>();
            if (string.IsNullOrWhiteSpace(NextOfKinName))
                errors.Add("Next of Kin Name is required.");
            UpdateErrors(nameof(NextOfKinName), errors);
        }

        private void ValidateNextOfKinContact()
        {
            var errors = new List<string>();
            if (string.IsNullOrWhiteSpace(NextOfKinContact))
                errors.Add("Next of Kin Contact is required.");
            UpdateErrors(nameof(NextOfKinContact), errors);
        }

        private void ValidateEducationLevel()
        {
            var errors = new List<string>();
            if (educationalLevel == null)
                errors.Add("Education Level is required.");
            UpdateErrors(nameof(educationalLevel), errors);
        }

        private void ValidateBaptism()
        {
            var errors = new List<string>();
            var PlaceErrors = new List<string>();
            if (IsBaptized)
            {
                if (BaptismDate == null)
                    errors.Add("Baptism Date is required.");
                else if (BaptismDate > DateTime.Today)
                    errors.Add("Date of Baptism must be a valid past date.");

                if (string.IsNullOrWhiteSpace(PlaceOfBaptism))
                    PlaceErrors.Add("Place of Baptism is required");
            }
            UpdateErrors(nameof(BaptismDate), errors);
            UpdateErrors(nameof(PlaceOfBaptism), PlaceErrors);

        }

        private void ValidateFamilyMember()
        {
            var nameErrors = new List<string>();
            var contactErrors = new List<string>();
            if (HasFamilyMemberInChurch)
            {
                if (string.IsNullOrWhiteSpace(FamilyMemberName))
                    nameErrors.Add("Family Member Name is required.");
                if (string.IsNullOrWhiteSpace(FamilyMemberContact))
                    contactErrors.Add("Family Member Contact is required.");
            }
            UpdateErrors(nameof(FamilyMemberName), nameErrors);
            UpdateErrors(nameof(FamilyMemberContact), contactErrors);
        }

        //private void ValidateProfilePicture()
        //{
        //    var errors = new List<string>();
        //    if (string.IsNullOrEmpty(SelectedPicturePath))
        //        errors.Add("Profile Picture is required.");
        //    UpdateErrors(nameof(SelectedPicturePath), errors);
        //}

        #endregion

        #region Event Handlers

        private void IsBaptizedCheckBox_Checked(object sender, RoutedEventArgs e)
        {
            BaptismDatePicker.Visibility = Visibility.Visible;
            BaptismPlaceTextBox.Visibility = Visibility.Visible;
            ValidateBaptism();
        }

        private void IsBaptizedCheckBox_Unchecked(object sender, RoutedEventArgs e)
        {
            BaptismDatePicker.Visibility = Visibility.Collapsed;
            BaptismDate = null;
            BaptismPlaceTextBox.Visibility=Visibility.Collapsed;
            PlaceOfBaptism = string.Empty;
            ValidateBaptism();
        }

        private void FamilyMemberCheckBox_Checked(object sender, RoutedEventArgs e)
        {
            FamilyMemberNameTextBox.Visibility = Visibility.Visible;
            FamilyMemberContactTextBox.Visibility = Visibility.Visible;
            ValidateFamilyMember();
        }

        private void FamilyMemberCheckBox_Unchecked(object sender, RoutedEventArgs e)
        {
            FamilyMemberNameTextBox.Visibility = Visibility.Collapsed;
            FamilyMemberContactTextBox.Visibility = Visibility.Collapsed;
            FamilyMemberName = string.Empty;
            FamilyMemberContact = string.Empty;
            ValidateFamilyMember();
        }
        private void MaritalStatus_Married(object sender, SelectionChangedEventArgs e)
        {
            if (!maritalStatus.HasValue)
                return;
            var selectedItem = maritalStatus.Value;
            if (selectedItem == 0)
            {
                SpouseNameTextBox.Visibility = Visibility.Visible;
                SpouseContactTextBox.Visibility = Visibility.Visible;
            }
            else
            {
                SpouseNameTextBox.Visibility = Visibility.Collapsed;
                SpouseContactTextBox.Visibility = Visibility.Collapsed;
            }
        }

        private void ComboBox_PreviewMouseWheel(object sender, System.Windows.Input.MouseWheelEventArgs e)
        {
            // Prevent ComboBox from processing scroll events
            e.Handled = true;

            // Forward the scroll event to the parent ScrollViewer
            if (sender is ComboBox comboBox && comboBox.Parent is UIElement parent)
            {
                var scrollEvent = new System.Windows.Input.MouseWheelEventArgs(e.MouseDevice, e.Timestamp, e.Delta)
                {
                    RoutedEvent = UIElement.MouseWheelEvent,
                    Source = sender
                };
                parent.RaiseEvent(scrollEvent);
            }
        }

        private void UploadPicture_Click(object sender, RoutedEventArgs e)
        {
            OpenFileDialog openFileDialog = new OpenFileDialog
            {
                Filter = "Image Files|*.jpg;*.jpeg;*.png;*.bmp;*.gif",
                Title = "Select a Picture"
            };

            if (openFileDialog.ShowDialog() == true)
            {
                SelectedPicturePath = openFileDialog.FileName;
                ImagePreview.Source = new BitmapImage(new Uri(SelectedPicturePath));
                _pictureChanged = true;
            }
        }

        private void RemovePicture_Click(object sender, RoutedEventArgs e)
        {
            _pictureChanged = true;
            SelectedPicturePath = string.Empty;
            ImagePreview.Source = null;
        }

        private async void UpdateMember_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                ValidateAll();
                if (HasErrors)
                {
                    ShowValidationBanner();
                    return;
                }

                var memberToUpdate = await _context.Members.FindAsync(_currentMember.Id);
                if (memberToUpdate == null)
                {
                    await _dialogService.ShowErrorAsync(Window.GetWindow(this), "Could not save", "The member could not be found.");
                    return;
                }

                if (!string.IsNullOrWhiteSpace(Email))
                {
                    bool emailExists = await _context.Members.AnyAsync(m => m.Email == Email && m.Id != memberToUpdate.Id);
                    if (emailExists)
                    {
                        ShowValidationBanner("A member with this email already exists.");
                        return;
                    }
                }

                // Update member details
                memberToUpdate.FirstName = FirstName;
                memberToUpdate.LastName = LastName;
                memberToUpdate.OtherNames = OtherNames;
                memberToUpdate.Sex = Gender!.Value;
                memberToUpdate.PhoneNumber = PhoneNumber;
                memberToUpdate.Email = string.IsNullOrWhiteSpace(Email) ? null : Email;
                memberToUpdate.DateOfBirth = DateOfBirth;
                memberToUpdate.Nationality = Nationality;
                memberToUpdate.maritalStatus = maritalStatus!.Value;
                memberToUpdate.occupationType = occupationType!.Value;
                memberToUpdate.OccupationDescription = OccupationDescription;
                memberToUpdate.Address = Address;
                memberToUpdate.Location = Location;
                memberToUpdate.MotherName = MotherName;
                memberToUpdate.MotherContact = MotherContact;
                memberToUpdate.FatherName = FatherName;
                memberToUpdate.FatherContact = FatherContact;
                memberToUpdate.NextOfKinName = NextOfKinName;
                memberToUpdate.NextOfKinContact = NextOfKinContact;
                memberToUpdate.Hometown = Hometown;
                memberToUpdate.Skills = Skills;
                memberToUpdate.educationalLevel = educationalLevel!.Value;
                memberToUpdate.IsBaptized = IsBaptized;
                memberToUpdate.BaptismDate = IsBaptized ? BaptismDate : null;
                memberToUpdate.PlaceOfBaptism = IsBaptized ? PlaceOfBaptism : null;
                memberToUpdate.HasFamilyMemberInChurch = HasFamilyMemberInChurch;
                memberToUpdate.FamilyMemberName = HasFamilyMemberInChurch ? FamilyMemberName : null;
                memberToUpdate.FamilyMemberContact = HasFamilyMemberInChurch ? FamilyMemberContact : null;
                memberToUpdate.LastModified = DateTime.UtcNow;
                memberToUpdate.SyncStatus = false;
                memberToUpdate.PreviousCongregation = PreviousCongregation;
                memberToUpdate.zone = zone;

                if (maritalStatus!.Value != 0)
                {
                    memberToUpdate.SpouseName = null;
                    memberToUpdate.SpouseContact = null;
                }
                else
                {
                    memberToUpdate.SpouseName = SpouseName;
                    memberToUpdate.SpouseContact = SpouseContact;
                }
                    

                if (_pictureChanged)
                {
                    if (!string.IsNullOrEmpty(SelectedPicturePath))
                    {
                        string fileName = SanitizeFilename($"{FirstName} {LastName}") + Path.GetExtension(SelectedPicturePath);
                        string appDataPath = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
                        string folderPath = Path.Combine(appDataPath, "AccraRoadAttendance", "ProfilePictures");
                        Directory.CreateDirectory(folderPath);
                        string newFilePath = Path.Combine(folderPath, fileName);
                        File.Copy(SelectedPicturePath, newFilePath, true);
                        memberToUpdate.PicturePath = newFilePath;
                        _logger.LogInformation(memberToUpdate.PicturePath, "Editing {PicturePath} as new path for {Id}", memberToUpdate.Id);
                    }
                    else
                    {
                        memberToUpdate.PicturePath = null;
                    }

                    memberToUpdate.SyncStatus = false;
                    memberToUpdate.LastModified = DateTime.UtcNow;
                }

                await _context.SaveChangesAsync();
                ShowSuccessBanner("Changes saved.");
                _logger.LogInformation(memberToUpdate.Id, "Successfully updated");
                _logger.LogInformation( memberToUpdate.PicturePath, "is the saved image path for", memberToUpdate.Id);
                _navigationService.NavigateTo<Members>();
            }
            catch (DbUpdateException dbEx)
            {
                Debug.WriteLine(dbEx);
                _logger.LogInformation("An error occurred while updating the member: {Message}", dbEx.Message);
                var sqlEx = dbEx.InnerException as Microsoft.Data.SqlClient.SqlException;
                if (sqlEx != null && sqlEx.Number == 2601 && sqlEx.Message.Contains("IX_Members_PhoneNumber"))
                {
                    ShowValidationBanner("A member with this phone number already exists.");
                    return;
                }

                if (sqlEx != null && sqlEx.Number == 2601 && sqlEx.Message.Contains("IX_Members_Email"))
                {
                    ShowValidationBanner("A member with this email already exists.");
                    return;
                }

                await _dialogService.ShowErrorAsync(Window.GetWindow(this), "Could not save", "The changes could not be saved.");
            }
            catch (Exception ex)
            {
                Debug.WriteLine(ex);
                _logger.LogInformation("An error occurred while updating the member: {Message}", ex.Message);
                await _dialogService.ShowErrorAsync(Window.GetWindow(this), "Could not save", "The changes could not be saved.");
            }
        }

        private void Back_Click(object sender, RoutedEventArgs e) => Cancel_Click(sender, e);

        private void Cancel_Click(object sender, RoutedEventArgs e)
        {
            _navigationService.NavigateTo<Members>();
        }

        #endregion

        #region Helper Methods

        private static string GetEnumDisplayName(Enum value)
        {
            var field = value.GetType().GetField(value.ToString());
            if (field is null) return value.ToString();
            var attribute = Attribute.GetCustomAttribute(field, typeof(DisplayAttribute)) as DisplayAttribute;
            return attribute?.Name ?? value.ToString();
        }

        private void ShowValidationBanner(string? extraMessage = null)
        {
            SuccessBanner.Visibility = Visibility.Collapsed;
            var lines = new List<string>();
            if (!string.IsNullOrWhiteSpace(extraMessage))
                lines.Add(extraMessage);
            foreach (var pair in _errors)
                lines.AddRange(pair.Value.Where(message => !string.IsNullOrWhiteSpace(message)));

            ValidationSummaryText.Text = string.Join(Environment.NewLine, lines);
            ValidationSummary.Visibility = lines.Count == 0 ? Visibility.Collapsed : Visibility.Visible;
            FormScroll.UpdateLayout();

            var firstInvalid = FindFirstInvalid(FormScroll);
            if (firstInvalid != null)
                firstInvalid.BringIntoView();
            else
                FormScroll.ScrollToVerticalOffset(0);
        }

        private void ShowSuccessBanner(string message)
        {
            ValidationSummary.Visibility = Visibility.Collapsed;
            SuccessBannerText.Text = message;
            SuccessBanner.Visibility = Visibility.Visible;
            FormScroll.ScrollToVerticalOffset(0);
        }

        private void UpdatePhotoChrome()
        {
            if (ChoosePhotoButton == null)
                return;

            var hasPhoto = !string.IsNullOrWhiteSpace(SelectedPicturePath);
            ChoosePhotoButton.Visibility = hasPhoto ? Visibility.Collapsed : Visibility.Visible;
            ChangePhotoButton.Visibility = hasPhoto ? Visibility.Visible : Visibility.Collapsed;
            RemovePhotoButton.Visibility = hasPhoto ? Visibility.Visible : Visibility.Collapsed;
            PhotoFileNameText.Text = hasPhoto ? Path.GetFileName(SelectedPicturePath) : string.Empty;
            PhotoFileNameText.Visibility = hasPhoto ? Visibility.Visible : Visibility.Collapsed;
        }

        private static FrameworkElement? FindFirstInvalid(DependencyObject parent)
        {
            if (parent is FrameworkElement element && element.IsVisible && Validation.GetHasError(element))
                return element;

            var count = VisualTreeHelper.GetChildrenCount(parent);
            for (var i = 0; i < count; i++)
            {
                var found = FindFirstInvalid(VisualTreeHelper.GetChild(parent, i));
                if (found != null)
                    return found;
            }

            return null;
        }

        private string SanitizeFilename(string input)
        {
            string valid = input.Replace(" ", "_")
                               .Replace("/", "_")
                               .Replace("\\", "_")
                               .Replace(":", "_")
                               .Replace("*", "_")
                               .Replace("?", "_")
                               .Replace("\"", "_")
                               .Replace("<", "_")
                               .Replace(">", "_")
                               .Replace("|", "_");
            return valid;
        }

        #endregion
    }
}