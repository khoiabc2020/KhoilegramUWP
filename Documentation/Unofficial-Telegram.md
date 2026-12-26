# Khoilegram for Windows 10 Mobile

The fork uses ZuneTracks build 26.11.6332 (`171390ff4`) as its baseline. New work
shares the existing chat, contact, call, settings, and TDLib code. The navigation
bar uses icons from the Telegram iOS catalog and native theme brushes. The bar and page
heading hide in compact, search, and multi-select layouts.

## Feature status

| Area | Status |
| --- | --- |
| Chats, Contacts, Calls, Settings | Bottom navigation starts with Chats and shows the unmuted unread count. Settings opens the signed-in user's profile. |
| Compose | New private message via Contacts, group, secret chat, channel, and Saved Messages. |
| Checklists | Display incoming checklists and task status. TDLib applies task changes when the account can edit them. Checklist creation is pending. |
| Telegram sign-in | Sign in by phone, QR, password, or email as requested by Telegram. From an already signed-in account, open Settings → Devices → Scan QR code to link a device. The scanner uses the local camera and asks for confirmation before TDLib creates a session. |
| Calls and notifications | Uses the upstream ARM TgCalls bridge and TDLib. Windows push when the app is closed requires a Store-associated package and server-side WNS credentials for this app's Telegram API ID. |
| Current Telegram features | Active Stories can be viewed and posted. Story reactions, passkeys, Mini Apps, full forum topics, rich text parity, and sponsored channel messages need separate implementation or verification. |

## Android reference

REA used headless JADX and Apktool to inspect the local `org.telegram.messenger`
13.4.5 APK. The inspected base APK SHA-256 was
`d5849f3db37d5b7ff90a214035632e80a36efffa5ab2a73b1a085d78b3c67464`.
The manifest targets Android API 36. REA counted 16,772 classes and 1,822 resource
entries, and located the Android action-bar and profile-story classes. The app uses
native UWP controls and its existing glider branding.

The early Android reference pass converted the following assets from [Telegram Android's GPL-2.0-or-later source] at commit [`7606ec2c`] into PNG masks. Their catalog paths are recorded here for reference. The current bottom tabs use the `Chat List/Tabs` images from Telegram's iOS catalog, with provenance in the packaged asset archive.

| UWP asset | Telegram Android source |
| --- | --- |
| Contacts | `msg_contacts.webp` |
| Calls | `msg_calls_regular.webp` |
| Chats | `msg_discussion.webp` |
| Settings | `msg_settings.webp` |
| Compose | `msg_edit.webp` |
| Group | `msg_groups.webp` |
| SecretChat | `ic_lock_header.webp` |
| Channel | `msg_channel_create.webp` |
| Saved | `msg_saved.webp` |
| Search | `msg_search.webp` |

[Telegram Android's GPL-2.0-or-later source]: https://telegram.org/apps#source-code
[`7606ec2c`]: https://github.com/TelegramMessenger/Telegram-Android/tree/7606ec2c479e52973bb7f6bee76ce30dfa925370/TMessagesProj/src/main/res/drawable-xhdpi

## ARM build

Install the UWP workload with Visual Studio Build Tools, the ARM C++ toolset, and
the Windows SDK. The local build uses v143 with SDK 10.0.19041.0 while keeping the
project's 10.0.15063.0 minimum. Use the upstream [TDLib 1.8.66 VSIX] and
[ARM TgCalls bridge ZIP]. Verify the downloads against their release checksums.
Extract the TDLib `References/CommonConfiguration/ARM` and
`Redist/CommonConfiguration/ARM` files and `TdlibBuildManifest.txt` into one
folder. Extract the calls bridge into a separate folder.

```powershell
msbuild src\Khoilegram.Mobile.sln /restore /m /p:Configuration=Release /p:Platform=ARM `
  /p:PlatformToolset=v143 /p:TargetPlatformVersion=10.0.19041.0 `
  /p:WindowsTargetPlatformVersion=10.0.19041.0 /p:RestorePackagesConfig=true `
  /p:ModernTdlibRoot=C:\unigram-deps\tdlib /p:ModernTdlibPrebuilt=true /p:UseModernTgCalls=true `
  /p:ModernTgCallsBridgePrebuilt=true /p:ModernTgCallsBridgeRoot=C:\unigram-deps\calls `
  /p:GenerateAppxPackageOnBuild=false /p:AppxPackageSigningEnabled=false
```

Set `GenerateAppxPackageOnBuild=true` and `UapAppxPackageBuildMode=SideloadOnly`
for a sideload package. Sign it with a certificate matching the manifest publisher.
Packaging requires `src/Khoilegram/Constants.Secret.cs`, which Git ignores.
Create application credentials at [Telegram API development tools] and use them
in that local file.

```csharp
namespace Khoilegram
{
    public static partial class Constants
    {
        static Constants()
        {
            ApiId = 0; // Set this to the application's API ID.
            ApiHash = ""; // Set this to the application's API hash.
            AppChannel = "unofficial-telegram-mobile";
            AppCenterId = string.Empty;
        }
    }
}
```

[TDLib 1.8.66 VSIX]: https://github.com/ZuneTracks/UnigramMobileUWP/releases/tag/tdlib-1.8.66-uwp-arm-1
[ARM TgCalls bridge ZIP]: https://github.com/ZuneTracks/UnigramMobileUWP/releases/tag/tgcalls-m123-uwp-arm-1
[Telegram API development tools]: https://my.telegram.org/apps

## Media viewer and QR scanner

The media viewer keeps its Back control visible when other controls are hidden. Share and Save As follow the permissions of the selected media. QR decoding uses [ZXing.Net] and device linking uses [TDLib's QR confirmation API].

[ZXing.Net]: https://www.nuget.org/packages/ZXing.Net/0.16.11
[TDLib's QR confirmation API]: https://core.telegram.org/tdlib/docs/classtd_1_1td__api_1_1confirm_qr_code_authentication.html

## Windows push when the app is closed

1. Reserve the app in Microsoft Partner Center. Under **Product management → Product identity**, note the package Name, Publisher, and Package SID. Under **WNS/MPNS**, obtain the legacy UWP app secret. [Microsoft setup guide]
2. Associate the UWP package with that Store product. The installed package must use the matching Name and Publisher so its WNS channel is bound to the same app. [Microsoft WNS overview]
3. Configure WNS server authentication for this app's API ID. TDLib requires this configuration in Telegram's developer tools. The availability of the WNS fields for this API ID is unverified. Keep the WNS secret on the server side. [TDLib authentication requirements]
4. Sign in on the phone, close the app, and send a message from a second device. The startup diagnostics should show channel creation and `registerDevice` success. A background-task event and an actual notification confirm delivery.

[Microsoft setup guide]: https://learn.microsoft.com/en-us/azure/notification-hubs/notification-hubs-windows-store-dotnet-get-started-wns-push-notification
[Microsoft WNS overview]: https://learn.microsoft.com/en-us/windows/apps/design/shell/tiles-and-notifications/windows-push-notification-services--wns--overview
[TDLib authentication requirements]: https://core.telegram.org/tdlib/docs/classtd_1_1td__api_1_1_device_token.html
