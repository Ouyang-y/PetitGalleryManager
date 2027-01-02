using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Windows;
using GalleryAssistant.Models;
using GalleryAssistant.Services;

namespace GalleryAssistant.ViewModels
{
    public sealed class MainViewModel : INotifyPropertyChanged
    {
        private readonly LogService _log;
        private readonly List<GalleryItem> _allItems = new List<GalleryItem>();
        private readonly List<BuiltInEntry> _allCleanupItems = new List<BuiltInEntry>();
        private string _externalRoot;
        private string _gameRoot;
        private string _selectedUid;
        private string _searchText = string.Empty;
        private string _externalBuiltInFilter = "All";
        private string _cleanupFilter = "All";
        private ImageKind _displayKind = ImageKind.Thumbnail;
        private int _thumbSize = 200;
        private bool _sortDescending = true;
        private bool _isLoading;
        private string _loadingMessage = string.Empty;
        private double _loadingProgress;
        private bool _isLoadingIndeterminate;
        private bool _isSetupMode = true;
        private int _builtInCount;
        private int _externalCount;
        private int _totalCount;
        private int _selectedCount;
        private int _cleanupSelectedCount;
        private string _themeMode = "System";
        private string _deleteMode = "Recycle";
        private bool _isBusy;

        public MainViewModel(AppSettings settings, LogService log)
        {
            Settings = settings ?? new AppSettings();
            _log = log;
            Logs = _log != null ? _log.Entries : new ObservableCollection<LogEntry>();
            Uids = new ObservableCollection<string>();
            VisibleItems = new ObservableCollection<GalleryItem>();
            CleanupVisibleItems = new ObservableCollection<GalleryItem>();
            ExternalRoot = Settings.ExternalRoot;
            GameRoot = Settings.GameRoot;
            SelectedUid = Settings.SelectedUid;
            _displayKind = ParseImageKind(Settings.DisplayKind);
            _thumbSize = Settings.ThumbSize;
            _sortDescending = Settings.SortDescending;
            _themeMode = Settings.ThemeMode ?? "System";
            _deleteMode = Settings.DeleteMode ?? "Recycle";
        }

        public AppSettings Settings { get; private set; }
        public ObservableCollection<LogEntry> Logs { get; private set; }
        public ObservableCollection<string> Uids { get; private set; }
        public ObservableCollection<GalleryItem> VisibleItems { get; private set; }
        public ObservableCollection<GalleryItem> CleanupVisibleItems { get; private set; }

        public ExternalLibrarySnapshot ExternalData { get; private set; }
        public BuiltInLibrarySnapshot BuiltInData { get; private set; }

        public string ExternalRoot
        {
            get { return _externalRoot; }
            set
            {
                if (_externalRoot == value) return;
                _externalRoot = value;
                Settings.ExternalRoot = value;
                OnPropertyChanged();
            }
        }

        public string GameRoot
        {
            get { return _gameRoot; }
            set
            {
                if (_gameRoot == value) return;
                _gameRoot = value;
                Settings.GameRoot = value;
                OnPropertyChanged();
            }
        }

        public string SelectedUid
        {
            get { return _selectedUid; }
            set
            {
                if (_selectedUid == value) return;
                _selectedUid = value;
                Settings.SelectedUid = value;
                OnPropertyChanged();
                OnPropertyChanged("HasSelectedUid");
            }
        }

        public bool HasSelectedUid { get { return !string.IsNullOrEmpty(_selectedUid); } }

        public bool IsSetupMode
        {
            get { return _isSetupMode; }
            set
            {
                if (_isSetupMode == value) return;
                _isSetupMode = value;
                OnPropertyChanged();
                OnPropertyChanged("ShowEmptyState");
            }
        }

        public bool IsLoading
        {
            get { return _isLoading; }
            set
            {
                if (_isLoading == value) return;
                _isLoading = value;
                OnPropertyChanged();
                NotifyActionStates();
                OnPropertyChanged("ShowEmptyState");
            }
        }

        public bool IsBusy
        {
            get { return _isBusy; }
            set
            {
                if (_isBusy == value) return;
                _isBusy = value;
                OnPropertyChanged();
                NotifyActionStates();
            }
        }

        public string LoadingMessage
        {
            get { return _loadingMessage; }
            set
            {
                if (_loadingMessage == value) return;
                _loadingMessage = value;
                OnPropertyChanged();
            }
        }

