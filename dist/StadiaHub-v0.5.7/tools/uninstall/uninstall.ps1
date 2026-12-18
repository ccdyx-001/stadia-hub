param(
    [switch]$DryRun,
    [string]$ReportPath = '',
    [string]$InstallDir = '',
    [string]$DataDir = '',
    [switch]$NoUi,
    [switch]$FilesOnlyTest,
    [switch]$TestUi
)

# Stadia Hub uninstaller. Runs elevated (launched by StadiaHubUninstall.exe).
# Dry-run scanning is read-only and may run without elevation:
#   powershell.exe -NoProfile -ExecutionPolicy Bypass -File uninstall.ps1 -DryRun -ReportPath plan.json
$ErrorActionPreference = 'Continue'
$script:LogPath = Join-Path $env:TEMP 'StadiaHub-Uninstall.log'
$script:UiLog = $null
$script:UiStatus = $null
$script:Form = $null
$script:LogBox = $null
$script:RebootRequired = $false
$script:Busy = $false
$script:Failures = New-Object System.Collections.ArrayList

function Write-Log {
    param([string]$Message, [string]$Tone = 'info')
    $line = ('[{0}] {1}' -f (Get-Date).ToString('HH:mm:ss'), $Message)
    try { Add-Content -LiteralPath $script:LogPath -Value $line -Encoding UTF8 } catch {}
    if ($null -ne $script:UiLog) {
        try {
            $script:UiLog.AppendText($line + [Environment]::NewLine)
            $script:UiLog.SelectionStart = $script:UiLog.TextLength
            $script:UiLog.ScrollToCaret()
            [System.Windows.Forms.Application]::DoEvents()
        } catch {}
    }
}

function Set-Status {
    param([string]$Text)
    if ($null -ne $script:UiStatus) {
        try { $script:UiStatus.Text = $Text; $script:UiStatus.Refresh(); [System.Windows.Forms.Application]::DoEvents() } catch {}
    }
    Write-Log $Text
}

function Add-Failure {
    param([string]$Text)
    [void]$script:Failures.Add($Text)
    Write-Log ('FAILED: ' + $Text) 'error'
}

function Test-IsAdmin {
    try {
        $id = [Security.Principal.WindowsIdentity]::GetCurrent()
        $p = New-Object Security.Principal.WindowsPrincipal($id)
        return $p.IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)
    } catch { return $false }
}

function Quote-Arg {
    param([string]$Value)
    if ($null -eq $Value) { return '""' }
    if ($Value -match '[\s"]') { return '"' + ($Value -replace '"', '\"') + '"' }
    return $Value
}

function Invoke-Capture {
    param([string]$File, [string[]]$Arguments = @(), [int]$TimeoutSec = 120, [string]$WorkingDirectory = '')
    $argLine = (@($Arguments) | ForEach-Object { Quote-Arg $_ }) -join ' '
    $outFile = [IO.Path]::GetTempFileName()
    $errFile = [IO.Path]::GetTempFileName()
    try {
        $params = @{
            FilePath = $File
            ArgumentList = $argLine
            PassThru = $true
            WindowStyle = 'Hidden'
            RedirectStandardOutput = $outFile
            RedirectStandardError = $errFile
        }
        if ($WorkingDirectory) { $params.WorkingDirectory = $WorkingDirectory }
        $p = Start-Process @params
        $timedOut = $false
        if (-not $p.WaitForExit($TimeoutSec * 1000)) {
            $timedOut = $true
            try { $p.Kill() } catch {}
        }
        $out = ''
        $err = ''
        try { $out = [IO.File]::ReadAllText($outFile) } catch {}
        try { $err = [IO.File]::ReadAllText($errFile) } catch {}
        $code = -1
        if (-not $timedOut) { try { $code = $p.ExitCode } catch {} }
        return [pscustomobject]@{ ExitCode = $code; StdOut = $out; StdErr = $err; TimedOut = $timedOut }
    } catch {
        return [pscustomobject]@{ ExitCode = -2; StdOut = ''; StdErr = $_.Exception.Message; TimedOut = $false }
    } finally {
        Remove-Item -LiteralPath $outFile, $errFile -Force -ErrorAction SilentlyContinue
    }
}

function Get-InstallDirFromScript {
    if ($PSScriptRoot) {
        # <install>\tools\uninstall\uninstall.ps1 -> <install>
        $toolsDir = Split-Path -Parent $PSScriptRoot
        return (Split-Path -Parent $toolsDir)
    }
    return ''
}

# ---------- Discovery (read-only) ----------

function Get-DriverInventory {
    $result = @()
    $keys = @(
        'HKLM:\Software\Microsoft\Windows\CurrentVersion\Uninstall\*',
        'HKLM:\Software\WOW6432Node\Microsoft\Windows\CurrentVersion\Uninstall\*'
    )
    $seen = @{}
    foreach ($k in $keys) {
        Get-ItemProperty -Path $k -ErrorAction SilentlyContinue | ForEach-Object {
            $dn = [string]$_.DisplayName
            if ($dn -match 'ViGEm|HidHide|VB-Audio|VBCABLE') {
                if (-not $seen.ContainsKey($dn)) {
                    $seen[$dn] = $true
                    $result += [pscustomobject]@{
                        DisplayName = $dn
                        Version = [string]$_.DisplayVersion
                        UninstallString = [string]$_.UninstallString
                        Kind = if ($dn -match 'ViGEm') { 'ViGEmBus' } elseif ($dn -match 'HidHide') { 'HidHide' } else { 'VB-CABLE' }
                    }
                }
            }
        }
    }
    return @($result)
}

function Get-HidHideInventory {
    $cli = Join-Path $env:ProgramFiles 'Nefarius Software Solutions\HidHide\x64\HidHideCLI.exe'
    $info = [ordered]@{
        CliPath = $cli
        Present = (Test-Path -LiteralPath $cli)
        CloakOn = $false
        Apps = @()
        Devices = @()
    }
    if (-not $info.Present) { return [pscustomobject]$info }
    $r1 = Invoke-Capture -File $cli -Arguments @('--cloak-state') -TimeoutSec 10
    $info.CloakOn = ($r1.StdOut -match '--cloak-on')
    $r2 = Invoke-Capture -File $cli -Arguments @('--app-list') -TimeoutSec 10
    foreach ($line in ($r2.StdOut -split "`r?`n")) {
        if ($line -match '--app-reg\s+"([^"]+)"') { $info.Apps += $matches[1] }
    }
    $r3 = Invoke-Capture -File $cli -Arguments @('--dev-list') -TimeoutSec 10
    foreach ($line in ($r3.StdOut -split "`r?`n")) {
        if ($line -match '--dev-hide\s+"([^"]+)"') { $info.Devices += $matches[1] }
    }
    return [pscustomobject]$info
}

