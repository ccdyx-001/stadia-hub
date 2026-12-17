using Microsoft.Win32;

namespace StadiaHub.Server.Platform.Windows;

/// <summary>
/// Optional single-entry "launch Stadia Hub at login" preference. Only the
/// StadiaHub.exe executable itself is registered under HKCU Run — never a VBS,
/// PowerShell script, helper process or second app. Default is off.
/// </summary>
public sealed class StartupRegistrationService
{
    private const string RunKeyPath = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string ValueName = "StadiaHub";
    private readonly ILogger<StartupRegistrationService> _logger;

    public StartupRegistrationService(ILogger<StartupRegistrationService> logger)
    {
        _logger = logger;
    }

    public bool Apply(bool enabled)
    {
        if (!OperatingSystem.IsWindows()) return false;
        try
        {
            using RegistryKey? runKey = Registry.CurrentUser.OpenSubKey(RunKeyPath, writable: true)
                                       ?? Registry.CurrentUser.CreateSubKey(RunKeyPath, writable: true);
            if (runKey == null) return false;
            if (!enabled)
            {
                runKey.DeleteValue(ValueName, throwOnMissingValue: false);
                return true;
            }

            string? exe = Environment.GetEnvironmentVariable("STADIAHUB_APP_EXE");
            if (string.IsNullOrWhiteSpace(exe) || !File.Exists(exe))
            {
                _logger.LogInformation("launchAtLogin 已保存，但当前不是由 StadiaHub.exe 启动，暂不写入注册表");
                return false;
            }
            runKey.SetValue(ValueName, $"\"{exe}\"", RegistryValueKind.String);
            return true;
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "更新 Stadia Hub 开机启动项失败");
            return false;
        }
    }
}
