using System.Windows;
using GalleryAssistant.Services;

namespace GalleryAssistant
{
    public partial class DeleteCompletionWindow : Window
    {
        private readonly AppSettings _settings;

        public DeleteCompletionWindow(Window owner, string message, AppSettings settings)
        {
            InitializeComponent();
            if (owner != null) Owner = owner;
            _settings = settings ?? new AppSettings();
            MessageText.Text = message ?? string.Empty;
            Loaded += (sender, args) => SuppressCheckBox.Focus();
        }

        private void Ok_Click(object sender, RoutedEventArgs e)
        {
            PersistSuppression();
            Close();
        }

        private void Window_Closing(object sender, System.ComponentModel.CancelEventArgs e)
        {
            PersistSuppression();
        }

        private void PersistSuppression()
        {
            if (SuppressCheckBox.IsChecked == true && !_settings.SuppressDeleteCompletionPrompt)
            {
                _settings.SuppressDeleteCompletionPrompt = true;
                _settings.Save();
            }
        }
    }
}
