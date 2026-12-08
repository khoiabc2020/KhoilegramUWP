using Telegram.Td.Api;

namespace Khoilegram.ViewModels.Delegates
{
    public interface IFileDelegate : IViewModelDelegate
    {
        void UpdateFile(File file);
    }
}
