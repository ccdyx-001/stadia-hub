using System.Text;
using System.Text.Json;
using StadiaHub.Server.Common;
using StadiaHub.Server.Configuration;
using StadiaHub.Server.Models;
using StadiaHub.Server.Platform.Windows;

namespace StadiaHub.Server.Features.Settings;

public sealed record SettingsUpdateOutcome(
    bool Ok, SettingsDto Settings, string? Error, bool DemoModeSpecified, int ErrorStatus = 400);

/// <summary>
/// Owns user preferences: tolerant loading, strict validation of incoming
/// patches, atomic persistence and a concurrency gate. Unknown fields are
/// ignored; known fields with the wrong type/range reject the whole request.
/// </summary>
public sealed class SettingsService
{
    public const int MinTelemetryRateHz = 30;
    public const int MaxTelemetryRateHz = 250;
    private static readonly string[] AllowedGamepadModes = { "xbox", "ps4" };

    private readonly string _filePath;
    private readonly ILogger<SettingsService> _logger;
    private readonly StartupRegistrationService _startup;
    private readonly SemaphoreSlim _gate = new(1, 1);
    private SettingsDto _current;

    public SettingsService(RuntimePaths paths, StartupRegistrationService startup, ILogger<SettingsService> logger)
    {
        _filePath = paths.SettingsFile;
        _startup = startup;
        _logger = logger;
        _current = LoadFromDisk();
        // Keep a previously chosen single-app login preference pointed at the
        // current StadiaHub.exe. When running the server alone (no app env)
        // this is a harmless no-op for enabled=true.
        if (_current.LaunchAtLogin) _startup.Apply(true);
    }

    public SettingsDto Current => Volatile.Read(ref _current);

    public string FilePath => _filePath;

