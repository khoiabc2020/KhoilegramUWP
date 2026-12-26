using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Telegram.Td;
using Telegram.Td.Api;
using Khoilegram.Common;
using Khoilegram.Controls;
using Khoilegram.Converters;
using Khoilegram.Entities;
using Khoilegram.Services;
using Khoilegram.Services.Factories;
using Khoilegram.Views.Popups;
using Windows.ApplicationModel.Contacts;
using Windows.ApplicationModel.DataTransfer;
using Windows.Graphics.Imaging;
using Windows.Media.Capture;
using Windows.Media.Effects;
using Windows.Media.MediaProperties;
using Windows.Storage;
using Windows.Storage.Pickers;
using Windows.UI.Text;
using Windows.UI.Xaml;
using Windows.UI.Xaml.Controls;

namespace Khoilegram.ViewModels
{
    public partial class DialogViewModel
    {
        #region Stickers

        public RelayCommand<Sticker> StickerSendCommand { get; }
        public void StickerSendExecute(Sticker sticker)
        {
            StickerSendExecute(sticker, null, null);
        }

        public async void StickerSendExecute(Sticker sticker, bool? schedule, bool? silent, string emoji = null)
        {
            Delegate?.HideStickers();

            var chat = _chat;
            if (chat == null)
            {
                return;
            }

            var restricted = await VerifyRightsAsync(chat, x => x.CanSendOtherMessages, Strings.Resources.GlobalAttachStickersRestricted, Strings.Resources.AttachStickersRestrictedForever, Strings.Resources.AttachStickersRestricted);
            if (restricted)
            {
                return;
            }

            var options = await PickMessageSendOptionsAsync(schedule, silent);
            if (options == null)
            {
                return;
            }

            var reply = GetReply(true);
            var input =
#if MODERN_TDLIB
                new InputMessageSticker(new InputSticker(new InputFileId(sticker.StickerValue.Id), sticker.Thumbnail?.ToInput(), sticker.Width, sticker.Height), emoji ?? string.Empty);
#else
                new InputMessageSticker(new InputFileId(sticker.StickerValue.Id), sticker.Thumbnail?.ToInput(), sticker.Width, sticker.Height, emoji ?? string.Empty);
#endif

            await SendMessageAsync(chat, reply, input, options);
        }

        public RelayCommand<Sticker> StickerViewCommand { get; }
        private void StickerViewExecute(Sticker sticker)
        {
            Delegate?.HideStickers();

            OpenSticker(sticker);
        }

        public RelayCommand<Sticker> StickerFaveCommand { get; }
        private void StickerFaveExecute(Sticker sticker)
        {
            ProtoService.Send(new AddFavoriteSticker(new InputFileId(sticker.StickerValue.Id)));
        }

        public RelayCommand<Sticker> StickerUnfaveCommand { get; }
        private void StickerUnfaveExecute(Sticker sticker)
        {
            ProtoService.Send(new RemoveFavoriteSticker(new InputFileId(sticker.StickerValue.Id)));
        }

        #endregion

        #region Animations

        public RelayCommand<Animation> AnimationSendCommand { get; }
        public void AnimationSendExecute(Animation animation)
        {
            AnimationSendExecute(animation, null, null);
        }

        public async void AnimationSendExecute(Animation animation, bool? schedule, bool? silent)
        {
            Delegate?.HideStickers();

            var chat = _chat;
            if (chat == null)
            {
                return;
            }

            var restricted = await VerifyRightsAsync(chat, x => x.CanSendOtherMessages, Strings.Resources.GlobalAttachGifRestricted, Strings.Resources.AttachGifRestrictedForever, Strings.Resources.AttachGifRestricted);
            if (restricted)
            {
                return;
            }

            var options = await PickMessageSendOptionsAsync(schedule, silent);
            if (options == null)
            {
                return;
            }

            var reply = GetReply(true);
            var input = ModernTdlibCompatibility.CreateInputMessageAnimation(new InputFileId(animation.AnimationValue.Id), animation.Thumbnail?.ToInput(), animation.Duration, animation.Width, animation.Height, null);

            await SendMessageAsync(chat, reply, input, options);
        }

        public RelayCommand<Animation> AnimationDeleteCommand { get; }
        private void AnimationDeleteExecute(Animation animation)
        {
            ProtoService.Send(new RemoveSavedAnimation(new InputFileId(animation.AnimationValue.Id)));
        }

        public RelayCommand<Animation> AnimationSaveCommand { get; }
        private void AnimationSaveExecute(Animation animation)
        {
            ProtoService.Send(new AddSavedAnimation(new InputFileId(animation.AnimationValue.Id)));
        }

        #endregion

