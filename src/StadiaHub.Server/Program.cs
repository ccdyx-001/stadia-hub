using System.Net;
using System.Text;
using System.Text.Json;
using StadiaHub.Server.Common;
using StadiaHub.Server.Configuration;
using StadiaHub.Server.Endpoints;
using StadiaHub.Server.Features.Demo;
using StadiaHub.Server.Features.Diagnostics;
using StadiaHub.Server.Features.Drivers;
using StadiaHub.Server.Features.Firmware;
using StadiaHub.Server.Features.Network;
using StadiaHub.Server.Features.Settings;
using StadiaHub.Server.Features.Streaming;
using StadiaHub.Server.Features.System;
using StadiaHub.Server.Features.Telemetry;
using StadiaHub.Server.Models;
using StadiaHub.Server.Platform.Windows;
using StadiaHub.Server.WebUi;

namespace StadiaHub.Server;

public static class Program
{
    public static async Task<int> Main(string[] args)
    {
        try { Console.OutputEncoding = Encoding.UTF8; } catch { /* redirected console */ }

        AppOptions options = AppOptionsParser.Parse(args);
        if (options.ShowHelp)
        {
            Console.WriteLine(AppOptionsParser.Usage);
            return 0;
        }
        if (options.Error != null)
        {
            Console.Error.WriteLine("参数错误: " + options.Error);
            Console.Error.WriteLine();
            Console.Error.WriteLine(AppOptionsParser.Usage);
            return 2;
        }

        int port = options.Port ?? ReadEnvPort() ?? AppOptions.DefaultPort;
        RuntimePaths paths = RuntimePaths.Create(options);

        WebApplicationBuilder builder = WebApplication.CreateBuilder(new WebApplicationOptions
        {
            Args = Array.Empty<string>(),
        });
        // Bind loopback only. UseUrls overrides ASPNETCORE_URLS / --urls-style config.
        builder.WebHost.UseUrls($"http://127.0.0.1:{port}");
        builder.WebHost.ConfigureKestrel(kestrel =>
        {
            kestrel.AddServerHeader = false;
            kestrel.Limits.MaxRequestBodySize = 1024 * 1024;
        });
        builder.Logging.AddFilter("Microsoft.AspNetCore", LogLevel.Warning);
        builder.Logging.AddFilter("Microsoft.Extensions.Hosting", LogLevel.Warning);
        builder.Logging.AddFilter("System.Net.Http.HttpClient", LogLevel.Warning);

        RegisterServices(builder.Services, paths);
        WebApplication app = builder.Build();

        // Resolve settings/demo before hosted services start so the synchronous
        // --demo flag and the persisted demoMode preference are already applied.
        SettingsService settings = app.Services.GetRequiredService<SettingsService>();
        DemoState demo = app.Services.GetRequiredService<DemoState>();
        bool initialDemo = options.Demo || settings.Current.DemoMode;
        if (options.Demo && !settings.Current.DemoMode) settings.OverrideDemoModeInMemory(true);
        demo.Set(initialDemo);

        // Last-resort JSON error envelope for /api exceptions (before a response starts).
        app.Use(async (context, next) =>
        {
            try
            {
                await next();
            }
            catch (OperationCanceledException) when (context.RequestAborted.IsCancellationRequested) { }
            catch (Exception ex) when (context.Request.Path.StartsWithSegments("/api") && !context.Response.HasStarted)
            {
                app.Logger.LogError(ex, "未处理的 API 异常: {Method} {Path}", context.Request.Method, context.Request.Path);
                context.Response.Clear();
                context.Response.StatusCode = StatusCodes.Status500InternalServerError;
                context.Response.ContentType = "application/json; charset=utf-8";
                context.Response.Headers.CacheControl = "no-store";
                string body = JsonSerializer.Serialize(
                    new ApiErrorDto { Error = "internal_error", Message = "服务内部错误，请稍后重试" },
                    JsonDefaults.Options);
                await context.Response.WriteAsync(body);
            }
        });

        app.UseStadiaHubWebUi(paths);
    app.MapStadiaHubApi();
    app.MapStadiaHubNetworkApi();
    app.MapStadiaHubDriverApi();
    app.MapStadiaHubRawHidApi();
    app.MapStadiaHubHandshakeApi();
        app.MapStreamEndpoint();

        app.Lifetime.ApplicationStarted.Register(() =>
        {
            Console.WriteLine();
            Console.WriteLine($"  Stadia Hub Server v{AppInfo.Version}");
            Console.WriteLine($"  Local URL   http://127.0.0.1:{port}  (loopback only)");
            Console.WriteLine($"  Web UI      {paths.WebRoot} {(paths.WebRootExists ? "[found]" : "[MISSING]")}");
            Console.WriteLine($"  Runtime     {paths.RuntimeDir}");
            Console.WriteLine($"  Data        {paths.DataDir}");
            Console.WriteLine($"  Telemetry   {settings.Current.TelemetryRateHz} Hz{(initialDemo ? " · demo signal ON" : "")}");
            Console.WriteLine("  Press Ctrl+C to stop.");
            Console.WriteLine();
        });

        try
        {
            await app.RunAsync();
            return 0;
        }
        catch (IOException ex)
        {
            Console.Error.WriteLine($"无法启动服务: {ex.Message}");
            Console.Error.WriteLine($"请确认端口 {port} 未被占用（服务只监听 127.0.0.1）。");
            return 1;
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine("服务异常退出: " + ex.Message);
            return 1;
        }
    }

    private static void RegisterServices(IServiceCollection services, RuntimePaths paths)
    {
        // Configuration / shared state
        services.AddSingleton(paths);
        services.AddSingleton<DemoState>();
        services.AddSingleton<SseHub>();
        services.AddSingleton<SettingsService>();

        // Read-only platform probes
        services.AddSingleton<SystemProbe>();
        services.AddSingleton<XInputProbe>();
        services.AddSingleton<PowerShellProbe>();
        services.AddSingleton<StartupRegistrationService>();
        services.AddSingleton<ReceiverProbe>();
        services.AddSingleton<HotspotProbe>();
        services.AddSingleton<ProxyProbe>();
        services.AddSingleton<ClashPipeApi>();
        services.AddSingleton<SystemProxyController>();

        // Feature modules
        services.AddSingleton<TelemetryService>();
        services.AddHostedService(sp => sp.GetRequiredService<TelemetryService>());
        services.AddSingleton<DetectionService>();
        services.AddHostedService(sp => sp.GetRequiredService<DetectionService>());
        services.AddSingleton<StatusService>();
        services.AddSingleton<FirmwareService>();
        services.AddSingleton<DeviceProbe>();
        services.AddSingleton<FirmwarePreflightService>();
        services.AddSingleton<FirmwareWriteService>();
        services.AddSingleton<DriverController>();
        services.AddSingleton<RawHidMeasureService>();
        services.AddSingleton<WiredBatteryService>();
        services.AddSingleton<HandshakeDiagnosticsService>();
        services.AddSingleton<DiagnosticsService>();
        services.AddSingleton<ProxyGuardService>();
        services.AddSingleton<WiredBridgeController>();
        services.AddSingleton<ReceiverController>();
        services.AddSingleton<HotspotController>();
        services.AddSingleton<ProvisionController>();
        services.AddSingleton<SseBroadcastService>();
        services.AddHostedService(sp => sp.GetRequiredService<SseBroadcastService>());
    }

    private static int? ReadEnvPort()
    {
        string? text = Environment.GetEnvironmentVariable("STADIAHUB_PORT");
        return int.TryParse(text, out int value) && value is > 0 and <= 65535 ? value : null;
    }
}
