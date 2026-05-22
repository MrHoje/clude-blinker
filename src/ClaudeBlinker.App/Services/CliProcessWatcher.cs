using System.Collections.Concurrent;
using System.Diagnostics;
using System.IO;
using ClaudeBlinker.Interop;
using ClaudeBlinker.Models;

namespace ClaudeBlinker.Services;

/// <summary>
/// state 파일의 pid(=hook ppid, cmd.exe 등 단명 셸일 수 있음)를 기준으로
/// 프로세스 트리를 올라가 장기 실행 프로세스(node/claude CLI)를 찾아 폴링합니다.
/// </summary>
public class CliProcessWatcher : IDisposable
{
    private static readonly HashSet<string> ShellNames = new(StringComparer.OrdinalIgnoreCase)
        { "cmd", "powershell", "pwsh", "sh" };

    private readonly SessionStateManager _manager;
    private readonly string _sessionsFolder;

    // sessionId → 감시 중인 장기 프로세스 pid
    private readonly ConcurrentDictionary<string, int> _watchedPid = new();
    private readonly ConcurrentDictionary<string, byte> _pendingRemoval = new();

    private readonly System.Timers.Timer _pollTimer;

    public CliProcessWatcher(SessionStateManager manager)
    {
        _manager = manager;
        _sessionsFolder = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "ClaudeCodeTaskbarWatcher", "sessions");

        _manager.SessionsChanged += (_, _) => RefreshWatches();

        _pollTimer = new System.Timers.Timer(10_000);
        _pollTimer.Elapsed += (_, _) => PollDeadProcesses();
        _pollTimer.AutoReset = true;
        _pollTimer.Start();
    }

    private void RefreshWatches()
    {
        var active = _manager.GetAll()
            .Where(s => s.Status is "running" or "done" or "error" && s.Pid is > 0)
            .ToList();

        foreach (var id in _watchedPid.Keys.Except(active.Select(s => s.SessionId)).ToList())
            _watchedPid.TryRemove(id, out _);

        // 프로세스 트리 스냅샷 한 번만 찍음
        var tree = NativeMethods.SnapshotProcessTree();

        foreach (var session in active.Where(s => !_watchedPid.ContainsKey(s.SessionId)))
        {
            var longLivedPid = FindLongLivedAncestor(session.Pid!.Value, tree);
            if (longLivedPid > 0)
            {
                _watchedPid[session.SessionId] = longLivedPid;
                try
                {
                    var name = Process.GetProcessById(longLivedPid).ProcessName;
                    Log($"[watch pid={longLivedPid} name={name}] {session.SessionId[..8]}");
                }
                catch { Log($"[watch pid={longLivedPid}] {session.SessionId[..8]}"); }
            }
        }
    }

    // 셸 프로세스이면 부모로 올라가 장기 실행 프로세스 pid 반환
    private static int FindLongLivedAncestor(int startPid, Dictionary<int, (int parentPid, string exeName)> tree)
    {
        var visited = new HashSet<int>();
        var pid = startPid;
        for (int i = 0; i < 8; i++)
        {
            if (!visited.Add(pid)) break;
            if (!tree.TryGetValue(pid, out var info)) break;

            var exeName = Path.GetFileNameWithoutExtension(info.exeName);
            if (!ShellNames.Contains(exeName))
                return pid; // 셸이 아닌 첫 번째 프로세스

            pid = info.parentPid;
            if (pid <= 4) break;
        }
        return startPid; // fallback
    }

    private void PollDeadProcesses()
    {
        foreach (var session in _manager.GetAll()
            .Where(s => s.Status is "running" or "done" or "error")
            .ToList())
        {
            if (_pendingRemoval.ContainsKey(session.SessionId)) continue;
            if (!_watchedPid.TryGetValue(session.SessionId, out var pid)) continue;

            bool alive;
            try { var p = Process.GetProcessById(pid); alive = !p.HasExited; }
            catch (ArgumentException) { alive = false; }

            if (alive) continue;

            var ageSec = (DateTimeOffset.Now - session.UpdatedAt).TotalSeconds;
            // done/error: 5초 후 제거 / running: 30초 후 제거 (훅 셸 오탐 방지)
            var threshold = session.Status is "done" or "error" ? 5.0 : 30.0;
            if (ageSec < threshold) continue;

            Log($"[poll dead pid={pid}] {session.SessionId[..8]} status={session.Status} age={ageSec:0}s → removing");
            ScheduleRemoval(session.SessionId);
        }
    }

    private void ScheduleRemoval(string sessionId)
    {
        if (!_pendingRemoval.TryAdd(sessionId, 0)) return;
        Task.Run(async () =>
        {
            await Task.Delay(1000);
            var session = _manager.GetAll().FirstOrDefault(s => s.SessionId == sessionId);
            if (session != null && session.Status is "running" or "done" or "error")
            {
                Log($"[remove] {sessionId[..8]} status={session.Status}");
                var file = Path.Combine(_sessionsFolder, $"state-{sessionId}.json");
                try { if (File.Exists(file)) File.Delete(file); } catch { }
                _manager.RemoveSession(sessionId);
            }
            _pendingRemoval.TryRemove(sessionId, out _);
            _watchedPid.TryRemove(sessionId, out _);
        });
    }

    private static void Log(string msg)
    {
        try
        {
            var logPath = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "ClaudeCodeTaskbarWatcher", "claudeblinker.log");
            File.AppendAllText(logPath, $"[{DateTime.Now:HH:mm:ss.fff}] {msg}\n", System.Text.Encoding.UTF8);
        }
        catch { }
    }

    public void Dispose()
    {
        _pollTimer.Stop();
        _pollTimer.Dispose();
    }
}
