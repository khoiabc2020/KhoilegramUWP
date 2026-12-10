using LinqToVisualTree;
using System;
using System.Diagnostics;
using System.Linq;
using System.Threading.Tasks;
using Khoilegram.Common;
using Khoilegram.Controls.Messages;
using Khoilegram.ViewModels;
using Windows.Foundation;
using Windows.UI.Xaml;
using Windows.UI.Xaml.Controls;
using Windows.UI.Xaml.Controls.Primitives;
using Windows.UI.Xaml.Media;

namespace Khoilegram.Controls.Chats
{
    public class ChatListView : PaddedListView
    {
        public DialogViewModel ViewModel => DataContext as DialogViewModel;

        public ScrollViewer ScrollingHost { get; private set; }
        public ItemsStackPanel ItemsStack { get; private set; }

        private bool _loadingMore = false;
        private LoadedImageSurface _replySwipeIcon;

        internal LoadedImageSurface GetReplySwipeIcon()
        {
            return _replySwipeIcon ?? (_replySwipeIcon =
                LoadedImageSurface.StartLoadFromUri(new Uri("ms-appx:///Assets/Images/Reply.png")));
        }

        public ChatListView()
        {
            DefaultStyleKey = typeof(ListView);

            Loaded += OnLoaded;
            Unloaded += OnUnloaded;
        }

        protected override void OnDoubleTapped(SelectorItem selector)
        {
            if (selector.ContentTemplateRoot is FrameworkElement root && root.Tag is MessageViewModel message)
            {
                ViewModel.DoubleTapMessage(message);
            }
        }

        public void ScrollToBottom()
        {
            if (ScrollingHost != null)
            {
                ScrollingHost.ChangeView(null, ScrollingHost.ScrollableHeight, null);
            }
        }

        private async void OnLoaded(object sender, RoutedEventArgs e)
        {
            var panel = ItemsPanelRoot as ItemsStackPanel;
            if (panel != null)
            {
                ItemsStack = panel;
                ItemsStack.SizeChanged += Panel_SizeChanged;

                SetScrollMode();
            }

            await FillShortViewportAsync();
        }

        private void OnUnloaded(object sender, RoutedEventArgs e)
        {
            if (ItemsStack != null)
            {
                ItemsStack.SizeChanged -= Panel_SizeChanged;
                ItemsStack = null;
            }
        }

        protected override void OnApplyTemplate()
        {
            if (ScrollingHost != null)
            {
                ScrollingHost.ViewChanged -= ScrollingHost_ViewChanged;
            }
            ScrollingHost = (ScrollViewer)GetTemplateChild("ScrollViewer");
            if (ScrollingHost != null)
            {
                ScrollingHost.ViewChanged += ScrollingHost_ViewChanged;
            }

            base.OnApplyTemplate();
        }

        private async void Panel_SizeChanged(object sender, SizeChangedEventArgs e) => await FillShortViewportAsync();

        private async Task FillShortViewportAsync()
        {
            var viewModel = ViewModel;
            if (_loadingMore || ItemsStack == null || viewModel == null || Items.Count == 0 ||
                ScrollingHost == null || ScrollingHost.ScrollableHeight >= 200)
            {
                return;
            }

            _loadingMore = true;
            try
            {
                if (viewModel.IsLastSliceLoaded != true)
                {
                    await viewModel.LoadNextSliceAsync(false, true);
                }

                if (ItemsStack != null && ViewModel == viewModel && viewModel.IsFirstSliceLoaded != true)
                {
                    await viewModel.LoadPreviousSliceAsync(false, true);
                }
            }
            finally
            {
                _loadingMore = false;
            }
        }

        private async void ScrollingHost_ViewChanged(object sender, ScrollViewerViewChangedEventArgs e)
        {
            var viewModel = ViewModel;
            if (ScrollingHost == null || ItemsStack == null || viewModel == null || _loadingMore || Items.Count == 0)
            {
                return;
            }

            var needsOlder = ItemsStack.FirstCacheIndex == 0 && viewModel.IsLastSliceLoaded != true;
            var nearBottom = ItemsStack.LastCacheIndex == Items.Count - 1;
            if (!needsOlder && !nearBottom)
            {
                return;
            }

            if (!needsOlder && viewModel.IsFirstSliceLoaded == true)
            {
                if (!e.IsIntermediate && ScrollingHost.ScrollableHeight - ScrollingHost.VerticalOffset < 120)
                {
                    SetScrollMode(ItemsUpdatingScrollMode.KeepLastItemInView, true);
                }
                return;
            }

            _loadingMore = true;
            try
            {
                if (needsOlder)
                {
                    await viewModel.LoadNextSliceAsync(true);
                }
                else
                {
                    await viewModel.LoadPreviousSliceAsync(true);
                }
            }
            finally
            {
                _loadingMore = false;
            }
        }

