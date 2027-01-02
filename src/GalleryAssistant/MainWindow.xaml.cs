using System;
using System.Collections.Generic;
using System.Collections.Specialized;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using GalleryAssistant.Controls;
using GalleryAssistant.Models;
using GalleryAssistant.Services;
using GalleryAssistant.ViewModels;
using WinForms = System.Windows.Forms;

namespace GalleryAssistant
{
    public partial class MainWindow : Window
    {
        private readonly AppSettings _settings;
        private readonly LogService _log;
        private readonly MainViewModel _vm;
        private readonly ThumbnailService _thumbnails;
        private readonly DispatcherTimer _thumbSizeTimer;
        private readonly Dictionary<GalleryItem, CancellationTokenSource> _pendingThumbnails =
            new Dictionary<GalleryItem, CancellationTokenSource>();
        private readonly HashSet<GalleryItem> _realizedItems = new HashSet<GalleryItem>();

        private CancellationTokenSource _loadCts;
        private CancellationTokenSource _thumbCts;
        private BuiltInPreviewCache _previewCache;
        private int _loadVersion;
        private int _thumbnailGeneration;
        private string _lastLoadedUid;
        private string _currentPage = "library";
        private GalleryItem _anchorItem;
        private bool _initialized;
        private bool _suppressUidEvents = true;
        private bool _suppressRadioEvents;
        private bool _isClosing;

        public MainWindow()
        {
            InitializeComponent();
            _settings = AppSettings.Load();
            _log = new LogService(Dispatcher);
            _vm = new MainViewModel(_settings, _log);
            DataContext = _vm;
            _thumbnails = new ThumbnailService();
            _thumbCts = new CancellationTokenSource();
            _thumbSizeTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(260) };
            _thumbSizeTimer.Tick += ThumbSizeTimer_Tick;

            ApplyWindowBounds();
            ThemeService.Apply(_settings.ThemeMode);
            InitializeControls();

            _log.Entries.CollectionChanged += Logs_CollectionChanged;
            _vm.PropertyChanged += Vm_PropertyChanged;
            Activated += Window_Activated;

            _suppressUidEvents = false;
            _initialized = true;
            UpdateNavigationState();
        }

        private void ApplyWindowBounds()
        {
            if (_settings.HasWindowBounds && _settings.WindowWidth >= 800 && _settings.WindowHeight >= 500)
            {
                var saved = new Rect(_settings.WindowLeft, _settings.WindowTop,
                    Math.Max(MinWidth, _settings.WindowWidth), Math.Max(MinHeight, _settings.WindowHeight));
                var virtualScreen = new Rect(SystemParameters.VirtualScreenLeft, SystemParameters.VirtualScreenTop,
                    SystemParameters.VirtualScreenWidth, SystemParameters.VirtualScreenHeight);
                if (saved.IntersectsWith(virtualScreen))
                {
                    WindowStartupLocation = WindowStartupLocation.Manual;
                    Left = saved.Left;
                    Top = saved.Top;
                    Width = saved.Width;
                    Height = saved.Height;
                }
            }
            if (_settings.WindowMaximized) WindowState = WindowState.Maximized;
        }

        private void InitializeControls()
        {
            _suppressRadioEvents = true;
            try
            {
                DisplayOriginalRadio.IsChecked = _vm.DisplayKind == ImageKind.Original;
                DisplayThumbnailRadio.IsChecked = _vm.DisplayKind == ImageKind.Thumbnail;
                DisplayPreviewRadio.IsChecked = _vm.DisplayKind == ImageKind.Preview;
                SortDescRadio.IsChecked = _vm.SortDescending;
                SortAscRadio.IsChecked = !_vm.SortDescending;
                ExternalFilterAllRadio.IsChecked = true;
                CleanupFilterAllRadio.IsChecked = true;
                LogPanel.Visibility = _settings.LogExpanded ? Visibility.Visible : Visibility.Collapsed;
                UpdateThemeControlsAndIcon();
                UpdateDeleteModeControls();
            }
            finally
            {
                _suppressRadioEvents = false;
            }
        }

        private async void Window_Loaded(object sender, RoutedEventArgs e)
        {
            await InitializeAsync();
        }

        private async Task InitializeAsync()
        {
            RefreshUidsInternal();
            _settings.Save();
            if (IsConfigured)
            {
                await LoadCurrentAsync();
            }
            else
            {
                EnterSetupMode();
            }
            UpdateNavigationState();
        }

        private bool IsConfigured
        {
            get
            {
                return !string.IsNullOrEmpty(_vm.SelectedUid) &&
                       !string.IsNullOrWhiteSpace(_vm.ExternalRoot) &&
                       Directory.Exists(_vm.ExternalRoot) &&
                       LibraryPaths.IsValidGameRoot(_vm.GameRoot);
            }
        }

        private void RefreshUidsInternal()
        {
            bool previousSuppress = _suppressUidEvents;
            _suppressUidEvents = true;
            try
            {
                string previousUid = _vm.SelectedUid;
                List<string> uids = LibraryPaths.GetAvailableUids(_vm.ExternalRoot, _vm.GameRoot);
                string desired = !string.IsNullOrEmpty(previousUid) &&
                                 uids.Contains(previousUid, StringComparer.OrdinalIgnoreCase)
                    ? previousUid
                    : uids.FirstOrDefault();
                _vm.SetUids(uids);
                if (!string.Equals(_vm.SelectedUid, desired, StringComparison.OrdinalIgnoreCase))
                {
                    _vm.SelectedUid = desired;
                }
                _settings.SelectedUid = _vm.SelectedUid;
            }
            finally
            {
                _suppressUidEvents = previousSuppress;
            }
            UpdateSetupHint();
            UpdateNavigationState();
        }

