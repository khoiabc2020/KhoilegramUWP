using Khoilegram.Collections;
using Khoilegram.Services;
using Khoilegram.ViewModels.Gallery;

namespace Khoilegram.ViewModels
{
    public class SingleGalleryViewModel : GalleryViewModelBase
    {
        public SingleGalleryViewModel(IProtoService protoService, IEventAggregator aggregator, GalleryContent item)
            : base(protoService, aggregator)
        {
            Items = new MvxObservableCollection<GalleryContent> { item };
            SelectedItem = item;
            FirstItem = item;
        }
    }
}