        public async Task<bool> VerifyRightsAsync(Chat chat, Func<ChatPermissions, bool> permission, string global, string forever, string temporary)
        {
            if (chat.Type is ChatTypeSupergroup super)
            {
                var supergroup = ProtoService.GetSupergroup(super.SupergroupId);
                if (supergroup == null)
                {
                    return false;
                }

                if (supergroup.Status is ChatMemberStatusRestricted restricted && !permission(restricted.Permissions))
                {
                    if (restricted.IsForever())
                    {
                        await MessagePopup.ShowAsync(forever, Strings.Resources.AppName, Strings.Resources.OK);
                    }
                    else
                    {
                        await MessagePopup.ShowAsync(string.Format(temporary, BindConvert.Current.BannedUntil(restricted.RestrictedUntilDate)), Strings.Resources.AppName, Strings.Resources.OK);
                    }

                    return true;
                }
                else if (supergroup.Status is ChatMemberStatusMember)
                {
                    if (!permission(chat.Permissions))
                    {
                        await MessagePopup.ShowAsync(global, Strings.Resources.AppName, Strings.Resources.OK);
                        return true;
                    }
                }
            }
            else
            {
                if (!permission(chat.Permissions))
                {
                    await MessagePopup.ShowAsync(global, Strings.Resources.AppName, Strings.Resources.OK);
                    return true;
                }
            }

            return false;
        }

        public bool VerifyRights(Chat chat, Func<ChatPermissions, bool> permission, string global, string forever, string temporary, out string label)
        {
            return VerifyRights(CacheService, chat, permission, global, forever, temporary, out label);
        }

        public static bool VerifyRights(ICacheService cacheService, Chat chat, Func<ChatPermissions, bool> permission, string global, string forever, string temporary, out string label)
        {
            if (cacheService.TryGetSupergroup(chat, out var supergroup))
            {
                if (supergroup.Status is ChatMemberStatusRestricted restricted && !permission(restricted.Permissions))
                {
                    if (restricted.IsForever())
                    {
                        label = forever;
                    }
                    else
                    {
                        label = string.Format(temporary, BindConvert.Current.BannedUntil(restricted.RestrictedUntilDate));
                    }

                    return true;
                }
                else if (supergroup.Status is ChatMemberStatusCreator || supergroup.Status is ChatMemberStatusAdministrator)
                {
                    label = null;
                    return false;
                }
            }

            if (!permission(chat.Permissions))
            {
                if (chat.Type is ChatTypeSupergroup super && super.IsChannel)
                {
                    label = Strings.Resources.ChannelCantSendMessage;
                    return true;
                }

                label = global;
                return true;
            }

            label = null;
            return false;
        }

        public RelayCommand SendDocumentCommand { get; }
        private async void SendDocumentExecute()
        {
            var header = _composerHeader;
            if (header?.EditingMessage == null)
            {
                try
                {
                    var picker = new FileOpenPicker();
                    picker.ViewMode = PickerViewMode.Thumbnail;
                    picker.SuggestedStartLocation = PickerLocationId.DocumentsLibrary;
                    picker.FileTypeFilter.Add("*");

                    var files = await picker.PickMultipleFilesAsync();
                    if (files != null && files.Count > 0)
                    {
                        SendFileExecute(files, media: false);
                    }
                }
                catch (Exception ex)
                {
                    Logs.PushDiagnostics.WriteException("media.pick_files", ex);
                }
            }
            else
            {
                EditDocumentExecute();
            }
        }

        public async void SendFileExecute(IReadOnlyList<StorageFile> files, FormattedText caption = null, bool media = true)
        {
            var chat = _chat;
            var threadId = _threadId;
            if (chat == null)
            {
                return;
            }

            try
            {
                var items = await StorageMedia.CreateAsync(files);
                if (IsAttachmentDestination(chat, threadId))
                {
                    await SendStorage(items, media, caption);
                }
            }
            catch (Exception error)
            {
                Logs.PushDiagnostics.WriteException("attach.file.failed", error);
                if (IsAttachmentDestination(chat, threadId))
                {
                    await MessagePopup.ShowAsync(Strings.Resources.ErrorOccurred, Strings.Resources.AppName, Strings.Resources.OK);
                }
            }
        }

        private bool IsAttachmentDestination(Chat chat, long threadId)
        {
            return chat != null && _chat?.Id == chat.Id && _threadId == threadId;
        }

        private async Task<bool> SendStorageMediaAsync(Chat chat, long threadId, StorageMedia item, FormattedText caption, bool asFile, MessageSendOptions options)
        {
            var input = await PrepareGalleryInputAsync(item, caption, asFile);
            if (input == null || !IsAttachmentDestination(chat, threadId))
            {
                return false;
            }

            var reply = GetReply(false);
            var response = await SendMessageAsync(chat, reply, input, options, _composerHeader);
            if (response is Message)
            {
                ClearAttachmentReply(chat, threadId, reply);
                return true;
            }
            return false;
        }

        private void ClearAttachmentReply(Chat chat, long threadId, long reply)
        {
            if (reply != 0 && IsAttachmentDestination(chat, threadId) && reply == GetReply(false))
            {
                GetReply(true);
            }
        }

        public async Task SendVideoAsync(Chat chat, StorageFile file, FormattedText caption, bool animated, bool asFile, int ttl = 0, MediaEncodingProfile profile = null, VideoTransformEffectDefinition transform = null, MessageSendOptions options = null)
        {
            var factory = await _messageFactory.CreateVideoAsync(file, animated, asFile, ttl, profile, transform);
            if (factory != null)
            {
                var reply = GetReply(true);
                var input = factory.Delegate(factory.InputFile, caption);

                await SendMessageAsync(chat, reply, input, options);
            }
        }

