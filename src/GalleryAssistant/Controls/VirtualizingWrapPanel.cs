using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;

namespace GalleryAssistant.Controls
{
    /// <summary>
    /// A wrap panel that only realizes the items inside the viewport.
    /// Implements IScrollInfo so it can be used as the ItemsPanel of a virtualizing ItemsControl.
    /// </summary>
    public sealed class VirtualizingWrapPanel : VirtualizingPanel, IScrollInfo
    {
        public static readonly DependencyProperty ItemWidthProperty = DependencyProperty.Register(
            "ItemWidth", typeof(double), typeof(VirtualizingWrapPanel),
            new FrameworkPropertyMetadata(188.0, FrameworkPropertyMetadataOptions.AffectsMeasure, OnItemSizeChanged));

        public static readonly DependencyProperty ItemHeightProperty = DependencyProperty.Register(
            "ItemHeight", typeof(double), typeof(VirtualizingWrapPanel),
            new FrameworkPropertyMetadata(188.0, FrameworkPropertyMetadataOptions.AffectsMeasure, OnItemSizeChanged));

        public static readonly DependencyProperty PaddingProperty = DependencyProperty.Register(
            "Padding", typeof(Thickness), typeof(VirtualizingWrapPanel),
            new FrameworkPropertyMetadata(new Thickness(10), FrameworkPropertyMetadataOptions.AffectsMeasure));

        private Size _extent = new Size(0, 0);
        private Size _viewport = new Size(0, 0);
        private Point _offset = new Point(0, 0);
        private int _columns = 1;
        private int _rows = 1;
        private ScrollViewer _scrollOwner;

        public VirtualizingWrapPanel()
        {
            Focusable = false;
        }

        public double ItemWidth
        {
            get { return (double)GetValue(ItemWidthProperty); }
            set { SetValue(ItemWidthProperty, value); }
        }

        public double ItemHeight
        {
            get { return (double)GetValue(ItemHeightProperty); }
            set { SetValue(ItemHeightProperty, value); }
        }

        public Thickness Padding
        {
            get { return (Thickness)GetValue(PaddingProperty); }
            set { SetValue(PaddingProperty, value); }
        }

        public int Columns
        {
            get { return _columns; }
        }

        private static void OnItemSizeChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
        {
            var panel = (VirtualizingWrapPanel)d;
            panel.InvalidateMeasure();
            if (panel._scrollOwner != null) panel._scrollOwner.InvalidateScrollInfo();
        }

        protected override Size MeasureOverride(Size availableSize)
        {
            ItemsControl owner = ItemsControl.GetItemsOwner(this);
            int itemCount = owner != null ? owner.Items.Count : 0;
            double viewportWidth = double.IsInfinity(availableSize.Width)
                ? Math.Max(0, ActualWidth)
                : availableSize.Width;
            double viewportHeight = double.IsInfinity(availableSize.Height)
                ? Math.Max(0, _scrollOwner != null ? _scrollOwner.ViewportHeight : ActualHeight)
                : availableSize.Height;

            if (viewportWidth <= 0) viewportWidth = Math.Max(0, ActualWidth);
            if (viewportHeight <= 0) viewportHeight = Math.Max(0, ActualHeight);

            double contentWidth = Math.Max(1, viewportWidth - Padding.Left - Padding.Right);
            _columns = Math.Max(1, (int)Math.Floor(contentWidth / Math.Max(1, ItemWidth)));
            _rows = itemCount == 0 ? 0 : (int)Math.Ceiling(itemCount / (double)_columns);

            _viewport = new Size(viewportWidth, viewportHeight);
            _extent = new Size(viewportWidth, _rows * ItemHeight + Padding.Top + Padding.Bottom);
            CoerceOffsets();

            if (itemCount == 0)
            {
                CleanupContainers(0, -1);
                return new Size(viewportWidth, viewportHeight);
            }

            double top = _offset.Y - Padding.Top;
            int firstRow = Math.Max(0, (int)Math.Floor(top / ItemHeight) - 1);
            int lastRow = Math.Min(_rows - 1,
                (int)Math.Ceiling((top + viewportHeight) / ItemHeight) + 1);
            int firstIndex = Math.Min(itemCount - 1, firstRow * _columns);
            int lastIndex = Math.Min(itemCount - 1, (lastRow + 1) * _columns - 1);
            if (lastIndex < firstIndex) lastIndex = firstIndex;

            CleanupContainers(firstIndex, lastIndex);
            RealizeRange(firstIndex, lastIndex);

            for (int i = 0; i < InternalChildren.Count; i++)
            {
                InternalChildren[i].Measure(new Size(ItemWidth, ItemHeight));
            }

            if (_scrollOwner != null) _scrollOwner.InvalidateScrollInfo();
            return new Size(viewportWidth, viewportHeight);
        }

