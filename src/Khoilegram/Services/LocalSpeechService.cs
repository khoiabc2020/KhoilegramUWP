#if MODERN_TDLIB
using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Telegram.Td.Api;
using Khoilegram.Logs;
using Windows.Data.Json;
using Windows.Storage;

namespace Khoilegram.Services
{
    public static class LocalSpeechService
    {
        private const string DllName = "TinyAsrBridge.dll";
        private const string ModelsFolderName = "SpeechModels";
        private const string VadFileName = "silero_vad.onnx";
        private const uint DefaultBeam = 1; // Greedy: fastest on ARM32 Windows 10 Mobile

        private static readonly SemaphoreSlim Gate = new SemaphoreSlim(1, 1);
        private static readonly object ModelLock = new object();
        private static IntPtr _loadedModels;
        private static string _loadedAsrPath;
        private static string _loadedVadPath;
        private static Timer _idleReleaseTimer;
        private static SpeechRecognitionModels _cachedModels;
        private static DateTime _modelsFetchedAtUtc;
        private static bool? _nativeAvailable;
        public static string LastUnavailableReason { get; private set; }

        public static void ReleaseCachedModel()
        {
            if (!Gate.Wait(0))
            {
                return;
            }
            try
            {
                ReleaseCachedModelLocked();
            }
            finally
            {
                Gate.Release();
            }
        }

        private static void ReleaseCachedModelLocked()
        {
            lock (ModelLock)
            {
                _idleReleaseTimer?.Dispose();
                _idleReleaseTimer = null;
                if (_loadedModels != IntPtr.Zero)
                {
                    tinyasr_bridge_free(_loadedModels);
                    _loadedModels = IntPtr.Zero;
                    _loadedAsrPath = null;
                    _loadedVadPath = null;
                    PushDiagnostics.Write("voice.local_asr", "model_released");
                }
            }
        }

        private static void ScheduleIdleRelease()
        {
            lock (ModelLock)
            {
                _idleReleaseTimer?.Dispose();
                _idleReleaseTimer = new Timer(_ => ReleaseCachedModel(), null, TimeSpan.FromSeconds(90), Timeout.InfiniteTimeSpan);
            }
        }

        [DllImport("api-ms-win-core-libraryloader-l1-2-0.dll", SetLastError = true, CharSet = CharSet.Unicode)]
        private static extern IntPtr LoadPackagedLibrary(string lpwLibFileName, uint reserved);

        [DllImport(DllName, CallingConvention = CallingConvention.Cdecl)]
        private static extern uint tinyasr_bridge_version();

        [DllImport(DllName, CallingConvention = CallingConvention.Cdecl, CharSet = CharSet.Unicode)]
        private static extern IntPtr tinyasr_bridge_load_files(
            string asrPath,
            string vadPath,
            string paraPath,
            [Out] byte[] err,
            int errLen);

        [DllImport(DllName, CallingConvention = CallingConvention.Cdecl)]
        private static extern void tinyasr_bridge_free(IntPtr models);

        [DllImport(DllName, CallingConvention = CallingConvention.Cdecl, CharSet = CharSet.Unicode)]
        private static extern int tinyasr_bridge_transcribe_ogg(
            IntPtr models,
            string oggPath,
            byte[] langsUtf8,
            uint beam,
            [Out] byte[] outBuf,
            int outLen,
            [Out] byte[] err,
            int errLen);

        public static bool IsNativeAvailable()
        {
            if (_nativeAvailable.HasValue)
            {
                return _nativeAvailable.Value;
            }

            try
            {
                var module = LoadPackagedLibrary(DllName, 0);
                if (module == IntPtr.Zero)
                {
                    var win32 = Marshal.GetLastWin32Error();
                    LastUnavailableReason = $"LoadPackagedLibrary win32={win32}";
                    PushDiagnostics.Write("voice.local_asr.probe", LastUnavailableReason);
                    _nativeAvailable = false;
                    return false;
                }

                var version = tinyasr_bridge_version();
                PushDiagnostics.Write("voice.local_asr.probe", "ok;version=" + version);
                if (version == 0)
                {
                    LastUnavailableReason = "tinyasr_bridge_version=0";
                    _nativeAvailable = false;
                    return false;
                }

                LastUnavailableReason = null;
                _nativeAvailable = true;
            }
            catch (DllNotFoundException ex)
            {
                LastUnavailableReason = $"DllNotFound(0x{ex.HResult:X8})";
                PushDiagnostics.Write("voice.local_asr.probe", LastUnavailableReason + ";" + ex.Message);
                _nativeAvailable = false;
            }
            catch (BadImageFormatException ex)
            {
                LastUnavailableReason = $"BadImageFormat(0x{ex.HResult:X8})";
                PushDiagnostics.Write("voice.local_asr.probe", LastUnavailableReason + ";" + ex.Message);
                _nativeAvailable = false;
            }
            catch (Exception ex)
            {
                LastUnavailableReason = $"{ex.GetType().Name}(0x{ex.HResult:X8})";
                PushDiagnostics.WriteException("voice.local_asr.probe", ex);
                _nativeAvailable = false;
            }

            return _nativeAvailable.Value;
        }

