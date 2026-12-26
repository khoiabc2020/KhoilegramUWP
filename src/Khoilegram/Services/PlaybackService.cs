using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using Telegram.Td.Api;
using Khoilegram.Common;
using Khoilegram.Navigation;
using Khoilegram.Services.Updates;
using Windows.Devices.Sensors;
using Windows.Foundation;
using Windows.Media;
using Windows.Media.Core;
using Windows.Media.Playback;
using Windows.Phone.Media.Devices;
using Windows.Storage;

namespace Khoilegram.Services
{
    public interface IPlaybackService : INotifyPropertyChanged
    {
        IReadOnlyList<PlaybackItem> Items { get; }

        Message CurrentItem { get; }

        double PlaybackRate { get; set; }

        double Volume { get; set; }

        void Pause();
        void Play();

        void MoveNext();
        void MovePrevious();

        void SetPosition(TimeSpan span);

        void Clear();

        void Enqueue(Message message);

        TimeSpan Position { get; }
        TimeSpan Duration { get; }

        MediaPlaybackState PlaybackState { get; }



        bool? IsRepeatEnabled { get; set; }
        bool IsShuffleEnabled { get; set; }
        bool IsReversed { get; set; }


        bool IsSupportedPlaybackRateRange(double min, double max);



        event TypedEventHandler<MediaPlaybackSession, MediaPlayerFailedEventArgs> MediaFailed;
        event TypedEventHandler<MediaPlaybackSession, object> PlaybackStateChanged;
        event TypedEventHandler<MediaPlaybackSession, object> PositionChanged;
        event EventHandler PlaylistChanged;
    }

    public class PlaybackService : BindableBase, IPlaybackService, IHandle<UpdateFile>
    {
        private readonly IProtoService _protoService;
        private readonly ICacheService _cacheService;
        private readonly ISettingsService _settingsService;
        private readonly IEventAggregator _aggregator;

        private MediaPlayer _mediaPlayer;

        private SystemMediaTransportControls _transport;

        private readonly Dictionary<string, PlaybackItem> _mapping = new Dictionary<string, PlaybackItem>();

        private readonly FileContext<RemoteFileStream> _streams = new FileContext<RemoteFileStream>();

        private List<PlaybackItem> _items;
        private Queue<Message> _queue;

        public event TypedEventHandler<MediaPlaybackSession, MediaPlayerFailedEventArgs> MediaFailed;
        public event TypedEventHandler<MediaPlaybackSession, object> PlaybackStateChanged;
        public event TypedEventHandler<MediaPlaybackSession, object> PositionChanged;
        public event EventHandler PlaylistChanged;

        public PlaybackService(IProtoService protoService, ICacheService cacheService, ISettingsService settingsService, IEventAggregator aggregator)
        {
            _protoService = protoService;
            _cacheService = cacheService;
            _settingsService = settingsService;
            _aggregator = aggregator;
            _aggregator.Subscribe(this);
        }

        private bool TryInitializePlayer()
        {
            if (_mediaPlayer != null)
            {
                return true;
            }
            if (!ApiInfo.IsMediaSupported)
            {
                return false;
            }

            MediaPlayer player = null;
            try
            {
                player = new MediaPlayer();
                player.CommandManager.IsEnabled = false;
                player.Volume = Volume;
                var session = player.PlaybackSession;
                session.PlaybackStateChanged += OnPlaybackStateChanged;
                session.PositionChanged += OnPositionChanged;
                player.MediaFailed += OnMediaFailed;
                player.MediaEnded += OnMediaEnded;
                player.SourceChanged += OnSourceChanged;
                _mediaPlayer = player;
            }
            catch (Exception ex)
            {
                Logs.PushDiagnostics.WriteException("main.playback.media", ex);
                try
                {
                    player?.Dispose();
                }
                catch (Exception disposeError)
                {
                    Logs.PushDiagnostics.WriteException("main.playback.media", disposeError, "step=dispose");
                }
                return false;
            }

            try
            {
                var transport = player.SystemMediaTransportControls;
                transport.AutoRepeatMode = RepeatMode;
                transport.PlaybackRate = _playbackRate;
                transport.ShuffleEnabled = _isShuffleEnabled;
                transport.ButtonPressed += Transport_ButtonPressed;
                _transport = transport;
            }
            catch (Exception ex)
            {
                Logs.PushDiagnostics.WriteException("main.playback.transport", ex);
            }

            try
            {
                var watcher = Windows.Devices.Enumeration.DeviceInformation.CreateWatcher(ProximitySensor.GetDeviceSelector());
                watcher.Added += OnProximitySensorAdded;
                watcher.Start();
                _watcher = watcher;
            }
            catch (Exception ex)
            {
                Logs.PushDiagnostics.WriteException("main.playback.proximity", ex);
            }
            return true;
        }

