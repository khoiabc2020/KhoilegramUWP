using System;
using System.Numerics;
using Telegram.Td.Api;
using Khoilegram.Common;
using Khoilegram.Controls.Messages;
using Khoilegram.Services;
using Khoilegram.ViewModels;
using Windows.Devices.Input;
using Windows.UI.Composition;
using Windows.UI.ViewManagement;
using Windows.UI.Xaml;
using Windows.UI.Xaml.Automation.Peers;
using Windows.UI.Xaml.Controls;
using Windows.UI.Xaml.Controls.Primitives;
using Windows.UI.Xaml.Hosting;
using Windows.UI.Xaml.Input;
using Windows.UI.Xaml.Media;
using Windows.UI.Xaml.Media.Animation;

namespace Khoilegram.Controls.Chats
{
    public class ChatListViewItem : LazoListViewItem
    {
        private readonly ChatListView _parent;

        private const double ReplySwipeDistance = 44;
        private const double MobileReplySwipeDistance = 50;
        private const double MinimumFlickDistance = 28;
        private const double FlickSpeed = 0.55;
        private const double MaximumSwipeDistance = 72;
        private const float IndicatorSize = 26;

        private MessageViewModel _boundMessage;
        private MessageViewModel _swipeMessage;
        private ListViewItemPresenter _presenter;
        private UIElement _replyVisual;
        private TranslateTransform _replyOffset;
        private Storyboard _returnAnimation;
        private SpriteVisual _replyIndicator;

        public ChatListViewItem(ChatListView parent)
            : base(parent)
        {
            _parent = parent;
            AddHandler(ManipulationStartingEvent, new ManipulationStartingEventHandler(Reply_ManipulationStarting), true);
            AddHandler(ManipulationStartedEvent, new ManipulationStartedEventHandler(Reply_ManipulationStarted), true);
            AddHandler(ManipulationDeltaEvent, new ManipulationDeltaEventHandler(Reply_ManipulationDelta), true);
            AddHandler(ManipulationCompletedEvent, new ManipulationCompletedEventHandler(Reply_ManipulationCompleted), true);
        }

        protected override AutomationPeer OnCreateAutomationPeer()
        {
            return new ChatListViewAutomationPeer(this);
        }

        protected override void OnApplyTemplate()
        {
            ResetReplySwipe();
            base.OnApplyTemplate();
            _presenter = GetTemplateChild("Presenter") as ListViewItemPresenter;
            _replyVisual = null;
            _replyOffset = null;
        }

        #region ContentMargin

        public Thickness ContentMargin
        {
            get { return (Thickness)GetValue(ContentMarginProperty); }
            set { SetValue(ContentMarginProperty, value); }
        }

        public static readonly DependencyProperty ContentMarginProperty =
            DependencyProperty.Register("ContentMargin", typeof(Thickness), typeof(ChatListViewItem), new PropertyMetadata(default(Thickness)));

        #endregion

        protected override void OnPointerPressed(PointerRoutedEventArgs e)
        {
            if (_parent.SelectionMode == ListViewSelectionMode.Multiple && !IsSelected)
            {
                e.Handled = CantSelect();
            }

            base.OnPointerPressed(e);
        }

        protected override void OnTapped(TappedRoutedEventArgs e)
        {
            if (e.PointerDeviceType == PointerDeviceType.Touch && _parent.SuppressTouchActivation)
            {
                e.Handled = true;
                return;
            }

            base.OnTapped(e);
        }

        public override bool CantSelect()
        {
            return ContentTemplateRoot is FrameworkElement element && element.Tag is MessageViewModel message && message.IsService();
        }

        public void PrepareForItemOverride(MessageViewModel message)
        {
            if (!ReferenceEquals(_boundMessage, message))
            {
                ResetReplySwipe();
                _boundMessage = message;
            }

            // Route horizontal movement to the row and reserve system panning for the list.
            var canReply = _parent.ViewModel?.CanReplyToMessage(message) == true;
            ManipulationMode = canReply
                ? ManipulationModes.System | ManipulationModes.TranslateX
                : ManipulationModes.System;
        }

        private void Reply_ManipulationStarting(object sender, ManipulationStartingRoutedEventArgs e)
        {
            if ((ManipulationMode & ManipulationModes.TranslateX) != 0 && OwnsManipulation(e.OriginalSource))
            {
                // The container stays fixed while the message presenter moves.
                e.Container = _parent;
            }
        }

