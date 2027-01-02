using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media.Imaging;
using GalleryAssistant.Models;
using GalleryAssistant.ViewModels;

namespace GalleryAssistant
{
    public partial class ViewerWindow : Window
    {
        private readonly List<GalleryItem> _items;
        private ImageKind _requestedKind;
        private int _index;
        private ImageKind _currentKind;
        private BitmapSource _bitmap;
        private CancellationTokenSource _loadCts;
        private int _loadVersion;
        private bool _suppressSourceCheck;
        private bool _fitMode = true;
        private double _zoom = 1.0;
        private double _offsetX;
        private double _offsetY;
        private bool _dragging;
        private Point _dragStart;
        private double _dragStartX;
        private double _dragStartY;
        private double _fitScale = 1.0;

        public ViewerWindow(List<GalleryItem> items, int index, ImageKind requestedKind)
        {
            InitializeComponent();
            _items = items ?? new List<GalleryItem>();
            _index = Math.Max(0, Math.Min(index, _items.Count - 1));
            _requestedKind = requestedKind;
            double workWidth = SystemParameters.WorkArea.Width;
            double workHeight = SystemParameters.WorkArea.Height;
            Width = Math.Min(Width, Math.Max(MinWidth, workWidth - 24));
            Height = Math.Min(Height, Math.Max(MinHeight, workHeight - 24));
            Loaded += ViewerWindow_Loaded;
            SizeChanged += ViewerWindow_SizeChanged;
        }

        private GalleryItem CurrentItem
        {
            get { return _index >= 0 && _index < _items.Count ? _items[_index] : null; }
        }

        private async void ViewerWindow_Loaded(object sender, RoutedEventArgs e)
        {
            UpdateNavigationState();
            GalleryItem item = CurrentItem;
            if (item == null)
            {
                ShowError("没有可预览的图片");
                return;
            }

            bool fallback;
            ImageKind? kind = item.ResolveDisplayKind(_requestedKind, out fallback);
            if (!kind.HasValue)
            {
                ShowError("这张图片没有可用的原图、缩略图或预览。");
                return;
            }
            await LoadImageAsync(kind.Value, true);
            Activate();
        }

        private void UpdateNavigationState()
        {
            GalleryItem item = CurrentItem;
            if (item == null) return;
            TitleText.Text = item.AlbumTitle;
            IndexText.Text = (_index + 1).ToString("N0") + " / " + _items.Count.ToString("N0");
            Title = "预览 · " + item.Id;
            SourceOriginalRadio.IsEnabled = item.HasOriginal;
            SourceThumbnailRadio.IsEnabled = item.HasThumbnail;
            SourcePreviewRadio.IsEnabled = item.HasPreview;
        }

        private async Task LoadImageAsync(ImageKind kind, bool resetView)
        {
            GalleryItem item = CurrentItem;
            if (item == null) return;
            string path = item.GetPath(kind);
            if (string.IsNullOrEmpty(path))
            {
                ShowError("找不到" + ImageKindInfo.DisplayName(kind) + "文件。");
                return;
            }

            _loadCts?.Cancel();
            _loadCts = new CancellationTokenSource();
            CancellationToken token = _loadCts.Token;
            int version = ++_loadVersion;
            ShowLoading("正在载入" + ImageKindInfo.DisplayName(kind) + "…");
            try
            {
                BitmapSource bitmap = await Task.Run(() => LoadBitmap(path), token);
                if (version != _loadVersion || token.IsCancellationRequested) return;
                _bitmap = bitmap;
                PreviewImage.Source = bitmap;
                _currentKind = kind;
                UpdateSourceChecks(kind);
                HideOverlays();
                UpdateInfo();
                if (resetView)
                {
                    _fitMode = true;
                    _zoom = 1.0;
                    _offsetX = 0;
                    _offsetY = 0;
                }
                UpdateLayoutAfterLoad();
            }
            catch (OperationCanceledException)
            {
            }
            catch (Exception ex)
            {
                if (version == _loadVersion)
                {
                    ShowError("无法载入这张图片。\n" + ex.Message);
                }
            }
        }

        private static BitmapSource LoadBitmap(string path)
        {
            var bitmap = new BitmapImage();
            bitmap.BeginInit();
            bitmap.CacheOption = BitmapCacheOption.OnLoad;
            bitmap.CreateOptions = BitmapCreateOptions.IgnoreColorProfile;
            bitmap.UriSource = new Uri(path, UriKind.Absolute);
            bitmap.EndInit();
            bitmap.Freeze();
            return bitmap;
        }