        #region SystemMediaTransportControls

        private void Transport_AutoRepeatModeChangeRequested(SystemMediaTransportControls sender, AutoRepeatModeChangeRequestedEventArgs args)
        {
            IsRepeatEnabled = args.RequestedAutoRepeatMode == MediaPlaybackAutoRepeatMode.List
                ? true
                : args.RequestedAutoRepeatMode == MediaPlaybackAutoRepeatMode.Track
                ? null
                : (bool?)false;
        }

        private void Transport_ButtonPressed(SystemMediaTransportControls sender, SystemMediaTransportControlsButtonPressedEventArgs args)
        {
            switch (args.Button)
            {
                case SystemMediaTransportControlsButton.Play:
                    _mediaPlayer.Play();
                    break;
                case SystemMediaTransportControlsButton.Pause:
                    _mediaPlayer.Pause();
                    break;
                case SystemMediaTransportControlsButton.Rewind:
                    _mediaPlayer.StepBackwardOneFrame();
                    break;
                case SystemMediaTransportControlsButton.FastForward:
                    _mediaPlayer.StepForwardOneFrame();
                    break;
                case SystemMediaTransportControlsButton.Previous:
                    if (Position.TotalSeconds > 5)
                    {
                        SetPosition(TimeSpan.Zero);
                    }
                    else
                    {
                        MovePrevious();
                    }
                    break;
                case SystemMediaTransportControlsButton.Next:
                    MoveNext();
                    break;
            }
        }

        #endregion

        private void OnSourceChanged(MediaPlayer sender, object args)
        {
            if (sender.Source is MediaSource source && source.CustomProperties.TryGet("token", out string token) && _mapping.TryGetValue(token, out PlaybackItem item))
            {
                CurrentPlayback = item;

                var message = item.Message;
                if ((message.Content is MessageVideoNote videoNote && !videoNote.IsViewed && !message.IsOutgoing) || (message.Content is MessageVoiceNote voiceNote && !voiceNote.IsListened && !message.IsOutgoing))
                {
                    _protoService.Send(new OpenMessageContent(message.ChatId, message.Id));
                }

                if (message.Content is MessageVoiceNote)
                    EnableDisplayOnOffController();
                else
                    DisableDisplayOnOffController();
            }
        }

        private void OnMediaEnded(MediaPlayer sender, object args)
        {
            if (sender.Source is MediaSource source && source.CustomProperties.TryGet("token", out string token) && _mapping.TryGetValue(token, out PlaybackItem item))
            {
                if (item.Message.Content is MessageAudio && RepeatMode == MediaPlaybackAutoRepeatMode.Track)
                {
                    _mediaPlayer.Play();
                }
                else
                {
                    var index = _items.IndexOf(item);
                    if (index == -1 || index == (_isReversed ? 0 : _items.Count - 1))
                    {
                        if (item.Message.Content is MessageAudio && RepeatMode == MediaPlaybackAutoRepeatMode.List)
                        {
                            SetSource(_items, _isReversed ? _items.Count - 1 : 0);
                            _mediaPlayer.Play();
                        }
                        else
                        {
                            Clear();
                        }
                    }
                    else
                    {
                        SetSource(_items, _isReversed ? index - 1 : index + 1);
                        _mediaPlayer.Play();
                    }
                }
            }
        }

