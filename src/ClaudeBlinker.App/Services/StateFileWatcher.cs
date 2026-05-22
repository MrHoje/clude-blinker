using System.Collections.Concurrent;
using System.IO;
using System.Text.Json;
using ClaudeBlinker.Models;

namespace ClaudeBlinker.Services;

public class StateFileWatcher : IDisposable
{
    private readonly string _watchFolder;
    private readonly SessionStateManager _manager;
    private FileSystemWatcher? _watcher;
    private readonly ConcurrentDictionary<string, DateTime> _debounce = new();
    private static readonly TimeSpan DebounceInterval = TimeSpan.FromMilliseconds(150);
    private static readonly JsonSerializerOptions JsonOpts = new()
    {
        PropertyNameCaseInsensitive = true
    };

    public StateFileWatcher(SessionStateManager manager)
    {
        _manager = manager;
        _watchFolder = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "ClaudeCodeTaskbarWatcher", "sessions");
    }

    public void Start()
    {
        Directory.CreateDirectory(_watchFolder);

        // 시작 시 오래된 파일 자동 정리 (2시간 이상 지난 done/acked/closed, manual- 접두사)
        PurgeStaleFiles();

        // 기존 파일 로드
        foreach (var file in Directory.GetFiles(_watchFolder, "state-*.json"))
            TryLoadFile(file);

        _watcher = new FileSystemWatcher(_watchFolder)
        {
            Filter = "*",
            NotifyFilter = NotifyFilters.LastWrite | NotifyFilters.FileName,
            InternalBufferSize = 65536,
            EnableRaisingEvents = true
        };

        _watcher.Created += OnFileEvent;
        _watcher.Changed += OnFileEvent;
        _watcher.Renamed += OnFileRenamed;
        _watcher.Deleted += OnFileDeleted;
        _watcher.Error += OnWatcherError;
    }

    private void OnFileEvent(object sender, FileSystemEventArgs e)
    {
        if (!e.Name?.StartsWith("state-") == true || !e.Name.EndsWith(".json")) return;
        var now = DateTime.UtcNow;
        if (_debounce.TryGetValue(e.FullPath, out var last) && (now - last) < DebounceInterval)
            return;
        _debounce[e.FullPath] = now;
        Log($"[file event] {e.ChangeType} {Path.GetFileName(e.FullPath)}");
        Task.Run(() => TryLoadFile(e.FullPath));
    }

    private void OnFileRenamed(object sender, RenamedEventArgs e)
    {
        // .tmp → .json atomic rename 처리
        if (!e.Name?.EndsWith(".json") == true || e.Name.EndsWith(".tmp")) return;
        if (!e.Name.StartsWith("state-")) return;
        var now = DateTime.UtcNow;
        if (_debounce.TryGetValue(e.FullPath, out var last) && (now - last) < DebounceInterval)
            return;
        _debounce[e.FullPath] = now;
        Log($"[renamed] {Path.GetFileName(e.OldName)} → {Path.GetFileName(e.Name)}");
        Task.Run(() => TryLoadFile(e.FullPath));
    }

    private void OnFileDeleted(object sender, FileSystemEventArgs e)
    {
        // atomic rename(tmp→json) 시 Deleted+Created 이벤트가 발생할 수 있음
        // 파일이 실제로 없을 때만 제거
        Task.Run(() =>
        {
            Thread.Sleep(200); // Created 이벤트가 뒤따라올 경우 대기
            if (!File.Exists(e.FullPath))
            {
                var sessionId = ExtractSessionId(e.Name ?? "");
                if (!string.IsNullOrEmpty(sessionId))
                    _manager.RemoveSession(sessionId);
            }
        });
    }

    private void OnWatcherError(object sender, ErrorEventArgs e)
    {
        // 버퍼 오버플로우 등 — watcher 재시작
        try
        {
            _watcher?.Dispose();
            Start();
        }
        catch { /* 재시작 실패 시 무시 */ }
    }

    private void TryLoadFile(string path)
    {
        for (int attempt = 0; attempt < 3; attempt++)
        {
            try
            {
                var json = File.ReadAllText(path);
                var state = JsonSerializer.Deserialize<SessionState>(json, JsonOpts);
                if (state != null && !string.IsNullOrEmpty(state.SessionId))
                {
                    Log($"[apply] {state.SessionId[..8]} status={state.Status}");
                    _manager.ApplyState(state);
                }
                return;
            }
            catch
            {
                Thread.Sleep(50);
            }
        }
        Log($"[load fail] {Path.GetFileName(path)}");
    }

    private void PurgeStaleFiles()
    {
        var cutoff = DateTimeOffset.Now.AddHours(-2);
        foreach (var path in Directory.GetFiles(_watchFolder, "state-*.json"))
        {
            try
            {
                var fileName = Path.GetFileName(path);
                // manual- 접두사는 hook 파싱 실패 파일 — 항상 제거
                if (fileName.StartsWith("state-manual-"))
                {
                    File.Delete(path);
                    continue;
                }
                var json = File.ReadAllText(path);
                var state = JsonSerializer.Deserialize<SessionState>(json, JsonOpts);
                if (state == null) { File.Delete(path); continue; }

                // done/acked/closed 상태이고 2시간 이상 지난 파일 제거
                if (state.Status is "done" or "acked" or "closed" && state.UpdatedAt < cutoff)
                    File.Delete(path);

                // running 상태인데 30분 이상 업데이트 없으면 제거 (터미널 강제종료 등)
                var staleCutoff = DateTimeOffset.Now.AddMinutes(-30);
                if (state.Status == "running" && state.UpdatedAt < staleCutoff)
                    File.Delete(path);
            }
            catch { /* 파싱 실패 파일 무시 */ }
        }
    }

    private static string ExtractSessionId(string fileName)
    {
        // state-{session_id}.json
        if (fileName.StartsWith("state-") && fileName.EndsWith(".json"))
            return fileName[6..^5];
        return string.Empty;
    }

    // 디스크 상태와 메모리 상태를 동기화 (스테일 타이머에서 호출)
    public void Rescan()
    {
        PurgeStaleFiles();

        var fileSessionIds = new HashSet<string>();
        foreach (var file in Directory.GetFiles(_watchFolder, "state-*.json"))
        {
            var sessionId = ExtractSessionId(Path.GetFileName(file));
            if (!string.IsNullOrEmpty(sessionId))
            {
                fileSessionIds.Add(sessionId);
                TryLoadFile(file);
            }
        }

        // 파일이 없는 메모리 세션 제거
        foreach (var sessionId in _manager.GetAll().Select(s => s.SessionId).ToList())
        {
            if (!fileSessionIds.Contains(sessionId))
                _manager.RemoveSession(sessionId);
        }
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
        _watcher?.Dispose();
    }
}
