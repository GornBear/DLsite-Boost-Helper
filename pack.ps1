# DLsite-Boost-Helper - 打包 Release 壓縮檔 (開發用，一般使用者不需要執行)
# Copyright (C) 2026 GornBear
# SPDX-License-Identifier: GPL-3.0-or-later
#
# 只複製下方白名單內的檔案，產生：
#   DLsite-Boost-Helper-v<版本>.zip  (7-Zip，檔名以 UTF-8 儲存)
#   DLsite-Boost-Helper-v<版本>.rar  (WinRAR)
#   SHA256SUMS.txt
# 壓縮檔內的最上層是 DLsite-Boost-Helper 資料夾。
#
# 用法：  powershell -ExecutionPolicy Bypass -File .\pack.ps1 [-OutDir <輸出資料夾>]

param([string]$OutDir = (Join-Path $PSScriptRoot 'dist'))

$ErrorActionPreference = 'Stop'
$root = $PSScriptRoot
$SingBoxExeSha = '314ef85ceff7a847c8c44d99cbfabfb906b1c00e227655ad38b1dbbb2aa563a3'  # 官方 v1.14.7 windows-amd64

$files = @(
    'manifest.json', 'background.js', 'connecting.html', 'connecting.js',
    'options.html', 'options.js', 'popup.html', 'popup.js', 'style.css', 'icons',
    'DLsiteBoostHelperHost.exe',
    'core\sing-box.exe', 'core\LICENSE-sing-box.txt', 'core\sing-box-NOTICE.txt',
    'src', 'build.ps1',
    'LICENSE', 'Readme.txt', 'README.md', 'README-繁體中文.md'
)

# ---- 檢查 ----------------------------------------------------------------------
foreach ($f in $files) { if (-not (Test-Path (Join-Path $root $f))) { throw "缺少檔案：$f" } }

$ver = (Get-Content (Join-Path $root 'manifest.json') -Raw -Encoding UTF8 | ConvertFrom-Json).version
$src = Get-Content (Join-Path $root 'src\DLsiteBoostHelperHost.cs') -Raw -Encoding UTF8
if ($src -notmatch 'public const string Version = "([^"]+)"') { throw '讀不到本機程式版本' }
if ($Matches[1] -ne $ver) { throw "版本不一致：manifest.json $ver，本機程式 $($Matches[1])" }

$exe = Join-Path $root 'DLsiteBoostHelperHost.exe'
if ((Get-Item $exe).LastWriteTime -lt (Get-Item (Join-Path $root 'src\DLsiteBoostHelperHost.cs')).LastWriteTime) {
    throw 'DLsiteBoostHelperHost.exe 比原始碼舊，請先執行 build.ps1'
}
$sb = (Get-FileHash (Join-Path $root 'core\sing-box.exe') -Algorithm SHA256).Hash.ToLower()
if ($sb -ne $SingBoxExeSha) { throw "core\sing-box.exe 不是官方 v1.14.7 ($sb)" }

$sevenZip = Join-Path $env:ProgramFiles '7-Zip\7z.exe'
$rar = Join-Path $env:ProgramFiles 'WinRAR\Rar.exe'
if (-not (Test-Path $sevenZip)) { throw "找不到 7-Zip：$sevenZip" }
if (-not (Test-Path $rar)) { throw "找不到 WinRAR：$rar" }

# ---- 複製到暫存資料夾 ------------------------------------------------------------
$name = "DLsite-Boost-Helper-v$ver"
New-Item -ItemType Directory -Force $OutDir | Out-Null
$OutDir = (Resolve-Path $OutDir).Path
$stageRoot = Join-Path $OutDir 'stage'
$stage = Join-Path $stageRoot 'DLsite-Boost-Helper'
if (Test-Path $stageRoot) { Remove-Item -Recurse -Force $stageRoot }
New-Item -ItemType Directory -Force $stage | Out-Null
foreach ($f in $files) {
    $dest = Join-Path $stage $f
    New-Item -ItemType Directory -Force (Split-Path $dest) | Out-Null
    Copy-Item (Join-Path $root $f) $dest -Recurse
}

# ---- 壓縮 ----------------------------------------------------------------------
$zip = Join-Path $OutDir "$name.zip"
$rarFile = Join-Path $OutDir "$name.rar"
Remove-Item $zip, $rarFile -ErrorAction SilentlyContinue
& $sevenZip a -tzip -mx=9 -mcu=on -bso0 -bsp0 $zip $stage
if ($LASTEXITCODE -ne 0) { throw '7-Zip 壓縮失敗' }
& $rar a -r -m5 -ma5 -ep1 -idq $rarFile $stage
if ($LASTEXITCODE -ne 0) { throw 'WinRAR 壓縮失敗' }
Remove-Item -Recurse -Force $stageRoot

$sums = foreach ($a in $zip, $rarFile) {
    '{0}  {1}' -f (Get-FileHash $a -Algorithm SHA256).Hash.ToLower(), (Split-Path $a -Leaf)
}
[IO.File]::WriteAllLines((Join-Path $OutDir 'SHA256SUMS.txt'), [string[]]$sums)

Write-Host "已產生：" -ForegroundColor Green
Get-ChildItem $OutDir -File | ForEach-Object { Write-Host ("  {0,-40} {1,12:N0} bytes" -f $_.Name, $_.Length) }
