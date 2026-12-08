using Windows.Storage;

namespace Khoilegram.Entities
{
    public class StorageDocument : StorageMedia
    {
        public StorageDocument(StorageFile file)
            : base(file, null)
        {
        }
    }
}
