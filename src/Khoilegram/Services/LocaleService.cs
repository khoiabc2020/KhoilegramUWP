using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using Telegram.Td;
using Telegram.Td.Api;
using Khoilegram.Common;
using Khoilegram.Views;
using Windows.ApplicationModel.Resources;
using Windows.ApplicationModel.Resources.Core;
using Windows.Storage;

namespace Khoilegram.Services
{
    public interface ILocaleService : IHandle<UpdateLanguagePackStrings>
    {
        Task<BaseObject> SetLanguageAsync(LanguagePackInfo info, bool refresh);

        string Language { get; }

        string GetString(string key);
        string GetString(string key, int quantity);
    }

    public class LocaleService : ILocaleService
    {
        private const int QUANTITY_OTHER = 0x0000;
        private const int QUANTITY_ZERO = 0x0001;
        private const int QUANTITY_ONE = 0x0002;
        private const int QUANTITY_TWO = 0x0004;
        private const int QUANTITY_FEW = 0x0008;
        private const int QUANTITY_MANY = 0x0010;

        private readonly ResourceLoader _loader;
        private readonly ResourceLoader _loaderAdditional;

        private static readonly Regex ArgumentPattern = new Regex("%%|%(?:([1-9][0-9]*)\\$)?[ds]");
        private static readonly string[] PluralSuffixes = { "Zero", "One", "Two", "Few", "Many", "Other" };
        private readonly ConcurrentDictionary<string, ConcurrentDictionary<string, string>> _languagePack =
            new ConcurrentDictionary<string, ConcurrentDictionary<string, string>>(StringComparer.OrdinalIgnoreCase);
        private readonly SemaphoreSlim _languageChange = new SemaphoreSlim(1, 1);
        private ResourceContext _resourceContext;
        private string _languageCode;
        private string _languagePlural;
        private string _languageBaseCode;

        private string _languagePath;

        public LocaleService()
        {
            _loader = ResourceLoader.GetForViewIndependentUse("Resources");
            _loaderAdditional = ResourceLoader.GetForViewIndependentUse("Additional");

            _languagePath = Path.Combine(ApplicationData.Current.LocalFolder.Path, "langpack");

            _languageCode = SettingsService.Current.LanguagePackId;
            _languagePlural = SettingsService.Current.LanguagePluralId;
            _languageBaseCode = SettingsService.Current.LanguageBasePackId;
            _resourceContext = CreateResourceContext(_languageCode, _languageBaseCode, _languagePlural);

            Locale.SetRules(_languagePlural);
        }

        private static ILocaleService _current;
        public static ILocaleService Current => _current = _current ?? new LocaleService();

        public string Language => _languageCode;

        private static ResourceContext CreateResourceContext(string code, string baseCode, string pluralCode)
        {
            var context = ResourceContext.GetForViewIndependentUse().Clone();
            context.Languages = new[] { code, baseCode, pluralCode, "en" }
                .Where(value => !string.IsNullOrEmpty(value) && Windows.Globalization.Language.IsWellFormed(value))
                .Select(value => string.Equals(value, "vi", StringComparison.OrdinalIgnoreCase) ? "vi-VN" :
                    string.Equals(value, "zh-hans", StringComparison.OrdinalIgnoreCase) ? "zh-CN" : value)
                .Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
            return context;
        }

        public async Task<BaseObject> SetLanguageAsync(LanguagePackInfo info, bool refresh)
        {
            await _languageChange.WaitAsync();
            try
            {
                var clients = TLContainer.Current.ResolveAll<IProtoService>().ToList();
                var active = TLContainer.Current.Resolve<IProtoService>();
                if (refresh && active != null)
                {
                    if (!info.IsOfficial && !info.IsInstalled)
                    {
                        var added = await active.SendAsync(new AddCustomServerLanguagePack(info.Id));
                        if (!(added is Ok))
                        {
                            return added;
                        }
                    }
                    var sync = await active.SendAsync(new SynchronizeLanguagePack(info.Id));
                    if (!(sync is Ok))
                    {
                        return sync;
                    }
                }

                var changed = new List<IProtoService>();
                var previous = _languageCode;
                foreach (var client in clients)
                {
                    var response = await client.SendAsync(new SetOption("language_pack_id", new OptionValueString(info.Id)));
                    if (!(response is Ok))
                    {
                        foreach (var applied in changed)
                        {
                            await applied.SendAsync(new SetOption("language_pack_id", new OptionValueString(previous)));
                        }
                        return response;
                    }
                    changed.Add(client);
                }

                _resourceContext = CreateResourceContext(info.Id, info.BaseLanguagePackId, info.PluralCode);
                _languageCode = info.Id;
                _languagePlural = info.PluralCode;
                _languageBaseCode = info.BaseLanguagePackId;
                _languagePack.TryRemove(info.Id, out _);
                SettingsService.Current.LanguagePackId = info.Id;
                SettingsService.Current.LanguagePluralId = info.PluralCode;
                SettingsService.Current.LanguageBasePackId = info.BaseLanguagePackId ?? string.Empty;
                Locale.SetRules(info.PluralCode);
                return new Ok();
            }
            finally
            {
                _languageChange.Release();
            }
        }

