using Autofac;
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using Khoilegram.Services;
using Khoilegram.ViewModels.Delegates;

namespace Khoilegram.Views
{
    /// <summary>
    /// Single source of truth for where per-session TDLib databases live on disk.
    /// The modern TDLib build isolates them under a dedicated subfolder so the
    /// experimental package can never touch the stable app's production database.
    /// Every consumer must resolve paths through here, otherwise sessions that
    /// exist on disk are silently never registered at startup.
    /// </summary>
    public static class SessionStorage
    {
        public static string Root
        {
            get
            {
#if MODERN_TDLIB
                return System.IO.Path.Combine(Windows.Storage.ApplicationData.Current.LocalFolder.Path, "tdlib-experimental");
#else
                return Windows.Storage.ApplicationData.Current.LocalFolder.Path;
#endif
            }
        }

        public static string GetSessionDirectory(int session)
        {
            return System.IO.Path.Combine(Root, session.ToString(System.Globalization.CultureInfo.InvariantCulture));
        }

        public static IEnumerable<int> EnumerateStoredSessions()
        {
            string[] folders;

            try
            {
                var root = Root;
                if (!System.IO.Directory.Exists(root))
                {
                    yield break;
                }

                folders = System.IO.Directory.GetDirectories(root);
            }
            catch
            {
                yield break;
            }

            foreach (var folder in folders)
            {
                if (int.TryParse(System.IO.Path.GetFileName(folder), out int session))
                {
                    yield return session;
                }
            }
        }
    }

    public class TLContainer
    {
        private static TLContainer _instance = new TLContainer();

        //private Dictionary<int, IContainer> _containers = new Dictionary<int, IContainer>();
        private ConcurrentDictionary<int, IContainer> _containers = new ConcurrentDictionary<int, IContainer>();
        private ILifetimeService _lifetime;
        private IPasscodeService _passcode;
        private ILocaleService _locale;

        private TLContainer()
        {
            _lifetime = new LifetimeService();
            _passcode = new PasscodeService(SettingsService.Current.PasscodeLock);
            _locale = LocaleService.Current;
        }

        public ILifetimeService Lifetime => _lifetime;
        public IPasscodeService Passcode => _passcode;
        public ILocaleService Locale => _locale;

        public static TLContainer Current
        {
            get
            {
                return _instance;
            }
        }

        public IEnumerable<ISessionService> GetSessions()
        {
            return ResolveAll<ISessionService>();
        }

        public IEnumerable<T> ResolveAll<T>()
        {
            foreach (var container in _containers.Values)
            {
                if (container != null)
                {
                    yield return container.Resolve<T>();
                }
            }
        }

        public IContainer Build(int id, Func<ContainerBuilder, int, IContainer> factory)
        {
            //for (int i = 0; i < Telegram.Api.Constants.AccountsMaxCount; i++)
            //{
            //    //if (_containers.ContainsKey(i))
            //    if (_containers[i] != null)
            //    {
            //        continue;
            //    }

            //}

            var builder = new ContainerBuilder();
            builder.RegisterInstance(_lifetime).As<ILifetimeService>();
            builder.RegisterInstance(_passcode).As<IPasscodeService>();
            builder.RegisterInstance(_locale).As<ILocaleService>();

            return _containers[id] = factory(builder, id);
        }

        /// <summary>
        /// Records whether every service required by the authenticated chat shell is
        /// registered before Autofac constructs MainViewModel. This is deliberately a
        /// read-only check: startup diagnostics must not activate services or change the
        /// user's session while investigating a device-specific startup failure.
        /// </summary>
        public string DescribeMainViewModelRegistrations()
        {
            var session = _lifetime.ActiveItem;
            if (session == null)
            {
                return "session_index=none;container=missing;registered=0;missing=active_session";
            }

            if (!_containers.TryGetValue(session.Id, out IContainer container) || container == null)
            {
                return $"session_index={session.Id};container=missing;registered=0;missing=session_container";
            }

            var missing = new List<string>();
            var registered = 0;
            CheckRegistration<IProtoService>(container, "proto", missing, ref registered);
            CheckRegistration<ICacheService>(container, "cache", missing, ref registered);
            CheckRegistration<ISettingsService>(container, "settings", missing, ref registered);
            CheckRegistration<IEventAggregator>(container, "aggregator", missing, ref registered);
            CheckRegistration<INotificationsService>(container, "notifications", missing, ref registered);
            CheckRegistration<IContactsService>(container, "contacts", missing, ref registered);
            CheckRegistration<IVibrationService>(container, "vibration", missing, ref registered);
            CheckRegistration<IPasscodeService>(container, "passcode", missing, ref registered);
            CheckRegistration<ILifetimeService>(container, "lifetime", missing, ref registered);
            CheckRegistration<ISessionService>(container, "session", missing, ref registered);
            CheckRegistration<IVoIPService>(container, "voip", missing, ref registered);
            CheckRegistration<ISettingsSearchService>(container, "settings_search", missing, ref registered);
            CheckRegistration<IEmojiSetService>(container, "emoji", missing, ref registered);
#if CLOUDUPDATES
            CheckRegistration<ICloudUpdateService>(container, "cloud_updates", missing, ref registered);
#endif
            CheckRegistration<IPlaybackService>(container, "playback", missing, ref registered);
            CheckRegistration<IShortcutsService>(container, "shortcuts", missing, ref registered);

            return $"session_index={session.Id};container=present;registered={registered};missing={(missing.Count == 0 ? "none" : string.Join(",", missing))}";
        }

        private static void CheckRegistration<TService>(IContainer container, string name, IList<string> missing, ref int registered)
        {
            if (container.IsRegistered<TService>())
            {
                registered++;
            }
            else
            {
                missing.Add(name);
            }
        }

        public void Destroy(int id)
        {
            if (_containers.TryRemove(id, out IContainer container))
            {
                container.Dispose();
            }
        }

        public TService Resolve<TService>(int session = int.MaxValue)
        {
            if (session == int.MaxValue)
            {
                session = _lifetime.ActiveItem?.Id ?? 0;
            }

            var result = default(TService);
            //if (_containers.TryGetValue(account, out IContainer container))
            if (_containers.TryGetValue(session, out IContainer container))
            {
                result = container.Resolve<TService>();
            }

            return result;
        }

        public bool TryResolve<TService>(int session, out TService result)
        {
            if (session == int.MaxValue)
            {
                session = _lifetime.ActiveItem?.Id ?? 0;
            }

            result = default;
            
            //if (_containers.TryGetValue(account, out IContainer container))
            if (_containers.TryGetValue(session, out IContainer container))
            {
                result = container.Resolve<TService>();
            }

            return result != null;
        }

        public TService Resolve<TService, TDelegate>(TDelegate delegato, int session = int.MaxValue)
            where TService : IDelegable<TDelegate>
            where TDelegate : IViewModelDelegate
        {
            if (session == int.MaxValue)
            {
                session = _lifetime.ActiveItem?.Id ?? 0;
            }

            var result = default(TService);
            //if (_containers.TryGetValue(account, out IContainer container))
            if (_containers.TryGetValue(session, out IContainer container))
            {
                result = container.Resolve<TService>();
            }

            if (result != null)
            {
                result.Delegate = delegato;
            }

            return result;
        }
    }
}
