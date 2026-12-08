# Khoilegram UWP

Khoilegram is an unofficial Telegram client for Windows 10 Mobile and Windows PC. It is based on the [ZuneTracks Unigram Mobile UWP source](https://github.com/ZuneTracks/UnigramMobileUWP) at version 26.11.6332 and retains credit for the upstream work.

## Features

- Telegram chats, groups, channels, forum topics, and folders.
- Contacts, calls, account settings, and shared media.
- Mobile navigation, search, chat actions, attachment picker, and Vietnamese localization.
- Email verification when requested by Telegram sign-in.

See the [feature status and build guide](Documentation/Unofficial-Telegram.md) for platform-specific behavior and device verification.

## Source and builds

| Area | Path |
| --- | --- |
| App project | [src/Khoilegram](src/Khoilegram) |
| Shared C# code | [src/Khoilegram/Common](src/Khoilegram/Common) |
| UI and assets | [Views](src/Khoilegram/Views), [Controls](src/Khoilegram/Controls), [Assets](src/Khoilegram/Assets) |
| Windows 10 Mobile | [Khoilegram.Mobile.sln](src/Khoilegram.Mobile.sln) |
| Windows desktop | [Khoilegram.Windows.sln](src/Khoilegram.Windows.sln) |
| Native projects | [Khoilegram.Native](src/Khoilegram.Native), [Media](src/Khoilegram.Native.Media), [Shared](src/Khoilegram.Native.Shared), [Tasks](src/Khoilegram.Native.Tasks) |
| Build tools | [build](build) |

Use Visual Studio 2022 with the UWP and C++ tools. See the [TDLib build guide](build/tdlib/README.md) for the native dependency and the [app build guide](Documentation/Unofficial-Telegram.md) for signing and local Telegram API configuration.

## License

Khoilegram is distributed under the [GNU GPL 3.0 license](LICENSE). See the [asset credits](Documentation/Unofficial-Telegram.md) for upstream artwork and interface resources.
