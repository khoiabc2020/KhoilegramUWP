using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Telegram.Td.Api;

using Khoilegram.Services;

namespace Khoilegram.Views.Settings
{
    public sealed class PremiumCatalogRow
    {
        internal PremiumCatalogRow(string title, string detail)
        {
            Title = title;
            Detail = detail;
        }

        public string Title { get; }
        public string Detail { get; }
    }

#if MODERN_TDLIB
    internal static class PremiumCatalog
    {
        private static readonly HashSet<string> DescribedFeatures = new HashSet<string>
        {
            "IncreasedLimits",
            "IncreasedUploadFileSize",
            "ImprovedDownloadSpeed",
            "VoiceRecognition",
            "DisabledAds",
            "UniqueReactions",
            "UniqueStickers",
            "CustomEmoji",
            "ProfileBadge",
            "EmojiStatus",
            "ForumTopicIcon",
            "RealTimeChatTranslation",
            "UpgradedStories",
            "ChatBoost",
            "Business",
            "Checklists"
        };

        private static string Text(string key) => LocaleService.Current.GetString("Additional." + key);

        public static List<PremiumCatalogRow> Describe(IEnumerable<PremiumFeature> features)
        {
            var rows = new List<PremiumCatalogRow>();
            foreach (var feature in features ?? Enumerable.Empty<PremiumFeature>())
            {
                if (feature == null)
                {
                    continue;
                }

                var identifier = feature.GetType().Name;
                var key = identifier.Substring("PremiumFeature".Length);
                var title = Text(identifier);
                if (!string.IsNullOrEmpty(title))
                {
                    var detail = DescribedFeatures.Contains(key) ? Text(identifier + "Description") : Text("PremiumRequiresClient");
                    rows.Add(new PremiumCatalogRow(title, detail));
                }
            }
            return rows;
        }

        public static List<PremiumCatalogRow> Describe(IEnumerable<PremiumLimit> limits)
        {
            var rows = new List<PremiumCatalogRow>();
            var format = LocaleService.Current.GetString("Additional.PremiumLimitValues");
            foreach (var limit in limits ?? Enumerable.Empty<PremiumLimit>())
            {
                if (limit?.Type == null)
                {
                    continue;
                }
                var label = Text("PremiumCount" + limit.Type.GetType().Name.Substring("PremiumLimitType".Length));
                if (!string.IsNullOrEmpty(label))
                {
                    rows.Add(new PremiumCatalogRow(label, string.Format(CultureInfo.CurrentCulture, format, limit.DefaultValue, limit.PremiumValue)));
                }
            }
            return rows;
        }
    }
#endif
}
