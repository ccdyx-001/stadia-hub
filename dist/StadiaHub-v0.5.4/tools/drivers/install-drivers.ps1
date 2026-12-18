param(
    [Parameter(Mandatory = $true)][string]$RuntimeRoot,
    [Parameter(Mandatory = $true)][string]$ResultPath,
    [string]$InstallersRoot = ''
)

# Stadia Hub managed driver bootstrap (elevated helper).
# Unlike the legacy deployment script this helper does NOT register logon
# autostart, create desktop shortcuts, or start any Stadia processes.
# It only installs missing drivers and configures HidHide for the runtime.
$ErrorActionPreference = 'Stop'
$logPath = "$ResultPath.log"
$startedAt = (Get-Date).ToString('o')
$steps = New-Object System.Collections.ArrayList
$script:result = [ordered]@{
    startedAt = $startedAt
    finishedAt = $null
    ok = $false
    alreadyInstalled = $false
    needsReboot = $false
    needsElevation = $false
    message = ''
    missingBefore = @()
    missingAfter = @()
    steps = @()
}

function Log([string]$Message) {
    try {
        $dir = Split-Path -Parent $logPath
        if ($dir -and -not (Test-Path -LiteralPath $dir)) { New-Item -ItemType Directory -Path $dir -Force | Out-Null }
        Add-Content -LiteralPath $logPath -Value ("[{0}] {1}" -f (Get-Date).ToString('HH:mm:ss'), $Message) -Encoding UTF8
    } catch {}
}

function Write-Result {
    try {
        $script:result.finishedAt = (Get-Date).ToString('o')
        $script:result.steps = @($steps.ToArray())
        $json = $script:result | ConvertTo-Json -Depth 8
        $dir = Split-Path -Parent $ResultPath
        if ($dir -and -not (Test-Path -LiteralPath $dir)) { New-Item -ItemType Directory -Path $dir -Force | Out-Null }
        [System.IO.File]::WriteAllText($ResultPath, $json, (New-Object System.Text.UTF8Encoding($false)))
    } catch {
        Log ("Failed to write result JSON: " + $_.Exception.Message)
    }
}

function Test-Admin {
    try {
        $id = [Security.Principal.WindowsIdentity]::GetCurrent()
        $pr = New-Object Security.Principal.WindowsPrincipal($id)
        return $pr.IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)
    } catch { return $false }
}

function Test-Vigem {
    return (Test-Path -LiteralPath (Join-Path $env:SystemRoot 'System32\drivers\ViGEmBus.sys')) -or (Test-Path 'HKLM:\SYSTEM\CurrentControlSet\Services\ViGEmBus')
}
function Test-HidHide {
    return (Test-Path -LiteralPath (Join-Path $env:SystemRoot 'System32\drivers\HidHide.sys')) -or (Test-Path 'HKLM:\SYSTEM\CurrentControlSet\Services\HidHide')
}
function Test-VbCable {
    return (Test-Path 'HKLM:\SOFTWARE\VB-Audio\Cable') -or (Test-Path 'HKLM:\SOFTWARE\WOW6432Node\VB-Audio\Cable') -or
        (Test-Path 'HKLM:\SYSTEM\CurrentControlSet\Services\VBAudioVBCable') -or
        (Test-Path 'HKLM:\SYSTEM\CurrentControlSet\Services\VBAudioVBCable_WDM') -or
        (Test-Path 'HKLM:\SYSTEM\CurrentControlSet\Services\VBAudioVBCable_New')
}
function Get-Missing {
    $missing = @()
    if (-not (Test-Vigem)) { $missing += 'ViGEmBus' }
    if (-not (Test-HidHide)) { $missing += 'HidHide' }
    if (-not (Test-VbCable)) { $missing += 'VB-CABLE' }
    return $missing
}

function Invoke-Installer([string]$Name, [string]$FilePath, [string[]]$Arguments) {
    Log ("Installing $Name -> $FilePath")
    if (-not (Test-Path -LiteralPath $FilePath)) {
        [void]$steps.Add([ordered]@{ name = $Name; ok = $false; exitCode = -1; note = 'installer missing' })
        Log ("MISSING installer: $FilePath")
        return $false
    }
    try {
        try { Unblock-File -LiteralPath $FilePath -ErrorAction SilentlyContinue } catch {}
        $p = Start-Process -FilePath $FilePath -ArgumentList $Arguments -WorkingDirectory (Split-Path -Parent $FilePath) -Wait -PassThru
        $code = [int]$p.ExitCode
        $ok = ($code -eq 0 -or $code -eq 3010 -or $code -eq 1641)
        if ($code -eq 3010 -or $code -eq 1641) { $script:result.needsReboot = $true }
        [void]$steps.Add([ordered]@{ name = $Name; ok = $ok; exitCode = $code; note = '' })
        Log ("$Name installer exit=$code ok=$ok")
        return $ok
    } catch {
        [void]$steps.Add([ordered]@{ name = $Name; ok = $false; exitCode = -2; note = $_.Exception.Message })
        Log ("$Name failed: " + $_.Exception.Message)
        return $false
    }
}

