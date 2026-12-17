using System.Text.RegularExpressions;
using StadiaHub.Server.Common;

namespace StadiaHub.Server.Configuration;

/// <summary>Presence of the optional external tools the UI reports on. Read-only probe.</summary>
public sealed record ToolInventory(
    bool Stadiacast,
    bool Stadiatool,
    bool Sdp,
    bool Zadig,
    bool Python,
    bool Powershell,
    bool HotspotHelper)
{
    /// <summary>True when every tool required by the (not yet exposed) flashing workflow exists.</summary>
    public bool FirmwareReady => Stadiatool && Sdp && Zadig && Python;
}

/// <summary>
/// Resolves every filesystem location exactly once. Nothing here writes or
/// changes system state: it only inspects which directories and tools exist.
/// </summary>
public sealed class RuntimePaths
{
    private const string DefaultRuntimeDir = @"D:\google stadia";
    private static readonly Regex StadiaCastVersionRegex =
        new(@"stadiacast-(\d+\.\d+(?:\.\d+)*)", RegexOptions.IgnoreCase | RegexOptions.Compiled);

    public string RepoRoot { get; }
    public string WebRoot { get; }
    public bool WebRootExists => Directory.Exists(WebRoot);
    public string DataDir { get; }
    public string SettingsFile { get; }

    public string RuntimeDir { get; }
    public string RuntimeFallbackDir { get; }
    public IReadOnlyList<string> RuntimeSearchDirs { get; }
    public IReadOnlyList<string> FirmwareRoots { get; }
    public string FirmwareDisplayDir { get; }
    public string HotspotHelperPath { get; }
    public string PowerShellPath { get; }
    public string? StadiaCastExe { get; }
    public string? StadiaCastVersion { get; }
    public bool XInputFound { get; }

    private RuntimePaths(string repoRoot, string webRoot, string dataDir, string runtimeDir,
        string runtimeFallbackDir, IReadOnlyList<string> runtimeSearchDirs, IReadOnlyList<string> firmwareRoots,
        string firmwareDisplayDir, string hotspotHelperPath, string powerShellPath,
        string? stadiaCastExe, bool xinputFound)
    {
        RepoRoot = repoRoot;
        WebRoot = webRoot;
        DataDir = dataDir;
        SettingsFile = Path.Combine(dataDir, "settings.json");
        RuntimeDir = runtimeDir;
        RuntimeFallbackDir = runtimeFallbackDir;
        RuntimeSearchDirs = runtimeSearchDirs;
        FirmwareRoots = firmwareRoots;
        FirmwareDisplayDir = firmwareDisplayDir;
        HotspotHelperPath = hotspotHelperPath;
        PowerShellPath = powerShellPath;
        StadiaCastExe = stadiaCastExe;
        StadiaCastVersion = ResolveStadiaCastVersion(stadiaCastExe);
        XInputFound = xinputFound;
    }

    public static RuntimePaths Create(AppOptions options)
    {
        string repoRoot = DetectRepoRoot();
        string webRoot = ResolveWebRoot(options, repoRoot);
        string dataDir = FirstNonEmpty(
            options.DataDir,
            Environment.GetEnvironmentVariable("STADIAHUB_DATA_DIR"),
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "StadiaHub"),
            Path.Combine(repoRoot, "data"));
        dataDir = Path.GetFullPath(dataDir);

        string primaryRuntime = FirstNonEmpty(
            options.RuntimeDir,
            Environment.GetEnvironmentVariable("STADIAHUB_RUNTIME_DIR"),
            DefaultRuntimeDir);
        primaryRuntime = Path.GetFullPath(primaryRuntime);
        string fallbackRuntime = Path.GetFullPath(Path.Combine(repoRoot, "..", "0.0.1", "software", "runtime"));

        var runtimeSearchDirs = new List<string>();
        AddDistinct(runtimeSearchDirs, primaryRuntime);
        AddDistinct(runtimeSearchDirs, fallbackRuntime);

        string runtimeDir = Directory.Exists(primaryRuntime) ? primaryRuntime
            : Directory.Exists(fallbackRuntime) ? fallbackRuntime
            : primaryRuntime;

        var firmwareRoots = new List<string>();
        AddDistinct(firmwareRoots, Path.Combine(primaryRuntime, "firmware_lab"));
        AddDistinct(firmwareRoots, Path.Combine(fallbackRuntime, "firmware_lab"));

        string firmwareDisplayDir = firmwareRoots
            .Select(root => Path.Combine(root, "out"))
            .FirstOrDefault(Directory.Exists)
            ?? Path.Combine(firmwareRoots[0], "out");

        string hotspotHelper = Path.Combine(repoRoot, "tools", "experiments", "hotspot.ps1");
        string powerShell = ResolvePowerShellPath();
        string? stadiaCastExe = FindStadiaCastExe(runtimeSearchDirs);
        bool xinputFound = ResolveXInputFound();