        private void UpdateSetupHint()
        {
            bool externalReady = !string.IsNullOrWhiteSpace(_vm.ExternalRoot) && Directory.Exists(_vm.ExternalRoot);
            bool gameReady = LibraryPaths.IsValidGameRoot(_vm.GameRoot);
            if (!externalReady && !gameReady)
                SetupUidHintText.Text = "请选择上面两个目录；选择后会自动扫描 UID。";
            else if (!externalReady)
                SetupUidHintText.Text = "还需要选择外置图库根目录。";
            else if (!gameReady)
                SetupUidHintText.Text = "还需要选择游戏根目录。";
            else if (!_vm.HasUids)
                SetupUidHintText.Text = "还没有找到 UID 文件夹。请确认游戏目录中有 PhData\\<UID>，或外置根目录下已有 UID 子目录。";
            else
                SetupUidHintText.Text = "已找到 " + _vm.Uids.Count + " 个 UID。选择后会记住，两个目录就绪后会自动进入图库。";
        }

        private void EnterSetupMode()
        {
            if (_isClosing) return;
            CancelLoad();
            _vm.IsLoading = false;
            ClearPreviewCache();
            _vm.ClearData();
            _vm.IsSetupMode = true;
            SetupPanel.Visibility = Visibility.Visible;
            LibraryPanel.Visibility = Visibility.Collapsed;
            _thumbnails.Clear();
            UpdateSetupHint();
            UpdateNavigationState();
            if (_currentPage == "cleanup") NavigateTo("library");
        }

        private void CancelLoad()
        {
            _loadVersion++;
            if (_loadCts != null)
            {
                try { _loadCts.Cancel(); } catch (Exception) { }
                _loadCts = null;
            }
            CancelThumbnailWork(true);
        }

        private async Task RefreshAndReloadAsync()
        {
            _settings.Save();
            RefreshUidsInternal();
            if (IsConfigured)
            {
                await LoadCurrentAsync();
            }
            else
            {
                EnterSetupMode();
            }
            UpdateNavigationState();
        }

        private async Task LoadCurrentAsync()
        {
            if (_isClosing) return;
            if (!IsConfigured)
            {
                EnterSetupMode();
                return;
            }

            string uid = _vm.SelectedUid;
            string externalRoot = _vm.ExternalRoot;
            string gameRoot = _vm.GameRoot;
            if (!string.Equals(_lastLoadedUid, uid, StringComparison.OrdinalIgnoreCase))
            {
                _vm.AlbumFilter = 0;
                _vm.SearchText = string.Empty;
            }

            _vm.IsSetupMode = false;
            SetupPanel.Visibility = Visibility.Collapsed;
            LibraryPanel.Visibility = Visibility.Visible;

            _loadVersion++;
            int version = _loadVersion;
            if (_loadCts != null)
            {
                try { _loadCts.Cancel(); } catch (Exception) { }
            }
            _loadCts = new CancellationTokenSource();
            CancellationToken token = _loadCts.Token;
            CancelThumbnailWork(true);
            _thumbnails.Clear();

            ClearPreviewCache();
            _vm.ClearData();
            _vm.LoadingMessage = "正在读取 UID " + uid + " 的图库…";
            _vm.LoadingProgress = 0;
            _vm.IsLoadingIndeterminate = true;
            _vm.IsLoading = true;
            StatusText.Text = "正在读取 UID " + uid + "…";

            var progress = new Progress<LibraryLoadProgress>(p =>
            {
                if (version != _loadVersion || !_vm.IsLoading) return;
                _vm.LoadingMessage = p.Message;
                _vm.IsLoadingIndeterminate = p.Total <= 0;
                if (p.Total > 0) _vm.LoadingProgress = 100.0 * p.Done / p.Total;
            });

            try
            {
                LoadResult result = await Task.Run(() =>
                {
                    if (LibraryPaths.IsSameOrInsideFolder(externalRoot, gameRoot) ||
                        LibraryPaths.IsSameOrInsideFolder(LibraryPaths.GetExternalUidDir(externalRoot, uid), gameRoot))
                        throw new IOException("外置图库不能位于游戏目录内，请重新选择外置目录。");
                    BuiltInLibrarySnapshot builtIn = LibraryScanner.ScanBuiltIn(gameRoot, uid);
                    ExternalLibrarySnapshot external = LibraryService.LoadExternal(externalRoot, uid,
                        (message, level) => _log.Add(level, message), progress, token);
                    LibraryScanner.ApplyBuiltInFlags(external, builtIn);
                    return new LoadResult { BuiltIn = builtIn, External = external };
                }, token);

                if (version != _loadVersion) return;
                _vm.SetData(result.External, result.BuiltIn);
                _lastLoadedUid = uid;
                _vm.IsLoading = false;
                _vm.LoadingProgress = 100;

                LibraryCounts counts = LibraryCountHelper.Combine(result.BuiltIn.Ids, result.External.Ids);
                string summary = "UID " + uid + " 已加载：内置 " + counts.BuiltIn + "，外置 " +
                                 counts.External + "，总数 " + counts.Total + "。";
                _log.Success(summary);
                _log.Success(result.BuiltIn.Capacity.Summary);
                StatusText.Text = "UID " + uid + " · 内置 " + counts.BuiltIn + " · 外置 " +
                                  counts.External + " · 总数 " + counts.Total;
                UpdateNavigationState();
                _ = ScrollItemsToTopAsync();
            }
            catch (OperationCanceledException)
            {
                if (version == _loadVersion) _vm.IsLoading = false;
            }
            catch (Exception ex)
            {
                if (version != _loadVersion) return;
                _vm.IsLoading = false;
                _log.Error("读取图库失败：" + ex.Message);
                StatusText.Text = "读取失败，请查看运行日志";
                MessageBox.Show(this,
                    "读取图库失败：\n\n" + ex.Message + "\n\n请到设置检查目录，或查看运行日志。",
                    "星布谷地外置图库管理", MessageBoxButton.OK, MessageBoxImage.Warning);
            }
            finally
            {
                if (_loadCts != null && version == _loadVersion)
                {
                    _loadCts.Dispose();
                    _loadCts = null;
                }
            }
        }