function Get-FirewallInventory {
    $names = New-Object System.Collections.Generic.HashSet[string]
    try {
        $rules = Get-NetFirewallRule -ErrorAction SilentlyContinue
        foreach ($r in $rules) {
            if ($r.DisplayName -match 'StadiaHub|stadiacast|Stadia Hub' -or $r.Name -match 'StadiaHub|stadiacast') {
                [void]$names.Add([string]$r.Name)
            }
        }
        $filters = Get-NetFirewallApplicationFilter -ErrorAction SilentlyContinue
        foreach ($f in $filters) {
            if ($f.Application -and ($f.Application -match 'StadiaHub|stadiacast' -or ($script:InstallDir -and $f.Application -like ($script:InstallDir + '*')))) {
                $rule = $f | Get-NetFirewallRule -ErrorAction SilentlyContinue
                if ($rule) { [void]$names.Add([string]$rule.Name) }
            }
        }
    } catch {}
    return @($names)
}

function Get-ShortcutMatches {
    $matches = @()
    try {
        $shell = New-Object -ComObject WScript.Shell
        $dirs = @(
            [Environment]::GetFolderPath('Desktop'),
            [Environment]::GetFolderPath('CommonDesktopDirectory'),
            [Environment]::GetFolderPath('StartMenu'),
            [Environment]::GetFolderPath('CommonStartMenu'),
            [Environment]::GetFolderPath('Startup'),
            [Environment]::GetFolderPath('CommonStartup')
        ) | Where-Object { $_ -and (Test-Path -LiteralPath $_) } | Select-Object -Unique
        foreach ($d in $dirs) {
            Get-ChildItem -LiteralPath $d -Recurse -Filter '*.lnk' -File -ErrorAction SilentlyContinue | ForEach-Object {
                try {
                    $sc = $shell.CreateShortcut($_.FullName)
                    $target = [string]$sc.TargetPath
                    $args = [string]$sc.Arguments
                    if ($target -match 'StadiaHub|stadiacast|Stadia Hub' -or $args -match 'StadiaHub|stadiacast' -or ($script:InstallDir -and $target -like ($script:InstallDir + '*')) -or $target -match 'google stadia') {
                        $matches += [pscustomobject]@{ Path = $_.FullName; Target = $target; Arguments = $args }
                    }
                } catch {}
            }
        }
    } catch {}
    return @($matches)
}

