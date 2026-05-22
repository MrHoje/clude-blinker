# ClaudeBlinker Hook 제거 스크립트

$settingsPath = "$env:USERPROFILE\.claude\settings.json"

if (-not (Test-Path $settingsPath)) {
    Write-Error "settings.json을 찾을 수 없습니다: $settingsPath"
    exit 1
}

$backupPath = "$settingsPath.bak.$(Get-Date -Format 'yyyyMMdd_HHmmss')"
Copy-Item $settingsPath $backupPath
Write-Host "백업 생성: $backupPath"

$json = Get-Content $settingsPath -Raw -Encoding utf8 | ConvertFrom-Json

if ($json.hooks) {
    if ($json.hooks.UserPromptSubmit) {
        $json.hooks.UserPromptSubmit = @($json.hooks.UserPromptSubmit | Where-Object {
            -not ($_.hooks | Where-Object { $_.command -like "*hook-writer.js*" })
        })
    }
    if ($json.hooks.Stop) {
        $json.hooks.Stop = @($json.hooks.Stop | Where-Object {
            -not ($_.hooks | Where-Object { $_.command -like "*hook-writer.js*" })
        })
    }
}

$json | ConvertTo-Json -Depth 20 | Set-Content $settingsPath -Encoding utf8
Write-Host "제거 완료"