        private sealed class LoadResult
        {
            public ExternalLibrarySnapshot External { get; set; }
            public BuiltInLibrarySnapshot BuiltIn { get; set; }
        }

        private void UpdateNavigationState()
        {
            bool configured = IsConfigured;
            NavCleanupRadio.IsEnabled = configured;
            if (!configured && _currentPage == "cleanup")
            {
                NavigateTo("library");
            }
        }

        private void NavigateTo(string page)
        {
            if (page == "cleanup" && !IsConfigured) page = "library";
            _suppressRadioEvents = true;
            try
            {
                if (page == "library") NavLibraryRadio.IsChecked = true;
                else if (page == "cleanup") NavCleanupRadio.IsChecked = true;
                else if (page == "settings") NavSettingsRadio.IsChecked = true;
            }
            finally
            {
                _suppressRadioEvents = false;
            }
            ShowPage(page);
        }

        private void ShowPage(string page)
        {
            _currentPage = page;
            GalleryControls.IsEnabled = page != "settings";
            LibraryPage.Visibility = page == "library" ? Visibility.Visible : Visibility.Collapsed;
            CleanupPage.Visibility = page == "cleanup" ? Visibility.Visible : Visibility.Collapsed;
            SettingsPage.Visibility = page == "settings" ? Visibility.Visible : Visibility.Collapsed;
            if (page == "settings")
            {
                UpdateThemeControlsAndIcon();
                UpdateDeleteModeControls();
                _vm.NotifyDeleteCompletionPromptSettingChanged();
            }
            if (page == "library" && !IsConfigured)
            {
                // Visibility of the setup/library panels is maintained by the mode methods.
                SetupPanel.Visibility = Visibility.Visible;
                LibraryPanel.Visibility = Visibility.Collapsed;
            }
        }

        private void Nav_Checked(object sender, RoutedEventArgs e)
        {
            if (!_initialized || _suppressRadioEvents) return;
            var radio = sender as RadioButton;
            if (radio == null || radio.Tag == null) return;
            string page = radio.Tag.ToString();
            if (page == "cleanup" && !IsConfigured) return;
            ShowPage(page);
        }

        // ---------------- Folders / UID ----------------

        private string ShowFolderPicker(string description, string initialPath, bool allowNewFolder)
        {
            using (var dialog = new WinForms.FolderBrowserDialog())
            {
                dialog.Description = description;
                dialog.ShowNewFolderButton = allowNewFolder;
                if (!string.IsNullOrWhiteSpace(initialPath) && Directory.Exists(initialPath))
                    dialog.SelectedPath = initialPath;
                var owner = new WindowHandle(new WindowInteropHelper(this).Handle);
                return dialog.ShowDialog(owner) == WinForms.DialogResult.OK ? dialog.SelectedPath : null;
            }
        }

        private async void PickExternalFolder_Click(object sender, RoutedEventArgs e)
        {
            string picked = ShowFolderPicker("选择外置图库根目录", _vm.ExternalRoot, true);
            if (string.IsNullOrWhiteSpace(picked)) return;
            try
            {
                _vm.ExternalRoot = LibraryPaths.NormalizeFolder(picked);
                await RefreshAndReloadAsync();
            }
            catch (Exception ex)
            {
                _log.Error("设置外置图库目录失败：" + ex.Message);
            }
        }

