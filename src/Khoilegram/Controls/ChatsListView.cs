using System;
using System.Collections.Generic;
using System.Diagnostics;
using Telegram.Td.Api;
using Khoilegram.Common;
using Khoilegram.Controls.Cells;
using Khoilegram.Services;
using Khoilegram.ViewModels;
using Windows.Devices.Input;
using Point = Windows.Foundation.Point;
using Windows.UI.Xaml;
using Windows.UI.Xaml.Automation.Peers;
using Windows.UI.Xaml.Controls;
using Windows.UI.Xaml.Controls.Primitives;
using Windows.UI.Xaml.Input;
using Windows.UI.Xaml.Media;

namespace Khoilegram.Controls
{
    public class ChatsListView : SelectListView
    {
        public ChatsViewModel ViewModel => DataContext as ChatsViewModel;

        public MasterDetailState _viewState;

        private const double ScrollTapDelaySeconds = 0.14;
        private readonly bool _isMobile = !ApiInfo.IsFullExperience;
        private long _lastScrollStamp;
        private ScrollViewer _touchScrollHost;
        private Point _touchOrigin;
        private uint? _activeTouch;
        private long? _pressedChatId;
        private bool _touchDragged;
        private bool _scrolling;

        internal bool SuppressTouchActivation => _activeTouch.HasValue
            && (_touchDragged || _scrolling
                || (_lastScrollStamp != 0 && Stopwatch.GetTimestamp() - _lastScrollStamp < Stopwatch.Frequency * ScrollTapDelaySeconds));

        public ChatsListView()
        {
            ContainerContentChanging += OnContainerContentChanging;
            RegisterPropertyChangedCallback(SelectionModeProperty, OnSelectionModeChanged);

            if (_isMobile)
            {
                ItemClick += NativeMobileItemClick;
                AddHandler(TappedEvent, new TappedEventHandler(NativeMobileTouchTapped), true);
                IsItemClickEnabled = true;
            }

            Loaded += OnTouchListLoaded;
            Unloaded += OnTouchListUnloaded;
            AddHandler(PointerPressedEvent, new PointerEventHandler(TrackTouchPressed), true);
            AddHandler(PointerMovedEvent, new PointerEventHandler(TrackTouchMoved), true);
            AddHandler(PointerReleasedEvent, new PointerEventHandler(TrackTouchMoved), true);
            AddHandler(PointerCanceledEvent, new PointerEventHandler(TrackTouchCanceled), true);
            AddHandler(PointerCaptureLostEvent, new PointerEventHandler(TrackTouchCaptureLost), true);
            AddHandler(KeyDownEvent, new KeyEventHandler(ClearTouchForKeyboard), true);
        }

        private void OnTouchListLoaded(object sender, RoutedEventArgs e)
        {
            if (_isMobile)
            {
                IsItemClickEnabled = SelectionMode2 != ListViewSelectionMode.Multiple;
            }
            if (_touchScrollHost != null)
            {
                return;
            }

            _touchScrollHost = this.GetScrollViewer();
            if (_touchScrollHost != null)
            {
                _touchScrollHost.ViewChanging += TouchList_ViewChanging;
                _touchScrollHost.ViewChanged += TouchList_ViewChanged;
            }
        }

        private void OnTouchListUnloaded(object sender, RoutedEventArgs e)
        {
            if (_touchScrollHost != null)
            {
                _touchScrollHost.ViewChanging -= TouchList_ViewChanging;
                _touchScrollHost.ViewChanged -= TouchList_ViewChanged;
                _touchScrollHost = null;
            }

            _activeTouch = null;
            _pressedChatId = null;
            _scrolling = false;
            _lastScrollStamp = 0;
        }

        private void TrackTouchPressed(object sender, PointerRoutedEventArgs e)
        {
            _activeTouch = e.Pointer.PointerDeviceType == PointerDeviceType.Touch ? (uint?)e.Pointer.PointerId : null;
            _touchDragged = _scrolling;
            _pressedChatId = null;
            if (_activeTouch.HasValue)
            {
                _touchOrigin = e.GetCurrentPoint(this).Position;
                if (_isMobile && FindTouchContainer(e.OriginalSource) is ChatsListViewItem container &&
                    ItemFromContainer(container) is Chat chat)
                {
                    _pressedChatId = chat.Id;
                }
            }
        }

        private void TrackTouchMoved(object sender, PointerRoutedEventArgs e)
        {
            if (_activeTouch == e.Pointer.PointerId && !_touchDragged)
            {
                var position = e.GetCurrentPoint(this).Position;
                var x = position.X - _touchOrigin.X;
                var y = position.Y - _touchOrigin.Y;
                _touchDragged = x * x + y * y >= 64;
            }
        }

        private void TrackTouchCanceled(object sender, PointerRoutedEventArgs e)
        {
            if (_activeTouch == e.Pointer.PointerId)
            {
                _touchDragged = true;
            }
        }

        private void TrackTouchCaptureLost(object sender, PointerRoutedEventArgs e)
        {
            if (_activeTouch == e.Pointer.PointerId && e.Pointer.IsInContact)
            {
                _touchDragged = true;
            }
        }

