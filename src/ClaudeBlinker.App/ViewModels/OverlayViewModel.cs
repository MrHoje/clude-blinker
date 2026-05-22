using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Threading;
using ClaudeBlinker.Models;
using ClaudeBlinker.Services;

namespace ClaudeBlinker.ViewModels;

public class DotViewModel : INotifyPropertyChanged
{
    private string _status = "running";
    private string _sessionId = string.Empty;
    private string _cwd = string.Empty;
    private DateTimeOffset _updatedAt;
    private double _animOpacity = 1.0;
    private double _animAngle = 0.0;

    public string SessionId
    {
        get => _sessionId;
        set { _sessionId = value; OnPropertyChanged(); }
    }

    public string Status
    {
        get => _status;
        set { _status = value; OnPropertyChanged(); }
    }

    public string Cwd
    {
        get => _cwd;
        set { _cwd = value; OnPropertyChanged(); OnPropertyChanged(nameof(DisplayPath)); OnPropertyChanged(nameof(ProjectName)); }
    }

    public DateTimeOffset UpdatedAt
    {
        get => _updatedAt;
        set { _updatedAt = value; OnPropertyChanged(); }
    }

    // 애니메이션 공유 값 (AnimationDriver → OverlayViewModel → DotViewModel)
    public double AnimOpacity
    {
        get => _animOpacity;
        private set { _animOpacity = value; OnPropertyChanged(); }
    }

    public double AnimAngle
    {
        get => _animAngle;
        private set { _animAngle = value; OnPropertyChanged(); }
    }

    internal void UpdateAnimation(double opacity, double angle)
    {
        switch (_status)
        {
            case "done":
            case "error":
                AnimOpacity = opacity;
                break;
            case "running":
                AnimAngle = angle;
                break;
        }
    }

    public string DisplayPath
    {
        get
        {
            if (string.IsNullOrEmpty(_cwd)) return "(unknown)";
            var parts = _cwd.TrimEnd('\\', '/').Split(new[] { '\\', '/' }, StringSplitOptions.RemoveEmptyEntries);
            return parts.LastOrDefault() ?? _cwd;
        }
    }

    public string ProjectName
    {
        get
        {
            if (string.IsNullOrEmpty(_cwd)) return string.Empty;
            var parts = _cwd.TrimEnd('\\', '/').Split(new[] { '\\', '/' }, StringSplitOptions.RemoveEmptyEntries);
            return parts.LastOrDefault() ?? string.Empty;
        }
    }

    public string FillColor => Status switch
    {
        "running" => "#3B82F6",
        "done"    => "#22C55E",
        "error"   => "#EF4444",
        "stale"   => "#6B7280",
        "acked"   => "#6B7280",
        _         => "#6B7280"
    };

    public string StatusLabel => Status switch
    {
        "running" => "실행 중",
        "done"    => "완료",
        "error"   => "오류",
        "acked"   => "확인됨",
        _         => Status
    };

    public event PropertyChangedEventHandler? PropertyChanged;
    protected void OnPropertyChanged([CallerMemberName] string? name = null)
        => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
}

public class OverlayViewModel : INotifyPropertyChanged
{
    private readonly SessionStateManager _manager;
    private readonly Dispatcher _dispatcher;

    public ObservableCollection<DotViewModel> Dots { get; } = new();

    private Visibility _visibility = Visibility.Visible;
    public Visibility OverlayVisibility
    {
        get => _visibility;
        set { _visibility = value; OnPropertyChanged(); }
    }

    public Visibility IdleDotVisibility =>
        Dots.Count == 0 ? Visibility.Visible : Visibility.Collapsed;

    private System.Windows.Media.FontFamily _overlayFont = new("Pretendard, Malgun Gothic, 맑은 고딕");
    public System.Windows.Media.FontFamily OverlayFont
    {
        get => _overlayFont;
        set { _overlayFont = value; OnPropertyChanged(); }
    }

    private double _overlayFontSize = 14;
    public double OverlayFontSize
    {
        get => _overlayFontSize;
        set { _overlayFontSize = value; OnPropertyChanged(); }
    }

    public OverlayViewModel(SessionStateManager manager, string initialFont = "Pretendard", double initialSize = 14)
    {
        _manager = manager;
        _dispatcher = Dispatcher.CurrentDispatcher;
        _manager.SessionsChanged += (_, _) => _dispatcher.Invoke(Refresh);

        SetFont(initialFont);
        OverlayFontSize = initialSize;

        AnimationDriver.Start();
        AnimationDriver.Tick += OnAnimTick;
    }

    public void SetFont(string familyName)
    {
        OverlayFont = new System.Windows.Media.FontFamily($"{familyName}, Malgun Gothic, 맑은 고딕");
    }

    private void OnAnimTick()
    {
        var opacity = AnimationDriver.BlinkOpacity;
        var angle   = AnimationDriver.SpinAngle;
        foreach (var dot in Dots)
            dot.UpdateAnimation(opacity, angle);
    }

    public void Refresh()
    {
        var sessions = _manager.GetAll()
            .Where(s => s.Status == "running")
            .GroupBy(s => s.Cwd.TrimEnd('\\', '/').ToLowerInvariant())
            .Select(g => g.OrderByDescending(s => s.UpdatedAt).First())
            .OrderBy(s => s.StartedAt)
            .ToList();

        var newIds = sessions.Select(s => s.SessionId).ToHashSet();

        foreach (var dot in Dots.Where(d => !newIds.Contains(d.SessionId)).ToList())
            Dots.Remove(dot);

        foreach (var session in sessions)
        {
            var existing = Dots.FirstOrDefault(d => d.SessionId == session.SessionId);
            if (existing != null)
            {
                existing.Status    = session.Status;
                existing.Cwd       = session.Cwd;
                existing.UpdatedAt = session.UpdatedAt;
            }
            else
            {
                Dots.Add(new DotViewModel
                {
                    SessionId = session.SessionId,
                    Status    = session.Status,
                    Cwd       = session.Cwd,
                    UpdatedAt = session.UpdatedAt
                });
            }
        }

        OnPropertyChanged(nameof(IdleDotVisibility));
    }

    public event PropertyChangedEventHandler? PropertyChanged;
    protected void OnPropertyChanged([CallerMemberName] string? name = null)
        => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
}
