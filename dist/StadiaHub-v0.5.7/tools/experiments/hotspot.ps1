param(
    [ValidateSet('status', 'start', 'stop', 'restart', 'configure', 'credentials')]
    [string]$Action = 'status',
    [switch]$PreserveBand,
    [string]$ProfileName,
    [string]$Ssid,
    [string]$Password
)

# Development-only diagnostic helper for the Windows Mobile Hotspot WinRT API.
# Run with Windows PowerShell 5.1 (powershell.exe), which exposes WinRT projections.
# The shipped Stadia Hub will call the equivalent API from its own backend.
$ErrorActionPreference = 'Stop'

[void][Windows.Networking.Connectivity.NetworkInformation, Windows.Networking.Connectivity, ContentType = WindowsRuntime]
[void][Windows.Networking.NetworkOperators.NetworkOperatorTetheringManager, Windows.Networking.NetworkOperators, ContentType = WindowsRuntime]
[void][Windows.Networking.NetworkOperators.TetheringWiFiBand, Windows.Networking.NetworkOperators, ContentType = WindowsRuntime]

function Get-PhysicalInternetProfile {
    # GetInternetConnectionProfile() may return a Clash/Mihomo TUN adapter while
    # a TUN proxy is active. Tethering must be created from the physical Wi-Fi
    # connection profile instead; otherwise StartTetheringAsync fails silently.
    $candidates = @(
        [Windows.Networking.Connectivity.NetworkInformation]::GetConnectionProfiles()
    ) | Where-Object {
        $_.GetNetworkConnectivityLevel().ToString() -eq 'InternetAccess' -and
        $_.NetworkAdapter.IanaInterfaceType -eq 71
    }
    if ($ProfileName) {
        $candidates = @($candidates | Where-Object { $_.ProfileName -eq $ProfileName })
    }
    return @($candidates | Select-Object -First 1)[0]
}

$profile = Get-PhysicalInternetProfile
if ($null -eq $profile) {
    throw 'No physical Wi-Fi Internet connection profile is available.'
}
$manager = [Windows.Networking.NetworkOperators.NetworkOperatorTetheringManager]::CreateFromConnectionProfile($profile)

if ($Action -eq 'credentials') {
    # Internal, backend-only action: stdout is consumed in-process by Stadia
    # Hub to provision the controller over BLE. Never log this output.
    $cfg = $manager.GetCurrentAccessPointConfiguration()
    [ordered]@{ ssid = $cfg.Ssid; passphrase = $cfg.Passphrase } | ConvertTo-Json -Compress
    exit 0
}

# Secrets may be supplied through the environment so they never appear on a
# command line. This is used by Stadia Hub's backend. Never print the value.
$incomingPassword = $null
if ($PSBoundParameters.ContainsKey('Password')) {
    $incomingPassword = $Password
} elseif (-not [string]::IsNullOrEmpty($env:STADIAHUB_HOTSPOT_PASSWORD)) {
    $incomingPassword = $env:STADIAHUB_HOTSPOT_PASSWORD
}

if ($Action -eq 'configure') {
    $cfg = $manager.GetCurrentAccessPointConfiguration()
    $changed = $false
    if ($PSBoundParameters.ContainsKey('Ssid')) {
        if ([string]::IsNullOrWhiteSpace($Ssid) -or $Ssid.Length -gt 32) {
            throw 'SSID must contain 1-32 characters.'
        }
        if ($cfg.Ssid -ne $Ssid) {
            $cfg.Ssid = $Ssid
            $changed = $true
        }
    }
    if (-not [string]::IsNullOrEmpty($incomingPassword)) {
        if ($incomingPassword.Length -lt 8 -or $incomingPassword.Length -gt 63) {
            throw 'WPA2 passphrase must contain 8-63 characters.'
        }
        $cfg.Passphrase = $incomingPassword
        $changed = $true
    }
    if (-not $PreserveBand -and $cfg.Band.ToString() -ne 'FiveGigahertz') {
        $cfg.Band = [Windows.Networking.NetworkOperators.TetheringWiFiBand]::FiveGigahertz
        $changed = $true
    }
    if ($changed) {
        [void]$manager.ConfigureAccessPointAsync($cfg)
        $deadline = (Get-Date).AddSeconds(15)
        do {
            Start-Sleep -Milliseconds 250
            $verify = $manager.GetCurrentAccessPointConfiguration()
            $ok = $verify.Band.ToString() -eq 'FiveGigahertz' -and
                  (-not $PSBoundParameters.ContainsKey('Ssid') -or $verify.Ssid -eq $Ssid)
        } while (-not $ok -and (Get-Date) -lt $deadline)
        if (-not $ok) { throw 'Timed out waiting for hotspot configuration to apply.' }
    }
    # Do not emit the passphrase. The action reports only non-secret state.
}

if ($Action -in @('stop', 'restart') -and $manager.TetheringOperationalState.ToString() -eq 'On') {
    [void]$manager.StopTetheringAsync()
    $deadline = (Get-Date).AddSeconds(20)
    while ($manager.TetheringOperationalState.ToString() -ne 'Off' -and (Get-Date) -lt $deadline) {
        Start-Sleep -Milliseconds 200
    }
    if ($manager.TetheringOperationalState.ToString() -ne 'Off') {
        throw 'Timed out waiting for hotspot to stop.'
    }
    Start-Sleep -Milliseconds 800
}

if ($Action -in @('start', 'restart')) {
    $config = $manager.GetCurrentAccessPointConfiguration()
    if (-not $PreserveBand) {
        $config.Band = [Windows.Networking.NetworkOperators.TetheringWiFiBand]::FiveGigahertz
        [void]$manager.ConfigureAccessPointAsync($config)
        Start-Sleep -Milliseconds 600
    }
    [void]$manager.StartTetheringAsync()
    $deadline = (Get-Date).AddSeconds(25)
    while ($manager.TetheringOperationalState.ToString() -ne 'On' -and (Get-Date) -lt $deadline) {
        Start-Sleep -Milliseconds 200
    }
    if ($manager.TetheringOperationalState.ToString() -ne 'On') {
        throw 'Timed out waiting for hotspot to start.'
    }
    Start-Sleep -Seconds 3
    $profile = Get-PhysicalInternetProfile
    $manager = [Windows.Networking.NetworkOperators.NetworkOperatorTetheringManager]::CreateFromConnectionProfile($profile)
}

$cfg = $manager.GetCurrentAccessPointConfiguration()
# Windows 10 19045 has no TetheringAuthenticationKind projection on the
# AccessPointConfiguration object: accessing it yields $null. Never call
# .ToString() on optional WinRT properties directly; Windows 11 may fill them,
# Windows 10 legitimately reports null. The backend does not consume
# `authentication`; it is diagnostic only.
$stateText = $null
if ($null -ne $manager.TetheringOperationalState) { $stateText = $manager.TetheringOperationalState.ToString() }
$bandText = $null
if ($null -ne $cfg.Band) { $bandText = $cfg.Band.ToString() }
$authText = $null
if ($null -ne $cfg.AuthenticationKind) { $authText = $cfg.AuthenticationKind.ToString() }
$result = [ordered]@{
    timestamp = (Get-Date).ToString('o')
    action = $Action
    profile = $profile.ProfileName
    state = $stateText
    clientCount = $manager.ClientCount
    ssid = $cfg.Ssid
    band = $bandText
    authentication = $authText
    passphrasePresent = -not [string]::IsNullOrEmpty($cfg.Passphrase)
}
$result | ConvertTo-Json -Compress
