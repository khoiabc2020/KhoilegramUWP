using Telegram.Td.Api;

namespace Khoilegram.ViewModels.Delegates
{
    public interface IBackgroundDelegate : IViewModelDelegate
    {
        void UpdateBackground(Background wallpaper);
    }
}
