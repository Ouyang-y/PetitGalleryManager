using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using GalleryAssistant.Models;

namespace GalleryAssistant
{
    public partial class ImportTrimWindow : Window
    {
        private readonly ObservableCollection<TrimItem> _items = new ObservableCollection<TrimItem>();
        private readonly int _remainingSlots;
        private readonly HashSet<string> _builtInIds;

        public ImportTrimWindow(Window owner, IList<GalleryItem> items, ISet<string> builtInIds, int remainingSlots)
        {
            InitializeComponent();
            if (owner != null) Owner = owner;
            _remainingSlots = Math.Max(0, remainingSlots);
            _builtInIds = new HashSet<string>(builtInIds ?? Enumerable.Empty<string>(),
                StringComparer.OrdinalIgnoreCase);
            foreach (GalleryItem item in items ?? new List<GalleryItem>())
            {
                var trimItem = new TrimItem
                {
                    Item = item,
                    Id = item.Id,
                    ImagePath = item.DisplayImagePath,
                    IsDuplicate = _builtInIds.Contains(item.Id),
                    IsSelected = true
                };
                trimItem.PropertyChanged += TrimItem_PropertyChanged;
                _items.Add(trimItem);
            }
            TrimList.ItemsSource = _items;
            UpdateSummary();
        }

        public List<GalleryItem> SelectedItems { get; private set; }

        private void TrimItem_PropertyChanged(object sender, PropertyChangedEventArgs e)
        {
            if (e.PropertyName == "IsSelected") UpdateSummary();
        }

        private void UpdateSummary()
        {
            int selectedNew = _items.Count(i => !i.IsDuplicate && i.IsSelected);
            int over = Math.Max(0, selectedNew - _remainingSlots);
            CurrentSummaryText.Text = "当前新增已勾选 " + selectedNew + " 张";
            SlotSummaryText.Text = "内置剩余 " + _remainingSlots + " 个位置";
            if (over > 0)
            {
                HintText.Text = "内置图库只剩 " + _remainingSlots + " 个位置，还需要取消勾选 " + over +
                                " 张新增图片。已在内置图库的编号会自动跳过，不占新增数量。";
            }
            else
            {
                HintText.Text = "数量已满足导入条件。内置已有编号会自动跳过，不会覆盖内置数据。";
            }
            ImportButton.IsEnabled = selectedNew > 0 && over == 0;
        }

        private void Import_Click(object sender, RoutedEventArgs e)
        {
            int selectedNew = _items.Count(i => !i.IsDuplicate && i.IsSelected);
            if (selectedNew <= 0 || selectedNew > _remainingSlots) return;
            SelectedItems = _items.Where(i => i.IsSelected).Select(i => i.Item).ToList();
            DialogResult = true;
        }

        private void Cancel_Click(object sender, RoutedEventArgs e)
        {
            SelectedItems = null;
            DialogResult = false;
        }

        private void TrimRow_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            var source = e.OriginalSource as DependencyObject;
            if (source != null && FindAncestor<CheckBox>(source) != null) return;
            var row = sender as FrameworkElement;
            var item = row != null ? row.DataContext as TrimItem : null;
            if (item == null) return;
            item.IsSelected = !item.IsSelected;
            e.Handled = true;
        }

        private static T FindAncestor<T>(DependencyObject source) where T : DependencyObject
        {
            DependencyObject current = source;
            while (current != null)
            {
                var typed = current as T;
                if (typed != null) return typed;
                current = VisualTreeHelper.GetParent(current);
            }
            return null;
        }

        private sealed class TrimItem : INotifyPropertyChanged
        {
            private bool _isSelected;
            public GalleryItem Item { get; set; }
            public string Id { get; set; }
            public string ImagePath { get; set; }
            public bool IsDuplicate { get; set; }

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

            public event PropertyChangedEventHandler PropertyChanged;

            private void OnPropertyChanged([CallerMemberName] string name = null)
            {
                PropertyChangedEventHandler handler = PropertyChanged;
                if (handler != null) handler(this, new PropertyChangedEventArgs(name));
            }
        }
    }
}
