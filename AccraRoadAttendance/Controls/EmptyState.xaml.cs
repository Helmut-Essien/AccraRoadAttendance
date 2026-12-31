using System.Windows;
using System.Windows.Controls;
using MaterialDesignThemes.Wpf;

namespace AccraRoadAttendance.Controls
{
    /// <summary>
    /// Consistent empty / zero-data state: icon, title, message and an optional action element.
    /// </summary>
    public partial class EmptyState : UserControl
    {
        public static readonly DependencyProperty KindProperty = DependencyProperty.Register(
            nameof(Kind), typeof(PackIconKind), typeof(EmptyState),
            new PropertyMetadata(PackIconKind.InformationOutline));

        public static readonly DependencyProperty TitleProperty = DependencyProperty.Register(
            nameof(Title), typeof(string), typeof(EmptyState),
            new PropertyMetadata(string.Empty));

        public static readonly DependencyProperty MessageProperty = DependencyProperty.Register(
            nameof(Message), typeof(string), typeof(EmptyState),
            new PropertyMetadata(string.Empty));

        public static readonly DependencyProperty ActionContentProperty = DependencyProperty.Register(
            nameof(ActionContent), typeof(object), typeof(EmptyState),
            new PropertyMetadata(null));

        public EmptyState()
        {
            InitializeComponent();
        }

        public PackIconKind Kind
        {
            get => (PackIconKind)GetValue(KindProperty);
            set => SetValue(KindProperty, value);
        }

        public string Title
        {
            get => (string)GetValue(TitleProperty);
            set => SetValue(TitleProperty, value);
        }

        public string Message
        {
            get => (string)GetValue(MessageProperty);
            set => SetValue(MessageProperty, value);
        }

        public object? ActionContent
        {
            get => GetValue(ActionContentProperty);
            set => SetValue(ActionContentProperty, value);
        }
    }
}