        private void OnMediaFailed(MediaPlayer sender, MediaPlayerFailedEventArgs args)
        {
            var current = CurrentPlayback;
            var currentFile = current?.File;
            var isVoice = current?.Message?.Content is MessageVoiceNote || (current?.Message?.Content as MessageText)?.WebPage?.VoiceNote != null;
            var ext = string.Empty;
            try
            {
                if (!string.IsNullOrEmpty(currentFile?.Local?.Path))
                {
                    ext = System.IO.Path.GetExtension(currentFile.Local.Path);
                }
            }
            catch { }

            if (ApiInfo.IsPhoneContractPresent &&
                sender.Source is MediaSource source &&
                source.CustomProperties.TryGet("alternativeMimeTypeSource", out MediaSource guessedMimeTypeSource) &&
                guessedMimeTypeSource != null && ReferenceEquals(current?.Source, source) &&
                source.CustomProperties.TryGet("file", out int fileId) &&
                source.CustomProperties.TryGet("message", out long messageId) &&
                source.CustomProperties.TryGet("chat", out long chatId) &&
                source.CustomProperties.TryGet("token", out string token))
            {
                Logs.PushDiagnostics.Write("main.playback.failed",
                    $"stage=retry;error={args.Error};hr=0x{args.ExtendedErrorCode?.HResult ?? 0:X8};msg={Logs.PushDiagnostics.SanitizeErrorMessage(args.ErrorMessage)};voice={isVoice};completed={currentFile?.Local?.IsDownloadingCompleted == true};ext={ext}");

                source.CustomProperties.Remove("alternativeMimeTypeSource");
                var index = _items.IndexOf(current);
                guessedMimeTypeSource.CustomProperties["file"] = fileId;
                guessedMimeTypeSource.CustomProperties["message"] = messageId;
                guessedMimeTypeSource.CustomProperties["chat"] = chatId;
                guessedMimeTypeSource.CustomProperties["token"] = token;
                if (index > -1)
                    _items[index].Source = guessedMimeTypeSource;
                _mediaPlayer.Source = guessedMimeTypeSource;
                try { source.Dispose(); } catch { }
                _mediaPlayer.Play();
                return;
            }

            Logs.PushDiagnostics.Write("main.playback.failed",
                $"stage=final;error={args.Error};hr=0x{args.ExtendedErrorCode?.HResult ?? 0:X8};msg={Logs.PushDiagnostics.SanitizeErrorMessage(args.ErrorMessage)};voice={isVoice};completed={currentFile?.Local?.IsDownloadingCompleted == true};ext={ext};mime={GetMimeType(current?.Message) ?? "null"}");

            Clear();
            MediaFailed?.Invoke(sender.PlaybackSession, args);
        }

        private void OnPlaybackStateChanged(MediaPlaybackSession sender, object args)
        {
            if (sender.PlaybackState == MediaPlaybackState.Playing && sender.PlaybackRate != _playbackRate)
            {
                sender.PlaybackRate = _playbackRate;
            }

            switch (sender.PlaybackState)
            {
                case MediaPlaybackState.Playing:
                    if (_transport != null) _transport.PlaybackStatus = MediaPlaybackStatus.Playing;
                    break;
                case MediaPlaybackState.Paused:
                    if (_transport != null) _transport.PlaybackStatus = MediaPlaybackStatus.Paused;
                    break;
                case MediaPlaybackState.None:
                    if (_transport != null) _transport.PlaybackStatus = MediaPlaybackStatus.Stopped;
                    DisableDisplayOnOffController();
                    break;
            }

            //else if (sender.PlaybackState == MediaPlaybackState.Paused && sender.Position == sender.NaturalDuration && _playlist.CurrentItem == _playlist.Items.LastOrDefault())
            //{
            //    Clear();
            //}
            //else
            //{
            //    Debugger.Break();
            //}

            PlaybackStateChanged?.Invoke(sender, args);
        }

        private void OnPositionChanged(MediaPlaybackSession sender, object args)
        {
            PositionChanged?.Invoke(sender, args);
        }

        #region Proximity

        private ProximitySensor _sensor;
        private ProximitySensorDisplayOnOffController _displayController;
        private Windows.Devices.Enumeration.DeviceWatcher _watcher;