        private void ClearTouchForKeyboard(object sender, KeyRoutedEventArgs e)
        {
            _activeTouch = null;
        }

        private void TouchList_ViewChanging(object sender, ScrollViewerViewChangingEventArgs e)
        {
            if (sender is ScrollViewer scroll && Math.Abs(e.NextView.VerticalOffset - scroll.VerticalOffset) > 0.5)
            {
                _scrolling = true;
                _lastScrollStamp = Stopwatch.GetTimestamp();
                _touchDragged = _activeTouch.HasValue;
            }
        }

        private void TouchList_ViewChanged(object sender, ScrollViewerViewChangedEventArgs e)
        {
            if (_scrolling || e.IsIntermediate)
            {
                _lastScrollStamp = Stopwatch.GetTimestamp();
            }
            _scrolling = e.IsIntermediate;
        }

        private void NativeMobileItemClick(object sender, ItemClickEventArgs e)
        {
            if (_activeTouch.HasValue || !(e.ClickedItem is Chat chat))
            {
                return;
            }

            var container = ContainerFromItem(chat) as SelectorItem;
            if (container?.ContentTemplateRoot is ChatCell cell)
            {
                cell.ActivateChat();
            }
        }

        private void NativeMobileTouchTapped(object sender, TappedRoutedEventArgs e)
        {
            if (e.PointerDeviceType != PointerDeviceType.Touch || !_activeTouch.HasValue ||
                _touchDragged || _scrolling || SelectionMode2 == ListViewSelectionMode.Multiple ||
                !(FindTouchContainer(e.OriginalSource) is ChatsListViewItem container) ||
                !(ItemFromContainer(container) is Chat chat) || chat.Id != _pressedChatId ||
                !(container.ContentTemplateRoot is ChatCell cell))
            {
                return;
            }

            _pressedChatId = null;
            e.Handled = true;
            cell.ActivateChat();
        }

        private ChatsListViewItem FindTouchContainer(object source)
        {
            var element = source as UIElement;
            while (element != null && element != this)
            {
                if (element is ChatsListViewItem item)
                {
                    return item;
                }
                element = VisualTreeHelper.GetParent(element) as UIElement;
            }
            return null;
        }

        private void ConfigureMobileHitTarget(ChatCell cell)
        {
            if (_isMobile)
            {
                cell.IsHitTestVisible = SelectionMode2 == ListViewSelectionMode.Multiple;
            }
        }

        #region Selection

        public ListViewSelectionMode SelectionMode2
        {
            get { return (ListViewSelectionMode)GetValue(SelectionMode2Property); }
            set { SetValue(SelectionMode2Property, value); }
        }

        public static readonly DependencyProperty SelectionMode2Property =
            DependencyProperty.Register("SelectionMode2", typeof(ListViewSelectionMode), typeof(ChatsListView), new PropertyMetadata(ListViewSelectionMode.None, OnSelectionModeChanged));

        private static void OnSelectionModeChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
        {
            ((ChatsListView)d).OnSelectionModeChanged((ListViewSelectionMode)e.NewValue, (ListViewSelectionMode)e.OldValue);
        }

        private void OnSelectionModeChanged(ListViewSelectionMode newValue, ListViewSelectionMode oldValue)
        {
            if (_isMobile)
            {
                IsItemClickEnabled = newValue != ListViewSelectionMode.Multiple;
            }

            var panel = ItemsPanelRoot as ItemsStackPanel;
            if (panel == null)
            {
                return;
            }

            for (int i = panel.FirstCacheIndex; i <= panel.LastCacheIndex; i++)
            {
                var container = ContainerFromIndex(i) as ListViewItem;
                if (container == null)
                {
                    continue;
                }

                var content = container.ContentTemplateRoot as ChatCell;
                if (content != null)
                {
                    var item = ItemFromContainer(container);
                    content.UpdateViewState(item as Chat, SelectedItem2 == item && SelectionMode2 == ListViewSelectionMode.Single, _viewState == MasterDetailState.Compact, ViewModel.Settings.UseThreeLinesLayout);
                    content.SetSelectionMode(newValue, true);
                    ConfigureMobileHitTarget(content);
                }
            }

            //if (newValue != oldValue)
            //{
            //    ViewModel.SelectedItems.Clear();
            //}
        }

        public object SelectedItem2
        {
            get { return (object)GetValue(SelectedItem2Property); }
            set { SetValue(SelectedItem2Property, value); }
        }

        public static readonly DependencyProperty SelectedItem2Property =
            DependencyProperty.Register("SelectedItem2", typeof(object), typeof(ChatsListView), new PropertyMetadata(ListViewSelectionMode.None, OnSelectedItemChanged));

        private static void OnSelectedItemChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
        {
            ((ChatsListView)d).OnSelectedItemChanged((object)e.NewValue, (object)e.OldValue);
        }