        private async void PickGameFolder_Click(object sender, RoutedEventArgs e)
        {
            string picked = ShowFolderPicker("选择 PetitPlanet Game 文件夹（包含 PetitPlanet_Data\\Persistent\\PhData）",
                _vm.GameRoot, false);
            if (string.IsNullOrWhiteSpace(picked)) return;
            string normalized;
            try { normalized = LibraryPaths.NormalizeFolder(picked); }
            catch (Exception ex)
            {
                _log.Error("设置游戏根目录失败：" + ex.Message);
                return;
            }
            if (!LibraryPaths.IsValidGameRoot(normalized))
            {
                MessageBox.Show(this,
                    "没有在该目录找到 PetitPlanet_Data\\Persistent\\PhData。\n\n请选择 PetitPlanet Game 文件夹。",
                    "星布谷地外置图库管理", MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }
            _vm.GameRoot = normalized;
            await RefreshAndReloadAsync();
        }

        private void OpenExternalFolder_Click(object sender, RoutedEventArgs e)
        {
            string path = LibraryPaths.GetExternalUidDir(_vm.ExternalRoot, _vm.SelectedUid);
            if (string.IsNullOrEmpty(path) || !Directory.Exists(path))
                path = _vm.ExternalRoot;
            OpenFolder(path);
        }

        private void OpenGameFolder_Click(object sender, RoutedEventArgs e)
        {
            string path = LibraryPaths.GetBuiltInUidDir(_vm.GameRoot, _vm.SelectedUid);
            if (string.IsNullOrEmpty(path) || !Directory.Exists(path))
                path = LibraryPaths.GetPhDataDir(_vm.GameRoot);
            if (string.IsNullOrEmpty(path) || !Directory.Exists(path))
                path = _vm.GameRoot;
            OpenFolder(path);
        }

        private void OpenFolder(string path)
        {
            if (string.IsNullOrEmpty(path) || !Directory.Exists(path))
            {
                _log.Warning("目录不存在：" + (path ?? "未选择目录"));
                return;
            }
            try
            {
                Process.Start(new ProcessStartInfo { FileName = path, UseShellExecute = true });
            }
            catch (Exception ex)
            {
                _log.Error("打开目录失败：" + ex.Message);
            }
        }

        private async void RefreshUids_Click(object sender, RoutedEventArgs e)
        {
            await RefreshAndReloadAsync();
        }

        private async void Refresh_Click(object sender, RoutedEventArgs e)
        {
            await RefreshAndReloadAsync();
        }

        // ---------------- Thumbnails ----------------

        private void CancelThumbnailWork(bool clearRealized)
        {
            _thumbnailGeneration++;
            if (_thumbCts != null)
            {
                try { _thumbCts.Cancel(); } catch (Exception) { }
                try { _thumbCts.Dispose(); } catch (Exception) { }
                _thumbCts = null;
            }
            _thumbCts = new CancellationTokenSource();
            foreach (GalleryItem item in _realizedItems)
            {
                item.ThumbnailRequestVersion++;
                item.IsThumbnailLoading = false;
                item.Thumbnail = null;
                item.ThumbnailBadge = null;
                item.ThumbnailError = null;
            }
            if (clearRealized) _realizedItems.Clear();
        }

        private int ThumbDecodeWidth
        {
            get { return Math.Max(360, _vm.ThumbSize * 2); }
        }

        private async void Card_Loaded(object sender, RoutedEventArgs e)
        {
            var element = sender as FrameworkElement;
            var item = element != null ? element.DataContext as GalleryItem : null;
            if (item == null || _isClosing) return;
            _realizedItems.Add(item);
            await EnsureThumbnailAsync(item);
        }

        private void Card_Unloaded(object sender, RoutedEventArgs e)
        {
            var element = sender as FrameworkElement;
            var item = element != null ? element.DataContext as GalleryItem : null;
            if (item == null) return;
            _realizedItems.Remove(item);
            if (_pendingThumbnails.TryGetValue(item, out var pending)) pending.Cancel();
            item.ThumbnailRequestVersion++;
            item.IsThumbnailLoading = false;
            item.Thumbnail = null;
            item.ThumbnailBadge = null;
            item.ThumbnailError = null;
        }

        private async Task EnsureThumbnailAsync(GalleryItem item)
        {
            if (item == null || item.HasLoadedThumbnail || item.IsThumbnailLoading) return;
            if (!_realizedItems.Contains(item) || _isClosing) return;

            int requestVersion = ++item.ThumbnailRequestVersion;
            int generation = _thumbnailGeneration;
            if (item.IsCleanup && !item.HasAnyImage) return;
            ImageKind requested = item.IsCleanup ? ImageKind.Thumbnail : _vm.DisplayKind;
            ThumbnailResult cached = _thumbnails.TryGetCached(item, requested);
            if (cached != null)
            {
                ApplyThumbnail(item, cached, requested, requestVersion);
                return;
            }

            CancellationToken token = _thumbCts != null ? _thumbCts.Token : CancellationToken.None;
            var request = CancellationTokenSource.CreateLinkedTokenSource(token);
            _pendingThumbnails[item] = request;
            item.IsThumbnailLoading = true;
            item.ThumbnailError = null;
            try
            {
                ThumbnailResult result = await _thumbnails.LoadAsync(item, requested, ThumbDecodeWidth, request.Token);
                if (requestVersion != item.ThumbnailRequestVersion || generation != _thumbnailGeneration) return;
                if (result.Image != null)
                {
                    ApplyThumbnail(item, result, requested, requestVersion);
                }
                else
                {
                    item.ThumbnailError = string.IsNullOrEmpty(result.Error) ? "无法读取图片" : result.Error;
                }
            }
            catch (OperationCanceledException)
            {
            }
            catch (Exception ex)
            {
                if (requestVersion == item.ThumbnailRequestVersion)
                    item.ThumbnailError = "读取失败：" + ex.Message;
            }
            finally
            {
                if (_pendingThumbnails.TryGetValue(item, out var current) && current == request)
                    _pendingThumbnails.Remove(item);
                request.Dispose();
                if (requestVersion == item.ThumbnailRequestVersion) item.IsThumbnailLoading = false;
            }
        }

        private static void ApplyThumbnail(GalleryItem item, ThumbnailResult result, ImageKind requested,
            int requestVersion)
        {
            if (requestVersion != item.ThumbnailRequestVersion) return;
            item.Thumbnail = result.Image;
            item.DisplayedSourceName = result.Kind.HasValue
                ? ImageKindInfo.DisplayName(result.Kind.Value)
                : ImageKindInfo.DisplayName(requested);
            item.ThumbnailBadge = result.IsFallback ? "缺" + ImageKindInfo.DisplayName(requested) : null;
            item.ThumbnailError = null;
        }

        private async Task ReloadThumbnailsAsync(bool clearCache)
        {
            _thumbnailGeneration++;
            if (_thumbCts != null)
            {
                try { _thumbCts.Cancel(); } catch (Exception) { }
                try { _thumbCts.Dispose(); } catch (Exception) { }
            }
            _thumbCts = new CancellationTokenSource();
            if (clearCache) _thumbnails.Clear();
            List<GalleryItem> items = _realizedItems.ToList();
            foreach (GalleryItem item in items)
            {
                item.ThumbnailRequestVersion++;
                item.IsThumbnailLoading = false;
                item.Thumbnail = null;
                item.ThumbnailBadge = null;
                item.ThumbnailError = null;
            }
            await Task.WhenAll(items.Select(EnsureThumbnailAsync));
        }

        private void ThumbSizeTimer_Tick(object sender, EventArgs e)
        {
            _thumbSizeTimer.Stop();
            _ = ReloadThumbnailsAsync(true);
        }

        private void Display_Checked(object sender, RoutedEventArgs e)
        {
            if (!_initialized || _suppressRadioEvents) return;
            var radio = sender as RadioButton;
            if (radio == null || radio.Tag == null) return;
            ImageKind kind;
            if (!Enum.TryParse(radio.Tag.ToString(), true, out kind)) return;
            if (_vm.DisplayKind == kind) return;
            _vm.DisplayKind = kind;
        }

        private void Sort_Checked(object sender, RoutedEventArgs e)
        {
            if (!_initialized || _suppressRadioEvents) return;
            var radio = sender as RadioButton;
            if (radio == null || radio.Tag == null) return;
            bool descending = string.Equals(radio.Tag.ToString(), "Desc", StringComparison.OrdinalIgnoreCase);
            if (_vm.SortDescending != descending) _vm.SortDescending = descending;
        }

        private void CleanupFilter_Checked(object sender, RoutedEventArgs e)
        {
            if (!_initialized || _suppressRadioEvents) return;
            var radio = sender as RadioButton;
            if (radio == null || radio.Tag == null) return;
            _vm.SetCleanupFilter(radio.Tag.ToString());
        }

        private void ExternalFilter_Checked(object sender, RoutedEventArgs e)
        {
            if (!_initialized || _suppressRadioEvents) return;
            var radio = sender as RadioButton;
            if (radio == null || radio.Tag == null) return;
            _vm.SetExternalBuiltInFilter(radio.Tag.ToString());
        }

        private void Vm_PropertyChanged(object sender, PropertyChangedEventArgs e)
        {
            if (!_initialized) return;
            switch (e.PropertyName)
            {
                case "SelectedUid":
                    if (_suppressUidEvents) return;
                    _settings.Save();
                    UpdateSetupHint();
                    if (IsConfigured) _ = LoadCurrentAsync();
                    else EnterSetupMode();
                    break;
                case "DisplayKind":
                    if (_suppressRadioEvents) return;
                    _settings.Save();
                    _ = ReloadThumbnailsAsync(false);
                    break;
                case "ThumbSize":
                    _thumbSizeTimer.Stop();
                    if (_vm.DisplayKind != ImageKind.Thumbnail) _thumbSizeTimer.Start();
                    break;
                case "SearchText":
                case "SortDescending":
                    _anchorItem = null;
                    _ = ScrollItemsToTopAsync();
                    break;
            }
        }

        // ---------------- Selection ----------------

        private void SetAlbum_Click(object sender, RoutedEventArgs e)
        {
            var menu = (MenuItem)sender;
            if (!(menu.DataContext is GalleryItem item) || !_vm.CanRefresh || item.Uid != _vm.SelectedUid) return;
            if (!Enum.TryParse(menu.Tag.ToString(), out AlbumKind kind)) return;
            try
            {
                AlbumLabels.Save(item.Uid, item.Id, kind);
                _vm.UpdateAlbum(item.Id, kind);
                StatusText.Text = item.AlbumTitle + " · 仅更新本机标签";
            }
            catch (Exception ex) { MessageBox.Show(this, ex.Message, "保存相册标签失败"); }
        }

        private void Card_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            var card = sender as FrameworkElement;
            var item = card != null ? card.DataContext as GalleryItem : null;
            if (item == null) return;
            var source = e.OriginalSource as DependencyObject;
            if (FindAncestor<ButtonBase>(source) != null) return;

            if (e.ClickCount == 2)
            {
                OpenViewer(item);
                e.Handled = true;
                return;
            }
            if (e.ClickCount != 1) return;

            SelectFromClick(card, item, (Keyboard.Modifiers & ModifierKeys.Shift) != 0);
            e.Handled = true;
        }