        public double LoadingProgress
        {
            get { return _loadingProgress; }
            set
            {
                if (Math.Abs(_loadingProgress - value) < 0.001) return;
                _loadingProgress = value;
                OnPropertyChanged();
            }
        }

        public bool IsLoadingIndeterminate
        {
            get { return _isLoadingIndeterminate; }
            set
            {
                if (_isLoadingIndeterminate == value) return;
                _isLoadingIndeterminate = value;
                OnPropertyChanged();
            }
        }

        public string SearchText
        {
            get { return _searchText; }
            set
            {
                if (_searchText == value) return;
                _searchText = value ?? string.Empty;
                ApplyCleanupFilter();
                OnPropertyChanged();
                ApplyFilter();
            }
        }

        public string ExternalBuiltInFilter { get { return _externalBuiltInFilter; } }

        public void SetExternalBuiltInFilter(string filter)
        {
            string next = filter ?? "All";
            if (!string.Equals(next, "All", StringComparison.OrdinalIgnoreCase) &&
                !string.Equals(next, "BuiltIn", StringComparison.OrdinalIgnoreCase) &&
                !string.Equals(next, "NotBuiltIn", StringComparison.OrdinalIgnoreCase))
            {
                next = "All";
            }
            if (string.Equals(_externalBuiltInFilter, next, StringComparison.OrdinalIgnoreCase)) return;
            _externalBuiltInFilter = next;
            OnPropertyChanged("ExternalBuiltInFilter");
            ApplyFilter();
        }

        public ImageKind DisplayKind
        {
            get { return _displayKind; }
            set
            {
                if (_displayKind == value) return;
                _displayKind = value;
                Settings.DisplayKind = value.ToString();
                OnPropertyChanged();
                OnPropertyChanged("IsOriginalDisplayKind");
            }
        }

        public bool IsOriginalDisplayKind { get { return _displayKind == ImageKind.Original; } }

        public int ThumbSize
        {
            get { return _thumbSize; }
            set
            {
                int clamped = Math.Max(120, Math.Min(320, value));
                if (_thumbSize == clamped) return;
                _thumbSize = clamped;
                Settings.ThumbSize = clamped;
                OnPropertyChanged();
                OnPropertyChanged("ImageHeight");
                OnPropertyChanged("CardWidth");
                OnPropertyChanged("CardHeight");
            }
        }

        public int ImageHeight { get { return (int)Math.Round(_thumbSize * 10.0 / 16.0); } }
        public double CardWidth { get { return _thumbSize + 12; } }
        public double CardHeight { get { return ImageHeight + 38 + 12; } }

        public bool SortDescending
        {
            get { return _sortDescending; }
            set
            {
                if (_sortDescending == value) return;
                _sortDescending = value;
                Settings.SortDescending = value;
                ApplyCleanupFilter();
                OnPropertyChanged();
                ApplyFilter();
            }
        }

        public int BuiltInCount
        {
            get { return _builtInCount; }
            private set
            {
                if (_builtInCount == value) return;
                _builtInCount = value;
                OnPropertyChanged();
                OnPropertyChanged("BuiltInCountText");
                OnPropertyChanged("BuiltInFull");
                NotifyActionStates();
            }
        }

        public int ExternalCount
        {
            get { return _externalCount; }
            private set
            {
                if (_externalCount == value) return;
                _externalCount = value;
                OnPropertyChanged();
                OnPropertyChanged("ExternalCountText");
                OnPropertyChanged("ShowEmptyState");
                NotifyActionStates();
            }
        }

        public int TotalCount
        {
            get { return _totalCount; }
            private set
            {
                if (_totalCount == value) return;
                _totalCount = value;
                OnPropertyChanged();
                OnPropertyChanged("TotalCountText");
            }
        }

        public int SelectedCount
        {
            get { return _selectedCount; }
            private set
            {
                if (_selectedCount == value) return;
                _selectedCount = value;
                OnPropertyChanged();
                OnPropertyChanged("SelectionText");
                NotifyActionStates();
            }
        }

        public int CleanupSelectedCount
        {
            get { return _cleanupSelectedCount; }
            private set
            {
                if (_cleanupSelectedCount == value) return;
                _cleanupSelectedCount = value;
                OnPropertyChanged();
                OnPropertyChanged("CleanupSelectionText");
                OnPropertyChanged("CanDeleteCleanup");
            }
        }