function Get-AutoStartInventory {
    $runValues = @()
    $keys = @(
        @{ Hive = 'HKCU'; Path = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Run' },
        @{ Hive = 'HKLM'; Path = 'HKLM:\Software\Microsoft\Windows\CurrentVersion\Run' },
        @{ Hive = 'HKLM'; Path = 'HKLM:\Software\WOW6432Node\Microsoft\Windows\CurrentVersion\Run' }
    )
    foreach ($k in $keys) {
        if (-not (Test-Path -LiteralPath $k.Path)) { continue }
        try {
            $props = Get-ItemProperty -Path $k.Path -ErrorAction SilentlyContinue
            if ($null -eq $props) { continue }
            foreach ($p in $props.PSObject.Properties) {
                if ($p.Name -like 'PS*') { continue }
                $val = [string]$p.Value
                if ($p.Name -match 'StadiaHub|stadiacast|Stadia Hub' -or $val -match 'StadiaHub|stadiacast|google stadia') {
                    $runValues += [pscustomobject]@{ Hive = $k.Hive; Key = $k.Path; Name = $p.Name; Value = $val }
                }
            }
        } catch {}
    }
    $startupFiles = @()
    foreach ($d in @([Environment]::GetFolderPath('Startup'), [Environment]::GetFolderPath('CommonStartup'))) {
        if ($d -and (Test-Path -LiteralPath $d)) {
            Get-ChildItem -LiteralPath $d -File -Force -ErrorAction SilentlyContinue | Where-Object { $_.Name -match 'Stadia|stadiacast|wired' } | ForEach-Object { $startupFiles += $_.FullName }
        }
    }
    $tasks = @()
    try {
        Get-ScheduledTask -ErrorAction SilentlyContinue | ForEach-Object {
            $t = $_
            $actMatch = $false
            foreach ($a in @($t.Actions)) {
                if (($a.Execute -and $a.Execute -match 'StadiaHub|stadiacast|wired_bridge') -or ($a.Arguments -and $a.Arguments -match 'StadiaHub|stadiacast|wired_bridge')) { $actMatch = $true }
            }
            if ($t.TaskName -match 'StadiaHub|stadiacast|Stadia Hub' -or $t.TaskPath -match 'StadiaHub' -or $actMatch) {
                $tasks += [pscustomobject]@{ Name = $t.TaskName; Path = $t.TaskPath }
            }
        }
    } catch {}
    $shortcuts = Get-ShortcutMatches
    $appRegKeys = @()
    foreach ($k in @('HKCU:\Software\StadiaHub', 'HKLM:\Software\StadiaHub', 'HKLM:\Software\WOW6432Node\StadiaHub')) {
        if (Test-Path -LiteralPath $k) { $appRegKeys += $k }
    }
    return [pscustomobject]@{ RunValues = @($runValues); StartupFiles = @($startupFiles); Tasks = @($tasks); Shortcuts = @($shortcuts); AppRegistryKeys = @($appRegKeys) }
}

function Get-RelatedProcesses {
    $list = @()
    try {
        $all = Get-CimInstance Win32_Process -ErrorAction SilentlyContinue
        foreach ($p in $all) {
            $name = [string]$p.Name
            $cmd = [string]$p.CommandLine
            if ($name -match '^(StadiaHub|StadiaHub\.Server|stadiacast)\.exe$') {
                $list += [pscustomobject]@{ Id = [int]$p.ProcessId; Name = $name; CommandLine = $cmd }
            } elseif ($name -match '^pythonw?\.exe$' -and $cmd -match 'wired_bridge|wifi_provision_bridge|stadiacast|StadiaHub') {
                $list += [pscustomobject]@{ Id = [int]$p.ProcessId; Name = $name; CommandLine = $cmd }
            } elseif ($name -match '^pythonw?\.exe$' -and $script:InstallDir -and $cmd -like ('*' + $script:InstallDir + '*')) {
                $list += [pscustomobject]@{ Id = [int]$p.ProcessId; Name = $name; CommandLine = $cmd }
            }
        }
    } catch {}
    return @($list)
}

function Get-DirectorySizeMB {
    param([string]$Path)
    if (-not $Path -or -not (Test-Path -LiteralPath $Path)) { return 0 }
    try {
        $sum = (Get-ChildItem -LiteralPath $Path -Recurse -File -ErrorAction SilentlyContinue | Measure-Object Length -Sum).Sum
        return [math]::Round(($sum / 1MB), 1)
    } catch { return 0 }
}

function Get-ProxyGuardJournal {
    $path = Join-Path $script:DataDir 'proxy-guard.json'
    if (-not (Test-Path -LiteralPath $path)) { return $null }
    try { return (Get-Content -LiteralPath $path -Raw -Encoding UTF8 | ConvertFrom-Json) } catch { return $null }
}

function Get-SiblingInventory {
    $parent = Split-Path -Parent $script:InstallDir
    $dirs = @()
    $zips = @()
    if ($parent -and (Test-Path -LiteralPath $parent)) {
        Get-ChildItem -LiteralPath $parent -Directory -ErrorAction SilentlyContinue | Where-Object {
            $_.FullName -ne $script:InstallDir -and $_.Name -match '^(StadiaHub-v\d|StadiaHub-runtime-v|runtime-pack-v)'
        } | ForEach-Object { $dirs += $_.FullName }
        Get-ChildItem -LiteralPath $parent -File -Filter 'StadiaHub-*.zip' -ErrorAction SilentlyContinue | ForEach-Object { $zips += $_.FullName }
    }
    return [pscustomobject]@{ Directories = @($dirs); Zips = @($zips) }
}

function Build-Plan {
    $drivers = @(Get-DriverInventory)
    $hid = Get-HidHideInventory
    $firewall = @(Get-FirewallInventory)
    $auto = Get-AutoStartInventory
    $guard = Get-ProxyGuardJournal
    $siblings = Get-SiblingInventory
    $legacy = 'D:\google stadia'
    $plan = [ordered]@{
        timestamp = (Get-Date).ToString('o')
        admin = (Test-IsAdmin)
        installDir = $script:InstallDir
        installDirExists = (Test-Path -LiteralPath $script:InstallDir)
        installDirMB = (Get-DirectorySizeMB $script:InstallDir)
        dataDir = $script:DataDir
        dataDirExists = (Test-Path -LiteralPath $script:DataDir)
        dataDirMB = (Get-DirectorySizeMB $script:DataDir)
        drivers = $drivers
        hidHide = $hid
        firewallRuleNames = $firewall
        runValues = @($auto.RunValues)
        startupFiles = @($auto.StartupFiles)
        scheduledTasks = @($auto.Tasks)
        shortcuts = @($auto.Shortcuts)
        appRegistryKeys = @($auto.AppRegistryKeys)
        proxyGuard = $guard
        legacyRuntime = $legacy
        legacyRuntimeExists = (Test-Path -LiteralPath $legacy)
        siblings = $siblings
        relatedProcesses = @(Get-RelatedProcesses)
        logPath = $script:LogPath
    }
    return $plan
}

# ---------- Cleanup actions ----------

function Stop-RelatedProcesses {
    Set-Status '停止 StadiaHub / 接收端 / 有线桥进程…'
    # Ask StadiaHub to close normally first; its exit path stops receiver/hotspot and restores TUN.
    $apps = @(Get-Process -Name 'StadiaHub' -ErrorAction SilentlyContinue)
    foreach ($p in $apps) { try { [void]$p.CloseMainWindow() } catch {} }
    if ($apps.Count -gt 0) {
        $deadline = (Get-Date).AddSeconds(8)
        while ((Get-Date) -lt $deadline) {
            if (@(Get-Process -Name 'StadiaHub' -ErrorAction SilentlyContinue).Count -eq 0) { break }
            Start-Sleep -Milliseconds 250
        }
    }
    foreach ($name in @('StadiaHub', 'StadiaHub.Server', 'stadiacast')) {
        Get-Process -Name $name -ErrorAction SilentlyContinue | ForEach-Object {
            Write-Log ("结束进程 " + $name + " PID " + $_.Id)
            try { Stop-Process -Id $_.Id -Force -ErrorAction SilentlyContinue } catch {}
        }
    }
    $rel = Get-RelatedProcesses
    foreach ($r in $rel) {
        if ($r.Name -match '^pythonw?\.exe$') {
            Write-Log ("结束相关 Python 进程 PID " + $r.Id)
            try { Stop-Process -Id $r.Id -Force -ErrorAction SilentlyContinue } catch {}
        }
    }
    Start-Sleep -Milliseconds 800
}

function Stop-HotspotAndResetIcs {
    $hotspot = Join-Path $script:InstallDir 'tools\experiments\hotspot.ps1'
    $ps = Join-Path $env:SystemRoot 'System32\WindowsPowerShell\v1.0\powershell.exe'
    if (Test-Path -LiteralPath $hotspot) {
        Set-Status '关闭 Windows 移动热点…'
        $r = Invoke-Capture -File $ps -Arguments @('-NoLogo','-NoProfile','-NonInteractive','-ExecutionPolicy','Bypass','-File',$hotspot,'-Action','stop') -TimeoutSec 30
        Write-Log ("hotspot stop exit=" + $r.ExitCode)
        if ($r.TimedOut) { Write-Log 'hotspot stop 超时（可忽略）' }
    }
    $ics = Join-Path $script:InstallDir 'tools\network\reset-hotspot-ics.ps1'
    if (Test-Path -LiteralPath $ics) {
        Set-Status '重置 ICS / 热点适配器 DNS…'
        $r2 = Invoke-Capture -File $ps -Arguments @('-NoLogo','-NoProfile','-NonInteractive','-ExecutionPolicy','Bypass','-File',$ics) -TimeoutSec 45
        Write-Log ("reset-hotspot-ics exit=" + $r2.ExitCode)
        if ($r2.ExitCode -ne 0) { Write-Log ('ICS reset 警告: ' + ($r2.StdErr + ' ' + $r2.StdOut).Trim()) }
    }
}

function Restore-ProxyGuardIfNeeded {
    $journal = Get-ProxyGuardJournal
    if ($null -eq $journal) { Write-Log '未发现 proxy-guard.json（无需恢复代理）'; return }
    Set-Status '恢复被共存保护修改的代理/TUN…'
    if ($journal.ChangedSystemProxy) {
        try {
            $k = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Internet Settings'
            Set-ItemProperty -Path $k -Name 'ProxyEnable' -Value ([int]$(if ($journal.OriginalProxyEnabled) { 1 } else { 0 })) -Type DWord -ErrorAction Stop
            if ($journal.RawHasServer) {
                Set-ItemProperty -Path $k -Name 'ProxyServer' -Value ([string]$journal.OriginalProxyServer) -Type String -ErrorAction SilentlyContinue
            } else {
                Remove-ItemProperty -Path $k -Name 'ProxyServer' -ErrorAction SilentlyContinue
            }
            if ($journal.RawHasOverride) {
                Set-ItemProperty -Path $k -Name 'ProxyOverride' -Value ([string]$journal.OriginalProxyOverride) -Type String -ErrorAction SilentlyContinue
            } else {
                Remove-ItemProperty -Path $k -Name 'ProxyOverride' -ErrorAction SilentlyContinue
            }
            Add-Type -Namespace Native -Name WinInet -MemberDefinition '[DllImport("wininet.dll", SetLastError=true)] public static extern bool InternetSetOption(IntPtr hInternet, int dwOption, IntPtr lpBuffer, int dwBufferLength);' -ErrorAction SilentlyContinue
            try { [Native.WinInet]::InternetSetOption([IntPtr]::Zero, 39, [IntPtr]::Zero, 0) | Out-Null } catch {}
            Write-Log '已按 proxy-guard.json 恢复原系统代理设置'
        } catch {
            Write-Log ('恢复系统代理失败: ' + $_.Exception.Message)
            Add-Failure '恢复原系统代理失败（请在 Windows 设置中检查代理）'
        }
    }
    if ($journal.PausedTun) {
        # Try Clash Verge's named-pipe controller to re-enable TUN. Best effort.
        $ok = $false
        try {
            $cfg = Join-Path $env:APPDATA 'io.github.clash-verge-rev.clash-verge-rev\config.yaml'
            if (Test-Path -LiteralPath $cfg) {
                $pipe = ''
                $secret = ''
                foreach ($line in (Get-Content -LiteralPath $cfg -Encoding UTF8 -ErrorAction SilentlyContinue)) {
                    if ($line -match '^external-controller-pipe:\s*(.+)$') { $pipe = $matches[1].Trim().Trim("'").Trim('"') }
                    if ($line -match '^secret:\s*(.+)$') { $secret = $matches[1].Trim().Trim("'").Trim('"') }
                }
                if ($pipe -match '\\\\\.\\pipe\\(.+)$') { $pipe = $matches[1] }
                if ($pipe -and -not ($pipe -match '^\\\\')) {
                    $body = '{"tun":{"enable":true}}'
                    $bodyBytes = [Text.Encoding]::UTF8.GetBytes($body)
                    $pipeStream = New-Object System.IO.Pipes.NamedPipeClientStream('.', $pipe, [System.IO.Pipes.PipeDirection]::InOut)
                    $pipeStream.Connect(4000)
                    $header = "PATCH /configs HTTP/1.1`r`nHost: localhost`r`nAuthorization: Bearer $secret`r`nContent-Type: application/json`r`nContent-Length: $($bodyBytes.Length)`r`nConnection: close`r`n`r`n"
                    $hb = [Text.Encoding]::UTF8.GetBytes($header)
                    $pipeStream.Write($hb, 0, $hb.Length)
                    $pipeStream.Write($bodyBytes, 0, $bodyBytes.Length)
                    $pipeStream.Flush()
                    $reader = New-Object System.IO.StreamReader($pipeStream, [Text.Encoding]::UTF8)
                    $resp = $reader.ReadToEnd()
                    $pipeStream.Dispose()
                    if ($resp -match '^HTTP/\d+\.\d+\s+2\d\d') { $ok = $true }
                    Write-Log ('Clash TUN 恢复响应: ' + ($resp -split "`r?`n")[0])
                }
            }
        } catch { Write-Log ('Clash TUN 恢复失败: ' + $_.Exception.Message) }
        if (-not $ok) {
            Write-Log '未自动恢复 Clash TUN：请打开 Clash Verge，手动开启 TUN 模式（若你原本在用 TUN）'
            Add-Failure 'Clash TUN 未自动恢复，请手动在 Clash Verge 开启 TUN（其它网络已恢复）'
        }
    }
}

function Reset-HidHide {
    param([bool]$UninstallingDriver)
    $cli = Join-Path $env:ProgramFiles 'Nefarius Software Solutions\HidHide\x64\HidHideCLI.exe'
    if (-not (Test-Path -LiteralPath $cli)) { Write-Log 'HidHide CLI 不存在，跳过 HidHide 配置清理'; return }
    Set-Status '清理 HidHide 白名单 / cloak / 隐藏设备…'
    $r = Invoke-Capture -File $cli -Arguments @('--cloak-off') -TimeoutSec 15
    Write-Log ('HidHide --cloak-off exit=' + $r.ExitCode)
    $devOut = (Invoke-Capture -File $cli -Arguments @('--dev-list') -TimeoutSec 15).StdOut
    foreach ($line in ($devOut -split "`r?`n")) {
        if ($line -match '--dev-hide\s+"([^"]+)"') {
            $id = $matches[1]
            if ($id -match 'VID_18D1&PID_9400' -or $UninstallingDriver) {
                $u = Invoke-Capture -File $cli -Arguments @('--dev-unhide', $id) -TimeoutSec 15
                Write-Log ('HidHide --dev-unhide ' + $id + ' exit=' + $u.ExitCode)
            }
        }
    }
    $appOut = (Invoke-Capture -File $cli -Arguments @('--app-list') -TimeoutSec 15).StdOut
    foreach ($line in ($appOut -split "`r?`n")) {
        if ($line -match '--app-reg\s+"([^"]+)"') {
            $appPath = $matches[1]
            $ours = $appPath -like ($script:InstallDir + '*') -or $appPath -match '\\runtime\\|\\\.venv\\|google stadia|StadiaHub'
            if ($UninstallingDriver -or $ours) {
                $u = Invoke-Capture -File $cli -Arguments @('--app-unreg', $appPath) -TimeoutSec 15
                Write-Log ('HidHide --app-unreg ' + $appPath + ' exit=' + $u.ExitCode)
            }
        }
    }
}

function Uninstall-DriverEntry {
    param([object]$Driver)
    $dn = [string]$Driver.DisplayName
    $us = [string]$Driver.UninstallString
    Write-Log ('卸载驱动: ' + $dn + ' [' + $Driver.Kind + ']')
    if ($dn -match 'VBCABLE|VB-Audio') {
        $exe = $us.Trim('"')
        if (-not (Test-Path -LiteralPath $exe)) {
            $exe = Join-Path $env:ProgramFiles 'VB\CABLE\VBCABLE_Setup_x64.exe'
        }
        if (Test-Path -LiteralPath $exe) {
            $r = Invoke-Capture -File $exe -Arguments @('-u','-h') -TimeoutSec 120
            Write-Log ('VB-CABLE uninstall exit=' + $r.ExitCode + ' timedOut=' + $r.TimedOut)
            if ($r.ExitCode -ne 0) { Write-Log ('VB-CABLE stderr: ' + (($r.StdErr + ' ' + $r.StdOut).Trim() -replace '\s+', ' ')) }
        } else {
            Add-Failure ('VB-CABLE 卸载程序找不到: ' + $us)
        }
        return
    }
    if ($us -match '(?i)msiexec' -and $us -match '(\{[0-9A-Fa-f-]{36}\})') {
        $guid = $matches[1]
        $msi = Join-Path $env:SystemRoot 'System32\msiexec.exe'
        $r = Invoke-Capture -File $msi -Arguments @('/x', $guid, '/qn', '/norestart') -TimeoutSec 180
        Write-Log ($dn + ' msiexec /x ' + $guid + ' exit=' + $r.ExitCode)
        if ($r.ExitCode -in @(3010, 1641)) { $script:RebootRequired = $true }
        if ($r.ExitCode -notin @(0, 1605, 3010, 1641)) { Add-Failure ($dn + ' 卸载返回 ' + $r.ExitCode) }
        return
    }
    Add-Failure ($dn + ' 无可用静默卸载命令: ' + $us)
}

function Remove-AutoStartAndShortcuts {
    Set-Status '清理自启动、快捷方式、计划任务、防火墙规则…'
    $auto = Get-AutoStartInventory
    foreach ($rv in $auto.RunValues) {
        try {
            Remove-ItemProperty -Path $rv.Key -Name $rv.Name -ErrorAction Stop
            Write-Log ('已删除自启动项: ' + $rv.Key + ' \\ ' + $rv.Name)
        } catch { Add-Failure ('删除自启动项失败: ' + $rv.Name) }
    }
    foreach ($f in $auto.StartupFiles) {
        try { Remove-Item -LiteralPath $f -Force -ErrorAction Stop; Write-Log ('已删除启动文件夹文件: ' + $f) } catch { Add-Failure ('删除启动文件夹文件失败: ' + $f) }
    }
    foreach ($t in $auto.Tasks) {
        try { Unregister-ScheduledTask -TaskName $t.Name -TaskPath $t.Path -Confirm:$false -ErrorAction Stop; Write-Log ('已删除计划任务: ' + $t.Path + $t.Name) } catch { Add-Failure ('删除计划任务失败: ' + $t.Name) }
    }
    foreach ($s in $auto.Shortcuts) {
        try { Remove-Item -LiteralPath $s.Path -Force -ErrorAction Stop; Write-Log ('已删除快捷方式: ' + $s.Path) } catch { Add-Failure ('删除快捷方式失败: ' + $s.Path) }
    }
    foreach ($k in $auto.AppRegistryKeys) {
        try { Remove-Item -LiteralPath $k -Recurse -Force -ErrorAction Stop; Write-Log ('已删除注册表项: ' + $k) } catch { Add-Failure ('删除注册表项失败: ' + $k) }
    }
    $fw = @(Get-FirewallInventory)
    foreach ($n in $fw) {
        try {
            Remove-NetFirewallRule -Name $n -ErrorAction Stop
            Write-Log ('已删除防火墙规则: ' + $n)
        } catch { Write-Log ('删除防火墙规则警告: ' + $n + ' — ' + $_.Exception.Message) }
    }
}

function Remove-DataAndTemp {
    Set-Status '删除用户数据、日志、临时文件…'
    if (Test-Path -LiteralPath $script:DataDir) {
        try { Remove-Item -LiteralPath $script:DataDir -Recurse -Force -ErrorAction Stop; Write-Log ('已删除数据目录: ' + $script:DataDir) }
        catch { Add-Failure ('删除数据目录失败: ' + $_.Exception.Message) }
    }
    try {
        Get-ChildItem -LiteralPath $env:TEMP -Directory -ErrorAction SilentlyContinue | Where-Object { $_.Name -match '^(stadiacast-|StadiaHub-v\d|StadiaHub-runtime|runtime-pack-)' } | ForEach-Object {
            try { Remove-Item -LiteralPath $_.FullName -Recurse -Force -ErrorAction Stop; Write-Log ('已删除临时目录: ' + $_.FullName) } catch {}
        }
    } catch {}
}

function Remove-SelectedSiblings {
    $sib = Get-SiblingInventory
    foreach ($d in $sib.Directories) {
        try { Remove-Item -LiteralPath $d -Recurse -Force -ErrorAction Stop; Write-Log ('已删除旧版目录: ' + $d) } catch { Add-Failure ('删除旧版目录失败: ' + $d) }
    }
    foreach ($z in $sib.Zips) {
        try { Remove-Item -LiteralPath $z -Force -ErrorAction Stop; Write-Log ('已删除包文件: ' + $z) } catch { Add-Failure ('删除包文件失败: ' + $z) }
    }
}

function Remove-LegacyRuntime {
    $legacy = 'D:\google stadia'
    if (-not (Test-Path -LiteralPath $legacy)) { Write-Log ('未发现旧版运行期: ' + $legacy); return }
    try {
        Remove-Item -LiteralPath $legacy -Recurse -Force -ErrorAction Stop
        Write-Log ('已删除旧版运行期: ' + $legacy)
    } catch { Add-Failure ('删除旧版运行期失败: ' + $legacy + ' — ' + $_.Exception.Message) }
}

function Remove-InstallDir {
    Set-Status '删除 StadiaHub 程序与运行时目录…'
    $dir = $script:InstallDir
    if (-not $dir -or $dir.Length -lt 10 -or -not (Test-Path -LiteralPath $dir)) {
        Write-Log ('安装目录不存在或路径可疑，跳过: ' + $dir); return
    }
    # Never recursively delete a drive root or a directory that does not look like an installation.
    $looksLikeInstall = (Test-Path -LiteralPath (Join-Path $dir 'StadiaHub.exe')) -or (Test-Path -LiteralPath (Join-Path $dir 'StadiaHub.Server.dll')) -or (Test-Path -LiteralPath (Join-Path $dir 'StadiaHubUninstall.exe'))
    if (-not $looksLikeInstall -or $dir -match '^[A-Za-z]:\\?$' -or $dir -eq $env:USERPROFILE) {
        Add-Failure ('拒绝删除可疑安装目录: ' + $dir); return
    }
    try {
        Remove-Item -LiteralPath $dir -Recurse -Force -ErrorAction Stop
        Write-Log ('已删除安装目录: ' + $dir)
    } catch {
        Write-Log ('部分文件被占用，将在本窗口退出后删除: ' + $_.Exception.Message)
        try {
            $cmd = Join-Path $env:SystemRoot 'System32\cmd.exe'
            $cmdArgs = '/c timeout /t 2 /nobreak >nul & rmdir /s /q "' + $dir + '"'
            Start-Process -FilePath $cmd -ArgumentList $cmdArgs -WindowStyle Hidden -ErrorAction SilentlyContinue
        } catch { Add-Failure ('安排延迟删除安装目录失败: ' + $_.Exception.Message) }
    }
}

# ---------- UI ----------

function Open-UninstallUi {
    Add-Type -AssemblyName System.Windows.Forms
    Add-Type -AssemblyName System.Drawing
    [System.Windows.Forms.Application]::EnableVisualStyles()

    $plan = Build-Plan
    $script:Plan = $plan

    $form = New-Object System.Windows.Forms.Form
    $script:Form = $form
    $form.Text = 'Stadia Hub 卸载程序'
    $form.Width = 900
    $form.Height = 760
    $form.StartPosition = 'CenterScreen'
    $form.FormBorderStyle = 'FixedDialog'
    $form.MaximizeBox = $false
    $form.MinimizeBox = $false
    $form.Font = New-Object System.Drawing.Font('Microsoft YaHei UI', 9.5)
    $form.BackColor = [System.Drawing.Color]::FromArgb(248, 249, 251)

    $title = New-Object System.Windows.Forms.Label
    $title.Text = '彻底卸载 Stadia Hub'
    $title.Font = New-Object System.Drawing.Font('Microsoft YaHei UI', 16, [System.Drawing.FontStyle]::Bold)
    $title.AutoSize = $true
    $title.Location = New-Object System.Drawing.Point(20, 16)
    $form.Controls.Add($title)

    $sub = New-Object System.Windows.Forms.Label
    $sub.Text = "先正常关闭 StadiaHub 再卸载（本程序也会尝试正常关闭）。卸载会停止接收端/热点，删除程序、运行时、固件镜像、日志、配置、自启动/快捷方式/防火墙规则，并可选择卸载驱动。"
    $sub.Location = New-Object System.Drawing.Point(22, 56)
    $sub.Size = New-Object System.Drawing.Size(850, 42)
    $form.Controls.Add($sub)

    $summary = New-Object System.Windows.Forms.TextBox
    $summary.Multiline = $true
    $summary.ReadOnly = $true
    $summary.ScrollBars = 'Vertical'
    $summary.Location = New-Object System.Drawing.Point(22, 102)
    $summary.Size = New-Object System.Drawing.Size(845, 170)
    $summary.BackColor = [System.Drawing.Color]::White
    $lines = @()
    $lines += '安装目录: ' + $plan.installDir + '  (' + $plan.installDirMB + ' MB)'
    $lines += '用户数据/日志: ' + $plan.dataDir + '  (' + $plan.dataDirMB + ' MB)'
    $lines += '相关进程: ' + (@($plan.relatedProcesses | ForEach-Object { $_.Name + '#' + $_.Id }) -join ', ')
    if (@($plan.drivers).Count -gt 0) {
        $lines += '检测到驱动: ' + (@($plan.drivers | ForEach-Object { $_.DisplayName + ' ' + $_.Version }) -join '; ') + '  （如其它软件共用，请取消勾选“卸载驱动”）'
    } else { $lines += '未检测到 ViGEmBus / HidHide / VB-CABLE 驱动' }
    $lines += ('HidHide 配置: cloak=' + $plan.hidHide.CloakOn + '; 白名单 ' + @($plan.hidHide.Apps).Count + ' 项; 隐藏设备 ' + @($plan.hidHide.Devices).Count + ' 项')
    $lines += ('防火墙规则: ' + @($plan.firewallRuleNames).Count + ' 条; 自启动/计划任务/快捷方式: ' + (@($plan.runValues).Count + @($plan.startupFiles).Count + @($plan.scheduledTasks).Count + @($plan.shortcuts).Count) + ' 项')
    if ($null -ne $plan.proxyGuard) { $lines += ('代理共存保护记录: pausedTun=' + $plan.proxyGuard.PausedTun + '; changedProxy=' + $plan.proxyGuard.ChangedSystemProxy) } else { $lines += '代理共存保护记录: 无' }
    if (@($plan.siblings.Directories).Count + @($plan.siblings.Zips).Count -gt 0) { $lines += ('同目录旧版本/压缩包: ' + @($plan.siblings.Directories).Count + ' 个目录, ' + @($plan.siblings.Zips).Count + ' 个 zip') }
    if ($plan.legacyRuntimeExists) { $lines += '旧版外部运行期存在: ' + $plan.legacyRuntime + '（默认不删除，可勾选）' }
    $lines += '手柄内已刷入的固件不会因卸载改变；要恢复原厂请在卸载前用固件工坊刷回原厂镜像。'
    $summary.Text = ($lines -join "`r`n")
    $form.Controls.Add($summary)

    $y = 280
    $chkData = New-Object System.Windows.Forms.CheckBox
    $chkData.Text = '删除用户数据与日志（设置、proxy-guard.json、日志）'
    $chkData.Checked = $true; $chkData.AutoSize = $true; $chkData.Location = New-Object System.Drawing.Point(24, $y); $form.Controls.Add($chkData); $y += 26

    $chkDrivers = New-Object System.Windows.Forms.CheckBox
    $chkDrivers.Text = '卸载驱动：ViGEmBus / VB-CABLE / HidHide（会把 HidHide 白名单、隐藏设备一并清除）'
    $chkDrivers.Checked = (@($plan.drivers).Count -gt 0); $chkDrivers.AutoSize = $true; $chkDrivers.Location = New-Object System.Drawing.Point(24, $y); $form.Controls.Add($chkDrivers); $y += 26

    $chkAuto = New-Object System.Windows.Forms.CheckBox
    $chkAuto.Text = '清理自启动、快捷方式、计划任务、防火墙规则'
    $chkAuto.Checked = $true; $chkAuto.AutoSize = $true; $chkAuto.Location = New-Object System.Drawing.Point(24, $y); $form.Controls.Add($chkAuto); $y += 26

    $chkNet = New-Object System.Windows.Forms.CheckBox
    $chkNet.Text = '关闭热点、重置 ICS/DNS、恢复被共存保护修改的代理/TUN'
    $chkNet.Checked = $true; $chkNet.AutoSize = $true; $chkNet.Location = New-Object System.Drawing.Point(24, $y); $form.Controls.Add($chkNet); $y += 26

    $chkSib = New-Object System.Windows.Forms.CheckBox
    $chkSib.Text = '同时删除同目录旧版 StadiaHub-v* / runtime-pack-* 文件夹及 StadiaHub-*.zip'
    $chkSib.Checked = $true; $chkSib.AutoSize = $true; $chkSib.Location = New-Object System.Drawing.Point(24, $y); $form.Controls.Add($chkSib); $y += 26

    $chkLegacy = New-Object System.Windows.Forms.CheckBox
    $chkLegacy.Text = '同时删除旧版外部运行期 D:\google stadia（若存在；请确认没有别的 Stadia 工具在用它）'
    $chkLegacy.Checked = $false; $chkLegacy.AutoSize = $true; $chkLegacy.Location = New-Object System.Drawing.Point(24, $y); $form.Controls.Add($chkLegacy); $y += 30

    $warn = New-Object System.Windows.Forms.Label
    $warn.Text = '提醒：ViGEmBus / HidHide / VB-CABLE 是系统级驱动，可能被其它软件共用；若不确定请取消勾选“卸载驱动”。卸载后通常需要重启 Windows 才彻底生效。手柄内固件不会被卸载器改动。'
    $warn.ForeColor = [System.Drawing.Color]::FromArgb(160, 55, 10)
    $warn.Location = New-Object System.Drawing.Point(22, $y)
    $warn.Size = New-Object System.Drawing.Size(845, 42)
    $form.Controls.Add($warn); $y += 46

    $status = New-Object System.Windows.Forms.Label
    $status.Text = '等待确认。'
    $status.Location = New-Object System.Drawing.Point(24, $y)
    $status.Size = New-Object System.Drawing.Size(840, 22)
    $script:UiStatus = $status
    $form.Controls.Add($status); $y += 26

    $logBox = New-Object System.Windows.Forms.TextBox
    $logBox.Multiline = $true
    $logBox.ReadOnly = $true
    $logBox.ScrollBars = 'Vertical'
    $logBox.Location = New-Object System.Drawing.Point(22, $y)
    $logBox.Size = New-Object System.Drawing.Size(845, 175)
    $logBox.BackColor = [System.Drawing.Color]::FromArgb(25, 30, 38)
    $logBox.ForeColor = [System.Drawing.Color]::FromArgb(205, 220, 235)
    $logBox.Font = New-Object System.Drawing.Font('Consolas', 9)
    $script:UiLog = $logBox
    $script:LogBox = $logBox
    $form.Controls.Add($logBox); $y += 185

    $btnGo = New-Object System.Windows.Forms.Button
    $btnGo.Text = '开始彻底卸载'
    $btnGo.Width = 180; $btnGo.Height = 36
    $btnGo.Location = New-Object System.Drawing.Point(22, $y)
    $btnGo.BackColor = [System.Drawing.Color]::FromArgb(176, 32, 32)
    $btnGo.ForeColor = [System.Drawing.Color]::White
    $btnGo.FlatStyle = 'Flat'
    $form.Controls.Add($btnGo)

    $btnCancel = New-Object System.Windows.Forms.Button
    $btnCancel.Text = '取消'
    $btnCancel.Width = 100; $btnCancel.Height = 36
    $btnCancel.Location = New-Object System.Drawing.Point(214, $y)
    $btnCancel.Add_Click({ $script:Form.Close() })
    $form.Controls.Add($btnCancel)

    $btnLog = New-Object System.Windows.Forms.Button
    $btnLog.Text = '打开日志'
    $btnLog.Width = 110; $btnLog.Height = 36
    $btnLog.Location = New-Object System.Drawing.Point(326, $y)
    $btnLog.Add_Click({ try { Start-Process -FilePath 'notepad.exe' -ArgumentList ('"' + $script:LogPath + '"') } catch {} })
    $form.Controls.Add($btnLog)

    # Event handlers run outside this function's local scope; keep the controls
    # they touch in script scope.
    $script:BtnGo = $btnGo
    $script:BtnCancel = $btnCancel
    $script:ChkData = $chkData
    $script:ChkDrivers = $chkDrivers
    $script:ChkAuto = $chkAuto
    $script:ChkNet = $chkNet
    $script:ChkSib = $chkSib
    $script:ChkLegacy = $chkLegacy

    $btnGo.Add_Click({
        $msg = "确定要彻底卸载 Stadia Hub 吗？`r`n`r`n将删除安装目录、runtime（含固件镜像与工具）、用户数据/日志，并清理自启动/防火墙等；如勾选驱动还会卸载 ViGEmBus / VB-CABLE / HidHide。`r`n`r`n手柄内已刷入的固件不会恢复；卸载不可撤销。"
        $ans = [System.Windows.Forms.MessageBox]::Show($msg, '确认彻底卸载', [System.Windows.Forms.MessageBoxButtons]::YesNo, [System.Windows.Forms.MessageBoxIcon]::Warning)
        if ($ans -ne [System.Windows.Forms.DialogResult]::Yes) { return }
        $script:Busy = $true
        $script:BtnGo.Enabled = $false; $script:BtnCancel.Enabled = $false; $script:ChkData.Enabled = $false; $script:ChkDrivers.Enabled = $false; $script:ChkAuto.Enabled = $false; $script:ChkNet.Enabled = $false; $script:ChkSib.Enabled = $false; $script:ChkLegacy.Enabled = $false
        try {
            Write-Log '=== Stadia Hub 卸载开始 ==='
            Stop-RelatedProcesses
            if ($script:ChkNet.Checked) { Stop-HotspotAndResetIcs; Restore-ProxyGuardIfNeeded }
            if ($script:ChkAuto.Checked) { Remove-AutoStartAndShortcuts }
            if ($script:ChkDrivers.Checked) { Reset-HidHide $true }
            elseif ($script:ChkAuto.Checked -or $script:ChkNet.Checked) { Reset-HidHide $false }
            if ($script:ChkDrivers.Checked) {
                $drivers = @(Get-DriverInventory)
                foreach ($kind in @('HidHide', 'VB-CABLE', 'ViGEmBus')) {
                    foreach ($d in @($drivers | Where-Object { $_.Kind -eq $kind })) { Uninstall-DriverEntry -Driver $d }
                }
                if ($script:RebootRequired) { Write-Log '驱动卸载要求重启 Windows 后生效' }
            }
            if ($script:ChkData.Checked) { Remove-DataAndTemp }
            if ($script:ChkSib.Checked) { Remove-SelectedSiblings }
            if ($script:ChkLegacy.Checked) { Remove-LegacyRuntime }
            Remove-InstallDir
            Write-Log '=== 卸载流程结束 ==='
            $summaryText = '卸载流程结束。'
            if ($script:Failures.Count -gt 0) {
                $summaryText += "`r`n有 " + $script:Failures.Count + " 项需要注意：`r`n- " + (@($script:Failures) -join "`r`n- ")
            } else { $summaryText += "`r`n未发现失败项。" }
            if ($script:RebootRequired) { $summaryText += "`r`n`r`n驱动卸载要求重启 Windows 后才彻底生效：请现在重启。" }
            $summaryText += "`r`n`r`n日志：" + $script:LogPath
            $script:UiStatus.Text = '完成'
            [System.Windows.Forms.MessageBox]::Show($summaryText, 'Stadia Hub 卸载完成', [System.Windows.Forms.MessageBoxButtons]::OK, [System.Windows.Forms.MessageBoxIcon]::Information) | Out-Null
        } catch {
            Add-Failure ('未处理异常: ' + $_.Exception.Message)
            [System.Windows.Forms.MessageBox]::Show('卸载过程中出现错误：' + $_.Exception.Message + "`r`n`r`n日志：" + $script:LogPath, '卸载错误', [System.Windows.Forms.MessageBoxButtons]::OK, [System.Windows.Forms.MessageBoxIcon]::Error) | Out-Null
        } finally {
            $script:Busy = $false
        }
        $script:Form.Close()
    })

    $form.Add_FormClosing({ if ($script:Busy) { $_.Cancel = $true } })
    if ($script:TestUi) {
        $script:TestTimer = New-Object System.Windows.Forms.Timer
        $script:TestTimer.Interval = 1500
        $script:TestTimer.Add_Tick({ $script:TestTimer.Stop(); $script:Form.Close() })
        $script:TestTimer.Start()
    }
    [void]$form.ShowDialog()
}

# ---------- Main ----------

if (-not $InstallDir) { $InstallDir = Get-InstallDirFromScript }
if ($InstallDir) { try { $InstallDir = [IO.Path]::GetFullPath($InstallDir).TrimEnd('\') } catch {} }
$script:InstallDir = $InstallDir
if (-not $DataDir) { $DataDir = Join-Path $env:LOCALAPPDATA 'StadiaHub' }
try { $script:DataDir = [IO.Path]::GetFullPath($DataDir).TrimEnd('\') } catch { $script:DataDir = $DataDir }

if (-not $script:InstallDir -or -not (Test-Path -LiteralPath $script:InstallDir)) {
    $msg = '找不到 StadiaHub 安装目录：' + $script:InstallDir
    if ($DryRun) { Write-Output $msg; exit 2 }
    Add-Type -AssemblyName System.Windows.Forms
    [System.Windows.Forms.MessageBox]::Show($msg + "`r`n`r`n请把 StadiaHubUninstall.exe 放在 StadiaHub 安装目录（与 StadiaHub.exe 同级）后运行。", 'Stadia Hub 卸载程序', [System.Windows.Forms.MessageBoxButtons]::OK, [System.Windows.Forms.MessageBoxIcon]::Error) | Out-Null
    exit 2
}

if ($DryRun) {
    $plan = Build-Plan
    if ($ReportPath) { $plan | ConvertTo-Json -Depth 8 | Set-Content -LiteralPath $ReportPath -Encoding UTF8 }
    Write-Output ('installDir=' + $plan.installDir + ' (' + $plan.installDirMB + ' MB)')
    Write-Output ('dataDir=' + $plan.dataDir + ' (' + $plan.dataDirMB + ' MB)')
    Write-Output ('drivers=' + (@($plan.drivers | ForEach-Object { $_.DisplayName }) -join '; '))
    Write-Output ('hidhideApps=' + @($plan.hidHide.Apps).Count + ' hidhideDevices=' + @($plan.hidHide.Devices).Count + ' cloak=' + $plan.hidHide.CloakOn)
    Write-Output ('firewallRules=' + @($plan.firewallRuleNames).Count + ' runValues=' + @($plan.runValues).Count + ' tasks=' + @($plan.scheduledTasks).Count + ' shortcuts=' + @($plan.shortcuts).Count + ' startup=' + @($plan.startupFiles).Count)
    Write-Output ('proxyGuard=' + $(if ($null -eq $plan.proxyGuard) { 'none' } else { ($plan.proxyGuard | ConvertTo-Json -Compress) }))
    Write-Output ('siblings=' + @($plan.siblings.Directories).Count + ' dirs, ' + @($plan.siblings.Zips).Count + ' zips; legacy=' + $plan.legacyRuntimeExists)
    exit 0
}

if ($NoUi) {
    Write-Output 'NoUi mode is only supported with -DryRun for safety.'; exit 2
}

if ($FilesOnlyTest) {
    $tempRoot = [IO.Path]::GetFullPath($env:TEMP).TrimEnd('\') + '\'
    if (-not $script:InstallDir.StartsWith($tempRoot, [StringComparison]::OrdinalIgnoreCase) -or
        -not $script:DataDir.StartsWith($tempRoot, [StringComparison]::OrdinalIgnoreCase)) {
        Write-Output 'FilesOnlyTest requires both paths under %TEMP%.'; exit 4
    }
    Write-Log '=== FilesOnlyTest ==='
    Stop-RelatedProcesses
    Remove-DataAndTemp
    Remove-InstallDir
    exit 0
}

if ($TestUi) {
    $script:TestUi = $true
    Open-UninstallUi
    exit 0
}

if (-not (Test-IsAdmin)) {
    Add-Type -AssemblyName System.Windows.Forms
    [System.Windows.Forms.MessageBox]::Show('卸载需要管理员权限。请通过 StadiaHubUninstall.exe 启动（会弹出 UAC）。', 'Stadia Hub 卸载程序', [System.Windows.Forms.MessageBoxButtons]::OK, [System.Windows.Forms.MessageBoxIcon]::Warning) | Out-Null
    exit 3
}

Open-UninstallUi
exit 0