        private static string GetModelsDirectory()
        {
            var dir = Path.Combine(ApplicationData.Current.LocalFolder.Path, ModelsFolderName);
            Directory.CreateDirectory(dir);
            return dir;
        }

        private static bool IsVietnamese()
        {
            var lang = LocaleService.Current?.Language;
            return lang != null && lang.StartsWith("vi", StringComparison.OrdinalIgnoreCase);
        }

        private static string BaseLanguageCode(string tag)
        {
            if (string.IsNullOrWhiteSpace(tag))
            {
                return string.Empty;
            }
            var trimmed = tag.Trim().ToLowerInvariant();
            var dash = trimmed.IndexOfAny(new[] { '-', '_' });
            return dash > 0 ? trimmed.Substring(0, dash) : trimmed;
        }

        private static string GetPreferredLanguage()
        {
            var lang = BaseLanguageCode(LocaleService.Current?.Language);
            if (!string.IsNullOrEmpty(lang))
            {
                return lang;
            }
            var ui = BaseLanguageCode(Windows.Globalization.ApplicationLanguages.Languages.FirstOrDefault());
            return string.IsNullOrEmpty(ui) ? "en" : ui;
        }

        private static string GetModelFileName(SpeechRecognitionModel model)
        {
            var codes = (model.LanguageCodes ?? new List<string>())
                .Where(c => !string.IsNullOrWhiteSpace(c))
                .Select(c => c.Trim().ToLowerInvariant())
                .ToArray();
            var joined = codes.Length > 0 ? string.Join("-", codes) : "default";
            foreach (var ch in Path.GetInvalidFileNameChars())
            {
                joined = joined.Replace(ch, '_');
            }
            return joined + ".tzf";
        }

        private static SpeechRecognitionModel PickModel(SpeechRecognitionModels models, string preferredLang)
        {
            if (models?.Models == null || models.Models.Count == 0)
            {
                return null;
            }

            foreach (var model in models.Models)
            {
                if (model?.Document?.DocumentValue == null || model.LanguageCodes == null)
                {
                    continue;
                }
                if (model.LanguageCodes.Any(code => BaseLanguageCode(code) == preferredLang))
                {
                    return model;
                }
            }

            foreach (var model in models.Models)
            {
                if (model?.Document?.DocumentValue == null || model.LanguageCodes == null)
                {
                    continue;
                }
                if (model.LanguageCodes.Any(code => BaseLanguageCode(code) == "en"))
                {
                    return model;
                }
            }

            return models.Models.FirstOrDefault(m => m?.Document?.DocumentValue != null);
        }

        private static (string asrPath, string vadPath, string langCode) FindOfflineCachedModel(string preferredLang)
        {
            var dir = GetModelsDirectory();
            var vadPath = Path.Combine(dir, VadFileName);
            if (!System.IO.File.Exists(vadPath) || new FileInfo(vadPath).Length == 0)
            {
                return (null, null, null);
            }

            var files = Directory.GetFiles(dir, "*.tzf");
            if (files.Length == 0)
            {
                return (null, null, null);
            }

            string best = null;
            foreach (var file in files)
            {
                if (new FileInfo(file).Length == 0)
                {
                    continue;
                }
                var name = Path.GetFileNameWithoutExtension(file).ToLowerInvariant();
                var parts = name.Split('-');
                if (parts.Any(p => BaseLanguageCode(p) == preferredLang))
                {
                    best = file;
                    break;
                }
                if (best == null)
                {
                    best = file;
                }
            }

            if (best != null)
            {
                return (best, vadPath, null);
            }

            return (null, null, null);
        }