        private void Card_KeyDown(object sender, KeyEventArgs e)
        {
            var card = sender as FrameworkElement;
            var item = card != null ? card.DataContext as GalleryItem : null;
            if (item == null) return;
            if (e.Key == Key.Space)
            {
                SelectFromClick(card, item, (Keyboard.Modifiers & ModifierKeys.Shift) != 0);
                e.Handled = true;
            }
            else if (e.Key == Key.Enter)
            {
                OpenViewer(item);
                e.Handled = true;
            }
        }

        private void SelectFromClick(FrameworkElement card, GalleryItem item, bool shift)
        {
            List<GalleryItem> visible = (item.IsCleanup ? _vm.CleanupVisibleItems : _vm.VisibleItems).ToList();
            int index = visible.IndexOf(item);
            int anchorIndex = _anchorItem != null ? visible.IndexOf(_anchorItem) : -1;
            if (shift && anchorIndex >= 0 && index >= 0)
            {
                bool select = !item.IsSelected;
                int lo = Math.Min(anchorIndex, index);
                int hi = Math.Max(anchorIndex, index);
                for (int i = lo; i <= hi; i++) visible[i].IsSelected = select;
            }
            else
            {
                item.IsSelected = !item.IsSelected;
            }
            _anchorItem = item;
            if (card != null) card.Focus();
        }

        private void PreviewButton_Click(object sender, RoutedEventArgs e)
        {
            var button = sender as FrameworkElement;
            var item = button != null ? button.DataContext as GalleryItem : null;
            if (item != null) OpenViewer(item);
            e.Handled = true;
        }

        private void OpenViewer(GalleryItem item)
        {
            if (!item.HasAnyImage) return;
            List<GalleryItem> items = (item.IsCleanup ? _vm.CleanupVisibleItems : _vm.VisibleItems)
                .Where(i => i.HasAnyImage).ToList();
            int index = items.IndexOf(item);
            if (index < 0) return;
            var viewer = new ViewerWindow(items, index, ImageKind.Preview) { Owner = this };
            viewer.ShowDialog();
        }

