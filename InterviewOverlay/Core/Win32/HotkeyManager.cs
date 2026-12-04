using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;

namespace InterviewOverlay.Win32;

public class HotkeyManager : IDisposable
{
    private const int WM_HOTKEY = 0x0312;
    private readonly Window _window;
    private HwndSource? _source;
    private IntPtr _hwnd;

    private const int HK_CAPTURE = 1;       // Ctrl+Alt+S → add screenshot to context
    private const int HK_SOLVE = 2;         // Ctrl+Alt+D → solve with all context
    private const int HK_TOGGLE = 3;        // Ctrl+Alt+H → show/hide
    private const int HK_CLEAR = 4;         // Ctrl+Alt+C → clear everything
    private const int HK_MOVE = 5;          // Ctrl+Alt+M → cycle position
    private const int HK_SCROLL_UP = 6;     // Ctrl+Alt+Up
    private const int HK_SCROLL_DOWN = 7;   // Ctrl+Alt+Down
    private const int HK_SCROLL_LEFT = 8;   // Ctrl+Alt+Left
    private const int HK_SCROLL_RIGHT = 9;  // Ctrl+Alt+Right
    private const int HK_RECORD = 10;       // Ctrl+Alt+R → toggle capture mode
    private const int HK_VOICE = 11;        // Ctrl+Alt+V → toggle voice auto-answer
    private const int HK_MOVE_FALLBACK = 12; // Ctrl+Alt+P → cycle position if M is taken

    private const int HK_LATEST = 13;        // Ctrl+Alt+End
    private const int HK_PREVIOUS = 14;      // Ctrl+Alt+PageUp
    private const int HK_NEXT = 15;          // Ctrl+Alt+PageDown
    private const int HK_ANSWER_NOW = 16;    // Ctrl+Alt+A
    private const int HK_EXPORT = 17;        // Ctrl+Alt+E

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool RegisterHotKey(IntPtr hWnd, int id, uint fsModifiers, uint vk);
    [DllImport("user32.dll")]
    private static extern bool UnregisterHotKey(IntPtr hWnd, int id);

    private const uint MOD_CONTROL = 0x0002;
    private const uint MOD_ALT = 0x0001;

    public event Action? OnCapture;
    public event Action? OnSolve;
    public event Action? OnToggle;
    public event Action? OnClear;
    public event Action? OnMove;
    public event Action? OnScrollUp;
    public event Action? OnScrollDown;
    public event Action? OnScrollLeft;
    public event Action? OnScrollRight;
    public event Action? OnRecord;
    public event Action? OnVoiceToggle;
    public event Action? OnLatestAnswer;
    public event Action? OnPreviousAnswer;
    public event Action? OnNextAnswer;
    public event Action? OnAnswerNow;
    public bool AnswerNowAvailable { get; private set; }
    public event Action? OnExport;
    public bool ExportAvailable { get; private set; }

    private const uint VK_UP = 0x26;
    private const uint VK_DOWN = 0x28;
    private const uint VK_LEFT = 0x25;
    private const uint VK_RIGHT = 0x27;

    private static readonly string LogPath = Path.Combine(
        AppDomain.CurrentDomain.BaseDirectory, "crash.log");

    private static void Log(string msg)
    {
        File.AppendAllText(LogPath, $"[{DateTime.Now}] HOTKEY: {msg}\n");
    }

    public HotkeyManager(Window window)
    {
        _window = window;

        var helper = new WindowInteropHelper(_window);
        if (helper.Handle != IntPtr.Zero)
        {
            Log("Window already has handle, registering immediately.");
            RegisterAll(helper.Handle);
        }
        else
        {
            Log("Window not yet initialized, deferring registration.");
            _window.SourceInitialized += OnSourceInitialized;
        }
    }

    private void OnSourceInitialized(object? sender, EventArgs e)
    {
        var helper = new WindowInteropHelper(_window);
        Log($"SourceInitialized fired, handle: {helper.Handle}");
        RegisterAll(helper.Handle);
    }

