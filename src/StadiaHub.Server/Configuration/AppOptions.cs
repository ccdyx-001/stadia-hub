using System.Globalization;

namespace StadiaHub.Server.Configuration;

/// <summary>Command line options accepted by the console host.</summary>
public sealed record AppOptions
{
    public const int DefaultPort = 5188;

    /// <summary>Loopback TCP port. Null means "not supplied on the command line".</summary>
    public int? Port { get; init; }
    public bool Demo { get; init; }
    public string? WebRoot { get; init; }
    public string? DataDir { get; init; }
    public string? RuntimeDir { get; init; }
    public bool ShowHelp { get; init; }
    public string? Error { get; init; }
}

public static class AppOptionsParser
{
    public const string Usage = """
            Stadia Hub Server 0.5.5

        用法 / Usage:
          StadiaHub.Server [--port <1-65535>] [--demo] [--web-root <dir>] [--data-dir <dir>] [--runtime-dir <dir>]

        选项 / Options:
          --port <n>        仅监听 127.0.0.1 的端口（默认 5188，可用 STADIAHUB_PORT 覆盖）
          --demo            启动时开启遥测演示信号（250 Hz 合成帧）
          --web-root <dir>  前端静态目录（默认自动定位 src/StadiaHub.Web/public）
          --data-dir <dir>  设置文件目录（默认 %LOCALAPPDATA%\\StadiaHub，可用 STADIAHUB_DATA_DIR 覆盖）
        --runtime-dir <d> 运行时目录（默认先找 <程序目录>\\runtime；也可用 STADIAHUB_RUNTIME_DIR；兼容旧 D:\\google stadia）
          -h, --help        显示帮助
        """;

    public static AppOptions Parse(string[] args)
    {
        int? port = null;
        bool demo = false, help = false;
        string? webRoot = null, dataDir = null, runtimeDir = null;
        string? error = null;

        for (int i = 0; i < args.Length; i++)
        {
            string arg = args[i];
            string? inlineValue = null;
            int eq = arg.IndexOf('=');
            if (eq > 0)
            {
                inlineValue = arg[(eq + 1)..];
                arg = arg[..eq];
            }

            switch (arg.ToLowerInvariant())
            {
                case "--port":
                    if (!TryTakeValue(args, ref i, inlineValue, out string? portText, out error))
                        return new AppOptions { Error = error };
                    if (!int.TryParse(portText, NumberStyles.None, CultureInfo.InvariantCulture, out int parsed) ||
                        parsed < 1 || parsed > 65535)
                    {
                        return new AppOptions { Error = $"无效端口: {portText}（应为 1–65535）" };
                    }
                    port = parsed;
                    break;
                case "--demo":
                    if (inlineValue != null)
                        return new AppOptions { Error = "--demo 不接受参数值" };
                    demo = true;
                    break;
                case "--web-root":
                    if (!TryTakeValue(args, ref i, inlineValue, out webRoot, out error))
                        return new AppOptions { Error = error };
                    break;
                case "--data-dir":
                    if (!TryTakeValue(args, ref i, inlineValue, out dataDir, out error))
                        return new AppOptions { Error = error };
                    break;
                case "--runtime-dir":
                    if (!TryTakeValue(args, ref i, inlineValue, out runtimeDir, out error))
                        return new AppOptions { Error = error };
                    break;
                case "-h":
                case "--help":
                case "/?":
                    help = true;
                    break;
                default:
                    return new AppOptions { Error = $"未知参数: {args[i]}" };
            }
        }

        return new AppOptions
        {
            Port = port,
            Demo = demo,
            WebRoot = webRoot,
            DataDir = dataDir,
            RuntimeDir = runtimeDir,
            ShowHelp = help,
        };
    }

    private static bool TryTakeValue(string[] args, ref int index, string? inlineValue, out string? value, out string? error)
    {
        if (inlineValue != null)
        {
            value = inlineValue;
            error = string.IsNullOrWhiteSpace(value) ? $"参数 {args[index]} 需要一个值" : null;
            return error == null;
        }

        if (index + 1 >= args.Length)
        {
            value = null;
            error = $"参数 {args[index]} 需要一个值";
            return false;
        }

        value = args[++index];
        error = null;
        return true;
    }
}
