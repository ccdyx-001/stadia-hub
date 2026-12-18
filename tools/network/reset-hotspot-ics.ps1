# Stadia Hub — reset unstable Windows tethering state after handshake-path tests.
# - restores the hotspot adapter DNS setting to automatic (removes our static
#   192.168.137.1 which made tethering flap On/InTransition/Off)
# - recycles the Windows Mobile Hotspot service (icssvc) and ICS (SharedAccess)
# It does NOT touch WLAN, proxy, credentials or the receiver process.
$ErrorActionPreference = 'Continue'
$logDir = Join-Path $env:LOCALAPPDATA 'StadiaHub\logs'
$log = Join-Path $logDir 'reset-hotspot-ics.log'
New-Item -ItemType Directory -Path $logDir -Force | Out-Null
function Write-Log([string]$m) { try { Add-Content -LiteralPath $log -Value ("[{0}] {1}" -f (Get-Date -Format 's'), $m) -Encoding UTF8 } catch {} }
try {
    $identity = [Security.Principal.WindowsIdentity]::GetCurrent()
    $principal = [Security.Principal.WindowsPrincipal]$identity
    if (-not $principal.IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)) { throw 'Not elevated' }
    # The hotspot may be Off when start-wireless calls us (so 192.168.137.1 has
    # no IP yet). Locate the Wi-Fi Direct adapter by description in that case;
    # if Windows has removed it, still restart icssvc — the escalated service
    # reset is the part that refreshes client DNS.
    $hot = Get-NetIPAddress -AddressFamily IPv4 -ErrorAction SilentlyContinue | Where-Object { $_.IPAddress -eq '192.168.137.1' } | Select-Object -First 1
    $idx = $null
    $adapterName = ''
    if ($null -ne $hot) {
        $idx = $hot.InterfaceIndex
        $adapterName = $hot.InterfaceAlias
    } else {
        $adapter = Get-NetAdapter -ErrorAction SilentlyContinue | Where-Object { $_.InterfaceDescription -match 'Wi-Fi Direct Virtual Adapter' -and $_.Status -ne 'Disabled' } | Sort-Object ifIndex | Select-Object -First 1
        if ($null -ne $adapter) { $idx = $adapter.ifIndex; $adapterName = $adapter.Name }
    }
    Write-Log ("START iface=" + $(if ($null -ne $idx) { $idx } else { 'none' }) + " alias=" + $adapterName)
    if ($null -ne $idx) {
        try {
            Set-DnsClientServerAddress -InterfaceIndex $idx -ResetServerAddresses -ErrorAction Stop
            $dns = (Get-DnsClientServerAddress -InterfaceIndex $idx -AddressFamily IPv4).ServerAddresses -join ','
            Write-Log ("hotspot adapter DNS reset -> [" + $dns + "]")
        } catch { Write-Log ("DNS reset warning: " + $_.Exception.Message) }
    } else {
        Write-Log 'hotspot adapter absent (hotspot Off); skip adapter DNS reset, still restart icssvc'
    }
    foreach ($svc in 'icssvc', 'SharedAccess') {
        $svcObj = Get-Service $svc -ErrorAction SilentlyContinue
        Write-Log ("before " + $svc + "=" + $svcObj.Status)
    }
    try { Stop-Service icssvc -Force -ErrorAction SilentlyContinue; Write-Log 'icssvc stopped' } catch { Write-Log ("icssvc stop warn: " + $_.Exception.Message) }
    Start-Sleep -Seconds 2
    try { Restart-Service SharedAccess -Force -ErrorAction Stop; Write-Log 'SharedAccess restarted' } catch { Write-Log ("SharedAccess restart warn: " + $_.Exception.Message) }
    Start-Sleep -Seconds 2
    try { Start-Service icssvc -ErrorAction SilentlyContinue; Write-Log 'icssvc started' } catch { Write-Log ("icssvc start warn: " + $_.Exception.Message) }
    foreach ($svc in 'icssvc', 'SharedAccess') {
        $svcObj = Get-Service $svc -ErrorAction SilentlyContinue
        Write-Log ("after " + $svc + "=" + $svcObj.Status)
    }
    Write-Log 'OK'
    exit 0
} catch {
    Write-Log ("ERROR " + $_.Exception.Message)
    exit 1
}