        private void UpdateLayoutAfterLoad()
        {
            Dispatcher.BeginInvoke(new Action(() =>
            {
                UpdateFitScale();
                ApplyTransform();
            }), System.Windows.Threading.DispatcherPriority.Loaded);
        }

        private void UpdateFitScale()
        {
            if (_bitmap == null || ImageHost.ActualWidth <= 0 || ImageHost.ActualHeight <= 0)
            {
                _fitScale = 1.0;
                return;
            }
            double naturalWidth = _bitmap.PixelWidth * 96.0 / Math.Max(1, _bitmap.DpiX);
            double naturalHeight = _bitmap.PixelHeight * 96.0 / Math.Max(1, _bitmap.DpiY);
            if (naturalWidth <= 0 || naturalHeight <= 0)
            {
                _fitScale = 1.0;
                return;
            }
            _fitScale = Math.Min(ImageHost.ActualWidth / naturalWidth, ImageHost.ActualHeight / naturalHeight);
        }

        private void UpdateSourceChecks(ImageKind kind)
        {
            _suppressSourceCheck = true;
            SourceOriginalRadio.IsChecked = kind == ImageKind.Original;
            SourceThumbnailRadio.IsChecked = kind == ImageKind.Thumbnail;
            SourcePreviewRadio.IsChecked = kind == ImageKind.Preview;
            _suppressSourceCheck = false;
        }

        private async void Source_Checked(object sender, RoutedEventArgs e)
        {
            if (_suppressSourceCheck) return;
            var radio = sender as RadioButton;
            if (radio == null || radio.Tag == null) return;
            ImageKind kind;
            if (!Enum.TryParse(radio.Tag.ToString(), true, out kind)) return;
            _requestedKind = kind;
            if (kind == _currentKind && PreviewImage.Source != null) return;
            _fitMode = true;
            _zoom = 1.0;
            _offsetX = 0;
            _offsetY = 0;
            await LoadImageAsync(kind, true);
        }

        private void UpdateInfo()
        {
            GalleryItem item = CurrentItem;
            if (item == null || _bitmap == null) return;
            string path = item.GetPath(_currentKind);
            long size = 0;
            try { if (!string.IsNullOrEmpty(path)) size = new FileInfo(path).Length; }
            catch (Exception) { }
            InfoText.Text = _bitmap.PixelWidth.ToString("N0") + " × " + _bitmap.PixelHeight.ToString("N0") +
                            "  ·  " + MainViewModel.FormatBytes(size) + "  ·  " +
                            ImageKindInfo.DisplayName(_currentKind);
            PathText.Text = path ?? string.Empty;
        }

        private void ShowLoading(string text)
        {
            LoadingText.Text = text;
            LoadingOverlay.Visibility = Visibility.Visible;
            ErrorOverlay.Visibility = Visibility.Collapsed;
        }

        private void HideOverlays()
        {
            LoadingOverlay.Visibility = Visibility.Collapsed;
            ErrorOverlay.Visibility = Visibility.Collapsed;
        }

        private void ShowError(string message)
        {
            LoadingOverlay.Visibility = Visibility.Collapsed;
            ErrorMessage.Text = message;
            ErrorOverlay.Visibility = Visibility.Visible;
        }

        private void ApplyTransform()
        {
            if (_zoom < 0.02) _zoom = 0.02;
            if (_zoom > 64.0) _zoom = 64.0;
            double maxX = Math.Max(0, (ImageHost.ActualWidth * _zoom - ImageHost.ActualWidth) / 2);
            double maxY = Math.Max(0, (ImageHost.ActualHeight * _zoom - ImageHost.ActualHeight) / 2);
            _offsetX = Math.Max(-maxX, Math.Min(maxX, _offsetX));
            _offsetY = Math.Max(-maxY, Math.Min(maxY, _offsetY));

            ImageScale.ScaleX = _zoom;
            ImageScale.ScaleY = _zoom;
            ImageTranslate.X = _offsetX;
            ImageTranslate.Y = _offsetY;
            ImageHost.Cursor = _zoom > 1.001 ? Cursors.Hand : Cursors.Arrow;
            UpdateZoomLabel();
        }

        private void UpdateZoomLabel()
        {
            double percent = _fitScale * _zoom * 100.0;
            ZoomText.Text = Math.Max(1, (int)Math.Round(percent)) + "%";
        }

        private void SetZoom(double zoom, bool fitMode)
        {
            _zoom = Math.Max(0.1, Math.Min(64.0, zoom));
            _fitMode = fitMode;
            ApplyTransform();
        }

        private void ZoomIn_Click(object sender, RoutedEventArgs e)
        {
            _fitMode = false;
            SetZoom(_zoom * 1.25, false);
        }