        public static async Task<(bool success, string text)> TranscribeVoiceAsync(
            IProtoService protoService,
            VoiceNote voiceNote,
            Action<string> reportStatus,
            CancellationToken token)
        {
            var vi = IsVietnamese();
            if (!IsNativeAvailable())
            {
                return (false, vi
                    ? "Cần Telegram Premium hoặc bản ARM có TinyAsrBridge.dll."
                    : "Telegram Premium is required (local ASR library unavailable).");
            }

            if (voiceNote?.Voice == null)
            {
                return (false, vi ? "Không tìm thấy tệp âm thanh." : "Voice file not found.");
            }

            if (!await Gate.WaitAsync(TimeSpan.FromSeconds(2), token))
            {
                return (false, vi ? "Đang chép lời tin nhắn khác, vui lòng đợi..." : "Another transcription is in progress...");
            }

            try
            {
                var preferredLang = GetPreferredLanguage();
                var modelsDir = GetModelsDirectory();
                string asrPath = null;
                string vadPath = Path.Combine(modelsDir, VadFileName);
                string langFilter = null;

                // Try fetching model list from Telegram (TDLib 1.8.72); fall back to already-cached local models.
                var offline = FindOfflineCachedModel(preferredLang);
                var needFetch = offline.asrPath == null;
                SpeechRecognitionModels catalog = _cachedModels;

                if (needFetch && (catalog == null || DateTime.UtcNow - _modelsFetchedAtUtc > TimeSpan.FromHours(6)))
                {
                    reportStatus?.Invoke(vi ? "Đang lấy danh sách mô hình chép lời..." : "Checking speech models...");
                    var version = (int)tinyasr_bridge_version();
                    var response = await protoService.SendAsync(new GetSpeechRecognitionModels(version));
                    if (token.IsCancellationRequested)
                    {
                        return (false, string.Empty);
                    }

                    if (response is SpeechRecognitionModels fetched)
                    {
                        catalog = fetched;
                        _cachedModels = fetched;
                        _modelsFetchedAtUtc = DateTime.UtcNow;
                        PushDiagnostics.Write("voice.local_asr", $"models_fetched;count={fetched.Models?.Count ?? 0};has_vad={fetched.VoiceActivityDetectionModel?.DocumentValue != null}");
                    }
                    else
                    {
                        var err = response as Error;
                        PushDiagnostics.Write("voice.local_asr", $"models_fetch_failed;code={err?.Code};msg={err?.Message}");
                    }
                }

                if (offline.asrPath != null)
                {
                    asrPath = offline.asrPath;
                    vadPath = offline.vadPath;
                }
                else
                {
                    var picked = PickModel(catalog, preferredLang);
                    var vadDoc = catalog?.VoiceActivityDetectionModel;
                    if (picked?.Document?.DocumentValue == null || vadDoc?.DocumentValue == null)
                    {
                        return (false, vi
                            ? "Telegram chưa cung cấp mô hình chép lời offline cho phiên bản này."
                            : "Speech recognition models are not available from Telegram.");
                    }

                    asrPath = Path.Combine(modelsDir, GetModelFileName(picked));
                    if (picked.LanguageCodes != null && picked.LanguageCodes.Any(c => BaseLanguageCode(c) == preferredLang))
                    {
                        langFilter = picked.LanguageCodes.First(c => BaseLanguageCode(c) == preferredLang);
                    }

                    if (!System.IO.File.Exists(vadPath) || new FileInfo(vadPath).Length == 0)
                    {
                        var okVad = await DownloadAndGunzipAsync(protoService, vadDoc, vadPath,
                            vi ? "Đang tải mô hình VAD" : "Downloading VAD model", reportStatus, token);
                        if (!okVad)
                        {
                            return (false, vi ? "Không tải được mô hình VAD." : "Failed to download VAD model.");
                        }
                    }

                    if (!System.IO.File.Exists(asrPath) || new FileInfo(asrPath).Length == 0)
                    {
                        var label = vi
                            ? $"Đang tải mô hình {preferredLang.ToUpperInvariant()}"
                            : $"Downloading {preferredLang.ToUpperInvariant()} model";
                        var okAsr = await DownloadAndGunzipAsync(protoService, picked.Document, asrPath,
                            label, reportStatus, token);
                        if (!okAsr)
                        {
                            return (false, vi ? "Không tải được mô hình nhận dạng." : "Failed to download speech model.");
                        }
                    }
                }

                // Ensure voice note .ogg file is downloaded locally.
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

                reportStatus?.Invoke(vi ? "Đang chép lời trên máy..." : "Transcribing on device...");
                var oggPath = voiceFile.Local.Path;
                var modelPathCopy = asrPath;
                var vadPathCopy = vadPath;
                var langCopy = langFilter;

                return await Task.Run(() => RunNative(modelPathCopy, vadPathCopy, oggPath, langCopy, vi), token);
            }
            catch (OperationCanceledException)
            {
                return (false, string.Empty);
            }
            catch (Exception ex)
            {
                PushDiagnostics.WriteException("voice.local_asr", ex);
                return (false, vi ? "Lỗi chép lời trên máy." : "On-device transcription failed.");
            }
            finally
            {
                Gate.Release();
            }
        }