function Set-HidHideConfig {
    $cliCandidates = @()
    foreach ($base in @($env:ProgramFiles, ${env:ProgramW6432}, ${env:ProgramFiles(x86)})) {
        if ([string]::IsNullOrWhiteSpace($base)) { continue }
        $cliCandidates += (Join-Path $base 'Nefarius Software Solutions\HidHide\x64\HidHideCLI.exe')
        $cliCandidates += (Join-Path $base 'Nefarius Software Solutions\HidHide\HidHideCLI.exe')
    }
    $cli = $cliCandidates | Where-Object { $_ -and (Test-Path -LiteralPath $_) } | Select-Object -First 1
    if (-not $cli) {
        [void]$steps.Add([ordered]@{ name = 'HidHide whitelist'; ok = $false; exitCode = -1; note = 'HidHideCLI not found under Program Files' })
        return $false
    }
    $apps = New-Object System.Collections.Generic.List[string]
    $venv = Join-Path $RuntimeRoot '.venv\Scripts'
    foreach ($name in @('pythonw.exe', 'python.exe')) {
        $candidate = Join-Path $venv $name
        if (Test-Path -LiteralPath $candidate) { $apps.Add($candidate) }
    }
    # Portable runtime: runtime\python\python[w].exe (preferred by Hub when present).
    $portable = Join-Path $RuntimeRoot 'python'
    foreach ($name in @('pythonw.exe', 'python.exe')) {
        $candidate = Join-Path $portable $name
        if (Test-Path -LiteralPath $candidate) { $apps.Add($candidate) }
    }
    # Conda venvs are redirector shims; the real child opens HID from the base interpreter.
    $pyvenv = Join-Path $RuntimeRoot '.venv\pyvenv.cfg'
    if (Test-Path -LiteralPath $pyvenv) {
        $homeLine = Get-Content -LiteralPath $pyvenv -ErrorAction SilentlyContinue | Where-Object { $_ -match '^\s*home\s*=' } | Select-Object -First 1
        if ($homeLine) {
            $home = ($homeLine -split '=', 2)[1].Trim()
            foreach ($name in @('pythonw.exe', 'python.exe')) {
                $candidate = Join-Path $home $name
                if (Test-Path -LiteralPath $candidate) { $apps.Add($candidate) }
            }
        }
    }
    $whitelistOk = $true
    foreach ($app in ($apps | Select-Object -Unique)) {
        & $cli --app-reg $app | Out-Null
        if ($LASTEXITCODE -ne 0 -and $LASTEXITCODE -ne $null) { $whitelistOk = $false }
        Log ("HidHide whitelist: $app")
    }
    & $cli --cloak-on | Out-Null
    Log ("HidHide cloak exit=$LASTEXITCODE")

    $raw = @()
    try {
        $raw = @(Get-PnpDevice -PresentOnly -ErrorAction SilentlyContinue | Where-Object { $_.InstanceId -match '^HID\\VID_18D1&PID_9400' })
    } catch { Log ("Get-PnpDevice raw HID failed: " + $_.Exception.Message) }
    $hideOk = $raw.Count -gt 0
    foreach ($dev in $raw) {
        & $cli --dev-hide $dev.InstanceId | Out-Null
        if ($LASTEXITCODE -ne 0 -and $LASTEXITCODE -ne $null) { $hideOk = $false }
        Log ("HidHide device: " + $dev.InstanceId)
    }
    [void]$steps.Add([ordered]@{ name = 'HidHide whitelist + cloak + hide'; ok = ($whitelistOk -and $hideOk); exitCode = 0; note = "hidden=$($raw.Count)" })
    return ($whitelistOk -and $hideOk)
}

try {
    if ([string]::IsNullOrWhiteSpace($InstallersRoot)) { $InstallersRoot = Join-Path $RuntimeRoot 'drivers' }
    Log "Stadia Hub driver bootstrap start; RuntimeRoot=$RuntimeRoot; InstallersRoot=$InstallersRoot"
    $missing = @(Get-Missing)
    $script:result.missingBefore = $missing
    if ($missing.Count -eq 0) {
        $script:result.ok = $true
        $script:result.alreadyInstalled = $true
        $script:result.message = 'ViGEmBus / HidHide / VB-CABLE 均已安装，无需操作。'
        Write-Result
        exit 0
    }

    if (-not (Test-Admin)) {
        $script:result.needsElevation = $true
        $script:result.message = '需要管理员权限才能安装缺失的驱动。'
        Write-Result
        Log "Not elevated; aborting before install."
        exit 2
    }

    $allOk = $true
    if ($missing -contains 'ViGEmBus') {
        $vigem = Join-Path $InstallersRoot 'ViGEmBus\ViGEmBus_1.22.0_x64_x86_arm64.exe'
        if (-not (Invoke-Installer 'ViGEmBus 1.22.0' $vigem @('/exenoui', '/qn', '/norestart'))) { $allOk = $false }
    }
    if ($missing -contains 'VB-CABLE') {
        $vbcable = Join-Path $InstallersRoot 'VBCABLE\VBCABLE_Setup_x64.exe'
        if (-not (Invoke-Installer 'VB-CABLE' $vbcable @('-i', '-h'))) { $allOk = $false }
    }
    if ($missing -contains 'HidHide') {
        $hid = Join-Path $InstallersRoot 'HidHide\HidHide_1.5.230_x64.exe'
        if (-not (Invoke-Installer 'HidHide 1.5.230' $hid @('/quiet', '/norestart'))) { $allOk = $false }
    }

    Start-Sleep -Seconds 2
    $hidOk = Set-HidHideConfig
    $after = @(Get-Missing)
    $script:result.missingAfter = $after
    $script:result.ok = ($allOk -and ($after.Count -eq 0))
    if ($script:result.needsReboot) {
        $script:result.message = '驱动安装完成，Windows 提示需要重启后生效。'
    } elseif ($script:result.ok) {
        $script:result.message = if ($hidOk) { '驱动安装完成，HidHide 白名单已配置。' } else { '驱动安装完成，但 HidHide 白名单需要人工确认。' }
    } else {
        $script:result.message = '驱动安装未全部成功：' + ($after -join '、')
    }
    Write-Result
    if ($script:result.ok) { exit 0 } else { exit 2 }
} catch {
    $script:result.message = '驱动安装异常：' + $_.Exception.Message
    Log ("FATAL: " + $_.Exception.Message)
    Write-Result
    exit 2
}
