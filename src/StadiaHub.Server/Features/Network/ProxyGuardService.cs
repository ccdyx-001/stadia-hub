using System.Text.Json;
using StadiaHub.Server.Configuration;
using StadiaHub.Server.Models;
using StadiaHub.Server.Platform.Windows;

namespace StadiaHub.Server.Features.Network;

public sealed record GuardOperationResult(bool Ok, int StatusCode, string Message, ProxyGuardStatus State);

internal sealed class ProxyGuardJournal
{
    public bool Active { get; set; }
    public bool PausedTun { get; set; }
    public bool ChangedSystemProxy { get; set; }
    public int MixedPort { get; set; }
    public bool OriginalProxyEnabled { get; set; }
    public string? OriginalProxyServer { get; set; }
    public string? OriginalProxyOverride { get; set; }
    public bool RawHasServer { get; set; }
    public bool RawHasOverride { get; set; }
    public string StartedAt { get; set; } = "";
    public string Message { get; set; } = "";
}

/// <summary>
/// The single owner of the "wireless can coexist with proxy" invariant.
///
/// The Windows Mobile Hotspot + Clash TUN combination is unstable on this
/// machine. The guard therefore makes one explicit, reversible trade:
///   * pause TUN via Clash's own local controller,
///   * keep / enable the Windows system proxy to the Clash mixed port,
///   * never allow TUN restoration while hotspot or receiver is still active.
/// Every intermediate choice is journaled before the network change so a
/// crash leaves the user online (TUN off, system proxy on), never disconnected.
/// </summary>
public sealed class ProxyGuardService
{
    private readonly RuntimePaths _paths;
    private readonly ClashPipeApi _clash;
    private readonly SystemProxyController _systemProxy;
    private readonly SystemProbe _system;
    private readonly ProxyProbe _proxyProbe;
    private readonly HotspotProbe _hotspotProbe;
    private readonly ReceiverProbe _receiverProbe;
    private readonly ILogger<ProxyGuardService> _logger;
    private readonly SemaphoreSlim _gate = new(1, 1);
    private readonly string _journalPath;
    private ProxyGuardJournal? _journal;
    private ProxyGuardStatus _status = new() { State = "standby", Message = "等待检测" };

    public ProxyGuardService(
        RuntimePaths paths,
        ClashPipeApi clash,
        SystemProxyController systemProxy,
        SystemProbe system,
        ProxyProbe proxyProbe,
        HotspotProbe hotspotProbe,
        ReceiverProbe receiverProbe,
        ILogger<ProxyGuardService> logger)
    {
        _paths = paths;
        _clash = clash;
        _systemProxy = systemProxy;
        _system = system;
        _proxyProbe = proxyProbe;
        _hotspotProbe = hotspotProbe;
        _receiverProbe = receiverProbe;
        _logger = logger;
        _journalPath = Path.Combine(paths.DataDir, "proxy-guard.json");
        LoadJournal();
    }

    public bool IsActive => _status.Active;
    public bool PausedTun => _status.PausedTun;

    /// <summary>Compose the status exposed by /api/status. Never mutates live state.</summary>
    public ProxyGuardStatus Compose(ProxyObservation proxy)
    {
        if (_status.Active) return Clone(_status);
        bool proxyOk = proxy.SystemProxyEnabled && proxy.EndpointReachable && !proxy.TunEnabled;
        if (proxy.TunEnabled)
            return new ProxyGuardStatus { State = "standby", Active = false, PausedTun = false, Message = "TUN 已开启，热点共存前应先暂停 TUN" };
        if (proxyOk)
            return new ProxyGuardStatus { State = "standby", Active = false, PausedTun = false, Message = "系统代理可用" };
        if (proxy.SystemProxyEnabled)
            return new ProxyGuardStatus { State = "standby", Active = false, PausedTun = false, Message = $"系统代理已开启，但混合端口 :{proxy.MixedPort} 不可达" };
        if (proxy.Detected)
            return new ProxyGuardStatus { State = "standby", Active = false, PausedTun = false, Message = $"已检测到 {proxy.Product}，系统代理未开启" };
        return new ProxyGuardStatus { State = "standby", Active = false, PausedTun = false, Message = "未检测到本地代理" };
    }

