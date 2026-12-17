using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Shell;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.Wpf;

namespace StadiaHub.App;

/// <summary>
/// Stadia Hub desktop shell. Hosts the local ASP.NET engine in-process and
/// presents the web control deck in a borderless WebView2 window. There are no
/// external launchers, VBS scripts, tray helpers or second background apps.
/// </summary>
public sealed class MainWindow : Window
{
    private readonly WebView2 _webView = new();
    private readonly Grid _root = new();
    private readonly Border _loading;
    private readonly TextBlock _loadingText;
    private readonly HttpClient _http;
    private string _baseUrl = "";
    private int _serverPort;
    private bool _allowClose;
    private bool _shuttingDown;
    private bool _customMaximized;
    private Rect _restoreBounds;
    private Task? _serverTask;

    public MainWindow()
    {
        Title = "Stadia Hub";
        Width = 1500;
        Height = 960;
        MinWidth = 1120;
        MinHeight = 740;
        // Work in WPF DIPs and never exceed the usable work area. On 1440p at
        // 150% scaling a 960-DIP-tall window would auto-maximize behind the
        // taskbar; clamp it so the first impression is a deliberate window.
        Rect workArea = SystemParameters.WorkArea;
        Width = Math.Min(Width, Math.Max(MinWidth, workArea.Width - 72));
        Height = Math.Min(Height, Math.Max(MinHeight, workArea.Height - 56));
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        WindowStyle = WindowStyle.None;
        ResizeMode = ResizeMode.CanResize;
        Background = new SolidColorBrush(Color.FromRgb(5, 7, 11));
        UseLayoutRounding = true;
        SnapsToDevicePixels = true;
        TextOptions.SetTextFormattingMode(this, TextFormattingMode.Display);

        // WindowChrome gives us a resizable edge even with WindowStyle=None.
        WindowChrome.SetWindowChrome(this, new WindowChrome
        {
            CaptionHeight = 0,
            ResizeBorderThickness = new Thickness(6),
            GlassFrameThickness = new Thickness(0),
            CornerRadius = new CornerRadius(0),
            UseAeroCaptionButtons = false,
        });

        _http = new HttpClient(new SocketsHttpHandler
        {
            UseProxy = false,
            AllowAutoRedirect = false,
            ConnectTimeout = TimeSpan.FromSeconds(2),
        })
        {
            Timeout = TimeSpan.FromSeconds(20),
        };

        _root.Background = Background;

        _loading = new Border
        {
            Background = new SolidColorBrush(Color.FromRgb(5, 7, 11)),
            Visibility = Visibility.Visible,
        };
        var loadingStack = new StackPanel
        {
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
        };
        var logo = new Border
        {
            Width = 72,
            Height = 72,
            CornerRadius = new CornerRadius(22),
            BorderBrush = new SolidColorBrush(Color.FromArgb(70, 99, 214, 244)),
            BorderThickness = new Thickness(1),
            Background = new SolidColorBrush(Color.FromRgb(11, 18, 30)),
            HorizontalAlignment = HorizontalAlignment.Center,
            Effect = new DropShadowEffect { Color = Color.FromRgb(57, 206, 242), BlurRadius = 35, ShadowDepth = 0, Opacity = 0.35 },
        };
        logo.Child = new TextBlock
        {
            Text = "S",
            FontFamily = new FontFamily("Bahnschrift"),
            FontSize = 36,
            FontWeight = FontWeights.Light,
            Foreground = new SolidColorBrush(Color.FromRgb(225, 248, 255)),
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
        };
        loadingStack.Children.Add(logo);
        loadingStack.Children.Add(new TextBlock
        {
            Text = "STADIA HUB",
            FontFamily = new FontFamily("Bahnschrift"),
            FontSize = 21,
            FontWeight = FontWeights.Medium,
            Foreground = new SolidColorBrush(Color.FromRgb(238, 248, 255)),
            HorizontalAlignment = HorizontalAlignment.Center,
            Margin = new Thickness(0, 20, 0, 0),
        });
        _loadingText = new TextBlock
        {
            Text = "INITIALIZING LOCAL CONTROL PLANE",
            FontFamily = new FontFamily("Cascadia Mono, Consolas"),
            FontSize = 10,
            Foreground = new SolidColorBrush(Color.FromRgb(104, 125, 150)),
            HorizontalAlignment = HorizontalAlignment.Center,
            Margin = new Thickness(0, 9, 0, 0),
        };
        loadingStack.Children.Add(_loadingText);
        _loading.Child = loadingStack;

        _webView.DefaultBackgroundColor = System.Drawing.Color.FromArgb(255, 5, 7, 11);
        _webView.Visibility = Visibility.Hidden;
        Panel.SetZIndex(_loading, 8);
        Panel.SetZIndex(_webView, 4);
        _root.Children.Add(_webView);
        _root.Children.Add(_loading);
        Content = _root;

        SourceInitialized += OnSourceInitialized;
        Loaded += OnLoaded;
    }

