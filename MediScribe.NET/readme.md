# MediScribe.NET - メインアプリケーション

医療向け音声文字起こし WPF デスクトップアプリケーション。

## 概要

このプロジェクトは MediScribe.NET のメインアプリケーションです。Whisper.net を使用した音声認識と、NAudio による音声入力処理を組み合わせて、リアルタイムの音声文字起こしを実現します。

## 技術スタック

| 項目 | 技術 |
|------|------|
| フレームワーク | .NET Framework 4.8 |
| UI | WPF (Windows Presentation Foundation) |
| 音声認識 | Whisper.net 1.9.0 |
| 音声入力 | NAudio 2.2.1 |
| 設定管理 | System.Text.Json |

## プロジェクト構造

```
MediScribe.NET/
├── App.xaml(.cs)           # アプリケーションエントリーポイント
├── MainWindow.xaml(.cs)    # メインウィンドウ
├── SettingsWindow.xaml(.cs)# 設定ウィンドウ
├── InputDialog.xaml(.cs)   # 入力ダイアログ
├── StatusOverlayWindow.xaml(.cs) # ステータスオーバーレイ
├── AppSettings.cs          # 設定管理クラス
├── Properties/
│   └── AssemblyInfo.cs     # アセンブリ情報
├── Resources/
│   └── app.ico             # アプリケーションアイコン
└── DMiME-1.1/
    └── DMiME-1.1.txt       # 医療用語辞書
```

## 主要コンポーネント

### MainWindow
- 音声入力デバイスの選択・制御
- ホットキーによる録音開始/停止
- Whisper.net による音声認識処理
- 認識結果の表示とクリップボードへのコピー

### SettingsWindow
- ホットキー設定（Pause / Shift / ScrollLock）
- Whisper モデル選択・ダウンロード管理
- ランタイム設定（auto / cuda / vulkan / openvino / cpu）
- ログ自動スクロール設定

### StatusOverlayWindow
- 録音中・推論中のステータス表示
- 常に最前面に表示される小さなオーバーレイ

### AppSettings
- 設定の永続化（`%LOCALAPPDATA%\MediScribe.NET\settings.json`）
- 標準モデル一覧の定義
- カスタムモデル管理

## 依存ライブラリ

### NuGet パッケージ

| パッケージ | バージョン | 用途 |
|-----------|----------|------|
| Whisper.net | 1.9.0 | 音声認識エンジン |
| Whisper.net.Runtime.* | 1.9.0 | ネイティブランタイム |
| NAudio | 2.2.1 | 音声入出力 |
| System.Text.Json | 10.0.0 | JSON シリアライズ |

### システム参照

- System.Management - GPU 検出用

## ビルド方法

### 前提条件

- Visual Studio 2022
- .NET Framework 4.8 開発ツール

### ビルドコマンド

```powershell
# Release ビルド
dotnet build MediScribe.NET.csproj -c Release

# Debug ビルド
dotnet build MediScribe.NET.csproj -c Debug
```

### 出力先

```
bin\x64\Release\    # Release ビルド
bin\x64\Debug\      # Debug ビルド
```

## バージョニング

バージョン番号はビルド日時から自動生成されます：

- 形式: `1.0.YYMM.DDHH`
- 例: 2025年12月14日 10時 → `1.0.2512.1410`

`MediScribe.NET.csproj` の `BeforeBuild` ターゲットで `Properties\AssemblyInfo.cs` を自動更新します。

## 開発時の注意

### GPU 検出

`MainWindow.DetectPhysicalGpu()` メソッドで物理 GPU を検出し、仮想マシン（Hyper-V, VMware, VirtualBox など）では自動的に CPU ランタイムを使用します。

### デバッグビルド

DEBUG ビルドでは以下の追加機能が有効になります：
- クラッシュログ出力（`%LOCALAPPDATA%\MediScribe.NET\crash.log`）
- デバッグログ出力（`%LOCALAPPDATA%\MediScribe.NET\debug.log`）

## 関連プロジェクト

- [MediScribe.NET.Installer](../MediScribe.NET.Installer/README.md) - MSI インストーラー
- [MediScribe.NET.Bundle](../MediScribe.NET.Bundle/README.md) - バンドルインストーラー

## ライセンス

MIT License
