using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Windows.Media;

namespace GalleryAssistant.Models
{
    public sealed class GalleryItem : INotifyPropertyChanged
    {
        private ImageSource _thumbnail;
        private bool _isSelected;
        private bool _isThumbnailLoading;
        private string _thumbnailError;
        private string _thumbnailBadge;
        private string _displayedSourceName;
        private bool _isInBuiltIn;

        public GalleryItem(string id)
        {
            Id = id;
            AllFiles = new List<string>();
        }

        public string Id { get; private set; }
        public string Uid { get; set; }

        public string OriginalPath { get; set; }
        public string ThumbnailPath { get; set; }
        public string PreviewPath { get; set; }
        public string CachePath { get; set; }
        public string TnPath { get; set; }
        public string UpPath { get; set; }

        public long OriginalSize { get; set; }
        public long ThumbnailSize { get; set; }
        public long PreviewSize { get; set; }
        public long CacheSize { get; set; }
        public long TnSize { get; set; }
        public long UpSize { get; set; }

        public DateTime LastWriteTime { get; set; }

        /// <summary>Every known file belonging to this entry (companions and decoded images).</summary>
        public List<string> AllFiles { get; set; }

        public string FolderPath
        {
            get
            {
                string path = OriginalPath ?? ThumbnailPath ?? PreviewPath ?? TnPath ?? CachePath ?? UpPath;
                return string.IsNullOrEmpty(path) ? null : Path.GetDirectoryName(path);
            }
        }

        public string PrimaryPath
        {
            get { return OriginalPath ?? PreviewPath ?? ThumbnailPath ?? TnPath ?? CachePath ?? UpPath; }
        }

        public string DisplayImagePath
        {
            get { return PreviewPath ?? ThumbnailPath ?? OriginalPath; }
        }

        public bool HasOriginal { get { return !string.IsNullOrEmpty(OriginalPath); } }
        public bool HasThumbnail { get { return !string.IsNullOrEmpty(ThumbnailPath); } }
        public bool HasPreview { get { return !string.IsNullOrEmpty(PreviewPath); } }
        public bool HasCache { get { return !string.IsNullOrEmpty(CachePath); } }
        public bool HasTn { get { return !string.IsNullOrEmpty(TnPath); } }
        public bool HasUp { get { return !string.IsNullOrEmpty(UpPath); } }

        public bool HasAnyImage { get { return HasOriginal || HasThumbnail || HasPreview; } }
        public bool HasAnyCompanion { get { return HasCache || HasTn || HasUp; } }
        public bool HasAllImages { get { return HasOriginal && HasThumbnail && HasPreview; } }
        public bool HasAllCompanions { get { return HasCache && HasTn && HasUp; } }
        public bool IsCompleteExternal { get { return HasAllImages && HasAllCompanions; } }

        private AlbumKind _album;
        public AlbumKind Album
        {
            get => _album;
            set
            {
                if (_album == value) return;
                _album = value;
                OnPropertyChanged();
                OnPropertyChanged(nameof(AlbumLabel));
                OnPropertyChanged(nameof(AlbumTitle));
                OnPropertyChanged(nameof(IsShared));
                OnPropertyChanged(nameof(ToolTipText));
            }
        }
        public bool IsShared => Album == AlbumKind.Shared || Album == AlbumKind.SharedEstimated;
        public string AlbumLabel => Album == AlbumKind.Unknown ? "待确认" :
            (IsShared ? "分享" : "本地") +
            (Album == AlbumKind.LocalEstimated || Album == AlbumKind.SharedEstimated ? " · 推断" : "");
        public string AlbumTitle => Id + "  ·  " + AlbumLabel;

        public bool IsCleanup { get; set; }
        public bool HasExternalCopy { get; set; }
        public string RelationLabel => IsCleanup ? (HasExternalCopy ? "外置已有" : "外置没有") : "已内置";

        public bool IsInBuiltIn
        {
            get { return _isInBuiltIn; }
            set
            {
                if (_isInBuiltIn == value) return;
                _isInBuiltIn = value;
                OnPropertyChanged();
            }
        }

        public GalleryItem()
        {
            AllFiles = new List<string>();
        }

        public string GetPath(ImageKind kind)
        {
            switch (kind)
            {
                case ImageKind.Original: return OriginalPath;
                case ImageKind.Thumbnail: return ThumbnailPath;
                default: return PreviewPath;
            }
        }

        public string GetCompanionPath(ImageKind kind)
        {
            switch (kind)
            {
                case ImageKind.Original: return CachePath;
                case ImageKind.Thumbnail: return TnPath;
                default: return UpPath;
            }
        }

        public long GetSize(ImageKind kind)
        {
            switch (kind)
            {
                case ImageKind.Original: return OriginalSize;
                case ImageKind.Thumbnail: return ThumbnailSize;
                default: return PreviewSize;
            }
        }