        private void OnSelectedItemChanged(object newValue, object oldValue)
        {
            var panel = ItemsPanelRoot as ItemsStackPanel;
            if (panel == null)
            {
                return;
            }

            for (int i = panel.FirstCacheIndex; i <= panel.LastCacheIndex; i++)
            {
                var container = ContainerFromIndex(i) as ListViewItem;
                if (container == null)
                {
                    continue;
                }

                var content = container.ContentTemplateRoot as ChatCell;
                if (content != null)
                {
                    var item = ItemFromContainer(container);
                    content.UpdateViewState(item as Chat, SelectedItem2 == item && SelectionMode2 == ListViewSelectionMode.Single, _viewState == MasterDetailState.Compact, ViewModel.Settings.UseThreeLinesLayout);
                    content.SetSelectionMode(SelectionMode2, false);
                }
            }

            //if (newValue != oldValue)
            //{
            //    ViewModel.SelectedItems.Clear();
            //}
        }

        public void SetSelectedItems(IList<Chat> chats)
        {
            var panel = ItemsPanelRoot as ItemsStackPanel;
            if (panel == null)
            {
                return;
            }

            for (int i = panel.FirstCacheIndex; i <= panel.LastCacheIndex; i++)
            {
                var container = ContainerFromIndex(i) as ListViewItem;
                if (container == null)
                {
                    continue;
                }

                var content = container.ContentTemplateRoot as ChatCell;
                if (content != null)
                {
                    content.SetSelectionMode(SelectionMode2, false);
                }
            }
        }

        #endregion

        private void OnContainerContentChanging(ListViewBase sender, ContainerContentChangingEventArgs args)
        {
            if (args.InRecycleQueue)
            {
                return;
            }

            if (args.Phase == 1)
            {
                if (args.ItemContainer.ContentTemplateRoot is ChatCell photoCell && args.Item is Chat photoChat)
                {
                    photoCell.UpdateChatPreviewImages(photoChat);
                }
                args.Handled = true;
                return;
            }

            args.ItemContainer.Tag = args.Item;

            var content = args.ItemContainer.ContentTemplateRoot as ChatCell;
            if (content != null && args.Item is Chat chat)
            {
                content.UpdateService(ViewModel.ProtoService, ViewModel);
                content.UpdateViewState(chat, SelectedItem2 == args.Item && SelectionMode2 == ListViewSelectionMode.Single, _viewState == MasterDetailState.Compact, ViewModel.Settings.UseThreeLinesLayout);
                content.UpdateChat(ViewModel.ProtoService, ViewModel, chat, ViewModel.Items.ChatList, loadPhoto: false);
                args.RegisterUpdateCallback(OnContainerContentChanging);
                content.SetSelectionMode(SelectionMode2, false);
                ConfigureMobileHitTarget(content);
                args.Handled = true;
            }
        }

        private void OnSelectionModeChanged(DependencyObject sender, DependencyProperty dp)
        {
            UpdateVisibleChats();
        }

        public void UpdateViewState(MasterDetailState state)
        {
            _viewState = state;
            UpdateVisibleChats();
        }

        private void UpdateVisibleChats()
        {
            var panel = ItemsPanelRoot as ItemsStackPanel;
            if (panel == null)
            {
                return;
            }

            for (int i = panel.FirstCacheIndex; i <= panel.LastCacheIndex; i++)
            {
                var container = ContainerFromIndex(i) as ListViewItem;
                if (container == null)
                {
                    continue;
                }

                var content = container.ContentTemplateRoot as ChatCell;
                if (content != null)
                {
                    var item = ItemFromContainer(container);
                    content.UpdateViewState(item as Chat, SelectedItem2 == item && SelectionMode2 == ListViewSelectionMode.Single, _viewState == MasterDetailState.Compact, ViewModel.Settings.UseThreeLinesLayout);
                }
            }
        }

        protected override DependencyObject GetContainerForItemOverride()
        {
            return new ChatsListViewItem(this);
        }
    }

    public class ChatsListViewItem : ListViewItem
    {
        private ChatsListView _list;

        public ChatsListViewItem()
        {

        }

        protected override AutomationPeer OnCreateAutomationPeer()
        {
            return new ChatsListViewItemAutomationPeer(this);
        }

        public ChatsListViewItem(ChatsListView list)
        {
            _list = list;
            //RegisterPropertyChangedCallback(IsSelectedProperty, OnSelectedChanged);
        }

        private void OnSelectedChanged(DependencyObject sender, DependencyProperty dp)
        {
            var content = ContentTemplateRoot as ChatCell;
            if (content != null)
            {
                content.UpdateViewState(_list.ItemFromContainer(this) as Chat, this.IsSelected && _list.SelectionMode == ListViewSelectionMode.Single, _list._viewState == MasterDetailState.Compact, SettingsService.Current.UseThreeLinesLayout);
            }
        }
    }

    public class ChatsListViewItemAutomationPeer : ListViewItemAutomationPeer
    {
        private ChatsListViewItem _owner;

        public ChatsListViewItemAutomationPeer(ChatsListViewItem owner)
            : base(owner)
        {
            _owner = owner;
        }

        protected override string GetNameCore()
        {
            if (_owner.ContentTemplateRoot is ChatCell cell)
            {
                return cell.GetAutomationName() ?? base.GetNameCore();
            }

            return base.GetNameCore();
        }
    }
}
