# DLsite-Boost-Helper - 開發用建置腳本 (一般使用者不需要執行)
# Copyright (C) 2026 GornBear
# SPDX-License-Identifier: GPL-3.0-or-later
# 1. 用 Windows 內建的 .NET Framework csc.exe 編譯 src\DLsiteBoostHelperHost.cs
#    → DLsiteBoostHelperHost.exe
# 2. 若 core\sing-box.exe 不存在，從 GitHub 官方 Releases 下載並驗證 SHA256
#
# 用法：  powershell -ExecutionPolicy Bypass -File .\build.ps1

$ErrorActionPreference = 'Stop'
$SingBoxVer = '1.14.7'
$SingBoxSha = '61b1041bf371c8c275fca15987419110a1a4f4fae3221d89b40c6b4b84cb9924'

$root    = $PSScriptRoot
$extDir  = $root
$coreDir = Join-Path $extDir 'core'
$hostExe = Join-Path $extDir 'DLsiteBoostHelperHost.exe'
$coreExe = Join-Path $coreDir 'sing-box.exe'
New-Item -ItemType Directory -Force $coreDir | Out-Null

# ---- sing-box ----------------------------------------------------------------
if (-not (Test-Path $coreExe)) {
    Write-Host "下載 sing-box v$SingBoxVer ..."
    $zipName = "sing-box-$SingBoxVer-windows-amd64.zip"
    $tmp = Join-Path $env:TEMP ("dlb-singbox-" + [guid]::NewGuid().ToString('N'))
    New-Item -ItemType Directory -Force $tmp | Out-Null
    $zip = Join-Path $tmp $zipName
    [Net.ServicePointManager]::SecurityProtocol = [Net.SecurityProtocolType]::Tls12
    Invoke-WebRequest -Uri "https://github.com/SagerNet/sing-box/releases/download/v$SingBoxVer/$zipName" -OutFile $zip -UseBasicParsing
    $hash = (Get-FileHash $zip -Algorithm SHA256).Hash.ToLower()
    if ($hash -ne $SingBoxSha) { throw "sing-box 檔案雜湊不符 ($hash)" }
    Expand-Archive $zip -DestinationPath $tmp -Force
    Copy-Item (Join-Path $tmp "sing-box-$SingBoxVer-windows-amd64\sing-box.exe") $coreExe
    Copy-Item (Join-Path $tmp "sing-box-$SingBoxVer-windows-amd64\LICENSE") (Join-Path $coreDir 'LICENSE-sing-box.txt')
    Remove-Item -Recurse -Force $tmp
}

# ---- 編譯 host ----------------------------------------------------------------
$csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
if (-not (Test-Path $csc)) { $csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework\v4.0.30319\csc.exe' }
Get-Process DLsiteBoostHelperHost -ErrorAction SilentlyContinue | Where-Object { $_.Path -eq $hostExe } | Stop-Process -Force
& $csc /nologo /target:winexe /platform:anycpu /optimize+ /utf8output `
    /win32icon:"$(Join-Path $root 'src\app.ico')" `
    /r:System.Web.Extensions.dll /r:System.Windows.Forms.dll /r:System.Drawing.dll `
    /out:"$hostExe" "$(Join-Path $root 'src\DLsiteBoostHelperHost.cs')"
if ($LASTEXITCODE -ne 0) { throw '編譯失敗' }
Write-Host "已編譯：$hostExe" -ForegroundColor Green
