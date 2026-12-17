# Stadia Hub — catch the controller's fallback public DNS.
# Our DHCP probe showed Windows ICS advertises no DNS option (option 6), so the
# Stadia firmware may fall back to 8.8.8.8 (its known fallback) or another
# public resolver. Adding these /32 addresses to the hotspot adapter makes
# those packets local, so the already-listening stadiacast dns_sink on
# 0.0.0.0:53 can answer them (redirecting Google names to 192.168.137.1).
# This is scoped to the hotspot adapter and is reversible with -Remove.
param([switch]$Remove)
$ErrorActionPreference = 'Stop'
$logDir = Join-Path $env:LOCALAPPDATA 'StadiaHub\logs'
$log = Join-Path $logDir 'alias-fallback-dns.log'
New-Item -ItemType Directory -Path $logDir -Force | Out-Null
function Write-Log([string]$Message) {
    try { Add-Content -LiteralPath $log -Value ("[{0}] {1}" -f (Get-Date -Format 's'), $Message) -Encoding UTF8 } catch {}
}
try {
    $identity = [Security.Principal.WindowsIdentity]::GetCurrent()
    $principal = [Security.Principal.WindowsPrincipal]$identity
    if (-not $principal.IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)) { throw 'Not elevated' }
    $hot = Get-NetIPAddress -AddressFamily IPv4 -ErrorAction SilentlyContinue | Where-Object { $_.IPAddress -eq '192.168.137.1' } | Select-Object -First 1
    if ($null -eq $hot) { throw 'Hotspot IP 192.168.137.1 not found' }
    $idx = $hot.InterfaceIndex
    Write-Log ("START iface=" + $idx + " remove=" + [bool]$Remove)
    $dnsIps = @('8.8.8.8', '8.8.4.4', '1.1.1.1', '1.0.0.1')
    foreach ($ip in $dnsIps) {
        $existing = Get-NetIPAddress -InterfaceIndex $idx -AddressFamily IPv4 -IPAddress $ip -ErrorAction SilentlyContinue
        if ($Remove) {
            if ($existing) { Remove-NetIPAddress -InterfaceIndex $idx -IPAddress $ip -Confirm:$false -ErrorAction Stop; Write-Log ("removed " + $ip) }
            continue
        }
        if ($existing) { Write-Log ("exists " + $ip); continue }
        New-NetIPAddress -InterfaceIndex $idx -IPAddress $ip -PrefixLength 32 -SkipAsSource $true -ErrorAction Stop | Out-Null
        Write-Log ("added " + $ip + "/32 SkipAsSource")
    }
    Write-Log 'OK'
    exit 0
} catch {
    Write-Log ("ERROR " + $_.Exception.Message)
    exit 1
}
