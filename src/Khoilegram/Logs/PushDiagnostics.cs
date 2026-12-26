using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Text;
using System.Text.RegularExpressions;
using Autofac.Core;
using Windows.ApplicationModel;
using Windows.Security.Cryptography;
using Windows.Security.Cryptography.Core;
using Windows.Storage;
using Windows.System.Profile;

namespace Khoilegram.Logs
{
    public static class PushDiagnostics
    {
        private const long MaximumFileSize = 1024 * 1024;
        private static readonly object FileSyncRoot = new object();
        private static readonly Regex StartupField = new Regex(
            @"^(?:hresult=0x[0-9A-Fa-f]{8}|(?:code|items|registered)=\-?\d{1,10}|session_index=(?:none|\d{1,10})|missing=(?:none|[A-Za-z0-9_,.-]{1,160})|(?:stage|step|state|result|type|event|page|source|frame|reason|container)=[A-Za-z_][A-Za-z0-9_.-]{0,95}|chain=[A-Za-z_][A-Za-z0-9_]*(?:>[A-Za-z_][A-Za-z0-9_]*){0,11}|(?:package_version|version|value)=\d+(?:\.\d+){1,3}|(?:resource|site)=(?:Arg_[A-Za-z]+|(?:Khoilegram|Windows\.UI\.Xaml)\.[A-Za-z0-9_.+`<>]+))$");
        private static readonly Regex AppStackFrame = new Regex(@"^\s*at ((?:Khoilegram|Windows\.UI\.Xaml)\.[A-Za-z0-9_.+`<>]+)\(", RegexOptions.Multiline);
        private static readonly Regex RuntimeResourceKey = new Regex(@"^Arg_[A-Za-z]+$");

        public const string DirectoryName = "Diagnostics";
        public const string FileName = "push-diagnostics.txt";
        public const string FaultFileName = "voip-fault.txt";

        private static readonly StringBuilder Pending = new StringBuilder();
        private static readonly System.Threading.Timer Writer = new System.Threading.Timer(
            _ => Flush(), null, -1, -1);

        public static void Write(string eventName, string details = null)
        {
            lock (FileSyncRoot)
            {
                if (Pending.Length == 0) Writer.Change(150, -1);
                Pending.Append(DateTimeOffset.UtcNow.ToString("O")).Append('|').Append(eventName);
                if (!string.IsNullOrEmpty(details)) Pending.Append('|').Append(details);
                Pending.AppendLine();
                if (Pending.Length >= 32768 || eventName?.Contains("unhandled") == true ||
                    eventName == "startup.failed" || details?.Contains("result=error") == true)
                    Flush();
            }
        }

        internal static void Flush()
        {
            try
            {
                lock (FileSyncRoot)
                {
                    if (Pending.Length == 0) return;
                    var line = Pending.ToString();
                    Pending.Clear();
                    var filePath = GetFilePath();
                    if (string.IsNullOrEmpty(filePath))
                    {
                        return;
                    }

                    var directory = Path.GetDirectoryName(filePath);
                    Directory.CreateDirectory(directory);

                    if (File.Exists(filePath) && new FileInfo(filePath).Length >= MaximumFileSize)
                    {
                        File.Delete(filePath);
                    }

                    var bytes = Encoding.UTF8.GetBytes(line);
                    using (var stream = new FileStream(filePath, FileMode.Append, FileAccess.Write, FileShare.ReadWrite | FileShare.Delete))
                    {
                        stream.Write(bytes, 0, bytes.Length);
                    }
                }
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"Unable to write push diagnostics: 0x{ex.HResult:X8}");
            }
        }

