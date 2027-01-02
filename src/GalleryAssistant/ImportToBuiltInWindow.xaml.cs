using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using GalleryAssistant.Models;
using GalleryAssistant.Services;

namespace GalleryAssistant
{
    public partial class ImportToBuiltInWindow : Window
    {
        private readonly AppSettings _settings;
        private readonly string _externalRoot;
        private readonly string _gameRoot;
        private readonly string _uid;
        private readonly List<GalleryItem> _selectedItems;
        private readonly LogService _log;
        private BuiltInLibrarySnapshot _builtInSnapshot;
        private HashSet<string> _builtInIds;
        private string _capacityWarning;
        private int _newCount;
        private int _duplicateCount;
        private bool _busy;

        public ImportToBuiltInWindow(Window owner, AppSettings settings, string externalRoot, string gameRoot,
            string uid, IList<GalleryItem> selectedItems, LogService log)
        {
            InitializeComponent();
            if (owner != null) Owner = owner;
            _settings = settings ?? new AppSettings();
            _externalRoot = externalRoot;
            _gameRoot = gameRoot;
            _uid = uid;
            _selectedItems = (selectedItems ?? new List<GalleryItem>())
                .Where(i => i != null)
                .GroupBy(i => i.Id, StringComparer.OrdinalIgnoreCase)
                .Select(g => g.First())
                .ToList();
            _log = log;
            RefreshBuiltInState();
            Loaded += (sender, args) => CancelButton.Focus();
        }

        public bool Completed { get; private set; }
        public ImportToBuiltInResult Result { get; private set; }

        private void RefreshBuiltInState()
        {
            _builtInSnapshot = LibraryScanner.ScanBuiltIn(_gameRoot, _uid);
            _builtInIds = new HashSet<string>(_builtInSnapshot.Ids, StringComparer.OrdinalIgnoreCase);
            var capacity = _builtInSnapshot.Capacity;
            _capacityWarning = capacity.Check(_selectedItems.Where(i => !_builtInIds.Contains(i.Id)));
            _duplicateCount = _selectedItems.Count(i => _builtInIds.Contains(i.Id));
            _newCount = _selectedItems.Count - _duplicateCount;

            SelectedCountText.Text = _selectedItems.Count.ToString();
            BuiltInCountText.Text = capacity.Summary;
            RemainingCountText.Text = capacity.FreeText;
            DuplicateCountText.Text = _duplicateCount.ToString();
            NewCountText.Text = _newCount.ToString();

            bool full = capacity.Full;
            string warning = _newCount == 0 ? "所选编号均已存在，没有新增图片。" : _capacityWarning;
            WarningBox.Visibility = string.IsNullOrEmpty(warning) ? Visibility.Collapsed : Visibility.Visible;
            WarningText.Text = warning ?? string.Empty;

            bool canStart = !full && _newCount > 0;
            StartButton.IsEnabled = canStart;
            StartButton.Content = (_capacityWarning != null && !full) ? "继续导入…" : "开始导入";
        }

