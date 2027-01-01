using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using GalleryAssistant.Models;
using GalleryAssistant.Services;

namespace GalleryAssistant
{
    public partial class ExportToExternalWindow : Window
    {
        private readonly AppSettings _settings;
        private readonly string _uid;
        private readonly LogService _log;
        private readonly BuiltInLibrarySnapshot _builtInSnapshot;
        private readonly ExternalLibrarySnapshot _externalSnapshot;
        private bool _initializing = true;
        private bool _busy;
        private int _duplicateCount;
        private int _newCount;

        public ExportToExternalWindow(Window owner, AppSettings settings, string externalRoot, string gameRoot,
            string uid, LogService log)
        {
            InitializeComponent();
            if (owner != null) Owner = owner;
            _settings = settings ?? new AppSettings();
            _uid = uid;
            _log = log;
            _builtInSnapshot = LibraryScanner.ScanBuiltIn(gameRoot, uid);
            _externalSnapshot = LibraryScanner.ScanExternal(externalRoot, uid);
            _duplicateCount = _builtInSnapshot.Ids.Count(id => _externalSnapshot.Ids.Contains(id));
            _newCount = _builtInSnapshot.Count - _duplicateCount;

            BuiltInCountText.Text = _builtInSnapshot.Count.ToString();
            ExternalCountText.Text = _externalSnapshot.Count.ToString();
            DuplicateCountText.Text = _duplicateCount.ToString();
            NewCountText.Text = _newCount.ToString();
            DeleteModeNote.Text = "导出后删除内置数据时使用当前删除方式：" +
                                  (string.Equals(_settings.DeleteMode, "Permanent", StringComparison.OrdinalIgnoreCase)
                                      ? "永久删除（可在设置的「删除」中修改）。"
                                      : "移到回收站（可在设置的「删除」中修改）。");

            ScopeCombo.ItemsSource = new[] { "仅非重复", "全部导出" };
            CollisionCombo.ItemsSource = new[] { "跳过已存在", "覆盖已存在" };
            DeleteCombo.ItemsSource = new[] { "保留内置数据", "删除内置对应数据" };
            ScopeCombo.SelectedIndex = string.Equals(_settings.ExportScope, "All", StringComparison.OrdinalIgnoreCase)
                ? 1 : 0;
            CollisionCombo.SelectedIndex = _settings.ExportOverwrite ? 1 : 0;
            DeleteCombo.SelectedIndex = _settings.ExportDeleteBuiltIn ? 1 : 0;
            _initializing = false;
            UpdateOptionsUi();
            Loaded += (sender, args) => CancelButton.Focus();
        }

        public bool Completed { get; private set; }
        public ExportToExternalResult Result { get; private set; }

        private bool ExportAll { get { return ScopeCombo.SelectedIndex == 1; } }
        private bool Overwrite { get { return CollisionCombo.SelectedIndex == 1; } }
        private bool DeleteBuiltIn { get { return DeleteCombo.SelectedIndex == 1; } }

        private void Options_Changed(object sender, SelectionChangedEventArgs e)
        {
            if (_initializing) return;
            SaveOptions();
            UpdateOptionsUi();
        }

        private void SaveOptions()
        {
            _settings.ExportScope = ExportAll ? "All" : "OnlyNew";
            _settings.ExportOverwrite = Overwrite;
            _settings.ExportDeleteBuiltIn = DeleteBuiltIn;
            _settings.Save();
        }

        private void UpdateOptionsUi()
        {
            CollisionCombo.IsEnabled = ExportAll;
            bool duplicateRisk = ExportAll && Overwrite && _duplicateCount > 0;
            OverwriteWarningBox.Visibility = duplicateRisk ? Visibility.Visible : Visibility.Collapsed;

            int exportable = ExportAll ? _builtInSnapshot.Count : _newCount;
            int skipped = ExportAll ? _duplicateCount : 0;
            string mode = string.Equals(_settings.DeleteMode, "Permanent", StringComparison.OrdinalIgnoreCase)
                ? "永久删除" : "移到回收站";
            string plan;
            if (_builtInSnapshot.Count == 0)
            {
                plan = "内置图库没有可导出的编号。";
            }
            else if (ExportAll)
            {
                if (Overwrite)
                    plan = "将处理全部 " + _builtInSnapshot.Count + " 个编号，其中覆盖 " +
                           _duplicateCount + " 个已存在的编号。";
                else
                    plan = "将新增导出 " + _newCount + " 个编号，跳过 " + _duplicateCount + " 个已存在的编号。";
            }
            else
            {
                plan = "只处理外置图库没有的编号：将新增导出 " + _newCount + " 个编号。";
            }
            if (DeleteBuiltIn)
            {
                plan += " 导出完成后，将删除范围内且外置文件完整的内置数据（包括因重复而跳过的编号），删除方式：" +
                        mode + "。";
            }
            PlanText.Text = plan;

            bool canStart = _builtInSnapshot.Count > 0;
            if (ExportAll)
            {
                if (!Overwrite && _duplicateCount == _builtInSnapshot.Count && !DeleteBuiltIn) canStart = false;
            }
            else
            {
                canStart = canStart && _newCount > 0;
            }
            StartButton.IsEnabled = canStart;
        }