        public async Task SendVideoNoteAsync(Chat chat, StorageFile file, MediaEncodingProfile profile = null, VideoTransformEffectDefinition transform = null)
        {
            var options = await PickMessageSendOptionsAsync();
            if (options == null)
            {
                return;
            }

            var factory = await _messageFactory.CreateVideoNoteAsync(file, profile, transform);
            if (factory != null)
            {
                var reply = GetReply(true);
                var input = factory.Delegate(factory.InputFile, null);

                await SendMessageAsync(chat, reply, input, options);
            }
        }

        public async Task SendVoiceNoteAsync(Chat chat, StorageFile file, int duration, FormattedText caption)
        {
            var options = await PickMessageSendOptionsAsync();
            if (options == null)
            {
                return;
            }

            var reply = GetReply(true);
            var input = ModernTdlibCompatibility.CreateInputMessageVoiceNote(await file.ToGeneratedAsync(), duration, caption);

            await SendMessageAsync(chat, reply, input, options);
        }

        public RelayCommand SendCameraCommand { get; }
        private async void SendCameraExecute()
        {
            var capture = new CameraCaptureUI();
            capture.PhotoSettings.AllowCropping = false;
            capture.PhotoSettings.Format = CameraCaptureUIPhotoFormat.Jpeg;
            capture.PhotoSettings.MaxResolution = CameraCaptureUIMaxPhotoResolution.HighestAvailable;
            capture.VideoSettings.Format = CameraCaptureUIVideoFormat.Mp4;
            capture.VideoSettings.MaxResolution = CameraCaptureUIMaxVideoResolution.HighestAvailable;

            var file = await capture.CaptureFileAsync(CameraCaptureUIMode.PhotoOrVideo);
            if (file != null)
            {
                SendFileExecute(new[] { file });
            }
        }

        public RelayCommand SendMediaCommand { get; }
        private async void SendMediaExecute()
        {
            if (_composerHeader?.EditingMessage == null)
            {
                try
                {
                    var picker = new FileOpenPicker();
                    picker.ViewMode = PickerViewMode.Thumbnail;
                    picker.SuggestedStartLocation = PickerLocationId.PicturesLibrary;
                    picker.FileTypeFilter.AddRange(Constants.MediaTypes);

                    Logs.PushDiagnostics.Write("attach.picker", "step=open;kind=media");
                    var files = await picker.PickMultipleFilesAsync();
                    Logs.PushDiagnostics.Write("attach.picker", $"step=result;kind=media;count={files?.Count ?? 0}");
                    if (files != null && files.Count > 0)
                    {
                        SendFileExecute(files);
                    }
                }
                catch (Exception ex)
                {
                    Logs.PushDiagnostics.WriteException("attach.picker.failed", ex, "kind=media");
                }
            } else
            {
                EditMediaExecute();
            }
        }

        public RelayCommand<IList<StorageMedia>> SendStorageMediaCommand { get; }
        private async void SendStorageMediaExecute(IList<StorageMedia> items)
        {
            if (_composerHeader?.EditingMessage != null && items.Count == 1)
                await EditMediaAsync(items[0]);
            else
            await SendStorage(items, true);
        }

        public RelayCommand<IList<StorageMedia>> SendStorageFileCommand { get; }
        private async void SendStorageFileExecute(IList<StorageMedia> items)
        {
            await SendStorage(items, false);
        }

        internal Task<bool> ReviewGallerySelectionAsync(IList<StorageMedia> items, FormattedText caption)
        {
            return SendStorage(items, false, caption);
        }

        private async Task<bool> SendStorage(IList<StorageMedia> items, bool media, FormattedText captionOverride = null)
        {
            var chat = _chat;
            var threadId = _threadId;
            if (items.IsEmpty() || chat == null)
            {
                return false;
            }

            var draftText = captionOverride == null ? GetText(TextGetOptions.None) : null;
            var caption = captionOverride ?? GetFormattedText();
            var self = CacheService.IsSavedMessages(chat);
            var dialog = new SendFilesPopup(items, media, chat.Type is ChatTypePrivate && !self, _type == DialogType.History, self);
            dialog.ViewModel = this;
            dialog.Caption = caption;
            dialog.Closing += SendFilesPopup_Closing;

            var confirm = await dialog.OpenAsync();
            if (confirm != ContentDialogResult.Primary || !IsAttachmentDestination(chat, threadId))
            {
                return false;
            }

            var options = await PickMessageSendOptionsAsync(dialog.Schedule, dialog.Silent);
            if (options == null || !IsAttachmentDestination(chat, threadId))
            {
                return false;
            }

            var accepted = false;
            if (dialog.IsAlbum && dialog.IsAlbumAvailable)
            {
                accepted = await SendGroupedAsync(chat, threadId, dialog.Items, dialog.Caption, options);
            }
            else
            {
                for (int index = 0; index < dialog.Items.Count; index++)
                {
                    if (!IsAttachmentDestination(chat, threadId))
                    {
                        break;
                    }
                    var item = dialog.Items[index];
                    var itemCaption = index == 0 ? dialog.Caption : item.Caption;
                    accepted |= await SendStorageMediaAsync(chat, threadId, item, itemCaption, dialog.IsFilesSelected, options);
                }
            }

            if (accepted && IsAttachmentDestination(chat, threadId))
            {
                if (!string.IsNullOrWhiteSpace(caption?.Text) && draftText == GetText(TextGetOptions.None))
                {
                    GetFormattedText(true);
                }
                Collections.MediaLibraryCollection.ResetForCurrentView();
            }
            return accepted;
        }

