using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using GalleryAssistant.Models;
using GalleryAssistant.Services;
using Microsoft.Win32;

namespace GalleryAssistant
{
    public partial class ExportZipWindow : Window
    {
        private readonly AppSettings _settings;
        private readonly List<GalleryItem> _allItems;
        private readonly List<GalleryItem> _selectedItems;
        private readonly LogService _log;
        private readonly bool _initializing = true;
        private string _destination;
        private bool _busy;

        public ExportZipWindow(Window owner, AppSettings settings, string externalRoot, string gameRoot,
            string uid, IList<GalleryItem> allItems, IList<GalleryItem> selectedItems, LogService log)
        {
            InitializeComponent();
            if (owner != null) Owner = owner;
            _settings = settings ?? new AppSettings();
            _log = log;
            _allItems = (allItems ?? new List<GalleryItem>()).ToList();
            _selectedItems = (selectedItems ?? new List<GalleryItem>()).ToList();

            SelectedCountText.Text = _selectedItems.Count.ToString();
            AllCountText.Text = _allItems.Count.ToString();
            ZipSelectedRadio.Content = "选中的 " + _selectedItems.Count + " 张";
            ZipAllRadio.Content = "全部 " + _allItems.Count + " 张";
            ZipSelectedRadio.IsEnabled = _selectedItems.Count > 0;

            ZipOriginalCheck.IsChecked = _settings.ZipIncludeOriginal;
            ZipThumbnailCheck.IsChecked = _settings.ZipIncludeThumbnail;
            ZipPreviewCheck.IsChecked = _settings.ZipIncludePreview;
            ZipCacheCheck.IsChecked = _settings.ZipIncludeCache;
            ZipTnCheck.IsChecked = _settings.ZipIncludeTn;
            ZipUpCheck.IsChecked = _settings.ZipIncludeUp;
            ZipManifestCheck.IsChecked = _settings.ZipIncludeManifest;

            CompressionCombo.ItemsSource = new[] { "不压缩", "快速", "标准" };
            string compression = _settings.ZipCompression ?? "Fastest";
            CompressionCombo.SelectedIndex = string.Equals(compression, "NoCompression", StringComparison.OrdinalIgnoreCase)
                ? 0
                : string.Equals(compression, "Optimal", StringComparison.OrdinalIgnoreCase) ? 2 : 1;

            bool preferSelected = !string.Equals(_settings.ZipScope, "All", StringComparison.OrdinalIgnoreCase);
            if (preferSelected && _selectedItems.Count > 0) ZipSelectedRadio.IsChecked = true;
            else ZipAllRadio.IsChecked = true;

            string directory = !string.IsNullOrEmpty(externalRoot) && Directory.Exists(externalRoot)
                ? externalRoot
                : (!string.IsNullOrWhiteSpace(_settings.LastZipDirectory) &&
                   Directory.Exists(_settings.LastZipDirectory)
                    ? _settings.LastZipDirectory
                    : null);
            if (string.IsNullOrEmpty(directory) || !Directory.Exists(directory))
                directory = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
            if (!Directory.Exists(directory)) directory = Path.GetTempPath();
            _destination = Path.Combine(directory,
                "图库导出_" + DateTime.Now.ToString("yyyyMMdd_HHmmss") + ".zip");
            DestinationBox.Text = _destination;
            DestinationBox.ToolTip = _destination;
            _initializing = false;
            UpdatePlanPreview();
            Loaded += (sender, args) => CancelButton.Focus();
        }

        private bool UseSelectedImages
        {
            get { return ZipSelectedRadio.IsChecked == true && _selectedItems.Count > 0; }
        }

        private bool HasAnyImageRole
        {
            get
            {
                return ZipOriginalCheck.IsChecked == true ||
                       ZipThumbnailCheck.IsChecked == true ||
                       ZipPreviewCheck.IsChecked == true;
            }
        }