        /// <summary>
        /// Invoked when the device watcher finds a proximity sensor
        /// </summary>
        /// <param name="sender">The device watcher</param>
        /// <param name="device">Device information for the proximity sensor that was found</param>
        private void OnProximitySensorAdded(Windows.Devices.Enumeration.DeviceWatcher sender, Windows.Devices.Enumeration.DeviceInformation device)
        {
            if (_sensor == null && ProximitySensor.FromId(device.Id) is ProximitySensor foundSensor)
                _sensor = foundSensor;
        }

        private void EnableDisplayOnOffController()
        {
            if (_sensor != null && _displayController == null)
            {
                // Acquires the display on/off controller for this proximity sensor.
                // This tells the system to use the sensor's IsDetected state to
                // turn the screen on or off.  If the display does not support this
                // feature, this code will do nothing.
                _displayController = _sensor.CreateDisplayOnOffController();
            }
        }

        private void DisableDisplayOnOffController()
        {
            if (_displayController != null)
            {
                _displayController.Dispose(); // closes the controller
                _displayController = null;
            }
        }

        #endregion

        private async void UpdateTransport()
        {
            if (_transport == null)
            {
                return;
            }
            var items = _items;
            var item = CurrentPlayback;

            if (items == null || item == null)
            {
                _transport.IsEnabled = false;
                _transport.DisplayUpdater.ClearAll();
                return;
            }

            _transport.IsEnabled = true;
            _transport.IsPlayEnabled = true;
            _transport.IsPauseEnabled = true;
            _transport.IsPreviousEnabled = true;
            _transport.IsNextEnabled = items.Count > 1;

            void SetProperties(string title, string artist)
            {
                _transport.DisplayUpdater.ClearAll();
                _transport.DisplayUpdater.Type = MediaPlaybackType.Music;

                try
                {
                    _transport.DisplayUpdater.MusicProperties.Title = title ?? string.Empty;
                    _transport.DisplayUpdater.MusicProperties.Artist = artist ?? string.Empty;
                }
                catch { }
            }

            if (item.File.Local.IsDownloadingCompleted)
            {
                try
                {
                    var file = await StorageFile.GetFileFromPathAsync(item.File.Local.Path);
                    await _transport.DisplayUpdater.CopyFromFileAsync(MediaPlaybackType.Music, file);
                }
                catch
                {
                    SetProperties(item.Title, item.Artist);
                }
            }
            else
            {
                SetProperties(item.Title, item.Artist);
            }

            _transport.DisplayUpdater.Update();
        }

        public IReadOnlyList<PlaybackItem> Items
        {
            get
            {
                return _items ?? (IReadOnlyList<PlaybackItem>)new PlaybackItem[0];
            }
        }

        private PlaybackItem _currentPlayback;
        public PlaybackItem CurrentPlayback
        {
            get
            {
                return _currentPlayback;
            }
            private set
            {
                _currentItem = value?.Message;
                _currentPlayback = value;
                _aggregator.Publish(new UpdatePlaybackItem(value?.Message));
                RaisePropertyChanged(() => CurrentItem);
                UpdateTransport();
            }
        }
        private Message _currentItem;
        public Message CurrentItem
        {
            get
            {
                return _currentItem;
            }
        }

        public TimeSpan Position
        {
            get
            {
                try
                {
                    return _mediaPlayer?.PlaybackSession?.Position ?? TimeSpan.Zero;
                }
                catch
                {
                    return TimeSpan.Zero;
                }
            }
        }

        public TimeSpan Duration
        {
            get
            {
                try
                {
                    return _mediaPlayer?.PlaybackSession?.NaturalDuration ?? TimeSpan.Zero;
                }
                catch
                {
                    return TimeSpan.Zero;
                }
            }
        }

        public MediaPlaybackState PlaybackState
        {
            get
            {
                try
                {
                    return _mediaPlayer?.PlaybackSession?.PlaybackState ?? MediaPlaybackState.None;
                }
                catch
                {
                    return MediaPlaybackState.None;
                }
            }
        }

        private MediaPlaybackAutoRepeatMode RepeatMode => _settingsService.Playback.RepeatMode;

