using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Threading;
using ClaudeBlinker.Interop;
using ClaudeBlinker.Services;
using ClaudeBlinker.ViewModels;

namespace ClaudeBlinker.Views;

public partial class OverlayWindow : Window
{
    private readonly OverlayViewModel _viewModel;
    private readonly SessionStateManager _sessionManager;
    private readonly PositionSettings _posSettings;
    private DispatcherTimer? _topmostTimer;

    public OverlayWindow(OverlayViewModel viewModel, SessionStateManager sessionManager)
    {
        InitializeComponent();
        _viewModel = viewModel;
        _sessionManager = sessionManager;
        _posSettings = PositionSettings.Load();
        DataContext = viewModel;

        SourceInitialized += OnSourceInitialized;
        Loaded += OnLoaded;
    }

    private void OnSourceInitialized(object? sender, EventArgs e)
    {
        var hwnd = new WindowInteropHelper(this).Handle;
        var exStyle = NativeMethods.GetWindowExStyle(hwnd);
        // WS_EX_TRANSPARENT 제거 — 드래그를 위해 마우스 이벤트 수신 필요
        // WS_EX_NOACTIVATE 유지 — 포커스 탈취 방지
        NativeMethods.SetWindowExStyle(hwnd,
            exStyle | NativeMethods.WS_EX_NOACTIVATE | NativeMethods.WS_EX_TOOLWINDOW);
    }

    private void OnLoaded(object? sender, RoutedEventArgs e)
    {
        RepositionOnTaskbar();
        ForceTopmost();

        _topmostTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(800) };
        _topmostTimer.Tick += (_, _) => ForceTopmost();
        _topmostTimer.Start();
    }

    // 드래그 이동
    private void OnBorderMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        => BeginDrag();

    public void BeginDrag()
    {
        _topmostTimer?.Stop();
        try { DragMove(); }
        catch { }
        // 드래그 완료 후 위치 저장
        _posSettings.Left = Left;
        _posSettings.Top = Top;
        _posSettings.Save();
        _topmostTimer?.Start();
    }

    public void RepositionOnTaskbar()
    {
        if (_posSettings.HasSavedPosition)
        {
            Left = _posSettings.Left;
            Top  = _posSettings.Top;
        }
        else
        {
            var taskbar = TaskbarPositioner.GetTaskbarRect();
            Left = taskbar.Left + 200;
            Top  = taskbar.Top  + 6;
        }
        // Width/Height는 SizeToContent="WidthAndHeight"가 자동 계산
    }

    public void ForceTopmost()
    {
        var hwnd = new WindowInteropHelper(this).Handle;
        if (hwnd == IntPtr.Zero) return;
        NativeMethods.SetWindowPos(hwnd, NativeMethods.HWND_TOPMOST,
            0, 0, 0, 0,
            NativeMethods.SWP_NOMOVE | NativeMethods.SWP_NOSIZE | NativeMethods.SWP_NOACTIVATE | NativeMethods.SWP_SHOWWINDOW);
    }
}