    public async Task<GuardOperationResult> EnableAsync(CancellationToken ct = default)
    {
        await _gate.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            if (_status.Active)
                return Result(true, 200, _status.Message);

            ProxyObservation proxy = await _proxyProbe.ReadAsync(ct).ConfigureAwait(false);
            SystemProxySnapshot originalProxy = _systemProxy.Read();
            var journal = new ProxyGuardJournal
            {
                Active = false,
                MixedPort = proxy.MixedPort,
                OriginalProxyEnabled = originalProxy.Enabled,
                OriginalProxyServer = originalProxy.Server,
                OriginalProxyOverride = originalProxy.Override,
                RawHasServer = originalProxy.RawHasServer,
                RawHasOverride = originalProxy.RawHasOverride,
                StartedAt = DateTimeOffset.Now.ToString("o"),
            };

            bool pausedTun = false;
            if (proxy.TunEnabled)
            {
                ClashConfigState config = await _clash.GetConfigAsync(ct).ConfigureAwait(false);
                if (!config.Available)
                    return Result(false, 409, config.Error ?? "无法连接 Clash 控制接口，不能安全暂停 TUN", Compose(proxy));
                (bool ok, string message) = await _clash.SetTunEnabledAsync(false, ct).ConfigureAwait(false);
                if (!ok)
                    return Result(false, 409, message, Compose(proxy));

                // Persist intent immediately: if the process dies now, system
                // proxy remains the safe route and next launch sees the journal.
                journal.PausedTun = true;
                journal.Active = true;
                journal.Message = "正在暂停 TUN 并保护系统代理…";
                SaveJournal(journal);
                pausedTun = true;
                if (!await WaitForTunAsync(false, TimeSpan.FromSeconds(5), ct).ConfigureAwait(false))
                {
                    (bool restored, _) = await _clash.SetTunEnabledAsync(true, ct).ConfigureAwait(false);
                    journal.Active = false;
                    journal.PausedTun = false;
                    journal.Message = restored ? "TUN 未能及时停止，已恢复原状态" : "TUN 未能及时停止，请手动检查 Clash";
                    SaveJournal(journal);
                    return Result(false, 409, journal.Message, Compose(await _proxyProbe.ReadAsync(ct).ConfigureAwait(false)));
                }
            }

            bool changedSystemProxy = false;
            bool needsSystemProxy = proxy.Detected && proxy.MixedPort > 0;
            bool proxyAlreadyPointsToMixed = originalProxy.Enabled &&
                !string.IsNullOrWhiteSpace(originalProxy.Server) &&
                originalProxy.Server.Contains($":{proxy.MixedPort}", StringComparison.Ordinal);
            if (needsSystemProxy && !proxyAlreadyPointsToMixed)
            {
                journal.ChangedSystemProxy = true;
                journal.Active = true;
                journal.Message = "正在启用系统代理…";
                SaveJournal(journal);
                if (!_systemProxy.SetEnabledForPort(proxy.MixedPort))
                {
                    if (pausedTun)
                    {
                        await _clash.SetTunEnabledAsync(true, ct).ConfigureAwait(false);
                        await WaitForTunAsync(true, TimeSpan.FromSeconds(4), ct).ConfigureAwait(false);
                    }
                    journal.Active = false;
                    journal.PausedTun = false;
                    journal.ChangedSystemProxy = false;
                    journal.Message = "无法启用 Windows 系统代理，已回滚";
                    SaveJournal(journal);
                    return Result(false, 500, journal.Message, Compose(await _proxyProbe.ReadAsync(ct).ConfigureAwait(false)));
                }
                changedSystemProxy = true;
            }

            journal.Active = true;
            journal.PausedTun = pausedTun;
            journal.ChangedSystemProxy = changedSystemProxy;
            journal.Message = BuildActiveMessage(pausedTun, changedSystemProxy, proxy);
            SaveJournal(journal);
            _journal = journal;
            _status = new ProxyGuardStatus
            {
                State = "active",
                Active = true,
                PausedTun = pausedTun,
                Message = journal.Message,
            };
            _logger.LogInformation("共存保护已启用: pausedTun={PausedTun}, changedSystemProxy={Changed}, port={Port}",
                pausedTun, changedSystemProxy, proxy.MixedPort);
            return Result(true, 200, journal.Message);
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task<GuardOperationResult> DisableAsync(CancellationToken ct = default)
    {
        await _gate.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            if (!_status.Active)
                return Result(true, 200, "当前没有启用共存保护");

            HotspotObservation hotspot = await _hotspotProbe.ReadAsync(ct).ConfigureAwait(false);
            if (string.Equals(hotspot.State, "On", StringComparison.OrdinalIgnoreCase))
                return Result(false, 409, "请先关闭 5GHz 热点，再恢复原代理模式", Clone(_status));
            ReceiverObservation receiver = await _receiverProbe.ReadAsync(ct).ConfigureAwait(false);
            if (receiver.Running)
                return Result(false, 409, "请先停止 Stadiacast 接收端，再恢复原代理模式", Clone(_status));

            ProxyGuardJournal? journal = _journal;
            if (journal == null)
            {
                _status = new ProxyGuardStatus { State = "standby", Message = "未找到可恢复的保护记录" };
                return Result(true, 200, _status.Message);
            }

            if (journal.PausedTun)
            {
                (bool ok, string message) = await _clash.SetTunEnabledAsync(true, ct).ConfigureAwait(false);
                if (!ok)
                    return Result(false, 409, message, Clone(_status));
                if (!await WaitForTunAsync(true, TimeSpan.FromSeconds(5), ct).ConfigureAwait(false))
                    return Result(false, 409, "TUN 尚未重新出现，原状态记录已保留；请检查 Clash 后重试", Clone(_status));
            }

            if (journal.ChangedSystemProxy)
            {
                var original = new SystemProxySnapshot(
                    journal.OriginalProxyEnabled,
                    journal.OriginalProxyServer,
                    journal.OriginalProxyOverride,
                    journal.RawHasServer,
                    journal.RawHasOverride);
                _systemProxy.Restore(original);
            }

            DeleteJournal();
            _journal = null;
            _status = new ProxyGuardStatus
            {
                State = "standby",
                Active = false,
                PausedTun = false,
                Message = journal.PausedTun ? "已恢复原 TUN 代理模式" : "已退出共存保护",
            };
            _logger.LogInformation("共存保护已收束: restoredTun={RestoredTun}, restoredSystemProxy={RestoredSystemProxy}",
                journal.PausedTun, journal.ChangedSystemProxy);
            return Result(true, 200, _status.Message);
        }
        finally
        {
            _gate.Release();
        }
    }