        private string GetBundledString(string mapName, string key, ResourceLoader fallback)
        {
            try
            {
                var map = ResourceManager.Current.MainResourceMap.GetSubtree(mapName);
                var candidate = map?.GetValue(key, _resourceContext);
                if (candidate != null)
                {
                    return candidate.ValueAsString;
                }
            }
            catch (System.Runtime.InteropServices.COMException)
            {
                // An unavailable key or language falls back to the packaged default.
            }
            return fallback.GetString(key);
        }

        public void saveRemoteLocaleStrings(string lang, LanguagePackStrings difference)
        {
            string GetName(string value)
            {
                return value;
            }

            var fileName = Path.Combine(ApplicationData.Current.LocalFolder.Path, "test", lang, "Resources.resw");
            try
            {
                var values = new Dictionary<string, string>();
                var already = new List<string>();
                for (int a = 0; a < difference.Strings.Count; a++)
                {
                    if (difference.Strings[a].Value is LanguagePackStringValueOrdinary single)
                    {
                        if (difference.Strings[a].Key == difference.Strings[a].Key.ToLower())
                        {
                            continue;
                        }
                        //else if (difference.Strings[a].Key == difference.Strings[a].Key.ToUpper())
                        //{
                        //    continue;
                        //}
                        else if (difference.Strings[a].Key.StartsWith("_"))
                        {
                            continue;
                        }

                        if (already.Contains(GetName(difference.Strings[a].Key).ToLower()))
                        {
                            continue;
                        }

                        values[GetName(difference.Strings[a].Key)] = GetValue(single.Value);
                        already.Add(GetName(difference.Strings[a].Key).ToLower());
                    }
                    else if (difference.Strings[a].Value is LanguagePackStringValuePluralized pluralized)
                    {
                        values[GetName(difference.Strings[a].Key) + "Zero"] = GetValue(pluralized.ZeroValue ?? string.Empty);
                        values[GetName(difference.Strings[a].Key) + "One"] = GetValue(pluralized.OneValue ?? string.Empty);
                        values[GetName(difference.Strings[a].Key) + "Two"] = GetValue(pluralized.TwoValue ?? string.Empty);
                        values[GetName(difference.Strings[a].Key) + "Few"] = GetValue(pluralized.FewValue ?? string.Empty);
                        values[GetName(difference.Strings[a].Key) + "Many"] = GetValue(pluralized.ManyValue ?? string.Empty);
                        values[GetName(difference.Strings[a].Key) + "Other"] = GetValue(pluralized.OtherValue ?? string.Empty);
                    }
                    else if (difference.Strings[a].Value is LanguagePackStringValueDeleted deleted)
                    {
                        values.Remove(GetName(difference.Strings[a].Key));
                    }
                }

                Directory.CreateDirectory(Path.GetDirectoryName(fileName));
                System.IO.File.Delete(fileName);

                var writer = new StreamWriter(new FileStream(fileName, FileMode.OpenOrCreate));
                //writer.Write("<?xml version=\"1.0\" encoding=\"utf-8\"?>\n");
                //writer.Write("<resources>\n");
                writer.Write("<?xml version=\"1.0\" encoding=\"utf-8\"?>\n");
                writer.Write("<root>\n");
                writer.Write("  <xsd:schema id=\"root\" xmlns=\"\" xmlns:xsd=\"http://www.w3.org/2001/XMLSchema\" xmlns:msdata=\"urn:schemas-microsoft-com:xml-msdata\">\n");
                writer.Write("    <xsd:import namespace=\"http://www.w3.org/XML/1998/namespace\" />\n");
                writer.Write("    <xsd:element name=\"root\" msdata:IsDataSet=\"true\">\n");
                writer.Write("      <xsd:complexType>\n");
                writer.Write("        <xsd:choice maxOccurs=\"unbounded\">\n");
                writer.Write("          <xsd:element name=\"metadata\">\n");
                writer.Write("            <xsd:complexType>\n");
                writer.Write("              <xsd:sequence>\n");
                writer.Write("                <xsd:element name=\"value\" type=\"xsd:string\" minOccurs=\"0\" />\n");
                writer.Write("              </xsd:sequence>\n");
                writer.Write("              <xsd:attribute name=\"name\" use=\"required\" type=\"xsd:string\" />\n");
                writer.Write("              <xsd:attribute name=\"type\" type=\"xsd:string\" />\n");
                writer.Write("              <xsd:attribute name=\"mimetype\" type=\"xsd:string\" />\n");
                writer.Write("              <xsd:attribute ref=\"xml:space\" />\n");
                writer.Write("            </xsd:complexType>\n");
                writer.Write("          </xsd:element>\n");
                writer.Write("          <xsd:element name=\"assembly\">\n");
                writer.Write("            <xsd:complexType>\n");
                writer.Write("              <xsd:attribute name=\"alias\" type=\"xsd:string\" />\n");
                writer.Write("              <xsd:attribute name=\"name\" type=\"xsd:string\" />\n");
                writer.Write("            </xsd:complexType>\n");
                writer.Write("          </xsd:element>\n");
                writer.Write("          <xsd:element name=\"data\">\n");
                writer.Write("            <xsd:complexType>\n");
                writer.Write("              <xsd:sequence>\n");
                writer.Write("                <xsd:element name=\"value\" type=\"xsd:string\" minOccurs=\"0\" msdata:Ordinal=\"1\" />\n");
                writer.Write("                <xsd:element name=\"comment\" type=\"xsd:string\" minOccurs=\"0\" msdata:Ordinal=\"2\" />\n");
                writer.Write("              </xsd:sequence>\n");
                writer.Write("              <xsd:attribute name=\"name\" type=\"xsd:string\" use=\"required\" msdata:Ordinal=\"1\" />\n");
                writer.Write("              <xsd:attribute name=\"type\" type=\"xsd:string\" msdata:Ordinal=\"3\" />\n");
                writer.Write("              <xsd:attribute name=\"mimetype\" type=\"xsd:string\" msdata:Ordinal=\"4\" />\n");
                writer.Write("              <xsd:attribute ref=\"xml:space\" />\n");
                writer.Write("            </xsd:complexType>\n");
                writer.Write("          </xsd:element>\n");
                writer.Write("          <xsd:element name=\"resheader\">\n");
                writer.Write("            <xsd:complexType>\n");
                writer.Write("              <xsd:sequence>\n");
                writer.Write("                <xsd:element name=\"value\" type=\"xsd:string\" minOccurs=\"0\" msdata:Ordinal=\"1\" />\n");
                writer.Write("              </xsd:sequence>\n");
                writer.Write("              <xsd:attribute name=\"name\" type=\"xsd:string\" use=\"required\" />\n");
                writer.Write("            </xsd:complexType>\n");
                writer.Write("          </xsd:element>\n");
                writer.Write("        </xsd:choice>\n");
                writer.Write("      </xsd:complexType>\n");
                writer.Write("    </xsd:element>\n");
                writer.Write("  </xsd:schema>\n");
                writer.Write("  <resheader name=\"resmimetype\">\n");
                writer.Write("    <value>text/microsoft-resx</value>\n");
                writer.Write("  </resheader>\n");
                writer.Write("  <resheader name=\"version\">\n");
                writer.Write("    <value>2.0</value>\n");
                writer.Write("  </resheader>\n");
                writer.Write("  <resheader name=\"reader\">\n");
                writer.Write("    <value>System.Resources.ResXResourceReader, System.Windows.Forms, Version=4.0.0.0, Culture=neutral, PublicKeyToken=b77a5c561934e089</value>\n");
                writer.Write("  </resheader>\n");
                writer.Write("  <resheader name=\"writer\">\n");
                writer.Write("    <value>System.Resources.ResXResourceWriter, System.Windows.Forms, Version=4.0.0.0, Culture=neutral, PublicKeyToken=b77a5c561934e089</value>\n");
                writer.Write("  </resheader>\n");


                foreach (var entry in values.OrderBy(x => x.Key))
                {
                    //writer.Write($"<string name=\"{entry.Key}\">{entry.Value}</string>\n");
                    writer.Write($"  <data name=\"{entry.Key}\" xml:space=\"preserve\">\n");
                    if (string.IsNullOrEmpty(entry.Value))
                    {
                        writer.Write($"    <value/>\n");
                    }
                    else
                    {
                        writer.Write($"    <value>{entry.Value.Replace("&", "&amp;")}</value>\n");
                    }
                    writer.Write($"  </data>\n");
                }

                writer.Write("</root>");
                //writer.Write("</resources>");
                writer.Dispose();

                //var valuesToSet = getLocaleFileStrings(finalFile);
                //{
                //    LocaleInfo localeInfo = getLanguageFromDict(difference.lang_code);
                //    if (localeInfo != null)
                //    {
                //        localeInfo.version = difference.version;
                //    }
                //    saveOtherLanguages();
                //    if (currentLocaleInfo != null && currentLocaleInfo.isLocal())
                //    {
                //        return;
                //    }
                //    try
                //    {
                //        Locale newLocale;
                //        String[] args = localeInfo.shortName.split("_");
                //        if (args.length == 1)
                //        {
                //            newLocale = new Locale(localeInfo.shortName);
                //        }
                //        else
                //        {
                //            newLocale = new Locale(args[0], args[1]);
                //        }
                //        if (newLocale != null)
                //        {
                //            languageOverride = localeInfo.shortName;

                //            SharedPreferences preferences = ApplicationLoader.applicationContext.getSharedPreferences("mainconfig", Activity.MODE_PRIVATE);
                //            SharedPreferences.Editor editor = preferences.edit();
                //            editor.putString("language", localeInfo.getKey());
                //            editor.commit();
                //        }
                //        if (newLocale != null)
                //        {
                //            localeValues = valuesToSet;
                //            currentLocale = newLocale;
                //            currentLocaleInfo = localeInfo;
                //            currentPluralRules = allRules.get(currentLocale.getLanguage());
                //            if (currentPluralRules == null)
                //            {
                //                currentPluralRules = allRules.get("en");
                //            }
                //            changingConfiguration = true;
                //            Locale.setDefault(currentLocale);
                //            android.content.res.Configuration config = new android.content.res.Configuration();
                //            config.locale = currentLocale;
                //            ApplicationLoader.applicationContext.getResources().updateConfiguration(config, ApplicationLoader.applicationContext.getResources().getDisplayMetrics());
                //            changingConfiguration = false;
                //        }
                //    }
                //    catch (Exception e)
                //    {
                //        FileLog.e(e);
                //        changingConfiguration = false;
                //    }
                //    recreateFormatters();
                //    NotificationCenter.getInstance().postNotificationName(NotificationCenter.reloadInterface);
                //}
            }
            catch (Exception ignore)
            {
                Logs.Logger.Error(Logs.Target.API, ignore.Message, "LocaleService");
            }
        }