        public string BuiltInCountText { get { return BuiltInData?.Capacity.Summary ?? "本地 0/100   分享 0/100"; } }
        public string ExternalCountText { get { return "外置 " + _externalCount; } }
        public string TotalCountText { get { return "总数 " + _totalCount; } }
        public bool BuiltInFull { get { return BuiltInData?.Capacity.Full ?? false; } }
        public string SelectionText { get { return _selectedCount > 0 ? "已选 " + _selectedCount + " 张" : "未选择"; } }

        public string CleanupSelectionText
        {
            get { return _cleanupSelectedCount > 0 ? "已选 " + _cleanupSelectedCount + " 个编号" : "未选择编号"; }
        }

        public string ThemeMode
        {
            get { return _themeMode; }
            set
            {
                if (_themeMode == value) return;
                _themeMode = value;
                Settings.ThemeMode = value;
                OnPropertyChanged();
            }
        }

        public string DeleteMode
        {
            get { return _deleteMode; }
            set
            {
                if (_deleteMode == value) return;
                _deleteMode = value;
                Settings.DeleteMode = value;
                OnPropertyChanged();
            }
        }

        public bool DeleteCompletionPromptEnabled
        {
            get { return !Settings.SuppressDeleteCompletionPrompt; }
            set
            {
                bool suppress = !value;
                if (Settings.SuppressDeleteCompletionPrompt == suppress) return;
                Settings.SuppressDeleteCompletionPrompt = suppress;
                Settings.Save();
                OnPropertyChanged();
            }
        }

        public void NotifyDeleteCompletionPromptSettingChanged()
        {
            OnPropertyChanged("DeleteCompletionPromptEnabled");
        }

        public bool ShowEmptyState
        {
            get { return !_isSetupMode && !_isLoading && VisibleItems.Count == 0; }
        }

        public string EmptyStateTitle
        {
            get
            {
                if (_allItems.Count > 0 && !string.IsNullOrWhiteSpace(_searchText)) return "没有匹配的编号";
                if (_allItems.Count > 0) return "当前筛选下没有图片";
                return "外置图库还没有图片";
            }
        }

        public string EmptyStateDetail
        {
            get
            {
                if (_allItems.Count > 0)
                {
                    if (_albumFilter != 0 || !string.IsNullOrWhiteSpace(_searchText) ||
                        !string.Equals(_externalBuiltInFilter, "All", StringComparison.OrdinalIgnoreCase))
                    {
                        return "试试换个搜索词，或者把筛选切回「全部」。";
                    }
                    return "试试换个搜索词，或者清空搜索条件。";
                }
                return "通过顶部的「导出到外置图库」，可以把内置图库中的编号导出到这里。";
            }
        }

        public bool CanExportToExternal { get { return !_isLoading && !_isBusy && _builtInCount > 0; } }
        public bool CanImportToBuiltIn { get { return !_isLoading && !_isBusy && _selectedCount > 0 && !BuiltInFull; } }
        public bool CanExportZip { get { return !_isLoading && !_isBusy && _externalCount > 0; } }
        public bool CanDeleteSelected { get { return !_isLoading && !_isBusy && _selectedCount > 0; } }
        public bool CanDeleteCleanup { get { return !_isLoading && !_isBusy && _cleanupSelectedCount > 0; } }
        private int _previewTotal;
        private int _previewPending;

        private void UpdatePreviewCounts()
        {
            _previewTotal = _allCleanupItems.Count(e => !e.DuplicateInExternal);
            _previewPending = _allCleanupItems.Count(e => !e.DuplicateInExternal && !e.Card.HasAnyImage);
            NotifyPreviewState();
        }

        private void NotifyPreviewState()
        {
            OnPropertyChanged(nameof(CanLoadPreviews));
            OnPropertyChanged(nameof(PreviewButtonText));
            OnPropertyChanged(nameof(PreviewButtonIcon));
        }

        public bool CanLoadPreviews => CanRefresh && _previewPending > 0;
        public string PreviewButtonIcon => _previewPending == 0 ? "\uE73E" : "\uE91B";
        public string PreviewButtonText
        {
            get
            {
                if (_previewTotal == 0) return "无需加载预览";
                if (_previewPending == 0) return "已加载预览";
                if (IsLoading) return "正在加载预览…";
                return _previewPending < _previewTotal
                    ? $"重试加载预览（{_previewPending}）"
                    : $"加载内置预览（{_previewPending}）";
            }
        }

        public string VersionLabel => "v" + typeof(MainViewModel).Assembly.GetName().Version.ToString(3);

