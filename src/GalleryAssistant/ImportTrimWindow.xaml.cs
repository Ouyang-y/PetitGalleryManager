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
        private readonly AlbumCapacity _capacity;
        private readonly HashSet<string> _builtInIds;

        public ImportTrimWindow(Window owner, IList<GalleryItem> items, ISet<string> builtInIds, AlbumCapacity capacity)
        {
            InitializeComponent();
            if (owner != null) Owner = owner;
            _capacity = capacity;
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
            var warning = _capacity.Check(_items.Where(i => !i.IsDuplicate && i.IsSelected).Select(i => i.Item));
            CurrentSummaryText.Text = "当前新增 " + selectedNew + " 张";
            SlotSummaryText.Text = "剩余 " + _capacity.FreeText;
            HintText.Text = warning ?? "已满足容量条件，重复编号会自动跳过。";
            ImportButton.IsEnabled = selectedNew > 0 && warning == null;
        }

        private void Import_Click(object sender, RoutedEventArgs e)
        {
            int selectedNew = _items.Count(i => !i.IsDuplicate && i.IsSelected);
            if (selectedNew <= 0 || !ImportButton.IsEnabled) return;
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