        protected override Size ArrangeOverride(Size finalSize)
        {
            IItemContainerGenerator generator = ItemContainerGenerator;
            for (int i = 0; i < InternalChildren.Count; i++)
            {
                UIElement child = InternalChildren[i];
                GeneratorPosition position = new GeneratorPosition(i, 0);
                int itemIndex = generator.IndexFromGeneratorPosition(position);
                if (itemIndex < 0) continue;
                int row = itemIndex / Math.Max(1, _columns);
                int column = itemIndex % Math.Max(1, _columns);
                double x = Padding.Left + column * ItemWidth;
                double y = Padding.Top + row * ItemHeight - _offset.Y;
                child.Arrange(new Rect(x, y, ItemWidth, ItemHeight));
            }
            return finalSize;
        }

        protected override void OnItemsChanged(object sender, ItemsChangedEventArgs args)
        {
            base.OnItemsChanged(sender, args);
            if (args.Action == System.Collections.Specialized.NotifyCollectionChangedAction.Reset)
            {
                _offset = new Point(0, 0);
                if (_scrollOwner != null) _scrollOwner.InvalidateScrollInfo();
            }
            InvalidateMeasure();
        }

        private void CleanupContainers(int firstIndex, int lastIndex)
        {
            IItemContainerGenerator generator = ItemContainerGenerator;
            for (int i = InternalChildren.Count - 1; i >= 0; i--)
            {
                GeneratorPosition position = new GeneratorPosition(i, 0);
                int itemIndex = generator.IndexFromGeneratorPosition(position);
                if (itemIndex < firstIndex || itemIndex > lastIndex)
                {
                    generator.Remove(position, 1);
                    RemoveInternalChildRange(i, 1);
                }
            }
        }

        private void RealizeRange(int firstIndex, int lastIndex)
        {
            IItemContainerGenerator generator = ItemContainerGenerator;
            GeneratorPosition startPosition = generator.GeneratorPositionFromIndex(firstIndex);
            int childIndex = startPosition.Offset == 0 ? startPosition.Index : startPosition.Index + 1;

            using (generator.StartAt(startPosition, GeneratorDirection.Forward, true))
            {
                for (int itemIndex = firstIndex; itemIndex <= lastIndex; itemIndex++, childIndex++)
                {
                    bool newlyRealized;
                    var child = generator.GenerateNext(out newlyRealized) as UIElement;
                    if (child == null) continue;
                    if (newlyRealized)
                    {
                        if (childIndex >= InternalChildren.Count)
                        {
                            AddInternalChild(child);
                        }
                        else
                        {
                            InsertInternalChild(childIndex, child);
                        }
                        generator.PrepareItemContainer(child);
                    }
                    else
                    {
                        // A recycled container is already present at childIndex.
                    }
                }
            }
        }

        private void CoerceOffsets()
        {
            double maxY = Math.Max(0, _extent.Height - _viewport.Height);
            double y = Math.Max(0, Math.Min(_offset.Y, maxY));
            if (Math.Abs(y - _offset.Y) > 0.01)
            {
                _offset.Y = y;
            }
        }

        public void ScrollToTop()
        {
            SetVerticalOffset(0);
        }

