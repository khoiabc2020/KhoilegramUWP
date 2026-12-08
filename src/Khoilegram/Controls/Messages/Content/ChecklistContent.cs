#if MODERN_TDLIB
using System;
using Telegram.Td.Api;
using Khoilegram.ViewModels;
using Windows.UI.Text;
using Windows.UI.Xaml;
using Windows.UI.Xaml.Controls;

namespace Khoilegram.Controls.Messages.Content
{
    public sealed class ChecklistContent : StackPanel, IContent
    {
        public MessageViewModel Message { get; private set; }

        public ChecklistContent(MessageViewModel message)
        {
            UpdateMessage(message);
        }

        public bool IsValid(MessageContent content, bool primary) => primary && content is MessageChecklist;

        public void UpdateMessage(MessageViewModel message)
        {
            Message = message;
            Children.Clear();

            var list = (message.Content as MessageChecklist)?.List;
            if (list == null) return;

            Children.Add(new TextBlock
            {
                Text = list.Title?.Text ?? string.Empty,
                FontWeight = FontWeights.SemiBold,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 2, 0, 4)
            });

            foreach (var task in list.Tasks)
            {
                var text = task.Text?.Text ?? string.Empty;
                if (list.CanMarkTasksAsDone)
                {
                    var checkbox = new CheckBox
                    {
                        Content = new TextBlock { Text = text, TextWrapping = TextWrapping.Wrap },
                        IsChecked = task.CompletionDate > 0,
                        MinWidth = 0,
                        MinHeight = 40,
                        HorizontalAlignment = HorizontalAlignment.Stretch
                    };
                    checkbox.Click += async (sender, args) =>
                    {
                        var done = checkbox.IsChecked == true;
                        checkbox.IsEnabled = false;
                        var completed = done ? new[] { task.Id } : Array.Empty<int>();
                        var reopened = done ? Array.Empty<int>() : new[] { task.Id };
                        var response = await message.ProtoService.SendAsync(new MarkChecklistTasksAsDone(message.ChatId, message.Id, completed, reopened));
                        if (response is Error)
                        {
                            checkbox.IsChecked = !done;
                            if (Children.Contains(checkbox))
                                await MessagePopup.ShowAsync(Strings.Resources.ErrorOccurred, Strings.Resources.AppName, Strings.Resources.OK);
                        }
                        checkbox.IsEnabled = true;
                    };
                    Children.Add(checkbox);
                }
                else
                {
                    Children.Add(new TextBlock
                    {
                        Text = (task.CompletionDate > 0 ? "✓  " : "○  ") + text,
                        TextWrapping = TextWrapping.Wrap,
                        Margin = new Thickness(0, 4, 0, 4)
                    });
                }
            }
        }
    }
}
#endif
