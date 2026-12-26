# Set up WNS on UWP and Windows 10 Mobile

This guide covers legacy Windows Push Notification Services (WNS) for UWP and Windows 10 Mobile ARM32. Khoilegram is the worked example. The Microsoft setup also applies to a UWP app with its own authorized notification backend.

The Khoilegram delivery path is **Telegram → Microsoft WNS → Windows push background task → toast**. Windows creates a channel URI for the installed package. Khoilegram sends that URI to Telegram through TDLib after sign-in. Telegram uses the WNS credentials saved for the app's Telegram API ID to send notifications to that channel. [Windows Push Notification Services overview](https://learn.microsoft.com/en-us/windows/apps/design/shell/tiles-and-notifications/windows-push-notification-services--wns--overview)

### What an app needs to receive push

1. **An event source.** A service reports a new message or another event through an authorized API, webhook, or service integration. For Khoilegram, Telegram provides the event and acts as the WNS sender.
2. **A sender.** The backend stores a channel URI for the intended device and uses the app's WNS credentials to send to it. For an app you operate, associate each channel with the signed-in account, update it when it changes, and remove expired channels.
3. **A Windows receiver.** Your package uses the identity associated with the WNS credentials and creates its own channel. A raw push can activate a registered background task, which can submit a toast to Windows.

