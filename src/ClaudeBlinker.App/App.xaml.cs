using System.IO;
using System.Threading;
using ClaudeBlinker.Services;
using ClaudeBlinker.ViewModels;
using ClaudeBlinker.Views;
using WpfApp = System.Windows.Application;
using WpfStartupEventArgs = System.Windows.StartupEventArgs;
using WpfExitEventArgs = System.Windows.ExitEventArgs;

namespace ClaudeBlinker;

public partial class App : WpfApp
{
    private Mutex? _mutex;
    private TrayIconService? _tray;
    private StateFileWatcher? _watcher;
    private ForegroundWatcher? _foreground;
    private SessionStateManager? _manager;

    private static readonly string LogPath = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "ClaudeCodeTaskbarWatcher", "claudeblinker.log");

    protected override void OnStartup(WpfStartupEventArgs e)
    {
        base.OnStartup(e);

        // 미처리 예외 → 로그 기록 후 계속
        DispatcherUnhandledException += (_, ex) =>
        {
            Log($"DispatcherUnhandledException: {ex.Exception}");
            ex.Handled = true;
        };
        AppDomain.CurrentDomain.UnhandledException += (_, ex) =>
            Log($"UnhandledException: {ex.ExceptionObject}");

        Log("=== 시작 ===");

        // 단일 인스턴스 검사 — AbandonedMutexException 안전 처리
        try
        {
            _mutex = new Mutex(true, "ClaudeBlinker_v1", out bool created);
            if (!created)
            {
                // 이미 실행 중 — 0.1초 대기 후 획득 시도
                try { created = _mutex.WaitOne(100); } catch (AbandonedMutexException) { created = true; }
                if (!created)
                {
                    Log("이미 실행 중 — 종료");
                    Shutdown();
                    return;
                }
            }
        }
        catch (AbandonedMutexException)
        {
            // 이전 인스턴스가 강제 종료됨 — 그냥 계속 진행
            Log("AbandonedMutex — 이전 인스턴스 강제종료됨, 계속 진행");
        }

        try
        {
            _manager = new SessionStateManager();

            var fontSettings = FontSettings.Load();

            _tray = new TrayIconService();
            _tray.ExitRequested += (_, _) => Shutdown();
            _tray.GetRunningSessions = () => _manager.GetAll()
                .Where(s => s.Status == "running")
                .Select(s => (s.SessionId, s.ProjectName));
            _tray.SessionRemoveRequested += (_, sessionId) => _manager.KillAndRemove(sessionId);
            _tray.Initialize();
            Log("트레이 아이콘 초기화 완료");

            _watcher = new StateFileWatcher(_manager);
            _watcher.Start();
            Log("파일 감시 시작");

            _foreground = new ForegroundWatcher(_manager);
            _foreground.Start();
            Log("포커스 감시 시작");

            var viewModel = new OverlayViewModel(_manager, fontSettings.FontFamily, fontSettings.FontSize);
            _tray.FontSettingsRequested += (_, _) =>
            {
                Dispatcher.Invoke(() =>
                {
                    var dlg = new ClaudeBlinker.Views.FontDialog(fontSettings.FontFamily, fontSettings.FontSize);
                    if (dlg.ShowDialog() == true)
                    {
                        fontSettings.FontFamily = dlg.SelectedFont;
                        fontSettings.FontSize   = dlg.SelectedSize;
                        fontSettings.Save();
                        viewModel.SetFont(fontSettings.FontFamily);
                        viewModel.OverlayFontSize = fontSettings.FontSize;
                    }
                });
            };
            var overlay = new OverlayWindow(viewModel, _manager);
            overlay.Show();
            // 파일 감시 시작 시점에 이미 로드된 세션을 ViewModel에 반영
            viewModel.Refresh();
            Log($"오버레이 윈도우 표시: Left={overlay.Left} Top={overlay.Top} 세션={viewModel.Dots.Count}개");

            _manager.SessionsChanged += (_, _) =>
                Dispatcher.Invoke(() => overlay.RepositionOnTaskbar());

            var staleTimer = new System.Windows.Threading.DispatcherTimer
            {
                Interval = TimeSpan.FromMinutes(1)
            };
            staleTimer.Tick += (_, _) => _watcher?.Rescan();
            staleTimer.Start();

            Log("초기화 완료");
        }
        catch (Exception ex)
        {
            Log($"OnStartup 오류: {ex}");
        }
    }

    protected override void OnExit(WpfExitEventArgs e)
    {
        Log("=== 종료 ===");
        _foreground?.Dispose();
        _watcher?.Dispose();
        _tray?.Dispose();
        try { _mutex?.ReleaseMutex(); } catch { }
        _mutex?.Dispose();
        base.OnExit(e);
    }

    private static void Log(string msg)
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(LogPath)!);
            File.AppendAllText(LogPath, $"[{DateTime.Now:HH:mm:ss.fff}] {msg}\n", System.Text.Encoding.UTF8);
        }
        catch { }
    }
}