        private async void Start_Click(object sender, RoutedEventArgs e)
        {
            if (_busy) return;
            // Re-read the built-in folder so the 100-id rule is enforced on current data.
            RefreshBuiltInState();
            if (_builtInSnapshot.Capacity.Full || _newCount == 0)
            {
                return;
            }

            List<GalleryItem> itemsToImport = _selectedItems;
            if (_capacityWarning != null)
            {
                var prompt = new ConfirmPromptWindow(this, "超出内置图库容量",
                    _capacityWarning + "请取消勾选超出容量的图片。", "继续导入", "终止");
                if (prompt.ShowDialog() != true) return;

                var trim = new ImportTrimWindow(this, _selectedItems, _builtInIds, _builtInSnapshot.Capacity);
                if (trim.ShowDialog() != true || trim.SelectedItems == null) return;
                itemsToImport = trim.SelectedItems;
                int trimmedNew = itemsToImport
                    .Where(i => !_builtInIds.Contains(i.Id))
                    .GroupBy(i => i.Id, StringComparer.OrdinalIgnoreCase)
                    .Count();
                if (trimmedNew <= 0)
                {
                    MessageBox.Show(this, "没有勾选任何新增编号，已取消导入。", "星布谷地外置图库管理",
                        MessageBoxButton.OK, MessageBoxImage.Information);
                    return;
                }
            }

            string builtInDir = LibraryPaths.GetBuiltInUidDir(_gameRoot, _uid);
            if (string.IsNullOrEmpty(builtInDir))
            {
                    MessageBox.Show(this, "无法定位内置图库目录。", "星布谷地外置图库管理",
                    MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            if (IsGameRunning())
            {
                var runningPrompt = new ConfirmPromptWindow(this, "游戏正在运行",
                    "检测到星布谷地正在运行。游戏可能会重写内置图库的 .cache / .tn 文件，导致导入后与原始文件不一致；建议先退出游戏再导入。\n\n仍然继续导入吗？",
                    "仍然导入", "取消");
                if (runningPrompt.ShowDialog() != true) return;
            }

            _busy = true;
            StartButton.IsEnabled = false;
            CancelButton.IsEnabled = false;
            ProgressPanel.Visibility = Visibility.Visible;
            OperationProgress.Maximum = Math.Max(1, itemsToImport.Count);
            OperationProgress.Value = 0;
            ProgressText.Text = "正在导入 0 / " + itemsToImport.Count + "…";
            try
            {
                var progress = new Progress<LibraryOperationProgress>(p =>
                {
                    OperationProgress.Maximum = Math.Max(1, p.Total);
                    OperationProgress.Value = p.Done;
                    ProgressText.Text = "正在导入 " + p.Done + " / " + p.Total + "…";
                });
                ImportToBuiltInResult result = await Task.Run(() =>
                {
                    var latest = LibraryScanner.ScanBuiltIn(_gameRoot, _uid);
                    if (!string.Equals(latest.UidDir, builtInDir, StringComparison.OrdinalIgnoreCase))
                        throw new InvalidOperationException("游戏目录已变化，请刷新图库。");
                    return LibraryTransferService.ImportToBuiltIn(itemsToImport, builtInDir,
                        latest.Ids, progress, CancellationToken.None, latest.Capacity);
                });
                Result = result;
                Completed = true;
                _busy = false;
                LogResult(result);
                ResultText.Text = "新增 " + result.ImportedIds + " 个编号，跳过重复 " +
                                  result.SkippedDuplicateIds + " 个，失败 " + result.FailedIds +
                                  " 个；按原始字节复制了 " + result.ImportedFiles + " 个附属文件（未解码、未缩放）。";
                if (result.Errors.Count > 0)
                    ResultText.Text += " 部分文件未能复制，详情见运行日志。";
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
                _log.Error("导入到内置图库失败：" + ex.Message);
                MessageBox.Show(this, "导入失败：\n\n" + ex.Message, "星布谷地外置图库管理",
                    MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        private void LogResult(ImportToBuiltInResult result)
        {
            if (result.FailedIds > 0 || result.Errors.Count > 0)
            {
                _log.Warning("导入到内置图库：新增 " + result.ImportedIds + " 个编号，跳过重复 " +
                             result.SkippedDuplicateIds + " 个，失败 " + result.FailedIds + " 个。");
                foreach (string error in result.Errors) _log.Error("导入：" + error);
            }
            else
            {
                _log.Success("导入到内置图库：新增 " + result.ImportedIds + " 个编号，跳过重复 " +
                             result.SkippedDuplicateIds + " 个；按原始字节复制了 " + result.ImportedFiles + " 个附属文件。");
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
            if (_busy) e.Cancel = true;
        }

        private static bool IsGameRunning()
        {
            try
            {
                return Process.GetProcessesByName("PetitPlanet").Length > 0;
            }
            catch (Exception)
            {
                return false;
            }
        }
    }
}
