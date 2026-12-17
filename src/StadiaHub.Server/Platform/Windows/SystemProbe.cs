using System.Diagnostics;
using System.Net.NetworkInformation;
using System.Security.Principal;
using System.Text.RegularExpressions;
using Microsoft.Win32;

namespace StadiaHub.Server.Platform.Windows;

public readonly record struct ProxyRegistryInfo(bool Enabled, string? Server, string? AutoConfigUrl);

public readonly record struct DriverPresence(bool Vigem, bool Hidhide, bool Vbcable);

/// <summary>
/// Cheap read-only Windows facts: registry values, adapter list, driver keys,
/// process names. Every call is defensive and returns a safe default on error.
/// </summary>
public sealed class SystemProbe
{
    private static readonly Regex TunAdapterRegex = new(
        @"(?i)(\bmeta\b|meta\s*tunnel|wintun|mihomo|clash|sing-?box|\btun\b|\butun\b)",
        RegexOptions.Compiled);

    private static readonly Regex WifiAdapterRegex = new(
        @"(?i)(wi-?fi|wireless|wlan)",
        RegexOptions.Compiled);

    public bool IsWindows => OperatingSystem.IsWindows();

    public bool IsElevated()
    {
        if (!OperatingSystem.IsWindows()) return false;
        try
        {
            using var identity = WindowsIdentity.GetCurrent();
            var principal = new WindowsPrincipal(identity);
            return principal.IsInRole(WindowsBuiltInRole.Administrator);
        }
        catch { return false; }
    }

    public ProxyRegistryInfo ReadProxyRegistry()
    {
        if (!OperatingSystem.IsWindows()) return new ProxyRegistryInfo(false, null, null);
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Internet Settings");
            if (key == null) return new ProxyRegistryInfo(false, null, null);

            object? enabledRaw = key.GetValue("ProxyEnable");
            bool enabled = enabledRaw switch
            {
                int i => i != 0,
                long l => l != 0,
                string s when int.TryParse(s, out int p) => p != 0,
                _ => false,
            };
            string? server = key.GetValue("ProxyServer") as string;
            string? autoConfig = key.GetValue("AutoConfigURL") as string;
            return new ProxyRegistryInfo(
                enabled,
                string.IsNullOrWhiteSpace(server) ? null : server.Trim(),
                string.IsNullOrWhiteSpace(autoConfig) ? null : autoConfig.Trim());
        }
        catch { return new ProxyRegistryInfo(false, null, null); }
    }

    /// <summary>Detects a live TUN adapter (Clash Verge "Meta"/Wintun, or similar).</summary>
    public bool IsTunAdapterPresent()
    {
        if (!OperatingSystem.IsWindows()) return false;
        try
        {
            foreach (NetworkInterface ni in NetworkInterface.GetAllNetworkInterfaces())
            {
                if (ni.OperationalStatus != OperationalStatus.Up) continue;
                string description = ni.Description ?? "";
                string name = ni.Name ?? "";
                if (TunAdapterRegex.IsMatch(description) || TunAdapterRegex.IsMatch(name)) return true;
            }
        }
        catch { /* ignore */ }
        return false;
    }

    public bool HasWifiAdapter()
    {
        if (!OperatingSystem.IsWindows()) return false;
        try
        {
            foreach (NetworkInterface ni in NetworkInterface.GetAllNetworkInterfaces())
            {
                if (ni.NetworkInterfaceType == NetworkInterfaceType.Wireless80211) return true;
                if (WifiAdapterRegex.IsMatch(ni.Description ?? "")) return true;
            }
        }
        catch { /* ignore */ }
        return false;
    }

    /// <summary>ICS scope address (e.g. 192.168.137.1); only used when the hotspot is On.</summary>
    public string? ReadSharedAccessScopeAddress()
    {
        if (!OperatingSystem.IsWindows()) return null;
        try
        {
            using var key = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Services\SharedAccess\Parameters");
            string? value = key?.GetValue("ScopeAddress") as string;
            return string.IsNullOrWhiteSpace(value) ? null : value.Trim();
        }
        catch { return null; }
    }

    public DriverPresence ReadDrivers()
    {
        if (!OperatingSystem.IsWindows()) return new DriverPresence(false, false, false);
        string driversDir = Path.Combine(Environment.SystemDirectory, "drivers");
        bool vigem = File.Exists(Path.Combine(driversDir, "ViGEmBus.sys")) ||
                     RegistryKeyExists(@"SYSTEM\CurrentControlSet\Services\ViGEmBus");
        bool hidhide = File.Exists(Path.Combine(driversDir, "HidHide.sys")) ||
                       RegistryKeyExists(@"SYSTEM\CurrentControlSet\Services\HidHide");
        bool vbcable = RegistryKeyExists(@"SOFTWARE\VB-Audio\Cable") ||
                       RegistryKeyExists(@"SOFTWARE\WOW6432Node\VB-Audio\Cable") ||
                       RegistryKeyExists(@"SYSTEM\CurrentControlSet\Services\VBAudioVBCable") ||
                       RegistryKeyExists(@"SYSTEM\CurrentControlSet\Services\VBAudioVBCable_WDM") ||
                       RegistryKeyExists(@"SYSTEM\CurrentControlSet\Services\VBAudioVBCable_New");
        return new DriverPresence(vigem, hidhide, vbcable);
    }

    public HashSet<string> GetProcessNames()
    {
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        try
        {
            foreach (Process process in Process.GetProcesses())
            {
                try { names.Add(process.ProcessName); }
                catch { /* process exited */ }
                finally { process.Dispose(); }
            }
        }
        catch { /* ignore */ }
        return names;
    }

    public int? FindProcessId(string processName)
    {
        try
        {
            Process[] processes = Process.GetProcessesByName(processName);
            try
            {
                foreach (Process process in processes)
                {
                    try
                    {
                        int id = process.Id;
                        if (id > 0) return id;
                    }
                    catch { /* exited */ }
                }
            }
            finally
            {
                foreach (Process process in processes) process.Dispose();
            }
        }
        catch { /* ignore */ }
        return null;
    }

    private static bool RegistryKeyExists(string subKey)
    {
        try
        {
            using var key = Registry.LocalMachine.OpenSubKey(subKey);
            return key != null;
        }
        catch { return false; }
    }
}
