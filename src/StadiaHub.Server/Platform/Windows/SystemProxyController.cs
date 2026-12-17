using System.Runtime.InteropServices;
using Microsoft.Win32;

namespace StadiaHub.Server.Platform.Windows;

public sealed record SystemProxySnapshot(
    bool Enabled,
    string? Server,
    string? Override,
    bool RawHasServer,
    bool RawHasOverride);

/// <summary>
/// Reads and writes only the per-user WinINET proxy registry values. Used by
/// the coexistence guard *after* TUN is paused, ensuring applications that
/// honour Windows' system proxy keep working while the hotspot is active.
/// Original values are owned by <c>ProxyGuardService</c> and restored on exit.
/// </summary>
public sealed class SystemProxyController
{
    private const string InternetSettingsKey = @"Software\Microsoft\Windows\CurrentVersion\Internet Settings";
    private const int InternetOptionRefresh = 37;
    private const int InternetOptionSettingsChanged = 39;

    private readonly ILogger<SystemProxyController> _logger;

    public SystemProxyController(ILogger<SystemProxyController> logger)
    {
        _logger = logger;
    }

    public SystemProxySnapshot Read()
    {
        try
        {
            using RegistryKey? key = Registry.CurrentUser.OpenSubKey(InternetSettingsKey, writable: false);
            if (key == null) return new SystemProxySnapshot(false, null, null, false, false);
            int enabled = key.GetValue("ProxyEnable") is int i ? i : 0;
            string? server = key.GetValue("ProxyServer") as string;
            string? bypass = key.GetValue("ProxyOverride") as string;
            return new SystemProxySnapshot(enabled != 0, server, bypass, server != null, bypass != null);
        }
        catch (Exception ex)
        {
            _logger.LogDebug(ex, "读取系统代理注册表失败");
            return new SystemProxySnapshot(false, null, null, false, false);
        }
    }

    public bool SetEnabledForPort(int port)
    {
        try
        {
            using RegistryKey key = Registry.CurrentUser.CreateSubKey(InternetSettingsKey, writable: true);
            key.SetValue("ProxyEnable", 1, RegistryValueKind.DWord);
            key.SetValue("ProxyServer", $"127.0.0.1:{port}", RegistryValueKind.String);
            NotifyWinInet();
            return true;
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "启用系统代理失败");
            return false;
        }
    }

    public bool Restore(SystemProxySnapshot snapshot)
    {
        try
        {
            using RegistryKey key = Registry.CurrentUser.CreateSubKey(InternetSettingsKey, writable: true);
            key.SetValue("ProxyEnable", snapshot.Enabled ? 1 : 0, RegistryValueKind.DWord);
            if (snapshot.RawHasServer)
                key.SetValue("ProxyServer", snapshot.Server ?? "", RegistryValueKind.String);
            else
                key.DeleteValue("ProxyServer", throwOnMissingValue: false);
            if (snapshot.RawHasOverride)
                key.SetValue("ProxyOverride", snapshot.Override ?? "", RegistryValueKind.String);
            NotifyWinInet();
            return true;
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "恢复系统代理设置失败");
            return false;
        }
    }

    public void NotifyWinInet()
    {
        try
        {
            InternetSetOption(IntPtr.Zero, InternetOptionSettingsChanged, IntPtr.Zero, 0);
            InternetSetOption(IntPtr.Zero, InternetOptionRefresh, IntPtr.Zero, 0);
        }
        catch (Exception ex)
        {
            _logger.LogDebug(ex, "通知 WinINET 刷新代理设置失败");
        }
    }

    [DllImport("wininet.dll", SetLastError = true)]
    private static extern bool InternetSetOption(IntPtr hInternet, int dwOption, IntPtr lpBuffer, int dwBufferLength);
}
