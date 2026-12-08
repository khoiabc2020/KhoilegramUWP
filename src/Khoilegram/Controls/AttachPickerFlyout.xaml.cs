using System;
using System.Collections.Specialized;
using System.ComponentModel;
using Khoilegram.Collections;
using Khoilegram.Entities;
using Khoilegram.ViewModels;
using Windows.UI.Xaml;
using Windows.UI.Xaml.Controls;

namespace Khoilegram.Controls
{
    public sealed partial class AttachPickerFlyout : UserControl
    {
        private readonly MediaLibraryCollection _mediaLibrary;
        private bool _syncingSelection;

        public bool InlineSelectionEnabled { get; set; } = true;

        public DialogViewModel ViewModel => DataContext as DialogViewModel;

        public AttachPickerFlyout()
        {
            InitializeComponent();
            SelectedItems = new System.Collections.Generic.List<StorageMedia>();
            _mediaLibrary = MediaLibraryCollection.GetForCurrentView();
            Library.ItemsSource = _mediaLibrary;
        }

        private System.Collections.Generic.IList<StorageMedia> SelectedItems
        {
            get;
        }

        private void OnLoaded(object sender, RoutedEventArgs e)
        {
            _mediaLibrary.CollectionChanged -= MediaLibrary_CollectionChanged;
            _mediaLibrary.CollectionChanged += MediaLibrary_CollectionChanged;
            ((INotifyPropertyChanged)_mediaLibrary).PropertyChanged -= MediaLibrary_PropertyChanged;
            ((INotifyPropertyChanged)_mediaLibrary).PropertyChanged += MediaLibrary_PropertyChanged;
            SetTileSize();
            UpdateEmptyLabel();
        }

        private void OnUnloaded(object sender, RoutedEventArgs e)
        {
            _mediaLibrary.CollectionChanged -= MediaLibrary_CollectionChanged;
            ((INotifyPropertyChanged)_mediaLibrary).PropertyChanged -= MediaLibrary_PropertyChanged;
        }

        private void MediaLibrary_CollectionChanged(object sender, NotifyCollectionChangedEventArgs e)
        {
            UpdateEmptyLabel();
        }

        private void MediaLibrary_PropertyChanged(object sender, PropertyChangedEventArgs e)
        {
            if (e.PropertyName == nameof(MediaLibraryCollection.IsLoading))
            {
                UpdateEmptyLabel();
            }
        }

        private void UpdateEmptyLabel()
        {
            EmptyLabel.Visibility = _mediaLibrary.Count == 0 && !_mediaLibrary.IsLoading
                ? Visibility.Visible : Visibility.Collapsed;
        }

        private void Library_SizeChanged(object sender, SizeChangedEventArgs e)
        {
            SetTileSize();
        }

        private void SetTileSize()
        {
            if (Library.ItemsPanelRoot is ItemsWrapGrid panel && Library.ActualWidth > 0)
            {
                var size = Math.Max(1, Math.Floor((Library.ActualWidth - 6) / 3));
                panel.ItemWidth = size;
                panel.ItemHeight = size;
            }
        }

        public void ResetSelection()
        {
            if (SelectedItems.Count > 0)
            {
                SelectedItems.Clear();
                Library.ItemsSource = null;
                Library.ItemsSource = _mediaLibrary;
            }
            ItemSelectionChanged?.Invoke(this, new MediaSelectedItemsEventArgs(SelectedItems));
        }

        private void CheckBox_Unchecked(object sender, RoutedEventArgs e)
        {
            if (!_syncingSelection && sender is FrameworkElement fe && fe.DataContext is StorageMedia media && SelectedItems.Remove(media))
            {
                PublishSelection();
            }
        }

        private void CheckBox_Checked(object sender, RoutedEventArgs e)
        {
            if (!_syncingSelection && InlineSelectionEnabled && sender is FrameworkElement fe && fe.DataContext is StorageMedia media && !SelectedItems.Contains(media))
            {
                SelectedItems.Add(media);
                PublishSelection();
            }
        }

        private void CheckBox_Loaded(object sender, RoutedEventArgs e)
        {
            SyncCheckBox(sender as CheckBox);
        }

        private void CheckBox_ContextChanged(FrameworkElement sender, DataContextChangedEventArgs e)
        {
            SyncCheckBox(sender as CheckBox);
        }

        private void SyncCheckBox(CheckBox checkBox)
        {
            if (checkBox == null)
            {
                return;
            }
            _syncingSelection = true;
            checkBox.Visibility = InlineSelectionEnabled ? Visibility.Visible : Visibility.Collapsed;
            var index = checkBox.DataContext is StorageMedia media ? SelectedItems.IndexOf(media) : -1;
            checkBox.IsChecked = index >= 0;
            checkBox.Content = index >= 0 ? (index + 1).ToString() : string.Empty;
            _syncingSelection = false;
        }

        private void Library_ItemClick(object sender, ItemClickEventArgs e)
        {
            if (!(e.ClickedItem is StorageMedia media))
            {
                return;
            }
            if (!InlineSelectionEnabled)
            {
                ItemClick?.Invoke(this, new MediaSelectedEventArgs(media, true));
                return;
            }
            if (!SelectedItems.Remove(media))
            {
                SelectedItems.Add(media);
            }
            PublishSelection();
        }

        private void PublishSelection()
        {
            if (Library.ItemsPanelRoot is Panel panel)
            {
                foreach (var child in panel.Children)
                {
                    var root = (child as GridViewItem)?.ContentTemplateRoot as FrameworkElement;
                    SyncCheckBox(root?.FindName("PickCheck") as CheckBox);
                }
            }
            ItemSelectionChanged?.Invoke(this, new MediaSelectedItemsEventArgs(SelectedItems));
        }

        public event EventHandler<MediaSelectedEventArgs> ItemClick;
        public event EventHandler<MediaSelectedItemsEventArgs> ItemSelectionChanged;
    }

    public class MediaSelectedEventArgs
    {
        public StorageMedia Item { get; private set; }

        public bool IsLocal { get; private set; }

        public MediaSelectedEventArgs(StorageMedia item, bool local)
        {
            Item = item;
            IsLocal = local;
        }
    }

    public class MediaSelectedItemsEventArgs
    {
        public System.Collections.Generic.IList<StorageMedia> SelectedItems { get; private set; }

        public MediaSelectedItemsEventArgs(System.Collections.Generic.IList<StorageMedia> selectedItems)
        {
            SelectedItems = selectedItems;
        }
    }
}
