<#
.SYNOPSIS
Sends one Telegram-shaped raw WNS notification directly to a device, bypassing Telegram.

.DESCRIPTION
Separates "Telegram is not sending" from "Microsoft/app is not delivering":
  1. Authenticates to WNS with the Partner Center Package SID and client secret.
     Failure here means those credentials are invalid, so Telegram cannot use them either.
  2. Optionally POSTs a raw notification to the channel URI copied from
     Settings > Diagnostics > Copy WNS channel URI.
     X-WNS-Status=received plus native.task.run/native.raw.received in
     push-diagnostics.txt confirms direct WNS delivery to the background task.
     Telegram registration and delivery are separate checks.

The client secret is read with a secure prompt or supplied as a SecureString.
This script never prints the secret or writes it to disk.
The access token and channel URI are not printed.

X-WNS-Status=dropped with X-WNS-DeviceConnectionStatus=connected means the phone
was online but Windows refused the raw push for this app (notifications or
background activity disabled for the app, battery saver, or no registered push
background task). disconnected means the phone was not connected to WNS.

Use -Toast to send a visible toast instead of a raw push; if the toast appears
while raw pushes are dropped, WNS can reach the phone and the problem is raw/
background-task delivery on the device.

Use -ValidateOnly to check the arguments and optional APPX identity locally.
Use -AuthOnly to check the WNS credentials without sending a push.

.EXAMPLE
.\Test-WnsPush.ps1 -PackageSid 'ms-app://s-1-15-2-...' -AuthOnly
.\Test-WnsPush.ps1 -PackageSid 'ms-app://s-1-15-2-...' -ChannelUri (Get-Clipboard)
.\Test-WnsPush.ps1 -PackageSid 'ms-app://s-1-15-2-...' -Toast
#>
[CmdletBinding()]
param(
    [Parameter(Mandatory = $true)]
    [string]$PackageSid,

    [string]$ChannelUri,

    [switch]$Toast,
    [switch]$AuthOnly,
    [switch]$ValidateOnly,
    [SecureString]$ClientSecret,
    [string]$AppxPath,
    [string]$ExpectedIdentityName,
    [string]$ExpectedPublisher
)

$ErrorActionPreference = 'Stop'
[Net.ServicePointManager]::SecurityProtocol = [Net.SecurityProtocolType]::Tls12

$PackageSid = $PackageSid.Trim()
if ($PackageSid -match '^s-1-15-2-') {
    $PackageSid = "ms-app://$PackageSid"
}
if ($PackageSid -notmatch '^ms-app://s-1-15-2-(?:[0-9]+-)*[0-9]+$') {
    throw 'Use the Package SID from Partner Center. The ms-app:// prefix is optional.'
}

if ($AppxPath -or $ExpectedIdentityName -or $ExpectedPublisher) {
    if (!$AppxPath -or !$ExpectedIdentityName -or !$ExpectedPublisher) {
        throw 'Supply AppxPath, ExpectedIdentityName, and ExpectedPublisher together.'
    }
    Add-Type -AssemblyName System.IO.Compression.FileSystem
    $package = (Get-Item -LiteralPath $AppxPath).FullName
    $archive = [IO.Compression.ZipFile]::OpenRead($package)
    try {
        $entry = $archive.GetEntry('AppxManifest.xml')
        if ($null -eq $entry) { throw 'AppxManifest.xml is missing from the package.' }
        $reader = [IO.StreamReader]::new($entry.Open())
        try { [xml]$manifest = $reader.ReadToEnd() } finally { $reader.Dispose() }
        $identity = $manifest.Package.Identity
        if ($identity.Name -cne $ExpectedIdentityName -or $identity.Publisher -cne $ExpectedPublisher) {
            throw "APPX identity mismatch. Manifest Name='$($identity.Name)', Publisher='$($identity.Publisher)'."
        }
        Write-Host "APPX identity matches. Version=$($identity.Version); architecture=$($identity.ProcessorArchitecture)."
    }
    finally {
        $archive.Dispose()
    }
}

if (!$AuthOnly -and !$ValidateOnly -and !$ChannelUri) {
    $ChannelUri = Read-Host 'Channel URI from Settings > Diagnostics (leave blank to authenticate only)'
}

$channel = $null
if ($ChannelUri) {
    if (![Uri]::TryCreate($ChannelUri.Trim(), [UriKind]::Absolute, [ref]$channel) -or
        $channel.Scheme -ne 'https' -or !$channel.IsDefaultPort -or $channel.UserInfo -or $channel.Fragment -or
        $channel.DnsSafeHost -notmatch '^[a-z0-9.-]+\.notify\.windows\.com$') {
        throw 'Use the HTTPS WNS channel URI copied from the app.'
    }
}

