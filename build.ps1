<#
.SYNOPSIS
    MediScribe.NET ローカルビルドスクリプト

.DESCRIPTION
    アプリケーション本体、MSI インストーラー、バンドル (.exe) をビルドし、
    成果物を artifacts\ ディレクトリにまとめます。
    GitHub Actions の build-and-release.yml と同等の処理をローカルで実行します。

.PARAMETER Configuration
    ビルド構成 (Debug | Release)。既定値は Release。

.PARAMETER Target
    ビルド対象 (App | Installer | Bundle | All)。既定値は All。

.PARAMETER SkipRestore
    NuGet restore をスキップする。

.PARAMETER SkipVcRedistDownload
    VC++ Redistributable のダウンロードをスキップする (既存ファイルを再利用)。

.EXAMPLE
    .\build.ps1
    すべてを Release 構成でビルド。

.EXAMPLE
    .\build.ps1 -Target App -Configuration Debug
    アプリのみ Debug 構成でビルド。
#>
[CmdletBinding()]
param(
    [ValidateSet('Debug', 'Release')]
    [string]$Configuration = 'Release',

    [ValidateSet('App', 'Installer', 'Bundle', 'All')]
    [string]$Target = 'All',

    [switch]$SkipRestore,
    [switch]$SkipVcRedistDownload
)

$ErrorActionPreference = 'Stop'
Set-Location -Path $PSScriptRoot

function Write-Step {
    param([string]$Message)
    Write-Host ""
    Write-Host "==> $Message" -ForegroundColor Cyan
}

function Invoke-Checked {
    param([scriptblock]$Script, [string]$Description)
    & $Script
    if ($LASTEXITCODE -ne 0) {
        throw "$Description が失敗しました (exit code: $LASTEXITCODE)"
    }
}

# 前提ツール確認
Write-Step "前提ツールを確認"
$dotnet = Get-Command dotnet -ErrorAction SilentlyContinue
if (-not $dotnet) { throw "dotnet コマンドが見つかりません。.NET SDK をインストールしてください。" }
Write-Host "  dotnet: $($dotnet.Source)"

if ($Target -in @('Installer', 'Bundle', 'All')) {
    $wix = Get-Command wix -ErrorAction SilentlyContinue
    if (-not $wix) {
        Write-Warning "WiX Toolset が見つかりません。次のコマンドでインストールしてください:"
        Write-Warning "  dotnet tool install --global wix --version 6.0.2"
        throw "WiX Toolset が必要です。"
    }
    Write-Host "  wix: $($wix.Source)"
}

# バージョン生成 (csproj 側で自動計算されるが参考表示)
$now = Get-Date
$version = $now.ToString('yyyy.MMdd.HHmm.ssff')
Write-Host "  Version (参考): v$version"
Write-Host "  Configuration : $Configuration"
Write-Host "  Target        : $Target"

# Restore
if (-not $SkipRestore) {
    Write-Step "NuGet パッケージを復元"
    Invoke-Checked { dotnet restore MediScribe.NET\MediScribe.NET.csproj } "dotnet restore"
}

# App
if ($Target -in @('App', 'All')) {
    Write-Step "アプリケーションをビルド"
    $restoreArg = if ($SkipRestore) { '--no-restore' } else { '' }
    Invoke-Checked {
        dotnet build MediScribe.NET\MediScribe.NET.csproj -c $Configuration -p:Platform=x64 $restoreArg
    } "アプリケーションのビルド"
}

# Installer
if ($Target -in @('Installer', 'All')) {
    Write-Step "MSI インストーラーをビルド"
    Invoke-Checked {
        dotnet build MediScribe.NET.Installer\MediScribe.NET.Installer.wixproj -c $Configuration
    } "Installer のビルド"
}

# Bundle
if ($Target -in @('Bundle', 'All')) {
    Write-Step "VC++ Redistributable を準備"
    $depDir = "MediScribe.NET.Bundle\Dependencies"
    $vcRedist = Join-Path $depDir "vc_redist.x64.exe"
    New-Item -ItemType Directory -Force -Path $depDir | Out-Null

    if ((Test-Path $vcRedist) -and $SkipVcRedistDownload) {
        Write-Host "  既存の vc_redist.x64.exe を再利用"
    } elseif (-not (Test-Path $vcRedist)) {
        Write-Host "  vc_redist.x64.exe をダウンロード中..."
        Invoke-WebRequest -Uri "https://aka.ms/vs/17/release/vc_redist.x64.exe" -OutFile $vcRedist
    } else {
        Write-Host "  vc_redist.x64.exe は既に存在します"
    }

    Write-Step "バンドルをビルド"
    Invoke-Checked {
        dotnet build MediScribe.NET.Bundle\MediScribe.NET.Bundle.wixproj -c $Configuration
    } "Bundle のビルド"
}

# 成果物まとめ
if ($Target -eq 'All' -and $Configuration -eq 'Release') {
    Write-Step "成果物を artifacts\ にコピー"
    $artifacts = Join-Path $PSScriptRoot 'artifacts'
    New-Item -ItemType Directory -Force -Path $artifacts | Out-Null

    $msi = "MediScribe.NET.Installer\bin\x64\Release\ja-JP\MediScribeNETSetup.msi"
    $exe = "MediScribe.NET.Bundle\bin\Release\MediScribe.NET.Setup.exe"

    if (Test-Path $msi) {
        Copy-Item $msi -Destination $artifacts -Force
        Write-Host "  $(Split-Path $msi -Leaf)"
    } else {
        Write-Warning "MSI が見つかりません: $msi"
    }
    if (Test-Path $exe) {
        Copy-Item $exe -Destination $artifacts -Force
        Write-Host "  $(Split-Path $exe -Leaf)"
    } else {
        Write-Warning "Bundle が見つかりません: $exe"
    }
}

Write-Host ""
Write-Host "ビルドが完了しました。" -ForegroundColor Green