        private void Reply_ManipulationStarted(object sender, ManipulationStartedRoutedEventArgs e)
        {
            if (!OwnsManipulation(e.OriginalSource) ||
                (e.PointerDeviceType != PointerDeviceType.Touch && e.PointerDeviceType != PointerDeviceType.Pen) ||
                _parent.SelectionMode != ListViewSelectionMode.None ||
                _parent.ViewModel?.CanReplyToMessage(_boundMessage) != true)
            {
                return;
            }

            ResetReplySwipe();
            var visual = ApiInfo.IsFullExperience ? _presenter : ContentTemplateRoot as UIElement;
            if (visual == null)
            {
                return;
            }

            if (!ReferenceEquals(_replyVisual, visual))
            {
                _replyVisual = visual;
                _replyOffset = null;
            }
            _swipeMessage = _boundMessage;
        }

        private void Reply_ManipulationDelta(object sender, ManipulationDeltaRoutedEventArgs e)
        {
            if (_swipeMessage == null || !OwnsManipulation(e.OriginalSource))
            {
                return;
            }

            var distance = TouchMotion.SwipeDistance(-e.Cumulative.Translation.X, MaximumSwipeDistance);
            if (distance > 0 || _replyOffset?.X < 0)
            {
                if (!(_replyOffset?.X < 0))
                {
                    Logs.PushDiagnostics.Write("gesture.reply", "stage=tracking;input=manipulation");
                }
                _parent.SuppressTouchActivation = true;
                SetReplyPreview(distance);
                e.Handled = true;
            }
        }

        private void Reply_ManipulationCompleted(object sender, ManipulationCompletedRoutedEventArgs e)
        {
            var message = _swipeMessage;
            if (message == null || !OwnsManipulation(e.OriginalSource))
            {
                return;
            }

            var distance = -e.Cumulative.Translation.X;
            var velocity = ApiInfo.IsFullExperience ? -e.Velocities.Linear.X : 0;
            if (CompleteReplySwipe(distance, velocity))
            {
                e.Handled = true;
            }
        }

        private bool CompleteReplySwipe(double distance, double velocity)
        {
            var message = _swipeMessage;
            _swipeMessage = null;
            var moved = _replyOffset?.X < 0;
            ReturnReplyPreview();
            return CommitReplySwipe(message, moved ? distance : 0, velocity);
        }

        private bool CommitReplySwipe(MessageViewModel message, double distance, double velocity)
        {
            var viewModel = _parent.ViewModel;
            if (message != null && ReferenceEquals(_boundMessage, message) &&
                _parent.SelectionMode == ListViewSelectionMode.None &&
                viewModel?.Chat?.Id == message.ChatId && viewModel.CanReplyToMessage(message) &&
                TouchMotion.ConfirmSwipe(distance, velocity, ReplyThreshold, MinimumFlickDistance, FlickSpeed))
            {
                Logs.PushDiagnostics.Write("gesture.reply", "stage=commit");
                viewModel.MessageReplyCommand.Execute(message);
                return true;
            }
            return false;
        }

        private static double ReplyThreshold => ApiInfo.IsFullExperience ? ReplySwipeDistance : MobileReplySwipeDistance;

        private bool OwnsManipulation(object originalSource)
        {
            // Leave slider, selection and other child-owned manipulations with their control.
            return !(originalSource is UIElement source) || ReferenceEquals(source, this) ||
                source.ManipulationMode == ManipulationModes.System ||
                source.ManipulationMode == ManipulationModes.None;
        }

        private void SetReplyPreview(double distance)
        {
            if (_replyOffset == null)
            {
                _replyOffset = new TranslateTransform();
                _replyVisual.RenderTransform = _replyOffset;
            }

            _replyOffset.X = -distance;
            UpdateReplyIndicator(distance);
        }

        private void UpdateReplyIndicator(double distance)
        {
            if (distance <= 4 && _replyIndicator == null)
            {
                return;
            }

            if (_replyIndicator == null)
            {
                var compositor = ElementCompositionPreview.GetElementVisual(this).Compositor;
                var mask = compositor.CreateMaskBrush();
                mask.Source = compositor.CreateColorBrush(new UISettings().GetColorValue(UIColorType.Accent));
                mask.Mask = compositor.CreateSurfaceBrush(_parent.GetReplySwipeIcon());

                _replyIndicator = compositor.CreateSpriteVisual();
                _replyIndicator.Brush = mask;
                _replyIndicator.Size = new Vector2(IndicatorSize);
                _replyIndicator.CenterPoint = new Vector3(IndicatorSize / 2, IndicatorSize / 2, 0);
                ElementCompositionPreview.SetElementChildVisual(this, _replyIndicator);
            }

            var progress = (float)TouchMotion.SwipeDistance(distance / ReplyThreshold, 1);
            _replyIndicator.Offset = new Vector3(
                Math.Max(0, (float)ActualWidth - IndicatorSize - 6 - 18 * progress),
                Math.Max(0, ((float)ActualHeight - IndicatorSize) / 2), 0);
            _replyIndicator.Opacity = progress;
            _replyIndicator.Scale = new Vector3(0.8f + 0.2f * progress, 0.8f + 0.2f * progress, 1);
        }

