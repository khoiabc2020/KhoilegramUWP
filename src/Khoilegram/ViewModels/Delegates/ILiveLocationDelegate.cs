using Telegram.Td.Api;

namespace Khoilegram.ViewModels.Delegates
{
    public interface ILiveLocationDelegate : IViewModelDelegate
    {
        void UpdateNewMessage(Message message);
        void UpdateMessageContent(Message message);
    }
}
