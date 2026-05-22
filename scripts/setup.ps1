#Requires -Version 5.1
<#
.SYNOPSIS
    ClaudeBlinker 자동 설치 스크립트
    ClaudeBlinker.exe, hook-writer.js 와 같은 폴더에 놓고 실행하세요.
#>

$ErrorActionPreference = "Continue"

$installDir   = Join-Path $env:LOCALAPPDATA "ClaudeBlinker"
$settingsPath = Join-Path $env:USERPROFILE ".claude\settings.json"
$srcExe       = Join-Path $PSScriptRoot "ClaudeBlinker.exe"
$srcHook      = Join-Path $PSScriptRoot "hook-writer.js"
$utf8NoBom    = New-Object System.Text.UTF8Encoding $false

# ── 사전 확인 ────────────────────────────────────────────
if (-not (Test-Path $srcExe))  { Write-Host "[오류] ClaudeBlinker.exe 를 이 스크립트와 같은 폴더에 놓으세요." -ForegroundColor Red; Read-Host "계속하려면 Enter"; exit 1 }
if (-not (Test-Path $srcHook)) { Write-Host "[오류] hook-writer.js 를 이 스크립트와 같은 폴더에 놓으세요."  -ForegroundColor Red; Read-Host "계속하려면 Enter"; exit 1 }

$node = Get-Command node -ErrorAction SilentlyContinue
if (-not $node) {
    Write-Host "[오류] Node.js 가 설치되어 있지 않습니다." -ForegroundColor Red
    Write-Host "       https://nodejs.org 에서 설치 후 이 스크립트를 다시 실행하세요."
    Read-Host "계속하려면 Enter"
    exit 1
}

# ── 파일 설치 ────────────────────────────────────────────
Write-Host "설치 폴더: $installDir"
New-Item -ItemType Directory -Force $installDir | Out-Null

$running = Get-Process ClaudeBlinker -ErrorAction SilentlyContinue
if ($running) {
    Write-Host "실행 중인 ClaudeBlinker 종료 중..."
    $running | Stop-Process -Force
    Start-Sleep -Milliseconds 800
}

Copy-Item $srcExe  (Join-Path $installDir "ClaudeBlinker.exe")  -Force
Copy-Item $srcHook (Join-Path $installDir "hook-writer.js")     -Force
Write-Host "파일 복사 완료"

# ── Hook 등록 ────────────────────────────────────────────
$hookScript = Join-Path $installDir "hook-writer.js"
$runningCmd = "node `"$hookScript`" running"
$doneCmd    = "node `"$hookScript`" done"

if (-not (Test-Path $settingsPath)) {
    New-Item -ItemType Directory -Force (Split-Path $settingsPath) | Out-Null
    [System.IO.File]::WriteAllText($settingsPath, '{}', $utf8NoBom)
    Write-Host "settings.json 새로 생성"
}

# 백업 (실패해도 계속)
try {
    $ts = Get-Date -Format "yyyyMMdd_HHmmss"
    Copy-Item $settingsPath "$settingsPath.bak.$ts" -ErrorAction Stop
    Write-Host "settings.json 백업: $settingsPath.bak.$ts"
} catch {
    Write-Host "settings.json 백업 생략 (파일 잠금 등)"
}

$raw = Get-Content $settingsPath -Raw -Encoding utf8
# BOM 제거
$raw = $raw -replace '^\xEF\xBB\xBF',''
if ([string]::IsNullOrWhiteSpace($raw)) { $raw = '{}' }

$settings = $raw | ConvertFrom-Json

if ($null -eq $settings.hooks) {
    $settings | Add-Member -NotePropertyName "hooks" -NotePropertyValue ([PSCustomObject]@{}) -Force
}

function Set-HookEntry($settings, [string]$eventName, [string]$cmd) {
    $newEntry = [PSCustomObject]@{
        hooks = @([PSCustomObject]@{ type = "command"; command = $cmd })
    }
    $existing = $settings.hooks.$eventName
    if ($null -eq $existing) {
        $settings.hooks | Add-Member -NotePropertyName $eventName -NotePropertyValue @($newEntry) -Force
        Write-Host "훅 등록: $eventName"
    } else {
        $arr   = @($existing)
        $found = $false
        foreach ($entry in $arr) {
            $match = @($entry.hooks) | Where-Object { $_.command -like "*hook-writer.js*" }
            if ($match) {
                $match | ForEach-Object { $_.command = $cmd }
                $found = $true
            }
        }
        if (-not $found) { $arr += @($newEntry) }
        $settings.hooks | Add-Member -NotePropertyName $eventName -NotePropertyValue $arr -Force
        Write-Host "훅 $(if ($found) {'갱신'} else {'추가'}): $eventName"
    }
}

Set-HookEntry $settings "UserPromptSubmit" $runningCmd
Set-HookEntry $settings "Stop"             $doneCmd

$json = $settings | ConvertTo-Json -Depth 20
[System.IO.File]::WriteAllText($settingsPath, $json, $utf8NoBom)
Write-Host "훅 등록 완료"

# ── 시작 프로그램 등록 ───────────────────────────────────
$runKey = "HKCU:\SOFTWARE\Microsoft\Windows\CurrentVersion\Run"
Set-ItemProperty $runKey -Name "ClaudeBlinker" -Value "`"$installDir\ClaudeBlinker.exe`""
Write-Host "시작 프로그램 등록 완료"

# ── 앱 실행 ──────────────────────────────────────────────
Write-Host "ClaudeBlinker 시작 중..."
Start-Process (Join-Path $installDir "ClaudeBlinker.exe")

Write-Host ""
Write-Host "✓ 설치 완료!" -ForegroundColor Green
Write-Host "  설치 위치 : $installDir"
Write-Host "  Claude Code 를 재시작하면 훅이 활성화됩니다."
Write-Host ""
Read-Host "Enter 키를 누르면 창이 닫힙니다"