        public bool? IsRepeatEnabled
        {
            get
            {
                var mode = RepeatMode;
                return mode == MediaPlaybackAutoRepeatMode.Track ? (bool?)null : mode == MediaPlaybackAutoRepeatMode.List;
            }
            set
            {
                var mode = value == true ? MediaPlaybackAutoRepeatMode.List : value == null
                    ? MediaPlaybackAutoRepeatMode.Track : MediaPlaybackAutoRepeatMode.None;
                _settingsService.Playback.RepeatMode = mode;
                if (_transport != null) _transport.AutoRepeatMode = mode;
            }
        }

        private bool _isReversed = false;
        public bool IsReversed
        {
            get { return _isReversed; }
            set { _isReversed = value; }
        }

        private bool _isShuffleEnabled;
        public bool IsShuffleEnabled
        {
            get { return _isShuffleEnabled; }
            set
            {
                _isShuffleEnabled = value;
                if (_transport != null) _transport.ShuffleEnabled = value;
            }
        }

        private double _playbackRate = 1.0;
        public double PlaybackRate
        {
            get
            {
                return _playbackRate;
            }
            set
            {
                _playbackRate = value;
                if (_transport != null) _transport.PlaybackRate = value;

                try
                {
                    if (_mediaPlayer != null) _mediaPlayer.PlaybackSession.PlaybackRate = value;
                }
                catch { }
            }
        }

        public double Volume
        {
            get => _mediaPlayer?.Volume ?? _settingsService.VolumeLevel;
            set
            {
                _settingsService.VolumeLevel = value;
                if (_mediaPlayer != null) _mediaPlayer.Volume = value;
            }
        }

        public void Pause()
        {
            if (_mediaPlayer?.PlaybackSession.CanPause == true)
            {
                _mediaPlayer.Pause();
                DisableDisplayOnOffController();
            }
        }

        public void Play()
        {
            Controls.Messages.Content.VideoNoteContent.StopActiveMobilePlayback();
            _mediaPlayer?.Play();
        }

        public void SetPosition(TimeSpan span)
        {
            if (_mediaPlayer != null) _mediaPlayer.PlaybackSession.Position = span;
            //var index = _playlist.CurrentItemIndex;
            //var playing = _mediaPlayer.PlaybackSession.PlaybackState == MediaPlaybackState.Playing;

            //_mediaPlayer.Pause();
            //_playlist.MoveTo(index);
            //_mediaPlayer.PlaybackSession.Position = span;

            //if (playing)
            //{
            //    _mediaPlayer.Play();
            //}
        }

        public void MoveNext()
        {
            var items = _items;
            if (items == null)
            {
                return;
            }

            var index = items.IndexOf(CurrentPlayback);
            if (index == (_isReversed ? 0 : items.Count - 1))
            {
                SetSource(items, _isReversed ? items.Count - 1 : 0);
            }
            else
            {
                SetSource(items, _isReversed ? index - 1 : index + 1);
            }

            _mediaPlayer.Play();
        }

        public void MovePrevious()
        {
            var items = _items;
            if (items == null)
            {
                return;
            }

            var index = items.IndexOf(CurrentPlayback);
            if (index == (_isReversed ? items.Count - 1 : 0))
            {
                SetSource(items, _isReversed ? 0 : items.Count - 1);
            }
            else
            {
                SetSource(items, _isReversed ? index + 1 : index - 1);
            }

            _mediaPlayer.Play();
        }

        private void SetSource(List<PlaybackItem> items, int index)
        {
            if (index >= 0 && index <= items.Count - 1)
            {
                var previous = CurrentPlayback;
                var next = items[index];
                var source = EnsureSource(next);
                _mediaPlayer.Source = source;
                if (previous != null && !ReferenceEquals(previous, next))
                {
                    DisposeItem(previous);
                }
            }
        }

        public void Clear()
        {
            //Execute.BeginOnUIThread(() => CurrentItem = null);
            CurrentPlayback = null;
            Dispose();
        }

