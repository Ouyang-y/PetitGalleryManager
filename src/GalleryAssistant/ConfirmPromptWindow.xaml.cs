using System.Windows;

namespace GalleryAssistant
{
    public partial class ConfirmPromptWindow : Window
    {
        public ConfirmPromptWindow(Window owner, string heading, string message,
            string primaryText = "确定", string secondaryText = "取消")
        {
            InitializeComponent();
            if (owner != null) Owner = owner;
            HeadingText.Text = heading ?? string.Empty;
            MessageText.Text = message ?? string.Empty;
            Title = string.IsNullOrEmpty(heading) ? "请确认" : heading;
            PrimaryButton.Content = string.IsNullOrEmpty(primaryText) ? "确定" : primaryText;
            if (string.IsNullOrEmpty(secondaryText))
            {
                SecondaryButton.Visibility = Visibility.Collapsed;
            }
            else
            {
                SecondaryButton.Content = secondaryText;
            }
            Loaded += (sender, args) => PrimaryButton.Focus();
        }

        public bool Confirmed { get; private set; }

        private void Primary_Click(object sender, RoutedEventArgs e)
        {
            Confirmed = true;
            DialogResult = true;
        }

        private void Secondary_Click(object sender, RoutedEventArgs e)
        {
            Confirmed = false;
            DialogResult = false;
        }
    }
}