        internal async Task<bool> SendGallerySelectionAsync(IList<StorageMedia> items, FormattedText caption)
        {
            var chat = _chat;
            var threadId = _threadId;
            if (chat == null || items.Count == 0 || items.Count > 10 || ComposerHeader?.EditingMessage != null)
            {
                return false;
            }

            var options = await PickMessageSendOptionsAsync();
            if (options == null)
            {
                return false;
            }

            var operations = new List<InputMessageContent>(items.Count);
            foreach (var item in items)
            {
                var input = await PrepareGalleryInputAsync(item, operations.Count == 0 ? caption : null);
                if (input == null || _chat?.Id != chat.Id || _threadId != threadId || ComposerHeader?.EditingMessage != null)
                {
                    return false;
                }
                operations.Add(input);
            }

            var reply = GetReply(false);
            var request = operations.Count == 1
                ? ModernTdlibCompatibility.CreateSendMessage(chat.Id, threadId, reply, options, operations[0])
                : ModernTdlibCompatibility.CreateSendMessageAlbum(chat.Id, threadId, reply, options, operations);
            var result = await ProtoService.SendAsync(request);
            if (!(result is Message) && !(result is Messages))
            {
                return false;
            }
            if (reply != 0 && _chat?.Id == chat.Id && _threadId == threadId && GetReply(false) == reply)
            {
                GetReply(true);
            }
            return true;
        }

        public RelayCommand SendContactCommand { get; }
        private async void SendContactExecute()
        {
            var chat = _chat;
            if (chat == null)
            {
                return;
            }

            var picker = new ContactPicker();
            //picker.SelectionMode = ContactSelectionMode.Fields;
            //picker.DesiredFieldsWithContactFieldType.Add(ContactFieldType.Address);
            //picker.DesiredFieldsWithContactFieldType.Add(ContactFieldType.ConnectedServiceAccount);
            //picker.DesiredFieldsWithContactFieldType.Add(ContactFieldType.Email);
            //picker.DesiredFieldsWithContactFieldType.Add(ContactFieldType.ImportantDate);
            //picker.DesiredFieldsWithContactFieldType.Add(ContactFieldType.JobInfo);
            //picker.DesiredFieldsWithContactFieldType.Add(ContactFieldType.Notes);
            //picker.DesiredFieldsWithContactFieldType.Add(ContactFieldType.PhoneNumber);
            //picker.DesiredFieldsWithContactFieldType.Add(ContactFieldType.SignificantOther);
            //picker.DesiredFieldsWithContactFieldType.Add(ContactFieldType.Website);
            
            try
            {
            var picked = await picker.PickContactAsync();
            if (picked != null)
            {
                Telegram.Td.Api.Contact contact = null;
                string vcard = string.Empty;

                var annotationStore = await ContactManager.RequestAnnotationStoreAsync(ContactAnnotationStoreAccessType.AppAnnotationsReadWrite);
                var store = await ContactManager.RequestStoreAsync(ContactStoreAccessType.AppContactsReadWrite);
                if (store != null && annotationStore != null)
                {
                    var full = await store.GetContactAsync(picked.Id);
                    if (full != null)
                    {
                        var annotations = await annotationStore.FindAnnotationsForContactAsync(full);

                        //var vcardStream = await ContactManager.ConvertContactToVCardAsync(full, 2000);
                        //using (var stream = await vcardStream.OpenReadAsync())
                        //{
                        //    using (var dataReader = new DataReader(stream.GetInputStreamAt(0)))
                        //    {
                        //        await dataReader.LoadAsync((uint)stream.Size);
                        //        vcard = dataReader.ReadString(dataReader.UnconsumedBufferLength);
                        //    }
                        //}

                        var first = annotations.FirstOrDefault();
                        if (first != null)
                        {
                            var remote = first.RemoteId;
                            if (long.TryParse(remote.Substring(1), out long userId))
                            {
                                var user = ProtoService.GetUser(userId);
                                if (user != null)
                                {
                                    contact = new Telegram.Td.Api.Contact(user.PhoneNumber, user.FirstName, user.LastName, vcard, user.Id);
                                }
                            }
                        }

                        //contact = full;

                        if (contact == null)
                        {
                            var phone = full.Phones.FirstOrDefault();
                            if (phone == null)
                            {
                                return;
                            }

                            contact = new Telegram.Td.Api.Contact(phone.Number, picked.FirstName, picked.LastName, vcard, 0);
                        }
                    }
                }

                if (contact == null)
                {
                    return;
                }

                var options = await PickMessageSendOptionsAsync();
                if (options == null)
                {
                    return;
                }

                    await SendContactAsync(chat, contact, options);
                }
            }
            catch (Exception ex)
            {
                Logs.PushDiagnostics.WriteException("media.send_contact", ex);
            }
        }

