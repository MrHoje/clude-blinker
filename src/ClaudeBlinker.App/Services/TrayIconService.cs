using System.Drawing;
using System.Windows.Forms;
using Microsoft.Win32;

namespace ClaudeBlinker.Services;

public class TrayIconService : IDisposable
{
    private const string RunKey = @"SOFTWARE\Microsoft\Windows\CurrentVersion\Run";
    private const string AppName = "ClaudeBlinker";

    private NotifyIcon? _icon;
    private ToolStripMenuItem? _startupItem;

    public event EventHandler? ExitRequested;
    public event EventHandler? FontSettingsRequested;
    public event EventHandler<string>? SessionRemoveRequested;

    public Func<IEnumerable<(string SessionId, string ProjectName)>>? GetRunningSessions { get; set; }

    private ToolStripMenuItem? _removeMenu;

    public void Initialize()
    {
        _icon = new NotifyIcon
        {
            Icon = CreateIcon(),
            Text = "ClaudeBlinker - Claude 세션 모니터",
            Visible = true
        };

        var menu = new ContextMenuStrip();

        _startupItem = new ToolStripMenuItem("시작 시 자동 실행")
        {
            Checked = IsStartupEnabled(),
            CheckOnClick = true
        };
        _startupItem.CheckedChanged += (_, _) => SetStartup(_startupItem.Checked);
        menu.Items.Add(_startupItem);

        menu.Items.Add("폰트 설정...", null, (_, _) => FontSettingsRequested?.Invoke(this, EventArgs.Empty));

        _removeMenu = new ToolStripMenuItem("세션 제거");
        _removeMenu.DropDownOpening += (_, _) => RebuildSessionItems();
        menu.Items.Add(_removeMenu);

        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add("종료", null, (_, _) => ExitRequested?.Invoke(this, EventArgs.Empty));

        _icon.ContextMenuStrip = menu;

        _icon.ShowBalloonTip(3000, "ClaudeBlinker 실행 중",
            "Claude 세션이 시작되면 작업표시줄에 동그라미가 표시됩니다.\n트레이 아이콘 우클릭 → 종료로 닫을 수 있습니다.",
            ToolTipIcon.Info);
    }

    private void RebuildSessionItems()
    {
        if (_removeMenu == null) return;
        _removeMenu.DropDownItems.Clear();

        var sessions = GetRunningSessions?.Invoke().ToList() ?? new List<(string, string)>();

        if (sessions.Count == 0)
        {
            _removeMenu.DropDownItems.Add(new ToolStripMenuItem("(실행 중인 세션 없음)") { Enabled = false });
            return;
        }

        foreach (var (sessionId, projectName) in sessions)
        {
            var id = sessionId;
            var item = new ToolStripMenuItem(projectName);
            item.Click += (_, _) => SessionRemoveRequested?.Invoke(this, id);
            _removeMenu.DropDownItems.Add(item);
        }
    }

    private static bool IsStartupEnabled()
    {
        using var key = Registry.CurrentUser.OpenSubKey(RunKey);
        return key?.GetValue(AppName) != null;
    }

    private static void SetStartup(bool enable)
    {
        using var key = Registry.CurrentUser.OpenSubKey(RunKey, writable: true);
        if (key == null) return;
        if (enable)
        {
            var exe = Environment.ProcessPath ?? System.Diagnostics.Process.GetCurrentProcess().MainModule!.FileName;
            key.SetValue(AppName, $"\"{exe}\"");
        }
        else
        {
            key.DeleteValue(AppName, throwOnMissingValue: false);
        }
    }

    private static Icon CreateIcon()
    {
        var bmp = new Bitmap(16, 16);
        using var g = Graphics.FromImage(bmp);
        g.Clear(Color.Transparent);
        g.FillEllipse(new SolidBrush(Color.FromArgb(255, 59, 130, 246)), 1, 1, 14, 14);
        var hIcon = bmp.GetHicon();
        bmp.Dispose();
        return Icon.FromHandle(hIcon);
    }

    public void Dispose()
    {
        _icon?.Dispose();
    }
}
