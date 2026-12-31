using AccraRoadAttendance.Data;
using AccraRoadAttendance.Models;
using AccraRoadAttendance.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Win32;
using NUlid;
using System;
using System.ComponentModel;
using System.ComponentModel.DataAnnotations;
using System.Diagnostics;
using System.IO;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using static AccraRoadAttendance.Models.Member;
using Member = AccraRoadAttendance.Models.Member;

namespace AccraRoadAttendance.Views.Pages.Members
{
    public partial class AddMembers : UserControl, INotifyPropertyChanged, INotifyDataErrorInfo
    {

        private readonly AttendanceDbContext _context;
        private readonly INavigationService _navigationService;
        private readonly IDialogService _dialogService;
        private readonly Dictionary<string, List<string>> _errors = new();
        private readonly Dictionary<string, List<string>> _validationErrors = new();


        public AddMembers(AttendanceDbContext context, INavigationService navigationService, IDialogService dialogService)
        {
            InitializeComponent();
            _context = context;
            _navigationService = navigationService;
            _dialogService = dialogService;
            DataContext = this;
            InitializeVisibility();

            // Initialize MaritalStatus ComboBox
            var maritalStatusItems = Enum.GetValues(typeof(Member.MaritalStatus))
                .Cast<Member.MaritalStatus>()
                .Select(s => new {
                    Value = s,
                    DisplayName = GetEnumDisplayName(s)
                }).ToList();

            MaritalStatusComboBox.ItemsSource = maritalStatusItems;
            MaritalStatusComboBox.DisplayMemberPath = "DisplayName";
            MaritalStatusComboBox.SelectedValuePath = "Value";

            // Initialize OccupationType ComboBox
            var occupationTypeItems = Enum.GetValues(typeof(Member.OccupationType))
                .Cast<Member.OccupationType>()
                .Select(ot => new {
                    Value = ot,
                    DisplayName = GetEnumDisplayName(ot)
                }).ToList();

            OccupationTypeComboBox.ItemsSource = occupationTypeItems;
            OccupationTypeComboBox.DisplayMemberPath = "DisplayName";
            OccupationTypeComboBox.SelectedValuePath = "Value";

            // Initialize Gender ComboBox
            var genderItems = Enum.GetValues(typeof(Member.Gender))
                .Cast<Member.Gender>()
                .Select(g => new
                {
                    Value = g,
                    DisplayName = GetEnumDisplayName(g)
                }).ToList();

            GenderComboBox.ItemsSource = genderItems;
            GenderComboBox.DisplayMemberPath = "DisplayName";
            GenderComboBox.SelectedValuePath = "Value";

            // Initialize Education ComboBox
            var educationItems = Enum.GetValues(typeof(Member.EducationalLevel))
                .Cast<Member.EducationalLevel>()
                .Select(g => new
                {
                    Value = g,
                    DisplayName = GetEnumDisplayName(g)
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
            {
                _errors[propertyName] = errors; // Add errors if any
            }
            else
            {
                _errors.Remove(propertyName); // Remove entry if no errors
            }

            ErrorsChanged?.Invoke(this, new DataErrorsChangedEventArgs(propertyName));
            OnPropertyChanged(nameof(HasErrors));
        }
        #endregion

        #region Validation Methods
        private void ValidateAll()
        {
            ValidateFirstName();
            ValidateLastName();
            ValidateGender();
            ValidatePhoneNumber();
            ValidateMaritalStatus();
            ValidateOccupation();
            ValidateEducationLevel();
            ValidateNationality();
            ValidateAddress();
            //ValidateProfilePicture();
            ValidateDateOfBirth();
            ValidateEmail();
            ValidateBaptism();
            //ValidatePlaceOfBaptism();
            ValidateNextOfKinName();
            ValidateNextOfKinContact();
            ValidateFamilyMember();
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
            if (!string.IsNullOrWhiteSpace(Email) &&
                !Regex.IsMatch(Email, @"^[^@\s]+@[^@\s]+\.[^@\s]+$"))
                errors.Add("Invalid Email format.");
            UpdateErrors(nameof(Email), errors);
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

        //private void ValidateBaptism()
        //{
        //    var errors = new List<string>();
        //    var PlaceErrors = new List<string>();
        //    if (IsBaptized)
        //    {
        //        if (BaptismDate == null)
        //            errors.Add("Baptism Date is required.");
        //        else if (BaptismDate > DateTime.Today)
        //            errors.Add("Date of Baptism must be a valid past date.");

        //        if (string.IsNullOrWhiteSpace(PlaceOfBaptism))
        //            PlaceErrors.Add("Place of Baptism is required");
        //    }
        //    UpdateErrors(nameof(BaptismDate), errors);
        //    UpdateErrors(nameof(PlaceOfBaptism), PlaceErrors);

        //}

        private void ValidateOccupation()
        {
            var errors = new List<string>();
            if (occupationType == null)
                errors.Add("Occupation is required.");
            UpdateErrors(nameof(occupationType), errors);
        }

        private void ValidateEducationLevel()
        {
            var errors = new List<string>();
            if (educationalLevel == null)
                errors.Add("Education Level is required.");
            UpdateErrors(nameof(educationalLevel), errors);
        }

        private void ValidateNationality()
        {
            var errors = new List<string>();
            if (string.IsNullOrWhiteSpace(Nationality))
                errors.Add("Nationality is required.");
            UpdateErrors(nameof(Nationality), errors);
        }

        private void ValidateAddress()
        {
            var errors = new List<string>();
            if (string.IsNullOrWhiteSpace(Address))
                errors.Add("Address is required.");
            UpdateErrors(nameof(Address), errors);
        }

        //private void ValidateProfilePicture()
        //{
        //    var errors = new List<string>();
        //    if (string.IsNullOrEmpty(SelectedPicturePath))
        //        errors.Add("Profile Picture is required.");
        //    UpdateErrors(nameof(SelectedPicturePath), errors);
        //}

        private void ValidateDateOfBirth()
        {
            var errors = new List<string>();
            if (DateOfBirth == null)
                errors.Add("Date of Birth is required");
            else if (DateOfBirth > DateTime.Today)
                errors.Add("Date of Birth must be a valid past date."); 
            UpdateErrors(nameof(DateOfBirth), errors);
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
            //var errors = new List<string>();
            //if (string.IsNullOrWhiteSpace(NextOfKinContact))
            //    errors.Add("Next of Kin Contact is required.");
            //UpdateErrors(nameof(NextOfKinContact), errors);

            var errors = new List<string>();
            if (string.IsNullOrWhiteSpace(NextOfKinContact))
                errors.Add("Next of Kin Contact is required.");
            else if (!Regex.IsMatch(NextOfKinContact, @"^\d{10}$"))
                errors.Add("Phone Number must be 10 digits.");
            UpdateErrors(nameof(NextOfKinContact), errors);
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

        //private void ValidatePlaceOfBaptism()
        //{
        //    var PlaceErrors = new List<string>();
        //    if (IsBaptized)
        //    {
                
        //    }
         
            
           
        //}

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
                else if (!Regex.IsMatch(FamilyMemberContact, @"^\d{10}$"))
                    contactErrors.Add("Phone Number must be 10 digits.");
            }
            UpdateErrors(nameof(FamilyMemberName), nameErrors);
            UpdateErrors(nameof(FamilyMemberContact), contactErrors);
        }

        private void validateMotherContact()
        {
            var errors = new List<string>();
            if (!string.IsNullOrEmpty(MotherContact) && !Regex.IsMatch(MotherContact, @"^\d{10}$"))
                errors.Add("Phone Number must be 10 digits.");
            UpdateErrors(nameof(MotherContact), errors);
        }

        private void validateFatherContact()
        {
            var errors = new List<string>();
            if (!string.IsNullOrEmpty(FatherContact) && !Regex.IsMatch(FatherContact, @"^\d{10}$"))
                errors.Add("Phone Number must be 10 digits.");
            UpdateErrors(nameof(FatherContact), errors);
        }
        #endregion

        #region Property Implementations with Validation

        // 1. First Name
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

        // 2. Last Name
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

        // 3. Other Names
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

        // 4. Gender (Enum)
        private Gender? _gender;
        public Gender? Gender
        {
            get => _gender;
            set
            {
                _gender = value;
                ValidateGender();
                OnPropertyChanged(nameof(Gender));
            }
        }

        // 5. Phone Number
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

        // 6. Email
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

        // 7. Nationality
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

        // 8. Address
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

        // 9. Date of Birth (DateTime?)
        private DateTime? _dateOfBirth;
        public DateTime? DateOfBirth
        {
            get => _dateOfBirth;
            set
            {
                _dateOfBirth = value;
                ValidateDateOfBirth();
                OnPropertyChanged(nameof(DateOfBirth));
            }
        }

       

        // 10. Marital Status (Enum)
        private MaritalStatus? _maritalStatus;
        public MaritalStatus? maritalStatus
        {
            get => _maritalStatus;
            set
            {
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

        // 11. Occupation Type (Enum) OccupationDescription
        private OccupationType? _occupationType;
        public OccupationType? occupationType
        {
            get => _occupationType;
            set
            {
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

        // 12. Educational Level (Enum)
        private EducationalLevel? _educationalLevel;
        public EducationalLevel? educationalLevel
        {
            get => _educationalLevel;
            set
            {
                _educationalLevel = value;
                ValidateEducationLevel();
                OnPropertyChanged(nameof(educationalLevel));
            }
        }

        // 13. Is Baptized (Checkbox)
        private bool _isBaptized;
        public bool IsBaptized
        {
            get => _isBaptized;
            set
            {
                _isBaptized = value;
                ValidateBaptism();
                OnPropertyChanged(nameof(IsBaptized));
            }
        }

        // 14. Baptism Date (DateTime?)
        private DateTime? _baptismDate;
        public DateTime? BaptismDate
        {
            get => _baptismDate;
            set
            {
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

        // 15. Has Family Member In Church (Checkbox)
        private bool _hasFamilyMemberInChurch;
        public bool HasFamilyMemberInChurch
        {
            get => _hasFamilyMemberInChurch;
            set
            {
                _hasFamilyMemberInChurch = value;
                ValidateFamilyMember();
                OnPropertyChanged(nameof(HasFamilyMemberInChurch));
            }
        }

        // 16. Family Member Name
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

        // 17. Family Member Contact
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

        // 18. Skills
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


        // 19. Hometown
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
                validateMotherContact();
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
                validateFatherContact();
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

        // 20. Next of Kin Name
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

        // 21. Next of Kin Contact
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

        // 22. Profile Picture Path
        private string? _selectedPicturePath;
        public string? SelectedPicturePath
        {
            get => _selectedPicturePath;
            set
            {
                _selectedPicturePath = value;
                //ValidateProfilePicture();
                OnPropertyChanged(nameof(SelectedPicturePath));
                UpdatePhotoChrome();
            }
        }

        #endregion

        #region Event Handlers
        private void InitializeVisibility()
        {
            BaptismDatePicker.Visibility = Visibility.Collapsed;
            BaptismPlaceTextBox.Visibility = Visibility.Collapsed;
            FamilyMemberNameTextBox.Visibility = Visibility.Collapsed;
            FamilyMemberContactTextBox.Visibility = Visibility.Collapsed;
        }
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
            BaptismPlaceTextBox.Visibility = Visibility.Collapsed;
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
            //var selectedItem = maritalStatus.Value;
            if (maritalStatus.HasValue && maritalStatus.Value == MaritalStatus.Married)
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

        #endregion


        #region INotifyPropertyChanged
        public event PropertyChangedEventHandler? PropertyChanged;
        protected virtual void OnPropertyChanged(string propertyName)
        {
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
        }
        #endregion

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


        private static string GetEnumDisplayName(Enum value)
        {
            var field = value.GetType().GetField(value.ToString());
            if (field is null) return value.ToString();
            var attribute = Attribute.GetCustomAttribute(field, typeof(DisplayAttribute)) as DisplayAttribute;
            return attribute?.Name ?? value.ToString();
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
            }
        }

        private void RemovePicture_Click(object sender, RoutedEventArgs e)
        {
            SelectedPicturePath = null;
            ImagePreview.Source = null;
        }

        private async void SaveMember_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                // Trigger all validations
                ValidateAll();
                if (HasErrors)
                {
                    ShowValidationBanner();
                    return;
                }

                // Proactive check for duplicate phone number
                bool phoneExists = await _context.Members.AnyAsync(m => m.PhoneNumber == PhoneNumber);
                if (phoneExists)
                {
                    ShowValidationBanner("A member with this phone number already exists.");
                    return;
                }

                if (!string.IsNullOrWhiteSpace(Email))
                {
                    bool emailExists = await _context.Members.AnyAsync(m => m.Email == Email);
                    if (emailExists)
                    {
                        ShowValidationBanner("A member with this email already exists.");
                        return;
                    }
                }

                // Create a new Member object
                var newMember = new Member
                {
                    FirstName = FirstName,
                    LastName = LastName,
                    OtherNames = OtherNames,
                    Sex = Gender!.Value,
                    PhoneNumber = PhoneNumber,
                    Email = string.IsNullOrWhiteSpace(Email) ? null : Email, // Set to NULL if empty or whitespace

                    // New fields
                    DateOfBirth = DateOfBirth,
                    Nationality = Nationality,
                    IsBaptized = IsBaptized,
                    BaptismDate = BaptismDate,
                    occupationType = occupationType!.Value,
                    maritalStatus = maritalStatus!.Value,
                    Hometown = Hometown,
                    NextOfKinName = NextOfKinName,
                    NextOfKinContact = NextOfKinContact,
                    Skills = Skills,
                    Address = Address,
                    educationalLevel = educationalLevel!.Value,
                    HasFamilyMemberInChurch = HasFamilyMemberInChurch,
                    FamilyMemberName = FamilyMemberName,
                    FamilyMemberContact = FamilyMemberContact,
                    PlaceOfBaptism = PlaceOfBaptism,
                    SpouseName = SpouseName,
                    SpouseContact = SpouseContact,
                    Location = Location,
                    MotherName = MotherName,
                    MotherContact = MotherContact,
                    FatherName = FatherName,
                    FatherContact = FatherContact,
                    OccupationDescription = OccupationDescription,
                    PreviousCongregation = PreviousCongregation,
                    zone = zone
                   

                };

                // Process the profile picture **only if a file is selected**
                if (!string.IsNullOrEmpty(SelectedPicturePath))
                {
                    // Generate filename
                    string fileName = SanitizeFilename(newMember.FullName) + Path.GetExtension(SelectedPicturePath);
                    string appDataPath = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
                    string folderPath = Path.Combine(appDataPath, "AccraRoadAttendance", "ProfilePictures");
                    //string folderPath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "ProfilePictures");
                    Directory.CreateDirectory(folderPath);
                    string newFilePath = Path.Combine(folderPath, fileName);

                    try
                    {
                        File.Copy(SelectedPicturePath, newFilePath, true);
                        if (!File.Exists(newFilePath))
                        {
                            throw new FileNotFoundException($"Failed to copy image to {newFilePath}");
                        }
                        newMember.PicturePath = newFilePath;
                    }
                    catch (Exception ex)
                    {
                        Debug.WriteLine(ex);
                        await _dialogService.ShowErrorAsync(Window.GetWindow(this), "Photo not saved", "The photo could not be saved.");
                        newMember.PicturePath = null; // Don’t set PicturePath if copy fails
                    }

                    //// Copy the selected image
                    //File.Copy(SelectedPicturePath, newFilePath, true);

                    //// Update PicturePath
                    //newMember.PicturePath = newFilePath;
                }
                else
                {
                    // Set to null or a default value if no image is selected
                    newMember.PicturePath = null; // Or a default image path
                }

                // Save to database
                if (string.IsNullOrWhiteSpace(newMember.Id))
                    newMember.Id = Ulid.NewUlid().ToString();
                _context.Members.Add(newMember);
                await _context.SaveChangesAsync();


                ClearForm();
                ShowSuccessBanner("Member saved.");
            }
            catch (DbUpdateException dbEx)
            {
                Debug.WriteLine(dbEx);
                var sqlEx = dbEx.InnerException as Microsoft.Data.SqlClient.SqlException;
                if (sqlEx != null && sqlEx.Number == 2601 && sqlEx.Message.Contains("IX_Members_PhoneNumber"))
                {
                    ShowValidationBanner("A member with this phone number already exists.");
                }
                else
                {
                    await _dialogService.ShowErrorAsync(Window.GetWindow(this), "Could not save", "The member could not be saved.");
                }
            }
            catch (Exception ex)
            {
                Debug.WriteLine(ex);
                await _dialogService.ShowErrorAsync(Window.GetWindow(this), "Could not save", "The member could not be saved.");
            }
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
            // Remove invalid characters and replace spaces with underscores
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

        private void Back_Click(object sender, RoutedEventArgs e) => Cancel_Click(sender, e);

        private void Cancel_Click(object sender, RoutedEventArgs e)
        {
            ClearForm();
            _navigationService.NavigateTo<Members>();
        }

        private void ClearForm()
        {
            FirstName = string.Empty;
            LastName = string.Empty;
            OtherNames = string.Empty;
            Gender = null;
            PhoneNumber = string.Empty;
            Email = string.Empty;
            SelectedPicturePath = null;
            ImagePreview.Source = null;
            // Clear new fields
            DateOfBirth = null;
            Nationality = string.Empty;
            maritalStatus = null;
            SpouseName = string.Empty;
            SpouseContact = string.Empty;
            occupationType = null;
            Hometown = string.Empty;
            NextOfKinName = string.Empty;
            NextOfKinContact = string.Empty;
            Skills = string.Empty;
            Address = string.Empty;
            educationalLevel = null;
            IsBaptized = false;
            BaptismDate = null;
            HasFamilyMemberInChurch = false;
            FamilyMemberName = string.Empty;
            FamilyMemberContact = string.Empty;
            PlaceOfBaptism = string.Empty;
            Location = string.Empty;
            MotherName = string.Empty;
            MotherContact = string.Empty;
            FatherName = string.Empty;
            FatherContact = string.Empty;
            OccupationDescription = string.Empty;
            PreviousCongregation = string.Empty;
            zone = null;

            _errors.Clear();
            ErrorsChanged?.Invoke(this, new DataErrorsChangedEventArgs(string.Empty));

            // Notify the UI to update bound fields
            OnPropertyChanged(nameof(FirstName));
            OnPropertyChanged(nameof(LastName));
            OnPropertyChanged(nameof(OtherNames));
            OnPropertyChanged(nameof(Gender));
            OnPropertyChanged(nameof(PhoneNumber));
            OnPropertyChanged(nameof(Email));
            OnPropertyChanged(nameof(SelectedPicturePath));
            OnPropertyChanged(nameof(DateOfBirth));
            OnPropertyChanged(nameof(Nationality));
            OnPropertyChanged(nameof(maritalStatus));
            OnPropertyChanged(nameof(occupationType));
            OnPropertyChanged(nameof(IsBaptized));
            OnPropertyChanged(nameof(BaptismDate));
            OnPropertyChanged(nameof(HasFamilyMemberInChurch));
            OnPropertyChanged(nameof(FamilyMemberName));
            OnPropertyChanged(nameof(FamilyMemberContact));
            OnPropertyChanged(nameof(Skills));
            OnPropertyChanged(nameof(Address));
            OnPropertyChanged(nameof(educationalLevel));
            OnPropertyChanged(nameof(Hometown));
            OnPropertyChanged(nameof(NextOfKinName));
            OnPropertyChanged(nameof(NextOfKinContact));
            OnPropertyChanged(nameof(PlaceOfBaptism));
            OnPropertyChanged(nameof(SpouseName));
            OnPropertyChanged(nameof(SpouseContact));
            OnPropertyChanged(nameof(Location));
            OnPropertyChanged(nameof(MotherName));
            OnPropertyChanged(nameof(MotherContact));
            OnPropertyChanged(nameof(FatherName));
            OnPropertyChanged(nameof(FatherContact));
            OnPropertyChanged(nameof(OccupationDescription));
            OnPropertyChanged(nameof(PreviousCongregation));
            OnPropertyChanged(nameof(zone));
        }

        
    }
}