        private void ContentHost_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            var source = e.OriginalSource as DependencyObject;
            if (source == null) return;
            if (FindAncestorByName(source, "Card") != null) return;
            if (FindAncestor<ScrollBar>(source) != null) return;
            if (FindAncestor<ButtonBase>(source) != null) return;
            if (_currentPage == "cleanup") _vm.ClearCleanupSelection();
            else _vm.ClearSelection();
            _anchorItem = null;
        }

        private void SelectAll_Click(object sender, RoutedEventArgs e)
        {
            _vm.SelectAllVisible();
            _anchorItem = null;
        }

        private void InvertSelection_Click(object sender, RoutedEventArgs e)
        {
            _vm.InvertVisibleSelection();
            _anchorItem = null;
        }

        private void ClearSelection_Click(object sender, RoutedEventArgs e)
        {
            _vm.ClearSelection();
            _anchorItem = null;
        }

        private void ClearPreviewCache()
        {
            _previewCache?.Dispose();
            _previewCache = null;
        }

        private async void PreviewBuiltIn_Click(object sender, RoutedEventArgs e)
        {
            var library = _vm.BuiltInData;
            if (library == null || !_vm.CanLoadPreviews) return;
            int count = library.Entries.Count(i => !i.DuplicateInExternal);

            string gameRoot = _vm.GameRoot;
            int version = ++_loadVersion;
            using (var cts = new CancellationTokenSource())
            {
                _loadCts = cts;
                _vm.LoadingMessage = "正在只读复制未外置的缩略图和预览图到缓存…";
                _vm.IsLoadingIndeterminate = true;
                _vm.IsLoading = true;
                var progress = new Progress<LibraryLoadProgress>(p =>
                {
                    if (_loadCts != cts || _isClosing) return;
                    _vm.LoadingMessage = "正在解码缓存 " + p.Done + " / " + p.Total;
                    _vm.IsLoadingIndeterminate = false;
                    _vm.LoadingProgress = 100.0 * p.Done / Math.Max(1, p.Total);
                });
                BuiltInPreviewCache next = null;
                try
                {
                    next = await Task.Run(() => BuiltInPreviewCache.Create(gameRoot, library,
                        (message, level) => _log.Add(level, message), progress, cts.Token));
                    if (_isClosing || version != _loadVersion || library != _vm.BuiltInData) return;
                    _vm.ApplyPreviews(next.Images);
                    ClearPreviewCache();
                    _previewCache = next;
                    next = null;
                    int available = library.Entries.Count(i => !i.DuplicateInExternal && i.Card.HasAnyImage);
                    StatusText.Text = "未外置图片可预览 " + available + " / " + count +
                        (available < count ? "，部分编号缺少有效缩略图或预览图。" : "。");
                }
                catch (OperationCanceledException) { }
                catch (Exception ex)
                {
                    _log.Error("内置预览失败：" + ex.Message);
                    if (version == _loadVersion) StatusText.Text = "内置预览失败：" + ex.Message;
                }
                finally
                {
                    next?.Dispose();
                    if (_loadCts == cts)
                    {
                        _loadCts = null;
                        _vm.IsLoading = false;
                    }
                }
            }
        }

        private void SelectAllCleanup_Click(object sender, RoutedEventArgs e)
        {
            _vm.SelectAllCleanupVisible();
        }

        private void InvertCleanupSelection_Click(object sender, RoutedEventArgs e)
        {
            _vm.InvertCleanupSelection();
        }

        private void ClearCleanupSelection_Click(object sender, RoutedEventArgs e)
        {
            _vm.ClearCleanupSelection();
        }

        // ---------------- Operations ----------------

        private void ExportToExternal_Click(object sender, RoutedEventArgs e)
        {
            if (!IsConfigured) return;
            var window = new ExportToExternalWindow(this, _settings, _vm.ExternalRoot, _vm.GameRoot,
                _vm.SelectedUid, _log);
            window.ShowDialog();
            if (window.Completed)
            {
                _ = ReloadAfterOperationAsync();
            }
        }

        private void ImportToBuiltIn_Click(object sender, RoutedEventArgs e)
        {
            if (!IsConfigured || _vm.BuiltInFull) return;
            List<GalleryItem> selected = _vm.SelectedItems;
            if (selected.Count == 0) return;
            var window = new ImportToBuiltInWindow(this, _settings, _vm.ExternalRoot, _vm.GameRoot,
                _vm.SelectedUid, selected, _log);
            window.ShowDialog();
            if (window.Completed)
            {
                _ = ReloadAfterOperationAsync();
            }
        }

        private void ExportZip_Click(object sender, RoutedEventArgs e)
        {
            if (!IsConfigured || _vm.ExternalData == null) return;
            List<GalleryItem> all = _vm.ExternalData.Items.ToList();
            List<GalleryItem> selected = _vm.SelectedItems;
            if (all.Count == 0) return;
            var window = new ExportZipWindow(this, _settings, _vm.ExternalRoot, _vm.GameRoot,
                _vm.SelectedUid, all, selected, _log);
            window.ShowDialog();
        }

        private async Task ReloadAfterOperationAsync()
        {
            await LoadCurrentAsync();
        }

        private async void DeleteSelected_Click(object sender, RoutedEventArgs e)
        {
            List<GalleryItem> selected = _vm.SelectedItems;
            if (selected.Count == 0) return;
            var files = new List<string>();
            foreach (GalleryItem item in selected)
            {
                if (item.AllFiles != null) files.AddRange(item.AllFiles);
            }
            var window = new DeleteConfirmWindow(this, "删除外置图库所选编号",
                "将删除外置图库中 " + selected.Count + " 个编号对应的图片和 .cache / .tn / .up 附属文件。内置图库中的同编号数据不会被这个操作修改。",
                files, _settings, _log);
            window.ShowDialog();
            if (!window.WasConfirmed) return;

            UpdateDeleteModeControls();
            AddDeleteResultToLog(window.DeleteSummary, "外置图库删除");
            await LoadCurrentAsync();
            ShowDeleteCompletion("已删除外置图库中 " + selected.Count + " 个编号的数据。", window.DeleteSummary);
        }

        private async void DeleteCleanup_Click(object sender, RoutedEventArgs e)
        {
            List<BuiltInEntry> selected = _vm.SelectedCleanupItems;
            if (selected.Count == 0) return;
            var files = new List<string>();
            foreach (BuiltInEntry entry in selected)
            {
                if (entry.AllFiles != null) files.AddRange(entry.AllFiles);
            }
            var window = new DeleteConfirmWindow(this, "清理内置图库所选编号",
                "将删除内置图库中 " + selected.Count + " 个编号对应的 .cache / .tn / .up 文件。外置图库不会受到影响。",
                files, _settings, _log);
            window.ShowDialog();
            if (!window.WasConfirmed) return;

            UpdateDeleteModeControls();
            AddDeleteResultToLog(window.DeleteSummary, "内置图库清理");
            await LoadCurrentAsync();
            ShowDeleteCompletion("已清理内置图库中 " + selected.Count + " 个编号的数据。", window.DeleteSummary);
        }

        private void AddDeleteResultToLog(GalleryDeleteSummary summary, string operation)
        {
            if (summary == null) return;
            if (summary.FailedFiles > 0)
            {
                _log.Warning(operation + "完成：" + summary.DeletedFiles + " 个文件成功，" +
                             summary.FailedFiles + " 个文件失败。");
                foreach (string error in summary.Errors)
                {
                    _log.Error("删除失败：" + error);
                }
            }
            else
            {
                _log.Success(operation + "完成：已删除 " + summary.DeletedFiles + " 个文件。");
            }
        }

        private void ShowDeleteCompletion(string prefix, GalleryDeleteSummary summary)
        {
            if (_settings.SuppressDeleteCompletionPrompt) return;
            string message = prefix;
            if (summary != null && summary.FailedFiles > 0)
                message += " 其中 " + summary.FailedFiles + " 个文件删除失败，详情见运行日志。";
            var dialog = new DeleteCompletionWindow(this, message, _settings) { Owner = this };
            dialog.ShowDialog();
            _vm.NotifyDeleteCompletionPromptSettingChanged();
        }

        // ---------------- Settings / theme ----------------

        private void Theme_Checked(object sender, RoutedEventArgs e)
        {
            if (!_initialized || _suppressRadioEvents) return;
            var radio = sender as RadioButton;
            if (radio == null || radio.Tag == null) return;
            ApplyThemeMode(radio.Tag.ToString());
        }

        private void ApplyThemeMode(string mode)
        {
            if (string.IsNullOrEmpty(mode)) mode = "System";
            _settings.ThemeMode = mode;
            _vm.ThemeMode = mode;
            ThemeService.Apply(mode);
            UpdateThemeControlsAndIcon();
            _settings.Save();
        }

        private void UpdateThemeControlsAndIcon()
        {
            bool previous = _suppressRadioEvents;
            _suppressRadioEvents = true;
            try
            {
                string mode = string.IsNullOrEmpty(_settings.ThemeMode) ? "System" : _settings.ThemeMode;
                ThemeSystemRadio.IsChecked = string.Equals(mode, "System", StringComparison.OrdinalIgnoreCase);
                ThemeLightRadio.IsChecked = string.Equals(mode, "Light", StringComparison.OrdinalIgnoreCase);
                ThemeDarkRadio.IsChecked = string.Equals(mode, "Dark", StringComparison.OrdinalIgnoreCase);
            }
            finally
            {
                _suppressRadioEvents = previous;
            }
            bool dark = ThemeService.IsDark;
            QuickThemeButton.Content = dark ? "\uE706" : "\uE708";
            QuickThemeButton.ToolTip = dark ? "切换到浅色主题" : "切换到深色主题";
        }

        private void QuickTheme_Click(object sender, RoutedEventArgs e)
        {
            bool makeDark = !ThemeService.IsDark;
            ApplyThemeMode(makeDark ? "Dark" : "Light");
        }

        private void Window_Activated(object sender, EventArgs e)
        {
            if (!_initialized) return;
            if (!string.Equals(_settings.ThemeMode, "System", StringComparison.OrdinalIgnoreCase)) return;
            bool systemDark = ThemeService.IsSystemDark();
            if (systemDark != ThemeService.IsDark)
            {
                ThemeService.Apply("System");
                UpdateThemeControlsAndIcon();
            }
        }

        private void DeleteMode_Checked(object sender, RoutedEventArgs e)
        {
            if (!_initialized || _suppressRadioEvents) return;
            var radio = sender as RadioButton;
            if (radio == null || radio.Tag == null) return;
            _vm.DeleteMode = radio.Tag.ToString();
            _settings.Save();
        }

        private void UpdateDeleteModeControls()
        {
            bool previous = _suppressRadioEvents;
            _suppressRadioEvents = true;
            try
            {
                bool permanent = string.Equals(_settings.DeleteMode, "Permanent", StringComparison.OrdinalIgnoreCase);
                DeleteRecycleRadio.IsChecked = !permanent;
                DeletePermanentRadio.IsChecked = permanent;
            }
            finally
            {
                _suppressRadioEvents = previous;
            }
        }

        // ---------------- Log / window ----------------

        private void Logs_CollectionChanged(object sender, NotifyCollectionChangedEventArgs e)
        {
            if (LogList == null || LogList.Items.Count == 0) return;
            Dispatcher.BeginInvoke(new Action(() =>
            {
                if (LogList.Items.Count > 0) LogList.ScrollIntoView(LogList.Items[LogList.Items.Count - 1]);
            }), DispatcherPriority.Background);
        }

        private void ToggleLog_Click(object sender, RoutedEventArgs e)
        {
            bool show = LogPanel.Visibility != Visibility.Visible;
            LogPanel.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
            _settings.LogExpanded = show;
            _settings.Save();
        }

        private void LogClear_Click(object sender, RoutedEventArgs e)
        {
            _log.Entries.Clear();
        }

        private void Window_Closing(object sender, CancelEventArgs e)
        {
            _isClosing = true;
            _dragSession?.Cancel();
            ClearPreviewCache();
            try
            {
                if (_loadCts != null) _loadCts.Cancel();
                if (_thumbCts != null) _thumbCts.Cancel();
            }
            catch (Exception)
            {
            }
            try
            {
                Rect bounds = WindowState == WindowState.Normal
                    ? new Rect(Left, Top, Width, Height)
                    : RestoreBounds;
                if (bounds.Width >= 500 && bounds.Height >= 400)
                {
                    _settings.HasWindowBounds = true;
                    _settings.WindowLeft = bounds.Left;
                    _settings.WindowTop = bounds.Top;
                    _settings.WindowWidth = bounds.Width;
                    _settings.WindowHeight = bounds.Height;
                }
                _settings.WindowMaximized = WindowState == WindowState.Maximized;
                _settings.Save();
            }
            catch (Exception)
            {
            }
            _thumbnails.Dispose();
        }

        // ---------------- Visual helpers ----------------

        private CancellationTokenSource _dragSession;
        private double _dragOffset;

        private void GalleryScroll(object sender, ScrollEventArgs e)
        {
            var host = (ItemsControl)((Grid)sender).TemplatedParent;
            var canvas = (Canvas)host.Template.FindName("DragPreview", host);
            if (e.ScrollEventType != ScrollEventType.ThumbTrack || host.Items.Count == 0)
            {
                EndDragPreview(canvas);
                return;
            }

            _dragOffset = e.NewValue;
            if (_dragSession != null) return;
            var panel = FindVisualChild<VirtualizingWrapPanel>(host);
            if (panel == null || panel.ItemHeight <= 0) return;
            _dragSession = new CancellationTokenSource();
            _ = UpdateDragPreviewAsync(host, panel, canvas, _dragSession.Token);
        }

        // Keep the last complete frame visible while the next screen is loading.
        // Sample the latest thumb position instead of queuing every mouse movement.
        private async Task UpdateDragPreviewAsync(ItemsControl host, VirtualizingWrapPanel panel,
            Canvas canvas, CancellationToken token)
        {
            try
            {
                double previous = -1;
                while (!token.IsCancellationRequested && host.Items.Count > 0)
                {
                    double offset = _dragOffset;
                    if (offset != previous)
                    {
                        previous = offset;
                        int columns = panel.Columns;
                        double width = panel.ItemWidth, height = panel.ItemHeight;
                        int firstRow = Math.Max(0, (int)Math.Floor((offset - panel.Padding.Top) / height));
                        int first = firstRow * columns;
                        int end = Math.Min(host.Items.Count, columns *
                            (int)Math.Ceiling((offset + panel.ViewportHeight - panel.Padding.Top) / height));
                        var items = new List<GalleryItem>();
                        var tasks = new List<Task<ThumbnailResult>>();
                        for (int i = first; i < end; ++i)
                        {
                            var item = (GalleryItem)host.Items[i];
                            items.Add(item);
                            tasks.Add(_thumbnails.LoadAsync(item, ImageKind.Thumbnail, ThumbDecodeWidth, token));
                        }

                        var images = await Task.WhenAll(tasks);
                        token.ThrowIfCancellationRequested();
                        for (int i = 0; i < items.Count; ++i)
                        {
                            if (i == canvas.Children.Count)
                            {
                                var tile = new StackPanel();
                                tile.Children.Add(new Border { CornerRadius = new CornerRadius(10) });
                                tile.Children.Add(new TextBlock { Margin = new Thickness(10, 7, 0, 0), FontSize = 12 });
                                canvas.Children.Add(tile);
                            }
                            var card = (StackPanel)canvas.Children[i];
                            card.Visibility = Visibility.Visible;
                            card.Width = width - 12;
                            Canvas.SetLeft(card, panel.Padding.Left + (i % columns) * width + 6);
                            Canvas.SetTop(card, panel.Padding.Top + (firstRow + i / columns) * height - offset + 6);
                            var photo = (Border)card.Children[0];
                            photo.Height = height - 50;
                            photo.Background = images[i].Image == null ? (Brush)FindResource("SurfaceAltBrush")
                                : new ImageBrush(images[i].Image) { Stretch = Stretch.UniformToFill };
                            var label = (TextBlock)card.Children[1];
                            label.Foreground = (Brush)FindResource(items[i].IsSelected ? "AccentBrush" : "TextPrimaryBrush");
                            label.Text = items[i].AlbumTitle + (images[i].Image == null ? " · 暂无预览" : "");
                        }
                        for (int i = items.Count; i < canvas.Children.Count; ++i)
                            canvas.Children[i].Visibility = Visibility.Collapsed;
                        canvas.Visibility = Visibility.Visible;
                    }
                    await Task.Delay(24, token);
                }
            }
            catch (OperationCanceledException) { }
            catch (Exception ex)
            {
                _log.Warning("滚动预览失败：" + ex.Message);
                EndDragPreview(canvas);
            }
        }

        private void GalleryDragCompleted(object sender, DragCompletedEventArgs e)
        {
            var host = (ItemsControl)((Grid)sender).TemplatedParent;
            EndDragPreview((Canvas)host.Template.FindName("DragPreview", host));
        }

        private void EndDragPreview(Canvas canvas)
        {
            _dragSession?.Cancel();
            _dragSession?.Dispose();
            _dragSession = null;
            canvas.Visibility = Visibility.Collapsed;
            canvas.Children.Clear();
        }

        private async Task ScrollItemsToTopAsync()
        {
            await Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(() =>
            {
                VirtualizingWrapPanel panel = FindVisualChild<VirtualizingWrapPanel>(ItemsHost);
                if (panel != null) panel.ScrollToTop();
                FindVisualChild<VirtualizingWrapPanel>(CleanupHost)?.ScrollToTop();
            }));
        }

        private static T FindVisualChild<T>(DependencyObject parent) where T : DependencyObject
        {
            if (parent == null) return null;
            int count = VisualTreeHelper.GetChildrenCount(parent);
            for (int i = 0; i < count; i++)
            {
                DependencyObject child = VisualTreeHelper.GetChild(parent, i);
                T typed = child as T;
                if (typed != null) return typed;
                T result = FindVisualChild<T>(child);
                if (result != null) return result;
            }
            return null;
        }

        private static T FindAncestor<T>(DependencyObject source) where T : DependencyObject
        {
            DependencyObject current = source;
            while (current != null)
            {
                T typed = current as T;
                if (typed != null) return typed;
                current = VisualTreeHelper.GetParent(current);
            }
            return null;
        }

        private static DependencyObject FindAncestorByName(DependencyObject source, string name)
        {
            DependencyObject current = source;
            while (current != null)
            {
                var element = current as FrameworkElement;
                if (element != null && string.Equals(element.Name, name, StringComparison.Ordinal)) return element;
                current = VisualTreeHelper.GetParent(current);
            }
            return null;
        }

        private sealed class WindowHandle : WinForms.IWin32Window
        {
            public WindowHandle(IntPtr handle)
            {
                Handle = handle;
            }

            public IntPtr Handle { get; private set; }
        }
    }
}