        private static async Task<bool> DownloadAndGunzipAsync(
            IProtoService protoService,
            Document doc,
            string targetPath,
            string label,
            Action<string> reportStatus,
            CancellationToken token)
        {
            var file = doc.DocumentValue;
            var total = Math.Max(file.Size, file.ExpectedSize);

            if (!file.Local.IsDownloadingCompleted || string.IsNullOrEmpty(file.Local.Path) || !System.IO.File.Exists(file.Local.Path))
            {
                var downloadTask = protoService.SendAsync(new DownloadFile(file.Id, 32, 0, 0, true));
                while (!downloadTask.IsCompleted)
                {
                    if (token.IsCancellationRequested)
                    {
                        protoService.CancelDownloadFile(file.Id);
                        return false;
                    }

                    if (total > 0)
                    {
                        var info = await protoService.SendAsync(new GetFile(file.Id));
                        if (info is Telegram.Td.Api.File progressFile && progressFile.Local != null)
                        {
                            var doneMb = progressFile.Local.DownloadedSize / (1024.0 * 1024.0);
                            var totalMb = Math.Max(progressFile.Size, progressFile.ExpectedSize) / (1024.0 * 1024.0);
                            reportStatus?.Invoke($"{label} ({doneMb:0.0} / {totalMb:0.0} MB)...");
                        }
                    }
                    else
                    {
                        reportStatus?.Invoke(label + "...");
                    }

                    await Task.WhenAny(downloadTask, Task.Delay(750, token));
                }

                var result = await downloadTask;
                if (!(result is Telegram.Td.Api.File completed) || !completed.Local.IsDownloadingCompleted || string.IsNullOrEmpty(completed.Local.Path))
                {
                    var err = result as Error;
                    PushDiagnostics.Write("voice.local_asr", $"download_failed;file={doc.FileName};code={err?.Code};msg={err?.Message}");
                    return false;
                }
                file = completed;
            }

            reportStatus?.Invoke(label + " (giải nén)...");
            var srcPath = file.Local.Path;
            var tmpPath = targetPath + ".tmp";

            await Task.Run(() =>
            {
                try
                {
                    using (var src = System.IO.File.OpenRead(srcPath))
                    {
                        var b0 = src.ReadByte();
                        var b1 = src.ReadByte();
                        src.Position = 0;

                        if (b0 == 0x1F && b1 == 0x8B)
                        {
                            using (var gz = new GZipStream(src, CompressionMode.Decompress))
                            using (var dst = System.IO.File.Create(tmpPath))
                            {
                                gz.CopyTo(dst);
                            }
                        }
                        else
                        {
                            using (var dst = System.IO.File.Create(tmpPath))
                            {
                                src.CopyTo(dst);
                            }
                        }
                    }

                    if (System.IO.File.Exists(targetPath))
                    {
                        System.IO.File.Delete(targetPath);
                    }
                    System.IO.File.Move(tmpPath, targetPath);
                }
                catch
                {
                    try { if (System.IO.File.Exists(tmpPath)) System.IO.File.Delete(tmpPath); } catch { }
                    throw;
                }
            }, token);

            PushDiagnostics.Write("voice.local_asr", $"model_ready;path={Path.GetFileName(targetPath)};bytes={new FileInfo(targetPath).Length}");
            return System.IO.File.Exists(targetPath) && new FileInfo(targetPath).Length > 0;
        }