        return new RuntimePaths(repoRoot, webRoot, dataDir, runtimeDir, fallbackRuntime, runtimeSearchDirs,
            firmwareRoots, firmwareDisplayDir, hotspotHelper, powerShell, stadiaCastExe, xinputFound);
    }

    public ToolInventory GetTools()
    {
        return new ToolInventory(
            Stadiacast: StadiaCastExe != null && File.Exists(StadiaCastExe),
            Stadiatool: FindInRuntime(Path.Combine("firmware_lab", "stadiatool_win", "stadiatool.py")) != null,
            Sdp: FindInRuntime(Path.Combine("firmware_lab", "sdp_win", "win_sdp_overrun.py")) != null,
            Zadig: FindInRuntime(Path.Combine("firmware_lab", "tools", "zadig-2.9.exe")) != null,
            Python: FindInRuntime(Path.Combine(".venv", "Scripts", "python.exe")) != null,
            Powershell: File.Exists(PowerShellPath),
            HotspotHelper: File.Exists(HotspotHelperPath));
    }

    private string? FindInRuntime(string relativePath)
    {
        foreach (string dir in RuntimeSearchDirs)
        {
            string candidate = Path.Combine(dir, relativePath);
            if (File.Exists(candidate)) return candidate;
        }
        return null;
    }

    private static string DetectRepoRoot()
    {
        var starts = new List<string> { AppContext.BaseDirectory, Directory.GetCurrentDirectory() };
        foreach (string start in starts)
        {
            string? dir;
            try { dir = new DirectoryInfo(Path.GetFullPath(start)).FullName; }
            catch { continue; }
            while (!string.IsNullOrEmpty(dir))
            {
                if (Directory.Exists(Path.Combine(dir, "src", "StadiaHub.Web")) ||
                    Directory.Exists(Path.Combine(dir, "src", "StadiaHub.Server")))
                {
                    return dir;
                }
                dir = Path.GetDirectoryName(dir);
            }
        }
        return Directory.GetCurrentDirectory();
    }

    private static string ResolveWebRoot(AppOptions options, string repoRoot)
    {
        var candidates = new List<string>();
        void Add(string? path)
        {
            if (string.IsNullOrWhiteSpace(path)) return;
            try { candidates.Add(Path.GetFullPath(path)); } catch { }
        }

        Add(options.WebRoot);
        Add(Environment.GetEnvironmentVariable("STADIAHUB_WEB_ROOT"));
        Add(Path.Combine(repoRoot, "src", "StadiaHub.Web", "public"));
        string cwd = Directory.GetCurrentDirectory();
        Add(Path.Combine(cwd, "src", "StadiaHub.Web", "public"));
        Add(Path.Combine(cwd, "..", "StadiaHub.Web", "public"));
        Add(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", "StadiaHub.Web", "public"));

        return candidates.FirstOrDefault(Directory.Exists)
            ?? candidates.FirstOrDefault()
            ?? Path.Combine(repoRoot, "src", "StadiaHub.Web", "public");
    }

    private static string ResolvePowerShellPath()
    {
        if (OperatingSystem.IsWindows())
        {
            string candidate = Path.Combine(Environment.SystemDirectory, "WindowsPowerShell", "v1.0", "powershell.exe");
            if (File.Exists(candidate)) return candidate;
            return "powershell.exe";
        }
        return "pwsh";
    }

    private static bool ResolveXInputFound()
    {
        if (!OperatingSystem.IsWindows()) return false;
        string system = Environment.SystemDirectory;
        return File.Exists(Path.Combine(system, "xinput1_4.dll")) ||
               File.Exists(Path.Combine(system, "xinput9_1_0.dll"));
    }

    private static string? FindStadiaCastExe(IReadOnlyList<string> runtimeSearchDirs)
    {
        foreach (string root in runtimeSearchDirs)
        {
            string stadiacastRoot = Path.Combine(root, "stadiacast");
            if (!Directory.Exists(stadiacastRoot)) continue;
            try
            {
                // Layout is <runtime>\stadiacast\stadiacast-<version>-windows-x86_64\stadiacast.exe.
                var found = Directory.EnumerateFiles(stadiacastRoot, "stadiacast.exe", SearchOption.AllDirectories)
                    .OrderBy(p => p, StringComparer.OrdinalIgnoreCase)
                    .FirstOrDefault();
                if (found != null) return found;
            }
            catch (Exception) { /* unreadable runtime is treated as "not installed" */ }
        }
        return null;
    }

    private static string? ResolveStadiaCastVersion(string? exe)
    {
        if (string.IsNullOrEmpty(exe)) return null;
        var match = StadiaCastVersionRegex.Match(exe);
        if (match.Success) return match.Groups[1].Value;
        try
        {
            var info = System.Diagnostics.FileVersionInfo.GetVersionInfo(exe);
            string? v = info.FileVersion ?? info.ProductVersion;
            return string.IsNullOrWhiteSpace(v) ? null : v.Trim();
        }
        catch { return null; }
    }

    private static void AddDistinct(List<string> list, string value)
    {
        if (!list.Contains(value, StringComparer.OrdinalIgnoreCase)) list.Add(value);
    }

    private static string FirstNonEmpty(params string?[] values)
    {
        foreach (string? value in values)
        {
            if (!string.IsNullOrWhiteSpace(value)) return value;
        }
        return AppContext.BaseDirectory;
    }
}