        public bool CanRefresh { get { return !_isLoading && !_isBusy; } }
        public bool CanSelectAll { get { return !_isLoading && VisibleItems.Count > 0; } }

        public List<GalleryItem> SelectedItems
        {
            get { return _allItems.Where(i => i.IsSelected).ToList(); }
        }

        public List<BuiltInEntry> SelectedCleanupItems
        {
            get { return _allCleanupItems.Where(i => i.Card.IsSelected).ToList(); }
        }

        public void SetUids(IEnumerable<string> uids)
        {
            Uids.Clear();
            foreach (string uid in uids ?? Enumerable.Empty<string>()) Uids.Add(uid);
            OnPropertyChanged("HasUids");
        }

        public bool HasUids { get { return Uids.Count > 0; } }

        public void SetData(ExternalLibrarySnapshot external, BuiltInLibrarySnapshot builtIn)
        {
            foreach (GalleryItem item in _allItems) item.PropertyChanged -= OnExternalItemPropertyChanged;
            foreach (BuiltInEntry entry in _allCleanupItems) entry.Card.PropertyChanged -= OnCleanupItemPropertyChanged;

            ExternalData = external ?? new ExternalLibrarySnapshot();
            BuiltInData = builtIn ?? new BuiltInLibrarySnapshot();
            _allItems.Clear();
            _allItems.AddRange(ExternalData.Items);
            foreach (GalleryItem item in _allItems)
            {
                item.IsSelected = false;
                item.PropertyChanged += OnExternalItemPropertyChanged;
            }

            _allCleanupItems.Clear();
            _allCleanupItems.AddRange(BuiltInData.Entries);
            var externalById = ExternalData.Items
                .GroupBy(i => i.Id, StringComparer.OrdinalIgnoreCase)
                .ToDictionary(g => g.Key, g => g.First(), StringComparer.OrdinalIgnoreCase);
            foreach (BuiltInEntry entry in _allCleanupItems)
            {
                GalleryItem externalItem;
                entry.DuplicateInExternal = externalById.TryGetValue(entry.Id, out externalItem);
                SetCleanupCard(entry, externalItem, false);
            }

            LibraryCounts counts = LibraryCountHelper.Combine(BuiltInData.Ids, ExternalData.Ids);
            _builtInCount = counts.BuiltIn;
            _externalCount = counts.External;
            _totalCount = counts.Total;
            OnPropertyChanged("BuiltInCount");
            OnPropertyChanged("BuiltInCountText");
            OnPropertyChanged("BuiltInFull");
            OnPropertyChanged("ExternalCount");
            OnPropertyChanged("ExternalCountText");
            OnPropertyChanged("TotalCount");
            OnPropertyChanged("TotalCountText");
            UpdatePreviewCounts();
            OnPropertyChanged("CleanupSummaryText");
            SelectedCount = 0;
            CleanupSelectedCount = 0;
            ApplyFilter();
            ApplyCleanupFilter();
            NotifyActionStates();
            OnPropertyChanged("ShowEmptyState");
            OnPropertyChanged("EmptyStateTitle");
            OnPropertyChanged("EmptyStateDetail");
        }

        public void ClearData()
        {
            foreach (GalleryItem item in _allItems) item.PropertyChanged -= OnExternalItemPropertyChanged;
            foreach (BuiltInEntry entry in _allCleanupItems) entry.Card.PropertyChanged -= OnCleanupItemPropertyChanged;
            _allItems.Clear();
            _allCleanupItems.Clear();
            VisibleItems.Clear();
            CleanupVisibleItems.Clear();
            ExternalData = null;
            BuiltInData = null;
            _builtInCount = 0;
            _externalCount = 0;
            _totalCount = 0;
            SelectedCount = 0;
            CleanupSelectedCount = 0;
            OnPropertyChanged("BuiltInCountText");
            OnPropertyChanged("BuiltInFull");
            OnPropertyChanged("ExternalCountText");
            OnPropertyChanged("TotalCountText");
            UpdatePreviewCounts();
            OnPropertyChanged("CleanupSummaryText");
            OnPropertyChanged("ShowCleanupEmpty");
            NotifyActionStates();
            OnPropertyChanged("ShowEmptyState");
        }