        public string GetString(string key)
        {
            var code = _languageCode;
            var values = GetLanguagePack(code);
            if (key.StartsWith("Additional.", StringComparison.Ordinal))
            {
                return values.GetOrAdd(key, entry => GetBundledString("Additional", entry.Substring(11), _loaderAdditional));
            }

            if (values.TryGetValue(key, out string value))
            {
                return value;
            }

            var result = GetRemoteString(code, key);
            if (result is LanguagePackStringValueOrdinary ordinary)
            {
                return values[key] = GetValue(ordinary.Value);
            }

#if zDEBUG
            var text = _loader.GetString(key);
            if (text.Length > 0)
            {
                return text;
            }

            return key;
#else
            return values.GetOrAdd(key, entry => GetBundledString("Resources", entry, _loader));
#endif
        }

        public string GetString(string key, int quantity)
        {
            var suffix = StringForQuantity(quantity);
            var selector = PluralCacheKey(key, suffix);

            var code = _languageCode;
            var values = GetLanguagePack(code);
            if (values.TryGetValue(selector, out string value))
            {
                return value;
            }

            var result = GetRemoteString(code, key);
            if (result is LanguagePackStringValuePluralized pluralized)
            {
                CachePlural(values, key, pluralized);
                if (values.TryGetValue(selector, out var translated))
                    return translated;
            }

#if zDEBUG
            var text = _loader.GetString(key + suffix);
            if (text.Length > 0)
            {
                return text;
            }

            return key + suffix;
#else
            return values.GetOrAdd(selector, _ =>
            {
                var text = GetBundledString("Resources", key + suffix, _loader);
                return string.IsNullOrEmpty(text) ? GetBundledString("Resources", key + "Other", _loader) : text;
            });
#endif
        }

