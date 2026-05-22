using System.Collections.Concurrent;
using ClaudeBlinker.Models;

namespace ClaudeBlinker.Services;

public class SessionStateManager
{
    private readonly ConcurrentDictionary<string, SessionState> _sessions = new();

    public event EventHandler? SessionsChanged;

    public IEnumerable<SessionState> GetAll() => _sessions.Values;

    public void ApplyState(SessionState incoming)
    {
        if (string.IsNullOrEmpty(incoming.SessionId)) return;

        if (incoming.Status == "closed")
        {
            _sessions.TryRemove(incoming.SessionId, out _);
        }
        else
        {
            _sessions.AddOrUpdate(incoming.SessionId, incoming, (_, existing) =>
            {
                // 더 오래된 이벤트는 무시
                if (incoming.UpdatedAt < existing.UpdatedAt) return existing;
                return incoming;
            });
        }

        SessionsChanged?.Invoke(this, EventArgs.Empty);
    }

    public void RemoveSession(string sessionId)
    {
        if (_sessions.TryRemove(sessionId, out _))
        {
            DeleteStateFile(sessionId);
            SessionsChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    public void KillAndRemove(string sessionId)
    {
        if (_sessions.TryGetValue(sessionId, out var session) && session.Pid is > 0)
        {
            try
            {
                var proc = System.Diagnostics.Process.GetProcessById(session.Pid.Value);
                if (proc.ProcessName.ToLower() == "node")
                    proc.Kill(entireProcessTree: true);
            }
            catch { }
        }
        RemoveSession(sessionId);
    }

    private void DeleteStateFile(string sessionId)
    {
        var sessionsFolder = System.IO.Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "ClaudeCodeTaskbarWatcher", "sessions");
        try { System.IO.File.Delete(System.IO.Path.Combine(sessionsFolder, $"state-{sessionId}.json")); } catch { }
    }

    public void AcknowledgeAll()
    {
        bool changed = false;
        foreach (var key in _sessions.Keys)
        {
            if (_sessions.TryGetValue(key, out var s) && (s.Status == "done" || s.Status == "error"))
            {
                s.Status = "acked";
                s.AckedAt = DateTimeOffset.Now;
                changed = true;
            }
        }
        if (changed)
            SessionsChanged?.Invoke(this, EventArgs.Empty);
    }

    public void RemoveStale()
    {
        var cutoff = DateTimeOffset.Now.AddHours(-1);
        bool changed = false;
        foreach (var key in _sessions.Keys.ToList())
        {
            if (_sessions.TryGetValue(key, out var s))
            {
                if (s.Status == "running" && s.UpdatedAt < cutoff)
                {
                    _sessions.TryRemove(key, out _);
                    changed = true;
                }
            }
        }
        if (changed)
            SessionsChanged?.Invoke(this, EventArgs.Empty);
    }

    // 터미널 창 닫힘 시 done/error 세션 + 파일 제거
    public void RemoveCompletedSessions()
    {
        var sessionsFolder = System.IO.Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "ClaudeCodeTaskbarWatcher", "sessions");
        bool changed = false;
        foreach (var key in _sessions.Keys.ToList())
        {
            if (_sessions.TryGetValue(key, out var s) && s.Status is "done" or "error")
            {
                _sessions.TryRemove(key, out _);
                try { System.IO.File.Delete(System.IO.Path.Combine(sessionsFolder, $"state-{key}.json")); } catch { }
                changed = true;
            }
        }
        if (changed) SessionsChanged?.Invoke(this, EventArgs.Empty);
    }

    public bool HasActiveNotifications() =>
        _sessions.Values.Any(s => s.Status is "done" or "error");

    public void ClearAll()
    {
        var sessionsFolder = System.IO.Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "ClaudeCodeTaskbarWatcher", "sessions");
        foreach (var key in _sessions.Keys.ToList())
        {
            _sessions.TryRemove(key, out _);
            try { System.IO.File.Delete(System.IO.Path.Combine(sessionsFolder, $"state-{key}.json")); } catch { }
        }
        SessionsChanged?.Invoke(this, EventArgs.Empty);
    }
}
