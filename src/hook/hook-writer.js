'use strict';

const fs = require('fs');
const path = require('path');
const os = require('os');

const status = process.argv[2] || 'running';
const sessionsDir = path.join(
  process.env.LOCALAPPDATA || path.join(os.homedir(), 'AppData', 'Local'),
  'ClaudeCodeTaskbarWatcher',
  'sessions'
);

let rawInput = '';
process.stdin.setEncoding('utf8');
process.stdin.on('data', chunk => { rawInput += chunk; });
process.stdin.on('end', () => {
  try { run(rawInput); } catch (_) {}
  process.exit(0);
});
process.stdin.on('error', () => process.exit(0));

function run(raw) {
  let input = {};
  try { input = JSON.parse(raw); } catch (_) {}

  const sessionId = input.session_id || input.sessionId || ('manual-' + Date.now());
  const now = new Date().toISOString();

  fs.mkdirSync(sessionsDir, { recursive: true });

  const existing = readExisting(sessionId);
  const filePath = path.join(sessionsDir, `state-${sessionId}.json`);

  const state = {
    schema_version: 1,
    session_id: sessionId,
    status: status,
    cwd: input.cwd || process.cwd(),
    project_name: path.basename(input.cwd || process.cwd()),
    hook_event: input.hook_event_name || input.hookEventName || status,
    pid: existing ? existing.pid : null,
    last_prompt_excerpt: truncate(input.prompt || input.message || null, 80),
    transcript_path: input.transcript_path || null,
    error_message: input.error || input.message || null,
    started_at: existing ? existing.started_at : now,
    updated_at: now,
    acked_at: null
  };

  const tmpPath = filePath + '.tmp';
  fs.writeFileSync(tmpPath, JSON.stringify(state, null, 2), 'utf8');
  fs.renameSync(tmpPath, filePath);

  // running 이벤트일 때만 비동기로 CLI PID 탐색 후 파일 갱신
  if (status === 'running') {
    spawnPidFinder(filePath, process.ppid);
  }
}

function spawnPidFinder(stateFilePath, ppid) {
  try {
    const { spawn } = require('child_process');
    // PowerShell로 프로세스 트리를 올라가 메인 Claude CLI(node.exe) PID 탐색
    // cmd.exe → per-prompt node → main Claude CLI(node, 부모가 shell) 순으로 올라감
    const script = `
try {
  $snap = @{}
  Get-CimInstance Win32_Process | ForEach-Object {
    $snap[[int]$_.ProcessId] = [PSCustomObject]@{ P=[int]$_.ParentProcessId; N=$_.Name.ToLower() -replace '\\.exe','' }
  }
  $shells = 'cmd','powershell','pwsh','sh','conhost'
  $pid = [int]${ppid}
  $found = 0
  for ($i = 0; $i -lt 10; $i++) {
    if (-not $snap.ContainsKey($pid)) { break }
    $c = $snap[$pid]
    $pn = if ($snap.ContainsKey($c.P)) { $snap[$c.P].N } else { '' }
    if ($shells -contains $c.N) { $pid = $c.P; continue }
    if ($c.N -eq 'node' -and ($shells -contains $pn -or $pn -match '^(windowsterminal|wt|explorer)$' -or $pn -eq '')) {
      $found = $pid; break
    }
    $pid = $c.P
    if ($pid -le 4) { break }
  }
  if ($found -gt 0) {
    $f = '${stateFilePath.replace(/\\/g, '\\\\')}'
    if (Test-Path $f) {
      $s = Get-Content $f -Raw | ConvertFrom-Json
      $s.pid = $found
      [IO.File]::WriteAllText($f, ($s | ConvertTo-Json -Depth 5), [Text.Encoding]::UTF8)
    }
  }
} catch {}`.trim().replace(/\r?\n/g, ' ');

    const ps = spawn('powershell.exe',
      ['-NoProfile', '-NonInteractive', '-WindowStyle', 'Hidden', '-Command', script],
      { detached: true, stdio: 'ignore' }
    );
    ps.unref();
  } catch (_) {}
}

function readExisting(sessionId) {
  try {
    return JSON.parse(fs.readFileSync(path.join(sessionsDir, `state-${sessionId}.json`), 'utf8'));
  } catch (_) { return null; }
}

function truncate(str, maxLen) {
  if (!str || typeof str !== 'string') return null;
  return str.length > maxLen ? str.slice(0, maxLen) + '…' : str;
}
