#if MODERN_TDLIB
using System;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Threading;
using System.Threading.Tasks;
using Telegram.Td.Api;
using Khoilegram.Logs;
using Windows.Data.Json;
using Windows.Storage;

namespace Khoilegram.Services
{
    public static class GroqWhisperService
    {
        private const string SettingsKey = "GroqApiKey";
        private const string DirectEndpointUrl = "https://api.groq.com/openai/v1/audio/transcriptions";
        private const string DefaultProxyUrl = "https://khoilegram-stt.khoilehuy2008.workers.dev/";
        private const string ModelName = "whisper-large-v3-turbo";
        private const long MaxAudioBytes = 25 * 1024 * 1024;

        private static readonly HttpClient Client = new HttpClient
        {
            Timeout = TimeSpan.FromSeconds(30)
        };

        public static string GetApiKey()
        {
            try
            {
                var value = ApplicationData.Current.LocalSettings.Values[SettingsKey] as string;
                return string.IsNullOrWhiteSpace(value) ? string.Empty : value.Trim();
            }
            catch
            {
                return string.Empty;
            }
        }

        public static void SetApiKey(string apiKey)
        {
            var trimmed = string.IsNullOrWhiteSpace(apiKey) ? string.Empty : apiKey.Trim();
            if (trimmed.Length == 0)
            {
                ApplicationData.Current.LocalSettings.Values.Remove(SettingsKey);
            }
            else
            {
                ApplicationData.Current.LocalSettings.Values[SettingsKey] = trimmed;
            }
        }

        public static bool HasCustomApiKey => GetApiKey().Length > 0;
        public static bool IsConfigured => true;

        private static bool IsVietnamese()
        {
            var lang = LocaleService.Current?.Language;
            return lang != null && lang.StartsWith("vi", StringComparison.OrdinalIgnoreCase);
        }

        public static async Task<(bool success, string text)> TranscribeVoiceAsync(
            IProtoService protoService,
            VoiceNote voiceNote,
            Action<string> reportStatus,
            CancellationToken token)
        {
            var vi = IsVietnamese();
            var apiKey = GetApiKey();
            var useProxy = apiKey.Length == 0;
            var targetUrl = useProxy ? DefaultProxyUrl : DirectEndpointUrl;

            if (voiceNote?.Voice == null)
            {
                return (false, vi ? "Không tìm thấy tệp âm thanh." : "Voice file not found.");
            }

            try
            {
                var voiceFile = voiceNote.Voice;
                if (!voiceFile.Local.IsDownloadingCompleted || string.IsNullOrEmpty(voiceFile.Local.Path) || !System.IO.File.Exists(voiceFile.Local.Path))
                {
                    reportStatus?.Invoke(vi ? "Đang tải tin nhắn thoại..." : "Downloading voice message...");
                    var dl = await protoService.SendAsync(new DownloadFile(voiceFile.Id, 32, 0, 0, true));
                    if (token.IsCancellationRequested)
                    {
                        return (false, string.Empty);
                    }
                    if (!(dl is Telegram.Td.Api.File completed) || !completed.Local.IsDownloadingCompleted || string.IsNullOrEmpty(completed.Local.Path))
                    {
                        return (false, vi ? "Không tải được tin nhắn thoại." : "Failed to download voice message.");
                    }
                    voiceFile = completed;
                }

                var info = new FileInfo(voiceFile.Local.Path);
                if (info.Length == 0)
                {
                    return (false, vi ? "Tệp âm thanh trống." : "Voice file is empty.");
                }
                if (info.Length > MaxAudioBytes)
                {
                    return (false, vi ? "Tệp âm thanh vượt quá 25 MB." : "Voice file exceeds 25 MB.");
                }

                reportStatus?.Invoke(vi ? "Đang chép lời..." : "Transcribing...");
                var sw = System.Diagnostics.Stopwatch.StartNew();

                using (var form = new MultipartFormDataContent())
                using (var fileStream = System.IO.File.OpenRead(voiceFile.Local.Path))
                using (var streamContent = new StreamContent(fileStream))
                using (var request = new HttpRequestMessage(HttpMethod.Post, targetUrl))
                {
                    var mime = string.IsNullOrWhiteSpace(voiceNote.MimeType) ? "audio/ogg" : voiceNote.MimeType;
                    streamContent.Headers.ContentType = new MediaTypeHeaderValue(mime);
                    var fileName = Path.GetExtension(voiceFile.Local.Path);
                    if (string.IsNullOrEmpty(fileName))
                    {
                        fileName = ".ogg";
                    }

                    form.Add(streamContent, "file", "voice" + fileName);
                    if (!useProxy)
                    {
                        form.Add(new StringContent(ModelName), "model");
                        form.Add(new StringContent("json"), "response_format");
                        form.Add(new StringContent("0"), "temperature");
                        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", apiKey);
                    }
                    request.Content = form;

                    using (var response = await Client.SendAsync(request, token))
                    {
                        sw.Stop();
                        var body = await response.Content.ReadAsStringAsync();

                        if (response.StatusCode == HttpStatusCode.Unauthorized)
                        {
                            PushDiagnostics.Write("voice.groq", $"status=401;ms={sw.ElapsedMilliseconds}");
                            return (false, vi
                                ? "Groq API key không hợp lệ. Kiểm tra lại trong Cài đặt → Nâng cao."
                                : "Invalid Groq API key. Check Settings → Advanced.");
                        }
                        if ((int)response.StatusCode == 429)
                        {
                            PushDiagnostics.Write("voice.groq", $"status=429;ms={sw.ElapsedMilliseconds}");
                            return (false, vi
                                ? "Vượt giới hạn tốc độ Groq, thử lại sau ít giây."
                                : "Groq rate limit reached, try again shortly.");
                        }
                        if (!response.IsSuccessStatusCode)
                        {
                            var apiMsg = TryReadErrorMessage(body);
                            PushDiagnostics.Write("voice.groq", $"status={(int)response.StatusCode};ms={sw.ElapsedMilliseconds}");
                            return (false, !string.IsNullOrWhiteSpace(apiMsg)
                                ? apiMsg
                                : (vi ? $"Lỗi Groq ({(int)response.StatusCode})." : $"Groq error ({(int)response.StatusCode})."));
                        }

                        if (JsonObject.TryParse(body, out JsonObject obj))
                        {
                            var text = obj.GetNamedString("text", string.Empty).Trim();
                            PushDiagnostics.Write("voice.groq", $"ok;proxy={useProxy};ms={sw.ElapsedMilliseconds};chars={text.Length}");
                            return (true, string.IsNullOrWhiteSpace(text) ? Strings.Resources.NoResult : text);
                        }

                        PushDiagnostics.Write("voice.groq", $"parse_failed;ms={sw.ElapsedMilliseconds}");
                        return (false, vi ? "Không đọc được phản hồi từ Groq." : "Could not parse Groq response.");
                    }
                }
            }
            catch (OperationCanceledException)
            {
                return (false, string.Empty);
            }
            catch (Exception ex)
            {
                PushDiagnostics.Write("voice.groq", $"hresult=0x{ex.HResult:X8}");
                return (false, vi ? "Lỗi kết nối Groq." : "Groq connection error.");
            }
        }

        private static string TryReadErrorMessage(string body)
        {
            if (string.IsNullOrWhiteSpace(body))
            {
                return null;
            }
            if (JsonObject.TryParse(body, out JsonObject root)
                && root.ContainsKey("error")
                && root["error"].ValueType == JsonValueType.Object)
            {
                var err = root["error"].GetObject();
                return err.GetNamedString("message", null);
            }
            return null;
        }
    }
}
#endif
