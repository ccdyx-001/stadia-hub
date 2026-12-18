using System.Collections.Concurrent;
using System.Security.Cryptography;
using StadiaHub.Server.Common;
using StadiaHub.Server.Configuration;
using StadiaHub.Server.Features.Diagnostics;
using StadiaHub.Server.Models;

namespace StadiaHub.Server.Features.Firmware;

/// <summary>
/// Read-only firmware library over the existing runtime directories. Files are
/// resolved primary-first with fallback to the archived runtime. SHA-256 is
/// streamed in 64 KB chunks and cached by path + size + mtime. Nothing here
/// writes, copies or flashes firmware.
/// </summary>
public sealed class FirmwareService
{
    private sealed record FirmwareDefinition(
        string Id, string Name, string Description, string FileName, bool Recommended, bool UnderToolData);

    private sealed record HashEntry(long Size, DateTime LastWriteUtc, string Sha256);

    private static readonly FirmwareDefinition[] Definitions =
    {
        new("dual", "双模高刷", "USB 1000 Hz + Wi-Fi 250 Hz",
            "316382_1000hz_wired_250hz_wifi.bin", Recommended: true, UnderToolData: false),
        new("wired_only", "仅 USB 高刷", "USB 1000 Hz · Wi-Fi 原厂 125 Hz",
            "316382_1000hz_wired_only.bin", Recommended: false, UnderToolData: false),
        // Stock 316382 restore image shipped with stadiatool_win.
        new("stock", "原厂固件", "恢复 316382 出厂固件 · Wi-Fi 125 Hz",
            "ota.316382.stable-channel.gotham-pvt-b.da986392604309ea67eab5fa84f747e955f2875c.bin",
            Recommended: false, UnderToolData: true),
    };

    private readonly RuntimePaths _paths;
    private readonly ILogger<FirmwareService> _logger;
    private readonly ConcurrentDictionary<string, HashEntry> _hashCache = new(StringComparer.OrdinalIgnoreCase);
    private readonly SemaphoreSlim _hashGate = new(1, 1);

    public FirmwareService(RuntimePaths paths, ILogger<FirmwareService> logger)
    {
        _paths = paths;
        _logger = logger;
    }

    public int TotalCount => Definitions.Length;

    /// <summary>Cheap count used by /api/status; does not hash anything.</summary>
    public int CountAvailable()
    {
        int count = 0;
        foreach (FirmwareDefinition definition in Definitions)
        {
            if (ResolveFile(definition) != null) count++;
        }
        return count;
    }

    public async Task<List<FirmwareItem>> GetLibraryAsync(CancellationToken ct)
    {
        var items = new List<FirmwareItem>(Definitions.Length);
        foreach (FirmwareDefinition definition in Definitions)
        {
            string? path = ResolveFile(definition);
            if (path == null)
            {
                items.Add(new FirmwareItem
                {
                    Id = definition.Id,
                    Name = definition.Name,
                    Description = definition.Description,
                    FileName = definition.FileName,
                    Path = PreferredPath(definition),
                    Size = 0,
                    Sha256 = null,
                    Recommended = definition.Recommended,
                    Available = false,
                });
                continue;
            }

            var info = new FileInfo(path);
            if (!info.Exists)
            {
                items.Add(new FirmwareItem
                {
                    Id = definition.Id,
                    Name = definition.Name,
                    Description = definition.Description,
                    FileName = definition.FileName,
                    Path = PreferredPath(definition),
                    Size = 0,
                    Sha256 = null,
                    Recommended = definition.Recommended,
                    Available = false,
                });
                continue;
            }

            string sha256 = await GetSha256Async(info, ct).ConfigureAwait(false);
            items.Add(new FirmwareItem
            {
                Id = definition.Id,
                Name = definition.Name,
                Description = definition.Description,
                FileName = definition.FileName,
                Path = info.FullName,
                Size = info.Length,
                Sha256 = sha256,
                Recommended = definition.Recommended,
                Available = true,
            });
        }
        return items;
    }

    public Task<FirmwareStatusDto> GetStatusAsync(CancellationToken ct)
    {
        ToolInventory tools = _paths.GetTools();
        int available = CountAvailable();
        bool runtimeExists = Directory.Exists(_paths.RuntimeDir) ||
                             _paths.FirmwareRoots.Any(Directory.Exists);
        bool directoryExists = Directory.Exists(_paths.FirmwareDisplayDir);

        string message;
        if (available == 0)
            message = $"未找到固件文件，请检查运行时目录（{_paths.FirmwareDisplayDir}；把运行时压缩包解压到程序目录的 runtime 文件夹后重新扫描）。";
        else if (!ToolReport.FirmwareToolsDetected(tools))
            message = $"已找到 {available} 个固件文件，但刷机工具不完整；当前仅提供只读查询。";
        else
            message = $"已找到 {available} 个固件文件与刷机工具；当前仅提供只读查询，不执行刷写。";

        var status = new FirmwareStatusDto
        {
            InstalledToolsDetected = ToolReport.FirmwareToolsDetected(tools),
            RuntimeExists = runtimeExists,
            FirmwareDirectory = _paths.FirmwareDisplayDir,
            FirmwareDirectoryExists = directoryExists,
            AvailableCount = available,
            TotalCount = Definitions.Length,
            FlashingSupported = false,
            FlashInProgress = false,
            ReadOnly = true,
            Tools = ToolReport.ToDto(tools),
            Message = message,
            CheckedAt = AppInfo.UtcNowIso(),
        };
        return Task.FromResult(status);
    }

    private string? ResolveFile(FirmwareDefinition definition)
    {
        foreach (string root in _paths.FirmwareRoots)
        {
            string candidate = definition.UnderToolData
                ? Path.Combine(root, "stadiatool_win", "data", definition.FileName)
                : Path.Combine(root, "out", definition.FileName);
            if (File.Exists(candidate)) return candidate;
        }
        return null;
    }

    private string PreferredPath(FirmwareDefinition definition)
    {
        string root = _paths.FirmwareRoots.Count > 0 ? _paths.FirmwareRoots[0] : _paths.FirmwareDisplayDir;
        return definition.UnderToolData
            ? Path.Combine(root, "stadiatool_win", "data", definition.FileName)
            : Path.Combine(root, "out", definition.FileName);
    }

    private async Task<string> GetSha256Async(FileInfo info, CancellationToken ct)
    {
        await _hashGate.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            info.Refresh();
            if (!info.Exists) throw new FileNotFoundException("固件文件在哈希前消失", info.FullName);
            long size = info.Length;
            DateTime lastWrite = info.LastWriteTimeUtc;

            if (_hashCache.TryGetValue(info.FullName, out HashEntry? cached) &&
                cached.Size == size && cached.LastWriteUtc == lastWrite)
            {
                return cached.Sha256;
            }

            await using (var stream = new FileStream(info.FullName, new FileStreamOptions
            {
                Mode = FileMode.Open,
                Access = FileAccess.Read,
                Share = FileShare.ReadWrite | FileShare.Delete,
                Options = FileOptions.Asynchronous | FileOptions.SequentialScan,
                BufferSize = 1 << 16,
            }))
            using (SHA256 sha = SHA256.Create())
            {
                byte[] hash = await sha.ComputeHashAsync(stream, ct).ConfigureAwait(false);
                string hex = Convert.ToHexString(hash).ToLowerInvariant();
                _hashCache[info.FullName] = new HashEntry(size, lastWrite, hex);
                return hex;
            }
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogError(ex, "计算固件 SHA-256 失败: {Path}", info.FullName);
            throw;
        }
        finally
        {
            _hashGate.Release();
        }
    }
}