        private async void Start_Click(object sender, RoutedEventArgs e)
        {
            if (_busy) return;
            SaveOptions();
            if (!StartButton.IsEnabled) return;

            var options = new ExportToExternalOptions
            {
                ExportAll = ExportAll,
                Overwrite = Overwrite,
                DeleteBuiltIn = DeleteBuiltIn,
                DeleteMode = _settings.DeleteMode
            };

            if ((ExportAll && Overwrite && _duplicateCount > 0) || DeleteBuiltIn)
            {
                string mode = string.Equals(_settings.DeleteMode, "Permanent", StringComparison.OrdinalIgnoreCase)
                    ? "永久删除" : "移到回收站";
                string message = "";
                if (ExportAll && Overwrite)
                    message += "覆盖将替换外置同编号的 .cache / .tn / .up 和解码图片；内置图片通常清晰度较低。\n\n";
                if (DeleteBuiltIn)
                    message += "完成后将删除范围内且外置文件完整的内置编号数据；因重复而跳过的编号也会一起删除。" +
                               "导出失败或外置文件不完整的编号会保留。删除方式：" + mode + "。\n\n";
                message += "是否继续导出？";
                var prompt = new ConfirmPromptWindow(this, "确认导出设置", message, "继续导出", "取消");
                if (prompt.ShowDialog() != true) return;
            }

            _busy = true;
            StartButton.IsEnabled = false;
            CancelButton.IsEnabled = false;
            ScopeCombo.IsEnabled = false;
            CollisionCombo.IsEnabled = false;
            DeleteCombo.IsEnabled = false;
            ProgressPanel.Visibility = Visibility.Visible;
            OperationProgress.Maximum = Math.Max(1, _builtInSnapshot.Entries.Count);
            OperationProgress.Value = 0;
            ProgressText.Text = "正在导出…";
            try
            {
                var progress = new Progress<LibraryOperationProgress>(p =>
                {
                    OperationProgress.Maximum = Math.Max(1, p.Total);
                    OperationProgress.Value = p.Done;
                    ProgressText.Text = string.IsNullOrEmpty(p.Message) ? "正在导出…" : p.Message;
                });
                ExportToExternalResult result = await Task.Run(() =>
                    LibraryTransferService.ExportToExternal(_builtInSnapshot, _externalSnapshot, _uid,
                        options, progress, CancellationToken.None));
                Result = result;
                Completed = true;
                _busy = false;
                LogResult(result);
                string text = "新增导出 " + result.ExportedIds + " 个编号，覆盖 " +
                              result.OverwrittenIds + " 个，跳过重复 " + result.SkippedDuplicateIds +
                              " 个，失败 " + result.FailedIds + " 个。";
                if (result.DeletedBuiltInIds > 0)
                    text += " 已删除内置 " + result.DeletedBuiltInIds + " 个编号的 " +
                            result.DeletedBuiltInFiles + " 个文件。";
                if (result.IncompleteExternalIds.Count > 0 || result.Errors.Count > 0)
                    text += " 部分编号未导出完整，详情见运行日志。";
                ResultText.Text = text;
                FormRoot.Visibility = Visibility.Collapsed;
                ResultOverlay.Visibility = Visibility.Visible;
                ResultDoneButton.Focus();
            }
            catch (Exception ex)
            {
                _busy = false;
                StartButton.IsEnabled = true;
                CancelButton.IsEnabled = true;
                ScopeCombo.IsEnabled = true;
                CollisionCombo.IsEnabled = ExportAll;
                DeleteCombo.IsEnabled = true;
                ProgressPanel.Visibility = Visibility.Collapsed;
                _log.Error("导出到外置图库失败：" + ex.Message);
            MessageBox.Show(this, "导出失败：\n\n" + ex.Message, "星布谷地外置图库管理",
                    MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        private void LogResult(ExportToExternalResult result)
        {
            if (result.FailedIds > 0 || result.Errors.Count > 0 || result.IncompleteExternalIds.Count > 0)
            {
                _log.Warning("导出到外置图库：新增 " + result.ExportedIds + " 个，覆盖 " +
                             result.OverwrittenIds + " 个，跳过 " + result.SkippedDuplicateIds +
                             " 个，失败 " + result.FailedIds + " 个。");
                foreach (string error in result.Errors) _log.Error("导出：" + error);
            }
            else
            {
                string message = "导出到外置图库：新增 " + result.ExportedIds + " 个，覆盖 " +
                                 result.OverwrittenIds + " 个，跳过重复 " + result.SkippedDuplicateIds + " 个";
                if (result.DeletedBuiltInIds > 0)
                    message += "；删除内置 " + result.DeletedBuiltInIds + " 个编号（" +
                               result.DeletedBuiltInFiles + " 个文件）";
                _log.Success(message + "。");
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
    }
}