    private void OnSourceInitialized(object? sender, EventArgs e)
    {
        IntPtr hwnd = new WindowInteropHelper(this).Handle;
        try
        {
            int dark = 1;
            DwmSetWindowAttribute(hwnd, 20, ref dark, sizeof(int));
            int round = 2;
            DwmSetWindowAttribute(hwnd, 33, ref round, sizeof(int));
            int border = unchecked((int)0xFF152133);
            DwmSetWindowAttribute(hwnd, 34, ref border, sizeof(int));
        }
        catch
        {
            /* Visual polish only; older Windows builds simply ignore it. */
        }
    }

    private bool _convertingNativeMaximize;

    protected override void OnStateChanged(EventArgs e)
    {
        base.OnStateChanged(e);
        if (_convertingNativeMaximize) return;
        // A double-click or Win+Up on the native drag region maximizes the WPF
        // window. Convert that to our work-area-aware maximize so the taskbar
        // stays visible and the restore button returns to previous bounds.
        if (WindowState == WindowState.Maximized)
        {
            _convertingNativeMaximize = true;
            try
            {
                WindowState = WindowState.Normal;
                ToggleMaximize();
            }
            finally
            {
                _convertingNativeMaximize = false;
            }
        }
    }

    private async void OnLoaded(object? sender, RoutedEventArgs e)
    {
        try
        {
            await StartAsync();
        }
        catch (Exception ex)
        {
            _loadingText.Text = "启动失败：" + ex.Message;
            _loadingText.Foreground = new SolidColorBrush(Color.FromRgb(255, 130, 145));
            MessageBox.Show($"Stadia Hub 启动失败：\n{ex.Message}", "Stadia Hub", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private async Task StartAsync()
    {
        string appDir = AppContext.BaseDirectory;
        string webRoot = Path.Combine(appDir, "wwwroot");
        if (!File.Exists(Path.Combine(webRoot, "index.html")))
        {
            // Development fallback when running from bin without copied content.
            string devRoot = Path.GetFullPath(Path.Combine(appDir, "..", "..", "..", "..", "StadiaHub.Web", "public"));
            if (File.Exists(Path.Combine(devRoot, "index.html"))) webRoot = devRoot;
        }
        if (!File.Exists(Path.Combine(webRoot, "index.html")))
            throw new InvalidOperationException("找不到前端资源 wwwroot/index.html");

        _serverPort = FindFreePort();
        _baseUrl = $"http://127.0.0.1:{_serverPort}";
        Directory.SetCurrentDirectory(appDir);
        Environment.SetEnvironmentVariable("STADIAHUB_APP_EXE", Environment.ProcessPath ?? "");

        string[] serverArgs =
        {
            "--port", _serverPort.ToString(),
            "--web-root", webRoot,
        };
        _serverTask = Task.Run(async () =>
        {
            try
            {
                await StadiaHub.Server.Program.Main(serverArgs).ConfigureAwait(false);
            }
            catch (Exception ex)
            {
                Debug.WriteLine("[StadiaHub] server task failed: " + ex);
            }
        });

        await WaitForServerAsync(TimeSpan.FromSeconds(18));

        // Wired USB is the zero-config everyday path; start the proven HID →
        // ViGEm bridge with the app so plugging a controller in "just works".
        // It holds no network ports and is stopped with the Hub on shutdown.
        try
        {
            using var wiredCts = new CancellationTokenSource(TimeSpan.FromSeconds(12));
            await _http.PostAsync(_baseUrl + "/api/wired/start", content: null, wiredCts.Token);
        }
        catch
        {
            /* missing runtime or no USB device: wired card still works manually */
        }

        // WebView2 user data stays under LocalAppData; the runtime is the
        // system-installed Evergreen runtime (present on Windows 11).
        string userDataDir = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "StadiaHub", "WebView2");
        Directory.CreateDirectory(userDataDir);
        CoreWebView2Environment env = await CoreWebView2Environment.CreateAsync(
            browserExecutableFolder: null,
            userDataFolder: userDataDir);
        await _webView.EnsureCoreWebView2Async(env);

        CoreWebView2 core = _webView.CoreWebView2;
        core.Settings.AreDevToolsEnabled = false;
        core.Settings.AreDefaultContextMenusEnabled = false;
        core.Settings.IsStatusBarEnabled = false;
        core.Settings.IsZoomControlEnabled = false;
        core.Settings.AreBrowserAcceleratorKeysEnabled = false;
        core.Settings.AreDefaultScriptDialogsEnabled = false;
        core.Settings.IsWebMessageEnabled = true;
        // Official WebView2 non-client regions: lets CSS app-region:drag move
        // the host window natively, with correct DPI and multi-monitor behaviour.
        core.Settings.IsNonClientRegionSupportEnabled = true;
        core.WebMessageReceived += OnWebMessageReceived;
        core.NavigationCompleted += OnNavigationCompleted;
        core.NewWindowRequested += (_, args) =>
        {
            args.Handled = true;
            try
            {
                if (Uri.TryCreate(args.Uri, UriKind.Absolute, out Uri? uri) && uri.Scheme is "http" or "https")
                    Process.Start(new ProcessStartInfo(uri.AbsoluteUri) { UseShellExecute = true });
            }
            catch { /* external link failed; ignore */ }
        };

        core.Navigate($"{_baseUrl}/#/overview");
    }

    private async Task WaitForServerAsync(TimeSpan timeout)
    {
        DateTime deadline = DateTime.UtcNow + timeout;
        while (DateTime.UtcNow < deadline)
        {
            if (_serverTask is { IsFaulted: true }) throw new InvalidOperationException("本地服务任务异常退出");
            try
            {
                using var cts = new CancellationTokenSource(TimeSpan.FromMilliseconds(900));
                using HttpResponseMessage response = await _http.GetAsync(_baseUrl + "/api/health", cts.Token);
                if (response.IsSuccessStatusCode) return;
            }
            catch
            {
                /* not listening yet */
            }
            await Task.Delay(240);
        }
        throw new InvalidOperationException("本地引擎启动超时（端口 " + _serverPort + "）");
    }

    private void OnNavigationCompleted(object? sender, CoreWebView2NavigationCompletedEventArgs e)
    {
        if (e.IsSuccess)
        {
            _webView.Visibility = Visibility.Visible;
            _loading.Visibility = Visibility.Collapsed;
        }
        else
        {
            _loading.Visibility = Visibility.Visible;
            _loadingText.Text = "界面未能加载 · " + e.WebErrorStatus;
            _loadingText.Foreground = new SolidColorBrush(Color.FromRgb(255, 170, 100));
        }
    }

    private void OnWebMessageReceived(object? sender, CoreWebView2WebMessageReceivedEventArgs e)
    {
        try
        {
            string json = e.TryGetWebMessageAsString();
            using JsonDocument doc = JsonDocument.Parse(json);
            if (!doc.RootElement.TryGetProperty("type", out JsonElement typeEl) || typeEl.GetString() != "window") return;
            string? action = doc.RootElement.TryGetProperty("action", out JsonElement actionEl) ? actionEl.GetString() : null;
            switch (action)
            {
                case "minimize":
                    WindowState = WindowState.Minimized;
                    break;
                case "maximize":
                    ToggleMaximize();
                    break;
                case "close":
                    Close();
                    break;
                case "drag":
                    if (_customMaximized) RestoreCustomSize();
                    break;
                case "drag-start":
                    if (_customMaximized) RestoreCustomSize();
                    break;
                case "drag-move":
                    if (doc.RootElement.TryGetProperty("dx", out JsonElement dxEl) &&
                        doc.RootElement.TryGetProperty("dy", out JsonElement dyEl) &&
                        dxEl.TryGetDouble(out double dx) && dyEl.TryGetDouble(out double dy))
                    {
                        Left += dx;
                        Top += dy;
                    }
                    break;
                case "drag-end":
                    break;
            }
        }
        catch
        {
            /* malformed web message: ignore rather than disturb the shell */
        }
    }

    private void ToggleMaximize()
    {
        if (_customMaximized)
        {
            RestoreCustomSize();
            return;
        }
        _restoreBounds = new Rect(Left, Top, Width, Height);
        Rect work = SystemParameters.WorkArea;
        Left = work.Left;
        Top = work.Top;
        Width = work.Width;
        Height = work.Height;
        _customMaximized = true;
    }

    private void RestoreCustomSize()
    {
        if (_restoreBounds.Width >= MinWidth && _restoreBounds.Height >= MinHeight)
        {
            Left = _restoreBounds.Left;
            Top = _restoreBounds.Top;
            Width = _restoreBounds.Width;
            Height = _restoreBounds.Height;
        }
        _customMaximized = false;
    }

    protected override void OnClosing(CancelEventArgs e)
    {
        if (_allowClose)
        {
            base.OnClosing(e);
            return;
        }
        e.Cancel = true;
        if (_shuttingDown) return;
        _shuttingDown = true;
        _ = ShutdownThenCloseAsync();
    }

    private async Task ShutdownThenCloseAsync()
    {
        try
        {
            if (!string.IsNullOrEmpty(_baseUrl))
            {
                using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(22));
                using HttpResponseMessage response = await _http.PostAsync(_baseUrl + "/api/app/shutdown", content: null, cts.Token);
                if (!response.IsSuccessStatusCode)
                {
                    // A firmware write owns the USB device right now; closing the
                    // shell would orphan the flashing process and lose the log.
                    _shuttingDown = false;
                    MessageBox.Show(
                        "固件写入正在进行中，暂时不能关闭 Stadia Hub。\n请保持数据线与供电稳定，等待写入结束或失败提示后再退出。",
                        "Stadia Hub", MessageBoxButton.OK, MessageBoxImage.Warning);
                    return;
                }
            }
        }
        catch
        {
            /* backend may already be gone */
        }
        await Task.Delay(450).ConfigureAwait(false);
        _ = Dispatcher.BeginInvoke(new Action(() =>
        {
            _allowClose = true;
            try { Close(); } catch { }
        }));
    }

    private static int FindFreePort()
    {
        var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        int port = ((IPEndPoint)listener.LocalEndpoint).Port;
        listener.Stop();
        return port;
    }

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int size);
}
