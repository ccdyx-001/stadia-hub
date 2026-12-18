# Stadia Hub — elevated handshake-path repair (scope: the 192.168.137.0/24
# hotspot subnet only). Adds explicit inbound allow rules for the ports the
# Stadia controller needs (DNS 53, SNTP 123, HTTP/HTTPS 80/443/8008 and the
# first WebRTC UDP pair 40000-40005) and sets the hotspot adapter's own DNS
# server to 192.168.137.1 so Windows ICS can advertise it via DHCP option 6.
# It does NOT change global DNS, the WLAN adapter, proxy settings or firewall
# defaults. Every action is logged; nothing is written outside StadiaHub logs.
$ErrorActionPreference = 'Stop'
$logDir = Join-Path $env:LOCALAPPDATA 'StadiaHub\logs'
$log = Join-Path $logDir 'repair-handshake.log'
New-Item -ItemType Directory -Path $logDir -Force | Out-Null
function Write-Log([string]$Message) {
    try { Add-Content -LiteralPath $log -Value ("[{0}] {1}" -f (Get-Date -Format 's'), $Message) -Encoding UTF8 } catch {}
}
try {
    $identity = [Security.Principal.WindowsIdentity]::GetCurrent()
    $principal = [Security.Principal.WindowsPrincipal]$identity
    Write-Log ("START user=" + $identity.Name + " admin=" + $principal.IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator))
    if (-not $principal.IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)) { throw 'Not elevated' }

    $hot = Get-NetIPAddress -AddressFamily IPv4 -ErrorAction SilentlyContinue | Where-Object { $_.IPAddress -eq '192.168.137.1' } | Select-Object -First 1
    if ($null -eq $hot) { throw 'Hotspot IP 192.168.137.1 not found' }
    $idx = $hot.InterfaceIndex
    Write-Log ("hotspot interface index=" + $idx + " alias=" + $hot.InterfaceAlias)

    $rules = @(
        @{ Name = 'StadiaHub Handshake - DNS UDP 53'; Proto = 'UDP'; Port = '53' },
        @{ Name = 'StadiaHub Handshake - SNTP UDP 123'; Proto = 'UDP'; Port = '123' },
        @{ Name = 'StadiaHub Handshake - WebRTC UDP 40000-40005'; Proto = 'UDP'; Port = '40000-40005' },
        @{ Name = 'StadiaHub Handshake - HTTP HTTPS TCP'; Proto = 'TCP'; Port = @('80','443','8008') }
    )
    foreach ($r in $rules) {
        Get-NetFirewallRule -DisplayName $r.Name -ErrorAction SilentlyContinue | Remove-NetFirewallRule -ErrorAction SilentlyContinue
        New-NetFirewallRule -DisplayName $r.Name -Direction Inbound -Action Allow -Enabled True -Profile Any `
            -Protocol $r.Proto -LocalPort $r.Port -RemoteAddress '192.168.137.0/24' | Out-Null
        Write-Log ("rule added: " + $r.Name + " proto=" + $r.Proto + " port=" + ($r.Port -join ',') + " remote=192.168.137.0/24 profile=Any")
    }

    Set-DnsClientServerAddress -InterfaceIndex $idx -ServerAddresses @('192.168.137.1')
    $dns = (Get-DnsClientServerAddress -InterfaceIndex $idx -AddressFamily IPv4).ServerAddresses -join ','
    Write-Log ("hotspot adapter DNS set to: " + $dns)
    Write-Log 'OK'
    exit 0
} catch {
    Write-Log ("ERROR " + $_.Exception.Message)
    exit 1
}
