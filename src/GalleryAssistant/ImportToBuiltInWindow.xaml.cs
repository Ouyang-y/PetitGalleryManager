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
        private int _remaining;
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
            _remaining = Math.Max(0, 100 - _builtInSnapshot.Count);
            _duplicateCount = _selectedItems.Count(i => _builtInIds.Contains(i.Id));
            _newCount = _selectedItems.Count - _duplicateCount;

            SelectedCountText.Text = _selectedItems.Count.ToString();
            BuiltInCountText.Text = _builtInSnapshot.Count + " / 100";
            RemainingCountText.Text = _remaining.ToString();
            DuplicateCountText.Text = _duplicateCount.ToString();
            NewCountText.Text = _newCount.ToString();

            bool full = _builtInSnapshot.Count >= 100;
            string warning = null;
            if (full)
            {
                warning = "内置图库已有 " + _builtInSnapshot.Count +
                          " 个编号（上限 100），禁止导入。即使所选编号全部已存在于内置图库，也不能执行导入。";
            }
            else if (_newCount == 0)
            {
                warning = "所选编号全部已存在于内置图库，没有新增编号需要导入。";
            }
            else if (_newCount > _remaining)
            {
                warning = "本次新增 " + _newCount + " 个编号，但内置图库只剩 " + _remaining +
                          " 个位置，超出 " + (_newCount - _remaining) +
                          " 个。继续导入时需要先取消勾选多出的新增图片。";
            }
            WarningBox.Visibility = string.IsNullOrEmpty(warning) ? Visibility.Collapsed : Visibility.Visible;
            WarningText.Text = warning ?? string.Empty;

            bool canStart = !full && _newCount > 0;
            StartButton.IsEnabled = canStart;
            StartButton.Content = (_newCount > _remaining && !full) ? "继续导入…" : "开始导入";
        }

        private async void Start_Click(object sender, RoutedEventArgs e)
        {
            if (_busy) return;
            // Re-read the built-in folder so the 100-id rule is enforced on current data.
            RefreshBuiltInState();
            if (_builtInSnapshot.Count >= 100 || _newCount == 0)
            {
                return;
            }

            List<GalleryItem> itemsToImport = _selectedItems;
            if (_newCount > _remaining)
            {
                var prompt = new ConfirmPromptWindow(this, "超出内置图库容量",
                    "本次选中有 " + _newCount + " 个内置图库没有的编号，但内置图库只剩 " + _remaining +
                    " 个位置，超出 " + (_newCount - _remaining) +
                    " 个。\n\n继续导入会选择需要取消勾选的图片；终止则不会修改任何文件。",
                    "继续导入", "终止");
                if (prompt.ShowDialog() != true) return;

                var trim = new ImportTrimWindow(this, _selectedItems, _builtInIds, _remaining);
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
                if (trimmedNew > _remaining)
                {
                    MessageBox.Show(this, "仍有 " + (trimmedNew - _remaining) + " 张新增图片超出内置容量，请重新选择。",
                        "星布谷地外置图库管理", MessageBoxButton.OK, MessageBoxImage.Information);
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
                    LibraryTransferService.ImportToBuiltIn(itemsToImport, builtInDir,
                        new HashSet<string>(_builtInIds, StringComparer.OrdinalIgnoreCase),
                        progress, CancellationToken.None));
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