        private ItemsUpdatingScrollMode? _pendingMode;
        private bool? _pendingForce;

        public void SetScrollMode()
        {
            if (_pendingMode is ItemsUpdatingScrollMode mode && _pendingForce is bool force)
            {
                _pendingMode = null;
                _pendingForce = null;

                SetScrollMode(mode, force);
            }
        }

        public void SetScrollMode(ItemsUpdatingScrollMode mode, bool force)
        {
            var panel = ItemsPanelRoot as ItemsStackPanel;
            if (panel == null)
            {
                _pendingMode = mode;
                _pendingForce = force;

                return;
            }

            var scroll = ScrollingHost;
            if (scroll == null)
            {
                _pendingMode = mode;
                _pendingForce = force;

                return;
            }

            if (panel.ItemsUpdatingScrollMode == mode)
            {
                return;
            }

            if (mode == ItemsUpdatingScrollMode.KeepItemsInView && (force || scroll.VerticalOffset < 200))
            {
                Debug.WriteLine("Changed scrolling mode to KeepItemsInView");

                panel.ItemsUpdatingScrollMode = ItemsUpdatingScrollMode.KeepItemsInView;
            }
            else if (mode == ItemsUpdatingScrollMode.KeepLastItemInView && (force || scroll.ScrollableHeight - scroll.VerticalOffset < 200))
            {
                Debug.WriteLine("Changed scrolling mode to KeepLastItemInView");

                panel.ItemsUpdatingScrollMode = ItemsUpdatingScrollMode.KeepLastItemInView;
            }
        }

        protected override DependencyObject GetContainerForItemOverride()
        {
            return new ChatListViewItem(this);
        }

        protected override bool CantSelect(object item)
        {
            return item is MessageViewModel message && message.IsService();
        }

        protected override long IdFromContainer(DependencyObject container)
        {
            var item = ItemFromContainer(container) as MessageViewModel;
            if (item != null)
            {
                return item.Id;
            }

            return -1;
        }

        public async Task ScrollToItem(object item, VerticalAlignment alignment, bool highlight, double? pixel = null, ScrollIntoViewAlignment direction = ScrollIntoViewAlignment.Leading, bool? disableAnimation = null, Func<bool> isCurrent = null)
        {
            var scrollViewer = ScrollingHost;
            if (scrollViewer == null)
            {
                Logs.Logger.Debug(Logs.Target.Chat, "ScrollingHost == null");

                return;
            }

            // We are going to try two times, as the first one seem to fail sometimes
            // leading the chat to the wrong scrolling position
            var iter = 2;

            var selectorItem = ContainerFromItem(item) as SelectorItem;
            while (selectorItem == null && iter > 0)
            {
                Logs.Logger.Debug(Logs.Target.Chat, string.Format("selectorItem == null, {0} try", iter + 1));

                // call task-based ScrollIntoViewAsync to realize the item
                await this.ScrollIntoViewAsync(item, direction);

                if (isCurrent?.Invoke() == false)
                {
                    return;
                }

                // this time the item shouldn't be null again
                selectorItem = (SelectorItem)ContainerFromItem(item);
                iter--;
            }

            if (selectorItem == null)
            {
                Logs.Logger.Debug(Logs.Target.Chat, "selectorItem == null, abort");
                return;
            }

            // calculate the position object in order to know how much to scroll to
            var transform = selectorItem.TransformToVisual((UIElement)scrollViewer.Content);
            var position = transform.TransformPoint(new Point(0, 0));

            if (alignment == VerticalAlignment.Top)
            {
                if (pixel is double adjust)
                {
                    position.Y -= adjust;
                }
            }
            else if (alignment == VerticalAlignment.Center)
            {
                if (selectorItem.ActualHeight < ActualHeight - 48)
                {
                    position.Y -= (ActualHeight - selectorItem.ActualHeight) / 2d;
                }
                else
                {
                    position.Y -= 48 + 4;
                }
            }
            else if (alignment == VerticalAlignment.Bottom)
            {
                position.Y -= ActualHeight - selectorItem.ActualHeight;

                if (pixel is double adjust)
                {
                    position.Y += adjust;
                }
            }

            // scroll to desired position with animation!
            scrollViewer.ChangeView(null, position.Y, null, disableAnimation ?? alignment != VerticalAlignment.Center);

            if (highlight)
            {
                var bubble = selectorItem.Descendants<MessageBubble>().FirstOrDefault() as MessageBubble;
                if (bubble == null)
                {
                    return;
                }

                bubble.Highlight();
            }
        }
    }
}