        private void ReturnReplyPreview()
        {
            if (_replyOffset == null || _replyOffset.X == 0)
            {
                return;
            }

            if (SettingsService.Current.Appearance.ReduceEffects)
            {
                ResetReplySwipe();
                return;
            }

            var animation = new DoubleAnimation
            {
                From = _replyOffset.X,
                To = 0,
                Duration = TimeSpan.FromMilliseconds(155),
                EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
            };
            Storyboard.SetTarget(animation, _replyOffset);
            Storyboard.SetTargetProperty(animation, nameof(TranslateTransform.X));
            _returnAnimation = new Storyboard();
            _returnAnimation.Children.Add(animation);
            _returnAnimation.Begin();
            _replyOffset.X = 0;

            if (_replyIndicator != null)
            {
                var fade = _replyIndicator.Compositor.CreateScalarKeyFrameAnimation();
                fade.InsertKeyFrame(1, 0);
                fade.Duration = TimeSpan.FromMilliseconds(115);
                fade.StopBehavior = AnimationStopBehavior.SetToFinalValue;
                _replyIndicator.StartAnimation("Opacity", fade);
            }
        }

        private void ResetReplySwipe()
        {
            _swipeMessage = null;
            _returnAnimation?.Stop();
            _returnAnimation = null;
            if (_replyOffset != null)
            {
                _replyOffset.X = 0;
            }
            if (_replyIndicator != null)
            {
                _replyIndicator.StopAnimation("Opacity");
                _replyIndicator.Opacity = 0;
            }
        }
    }

    public class AccessibleChatListViewItem : ListViewItem
    {
        private readonly IProtoService _protoService;

        public AccessibleChatListViewItem()
        {

        }

        public AccessibleChatListViewItem(IProtoService protoService)
        {
            _protoService = protoService;
        }

        protected override AutomationPeer OnCreateAutomationPeer()
        {
            return new ChatListViewAutomationPeer(this, _protoService);
        }
    }

    public class ChatListViewAutomationPeer : ListViewItemAutomationPeer
    {
        private readonly ListViewItem _owner;
        private readonly IProtoService _protoService;

        public ChatListViewAutomationPeer(ListViewItem owner)
            : base(owner)
        {
            _owner = owner;
        }

        public ChatListViewAutomationPeer(ListViewItem owner, IProtoService protoService)
            : base(owner)
        {
            _owner = owner;
            _protoService = protoService;
        }

        protected override string GetNameCore()
        {
            if (_owner.ContentTemplateRoot is FrameworkElement content && content is MessageBubble == false)
            {
                var bubble = content.FindName("Bubble") as MessageBubble;
                if (bubble != null)
                {
                    return bubble.GetAutomationName() ?? base.GetNameCore();
                }
            }
            else if (_owner.ContentTemplateRoot is MessageBubble child)
            {
                return child.GetAutomationName() ?? base.GetNameCore();
            }
            else if (_owner.Content is Message message && _protoService != null)
            {
                return Automation.GetDescription(_protoService, message);
            }

            return base.GetNameCore();
        }
    }

    public class ChatGridViewItem : GridViewItem
    {
        private readonly IProtoService _protoService;

        public ChatGridViewItem()
        {

        }

        public ChatGridViewItem(IProtoService protoService)
        {
            _protoService = protoService;
        }

        protected override AutomationPeer OnCreateAutomationPeer()
        {
            return new ChatGridViewAutomationPeer(this, _protoService);
        }
    }

    public class ChatGridViewAutomationPeer : GridViewItemAutomationPeer
    {
        private readonly ChatGridViewItem _owner;
        private readonly IProtoService _protoService;

        public ChatGridViewAutomationPeer(ChatGridViewItem owner)
            : base(owner)
        {
            _owner = owner;
        }

        public ChatGridViewAutomationPeer(ChatGridViewItem owner, IProtoService protoService)
            : base(owner)
        {
            _owner = owner;
            _protoService = protoService;
        }

        protected override string GetNameCore()
        {
            if (_owner.ContentTemplateRoot is FrameworkElement content && content is MessageBubble == false)
            {
                var bubble = content.FindName("Bubble") as MessageBubble;
                if (bubble != null)
                {
                    return bubble.GetAutomationName() ?? base.GetNameCore();
                }
            }
            else if (_owner.ContentTemplateRoot is MessageBubble child)
            {
                return child.GetAutomationName() ?? base.GetNameCore();
            }
            else if (_owner.Content is Message message && _protoService != null)
            {
                return Automation.GetDescription(_protoService, message);
            }

            return base.GetNameCore();
        }
    }
}
