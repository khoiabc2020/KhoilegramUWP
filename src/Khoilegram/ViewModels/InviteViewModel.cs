using System;
using System.Threading.Tasks;
using Khoilegram.Common;
using Khoilegram.Services;
using Telegram.Td.Api;

namespace Khoilegram.ViewModels
{
    public class InviteViewModel : TLViewModelBase
    {
        public InviteViewModel(IProtoService protoService, ICacheService cacheService, ISettingsService settingsService, IEventAggregator aggregator)
            : base(protoService, cacheService, settingsService, aggregator)
        {
        }

        public async Task<(Uri Url, DateTimeOffset? ExpiresAt)> GetProfileLinkAsync()
        {
            var user = CacheService.GetUser(CacheService.Options.MyId)
                ?? await ProtoService.SendAsync(new GetMe()) as User;
            var username = user?.GetUsername();
            if (!string.IsNullOrEmpty(username))
            {
                return (new Uri("https://t.me/" + Uri.EscapeDataString(username) + "?profile"), null);
            }

#if MODERN_TDLIB
            if (await ProtoService.SendAsync(new GetUserLink()) is UserLink link &&
                Uri.TryCreate(link.Url, UriKind.Absolute, out var uri) && uri.Scheme == "https")
            {
                DateTimeOffset? expiresAt = link.ExpiresIn > 0 ? DateTimeOffset.UtcNow.AddSeconds(link.ExpiresIn) : (DateTimeOffset?)null;
                return (uri, expiresAt);
            }
#endif
            return (null, null);
        }
    }
}