    /// <summary>Called by the receiver/hotspot controllers before they stop, to avoid stale conflicts.</summary>
    public async Task<bool> WaitForHotspotOffAsync(CancellationToken ct)
    {
        for (int i = 0; i < 12; i++)
        {
            HotspotObservation h = await _hotspotProbe.ReadAsync(ct).ConfigureAwait(false);
            if (!string.Equals(h.State, "On", StringComparison.OrdinalIgnoreCase)) return true;
            await Task.Delay(350, ct).ConfigureAwait(false);
        }
        return false;
    }

    private static string BuildActiveMessage(bool pausedTun, bool changedSystemProxy, ProxyObservation proxy)
    {
        if (pausedTun && changedSystemProxy) return $"TUN 已暂停，系统代理已启用 :{proxy.MixedPort}；可安全开启无线链路。";
        if (pausedTun) return $"TUN 已暂停，系统代理保持在线 :{proxy.MixedPort}；可安全开启无线链路。";
        if (changedSystemProxy) return $"系统代理已启用 :{proxy.MixedPort}；可安全开启无线链路。";
        if (proxy.Detected) return "代理已处于可共存状态；可安全开启无线链路。";
        return "未检测到本地代理；已记录共存保护，不修改网络设置。";
    }

    private async Task<bool> WaitForTunAsync(bool expectedPresent, TimeSpan timeout, CancellationToken ct)
    {
        DateTime deadline = DateTime.UtcNow + timeout;
        while (DateTime.UtcNow < deadline)
        {
            if (_system.IsTunAdapterPresent() == expectedPresent) return true;
            await Task.Delay(180, ct).ConfigureAwait(false);
        }
        return _system.IsTunAdapterPresent() == expectedPresent;
    }

    private GuardOperationResult Result(bool ok, int code, string message) =>
        Result(ok, code, message, _status.Active ? Clone(_status) : new ProxyGuardStatus { State = "standby", Message = message });

    private GuardOperationResult Result(bool ok, int code, string message, ProxyGuardStatus state) =>
        new(ok, code, message, Clone(state));

    private static ProxyGuardStatus Clone(ProxyGuardStatus s) => new()
    {
        State = s.State, Active = s.Active, PausedTun = s.PausedTun, Message = s.Message,
    };

    private void LoadJournal()
    {
        try
        {
            if (!File.Exists(_journalPath)) return;
            ProxyGuardJournal? journal = JsonSerializer.Deserialize<ProxyGuardJournal>(File.ReadAllText(_journalPath));
            if (journal is not { Active: true }) return;
            _journal = journal;
            _status = new ProxyGuardStatus
            {
                State = "active",
                Active = true,
                PausedTun = journal.PausedTun,
                Message = string.IsNullOrWhiteSpace(journal.Message) ? "上次退出时共存保护仍处于启用状态" : journal.Message,
            };
            _logger.LogWarning("检测到上次运行遗留的共存保护记录：TUN 暂停={PausedTun}，系统代理变更={Changed}",
                journal.PausedTun, journal.ChangedSystemProxy);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "读取共存保护日志失败");
        }
    }

    private void SaveJournal(ProxyGuardJournal journal)
    {
        try
        {
            Directory.CreateDirectory(_paths.DataDir);
            string temp = _journalPath + ".tmp";
            File.WriteAllText(temp, JsonSerializer.Serialize(journal, new JsonSerializerOptions { WriteIndented = true }));
            File.Move(temp, _journalPath, overwrite: true);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "写入共存保护日志失败");
        }
    }

    private void DeleteJournal()
    {
        try { if (File.Exists(_journalPath)) File.Delete(_journalPath); }
        catch (Exception ex) { _logger.LogDebug(ex, "删除共存保护日志失败"); }
    }
}