        public async Task<BaseObject> SendContactAsync(Chat chat, Telegram.Td.Api.Contact contact, MessageSendOptions options)
        {
            var reply = GetReply(true);
            var input = new InputMessageContact(contact);

            return await SendMessageAsync(chat, reply, input, options);
        }

        //private async Task<BaseObject> SendMessageAsync(long replyToMessageId, InputMessageContent inputMessageContent)
        //{
        //    var options = new MessageSendOptions(false, false, null);
        //    if (_isSchedule)
        //    {
        //        var dialog = new SupergroupEditRestrictedUntilView(DateTime.Now.ToTimestamp());
        //        var confirm = await dialog.ShowQueuedAsync();
        //        if (confirm != ContentDialogResult.Primary)
        //        {
        //            return null;
        //        }

        //        options.SchedulingState = new MessageSchedulingStateSendAtDate(dialog.Value.ToTimestamp());
        //    }

        //    return await SendMessageAsync(replyToMessageId, inputMessageContent, options);
        //}

        public async Task<MessageSendOptions> PickMessageSendOptionsAsync(bool? schedule = null, bool? silent = null)
        {
            var chat = _chat;
            if (chat == null)
            {
                return null;
            }

            if (schedule == true || (_type == DialogType.ScheduledMessages && schedule == null))
            {
                var user = CacheService.GetUser(chat);

                var dialog = new ScheduleMessagePopup(user, DateTime.Now.ToTimestamp(), CacheService.IsSavedMessages(chat));
                var confirm = await dialog.ShowQueuedAsync();

                if (confirm != ContentDialogResult.Primary)
                {
                    return null;
                }

                if (dialog.IsUntilOnline)
                {
                    return ModernTdlibCompatibility.CreateMessageSendOptions(false, false, new MessageSchedulingStateSendWhenOnline());
                }
                else
                {
                    return ModernTdlibCompatibility.CreateMessageSendOptions(false, false, ModernTdlibCompatibility.CreateMessageSchedulingStateSendAtDate(dialog.Value.ToTimestamp()));
                }
            }
            else
            {
                return ModernTdlibCompatibility.CreateMessageSendOptions(silent ?? false, false, null);
            }
        }

        private async Task<BaseObject> SendMessageAsync(Chat chat, long replyToMessageId, InputMessageContent inputMessageContent, MessageSendOptions options, MessageComposerHeader replyHeader = null)
        {
            if (options == null)
            {
                options = ModernTdlibCompatibility.CreateMessageSendOptions(false, false, null);
            }

            var request = ModernTdlibCompatibility.CreateSendMessage(chat.Id, _threadId, replyToMessageId, options, inputMessageContent);
#if MODERN_TDLIB
            if (replyToMessageId != 0 && replyHeader?.ReplyQuote != null && request is SendMessage send)
            {
                send.ReplyTo = new InputMessageReplyToMessage
                {
                    MessageId = replyToMessageId,
                    Quote = new InputTextQuote { Text = replyHeader.ReplyQuote, Position = replyHeader.QuotePosition },
                    PollOptionId = string.Empty
                };
            }
#endif
            var response = await ProtoService.SendAsync(request);
            if (response is Error error)
            {
                if (error.TypeEquals(ErrorType.PEER_FLOOD))
                {

                }
                else if (error.TypeEquals(ErrorType.USER_BANNED_IN_CHANNEL))
                {

                }
                else if (error.TypeEquals(ErrorType.SCHEDULE_TOO_MUCH))
                {
                    await MessagePopup.ShowAsync(Strings.Resources.MessageScheduledLimitReached, Strings.Resources.AppName, Strings.Resources.OK);
                }
            }

            return response;
        }

        private async Task<BaseObject> EditMessageAsync(MessageViewModel message, InputFile inputFile, FileType type, Func<InputFile, InputMessageContent> inputMessageContent)
        {
            var response = await ProtoService.SendAsync(ModernTdlibCompatibility.CreateUploadFile(inputFile, type, 32));
            if (response is Telegram.Td.Api.File file)
            {
                ComposerHeader = new MessageComposerHeader { EditingMessage = message, EditingMessageMedia = null, EditingMessageFileId = file.Id };
            }

            return response;
        }

        public RelayCommand SendLocationCommand { get; }
        private async void SendLocationExecute()
        {
            var chat = _chat;
            if (chat == null)
            {
                return;
            }

            var dialog = new SendLocationPopup();
            //page.LiveLocation = !_liveLocationService.IsTracking(Peer.ToPeer());

            var confirm = await dialog.OpenAsync();
            if (confirm == ContentDialogResult.Primary)
            {
                var options = await PickMessageSendOptionsAsync();
                if (options == null)
                {
                    return;
                }

                var reply = GetReply(true);
                var input = dialog.Media;

                await SendMessageAsync(chat, reply, input, options);

                //if (page.Media is TLMessageMediaVenue venue)
                //{
                //    await SendGeoAsync(venue);
                //}
                //else if (page.Media is TLMessageMediaGeoLive geoLive)
                //{
                //    if (geoLive.Geo == null || geoLive.Period == 0 || _liveLocationService.IsTracking(Peer.ToPeer()))
                //    {
                //        _liveLocationService.StopTracking(Peer.ToPeer());
                //    }
                //    else
                //    {
                //        await SendGeoAsync(geoLive);
                //    }
                //}
                //else if (page.Media is TLMessageMediaGeo geo && geo.Geo is TLGeoPoint geoPoint)
                //{
                //    await SendGeoAsync(geoPoint.Lat, geoPoint.Long);
                //}
            }

            //NavigationService.Navigate(typeof(DialogSendLocationPage));
        }