        public static string CreateMediaReport()
        {
            Flush();
            var version = Package.Current.Id.Version;
            var report = new StringBuilder()
                .AppendLine("Khoilegram audio and transcription diagnostics")
                .AppendLine($"Version: {version.Major}.{version.Minor}.{version.Build}.{version.Revision}")
                .AppendLine($"Architecture: {Package.Current.Id.Architecture}")
                .AppendLine($"Device family: {AnalyticsInfo.VersionInfo.DeviceFamily}")
                .AppendLine($"OS build: {AnalyticsInfo.VersionInfo.DeviceFamilyVersion}")
                .AppendLine($"Exported: {DateTimeOffset.UtcNow:O}");
            var path = GetFilePath();
            if (string.IsNullOrEmpty(path) || !File.Exists(path)) return report.ToString();

            var safeField = new Regex(@"^(?:0x[0-9A-Fa-f]{8}|[A-Za-z0-9_./-]{1,80})$");
            var allowed = new HashSet<string>(StringComparer.Ordinal)
            {
                "stage", "step", "error", "hr", "hresult", "type", "result", "voice", "completed",
                "ext", "mime", "status", "ms", "proxy", "count", "has_vad", "version",
                "reused", "load_ms", "infer_ms", "code", "can_recognize"
            };
            lock (FileSyncRoot)
            {
                using (var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                using (var reader = new StreamReader(stream))
                {
                    var recent = new Queue<string>();
                    string line;
                    while ((line = reader.ReadLine()) != null)
                    {
                        var parts = line.Split(new[] { '|' }, 3);
                        if (parts.Length < 2 ||
                            !DateTimeOffset.TryParseExact(parts[0], "O", CultureInfo.InvariantCulture, DateTimeStyles.None, out _) ||
                            !Regex.IsMatch(parts[1], @"^(?:voice\.|main\.playback\.)[a-z0-9_.]{1,48}$")) continue;
                        var clean = new StringBuilder(parts[0]).Append('|').Append(parts[1]);
                        if (parts.Length == 3)
                        {
                            foreach (var field in parts[2].Split(';'))
                            {
                                int separator = field.IndexOf('=');
                                if (separator <= 0) continue;
                                string key = field.Substring(0, separator);
                                string value = field.Substring(separator + 1);
                                if (allowed.Contains(key) && safeField.IsMatch(value))
                                    clean.Append('|').Append(key).Append('=').Append(value);
                            }
                        }
                        if (recent.Count == 200) recent.Dequeue();
                        recent.Enqueue(clean.ToString());
                    }
                    foreach (string entry in recent) report.AppendLine(entry);
                    if (recent.Count == 0) report.AppendLine("No recent audio or transcription events.");
                }
            }
            return report.ToString();
        }

        public static void WriteException(string eventName, Exception exception, string context = null)
        {
            WriteException(eventName, exception, context, null);
        }

        /// <summary>
        /// <paramref name="description"/> carries the platform-supplied text of an unhandled
        /// failure. On .NET Native the managed exception reaching Application.UnhandledException
        /// has already lost its stack, while the event argument's own message still describes the
        /// throw site, so it is the only remaining way to attribute the fault.
        /// </summary>
        public static void WriteException(string eventName, Exception exception, string context, string description)
        {
            var prefix = string.IsNullOrEmpty(context) ? string.Empty : context + ";";

            if (exception == null)
            {
                Write(eventName, prefix + "result=error;type=none");
                return;
            }

            string details;

            try
            {
#if MODERN_TDLIB
                // Reflection and the dependency container wrap the original error.
                var root = exception;
                var chain = root.GetType().Name;
                while ((root is TargetInvocationException || root is DependencyResolutionException ||
                    root is TypeInitializationException) && root.InnerException != null)
                {
                    root = root.InnerException;
                    chain += ">" + root.GetType().Name;
                }

                details = $"result=error;hresult=0x{root.HResult:X8};type={root.GetType().Name};chain={chain}";

                // The parameter name carried by an argument exception identifies which value an
                // interop call rejected, which is what makes a marshalling failure actionable.
                // It is a compile-time identifier from the API surface, never user data.
                if (root is ArgumentException argument && !string.IsNullOrEmpty(argument.ParamName))
                {
                    details += $";param={argument.ParamName}";
                }

                // A missing native module surfaces as FileNotFoundException/DllNotFoundException
                // with HRESULT 0x8007007E, and the module name is the only thing that identifies
                // which payload failed to load. The HRESULT test keeps ordinary file I/O failures
                // out of this field, since those carry a caller-supplied name that may describe
                // user content; a module name is a build artifact.
                if (root.HResult == unchecked((int)0x8007007E))
                {
                    if (root is FileNotFoundException notFound && !string.IsNullOrEmpty(notFound.FileName))
                    {
                        details += $";missing_module={SanitizeErrorMessage(notFound.FileName, 120)}";
                    }
                    else
                    {
                        details += ";missing_module=unnamed";
                    }
                }

                details += $";message={SanitizeErrorMessage(root.Message)}";

                // .NET Native reduces a NullReferenceException message to the resource key
                // "Arg_NullReferenceException", so the frame list is the only thing that
                // identifies where the fault happened. Frames are method names from this
                // app's own surface, and the shared sanitizer still strips any path.
                var stack = root.StackTrace;
                if (IsStartupEvent(eventName))
                {
                    var site = AppStackFrame.Match(stack ?? string.Empty);
                    if (site.Success)
                    {
                        details = $"site={site.Groups[1].Value};" + details;
                    }
                    if (RuntimeResourceKey.IsMatch(root.Message ?? string.Empty))
                    {
                        details = $"resource={root.Message};" + details;
                    }
                }
                if (!string.IsNullOrEmpty(stack))
                {
                    var frames = stack.Replace("\r\n", "\n").Replace('\r', '\n').Replace("\n", " << ");
                    details += $";stack={SanitizeErrorMessage(frames, 900)}";
                }
                else
                {
                    // An exception surfaced through Application.UnhandledException has already
                    // had its stack discarded. The platform description is populated before that
                    // happens, so prefer it and fall back to ToString when none was supplied.
                    var text = string.IsNullOrEmpty(description) ? root.ToString() : description;
                    if (!string.IsNullOrEmpty(text))
                    {
                        var frames = text.Replace("\r\n", "\n").Replace('\r', '\n').Replace("\n", " << ");
                        details += $";detail={SanitizeErrorMessage(frames, 900)}";
                    }
                }
#else
                details = $"result=error;hresult=0x{exception.HResult:X8};type={exception.GetType().Name}";
#endif
            }
            catch
            {
                // This runs inside a catch handler on TDLib's receive thread. Letting a
                // logging failure escape would reach the native caller and fail the process
                // fast, replacing the original fault with a less useful one.
                details = "result=error;type=unavailable";
            }

            Write(eventName, prefix + details);
        }

        public static string CreateStartupReport()
        {
            var package = Package.Current.Id;
            var version = package.Version;
            var device = AnalyticsInfo.VersionInfo;
            var report = new StringBuilder();
            report.AppendLine("Khoilegram startup diagnostics");
            report.AppendLine($"App: {version.Major}.{version.Minor}.{version.Build}.{version.Revision} ({package.Architecture})");
            if (ulong.TryParse(device.DeviceFamilyVersion, out var os))
            {
                report.AppendLine($"Windows: {device.DeviceFamily} {os >> 48}.{(os >> 32) & 65535}.{(os >> 16) & 65535}.{os & 65535}");
            }
            report.AppendLine($"UI language: {CultureInfo.CurrentUICulture.Name}");
            report.AppendLine($"Exported UTC: {DateTimeOffset.UtcNow:O}");
            report.AppendLine();

            string[] lines;
            lock (FileSyncRoot)
            {
                var path = GetFilePath();
                Flush();
                lines = File.Exists(path) ? File.ReadAllLines(path) : Array.Empty<string>();
            }

            foreach (var line in SelectStartupEvents(lines))
            {
                report.AppendLine(line);
            }
            return report.ToString();
        }

        internal static IEnumerable<string> SelectStartupEvents(IEnumerable<string> lines)
        {
            var recent = new Queue<string>();
            foreach (var line in lines)
            {
                var parts = line.Split(new[] { '|' }, 3);
                if (parts.Length < 2 || !IsStartupEvent(parts[1]) ||
                    !DateTimeOffset.TryParseExact(parts[0], "O", CultureInfo.InvariantCulture, DateTimeStyles.None, out var time))
                {
                    continue;
                }

                var entry = new StringBuilder($"{time:O}|{parts[1]}");
                if (parts.Length == 3)
                {
                    // Once a raw exception message or stack starts, its semicolons must never
                    // be interpreted as additional structured fields.
                    foreach (var field in parts[2].Split(';'))
                    {
                        if (field.StartsWith("message=", StringComparison.Ordinal) || field.StartsWith("stack=", StringComparison.Ordinal) ||
                            field.StartsWith("detail=", StringComparison.Ordinal))
                        {
                            break;
                        }
                        if (StartupField.IsMatch(field))
                        {
                            entry.Append('|').Append(field);
                        }
                    }
                }

                recent.Enqueue(entry.ToString());
                if (recent.Count > 240)
                {
                    recent.Dequeue();
                }
            }
            return recent;
        }

        private static bool IsStartupEvent(string eventName)
        {
            switch (eventName)
            {
                case "startup.app":
                case "startup.configure":
                case "startup.start":
                case "startup.authorization":
                case "startup.activate":
                case "startup.navigate":
                case "startup.navigate.main":
                case "startup.navigation.failed":
                case "startup.waiting":
                case "startup.failed":
                case "startup.retry":
                case "startup.chats":
                case "main.construct":
                case "main.di.preflight":
                case "main.construct.page_header_visual":
                case "main.initialize":
                case "main.navigated_to":
                case "main.viewmodel":
                case "main.playback.media":
                case "main.playback.transport":
                case "main.playback.proximity":
                case "main.shortcuts.file":
                case "main.voip.proximity":
                case "tdlib.receive":
                case "tdlib.probe":
                case "tdlib.client":
                case "tdlib.parameters":
                case "tdlib.initialize":
                case "tdlib.options":
                case "tdlib.authorization":
                case "tdlib.chatlist.preload":
                case "tdlib.version":
                case "app.unhandled":
                case "app.unhandled.handler":
                case "app.unhandled.core.suppressed":
                case "app.unhandled.core.fatal":
                case "app.unobserved":
                case "app.lifecycle":
                    return true;
                default:
                    return false;
            }
        }

        public static string HashIdentifier(string value)
        {
            if (string.IsNullOrEmpty(value))
            {
                return "none";
            }

            try
            {
                var provider = HashAlgorithmProvider.OpenAlgorithm(HashAlgorithmNames.Sha256);
                var input = CryptographicBuffer.ConvertStringToBinary(value, BinaryStringEncoding.Utf8);
                var hash = CryptographicBuffer.EncodeToHexString(provider.HashData(input));
                return hash.Substring(0, 12);
            }
            catch
            {
                return "hash_error";
            }
        }

        /// <summary>
        /// Returns the file that native fault reporting appends to. It is deliberately not
        /// the main diagnostics log: a fault handler can only append with raw file APIs,
        /// while the managed writer tracks its own end-of-file offset and would write back
        /// over anything appended behind its back.
        /// </summary>
        public static string GetFaultFilePath()
        {
            try
            {
                var path = GetFilePath();
                return string.IsNullOrEmpty(path)
                    ? null
                    : Path.Combine(Path.GetDirectoryName(path), FaultFileName);
            }
            catch
            {
                return null;
            }
        }

        /// <summary>
        /// Moves anything the native fault handler recorded into the main log, so a single
        /// file still tells the whole story, then clears it.
        /// </summary>
        public static void DrainFaultFile()
        {
            try
            {
                var path = GetFaultFilePath();
                if (string.IsNullOrEmpty(path) || !File.Exists(path))
                {
                    return;
                }

                foreach (var line in File.ReadAllLines(path))
                {
                    if (!string.IsNullOrWhiteSpace(line))
                    {
                        Write("voip.fault", SanitizeErrorMessage(line.Trim()) + ";deferred=1");
                    }
                }

                File.Delete(path);
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"Unable to drain fault diagnostics: 0x{ex.HResult:X8}");
            }
        }