        private ExportRequest BuildRequest()
        {
            List<GalleryItem> items = UseSelectedImages ? _selectedItems : _allItems;
            return new ExportRequest
            {
                Items = items.ToList(),
                IncludeOriginal = ZipOriginalCheck.IsChecked == true,
                IncludeThumbnail = ZipThumbnailCheck.IsChecked == true,
                IncludePreview = ZipPreviewCheck.IsChecked == true,
                IncludeCache = ZipCacheCheck.IsChecked == true,
                IncludeTn = ZipTnCheck.IsChecked == true,
                IncludeUp = ZipUpCheck.IsChecked == true,
                IncludeManifest = ZipManifestCheck.IsChecked == true,
                DestinationPath = _destination,
                Compression = SelectedCompression
            };
        }

        private CompressionLevel SelectedCompression
        {
            get
            {
                switch (CompressionCombo.SelectedIndex)
                {
                    case 0: return CompressionLevel.NoCompression;
                    case 2: return CompressionLevel.Optimal;
                    default: return CompressionLevel.Fastest;
                }
            }
        }

        private void SaveOptions()
        {
            _settings.ZipScope = UseSelectedImages ? "Selected" : "All";
            _settings.ZipIncludeOriginal = ZipOriginalCheck.IsChecked == true;
            _settings.ZipIncludeThumbnail = ZipThumbnailCheck.IsChecked == true;
            _settings.ZipIncludePreview = ZipPreviewCheck.IsChecked == true;
            _settings.ZipIncludeCache = ZipCacheCheck.IsChecked == true;
            _settings.ZipIncludeTn = ZipTnCheck.IsChecked == true;
            _settings.ZipIncludeUp = ZipUpCheck.IsChecked == true;
            _settings.ZipIncludeManifest = ZipManifestCheck.IsChecked == true;
            _settings.ZipCompression = SelectedCompression.ToString();
            if (!string.IsNullOrEmpty(_destination))
            {
                string directory = Path.GetDirectoryName(_destination);
                if (!string.IsNullOrEmpty(directory)) _settings.LastZipDirectory = directory;
            }
            _settings.Save();
        }

        private void ZipScope_Checked(object sender, RoutedEventArgs e)
        {
            if (_initializing) return;
            SaveOptions();
            UpdatePlanPreview();
        }

        private void ZipOption_Changed(object sender, SelectionChangedEventArgs e)
        {
            if (_initializing) return;
            SaveOptions();
            UpdatePlanPreview();
        }

        private void ZipOption_Click(object sender, RoutedEventArgs e)
        {
            if (_initializing) return;
            SaveOptions();
            UpdatePlanPreview();
        }

        private void UpdatePlanPreview()
        {
            if (!HasAnyImageRole)
            {
                PlanText.Text = "ZIP 至少需要包含原图、缩略图、预览中的一种图片角色。";
                StartButton.IsEnabled = false;
                return;
            }
            ExportRequest request = BuildRequest();
            ExportPlan plan = ExportService.BuildPlan(request);
            if (plan.Entries.Count == 0 && plan.Manifest == null)
            {
                PlanText.Text = "当前选项下没有可导出的文件。";
                StartButton.IsEnabled = false;
                return;
            }
            string text = "将导出 " + plan.Entries.Count + " 个文件";
            if (plan.Manifest != null) text += " + 导出清单";
            text += "，约 " + FormatBytes(plan.TotalBytes) + "。";
            if (plan.MissingItems.Count > 0)
                text += " 有 " + plan.MissingItems.Count + " 个编号没有选中的图片内容，将跳过。";
            PlanText.Text = text;
            StartButton.IsEnabled = true;
        }

        private void Browse_Click(object sender, RoutedEventArgs e)
        {
            var dialog = new SaveFileDialog
            {
                Title = "选择 ZIP 保存位置",
                Filter = "ZIP 压缩包 (*.zip)|*.zip",
                DefaultExt = ".zip",
                AddExtension = true,
                OverwritePrompt = true,
                FileName = Path.GetFileName(_destination)
            };
            string dir = Path.GetDirectoryName(_destination);
            if (!string.IsNullOrEmpty(dir) && Directory.Exists(dir)) dialog.InitialDirectory = dir;
            if (dialog.ShowDialog(this) != true) return;
            _destination = dialog.FileName;
            DestinationBox.Text = _destination;
            DestinationBox.ToolTip = _destination;
            _settings.LastZipDirectory = Path.GetDirectoryName(_destination);
            _settings.Save();
            UpdatePlanPreview();
        }

