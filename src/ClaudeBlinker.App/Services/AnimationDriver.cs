using System.Windows.Threading;

namespace ClaudeBlinker.Services;

public static class AnimationDriver
{
    private static DispatcherTimer? _timer;
    private static double _elapsed = 0;

    public static double BlinkOpacity { get; private set; } = 1.0;
    public static double SpinAngle    { get; private set; } = 0.0;

    public static event Action? Tick;

    public static void Start()
    {
        if (_timer != null) return;
        _timer = new DispatcherTimer(DispatcherPriority.Render)
        {
            Interval = TimeSpan.FromMilliseconds(33)
        };
        _timer.Tick += (_, _) =>
        {
            _elapsed += 0.033;
            // 깜빡임: 0.6s 주기 사인파 (0.15 ~ 1.0)
            BlinkOpacity = 0.15 + (Math.Sin(_elapsed * Math.PI / 0.6) * 0.5 + 0.5) * 0.85;
            // 회전: 0.9s 당 360도
            SpinAngle    = _elapsed / 0.9 * 360.0 % 360.0;
            Tick?.Invoke();
        };
        _timer.Start();
    }
}
