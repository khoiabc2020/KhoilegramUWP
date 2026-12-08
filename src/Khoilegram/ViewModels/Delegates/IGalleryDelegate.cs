using Telegram.Td.Api;
using Khoilegram.ViewModels.Gallery;

namespace Khoilegram.ViewModels.Delegates
{
    public interface IGalleryDelegate
    {
        void OpenItem(GalleryContent item);
        void OpenFile(GalleryContent item, File file);
    }
}