        private BaseObject GetRemoteString(string code, string key)
        {
            var value = Client.Execute(new GetLanguagePackString(_languagePath, "android", code, key));
            if ((value is Error || value is LanguagePackStringValueDeleted) &&
                !string.IsNullOrEmpty(_languageBaseCode) &&
                !string.Equals(code, _languageBaseCode, StringComparison.OrdinalIgnoreCase))
                return Client.Execute(new GetLanguagePackString(_languagePath, "android", _languageBaseCode, key));
            return value;
        }

        private static string PluralCacheKey(string key, string suffix) => "plural:" + key + ":" + suffix;

        private void CachePlural(ConcurrentDictionary<string, string> values, string key, LanguagePackStringValuePluralized pluralized)
        {
            var forms = new[] { pluralized.ZeroValue, pluralized.OneValue, pluralized.TwoValue,
                pluralized.FewValue, pluralized.ManyValue, pluralized.OtherValue };
            for (var index = 0; index < forms.Length; index++)
            {
                var form = string.IsNullOrEmpty(forms[index]) ? pluralized.OtherValue : forms[index];
                var translated = string.IsNullOrEmpty(form)
                    ? GetBundledString("Resources", key + PluralSuffixes[index], _loader)
                    : GetValue(form);
                values[PluralCacheKey(key, PluralSuffixes[index])] = translated;
            }
        }

