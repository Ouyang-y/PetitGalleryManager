using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using GalleryAssistant.Services;

namespace GalleryAssistant
{
    public partial class DeleteConfirmWindow : Window
    {
        private readonly List<string> _files;
        private readonly AppSettings _settings;
        private bool _busy;
        private bool _initializing = true;

        public DeleteConfirmWindow(Window owner, string title, string description, IList<string> files,
            AppSettings settings, LogService log)
        {
            InitializeComponent();
            if (owner != null) Owner = owner;
            _settings = settings ?? new AppSettings();
            _files = (files ?? new List<string>())
                .Where(f => !string.IsNullOrEmpty(f))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();
            Title = string.IsNullOrEmpty(title) ? "确认删除" : title;
            TitleText.Text = title ?? string.Empty;
            DescriptionText.Text = description ?? string.Empty;
            FileCountText.Text = "将删除 " + _files.Count + " 个文件" + (SizeText());

            ModeCombo.ItemsSource = new[] { "移到回收站", "永久删除" };
            ModeCombo.SelectedIndex = string.Equals(_settings.DeleteMode, "Permanent",
                StringComparison.OrdinalIgnoreCase) ? 1 : 0;
            _initializing = false;
            UpdateWarning();
            if (_files.Count == 0) DeleteButton.IsEnabled = false;
            Loaded += (sender, args) => CancelButton.Focus();
        }

        public bool WasConfirmed { get; private set; }
        public GalleryDeleteSummary DeleteSummary { get; private set; }

        public bool UsedRecycleBin
        {
            get { return ModeCombo.SelectedIndex == 0; }
        }

        private string SizeText()
        {
            long total = 0;
            foreach (string file in _files)
            {
                try
                {
                    var info = new FileInfo(file);
                    if (info.Exists) total += info.Length;
                }
                catch (Exception)
                {
                }
            }
            if (total <= 0) return string.Empty;
            if (total < 1024) return "（" + total + " B）";
            if (total < 1024 * 1024) return "（" + (total / 1024.0).ToString("0.0") + " KB）";
            return "（" + (total / (1024.0 * 1024)).ToString("0.0") + " MB）";
        }

        private void ModeCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (!_initializing) UpdateWarning();
        }

        private void UpdateWarning()
        {
            PermanentWarning.Visibility = ModeCombo.SelectedIndex == 1
                ? Visibility.Visible
                : Visibility.Collapsed;
        }

        private void Cancel_Click(object sender, RoutedEventArgs e)
        {
            if (_busy) return;
            Close();
        }

        private async void Delete_Click(object sender, RoutedEventArgs e)
        {
            if (_busy || _files.Count == 0) return;
            _busy = true;
            CancelButton.IsEnabled = false;
            DeleteButton.IsEnabled = false;
            ModeCombo.IsEnabled = false;
            ProgressPanel.Visibility = Visibility.Visible;
            DeleteProgress.Maximum = _files.Count;
            DeleteProgress.Value = 0;
            ProgressText.Text = "正在删除 0 / " + _files.Count + "…";
            bool useRecycle = ModeCombo.SelectedIndex == 0;
            _settings.DeleteMode = useRecycle ? "Recycle" : "Permanent";
            _settings.Save();
            try
            {
                var progress = new Progress<GalleryDeleteProgress>(p =>
                {
                    DeleteProgress.Maximum = Math.Max(1, p.Total);
                    DeleteProgress.Value = p.Processed;
                    ProgressText.Text = "正在删除 " + p.Processed + " / " + p.Total + "…";
                });
                GalleryDeleteSummary summary = await GalleryFileDeleteService.DeleteFilesAsync(
                    _files, useRecycle, progress, CancellationToken.None);
                DeleteSummary = summary;
                WasConfirmed = true;
                _busy = false;
                DialogResult = true;
            }
            catch (Exception ex)
            {
                _busy = false;
                CancelButton.IsEnabled = true;
                DeleteButton.IsEnabled = true;
                ModeCombo.IsEnabled = true;
                ProgressPanel.Visibility = Visibility.Collapsed;
            MessageBox.Show(this, "删除失败：\n\n" + ex.Message, "星布谷地外置图库管理",
                    MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        private void Window_Closing(object sender, System.ComponentModel.CancelEventArgs e)
        {
            if (_busy) e.Cancel = true;
        }
    }
}