        public static string SanitizeErrorMessage(string message)        {
            return SanitizeErrorMessage(message, 256);
        }

        public static string SanitizeErrorMessage(string message, int maxLength)
        {
            if (string.IsNullOrWhiteSpace(message))
            {
                return "none";
            }

            try
            {
                var sanitized = message.Replace('\r', ' ').Replace('\n', ' ').Replace('|', '/');
                sanitized = Regex.Replace(sanitized, @"https?://\S+", "[redacted_uri]", RegexOptions.IgnoreCase);
                // Must run after the URI rule, otherwise it would consume "s://host" first.
                // Segments deliberately allow spaces so that a profile name such as
                // "C:\Users\John Smith\..." cannot survive redaction; over-redacting the
                // tail of a sentence is an acceptable trade for never emitting a path.
                sanitized = Regex.Replace(sanitized, @"[A-Za-z]:(?:[\\/][^\\/""\r\n]*)+", "[redacted_path]");
                sanitized = Regex.Replace(sanitized, @"\b\d{6,}\b", "[redacted_number]");
                // Framework resource keys and type names are the only locator left once
                // .NET Native strips an exception's stack, and they are long enough to trip
                // the opaque-token rule. Preserve that one identifier shape -- letters and
                // underscores only, and only when it names an exception -- together with the
                // two native status keys that reach this length, so that anything else
                // bearing digits, hyphens or arbitrary words (tokens, GUIDs, base64, URIs,
                // usernames, host labels, file names) still redacts.
                sanitized = Regex.Replace(sanitized, @"\b[A-Za-z0-9_-]{24,}\b", match =>
                    Regex.IsMatch(match.Value, @"^(?:Arg_[A-Za-z]+|[A-Za-z]*Exception[A-Za-z]*|stereo_playout_available|stereo_recording_available|Khoilegram(?:SurfaceBrush|ControlBrush|OutlineBrush|AccentBrush|SelectionBrush|ActionBrush|ActionTextBrush|PillButtonStyle|HeaderActionStyle))$")
                        ? match.Value
                        : "[redacted_token]");
                return sanitized.Length <= maxLength ? sanitized : sanitized.Substring(0, maxLength);
            }
            catch
            {
                return "sanitize_error";
            }
        }

        private static string GetFilePath()
        {
            try
            {
                var localFolder = ApplicationData.Current?.LocalFolder;
                if (localFolder == null || string.IsNullOrEmpty(localFolder.Path))
                {
                    return null;
                }

                return Path.Combine(localFolder.Path, DirectoryName, FileName);
            }
            catch
            {
                return null;
            }
        }
    }
}