        public void Enqueue(Message message)
        {
            Controls.Messages.Content.VideoNoteContent.StopActiveMobilePlayback();
            if (message == null || !TryInitializePlayer())
            {
                return;
            }

            var previous = _items;
            if (previous != null)
            {
                var alreadyIndex = previous.FindIndex(x => x.Message.Id == message.Id && x.Message.ChatId == message.ChatId);
                if (alreadyIndex >= 0)
                {
                    SetSource(previous, alreadyIndex);
                    _mediaPlayer.Play();

                    return;
                }
            }

            Dispose();

            var item = GetPlaybackItem(message);
            var source = EnsureSource(item);

            var items = _items = new List<PlaybackItem>();
            _items.Add(item);

            _mediaPlayer.Source = source;
            _mediaPlayer.Play();

            if (message.Content is MessageText)
            {
                return;
            }

            var limit = PerformanceManager.LimitedMediaBudget ? 20 : 100;
            var offset = -(limit / 2 - 1);
            var filter = message.Content is MessageAudio ? new SearchMessagesFilterAudio() : (SearchMessagesFilter)new SearchMessagesFilterVoiceAndVideoNote();

            _protoService.Send(new SearchChatMessages(message.ChatId, null, string.Empty, null, message.Id, offset, limit, filter), result =>
            {
                if (ReferenceEquals(items, _items) && result is Messages messages)
                {
                    foreach (var add in message.Content is MessageAudio ? messages.MessagesValue.OrderBy(x => x.Id) : messages.MessagesValue.OrderByDescending(x => x.Id))
                    {
                        if (add.Id > message.Id && message.Content is MessageAudio)
                        {
                            items.Insert(0, GetPlaybackItem(add));
                        }
                        else if (add.Id < message.Id && (message.Content is MessageVoiceNote || message.Content is MessageVideoNote))
                        {
                            items.Insert(0, GetPlaybackItem(add));
                        }
                    }

                    foreach (var add in message.Content is MessageAudio ? messages.MessagesValue.OrderByDescending(x => x.Id) : messages.MessagesValue.OrderBy(x => x.Id))
                    {
                        if (add.Id < message.Id && message.Content is MessageAudio)
                        {
                            items.Add(GetPlaybackItem(add));
                        }
                        else if (add.Id > message.Id && (message.Content is MessageVoiceNote || message.Content is MessageVideoNote))
                        {
                            items.Add(GetPlaybackItem(add));
                        }
                    }

                    UpdateTransport();
                    PlaylistChanged?.Invoke(this, EventArgs.Empty);
                }
            });
        }

        private string GuessMimeTypeByFileEnding(Message message, string originalMetadataMimeType)
        {
            if (message.Content is MessageAudio audio && 
                audio.Audio.FileName.LastIndexOf(".") is int index && index > 0 &&
                audio.Audio.FileName.Substring(index + 1) is string fileExtension)
            {
                string mimeTypeShouldContain;
                switch (fileExtension)
                {
                    case "mp2":
                    case "mp3":
                        mimeTypeShouldContain = "mpeg";
                        break;
                    case "m4a":
                        mimeTypeShouldContain = "mp4";
                        break;
                    default:
                        mimeTypeShouldContain = fileExtension;
                        break;
                }

                if (!originalMetadataMimeType.Contains(mimeTypeShouldContain))
                    return "audio/" + mimeTypeShouldContain;
            }

            return originalMetadataMimeType;
        }