        private string GetValue(string value)
        {
            if (string.IsNullOrEmpty(value)) return string.Empty;
            if (value.StartsWith("\"") && value.EndsWith("\""))
            {
                value = value.Trim('"');
            }

            if (value.IndexOf('%') < 0)
            {
                return value;
            }
            var nextArgument = 0;
            return ArgumentPattern.Replace(value, match =>
            {
                if (match.Value == "%%") return "%";
                var index = match.Groups[1].Success ? int.Parse(match.Groups[1].Value) - 1 : nextArgument++;
                return "{" + index + "}";
            });
        }

        #region Handle

        public void Handle(UpdateLanguagePackStrings update)
        {
            if (string.Equals(update.LanguagePackId, _languageBaseCode, StringComparison.OrdinalIgnoreCase) &&
                !string.Equals(update.LanguagePackId, _languageCode, StringComparison.OrdinalIgnoreCase))
                _languagePack.TryRemove(_languageCode, out _);

            var values = GetLanguagePack(update.LanguagePackId);

            foreach (var value in update.Strings)
            {
                switch (value.Value)
                {
                    case LanguagePackStringValueOrdinary ordinary:
                        values[value.Key] = GetValue(ordinary.Value);
                        break;
                    case LanguagePackStringValuePluralized pluralized:
                        CachePlural(values, value.Key, pluralized);
                        break;
                    case LanguagePackStringValueDeleted _:
                        values.TryRemove(value.Key, out _);
                        foreach (var suffix in PluralSuffixes)
                            values.TryRemove(PluralCacheKey(value.Key, suffix), out _);
                        break;
                }
            }
        }

        #endregion

        private ConcurrentDictionary<string, string> GetLanguagePack(string key)
        {
            return _languagePack.GetOrAdd(key, _ => new ConcurrentDictionary<string, string>());
        }

        private string StringForQuantity(int quantity)
        {
            switch (quantity)
            {
                case QUANTITY_ZERO:
                    return "Zero";
                case QUANTITY_ONE:
                    return "One";
                case QUANTITY_TWO:
                    return "Two";
                case QUANTITY_FEW:
                    return "Few";
                case QUANTITY_MANY:
                    return "Many";
                default:
                    return "Other";
            }
        }
    }
}
