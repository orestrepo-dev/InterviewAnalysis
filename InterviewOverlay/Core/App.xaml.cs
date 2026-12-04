using System.IO;
using System.Windows;

namespace InterviewOverlay;

public partial class App : Application
{
    private System.Windows.Forms.NotifyIcon? _trayIcon;

    private static readonly string LogPath = Path.Combine(
        AppDomain.CurrentDomain.BaseDirectory, "crash.log");

    private void ToggleOverlay()
    {
        foreach (Window window in Windows)
            if (window is UI.OverlayWindow overlay)
                overlay.ToggleVisibility();
    }

    protected override void OnExit(ExitEventArgs e)
    {
        if (_trayIcon is not null)
        {
            _trayIcon.Visible = false;
            _trayIcon.ContextMenuStrip?.Dispose();
            _trayIcon.Dispose();
        }
        base.OnExit(e);
    }

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        var menu = new System.Windows.Forms.ContextMenuStrip();
        menu.Items.Add("Show / hide overlay", null, (_, _) => ToggleOverlay());
        menu.Items.Add("Quit InterviewOverlay", null, (_, _) => Shutdown());
        _trayIcon = new System.Windows.Forms.NotifyIcon
        {
            Icon = System.Drawing.SystemIcons.Application,
            Text = "InterviewOverlay ? running in background",
            ContextMenuStrip = menu,
            Visible = true
        };
        _trayIcon.DoubleClick += (_, _) => ToggleOverlay();

        DispatcherUnhandledException += (s, args) =>
        {
            File.AppendAllText(LogPath,
                $"[{DateTime.Now}] DISPATCHER: {args.Exception}\n\n");
            args.Handled = true;
        };

        AppDomain.CurrentDomain.UnhandledException += (s, args) =>
        {
            File.AppendAllText(LogPath,
                $"[{DateTime.Now}] DOMAIN: {args.ExceptionObject}\n\n");
        };

        TaskScheduler.UnobservedTaskException += (s, args) =>
        {
            File.AppendAllText(LogPath,
                $"[{DateTime.Now}] TASK: {args.Exception}\n\n");
            args.SetObserved();
        };
    }
}