        public void ApplyFilter()
        {
            IEnumerable<GalleryItem> query = _allItems.Where(MatchesAlbum);
            if (!string.IsNullOrWhiteSpace(_searchText))
            {
                string term = _searchText.Trim();
                query = query.Where(i => i.Id.IndexOf(term, StringComparison.OrdinalIgnoreCase) >= 0);
            }
            if (string.Equals(_externalBuiltInFilter, "BuiltIn", StringComparison.OrdinalIgnoreCase))
            {
                query = query.Where(i => i.IsInBuiltIn);
            }
            else if (string.Equals(_externalBuiltInFilter, "NotBuiltIn", StringComparison.OrdinalIgnoreCase))
            {
                query = query.Where(i => !i.IsInBuiltIn);
            }
            query = _sortDescending
                ? query.OrderByDescending(i => i.Id, NaturalComparer.Instance)
                : query.OrderBy(i => i.Id, NaturalComparer.Instance);
            List<GalleryItem> items = query.ToList();
            VisibleItems.Clear();
            foreach (GalleryItem item in items) VisibleItems.Add(item);
            OnPropertyChanged("ShowEmptyState");
            OnPropertyChanged("EmptyStateTitle");
            OnPropertyChanged("EmptyStateDetail");
            OnPropertyChanged("CanSelectAll");
        }

        public void SelectAllVisible()
        {
            foreach (GalleryItem item in VisibleItems) item.IsSelected = true;
            RecomputeSelectedCount();
        }

        public void InvertVisibleSelection()
        {
            foreach (GalleryItem item in VisibleItems) item.IsSelected = !item.IsSelected;
            RecomputeSelectedCount();
        }

        public void ClearSelection()
        {
            foreach (GalleryItem item in _allItems) item.IsSelected = false;
            RecomputeSelectedCount();
        }

        private void OnExternalItemPropertyChanged(object sender, PropertyChangedEventArgs e)
        {
            if (e.PropertyName == "IsSelected") RecomputeSelectedCount();
        }

        private void RecomputeSelectedCount()
        {
            SelectedCount = _allItems.Count(i => i.IsSelected);
        }

        private void SetCleanupCard(BuiltInEntry entry, GalleryItem source, bool selected)
        {
            // The card has independent selection. Deletion always uses the original entry.
            entry.Card = new GalleryItem(entry.Id)
            {
                Uid = entry.Uid, Album = entry.Album, IsCleanup = true, HasExternalCopy = entry.DuplicateInExternal,
                IsSelected = selected, OriginalPath = source?.OriginalPath,
                ThumbnailPath = source?.ThumbnailPath, PreviewPath = source?.PreviewPath,
                OriginalSize = source?.OriginalSize ?? 0, ThumbnailSize = source?.ThumbnailSize ?? 0,
                PreviewSize = source?.PreviewSize ?? 0,
                CachePath = source?.CachePath, TnPath = source?.TnPath, UpPath = source?.UpPath
            };
            entry.Card.PropertyChanged += OnCleanupItemPropertyChanged;
        }

        private int _albumFilter;
        public int AlbumFilter
        {
            get => _albumFilter;
            set
            {
                if (value < 0 || value == _albumFilter) return;
                _albumFilter = value;
                OnPropertyChanged();
                ApplyFilter();
                ApplyCleanupFilter();
            }
        }

        private bool MatchesAlbum(GalleryItem item)
        {
            if (_albumFilter == 1) return !item.IsShared && item.Album != AlbumKind.Unknown;
            if (_albumFilter == 2) return item.IsShared;
            if (_albumFilter == 3) return item.Album == AlbumKind.Unknown;
            return true;
        }

        public void UpdateAlbum(string id, AlbumKind kind)
        {
            foreach (var item in _allItems.Where(i => i.Id == id)) item.Album = kind;
            foreach (var entry in _allCleanupItems.Where(i => i.Id == id))
            {
                entry.Album = kind;
                entry.Card.Album = kind;
            }
            if (_albumFilter != 0) { ApplyFilter(); ApplyCleanupFilter(); }
            OnPropertyChanged(nameof(BuiltInCountText));
            OnPropertyChanged(nameof(BuiltInFull));
            NotifyActionStates();
        }

        public void ApplyPreviews(ExternalLibrarySnapshot cache)
        {
            var images = cache.Items.ToDictionary(i => i.Id, StringComparer.OrdinalIgnoreCase);
            foreach (var entry in _allCleanupItems.Where(e => !e.DuplicateInExternal))
            {
                images.TryGetValue(entry.Id, out GalleryItem source);
                entry.Card.PropertyChanged -= OnCleanupItemPropertyChanged;
                SetCleanupCard(entry, source, entry.Card.IsSelected);
            }
            UpdatePreviewCounts();
            ApplyCleanupFilter();
        }