        public bool Has(ImageKind kind)
        {
            return !string.IsNullOrEmpty(GetPath(kind));
        }

        /// <summary>Returns the requested kind, or the best available substitute.</summary>
        public ImageKind? ResolveDisplayKind(ImageKind requested, out bool isFallback)
        {
            if (Has(requested))
            {
                isFallback = false;
                return requested;
            }

            ImageKind[] order = requested == ImageKind.Original
                ? new[] { ImageKind.Preview, ImageKind.Thumbnail }
                : requested == ImageKind.Preview
                    ? new[] { ImageKind.Thumbnail, ImageKind.Original }
                    : new[] { ImageKind.Preview, ImageKind.Original };

            foreach (ImageKind kind in order)
            {
                if (Has(kind))
                {
                    isFallback = true;
                    return kind;
                }
            }

            isFallback = false;
            return null;
        }

        public long TotalBytesOfAllFiles
        {
            get { return OriginalSize + ThumbnailSize + PreviewSize + CacheSize + TnSize + UpSize; }
        }

        public ImageSource Thumbnail
        {
            get { return _thumbnail; }
            set
            {
                if (ReferenceEquals(_thumbnail, value)) return;
                _thumbnail = value;
                OnPropertyChanged();
                OnPropertyChanged("HasLoadedThumbnail");
                OnPropertyChanged("PlaceholderText");
            }
        }

        public bool HasLoadedThumbnail { get { return _thumbnail != null; } }

        /// <summary>Used by the UI to discard stale asynchronous thumbnail results.</summary>
        public int ThumbnailRequestVersion { get; set; }

        public bool IsSelected
        {
            get { return _isSelected; }
            set
            {
                if (_isSelected == value) return;
                _isSelected = value;
                OnPropertyChanged();
            }
        }

        public bool IsThumbnailLoading
        {
            get { return _isThumbnailLoading; }
            set
            {
                if (_isThumbnailLoading == value) return;
                _isThumbnailLoading = value;
                OnPropertyChanged();
                OnPropertyChanged("PlaceholderText");
            }
        }

        public string ThumbnailError
        {
            get { return _thumbnailError; }
            set
            {
                if (_thumbnailError == value) return;
                _thumbnailError = value;
                OnPropertyChanged();
                OnPropertyChanged("HasThumbnailError");
                OnPropertyChanged("PlaceholderText");
            }
        }

        public bool HasThumbnailError { get { return !string.IsNullOrEmpty(_thumbnailError); } }

        public string PlaceholderText
        {
            get
            {
                if (IsCleanup && !HasAnyImage)
                    return HasExternalCopy ? "外置副本无可用图片" : "点击右上角加载内置预览";
                if (_thumbnail != null) return string.Empty;
                if (!string.IsNullOrEmpty(_thumbnailError)) return _thumbnailError;
                return _isThumbnailLoading ? "正在载入…" : "准备载入…";
            }
        }

        public string ThumbnailBadge
        {
            get { return _thumbnailBadge; }
            set
            {
                if (_thumbnailBadge == value) return;
                _thumbnailBadge = value;
                OnPropertyChanged();
                OnPropertyChanged("HasThumbnailBadge");
            }
        }

        public bool HasThumbnailBadge { get { return !string.IsNullOrEmpty(_thumbnailBadge); } }

        public string DisplayedSourceName
        {
            get { return _displayedSourceName; }
            set
            {
                if (_displayedSourceName == value) return;
                _displayedSourceName = value;
                OnPropertyChanged();
            }
        }

        public string ToolTipText
        {
            get
            {
                var lines = new List<string> { "编号：" + Id, "相册：" + AlbumLabel + "（右键修改本机标签）" };
                if (IsCleanup) lines.Add(HasExternalCopy ? "显示外置副本" : HasAnyImage ? "显示内置缓存" : "尚无可用预览");
                lines.Add("原图：" + (HasOriginal ? OriginalPath : "缺失"));
                lines.Add("缩略图：" + (HasThumbnail ? ThumbnailPath : "缺失"));
                lines.Add("预览：" + (HasPreview ? PreviewPath : "缺失"));
                lines.Add("附属：" + (HasAnyCompanion
                    ? string.Join("  ", new[]
                    {
                        HasCache ? ".cache" : null,
                        HasTn ? ".tn" : null,
                        HasUp ? ".up" : null
                    }.Where(s => s != null))
                    : "缺失"));
                return string.Join("\n", lines);
            }
        }

        public event PropertyChangedEventHandler PropertyChanged;

        private void OnPropertyChanged([CallerMemberName] string name = null)
        {
            PropertyChangedEventHandler handler = PropertyChanged;
            if (handler != null) handler(this, new PropertyChangedEventArgs(name));
        }
    }
}
