using Telegram.Td.Api;

namespace Khoilegram.ViewModels.Delegates
{
    public interface IMemberDelegate : IUserDelegate
    {
        void UpdateMember(Chat chat, User user, ChatMember member);
    }
}