if ($ValidateOnly) {
    Write-Host 'Local validation passed. No credentials requested and no push sent.'
    return
}

if ($null -eq $ClientSecret) {
    $ClientSecret = Read-Host -AsSecureString 'Client secret'
}
$bstr = [Runtime.InteropServices.Marshal]::SecureStringToBSTR($ClientSecret)
try {
    $secret = [Runtime.InteropServices.Marshal]::PtrToStringBSTR($bstr)
}
finally {
    [Runtime.InteropServices.Marshal]::ZeroFreeBSTR($bstr)
}

$body = 'grant_type=client_credentials' +
    '&client_id=' + [Uri]::EscapeDataString($PackageSid) +
    '&client_secret=' + [Uri]::EscapeDataString($secret) +
    '&scope=notify.windows.com'
$secret = $null

try {
    $auth = Invoke-RestMethod -Method Post -Uri 'https://login.live.com/accesstoken.srf' -ContentType 'application/x-www-form-urlencoded' -Body $body -TimeoutSec 20 -MaximumRedirection 0
    if (!$auth.access_token) { throw 'No access token returned.' }
}
catch {
    $status = if ($_.Exception.Response) { [int]$_.Exception.Response.StatusCode } else { 'none' }
    Write-Host "WNS authentication failed (HTTP $status). Check the network and the Partner Center credentials." -ForegroundColor Red
    exit 1
}
finally {
    $body = $null
}

Write-Host "WNS authentication: OK (token_type=$($auth.token_type)). These credentials are valid." -ForegroundColor Green

if ($AuthOnly -or $null -eq $channel) {
    Write-Host 'Delivery test skipped.'
    return
}

if ($Toast) {
    $payload = '<toast><visual><binding template="ToastGeneric"><text>WNS delivery test</text><text>Direct toast reached this phone</text></binding></visual></toast>'
}
else {
    $payload = @{
        data = @{
            loc_key  = 'MESSAGE_TEXT'
            loc_args = @('WNS delivery test', 'Direct push reached this phone')
            custom   = @{}
        }
        date = [DateTimeOffset]::UtcNow.ToUnixTimeSeconds()
    } | ConvertTo-Json -Depth 5 -Compress
}

$headers = @{
    'Authorization' = "Bearer $($auth.access_token)"
    'X-WNS-Type'    = if ($Toast) { 'wns/toast' } else { 'wns/raw' }
    'X-WNS-RequestForStatus' = 'true'
}
$contentType = if ($Toast) { 'text/xml' } else { 'application/octet-stream' }

try {
    $response = Invoke-WebRequest -Method Post -Uri $channel -Headers $headers -ContentType $contentType -Body ([Text.Encoding]::UTF8.GetBytes($payload)) -UseBasicParsing -TimeoutSec 20 -MaximumRedirection 0
    $wnsStatus = "$($response.Headers['X-WNS-Status'])"
    $connection = "$($response.Headers['X-WNS-DeviceConnectionStatus'])"
    Write-Host "WNS delivery ($($headers['X-WNS-Type'])): HTTP $([int]$response.StatusCode); X-WNS-Status=$wnsStatus; X-WNS-DeviceConnectionStatus=$connection; X-WNS-Msg-ID=$($response.Headers['X-WNS-Msg-ID'])" -ForegroundColor Green
    if ($wnsStatus -eq 'dropped' -and $connection -eq 'connected') {
        Write-Host 'The phone is connected, but Windows refused this notification for the app. Check app notifications, background app permission and battery saver on the phone.' -ForegroundColor Yellow
    }
    elseif ($connection -match 'disconnected') {
        Write-Host 'The phone is not connected to WNS right now. Wake it, confirm data/Wi-Fi, and retry.' -ForegroundColor Yellow
    }
    elseif ($Toast) {
        Write-Host 'Check whether the "WNS delivery test" toast appeared on the phone.'
    }
    else {
        Write-Host 'Now check push-diagnostics.txt on the phone for native.task.run and native.raw.received.'
    }
}
catch {
    $r = $_.Exception.Response
    $status = if ($r) { [int]$r.StatusCode } else { 'none' }
    Write-Host "WNS delivery failed (HTTP $status)." -ForegroundColor Red
    if ($status -eq 401) {
        Write-Host 'HTTP 401: the access token was rejected for this channel.'
    }
    elseif ($status -eq 403) {
        Write-Host 'HTTP 403: the channel belongs to a different package than this Package SID.'
    }
    elseif ($status -eq 404 -or $status -eq 410) {
        Write-Host 'HTTP 404/410: the channel URI is invalid or expired; reopen the app and copy it again.'
    }
    exit 1
}
