# Khoilegram mobile interface

The supplied Telegram iOS screenshots guide the mobile layout. Khoilegram uses the source colors and rasterized icons from the public [Telegram iOS release source](https://github.com/TelegramMessenger/Telegram-iOS/tree/4334a025cfdfcbf10ed5d98d5f07914797e7c19f) and retains the Windows 10 Mobile layout and TDLib code for navigation, accounts, and message actions.

## Attachments and mobile performance

- The attachment sheet and file preview use a full-width caption editor, with Send and Cancel below it. The editor expands and then scrolls. The preview makes room for the on-screen keyboard on shorter displays.
- The caption counter appears when 100 characters remain. It uses the account's caption limit and counts Unicode code points. Over-limit drafts remain editable. [Telegram Android attachment source](https://github.com/TelegramMessenger/Telegram-Android/blob/master/TMessagesProj/src/main/java/org/telegram/ui/Components/ChatAttachAlert.java)
- On phones, swipe right from the left edge to go back. A vertical swipe along that edge scrolls the page.
- **Settings → Chat Settings → Reduce effects** is on by default. It turns off translucency, wallpaper blur and motion, most navigation effects, and autoplay for animated media. Users can turn it off from the same screen. The chat list continues to load avatars progressively while showing names and message previews first.
- On phones, touch and hold a message to open its reactions and actions. Use the quote action in that menu to select part of the text when replies are available.

## Implementation checklist

- [x] Chat list. Bottom navigation shows Chats, Contacts, Calls, and Settings in that order. Search is a header action. The adjacent menu contains Edit and Compose. Folders, unread counts, and selection use the existing chat-list logic. The adaptive layout keeps a full-width chat list or a split view with room for the four tabs.
- [x] Removed the three-line pane toggle. Settings contains the account switcher, add-account action, profile, and invitation entry points.
- [x] Conversation. Restyled the header and composer with separate treatments for voice, sending, and editing. Search stays in the options menu when the conversation header is narrower than 340 logical pixels.
- [x] Profile. Centered the avatar and status and grouped message, call, invite, and shared-media actions. Call and invite are shown according to the existing permissions. The media shortcut opens the existing shared-media section.
- [x] Added the Day accent `#0088FF` and the Night Tinted accent `#2EA6FF` from Telegram iOS. The palette loads through the main application resource dictionary, the startup path verified after the 26.11.6336.0 XAML failure.
- [x] Created a separate visual asset archive with 2,928 Android APK entries and 3,569 iOS catalog and theme entries. The first icon update adapted 15 iOS assets for the main controls.
- [x] Built, signed, and installed 26.11.6338.0 on the HP Elite x3. On-device logs confirmed the existing session reopened the chat list.
- [x] Replaced the splash artwork with a transparent image at all five package scales. The first application frame uses the current page background. Telegram iOS's [`LaunchScreen.xib`](https://github.com/TelegramMessenger/Telegram-iOS/blob/4334a025cfdfcbf10ed5d98d5f07914797e7c19f/Telegram/Telegram-iOS/Base.lproj/LaunchScreen.xib) uses a blank system-colored view.
- [x] Redesigned the search bar with Clear and Cancel, visible media and chat filters, removable filter chips, and an empty-results state. Older search requests cannot replace the active result collection.
- [x] Adapted 14 additional iOS settings icons, using the upstream row icon colors where available and keeping the existing actions and account values. The app now uses 29 sourced iOS icons.
- [x] Built, signed, and installed 26.11.6339.0 on the HP Elite x3. On-device logs confirmed startup and restoration of the existing session.
- [x] Added a forum topic list with topic-name search, unread counts, and pagination. Opening a topic requests that topic's history and uses its topic ID for messages, drafts, typing indicators, and read receipts.
- [x] Built, signed, and installed 26.11.6340.0 on the HP Elite x3. On-device logs confirmed startup and restoration of the existing session.
- [x] Redesigned Contacts with search, Add Contact, and a name or last-seen sort menu in the header. The regular list and search share the same contact layout with 44-pixel avatars. Add Contact uses a scrollable form with grouped name and phone fields.
- [x] Restyled the call screen with a full-bleed peer video layer, compact connection status, and a centered control bar. Camera switch stays disabled until a camera is ready and while a switch is underway.
- [x] Reduced Windows 10 Mobile video rendering to the peer stream. The local camera still transmits video. The local preview remains available on desktop.
- [x] Installed 26.11.6342.0 on the HP Elite x3 and verified that it reopened the chat list with the existing account.
- [ ] Check the on-device Contacts layout, contact sorting, and Add Contact form.
- [x] Device logs for .6342 show two outgoing video calls with active peer video and normal teardown, followed by a voice call with normal teardown.
- [ ] Verify camera switching, outgoing camera visibility on the peer, and stability during a sustained call.
- [x] The user confirmed the forum topic list populated on the x3.
- [x] Restyled the group topic list with a group header, member count when available, collapsible search, topic initials, sender previews, localized timestamps, pin markers, and unread badges.
- [x] Added a scrollable rail for forum groups in the main chat list, with the current group highlighted and unread badges. Switching groups keeps one forum entry in the back stack.
- [x] Fixed call history on current TDLib by consuming FoundMessages and its continuation offset. Opening Calls refreshes history, and an error stops automatic pagination.
- [x] Moved chat attachments to a bottom sheet with a three-column recent-media grid and the existing camera, gallery, file, location, poll, and contact actions.
- [x] Added an in-call self-view control on Windows 10 Mobile. It starts off for each call and can be enabled after peer video output is attached.
- [ ] Check the forum rail and individual-topic history on the x3.
- [x] Moved the reaction strip and the full emoji picker to the top of the message context menu. Both use the same add/remove operation.
- [x] Applied 21 additional iOS icons to attachment actions, message actions, pinned topics, and call controls. The package has 51 adapted iOS icons.
- [x] Deferred chat avatars beyond the first item-rendering phase. A touch drag or ongoing vertical scroll suppresses the chat row's activation.
- [x] Built and signed 26.11.6345.0, checked all 51 iOS icons in the ARM package, and installed it through Device Portal. The x3 log confirmed startup with the existing account.
- [x] Calls history populated on the x3 in .6345. TDLib returned a page with call entries, and the user confirmed that the list appeared.
- [x] Replaced the embedded chat row's touch activation with the native list item event on Windows 10 Mobile. The list rejects activation during vertical scrolling and briefly after it settles.
- [x] Shared media opens the selected category on demand, deduplicates pages, limits thumbnail decode size, and stops querying when a page or gallery direction is exhausted. The media library also stops requesting pages once it reaches the end.
- [x] Group profiles provide direct shortcuts to members, forum topics, and the media grid. The embedded member view is reused when group information updates.
- [x] Corrected the forum rail row width after the x3 screenshot showed clipped avatars.
- [x] Replaced the attachment grid resource that was missing on Windows 10 Mobile. The sheet now labels Camera, keeps the system gallery picker available, and handles an unavailable photo library.
- [x] Installed the signed .6347 ARM package through Device Portal. The HP Elite x3 reopened the chat list with the existing account.
- [x] Device logs show .6347 loaded 18 items from the photo library after opening attachments, with no application crash logged during that attempt.
- [x] Moved chat search to the header and kept the bottom navigation to four destinations. The chat rows center a larger avatar and place the pin beside the timestamp, leaving unread badges in the preview row.
- [x] Added a Windows 10 Mobile appearance preference to hide the system navigation bar by default. The app requests the status bar separately and leaves the system swipe gesture available.
- [x] Reviewed static view icons and shared command menus. Updated navigation, chat and media commands, profile and settings actions, and group and channel tools. Shared buttons preserve their existing pressed and disabled states, and dynamic glyphs still respond to their view models.
- [x] Adapted 32 additional icons, including those for the compose menu, media editor, bot commands, calendar, and gallery. The package now includes 83 adapted iOS icons. The asset archive maps each new command icon to its source catalog entry.
- [x] Updated member search and moderation screens, bulk message actions, and the file, sticker, location, and sharing dialogs. Forward and share have distinct icons.
- [x] Built and signed 26.11.6350.0, checked all 83 iOS icons in the ARM package, and installed it through Device Portal. The HP Elite x3 reopened the chat list with the existing account. Its startup log recorded full-screen mode after the phone navigation preference took effect.
- [ ] Check the status bar, the system navigation swipe gesture, and icons in secondary dialogs visually on the x3.
- [ ] Verify the new touch behavior, group shortcuts, and media browsing on the x3.
- [ ] Verify attachment selection, reactions, and optional self-view on the x3.
- [ ] Device interaction checks for opening a chat and its profile, navigating media, and using reply, formatting, and recording with the keyboard open.
- [ ] Compare screenshots of equivalent screens and states at the same resolution. The supplied App Store marketing images show multiple accounts, wallpapers, and enabled features.

## Review of each tab

The review covered the main tabs, their search and menu paths, the conversation and profile views, attachment and media screens, and 45 Settings views. The Settings review included appearance, data and storage, notifications, devices, privacy, language, stickers, and account forms.

The 26.11.6353.0 ARM package passed signature and contents checks. Device Portal confirmed installation on the HP Elite x3 after the device reconnected. The startup log confirmed that the existing account reopened the chat list and full-screen mode took effect. On-device visual checks are listed below.

| Tab | Changes | Device checks still open |
| --- | --- | --- |
| Chats | Moved Chats to the first slot. Increased chat names and previews to 18 and 16 logical pixels, with larger timestamps and unread labels. Centered the avatar alongside the name and preview as one block. Removed the prefix icon from group names in the chat list and theme preview. Increased topic and conversation header text and used the gallery play icon in the attachment grid. | Long group names with a pinned date and unread badge, two-line topic titles, and the composer with the keyboard open. |
| Contacts | Enlarged the name, status, and avatar in both contact lists. Successful empty loads show an Add Contact action. Increased field text in the contact form. | Empty address book, returning after adding a contact, and changing the sort with many contacts. |
| Calls | Increased the row text and avatar, used the missed-call color on the status, and added loading, empty, and retry states to call history. Increased the caller name on the active call screen. | Empty history, retry after a connection failure, and the active screen on a video call. |
| Settings | Put search directly in the header and added an empty-results label and Enter handling. Increased row text and the custom color button's touch area. Device details can wrap to two lines. | Search with an attached keyboard, long translated labels, the color picker, and the device list on a narrow phone. |

## Telegram Premium and Stars

The signed 26.11.6355.0 ARM package passed the asset and XAML checks and installed through Device Portal on the HP Elite x3. The existing account reached the chat list. Full feature checks require opening the relevant screens with account data on the phone.

Settings search and the main Settings page open the Premium screen. It reads subscription state from the selected account and loads Telegram's current feature catalog and free/Premium limits. The screen describes which features have a corresponding Khoilegram action. The Stars card opens the balance and paged transaction history. [Telegram Premium FAQ](https://telegram.org/faq_premium) · [TDLib feature catalog](https://core.telegram.org/tdlib/docs/classtd_1_1td__api_1_1get_premium_features.html) · [Telegram Stars](https://core.telegram.org/api/stars)

| Area | Khoilegram support | Remaining work |
| --- | --- | --- |
| Premium identity | Subscriber badges in chat rows, profiles and Settings. Subscribers can choose a default custom emoji status or clear it through TDLib. | Animated status rendering beside names, recent and collectible status choices, timers, and extended profile customization. |
| Voice and video notes | The message menu offers transcription when TDLib permits it. The transcript dialog updates from the selected message's content events. | Test pending, completed, and quota-limited transcripts with authorized accounts on x3. |
| Reactions and posting identity | The picker resolves the standard and custom emoji Telegram supplies for the message. Eligible reactions and send-as identities use the account's current Premium flag. | A searchable custom emoji catalog, animated Premium stickers, and effects in the composer. |
| Limits and chat tools | Server values for the known limits. Existing folder, pin, and checklist operations continue to use TDLib. | Large upload testing, Saved Messages tags, checklist creation, and Premium management workflows. |
| Stars and gifts | Balance and paged transaction history. Profiles list displayed gifts with collectible names and available thumbnails. | Private gift management, purchase and transfer flows, checkout, and paid messages. |
| Stories | Profile shows active photo and video stories, marks displayed stories opened, and closes each story when moving on. | Main story feed, pinned archive, posting, audience editor, and Story reactions. |
| Translation | Per-message translation with a language selector for eligible cloud-chat text and captions. | Realtime translation within the chat and rendering translated formatting entities. |
| Boosts and Business | Group and channel profiles show server boost counts. A user can confirm using an unused slot. Business profiles display the published address, hours and intro. | Boost transfer, giveaways, Business settings and automation, Premium privacy settings, and themed profiles. |

[Telegram Gifts](https://core.telegram.org/api/gifts) · [Telegram Stories](https://core.telegram.org/api/stories) · [Telegram message translation](https://core.telegram.org/api/translation)

## Forum topics and media selection

The signed 26.11.6357.0 ARM package includes 94 adapted icons. The HP Elite x3 installed it through Device Portal, resumed the existing Telegram session, and opened the chat list. The device checks below include interactions that require touch input.

- The forum avatar rail reads up to 100 entries from the main chat list, including groups, channels, and private chats. The active group scrolls into view. The virtualized list resolves avatar images when it renders their rows.
- The topic list uses the custom emoji ID supplied by Telegram and loads a small static thumbnail when available. It uses the emoji character while the thumbnail loads and the topic color and initial when Telegram has no custom emoji for the topic. Documents show their file name and caption in the preview. Search and pagination use the server's continuation offsets.
- The recent-media sheet numbers photos and videos in selection order. The caption and Send action sit under the gallery, and the gallery gives up space when the keyboard opens. The direct gallery path sends one item or an album of up to ten items. Larger selections can use the file review. Photo editing and sending as a file still use the review sheet, with a compact preview and caption next to Send.
- The icon audit covered 141 XAML views and the shared menu icon resolver. This pass updated the media editor, message mentions and bot commands, brightness controls, and the profile and theme overflow menus. Video resolution still uses the existing glyphs for its specific quality values.
- Verify the forum rail with a forum, a regular chat, and a channel. Verify custom topic icons, selection order after scrolling the gallery, the keyboard with a multiline caption, and the single-photo and grouped-photo send paths on the x3.

## Message previews and channel reactions

- Outgoing chat previews omit the self label. Group previews still show the other sender, and saved forwards keep their original source. Topic previews add the pending, failed, sent, or read icon supplied by the last outgoing message and the topic read position.
- Reaction buttons use the configured emoji set, rounded backgrounds, and a distinct selected state. Small reactions can show up to three avatars. Other reactions show a number. Custom reactions load static Telegram thumbnails when available. Paid Star reactions show the server count for reference.
- Pinned posts and channel action buttons share the rounded chat surfaces. Verify the pin list, mute control, and reaction rendering on the x3.
- The full and collapsed Archived Chats rows use the archive avatar glyph from Telegram's public iOS artwork. The main row uses a slate circular background at the normal chat avatar size.

## Asset archive

`Unigram/Unigram/AppPackages/X3/Telegram-Graphics-iOS-and-Android.zip` includes the original catalog paths, `Inventory.json` with checksums, the source Swift palettes, the iOS launch-screen definition, and mappings for the packaged icons. `Khoilegram-gallery-and-editor-icon-mapping.json` records the ten icons added for the editor, mentions, and brightness controls. The archive keeps the Android drawable XML in its compiled resource format and the iOS assets in their source catalog format. See [Telegram's source and license index](https://telegram.org/apps#source-code).

## Windows app logo

The Khoilegram mark is a white message bubble with a blue K. The app package uses it in 50 platform logo assets under `Assets/Branding`, including each size and plating variant of the application-list icon, all Start tiles, the package logo, and the monochrome lock-screen badge. The manifest gives Windows a new resource path for the `Square150x150Logo` family used by the task switcher. The launch screen uses its transparent splash assets. The Windows protocol display labels use Khoilegram. [Windows package visual elements](https://learn.microsoft.com/windows/uwp/schemas/appxpackage/uapmanifestschema/element-uap-visualelements)

The signed 26.11.6359.0 ARM package passed checks for all 50 logo files and 95 adapted icons. The resource index lists the new task-switcher logo at each supplied scale. Device Portal installed the package on the HP Elite x3, where the existing session reopened the chat list. A visual check of the task switcher and the archived chat row is still open.

## Settings performance and localization

The signed 26.11.6360.0 ARM package passed the resource index and package checks. Device Portal installed it on the HP Elite x3. The app reopened the existing account and chat list. The startup check does not measure scrolling frame time or the time to complete each Settings interaction.

| Area | 26.11.6360.0 |
| --- | --- |
| Chat scrolling | Intermediate read-receipt scans run at most eight times per second. Scrolling to a stop still checks the final viewport immediately. Animation collections are built when scrolling stops. |
| Avatar cache | Each UI thread reuses up to 64 of its recent, small decoded avatar images. Entering the background clears the foreground thread's cache. Manual cleanup in Storage Usage also releases it. |
| Storage and network | Storage Usage shows TDLib's fast on-device estimate first. The per-chat breakdown is requested on demand. Cleanup requires confirmation and refreshes both usage views. Network Usage preserves the selected network across refreshes and displays loading, empty, and error states. |
| Settings navigation and layout | The audit covered 47 views, including password, phone, privacy, notifications, devices, proxy, themes, and stickers. Shared section cards have more rounded corners and wrapping headings. The walkthroughs and phone form were revised, and Privacy and Security uses the shared icon set. Search covers more destinations, ignores case and accents, and refreshes its index when the app language changes. |
| Language selection | The list reads installed packs first and updates from Telegram. It shows the current selection, native names, locale codes, and incomplete Telegram packs. Search accepts both names and locale codes. If synchronization fails, the selected language stays active. |

The public Android translation portal lists 74 language choices, including community translations. The app reads its actual downloadable catalog from TDLib. The source has resource files in 24 locale directories, and the ARM resource index contains 23 locale tags across the two UI resource maps. Uzbek is present in source and absent from the generated index, so it depends on the Telegram language pack at runtime. English and Vietnamese cover all 203 Khoilegram-specific resource keys. Vietnamese also provides 275 fallback entries in source. The Windows resource index resolves the two case variants of Settings to a single name. Together, the Vietnamese resources cover the 289 distinct keys referenced directly by the 47 Settings views. Other indexed locales include from 0 to 69 of the 203 Khoilegram-specific keys. Runtime Telegram translations can supply the shared text. App-specific keys with no translation fall back to English. Hardcoded labels and messages outside the audited resource keys still need individual review. [Telegram translation catalog](https://translations.telegram.org/vi/android/)

## Archived chats, shared media, and search

| Area | Changes in 26.11.6361.0 and 26.11.6362.0 |
| --- | --- |
| Archived chats | Entering and leaving the archive updates the title, Back affordance, and active list together. Tapping Chats returns to the main list. |
| Group media | The profile hands vertical scrolling to the media list as it reaches the tabs or when a shortcut opens them. A tab loaded afterward inherits that scroll mode. Each list keeps its scroll position as tabs change. |
| Media paging | Each request resumes from the TDLib cursor. Duplicates are skipped, an exhausted empty list shows a localized message, and a request failure keeps the items already loaded and offers Retry. |
| Search | The audit covered 197 XAML view and control files and identified 18 search fields across 15 files. Chat, Contacts and Settings use the same header field. Profile media, member management, forum topics, languages, emoji, stickers, GIFs, location and sharing use the same rounded search style. In-chat search uses the same colors and icons, and places its controls below the field when the available width is less than 480 logical pixels. |
| Icons | The four main tabs, archive shortcuts, and in-chat search navigation use original Khoilegram icons. The photo editor, gallery, player and link formatting use icons from the shared command set. Placeholder avatars derive initials from letters and digits, including accented letters. |

The behavioral checks exercised empty and duplicate media pages, retry from the last cursor, and avatar initials with Vietnamese text and emoji. The .6361 ARM package was signed and launched on the HP Elite x3 with the existing Telegram session.

The .6362 ARM package passed the signature, package contents, and icon checks. Testing search and scrolling with touch still requires an interactive device session.

## Shared GIFs and detailed controls

In .6364, profiles include a shared GIF tab. The grid loads static thumbnails as rows enter view and opens the existing swipeable GIF gallery on tap. The first loaded page supplies the media tab count, saving a second request per category. Audio and voice-note cells receive file progress updates through their own templates.

Profile shortcut rows wrap on narrow displays. The four main tabs use the Telegram iOS artwork restored in .6363. Archive, search navigation, emoji, GIF and sticker pickers, gallery actions, gifts, message information, and the two proxy states use the iOS archive artwork. The added icons come from the Chat List, Chat Input, Chat Context Menu, and Media Gallery catalogs.

## Forum topic actions and paging

In .6365, authorized members can create topics from the forum menu. Topic creators and moderators can rename and close or reopen topics. Moderators can pin or unpin them. The controls use the current account's group rights and keep the server's result authoritative. [Create a TDLib forum topic](https://core.telegram.org/tdlib/docs/classtd_1_1td__api_1_1create_forum_topic.html) · [Edit a TDLib forum topic](https://core.telegram.org/tdlib/docs/classtd_1_1td__api_1_1edit_forum_topic.html) · [Pin a TDLib forum topic](https://core.telegram.org/tdlib/docs/classtd_1_1td__api_1_1toggle_forum_topic_is_pinned.html) · [Close a TDLib forum topic](https://core.telegram.org/tdlib/docs/classtd_1_1td__api_1_1toggle_forum_topic_is_closed.html)

Scrolling near the end loads one page at a time. Manual retry remains available on a data error. Refresh after a topic edit keeps the current list visible until the replacement page arrives. Custom topic icons use batches of up to three thumbnail requests, and new labels are available in English and Vietnamese.

## Separately tracked

- The [Android parity audit](Android-Parity-Audit.md) covers visible differences and missing features against the Android APK and source.
- Profile Stories can load active photo and video stories and mark them as viewed. The chat-list Stories feed and publishing flow are pending.
- Forum topic color and custom icon selection, pin reordering, and per-topic notification controls remain open.
- Passkeys, Mini Apps, and several newer Telegram features have separate implementation or verification work. See [feature status](Unofficial-Telegram.md).
- Background push still depends on Telegram accepting the WNS registration for this package and API ID.
