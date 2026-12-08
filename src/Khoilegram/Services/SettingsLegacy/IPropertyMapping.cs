using System;

namespace Khoilegram.Services.SettingsLegacy
{
    public interface IPropertyMapping
    {
        IStoreConverter GetConverter(Type type);
    }
}