        private static (bool success, string text) RunNative(string asrPath, string vadPath, string oggPath, string langCode, bool vi)
        {
            var errBuf = new byte[512];
            var loadSw = System.Diagnostics.Stopwatch.StartNew();
            IntPtr models;
            var reused = false;

            lock (ModelLock)
            {
                if (_loadedModels != IntPtr.Zero
                    && string.Equals(_loadedAsrPath, asrPath, StringComparison.OrdinalIgnoreCase)
                    && string.Equals(_loadedVadPath, vadPath, StringComparison.OrdinalIgnoreCase))
                {
                    models = _loadedModels;
                    reused = true;
                }
                else
                {
                    ReleaseCachedModelLocked();
                    models = tinyasr_bridge_load_files(asrPath, vadPath, null, errBuf, errBuf.Length);
                    if (models == IntPtr.Zero)
                    {
                        var loadErr = ReadCString(errBuf);
                        PushDiagnostics.Write("voice.local_asr", "load_failed;err=" + loadErr);
                        return (false, vi ? "Không nạp được mô hình: " + loadErr : "Model load failed: " + loadErr);
                    }
                    _loadedModels = models;
                    _loadedAsrPath = asrPath;
                    _loadedVadPath = vadPath;
                }
            }
            loadSw.Stop();

            try
            {
                byte[] langBytes = null;
                if (!string.IsNullOrEmpty(langCode))
                {
                    langBytes = Encoding.UTF8.GetBytes(langCode + "\0");
                }

                var inferSw = System.Diagnostics.Stopwatch.StartNew();
                var outBuf = new byte[65536];
                var written = tinyasr_bridge_transcribe_ogg(models, oggPath, langBytes, DefaultBeam, outBuf, outBuf.Length, errBuf, errBuf.Length);
                inferSw.Stop();

                if (written < 0)
                {
                    var runErr = ReadCString(errBuf);
                    PushDiagnostics.Write("voice.local_asr", "transcribe_failed;err=" + runErr);
                    return (false, vi ? "Lỗi giải mã giọng nói: " + runErr : "Transcription failed: " + runErr);
                }

                var raw = written > 0 ? Encoding.UTF8.GetString(outBuf, 0, written) : string.Empty;
                var text = ParseWordsJson(raw);
                PushDiagnostics.Write("voice.local_asr", $"ok;reused={reused};load_ms={loadSw.ElapsedMilliseconds};infer_ms={inferSw.ElapsedMilliseconds};chars={text.Length};lang={langCode ?? "auto"}");
                return (true, string.IsNullOrWhiteSpace(text) ? Strings.Resources.NoResult : text);
            }
            finally
            {
                if (Khoilegram.Common.PerformanceManager.CurrentProfile == Khoilegram.Common.PerformanceProfile.Low)
                {
                    ReleaseCachedModelLocked();
                }
                else
                {
                    ScheduleIdleRelease();
                }
            }
        }

        private static string ReadCString(byte[] buf)
        {
            var end = Array.IndexOf(buf, (byte)0);
            if (end < 0) end = buf.Length;
            return end > 0 ? Encoding.UTF8.GetString(buf, 0, end) : string.Empty;
        }

        private static string ParseWordsJson(string raw)
        {
            if (string.IsNullOrWhiteSpace(raw))
            {
                return string.Empty;
            }

            var sb = new StringBuilder();
            var lines = raw.Split(new[] { '\n' }, StringSplitOptions.RemoveEmptyEntries);
            foreach (var line in lines)
            {
                if (!JsonArray.TryParse(line, out JsonArray arr))
                {
                    continue;
                }

                foreach (var item in arr)
                {
                    if (item.ValueType != JsonValueType.Object)
                    {
                        continue;
                    }
                    var obj = item.GetObject();
                    var word = obj.GetNamedString("text", string.Empty);
                    if (word.Length == 0)
                    {
                        continue;
                    }
                    var join = obj.GetNamedBoolean("join", false);
                    if (sb.Length > 0 && !join)
                    {
                        sb.Append(' ');
                    }
                    sb.Append(word);
                }
            }

            return sb.ToString().Trim();
        }
    }
}
#endif