        private async void Start_Click(object sender, RoutedEventArgs e)
        {
            if (_busy) return;
            UpdatePlanPreview();
            if (!StartButton.IsEnabled) return;
            if (string.IsNullOrWhiteSpace(_destination))
            {
            MessageBox.Show(this, "请先选择 ZIP 保存位置。", "星布谷地外置图库管理",
                    MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }
            SaveOptions();
            ExportRequest request = BuildRequest();
            ExportPlan plan = ExportService.BuildPlan(request);
            if (plan.Entries.Count == 0 && plan.Manifest == null)
            {
            MessageBox.Show(this, "当前选项下没有可导出的文件。", "星布谷地外置图库管理",
                    MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }

            _busy = true;
            StartButton.IsEnabled = false;
            CancelButton.IsEnabled = false;
            ProgressPanel.Visibility = Visibility.Visible;
            ExportProgress.Maximum = 100;
            ExportProgress.Value = 0;
            ProgressText.Text = "正在创建 ZIP…";
            try
            {
                var progress = new Progress<ExportProgress>(p =>
                {
                    ExportProgress.Value = Math.Max(0, Math.Min(100, p.Fraction * 100.0));
                    string current = string.IsNullOrEmpty(p.CurrentFile) ? string.Empty : " · " + p.CurrentFile;
                    ProgressText.Text = "正在导出 " + p.CompletedFiles + " / " + p.TotalFiles + current;
                });
                ExportResult result = await ExportService.ExportAsync(request, plan, progress, CancellationToken.None);
                _busy = false;
                if (result.Warnings.Count > 0)
                {
                    _log.Warning("ZIP 导出完成，但有 " + result.Warnings.Count + " 条警告。");
                    foreach (string warning in result.Warnings) _log.Warning("ZIP：" + warning);
                }
                else
                {
                    _log.Success("ZIP 导出完成：" + result.FileCount + " 个文件，约 " +
                                 FormatBytes(result.Bytes) + "。");
                }
                ResultText.Text = "已导出 " + result.FileCount + " 个文件，约 " +
                                  FormatBytes(result.Bytes) + "。" +
                                  (result.SkippedItems > 0
                                      ? " 有 " + result.SkippedItems + " 个编号没有可导出的内容。"
                                      : string.Empty);
                ResultPathText.Text = _destination;
                FormRoot.Visibility = Visibility.Collapsed;
                ResultOverlay.Visibility = Visibility.Visible;
                ResultDoneButton.Focus();
            }
            catch (Exception ex)
            {
                _busy = false;
                StartButton.IsEnabled = true;
                CancelButton.IsEnabled = true;
                ProgressPanel.Visibility = Visibility.Collapsed;
                _log.Error("ZIP 导出失败：" + ex.Message);
            MessageBox.Show(this, "导出失败：\n\n" + ex.Message, "星布谷地外置图库管理",
                    MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        private void Cancel_Click(object sender, RoutedEventArgs e)
        {
            if (_busy) return;
            Close();
        }

        private void ResultDone_Click(object sender, RoutedEventArgs e)
        {
            Close();
        }

        private void Window_Closing(object sender, System.ComponentModel.CancelEventArgs e)
        {
            if (_busy)
            {
                e.Cancel = true;
                return;
            }
            SaveOptions();
        }

        private static string FormatBytes(long bytes)
        {
            if (bytes < 1024) return bytes + " B";
            if (bytes < 1024 * 1024) return (bytes / 1024.0).ToString("0.0") + " KB";
            if (bytes < 1024L * 1024 * 1024) return (bytes / (1024.0 * 1024)).ToString("0.0") + " MB";
            return (bytes / (1024.0 * 1024 * 1024)).ToString("0.00") + " GB";
        }
    }
}
