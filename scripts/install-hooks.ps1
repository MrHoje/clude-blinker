# ClaudeBlinker Hook 설치 스크립트
# Claude Code settings.json에 hook-writer.js를 UserPromptSubmit/Stop 이벤트에 등록

$settingsPath = "$env:USERPROFILE\.claude\settings.json"
$hookScript = Join-Path $PSScriptRoot "..\src\hook\hook-writer.js" | Resolve-Path | Select-Object -ExpandProperty Path

if (-not (Test-Path $settingsPath)) {
    Write-Host "settings.json을 찾을 수 없습니다: $settingsPath"
    exit 1
}
if (-not (Test-Path $hookScript)) {
    Write-Host "hook-writer.js를 찾을 수 없습니다: $hookScript"
    exit 1
}

# 백업
$ts = Get-Date -Format "yyyyMMdd_HHmmss"
$backupPath = "$settingsPath.bak.$ts"
Copy-Item $settingsPath $backupPath
Write-Host "백업 생성: $backupPath"

# JSON 파싱
$raw = Get-Content $settingsPath -Raw -Encoding utf8
$settings = $raw | ConvertFrom-Json

# hooks 객체 확인
if ($null -eq $settings.hooks) {
    $settings | Add-Member -NotePropertyName "hooks" -NotePropertyValue ([PSCustomObject]@{}) -Force
}

$runningCmd = "node `"$hookScript`" running"
$doneCmd    = "node `"$hookScript`" done"

function Add-HookEntry {
    param($settings, [string]$eventName, [string]$cmd)

    $newEntry = [PSCustomObject]@{
        hooks = @([PSCustomObject]@{ type = "command"; command = $cmd })
    }

    $existing = $settings.hooks.$eventName
    if ($null -eq $existing) {
        $settings.hooks | Add-Member -NotePropertyName $eventName -NotePropertyValue @($newEntry) -Force
        Write-Host "추가됨: $eventName -> $cmd"
    } else {
        # 이미 등록됐는지 확인
        $arr = @($existing)
        $found = $false
        foreach ($entry in $arr) {
            if ($entry.hooks | Where-Object { $_.command -like "*hook-writer.js*" }) {
                $found = $true
                break
            }
        }
        if ($found) {
            Write-Host "이미 등록됨: $eventName"
        } else {
            $settings.hooks | Add-Member -NotePropertyName $eventName -NotePropertyValue ($arr + @($newEntry)) -Force
            Write-Host "추가됨: $eventName -> $cmd"
        }
    }
}

Add-HookEntry $settings "UserPromptSubmit" $runningCmd
Add-HookEntry $settings "Stop" $doneCmd

# 저장 (Depth 20으로 중첩 보존)
$outJson = $settings | ConvertTo-Json -Depth 20
[System.IO.File]::WriteAllText($settingsPath, $outJson, [System.Text.Encoding]::UTF8)
Write-Host "설치 완료: $settingsPath"
