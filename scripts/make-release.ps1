# 배포용 zip 생성: ClaudeBlinker.exe + hook-writer.js + setup.ps1 + Install.bat
$root   = Split-Path $PSScriptRoot
$pubExe = Join-Path $root "bin\publish\ClaudeBlinker.exe"
$hookJs = Join-Path $root "src\hook\hook-writer.js"
$outZip = Join-Path $root "ClaudeBlinker_Setup.zip"
$tmpDir = Join-Path $env:TEMP ("CB_release_" + [guid]::NewGuid().ToString("N").Substring(0,8))

# publish 없으면 자동 실행
if (-not (Test-Path $pubExe)) {
    Write-Host "dotnet publish 실행 중..." -ForegroundColor Yellow
    dotnet publish "$root\src\ClaudeBlinker.App\ClaudeBlinker.App.csproj" `
        -c Release -r win-x64 --self-contained `
        -p:PublishSingleFile=true `
        -o "$root\bin\publish" | Select-String "오류|error" | Write-Host
    if (-not (Test-Path $pubExe)) { Write-Error "빌드 실패"; exit 1 }
}

New-Item -ItemType Directory -Force $tmpDir | Out-Null

# 파일 복사
Copy-Item $pubExe (Join-Path $tmpDir "ClaudeBlinker.exe")
Copy-Item $hookJs (Join-Path $tmpDir "hook-writer.js")
Copy-Item (Join-Path $PSScriptRoot "setup.ps1") (Join-Path $tmpDir "setup.ps1")

# Install.bat — 더블클릭 시 setup.ps1 자동 실행
@'
@echo off
chcp 65001 > nul
PowerShell -NoProfile -ExecutionPolicy Bypass -File "%~dp0setup.ps1"
'@ | Set-Content (Join-Path $tmpDir "Install.bat") -Encoding ascii

# zip 생성
if (Test-Path $outZip) { Remove-Item $outZip -Force }
Compress-Archive -Path "$tmpDir\*" -DestinationPath $outZip
Remove-Item $tmpDir -Recurse -Force

$mb = [math]::Round((Get-Item $outZip).Length / 1MB, 1)
Write-Host "생성 완료: $outZip ($mb MB)" -ForegroundColor Green
Write-Host "사용법: zip 압축 해제 후 Install.bat 더블클릭"