A Facebook client that wraps the website in a WebView can show an in-app alert when the running page exposes a supported event. A Windows background push for a new Facebook message needs an authorized event source and a sender configured for that Windows package. If all you have is the WebView, treat background message notifications as unavailable until you have that integration. Local reminders can be scheduled separately from server events. [WNS delivery model](https://learn.microsoft.com/en-us/windows/apps/design/shell/tiles-and-notifications/windows-push-notification-services--wns--overview)

## Start here

You need a Windows development PC and a device that can run your UWP package. For the Telegram flow, use an active Telegram account and arrange a second account or a trusted tester for the final message test. If you are building Khoilegram from source, install Visual Studio with UWP and C++ tooling and prepare the native dependencies. [Khoilegram ARM build guide](Unofficial-Telegram.md#arm-build)

| Milestone | You are ready to move on when… |
| --- | --- |
| Developer account | **Apps and games** opens in Partner Center for your publisher. |
| Store product | **Product identity** shows a package name, publisher, and Package SID. |
| Microsoft credential | You have a client secret **Value** from the Store product's linked registration. |
| Telegram application | App configuration shows your API ID and the saved WNS SID. |
| Device | A signed build opens, signs in, and logs successful push registration. |
| Delivery | A real Telegram message shows a toast while the test app is in the background. |

### Open a Microsoft Store developer account

1. On your PC, go to [Microsoft Store Developer sign-up](https://storedeveloper.microsoft.com/) and select **Get started**. If you already have a Store developer account, go straight to [Partner Center Apps and games](https://partner.microsoft.com/en-us/dashboard/apps-and-games/overview).
2. Choose **Individual** for a personal or hobby project if it fits Microsoft's eligibility guidance. For an organization publishing under its own legal name, select **Company** and follow the organization verification prompts.
3. For Individual onboarding, sign in with a personal Microsoft account, or choose **Create one** from the sign-in page. Use the same account throughout onboarding and later when opening the Store product. The [Microsoft account sign-up page](https://signup.live.com/) can also create the personal account first.
4. Complete the identity verification requested by Microsoft. For the current Individual flow, this includes a government-issued ID and a selfie. Review your profile and publisher details and finish account setup.
5. Select **Go to Partner Center dashboard** and choose the account used for registration. Open **Apps and games**. If the workspace has not appeared yet, give onboarding a few minutes and reopen the direct link. For a company account, ask the Partner Center owner to check your role if the workspace is missing.

Use Microsoft's [developer account walkthrough](https://learn.microsoft.com/en-us/windows/apps/publish/partner-center/open-a-developer-account?tabs=individual) for screenshots, eligibility, and the alternate Company flow.

## 1. Create the Microsoft Store product identity

### Create the product and copy its identity

1. In [Partner Center Apps and games](https://partner.microsoft.com/en-us/dashboard/apps-and-games/overview), select **New product → MSIX or PWA app**. Enter your app name and select **Reserve product name**. Open the product you just created if Partner Center does not open it automatically.
2. In the product sidebar, open **Product management → Product identity**. Copy **Package/Identity/Name**, **Package/Identity/Publisher**, **Package family name (PFN)**, and **Package SID** to your private setup notes. If shown, record the **MSA app ID** so you can identify the linked registration later.
3. Keep this product open while configuring WNS. Its package identity is what ties your Windows package to the WNS sender credentials. A Store ID used in a listing link is separate from the Package SID.

### Create the WNS client secret

1. In the same product sidebar, open **WNS/MPNS** under **Product management**. Follow **App Registration portal** or the equivalent link on that page. Use the registration linked to this product so Microsoft issues credentials for the corresponding Package SID.
2. In the registration's **Overview**, compare the application ID with the product's **MSA app ID** when available. Open **Manage → Certificates & secrets → Client secrets → New client secret**.
3. Enter a description such as `WNS for My Telegram Client`, pick an expiration from the options allowed by your directory, and select **Add**. Record the expiry alongside the credential so you can renew it before it stops working.
4. Copy **Value** from the new row immediately into an approved password manager or secret store. The **Secret ID** column identifies the credential record. If you leave the page before saving **Value**, create a replacement secret and remove the unused one.

See [Microsoft Entra client secret instructions](https://learn.microsoft.com/en-us/entra/identity-platform/how-to-add-credentials) and [Microsoft's UWP example for finding the WNS registration and secret](https://learn.microsoft.com/en-us/azure/notification-hubs/notification-hubs-windows-store-dotnet-get-started-wns-push-notification#create-an-app-in-windows-store).

### If the registration page says access is denied

1. Return to **WNS/MPNS** and read the account warning. Sign in with the original Store account that opened the developer account, or with the account that created the product when Partner Center specifies that option. If several accounts are signed in, open a private browser window and select the intended account in both portals.
2. If Partner Center asks for an Entra directory, open **Settings → Account settings → Organization profile → Tenants → Developer**. Use **Associate Microsoft Entra ID** for an existing directory you are authorized to manage. If no directory exists and your account offers **Create Microsoft Entra ID**, follow that route and return to **Tenants** to confirm the association. For an organization, ask its administrator to handle directory access.
3. If the original personal account is missing from the associated directory, have a tenant administrator open **Entra ID → Users → New user → Invite external user** and invite that exact email address. Redeem the invitation using the original personal Microsoft account. Use the authorized Store account when reopening the linked WNS registration. Directory roles and access to the product's registration are separate checks. Ask the administrator to verify the role needed for this registration. [Invite a guest user](https://learn.microsoft.com/en-us/entra/external-id/add-users-administrator)

See [associate an existing Entra directory](https://learn.microsoft.com/en-us/windows/apps/publish/partner-center/associate-existing-azure-ad-tenant-with-partner-center-account), [create a directory through Partner Center](https://learn.microsoft.com/en-us/windows/apps/publish/partner-center/create-new-azure-ad-tenant), and [manage developer account access](https://learn.microsoft.com/en-us/windows/apps/publish/partner-center/manage-account-users).

#### Entra signup and sign-in errors

| Error or symptom | What to check |
| --- | --- |
| `AADSTS90072` | Compare the sign-in identity and tenant on the error page with the original Store account and the intended directory. Confirm that the guest invitation was redeemed in the correct directory. Retry the original product link in a private browser window. [Microsoft Entra error reference](https://learn.microsoft.com/en-us/entra/identity-platform/reference-error-codes) |
| `715-123280` during work-account signup | The failure is at the signup or tenant-provisioning step. Record the signup step, time in UTC, and Event ID or Correlation ID if shown. Ask Microsoft Support whether the Partner Center tenant-creation flow is available for your actual country or region and account. The public reports provide no confirmed universal cause or fix. [Microsoft Q&A report](https://learn.microsoft.com/en-gb/answers/questions/6041513/i-cant-create-a-work-account-for-my-company-the-si) |
| Signup shows a business or verification form | The Partner Center route used for Khoilegram led to [Microsoft work-account signup](https://signup.microsoft.com/createaccount). Start from **Create Microsoft Entra ID** in Partner Center so the wizard receives the account context. Microsoft documents tenant creation through Partner Center at no additional charge. The exact verification fields and eligibility depend on the flow shown to your account. [Partner Center tenant guidance](https://learn.microsoft.com/en-us/windows/apps/publish/partner-center/associate-existing-azure-ad-tenant-with-partner-center-account) |

Managing users can require additional directory privileges. The Khoilegram troubleshooting notes included a Global Administrator assignment step, but the available record does not establish that the role was granted or required for WNS. Start by verifying guest redemption and the product registration account before changing roles.

### Package identity, signing, and WNS credentials

| Value | Where it goes |
| --- | --- |
| Package identity name and publisher | The APPX/MSIX manifest. The signing certificate subject must match the manifest publisher. |
| Package family name (PFN) | Windows derives it from the package name and publisher. Compare the installed PFN with the intended Store product when troubleshooting. |
| Package SID | Telegram's WNS credentials page. Use the `ms-app://S-1-15-2-…` form. Add the prefix once if Partner Center shows only the SID. |
| WNS client secret **Value** | The sender configuration, such as Telegram's WNS settings or your backend secret store. The test script can read it from a secure prompt. |
| Telegram `api_id` and `api_hash` | The client's TDLib configuration. |
| WNS channel URI | Windows creates it on the device for the installed package. The client registers it with its sender, through TDLib in Khoilegram. Treat it as sensitive and preserve the complete URL. |

You can use one code-signing certificate for sideload packages whose manifest publishers match its subject. Give each app the package name from its own Store product. With a different package name, two apps signed by the same publisher still have different PFNs and use their own WNS Package SIDs and sender credentials. If the Store product specifies a different publisher, use a certificate whose subject matches that publisher for the signed sideload build. [Package identity and family names](https://learn.microsoft.com/en-us/windows/apps/desktop/modernize/package-identity-overview) · [Package signing certificates](https://learn.microsoft.com/en-us/windows/msix/package/create-certificate-package-signing)

Microsoft documents the legacy flow in the [WNS overview](https://learn.microsoft.com/en-us/windows/apps/design/shell/tiles-and-notifications/windows-push-notification-services--wns--overview), [Partner Center product management guide](https://learn.microsoft.com/en-us/windows/apps/publish/product-management-and-services), and [UWP WNS credential setup example](https://learn.microsoft.com/en-us/azure/notification-hubs/notification-hubs-windows-store-dotnet-get-started-wns-push-notification). Reserving the product identity and submitting a public Store release are separate steps. Khoilegram used its Store identity to test direct WNS delivery on a sideloaded build.

## 2. Configure the Telegram application

### Create your Telegram API application

1. If you do not yet have a Telegram account, install an [official Telegram app](https://telegram.org/apps), sign up with your mobile number, and make sure that app can receive Telegram messages.
2. On your PC, open [my.telegram.org](https://my.telegram.org/). Enter the phone number with its country code, such as `+<country code><number>`, and select **Next**. Retrieve the web sign-in code Telegram sends and enter it on the same page. Keep that code private.
3. Choose [API development tools](https://my.telegram.org/apps). If the page shows the new application form, enter your own **App title** and **Short name**, choose the appropriate platform if offered, and fill in any other required fields. Submit the form. If an application already appears for this number, use that application or sign in with the account that owns the API application you intend to configure.
4. Copy the numeric **App api_id** and **App api_hash**. In Khoilegram, put them in the local `src/Khoilegram/Constants.Secret.cs` file using the [configuration example in the ARM build guide](Unofficial-Telegram.md#arm-build). For another client, use its local TDLib configuration. Rebuild after changing the credentials.

### Save Microsoft WNS credentials in Telegram

1. Stay signed in and visit [Telegram WNS credentials](https://my.telegram.org/apps/wns_cred). You can also open the WNS entry under **App configuration** if Telegram shows it there.
2. Paste the Store product's **Package SID** into **WNS package SID**. If the copied value starts with `S-1-15-2-`, prepend `ms-app://`. Paste the Entra client's **Value** into **WNS client secret**, then select **Update**.
3. Reopen [App configuration](https://my.telegram.org/apps). Confirm that the expected SID appears in the WNS section. Verify the API ID on the same page is the one compiled into your test build.
4. If Telegram does not show the WNS form, confirm that you are signed in to the intended account and that its API application already exists. The direct WNS test can still validate Microsoft delivery while you resolve access to the Telegram form.

See [How to obtain a Telegram API ID](https://core.telegram.org/api/obtaining_api_id/), [Telegram push notifications](https://core.telegram.org/api/push-updates), and [`account.registerDevice`](https://core.telegram.org/method/account.registerDevice). The Telegram token type for WNS is `8`. Khoilegram uses TDLib's [`deviceTokenWindowsPush`](https://core.telegram.org/tdlib/docs/classtd_1_1td__api_1_1device_token_windows_push.html) through [`registerDevice`](https://core.telegram.org/tdlib/docs/classtd_1_1td__api_1_1register_device.html).

Never put the WNS client secret, Telegram API hash, or a device channel URI in issue reports, screenshots, or source control. A WNS secret belongs in Telegram's configuration or in a local secret store for testing, outside the client package. If a WNS secret is shared accidentally, replace it in Entra and update Telegram's configuration.

## 3. Build, install, and register the device

### Build the Khoilegram release

Install Visual Studio 2022 Build Tools with UWP support, the ARM v143 C++ toolset, and Windows SDK `10.0.19041.0`. The workspace uses prebuilt ARM versions of TDLib, the TgCalls bridge, and FFmpeg in `Khoilegram\Build\dependencies`. [ARM build prerequisites](Unofficial-Telegram.md#arm-build)

The default `Package.appxmanifest` uses the WNS-associated Store identity `Khoilek4.KhoilegramMobile`. The publisher is `CN=92E57BDE-DE29-4BE7-9861-14E4F077B568`. The matching development signing certificate is stored with its private key in `Cert:\CurrentUser\My`. Use the manifest's `Version` field to advance the release version.

From the `Khoilegram` directory, run the release build:

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File .\Build-Mobile.ps1
```

The script produces `Khoilegram_<version>_arm.appxbundle` in the `Khoilegram` directory. It verifies the bundle and inner ARM package identities, manifest entry for the native WNS task, required native binaries, and package signature. Use `-CompileOnly` for a C# and XAML compile check during development. The signed phone package requires the full Release ARM build.

For a shareable release, place the bundle, the public `.cer`, all four ARM dependency packages from the matching build output under `Dependencies/arm`, installation instructions, and SHA-256 checksums in the versioned release folder. Export the public certificate with `Export-Certificate` and verify the signed bundle with SignTool on a PC that trusts its signer. The `.7` release ZIP uses this layout.

### Implement the receiver in a UWP client

1. Request background execution access and register a `PushNotificationTrigger`. For an out-of-process task, declare the matching entry point and push notification task in the package manifest. Khoilegram uses `Unigram.Native.Tasks.NotificationTask` and registers the toast action trigger separately for actions such as quick reply.
2. Call `PushNotificationChannelManager.CreatePushNotificationChannelForApplicationAsync()`. After the Telegram session is ready, pass the full channel URI to TDLib using `RegisterDevice(new DeviceTokenWindowsPush(channelUri), otherUserIds)`. For a single account, use an empty list of other users. Save the returned receiver ID against the owning local session, and refresh the registration when the URI changes or the registration is stale.
3. In the background task, take a deferral while processing the raw notification. Resolve the receiver to the correct session. For the Telegram payload variants your client handles through TDLib, use its push APIs. Hand the toast to Windows and complete the deferral on success and on failure. Preserve chat mute and preview privacy rules in this path.
4. For a service you operate, send the channel URI from the client to your authenticated backend. The backend requests a WNS access token with the Package SID and client secret, then sends a notification to the registered channel when an authorized event arrives. Preserve the sender credentials on the backend and use the channel URI exactly as Windows supplied it. [Authenticate and send through WNS](https://learn.microsoft.com/en-us/windows/apps/design/shell/tiles-and-notifications/windows-push-notification-services--wns--overview)

See [receiving raw push notifications](https://learn.microsoft.com/en-us/windows/apps/design/shell/tiles-and-notifications/raw-notification-overview), [creating a UWP push channel](https://learn.microsoft.com/en-us/uwp/api/windows.networking.pushnotifications.pushnotificationchannelmanager.createpushnotificationchannelforapplicationasync), and [TDLib push processing](https://core.telegram.org/tdlib/docs/classtd_1_1td__api_1_1process_push_notification.html).

### Install and check device registration

1. For another UWP project, use **Publish → Associate App with the Store** in Visual Studio if available, or set **Identity Name** and **Publisher** to the exact values in **Product identity**. Build **Release / ARM** and verify the signature using `signtool verify /pa /v "<path-to-package>"` on a PC that trusts the signer. To update an installed app in place, keep its package family and increase the version.
2. On Windows 10 Mobile, open **Settings → Update & security → For developers** and enable **Developer mode** and **Device Portal**. Connect over USB at `http://127.0.0.1:10080` or use the address shown on the phone. Complete any pairing prompt. Under **Apps**, install the signed bundle with its ARM dependencies. If the phone requires signer trust, use the package's public `.cer` and the device certificate installation flow. [Windows Device Portal for Mobile](https://learn.microsoft.com/en-us/previous-versions/windows/uwp/debug-test-perf/device-portal-mobile)
3. Launch the app and sign in to Telegram. Make sure Windows permits notifications and background activity for it. In Khoilegram, open **Settings**, tap the version row ten times, and find **Push Notification Diagnostics**. In Device Portal, browse the app's local storage to `LocalState\Diagnostics\push-diagnostics.txt`.
4. Look for these events after setup:

   - `background.task.registered` with `name=NotificationTask` and `trigger=PushNotificationTrigger`
   - `wns.channel.created`
   - `tdlib.register_device.result` with `result=success` and `mapping_persisted=True`

If the app logs `retry_cooldown`, use the `retry_after` timestamp to tell when registration can run again. Bring the app to the foreground after that time if it was suspended. Registration success confirms that Telegram accepted the device channel.

See [Packaging UWP apps](https://learn.microsoft.com/en-us/windows/msix/package/packaging-uwp-apps), [SignTool](https://learn.microsoft.com/en-us/windows/win32/seccrypto/signtool), and [Windows Device Portal file and package APIs](https://learn.microsoft.com/en-us/windows/uwp/debug-test-perf/device-portal-api-core).

## 4. Test a real Telegram push

1. Leave Khoilegram signed in, press **Start** to put it in the background, and leave the phone connected to the network.
2. From another Telegram account on another device, send a distinctive text message to a chat whose notifications are enabled. Leave it unread on other sessions while testing.
3. Confirm that the toast shows that sender and message. In the log, look for `native.task.run`, `native.raw.received`, and `native.toast.submitted` (or `native.notification.displayed` on older builds). Compare the first receive timestamp with the toast submission timestamp to measure app processing time. If a payload has a server timestamp, `server_age_seconds` estimates its age on arrival and depends on the phone's clock.

The avatar in the toast comes from the device cache. Open the conversation first if you want to verify its avatar. **Settings → Notifications → Live Tile** controls Start tile content separately from toast notifications.

## 5. Isolate problems with a direct WNS test

Run the WNS test script from the `Khoilegram\Source` directory. It prompts for the WNS client secret without echoing it. [Test-WnsPush.ps1](../build/wns/Test-WnsPush.ps1)

```powershell
.\build\wns\Test-WnsPush.ps1 -PackageSid 'ms-app://S-1-15-2-…' -AuthOnly
```

For a delivery test, open **Push Notification Diagnostics → Save WNS channel URI** (called **Copy WNS channel URI** in older builds), then put the app in the background. The app copies the URI and saves it to `LocalState\Diagnostics\wns-channel.txt`. Copy the complete value into the script's prompt or retrieve the file privately through Device Portal if your clipboard truncates it.

```powershell
.\build\wns\Test-WnsPush.ps1 -PackageSid 'ms-app://S-1-15-2-…'
```

The default sends raw WNS data with the test text **Direct push reached this phone**. Use `-Toast` to test Windows toast delivery directly. Remove the exported channel file after testing. Run the separate real-message test to exercise Telegram's sender and device registration.

| What you see | What to check |
| --- | --- |
| WNS authentication fails | Verify the Package SID, the secret **Value**, and the secret's expiration. |
| WNS returns HTTP `403` | Verify that the sender's Package SID and secret belong to the Store identity that issued the receiving channel. Compare the installed package family with the WNS product. |
| WNS returns HTTP `410` | Reopen the app to obtain and register a current channel, then replace the expired channel in the sender's records. |
| Telegram registration fails or retries | Check the API ID, the Telegram WNS credentials, and the full HTTPS channel URI. Read the latest error and retry timestamp in the push log. |
| TDLib registration succeeds, but a new package family receives no push | Compare the installed **Name** and **Publisher** with the Store product whose SID and secret are configured in Telegram. Open the intended edition before testing and use its own diagnostics. |
| WNS accepts the raw test, but the app logs no receipt | Check Windows notification settings, background permissions, connectivity, and the registered `PushNotificationTrigger`. Read the WNS device and delivery status headers. |
| A direct raw test shows a toast, but a Telegram message does not | Check the Telegram API ID and its saved WNS credentials, confirm registration succeeded, and test a chat with notifications enabled. If it persists, gather a redacted log and test timestamps before reporting the Telegram delivery issue. |
| The app logs raw receipt, but no toast appears | Check the subsequent log events for suppression, payload parsing, and toast errors. |
| The toast appears without an avatar | Check `native.toast.picture` for the cache result. The app can show the message before an avatar is available. |

Read [WNS request and response headers](https://learn.microsoft.com/en-us/windows/apps/design/shell/tiles-and-notifications/push-request-response-headers), [Microsoft's WNS troubleshooting guide](https://learn.microsoft.com/en-us/windows/apps/develop/notifications/push-notifications/troubleshoot-notifications), and the [UWP toast action schema](https://learn.microsoft.com/en-us/uwp/schemas/tiles/toastschema/element-action).

### Renew the WNS secret

Before expiry, create a new secret in the same linked registration and update the **Value** in Telegram's WNS settings or your sender's secret store. Confirm direct WNS authentication and real background delivery with the new value, then revoke the previous secret. Existing Khoilegram installations can use a renewed sender secret through Telegram with the same Package SID. Record the new expiry in the secret store. [Microsoft Entra client secret management](https://learn.microsoft.com/en-us/entra/identity-platform/how-to-add-credentials)

## Worked example with Khoilegram

Use the values from your own product and Telegram application when following this example.

1. **Register the Store product.** We opened the Store developer account, reserved the mobile app name, and copied the package identity and Package SID from **Product identity**. The X3 test packages use that identity and a matching signing certificate so the builds update the same installed app family.
2. **Get access to the linked Microsoft registration.** The **WNS/MPNS** link initially opened an access-denied page in Entra. We created the directory through Partner Center on December 16, 2026, and confirmed its association by 2:00 p.m. Vietnam time (07:00 UTC). The work-account form showed a tax-number step. The account type, selected country or region, payment-card requirement, and age of the personal Outlook account were not verified in the setup record. The tenant administrator invited the original personal Outlook account as a guest. We accepted the invitation and reopened the product's linked registration with that original account. Once **Certificates & secrets** opened, we created a WNS secret and saved its **Value** privately.
3. **Configure the Telegram side.** On the Telegram API application used by the build, we entered the Store Package SID with the `ms-app://` prefix and the WNS client secret **Value**, saved the form, and confirmed that the SID appeared on App configuration.
4. **Install the ARM32 test build and log in.** The app registered a Windows push background task and obtained a channel URI. The first TDLib registration returned error `400`. Reopening the app before its logged `retry_after` time produced `retry_cooldown`. After the cooldown, opening the app led to `tdlib.register_device.result` with `result=success` and `mapping_persisted=True`. This confirmed device registration, separate from whether a particular push arrived.
5. **Test Microsoft delivery directly.** We exported the complete channel URI through the app's diagnostics because the clipboard copy was truncated, fetched the file privately through Device Portal, and used the WNS test script. WNS reported the device connected and accepted the raw push. The phone's log showed the background task receiving it and submitting a toast. The exported URI file was removed after the test.
6. **Test Telegram delivery separately.** We left the app in the background and sent a message from a second Telegram account. Early attempts had no raw Telegram receipt in the device log even though the direct WNS probe worked. A later log showed a real push mapped to the signed-in session with type `READ_HISTORY` and `mute=1`. That event confirms Telegram can reach the background task and is silent by design. For the visible toast check, compare the sender and text with the real message so the script's test toast cannot be mistaken for Telegram delivery.
7. **Keep the production path simple.** Khoilegram 2027.1.0.3 removes the temporary 15-minute polling task and cleans up old registrations on startup. After the in-place update, the X3 remained signed in and logged successful Telegram device registration and a new Windows push task. Message toasts use a cached sender or chat avatar when available, and **Settings → Notifications → Live Tile** can turn Start tile content off independently. The toast diagnostics record when the app receives the raw push and when it submits the toast to Windows.
8. **Check package identity after every packaging change.** Version `2027.1.0.6` used the `Khoile.Khoilegram` package with publisher `CN=Khoile`. On the Lenovo 503LV it created a WNS channel and TDLib accepted registration. Its log showed zero raw pushes and zero background toasts during the observed sessions. The credentials configured in Telegram belonged to the Store product's package family.
9. **Release with the WNS-associated identity.** Version `2027.1.0.7` restored the Store identity `Khoilek4.KhoilegramMobile` and its matching signing certificate. It registered its channel successfully on the Lenovo 503LV. The tester confirmed a notification appeared during the background test. Device Portal returned HTTP `404` when fetching the post-test log, so that toast was confirmed by the tester.
