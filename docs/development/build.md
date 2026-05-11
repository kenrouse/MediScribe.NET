# ビルドガイド

MediScribe.NET をソースからビルドする方法を説明します。

## 📋 前提条件

### 必須

- **Visual Studio 2022** (Community Edition 以上)
  - ワークロード: 「.NET デスクトップ開発」
  - 個別コンポーネント: 「.NET Framework 4.8 SDK」

- **WiX Toolset 6.0.2** (インストーラービルド用)
  ```powershell
  dotnet tool install --global wix --version 6.0.2
  wix extension add -g WixToolset.UI.wixext/6.0.2
  wix extension add -g WixToolset.Util.wixext/6.0.2
  wix extension add -g WixToolset.NetFx.wixext/6.0.2
  wix extension add -g WixToolset.Bal.wixext/6.0.2
  ```

### オプション

- **Git** - ソースコードの取得
- **.NET SDK 8.0** - コマンドラインビルド用

## 📥 ソースコードの取得

```powershell
git clone https://github.com/kenrouse/MediScribe.NET.git
cd MediScribe.NET
```

## 🔨 ビルド方法

### Visual Studio を使用

1. `MediScribe.NET.slnx` を Visual Studio で開く
2. 構成を選択:
   - **Debug**: デバッグ用（ログファイル出力あり）
   - **Release**: 配布用
3. ビルド → ソリューションのビルド（または `Ctrl+Shift+B`）

### コマンドラインを使用

#### アプリケーションのみ

```powershell
# Debug ビルド
dotnet build MediScribe.NET -c Debug

# Release ビルド
dotnet build MediScribe.NET -c Release
```

出力先: `MediScribe.NET\bin\{Debug|Release}\net48\`

#### MSI インストーラー

```powershell
dotnet build MediScribe.NET.Installer -c Release
```

出力先: `MediScribe.NET.Installer\bin\x64\Release\ja-JP\MediScribeNETSetup.msi`

#### バンドルインストーラー（VC++ ランタイム付き）

```powershell
# VC++ Redistributable のダウンロード
New-Item -ItemType Directory -Force -Path "MediScribe.NET.Bundle\Dependencies"
Invoke-WebRequest -Uri "https://aka.ms/vs/17/release/vc_redist.x64.exe" -OutFile "MediScribe.NET.Bundle\Dependencies\vc_redist.x64.exe"

# バンドルのビルド
dotnet build MediScribe.NET.Bundle -c Release
```

出力先: `MediScribe.NET.Bundle\bin\Release\MediScribe.NET.Setup.exe`

## 📁 プロジェクト構成

```
MediScribe.NET/
├── MediScribe.NET/              # メインアプリケーション (WPF)
│   ├── MainWindow.xaml          # メイン UI
│   ├── MainWindow.xaml.cs       # メインロジック
│   ├── SettingsWindow.xaml      # 設定画面
│   ├── AppSettings.cs           # 設定管理
│   └── ...
├── MediScribe.NET.Installer/    # WiX MSI インストーラー
│   ├── Package.wxs              # インストーラー定義
│   └── ...
├── MediScribe.NET.Bundle/       # WiX バンドル
│   ├── Bundle.wxs               # バンドル定義
│   └── Dependencies/            # VC++ ランタイム配置先
└── docs/                        # ドキュメント
```

## 🔢 バージョン番号

バージョン番号はビルド日時から自動生成されます:

```
形式: 1.0.YYMM.DDHH
例:   1.0.2512.1014 = 2025年12月10日 14時
```

`MediScribe.NET.csproj` で定義:
```xml
<VersionPrefix>1.0.$(BuildYear)$(BuildMonth).$(BuildDay)$(BuildHour)</VersionPrefix>
```

## 🧪 デバッグ

### Debug ビルドの特徴

- ログファイル出力: `%LOCALAPPDATA%\MediScribe.NET\debug_log.txt`
- Whisper.net 内部ログの有効化
- クラッシュログ: `%LOCALAPPDATA%\MediScribe.NET\crash.log`

### Release ビルドの特徴

- ログファイル出力なし
- 最適化有効
- 配布用

## 📦 NuGet パッケージ

プロジェクトで使用している主要パッケージ:

| パッケージ | バージョン | 用途 |
|-----------|-----------|------|
| Whisper.net | 1.9.0 | 音声認識コア |
| Whisper.net.Runtime | 1.9.0 | CPU ランタイム |
| Whisper.net.Runtime.Cuda.Windows | 1.9.0 | CUDA ランタイム |
| Whisper.net.Runtime.Vulkan | 1.9.0 | Vulkan ランタイム |
| Whisper.net.Runtime.OpenVino | 1.9.0 | OpenVINO ランタイム |
| NAudio | 2.2.1 | オーディオ入出力 |
| System.Text.Json | 10.0.0 | JSON 処理 |

## 🚀 CI/CD

GitHub Actions による自動ビルド・リリース:

- `master` ブランチへのプッシュ時: 自動ビルド
- `v*` タグプッシュ時: リリースドラフト作成

ワークフロー: `.github/workflows/build-and-release.yml`

## ⚠️ 注意事項

### ランタイムサイズの削減

Release ビルドでは、不要なランタイム（Linux/macOS 向け）を自動削除しています:

```xml
<!-- MediScribe.NET.csproj -->
<Target Name="RemoveUnusedRuntimes" AfterTargets="Build" Condition="'$(Configuration)' == 'Release'">
  <!-- linux, macos, win-x86, win-arm64 を削除 -->
</Target>
```

### x64 専用

プロジェクトは x64 専用です。x86 ビルドはサポートされていません。

```xml
<PlatformTarget>x64</PlatformTarget>
```

---

次のステップ: [アーキテクチャ](architecture.md) でプロジェクト構成を確認