    /// <summary>
    /// Applies a (possibly partial) JSON patch. On validation or write failure
    /// the in-memory settings stay untouched and the caller gets a message.
    /// </summary>
    public async Task<SettingsUpdateOutcome> PatchAsync(JsonElement patch, CancellationToken ct)
    {
        await _gate.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            SettingsDto current = Current;
            if (!TryMergePatch(patch, current, out SettingsDto next, out bool demoSpecified, out string? error))
            {
                return new SettingsUpdateOutcome(false, current, error, false);
            }

            if (!next.Equals(current))
            {
                try
                {
                    await PersistAsync(next, ct).ConfigureAwait(false);
                }
                catch (OperationCanceledException) when (ct.IsCancellationRequested)
                {
                    throw;
                }
                catch (Exception ex)
                {
                    _logger.LogError(ex, "写入设置文件失败: {Path}", _filePath);
                    return new SettingsUpdateOutcome(false, current, "无法保存设置文件，请检查数据目录写入权限。", demoSpecified, 500);
                }
                Volatile.Write(ref _current, next);
                if (next.LaunchAtLogin != current.LaunchAtLogin)
                    _startup.Apply(next.LaunchAtLogin);
            }
            return new SettingsUpdateOutcome(true, next, null, demoSpecified);
        }
        finally
        {
            _gate.Release();
        }
    }

    /// <summary>
    /// Persists the live demo switch into settings.demoMode. The in-memory copy
    /// is updated even if the disk write fails so GET /api/settings stays
    /// consistent with the running demo signal. Returns whether it persisted.
    /// </summary>
    public async Task<bool> SetDemoModeAsync(bool enabled, CancellationToken ct)
    {
        await _gate.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            SettingsDto current = Current;
            SettingsDto next = current with { DemoMode = enabled };
            if (next.Equals(current)) return true;

            bool persisted = true;
            try
            {
                await PersistAsync(next, ct).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested)
            {
                Volatile.Write(ref _current, next);
                throw;
            }
            catch (Exception ex)
            {
                persisted = false;
                _logger.LogError(ex, "保存 demoMode 失败: {Path}", _filePath);
            }
            Volatile.Write(ref _current, next);
            return persisted;
        }
        finally
        {
            _gate.Release();
        }
    }

    /// <summary>Used for the --demo startup flag: reflect live state without writing the file.</summary>
    public void OverrideDemoModeInMemory(bool enabled)
    {
        SettingsDto current = Current;
        if (current.DemoMode != enabled) Volatile.Write(ref _current, current with { DemoMode = enabled });
    }

    /// <summary>Validates and merges a partial patch against <paramref name="current"/>.</summary>
    public static bool TryMergePatch(
        JsonElement patch,
        SettingsDto current,
        out SettingsDto next,
        out bool demoModeSpecified,
        out string? error)
    {
        next = current;
        demoModeSpecified = false;
        error = null;

        if (patch.ValueKind != JsonValueKind.Object)
        {
            error = "请求体必须是 JSON 对象";
            return false;
        }

        bool animations = current.Animations;
        bool demoMode = current.DemoMode;
        string gamepadMode = current.PreferredGamepadMode;
        int telemetryRateHz = current.TelemetryRateHz;
        bool launchAtLogin = current.LaunchAtLogin;
        bool reduceMotion = current.ReduceMotion;

        foreach (JsonProperty property in patch.EnumerateObject())
        {
            switch (property.Name.ToLowerInvariant())
            {
                case "animations":
                    if (!TryGetBool(property.Value, out animations))
                    {
                        error = "animations 必须为布尔值";
                        return false;
                    }
                    break;
                case "demomode":
                    demoModeSpecified = true;
                    if (!TryGetBool(property.Value, out demoMode))
                    {
                        error = "demoMode 必须为布尔值";
                        return false;
                    }
                    break;
                case "preferredgamepadmode":
                    if (property.Value.ValueKind != JsonValueKind.String)
                    {
                        error = "preferredGamepadMode 必须为字符串（xbox 或 ps4）";
                        return false;
                    }
                    string candidateMode = (property.Value.GetString() ?? "").Trim().ToLowerInvariant();
                    if (!AllowedGamepadModes.Contains(candidateMode, StringComparer.Ordinal))
                    {
                        error = "preferredGamepadMode 仅支持 xbox 或 ps4";
                        return false;
                    }
                    gamepadMode = candidateMode;
                    break;
                case "telemetryratehz":
                    if (property.Value.ValueKind != JsonValueKind.Number ||
                        !property.Value.TryGetInt32(out int candidateRate) ||
                        candidateRate < MinTelemetryRateHz || candidateRate > MaxTelemetryRateHz)
                    {
                        error = $"telemetryRateHz 必须为 {MinTelemetryRateHz}–{MaxTelemetryRateHz} 的整数";
                        return false;
                    }
                    telemetryRateHz = candidateRate;
                    break;
                case "launchatlogin":
                    if (!TryGetBool(property.Value, out launchAtLogin))
                    {
                        error = "launchAtLogin 必须为布尔值";
                        return false;
                    }
                    break;
                case "reducemotion":
                    if (!TryGetBool(property.Value, out reduceMotion))
                    {
                        error = "reduceMotion 必须为布尔值";
                        return false;
                    }
                    break;
                default:
                    break; // unknown fields are deliberately ignored
            }
        }

        next = current with
        {
            Animations = animations,
            DemoMode = demoMode,
            PreferredGamepadMode = gamepadMode,
            TelemetryRateHz = telemetryRateHz,
            LaunchAtLogin = launchAtLogin,
            ReduceMotion = reduceMotion,
        };
        return true;
    }

    private SettingsDto LoadFromDisk()
    {
        try
        {
            if (!File.Exists(_filePath)) return new SettingsDto();
            string text = File.ReadAllText(_filePath, Encoding.UTF8);
            if (string.IsNullOrWhiteSpace(text)) return new SettingsDto();

            using JsonDocument document = JsonDocument.Parse(text, new JsonDocumentOptions
            {
                AllowTrailingCommas = true,
                CommentHandling = JsonCommentHandling.Skip,
            });
            if (document.RootElement.ValueKind != JsonValueKind.Object)
            {
                _logger.LogWarning("设置文件根节点不是对象，使用默认设置: {Path}", _filePath);
                return new SettingsDto();
            }

            var defaults = new SettingsDto();
            bool animations = defaults.Animations;
            bool demoMode = defaults.DemoMode;
            string gamepadMode = defaults.PreferredGamepadMode;
            int telemetryRateHz = defaults.TelemetryRateHz;
            bool launchAtLogin = defaults.LaunchAtLogin;
            bool reduceMotion = defaults.ReduceMotion;

            foreach (JsonProperty property in document.RootElement.EnumerateObject())
            {
                switch (property.Name.ToLowerInvariant())
                {
                    case "animations":
                        if (TryGetBool(property.Value, out bool a)) animations = a;
                        break;
                    case "demomode":
                        if (TryGetBool(property.Value, out bool d)) demoMode = d;
                        break;
                    case "preferredgamepadmode":
                        if (property.Value.ValueKind == JsonValueKind.String)
                        {
                            string mode = (property.Value.GetString() ?? "").Trim().ToLowerInvariant();
                            if (AllowedGamepadModes.Contains(mode, StringComparer.Ordinal)) gamepadMode = mode;
                        }
                        break;
                    case "telemetryratehz":
                        if (property.Value.ValueKind == JsonValueKind.Number &&
                            property.Value.TryGetInt32(out int rate) &&
                            rate >= MinTelemetryRateHz && rate <= MaxTelemetryRateHz)
                        {
                            telemetryRateHz = rate;
                        }
                        break;
                    case "launchatlogin":
                        if (TryGetBool(property.Value, out bool l)) launchAtLogin = l;
                        break;
                    case "reducemotion":
                        if (TryGetBool(property.Value, out bool r)) reduceMotion = r;
                        break;
                }
            }

            return new SettingsDto
            {
                Animations = animations,
                DemoMode = demoMode,
                PreferredGamepadMode = gamepadMode,
                TelemetryRateHz = telemetryRateHz,
                LaunchAtLogin = launchAtLogin,
                ReduceMotion = reduceMotion,
            };
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "读取设置文件失败，使用默认设置: {Path}", _filePath);
            return new SettingsDto();
        }
    }

    private async Task PersistAsync(SettingsDto settings, CancellationToken ct)
    {
        string? directory = Path.GetDirectoryName(_filePath);
        if (!string.IsNullOrEmpty(directory)) Directory.CreateDirectory(directory);

        string json = JsonSerializer.Serialize(settings, JsonDefaults.IndentedOptions) + Environment.NewLine;
        string tempPath = _filePath + ".tmp";
        try
        {
            await File.WriteAllTextAsync(tempPath, json, new UTF8Encoding(false), ct).ConfigureAwait(false);
            File.Move(tempPath, _filePath, overwrite: true);
        }
        catch
        {
            try { if (File.Exists(tempPath)) File.Delete(tempPath); } catch { /* best effort */ }
            throw;
        }
    }

    private static bool TryGetBool(JsonElement element, out bool value)
    {
        switch (element.ValueKind)
        {
            case JsonValueKind.True:
                value = true;
                return true;
            case JsonValueKind.False:
                value = false;
                return true;
            default:
                value = false;
                return false;
        }
    }
}