        public void SetCleanupFilter(string filter)
        {
            _cleanupFilter = filter ?? "All";
            ApplyCleanupFilter();
        }

        public void ApplyCleanupFilter()
        {
            IEnumerable<BuiltInEntry> query = _allCleanupItems.Where(e => MatchesAlbum(e.Card));
            if (!string.IsNullOrWhiteSpace(_searchText))
            {
                string term = _searchText.Trim();
                query = query.Where(e => e.Id.IndexOf(term, StringComparison.OrdinalIgnoreCase) >= 0);
            }
            if (_cleanupFilter == "Duplicate") query = query.Where(e => e.DuplicateInExternal);
            else if (_cleanupFilter == "Missing") query = query.Where(e => !e.DuplicateInExternal);
            var items = _sortDescending ? query.OrderByDescending(e => e.Id, NaturalComparer.Instance)
                                        : query.OrderBy(e => e.Id, NaturalComparer.Instance);
            CleanupVisibleItems.Clear();
            foreach (BuiltInEntry entry in items) CleanupVisibleItems.Add(entry.Card);
            OnPropertyChanged("ShowCleanupEmpty");
            OnPropertyChanged("CleanupVisibleSummary");
        }

        public bool ShowCleanupEmpty { get { return CleanupVisibleItems.Count == 0; } }
        public string CleanupSummaryText
        {
            get
            {
                if (BuiltInData == null) return "尚未读取内置图库";
                int duplicate = _allCleanupItems.Count(e => e.DuplicateInExternal);
                return "内置 " + BuiltInData.Count + " 个编号 · 外置已有 " + duplicate +
                       " · 外置没有 " + (_allCleanupItems.Count - duplicate);
            }
        }
        public string CleanupVisibleSummary
        {
            get { return "显示 " + CleanupVisibleItems.Count + " / 共 " + _allCleanupItems.Count + " 个编号"; }
        }

        public void SelectAllCleanupVisible()
        {
            foreach (GalleryItem entry in CleanupVisibleItems) entry.IsSelected = true;
            RecomputeCleanupSelectedCount();
        }

        public void InvertCleanupSelection()
        {
            foreach (GalleryItem entry in CleanupVisibleItems) entry.IsSelected = !entry.IsSelected;
            RecomputeCleanupSelectedCount();
        }

        public void ClearCleanupSelection()
        {
            foreach (BuiltInEntry entry in _allCleanupItems) entry.Card.IsSelected = false;
            RecomputeCleanupSelectedCount();
        }

        private void OnCleanupItemPropertyChanged(object sender, PropertyChangedEventArgs e)
        {
            if (e.PropertyName == "IsSelected") RecomputeCleanupSelectedCount();
        }

        private void RecomputeCleanupSelectedCount()
        {
            CleanupSelectedCount = _allCleanupItems.Count(e => e.Card.IsSelected);
        }

        public void NotifyActionStates()
        {
            OnPropertyChanged("CanExportToExternal");
            OnPropertyChanged("CanImportToBuiltIn");
            OnPropertyChanged("CanExportZip");
            OnPropertyChanged("CanDeleteSelected");
            OnPropertyChanged("CanDeleteCleanup");
            NotifyPreviewState();
            OnPropertyChanged("CanRefresh");
            OnPropertyChanged("CanSelectAll");
        }

        public event PropertyChangedEventHandler PropertyChanged;

        private void OnPropertyChanged([CallerMemberName] string name = null)
        {
            PropertyChangedEventHandler handler = PropertyChanged;
            if (handler != null) handler(this, new PropertyChangedEventArgs(name));
        }

        private static ImageKind ParseImageKind(string text)
        {
            ImageKind kind;
            return Enum.TryParse(text, true, out kind) ? kind : ImageKind.Thumbnail;
        }

        public static string FormatBytes(long bytes)
        {
            if (bytes < 1024) return bytes + " B";
            if (bytes < 1024 * 1024) return (bytes / 1024.0).ToString("0.0") + " KB";
            if (bytes < 1024L * 1024 * 1024) return (bytes / (1024.0 * 1024)).ToString("0.0") + " MB";
            return (bytes / (1024.0 * 1024 * 1024)).ToString("0.00") + " GB";
        }
    }

}