        private void ZoomOut_Click(object sender, RoutedEventArgs e)
        {
            _fitMode = false;
            SetZoom(_zoom / 1.25, false);
        }

        private void Fit_Click(object sender, RoutedEventArgs e)
        {
            _offsetX = 0;
            _offsetY = 0;
            SetZoom(1.0, true);
        }

        private void ActualSize_Click(object sender, RoutedEventArgs e)
        {
            UpdateFitScale();
            if (_fitScale <= 0) return;
            _offsetX = 0;
            _offsetY = 0;
            _fitMode = false;
            SetZoom(1.0 / _fitScale, false);
        }

        private void ImageHost_MouseWheel(object sender, MouseWheelEventArgs e)
        {
            if (_bitmap == null) return;
            _fitMode = false;
            double factor = e.Delta > 0 ? 1.16 : 1.0 / 1.16;
            SetZoom(_zoom * factor, false);
            e.Handled = true;
        }

        private void ImageHost_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            if (_zoom <= 1.001) return;
            _dragging = true;
            _dragStart = e.GetPosition(this);
            _dragStartX = _offsetX;
            _dragStartY = _offsetY;
            ImageHost.CaptureMouse();
            ImageHost.Cursor = Cursors.SizeAll;
            e.Handled = true;
        }

        private void ImageHost_MouseMove(object sender, MouseEventArgs e)
        {
            if (!_dragging) return;
            Point current = e.GetPosition(this);
            _offsetX = _dragStartX + current.X - _dragStart.X;
            _offsetY = _dragStartY + current.Y - _dragStart.Y;
            ApplyTransform();
            ImageHost.Cursor = Cursors.SizeAll;
        }

        private void ImageHost_MouseLeftButtonUp(object sender, MouseButtonEventArgs e)
        {
            if (!_dragging) return;
            _dragging = false;
            ImageHost.ReleaseMouseCapture();
            ImageHost.Cursor = _zoom > 1.001 ? Cursors.Hand : Cursors.Arrow;
        }

        private void ViewerWindow_SizeChanged(object sender, SizeChangedEventArgs e)
        {
            if (!_fitMode && _bitmap != null)
            {
                UpdateFitScale();
                ApplyTransform();
            }
            else if (_fitMode)
            {
                UpdateFitScale();
                ApplyTransform();
            }
        }

        private async void Previous_Click(object sender, RoutedEventArgs e)
        {
            await NavigateAsync(-1);
        }

        private async void Next_Click(object sender, RoutedEventArgs e)
        {
            await NavigateAsync(1);
        }

        private async Task NavigateAsync(int delta)
        {
            if (_items.Count <= 1) return;
            int target = _index + delta;
            if (target < 0) target = _items.Count - 1;
            if (target >= _items.Count) target = 0;
            _index = target;
            UpdateNavigationState();
            GalleryItem item = CurrentItem;
            if (item == null) return;
            bool fallback;
            ImageKind? kind = item.ResolveDisplayKind(_requestedKind, out fallback);
            if (!kind.HasValue)
            {
                PreviewImage.Source = null;
                _bitmap = null;
                InfoText.Text = string.Empty;
                PathText.Text = string.Empty;
                ShowError("这张图片没有可用的原图、缩略图或预览。");
                return;
            }
            _fitMode = true;
            _zoom = 1.0;
            _offsetX = 0;
            _offsetY = 0;
            await LoadImageAsync(kind.Value, true);
        }

        private void Close_Click(object sender, RoutedEventArgs e)
        {
            Close();
        }

        private async void Window_PreviewKeyDown(object sender, KeyEventArgs e)
        {
            switch (e.Key)
            {
                case Key.Escape:
                    Close();
                    e.Handled = true;
                    break;
                case Key.Left:
                    await NavigateAsync(-1);
                    e.Handled = true;
                    break;
                case Key.Right:
                    await NavigateAsync(1);
                    e.Handled = true;
                    break;
                case Key.Add:
                case Key.OemPlus:
                    _fitMode = false;
                    SetZoom(_zoom * 1.25, false);
                    e.Handled = true;
                    break;
                case Key.Subtract:
                case Key.OemMinus:
                    _fitMode = false;
                    SetZoom(_zoom / 1.25, false);
                    e.Handled = true;
                    break;
                case Key.D0:
                case Key.NumPad0:
                    Fit_Click(this, new RoutedEventArgs());
                    e.Handled = true;
                    break;
                case Key.D1:
                case Key.NumPad1:
                    ActualSize_Click(this, new RoutedEventArgs());
                    e.Handled = true;
                    break;
            }
        }

        protected override void OnClosed(EventArgs e)
        {
            _loadCts?.Cancel();
            base.OnClosed(e);
        }

    }
}