        private MediaSource EnsureSource(PlaybackItem item)
        {
            if (item == null)
            {
                return null;
            }

            if (item.Source != null)
            {
                return item.Source;
            }

            var message = item.Message;
            var file = GetFile(message) ?? item.File;
            item.File = file;

            var isVoice = message.Content is MessageVoiceNote || (message.Content as MessageText)?.WebPage?.VoiceNote != null;
            var mime = GetMimeType(message) ?? string.Empty;
            if (isVoice)
            {
                if (string.IsNullOrWhiteSpace(mime) || mime.StartsWith("audio/ogg", StringComparison.OrdinalIgnoreCase) ||
                    mime == "application/ogg" || mime == "audio/opus" || mime == "application/octet-stream")
                {
                    mime = "audio/ogg";
                }
            }

            var duration = GetDuration(message);
            var token = item.Token;
            MediaSource source = null;

            if (file?.Local?.IsDownloadingCompleted == true && !string.IsNullOrEmpty(file.Local.Path))
            {
                var ext = string.Empty;
                try { ext = System.IO.Path.GetExtension(file.Local.Path) ?? string.Empty; } catch { }
                var canUseLocalUri = !isVoice ||
                    string.Equals(ext, ".ogg", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(ext, ".oga", StringComparison.OrdinalIgnoreCase);
                if (canUseLocalUri)
                {
                    try
                    {
                        source = MediaSource.CreateFromUri(UriEx.GetLocal(file.Local.Path));
                    }
                    catch { }
                }
            }

            if (source == null)
            {
                var stream = new RemoteFileStream(_protoService, file, TimeSpan.FromSeconds(duration));
                source = MediaSource.CreateFromStream(stream, mime);
                _streams[file.Id].Add(stream);
                item.Stream = stream;

                if (ApiInfo.IsPhoneContractPresent && GuessMimeTypeByFileEnding(message, mime) is string mimeGuessed && !mime.Equals(mimeGuessed))
                {
                    var altStream = stream.CloneStream();
                    if (altStream is RemoteFileStream altRemote)
                    {
                        _streams[file.Id].Add(altRemote);
                        item.AltStream = altRemote;
                    }
                    source.CustomProperties["alternativeMimeTypeSource"] = MediaSource.CreateFromStream(altStream, mimeGuessed);
                }
            }

            source.CustomProperties["file"] = file.Id;
            source.CustomProperties["message"] = message.Id;
            source.CustomProperties["chat"] = message.ChatId;
            source.CustomProperties["token"] = token;

            if (isVoice)
            {
                Logs.PushDiagnostics.Write("main.playback.source",
                    $"voice=true;completed={file.Local?.IsDownloadingCompleted == true};mime={mime};stage={(item.Stream == null ? "local_uri" : "remote_stream")}");
            }
            item.Source = source;
            return source;
        }

        private PlaybackItem GetPlaybackItem(Message message)
        {
            var token = $"{message.ChatId}_{message.Id}";
            var file = GetFile(message);
            var item = new PlaybackItem(null)
            {
                File = file,
                Message = message,
                Token = token
            };

            if (message.Content is MessageAudio audio)
            {
                var performer = string.IsNullOrEmpty(audio.Audio.Performer) ? null : audio.Audio.Performer;
                var title = string.IsNullOrEmpty(audio.Audio.Title) ? null : audio.Audio.Title;

                if (performer == null && title == null)
                {
                    item.Title = audio.Audio.FileName;
                    item.Artist = string.Empty;
                }
                else
                {
                    item.Title = string.IsNullOrEmpty(audio.Audio.Title) ? Strings.Resources.AudioUnknownTitle : audio.Audio.Title;
                    item.Artist = string.IsNullOrEmpty(audio.Audio.Performer) ? Strings.Resources.AudioUnknownArtist : audio.Audio.Performer;
                }
            }

            _mapping[token] = item;

            return item;
        }

        private File GetFile(Message message)
        {
            if (message.Content is MessageAudio audio)
            {
                return audio.Audio.AudioValue;
            }
            else if (message.Content is MessageVoiceNote voiceNote)
            {
                return voiceNote.VoiceNote.Voice;
            }
            else if (message.Content is MessageVideoNote videoNote)
            {
                return videoNote.VideoNote.Video;
            }
            else if (message.Content is MessageText text && text.WebPage != null)
            {
                if (text.WebPage.Audio != null)
                {
                    return text.WebPage.Audio.AudioValue;
                }
                else if (text.WebPage.VoiceNote != null)
                {
                    return text.WebPage.VoiceNote.Voice;
                }
                else if (text.WebPage.VideoNote != null)
                {
                    return text.WebPage.VideoNote.Video;
                }
            }

            return null;
        }

        private string GetMimeType(Message message)
        {
            if (message.Content is MessageAudio audio)
            {
                return audio.Audio.MimeType;
            }
            else if (message.Content is MessageVoiceNote voiceNote)
            {
                return voiceNote.VoiceNote.MimeType;
            }
            else if (message.Content is MessageVideoNote videoNote)
            {
                return "video/mp4";
            }
            else if (message.Content is MessageText text && text.WebPage != null)
            {
                if (text.WebPage.Audio != null)
                {
                    return text.WebPage.Audio.MimeType;
                }
                else if (text.WebPage.VoiceNote != null)
                {
                    return text.WebPage.VoiceNote.MimeType;
                }
                else if (text.WebPage.VideoNote != null)
                {
                    return "video/mp4";
                }
            }

            return null;
        }

        private int GetDuration(Message message)
        {
            if (message.Content is MessageAudio audio)
            {
                return audio.Audio.Duration;
            }
            else if (message.Content is MessageVoiceNote voiceNote)
            {
                return voiceNote.VoiceNote.Duration;
            }
            else if (message.Content is MessageVideoNote videoNote)
            {
                return videoNote.VideoNote.Duration;
            }
            else if (message.Content is MessageText text && text.WebPage != null)
            {
                if (text.WebPage.Audio != null)
                {
                    return text.WebPage.Audio.Duration;
                }
                else if (text.WebPage.VoiceNote != null)
                {
                    return text.WebPage.VoiceNote.Duration;
                }
                else if (text.WebPage.VideoNote != null)
                {
                    return text.WebPage.VideoNote.Duration;
                }
            }

            return 0;
        }

        public void Handle(UpdateFile update)
        {
            if (_streams.TryGetValue(update.File.Id, out List<RemoteFileStream> streams))
            {
                foreach (var stream in streams)
                {
                    stream.UpdateFile(update.File);
                }
            }
        }

        private void DisposeItem(PlaybackItem item)
        {
            if (item == null)
            {
                return;
            }

            var source = item.Source;
            item.Source = null;
            if (source != null)
            {
                if (source.CustomProperties.TryGet("alternativeMimeTypeSource", out MediaSource alt) && alt != null)
                {
                    source.CustomProperties.Remove("alternativeMimeTypeSource");
                    try { alt.Dispose(); } catch { }
                }

                try { source.Dispose(); } catch { }
            }

            var stream = item.Stream;
            item.Stream = null;
            if (stream != null)
            {
                if (item.File != null && _streams.TryGetValue(item.File.Id, out var list))
                {
                    list.Remove(stream);
                }
                try { stream.Dispose(); } catch { }
            }

            var altStream = item.AltStream;
            item.AltStream = null;
            if (altStream != null)
            {
                if (item.File != null && _streams.TryGetValue(item.File.Id, out var list))
                {
                    list.Remove(altStream);
                }
                try { altStream.Dispose(); } catch { }
            }
        }

        private void Dispose()
        {
            if (_mediaPlayer != null)
            {
                _mediaPlayer.Source = null;
                _mediaPlayer.CommandManager.IsEnabled = false;
            }

            if (_queue != null)
            {
                _queue.Clear();
                _queue = null;
            }

            if (_items != null)
            {
                foreach (var item in _items)
                {
                    DisposeItem(item);
                }
                _items = null;
            }

            foreach (var list in _streams.Values)
            {
                foreach (var stream in list)
                {
                    try { stream.Dispose(); } catch { }
                }
            }

            _streams.Clear();
            _mapping.Clear();
        }

        public bool IsSupportedPlaybackRateRange(double min, double max)
        {
            if (_mediaPlayer != null)
            {
                return _mediaPlayer.PlaybackSession.IsSupportedPlaybackRateRange(min, max);
            }

            return false;
        }
    }

    public class PlaybackItem
    {
        public MediaSource Source { get; set; }
        public RemoteFileStream Stream { get; set; }
        public RemoteFileStream AltStream { get; set; }
        public string Token { get; set; }

        public Message Message { get; set; }

        public File File { get; set; }

        public string Title { get; set; }
        public string Artist { get; set; }

        public PlaybackItem(MediaSource source)
        {
            Source = source;
        }

        public bool UpdateFile(File file)
        {
            return Message.UpdateFile(file);
        }
    }
}