        public void ScrollIndexIntoView(int itemIndex)
        {
            if (itemIndex < 0) return;
            int row = itemIndex / Math.Max(1, _columns);
            double top = Padding.Top + row * ItemHeight;
            double bottom = top + ItemHeight;
            if (top < _offset.Y)
            {
                SetVerticalOffset(top);
            }
            else if (bottom > _offset.Y + _viewport.Height)
            {
                SetVerticalOffset(bottom - _viewport.Height);
            }
        }

        // IScrollInfo
        public bool CanHorizontallyScroll { get; set; }
        public bool CanVerticallyScroll { get; set; }
        public double ExtentWidth { get { return _extent.Width; } }
        public double ExtentHeight { get { return _extent.Height; } }
        public double ViewportWidth { get { return _viewport.Width; } }
        public double ViewportHeight { get { return _viewport.Height; } }
        public double HorizontalOffset { get { return 0; } }
        public double VerticalOffset { get { return _offset.Y; } }
        public ScrollViewer ScrollOwner
        {
            get { return _scrollOwner; }
            set { _scrollOwner = value; }
        }

        public void LineUp() { SetVerticalOffset(VerticalOffset - 48); }
        public void LineDown() { SetVerticalOffset(VerticalOffset + 48); }
        public void LineLeft() { }
        public void LineRight() { }
        public void MouseWheelUp() { SetVerticalOffset(VerticalOffset - Math.Max(60, ItemHeight * 1.7)); }
        public void MouseWheelDown() { SetVerticalOffset(VerticalOffset + Math.Max(60, ItemHeight * 1.7)); }
        public void MouseWheelLeft() { }
        public void MouseWheelRight() { }
        public void PageUp() { SetVerticalOffset(VerticalOffset - Math.Max(48, ViewportHeight - ItemHeight)); }
        public void PageDown() { SetVerticalOffset(VerticalOffset + Math.Max(48, ViewportHeight - ItemHeight)); }
        public void PageLeft() { }
        public void PageRight() { }

        public void SetHorizontalOffset(double offset)
        {
        }

        public void SetVerticalOffset(double offset)
        {
            double maxY = Math.Max(0, _extent.Height - _viewport.Height);
            offset = Math.Max(0, Math.Min(offset, maxY));
            if (Math.Abs(offset - _offset.Y) < 0.01) return;
            _offset.Y = offset;
            if (_scrollOwner != null) _scrollOwner.InvalidateScrollInfo();
            InvalidateMeasure();
        }

        public Rect MakeVisible(Visual visual, Rect rectangle)
        {
            var element = visual as DependencyObject;
            int childIndex = -1;
            for (int i = 0; i < InternalChildren.Count; i++)
            {
                if (ReferenceEquals(InternalChildren[i], visual) ||
                    (element != null && IsDescendantOf(element, InternalChildren[i])))
                {
                    childIndex = i;
                    break;
                }
            }
            if (childIndex < 0) return rectangle;

            int itemIndex = ItemContainerGenerator.IndexFromGeneratorPosition(new GeneratorPosition(childIndex, 0));
            if (itemIndex < 0) return rectangle;
            int row = itemIndex / Math.Max(1, _columns);
            double top = Padding.Top + row * ItemHeight;
            double bottom = top + ItemHeight;
            if (top < _offset.Y)
            {
                SetVerticalOffset(top);
            }
            else if (bottom > _offset.Y + _viewport.Height)
            {
                SetVerticalOffset(bottom - _viewport.Height);
            }
            return new Rect(0, top, ItemWidth, ItemHeight);
        }

        private static bool IsDescendantOf(DependencyObject child, DependencyObject ancestor)
        {
            DependencyObject current = child;
            while (current != null)
            {
                if (ReferenceEquals(current, ancestor)) return true;
                DependencyObject parent = VisualTreeHelper.GetParent(current);
                if (parent == null && current is FrameworkContentElement)
                {
                    parent = ((FrameworkContentElement)current).Parent;
                }
                current = parent;
            }
            return false;
        }
    }
}
