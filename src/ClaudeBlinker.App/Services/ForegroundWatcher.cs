using System.Collections.Concurrent;
using System.Diagnostics;
using System.Text;
using System.Windows.Threading;
using ClaudeBlinker.Interop;

namespace ClaudeBlinker.Services;

public class ForegroundWatcher : IDisposable
{
    private readonly SessionStateManager _manager;
    private readonly DispatcherTimer _timer;
    private IntPtr _lastHwnd = IntPtr.Zero;
    private readonly ConcurrentDictionary<int, Process> _watchedTerminals = new();

    private static readonly HashSet<string> TerminalProcessNames = new(StringComparer.OrdinalIgnoreCase)
    {
        "WindowsTerminal", "wt", "powershell", "pwsh", "cmd"
    };

    private static readonly HashSet<string> TerminalClassNames = new(StringComparer.OrdinalIgnoreCase)
    {
        "CASCADIA_HOSTING_WINDOW_CLASS", "ConsoleWindowClass"
    };

    public ForegroundWatcher(SessionStateManager manager)
    {
        _manager = manager;
        _timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(500) };
        _timer.Tick += OnTick;
    }

    public void Start() => _timer.Start();

    private void OnTick(object? sender, EventArgs e)
    {
        var hwnd = NativeMethods.GetForegroundWindow();
        if (hwnd == _lastHwnd) return;
        _lastHwnd = hwnd;

        if (!IsTerminalWindow(hwnd)) return;

        NativeMethods.GetWindowThreadProcessId(hwnd, out uint pid);
        var pidInt = (int)pid;
        if (_watchedTerminals.ContainsKey(pidInt)) return;

        try
        {
            var proc = Process.GetProcessById(pidInt);
            proc.EnableRaisingEvents = true;
            proc.Exited += (_, _) =>
            {
                _watchedTerminals.TryRemove(pidInt, out _);
                Log($"[terminal proc={pidInt} exited] removing completed sessions");
                _manager.RemoveCompletedSessions();
            };
            _watchedTerminals[pidInt] = proc;
            Log($"[terminal proc={pidInt} name={proc.ProcessName}] watching");
        }
        catch { }
    }

    private static bool IsTerminalWindow(IntPtr hwnd)
    {
        if (hwnd == IntPtr.Zero) return false;
        var sb = new StringBuilder(256);
        NativeMethods.GetClassName(hwnd, sb, sb.Capacity);
        if (TerminalClassNames.Contains(sb.ToString())) return true;
        try
        {
            NativeMethods.GetWindowThreadProcessId(hwnd, out uint pid);
            return TerminalProcessNames.Contains(Process.GetProcessById((int)pid).ProcessName);
        }
        catch { return false; }
    }

    private static void Log(string msg)
    {
        try
        {
            var logPath = System.IO.Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "ClaudeCodeTaskbarWatcher", "claudeblinker.log");
            System.IO.File.AppendAllText(logPath, $"[{DateTime.Now:HH:mm:ss.fff}] {msg}\n", System.Text.Encoding.UTF8);
        }
        catch { }
    }

    public void Dispose()
    {
        _timer.Stop();
        foreach (var p in _watchedTerminals.Values)
            try { p.Dispose(); } catch { }
    }
}