        public RelayCommand SendPollCommand { get; }
#if MODERN_TDLIB
        public bool CanComposeChecklist()
        {
            var chat = _chat;
            if (chat == null || chat.Type is ChatTypeSecret || ComposerHeader?.EditingMessage != null ||
                !ModernTdlibCompatibility.GetUserIsPremium(ProtoService.GetUser(ProtoService.Options.MyId))) return false;
            if (chat.Type is ChatTypeSupergroup group &&
                (group.IsChannel || ProtoService.GetSupergroup(group.SupergroupId)?.IsDirectMessagesGroup != false)) return false;
            return !VerifyRights(chat, p => p.GetCanSendMessages(), Strings.Resources.GlobalAttachMediaRestricted,
                Strings.Resources.AttachMediaRestrictedForever, Strings.Resources.AttachMediaRestricted, out string reason);
        }

        public async Task ComposeChecklistAsync()
        {
            if (!CanComposeChecklist()) return;
            var chat = _chat;
            var thread = _threadId;
            string Label(string key) => LocaleService.Current.GetString("Additional." + key);
            int Limit(string key, int fallback) => ProtoService.Options.TryGetValue<long>(key, out var n) &&
                n > 0 && n <= int.MaxValue ? (int)n : fallback;
            var maxTasks = Limit("checklist_task_count_max", 30);
            var maxLength = Limit("checklist_task_text_length_max", 100);
            var title = new TextBox { PlaceholderText = Label("ChecklistTitleHint"), MaxLength = Limit("checklist_title_length_max", 255) };
            var lines = new TextBox { AcceptsReturn = true, TextWrapping = TextWrapping.Wrap, MinHeight = 96,
                MaxHeight = 200, PlaceholderText = Label("ChecklistLines") };
            var add = new CheckBox { Content = Label("ChecklistAllowAdd") };
            var done = new CheckBox { Content = Label("ChecklistAllowDone") };
            var count = new TextBlock();
            var panel = new StackPanel { Children = { title, lines, count, add, done } };
            var popup = new ContentPopup { Title = Label("NewChecklist"), Content = new ScrollViewer { Content = panel },
                PrimaryButtonText = Strings.Resources.Send, SecondaryButtonText = Strings.Resources.Cancel,
                IsPrimaryButtonEnabled = false, FocusPrimaryButton = false };
            string[] tasks = Array.Empty<string>();
            void Validate(object sender, TextChangedEventArgs args)
            {
                tasks = lines.Text.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries)
                    .Select(t => t.Trim()).Where(t => t.Length > 0).ToArray();
                int longest = tasks.Length == 0 ? 0 : tasks.Max(t => t.Length);
                count.Text = $"{tasks.Length}/{maxTasks}  \U000000b7  {longest}/{maxLength}";
                popup.IsPrimaryButtonEnabled = !string.IsNullOrWhiteSpace(title.Text) &&
                    tasks.Length > 0 && tasks.Length <= maxTasks && longest <= maxLength;
            }
            title.TextChanged += Validate;
            lines.TextChanged += Validate;
            if (await popup.ShowQueuedAsync() != ContentDialogResult.Primary || !IsAttachmentDestination(chat, thread)) return;
            var options = await PickMessageSendOptionsAsync();
            if (options == null || !IsAttachmentDestination(chat, thread) || !CanComposeChecklist()) return;
            FormattedText Plain(string value) => new FormattedText(value, Array.Empty<TextEntity>());
            var list = new InputChecklist(Plain(title.Text.Trim()), tasks.Select((t, index) =>
                new InputChecklistTask(index + 1, Plain(t))).ToArray(), add.IsChecked == true, done.IsChecked == true);
            var reply = GetReply(false);
            if (await SendMessageAsync(chat, reply, new InputMessageChecklist(list), options, _composerHeader) is Message)
                ClearAttachmentReply(chat, thread, reply);
        }
#endif

        private async void SendPollExecute()
        {
            await SendPollAsync(false, false, _chat?.Type is ChatTypeSupergroup super && super.IsChannel);
        }

        private async Task SendPollAsync(bool forceQuiz, bool forceRegular, bool forceAnonymous)
        {
            var chat = _chat;
            if (chat == null)
            {
                return;
            }

            var dialog = new CreatePollPopup(forceQuiz, forceRegular, forceAnonymous);

            var confirm = await dialog.ShowQueuedAsync();
            if (confirm != ContentDialogResult.Primary)
            {
                return;
            }

            var options = await PickMessageSendOptionsAsync();
            if (options == null)
            {
                return;
            }

            var reply = GetReply(true);
            var input = ModernTdlibCompatibility.CreateInputMessagePoll(dialog.Question, dialog.Options, dialog.IsAnonymous, dialog.Type, dialog.AllowsMultipleAnswers);

            await SendMessageAsync(chat, reply, input, options);
        }

