using System.Threading;
using System.Windows;

namespace StadiaHub.App;

internal static class Program
{
    [STAThread]
    public static int Main(string[] args)
    {
        using var mutex = new Mutex(initiallyOwned: true, name: @"Local\StadiaHub.SingleInstance", out bool createdNew);
        if (!createdNew)
        {
            MessageBox.Show(
                "Stadia Hub 已经在运行。\n请在任务栏或系统托盘中切换到现有窗口。",
                "Stadia Hub",
                MessageBoxButton.OK,
                MessageBoxImage.Information);
            return 0;
        }

        var app = new Application
        {
            ShutdownMode = ShutdownMode.OnMainWindowClose,
        };
        app.DispatcherUnhandledException += (_, e) =>
        {
            MessageBox.Show($"Stadia Hub 遇到未处理错误：\n{e.Exception.Message}", "Stadia Hub", MessageBoxButton.OK, MessageBoxImage.Error);
            e.Handled = true;
        };
        var window = new MainWindow();
        return app.Run(window);
    }
}
