using System;
using System.Net.Http;
using System.Text;
using System.Threading.Tasks;
using Khoilegram.Logs;
using Windows.Data.Json;

namespace Khoilegram.Services
{
    // Free zero-key message translation fallback (inspired by Nekogram's Google provider).
    // Used only when Telegram's TranslateMessageText fails or returns empty (e.g., non-Premium / unsupported).
    public static class FreeTranslatorService
    {
        private static readonly HttpClient Client = CreateClient();

        private static HttpClient CreateClient()
        {
            var client = new HttpClient
            {
                Timeout = TimeSpan.FromSeconds(10)
            };
            client.DefaultRequestHeaders.TryAddWithoutValidation("User-Agent", "Mozilla/5.0");
            return client;
        }

        public static async Task<string> TranslateAsync(string text, string targetLanguage)
        {
            if (string.IsNullOrWhiteSpace(text) || string.IsNullOrWhiteSpace(targetLanguage))
            {
                return null;
            }

            var target = targetLanguage.Trim();
            if (target.Equals("zh", StringComparison.OrdinalIgnoreCase))
            {
                target = "zh-CN";
            }

            try
            {
                var url = "https://translate.googleapis.com/translate_a/single?client=gtx&sl=auto&tl="
                    + Uri.EscapeDataString(target)
                    + "&dt=t&q="
                    + Uri.EscapeDataString(text);

                using (var response = await Client.GetAsync(url))
                {
                    if (!response.IsSuccessStatusCode)
                    {
                        PushDiagnostics.Write("message.translate", $"provider=google;status={(int)response.StatusCode}");
                        return null;
                    }

                    var body = await response.Content.ReadAsStringAsync();
                    var parsed = ParseGoogleTranslateResponse(body);
                    if (!string.IsNullOrWhiteSpace(parsed))
                    {
                        PushDiagnostics.Write("message.translate", $"provider=google;ok=true;target={target};chars={parsed.Length}");
                        return parsed;
                    }

                    PushDiagnostics.Write("message.translate", "provider=google;ok=false;reason=empty_parse");
                    return null;
                }
            }
            catch (Exception ex)
            {
                PushDiagnostics.Write("message.translate", $"provider=google;hresult=0x{ex.HResult:X8}");
                return null;
            }
        }

        private static string ParseGoogleTranslateResponse(string json)
        {
            if (string.IsNullOrWhiteSpace(json))
            {
                return null;
            }

            if (!JsonArray.TryParse(json, out JsonArray root) || root.Count == 0)
            {
                return null;
            }

            if (root[0].ValueType != JsonValueType.Array)
            {
                return null;
            }

            var segments = root[0].GetArray();
            var sb = new StringBuilder();
            foreach (var segment in segments)
            {
                if (segment.ValueType != JsonValueType.Array)
                {
                    continue;
                }
                var parts = segment.GetArray();
                if (parts.Count > 0 && parts[0].ValueType == JsonValueType.String)
                {
                    sb.Append(parts[0].GetString());
                }
            }

            return sb.ToString();
        }
    }
}