        //public Task<bool> SendGeoAsync(TLMessageMediaGeoLive media)
        //{
        //    var tsc = new TaskCompletionSource<bool>();
        //    var date = TLUtils.DateToUniversalTimeTLInt(DateTime.Now);

        //    //var message = TLUtils.GetMessage(SettingsHelper.UserId, Peer.ToPeer(), true, true, date, string.Empty, media, 0L, null);

        //    //var previousMessage = InsertSendingMessage(message);
        //    //CacheService.SyncSendingMessage(message, previousMessage, async (m) =>
        //    //{
        //    //    var inputMedia = media.ToInputMedia();

        //    //    var result = await LegacyService.SendMediaAsync(Peer, inputMedia, message);
        //    //    if (result.IsSucceeded)
        //    //    {
        //    //        tsc.SetResult(true);
        //    //        await _liveLocationService.TrackAsync(message);
        //    //    }
        //    //    else
        //    //    {
        //    //        tsc.SetResult(false);
        //    //    }
        //    //});

        //    return tsc.Task;
        //}

        private async Task<bool> SendGroupedAsync(Chat chat, long threadId, ICollection<StorageMedia> items, FormattedText caption, MessageSendOptions options)
        {
            var operations = new List<InputMessageContent>(items.Count);
            foreach (var item in items)
            {
                var input = await PrepareGalleryInputAsync(item, operations.Count == 0 ? caption : item.Caption);
                if (input == null || !IsAttachmentDestination(chat, threadId))
                {
                    return false;
                }
                operations.Add(input);
            }

            var reply = GetReply(false);
            var result = await ProtoService.SendAsync(ModernTdlibCompatibility.CreateSendMessageAlbum(chat.Id, threadId, reply, options, operations));
            if (result is Messages)
            {
                ClearAttachmentReply(chat, threadId, reply);
                return true;
            }
            return false;
        }

        private async Task<InputMessageContent> PrepareGalleryInputAsync(StorageMedia item, FormattedText caption, bool asFile = false)
        {
            if (item is StorageDocument document)
            {
                var factory = await _messageFactory.CreateDocumentAsync(document.File, true);
                return factory?.Delegate(factory.InputFile, caption);
            }
            if (item is StoragePhoto photo)
            {
                var factory = await _messageFactory.CreatePhotoAsync(photo.File, asFile, photo.Ttl, photo.IsEdited ? photo.EditState : null);
                return factory?.Delegate(factory.InputFile, caption);
            }
            if (item is StorageVideo video)
            {
                var factory = await _messageFactory.CreateVideoAsync(video.File, video.IsMuted, asFile, video.Ttl,
                    await video.GetEncodingAsync(), video.GetTransform());
                return factory?.Delegate(factory.InputFile, caption);
            }
            return null;
        }

        private FormattedText GetFormattedText(string text)
        {
            if (text == null)
            {
                return new FormattedText();
            }

            text = text.Format();
            return Client.Execute(new ParseMarkdown(new FormattedText(text, new TextEntity[0]))) as FormattedText;
        }

        public async Task HandlePackageAsync(DataPackageView package)
        {
            try
            {
                if (package.AvailableFormats.Contains(StandardDataFormats.Bitmap))
                {
                    var bitmap = await package.GetBitmapAsync();
                    var media = new List<StorageFile>();

                    var fileName = string.Format("image_{0:yyyy}-{0:MM}-{0:dd}_{0:HH}-{0:mm}-{0:ss}.png", DateTime.Now);
                    var cache = await ApplicationData.Current.TemporaryFolder.CreateFileAsync(fileName, CreationCollisionOption.GenerateUniqueName);

                    using (var stream = await bitmap.OpenReadAsync())
                    {
                        var result = await ImageHelper.TranscodeAsync(stream, cache, BitmapEncoder.PngEncoderId);
                        media.Add(result);
                    }

                    var captionElements = new List<string>();

                    if (package.AvailableFormats.Contains(StandardDataFormats.Text))
                    {
                        var text = await package.GetTextAsync();
                        captionElements.Add(text);
                    }
                    if (package.AvailableFormats.Contains(StandardDataFormats.WebLink))
                    {
                        try
                        {
                            var webLink = await package.GetWebLinkAsync();
                            captionElements.Add(webLink.AbsoluteUri);
                        }
                        catch { }
                    }

                    FormattedText caption = null;
                    if (captionElements.Count > 0)
                    {
                        var resultCaption = string.Join(Environment.NewLine, captionElements);
                        caption = new FormattedText(resultCaption, new TextEntity[0])
                            .Substring(0, CacheService.Options.MessageCaptionLengthMax);
                    }

                    SendFileExecute(media, caption);
                }
                else if (package.AvailableFormats.Contains(StandardDataFormats.StorageItems))
                {
                    var items = await package.GetStorageItemsAsync();
                    var files = new List<StorageFile>(items.Count);

                    foreach (var file in items.OfType<StorageFile>())
                    {
                        files.Add(file);
                    }

                    SendFileExecute(files);
                }
                //else if (e.DataView.Contains(StandardDataFormats.WebLink))
                //{
                //    // TODO: Invoke getting a preview of the weblink above the Textbox
                //    var link = await e.DataView.GetWebLinkAsync();
                //    if (TextField.Text == "")
                //    {
                //        TextField.Text = link.AbsolutePath;
                //    }
                //    else
                //    {
                //        TextField.Text = (TextField.Text + " " + link.AbsolutePath);
                //    }
                //
                //    gridLoading.Visibility = Visibility.Collapsed;
                //
                //}
                else if (package.AvailableFormats.Contains(StandardDataFormats.Text))
                {
                    var field = TextField;
                    if (field == null)
                    {
                        return;
                    }

                    var text = await package.GetTextAsync();

                    if (package.Contains(StandardDataFormats.WebLink))
                    {
                        var link = await package.GetWebLinkAsync();
                        text += Environment.NewLine + link.AbsoluteUri;
                    }

                    field.Document.GetRange(field.Document.Selection.EndPosition, field.Document.Selection.EndPosition).SetText(TextSetOptions.None, text);
                }
                else if (package.AvailableFormats.Contains(StandardDataFormats.WebLink))
                {
                    var field = TextField;
                    if (field == null)
                    {
                        return;
                    }

                    var link = await package.GetWebLinkAsync();
                    field.Document.GetRange(field.Document.Selection.EndPosition, field.Document.Selection.EndPosition).SetText(TextSetOptions.None, link.AbsoluteUri);
                }
            }
            catch { }
        }