    private void RegisterAll(IntPtr hwnd)
    {
        _hwnd = hwnd;
        _source = HwndSource.FromHwnd(hwnd);
        _source.AddHook(WndProc);

        var r1 = RegisterHotKey(hwnd, HK_CAPTURE, MOD_CONTROL | MOD_ALT, (uint)'S');
        var r2 = RegisterHotKey(hwnd, HK_SOLVE, MOD_CONTROL | MOD_ALT, (uint)'D');
        var r3 = RegisterHotKey(hwnd, HK_TOGGLE, MOD_CONTROL | MOD_ALT, (uint)'H');
        var r4 = RegisterHotKey(hwnd, HK_CLEAR, MOD_CONTROL | MOD_ALT, (uint)'C');
        var r5 = RegisterHotKey(hwnd, HK_MOVE, MOD_CONTROL | MOD_ALT, (uint)'M');
        var moveError = r5 ? 0 : Marshal.GetLastWin32Error();
        var r12 = RegisterHotKey(hwnd, HK_MOVE_FALLBACK, MOD_CONTROL | MOD_ALT, (uint)'P');
        var moveFallbackError = r12 ? 0 : Marshal.GetLastWin32Error();
        var r6 = RegisterHotKey(hwnd, HK_SCROLL_UP, MOD_CONTROL | MOD_ALT, VK_UP);
        var r7 = RegisterHotKey(hwnd, HK_SCROLL_DOWN, MOD_CONTROL | MOD_ALT, VK_DOWN);
        var r8 = RegisterHotKey(hwnd, HK_SCROLL_LEFT, MOD_CONTROL | MOD_ALT, VK_LEFT);
        var r9 = RegisterHotKey(hwnd, HK_SCROLL_RIGHT, MOD_CONTROL | MOD_ALT, VK_RIGHT);
        var r10 = RegisterHotKey(hwnd, HK_RECORD, MOD_CONTROL | MOD_ALT, (uint)'R');
        var r11 = RegisterHotKey(hwnd, HK_VOICE, MOD_CONTROL | MOD_ALT, (uint)'V');

        var latest = RegisterHotKey(hwnd, HK_LATEST, MOD_CONTROL | MOD_ALT, 0x23);
        var previous = RegisterHotKey(hwnd, HK_PREVIOUS, MOD_CONTROL | MOD_ALT, 0x21);
        var next = RegisterHotKey(hwnd, HK_NEXT, MOD_CONTROL | MOD_ALT, 0x22);
        Log($"History hotkeys: Latest={latest}, Previous={previous}, Next={next}");
        AnswerNowAvailable = RegisterHotKey(hwnd, HK_ANSWER_NOW, MOD_CONTROL | MOD_ALT | 0x4000, (uint)'A');
        Log($"Answer now Ctrl+Alt+A={AnswerNowAvailable}");
        ExportAvailable = RegisterHotKey(hwnd, HK_EXPORT, MOD_CONTROL | MOD_ALT | 0x4000, (uint)'E');
        Log($"Export Ctrl+Alt+E={ExportAvailable}");
        if (!AnswerNowAvailable)
            Log($"Ctrl+Alt+A registration failed with Win32 error {Marshal.GetLastWin32Error()}.");

        Log($"RegisterHotKey: Capture={r1}, Solve={r2}, Toggle={r3}, Clear={r4}, Move Ctrl+Alt+M={r5}, Move fallback Ctrl+Alt+P={r12}, Up={r6}, Down={r7}, Left={r8}, Right={r9}, Record={r10}, Voice={r11}");
        if (!r5)
            Log($"Ctrl+Alt+M registration failed with Win32 error {moveError}; use Ctrl+Alt+P.");
        if (!r12)
            Log($"Ctrl+Alt+P registration failed with Win32 error {moveFallbackError}.");
    }

    private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg == WM_HOTKEY)
        {
            Log($"WM_HOTKEY received: {wParam.ToInt32()}");
            switch (wParam.ToInt32())
            {
                case HK_CAPTURE: OnCapture?.Invoke(); handled = true; break;
                case HK_SOLVE: OnSolve?.Invoke(); handled = true; break;
                case HK_TOGGLE: OnToggle?.Invoke(); handled = true; break;
                case HK_CLEAR: OnClear?.Invoke(); handled = true; break;
                case HK_MOVE:
                case HK_MOVE_FALLBACK: OnMove?.Invoke(); handled = true; break;
                case HK_SCROLL_UP: OnScrollUp?.Invoke(); handled = true; break;
                case HK_SCROLL_DOWN: OnScrollDown?.Invoke(); handled = true; break;
                case HK_SCROLL_LEFT: OnScrollLeft?.Invoke(); handled = true; break;
                case HK_SCROLL_RIGHT: OnScrollRight?.Invoke(); handled = true; break;
                case HK_RECORD: OnRecord?.Invoke(); handled = true; break;
                case HK_VOICE: OnVoiceToggle?.Invoke(); handled = true; break;
                case HK_LATEST: OnLatestAnswer?.Invoke(); handled = true; break;
                case HK_PREVIOUS: OnPreviousAnswer?.Invoke(); handled = true; break;
                case HK_NEXT: OnNextAnswer?.Invoke(); handled = true; break;
                case HK_ANSWER_NOW: OnAnswerNow?.Invoke(); handled = true; break;
                case HK_EXPORT: OnExport?.Invoke(); handled = true; break;
            }
        }
        return IntPtr.Zero;
    }

    public void Dispose()
    {
        for (int i = 1; i <= 17; i++)
            UnregisterHotKey(_hwnd, i);
        _source?.RemoveHook(WndProc);
    }
}