        public RelayCommand EditDocumentCommand { get; }
        private async void EditDocumentExecute()
        {
            var header = _composerHeader;
            if (header?.EditingMessage == null)
            {
                return;
            }

            try
            {
                var picker = new FileOpenPicker();
                picker.ViewMode = PickerViewMode.Thumbnail;
                picker.SuggestedStartLocation = PickerLocationId.DocumentsLibrary;
                picker.FileTypeFilter.Add("*");

                var file = await picker.PickSingleFileAsync();
                if (file == null)
                {
                    return;
                }

                var factory = await _messageFactory.CreateDocumentAsync(file, true);
                if (factory != null)
                {
                    header.EditingMessageMedia = factory;
                }
            }
            catch { }
        }

        public RelayCommand EditMediaCommand { get; }
        private async void EditMediaExecute()
        {
            var header = _composerHeader;
            if (header?.EditingMessage == null)
            {
                return;
            }

            try
            {
                var picker = new FileOpenPicker();
                picker.ViewMode = PickerViewMode.Thumbnail;
                picker.SuggestedStartLocation = PickerLocationId.PicturesLibrary;
                picker.FileTypeFilter.AddRange(Constants.MediaTypes);

                var file = await picker.PickSingleFileAsync();
                if (file == null)
                {
                    return;
                }

                await EditMediaAsync(file);
            }
            catch { }
        }

        public RelayCommand EditCurrentCommand { get; }
        private async void EditCurrentExecute()
        {
            var header = _composerHeader;
            if (header?.EditingMessage == null)
            {
                return;
            }

            var fileInfo = header.EditingMessage.Get().GetFileAndName(true);
            if (fileInfo.File == null || !fileInfo.File.Local.IsDownloadingCompleted)
            {
                return;
            }

            var file = await ProtoService.GetFileAsync(fileInfo.File);
            if (file == null)
            {
                return;
            }

            await EditMediaAsync(file);
        }

        public async Task EditMediaAsync(StorageMedia media)
        {
            var formattedText = GetFormattedText(true);
            media.Caption = formattedText
                .Substring(0, CacheService.Options.MessageCaptionLengthMax);
            var dialog = new EditMediaPopup(media, ttl: false);
            var confirm = await dialog.ShowAsync();

            TextField?.Focus(FocusState.Programmatic);

            if (confirm != ContentDialogResult.Primary)
            {
                TextField?.SetText(formattedText);
                return;
            }

            if (TextField != null && !string.IsNullOrWhiteSpace(media.Caption?.Text))
                TextField.SetText(media.Caption);

            Task<InputMessageFactory> request = null;
            if (media is StoragePhoto photo)
            {
                request = _messageFactory.CreatePhotoAsync(media.File, false, media.Ttl, media.IsEdited ? media.EditState : null);
            }
            else if (media is StorageVideo video)
            {
                request = _messageFactory.CreateVideoAsync(media.File, video.IsMuted, false, media.Ttl, await video.GetEncodingAsync(), video.GetTransform());
            }

            if (request == null)
            {
                return;
            }

            var factory = await request;
            if (factory != null)
            {
                _composerHeader.EditingMessageMedia = factory;
            }
        }

        public async Task EditMediaAsync(StorageFile file)
        {
            var header = _composerHeader;
            if (header?.EditingMessage == null)
            {
                return;
            }

            var storage = await StorageMedia.CreateAsync(file);
            if (storage == null)
            {
                return;
            }

            await EditMediaAsync(storage);
        }

        private void SendFilesPopup_Closing(ContentDialog sender, ContentDialogClosingEventArgs args)
        {
            if (args.Result == ContentDialogResult.None && sender is SendFilesPopup popup && popup.Popup is EditMediaPopup editMediaPopup 
                && editMediaPopup.IsOpen)
            {
                // Instead of closing, handle press back in open OverlayPage
                editMediaPopup.OnBackRequested(new HandledRoutedEventArgs());
                args.Cancel = true;
            }
        }
    }
}
