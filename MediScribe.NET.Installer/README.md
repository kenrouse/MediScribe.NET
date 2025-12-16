# MediScribe.NET.Installer - MSI インストーラー

WiX Toolset を使用した MSI インストーラープロジェクト。

## 概要

このプロジェクトは MediScribe.NET の MSI インストーラーを生成します。アプリケーション本体と依存ライブラリをパッケージ化し、Windows 標準のインストーラー形式で配布できます。

> **注意**: このインストーラーには VC++ 再頒布可能パッケージが含まれていません。クリーンインストール環境では [MediScribe.NET.Bundle](../MediScribe.NET.Bundle/README.md) の使用を推奨します。

## 技術スタック

| 項目 | 技術 |
|------|------|
| ビルドツール | WiX Toolset 6.0.2 |
| インストーラー形式 | Windows Installer (MSI) |
| ローカライズ | 日本語 (ja-JP) |

## プロジェクト構造

```
MediScribe.NET.Installer/
├── Package.wxs             # メインインストーラー定義
├── ja-JP.wxl               # 日本語ローカライズ
├── MediScribe.NET.Installer.wixproj  # プロジェクトファイル
└── bin/
    └── x64/
        └── Release/
            └── ja-JP/
                └── MediScribeNETSetup.msi  # 出力ファイル
```

## ビルド方法

### 前提条件

1. **WiX Toolset 6.0.2** のインストール
   - Visual Studio 拡張機能、または dotnet tool でインストール
   
2. **MediScribe.NET プロジェクトの Release ビルド**
   - インストーラーは Release ビルド出力を参照します

### ビルドコマンド

```powershell
# 先にメインアプリをビルド
dotnet build ..\MediScribe.NET\MediScribe.NET.csproj -c Release

# MSI インストーラーをビルド
dotnet build MediScribe.NET.Installer.wixproj -c Release
```

### 出力ファイル

```
bin\x64\Release\ja-JP\MediScribeNETSetup.msi
```

## インストーラーの内容

### アプリケーション

- `MediScribe.NET.exe` - メインアプリケーション

### 依存ライブラリ

#### マネージド DLL
- NAudio.dll, NAudio.*.dll (音声処理)
- Whisper.net.dll (音声認識)
- System.*.dll (システムライブラリ)
- Microsoft.*.dll (拡張ライブラリ)

#### ネイティブランタイム
```
runtimes\win-x64\native\
├── ggml-base-whisper.dll
├── ggml-cpu-whisper.dll
├── ggml-whisper.dll
├── whisper.dll
└── (GPU ランタイム DLL)
```

### リソース
- `DMiME-1.1.txt` - 医療用語辞書
- `app.ico` - アプリケーションアイコン

## インストール先

```
C:\Program Files\MediScribe\MediScribe.NET\
```

## ショートカット

インストーラーは以下の場所にショートカットを作成します：
- **スタートメニュー**: MediScribe.NET
- **デスクトップ**: MediScribe.NET

## バージョニング

バージョン番号はビルド日時から自動生成されます：
- 形式: `1.0.YYMM.DDHH`
- `BeforeBuild` ターゲットで `BundleVersion` 変数を設定

## アップグレード

- **メジャーアップグレード対応**: 新バージョンをインストールすると旧バージョンは自動的にアンインストールされます
- **UpgradeCode**: `{BC0D227A-B52A-4EDD-9C18-DFF62167007F}` (変更不可)

## サイレントインストール

```powershell
# サイレントインストール
msiexec /i MediScribeNETSetup.msi /quiet /norestart

# ログ付きインストール
msiexec /i MediScribeNETSetup.msi /l*v install.log

# アンインストール
msiexec /x MediScribeNETSetup.msi /quiet
```

## 前提条件

インストーラーは以下の条件をチェックします：

1. **.NET Framework 4.8 以降**
   - Windows 10 1903 以降は標準搭載

2. **Visual C++ 2022 再頒布可能パッケージ (x64)**
   - 未インストールの場合、アプリ起動時にダウンロードリンクを案内

## トラブルシューティング

### ビルドエラー: WiX Toolset が見つかりません

```powershell
# dotnet tool としてインストール
dotnet tool install --global wix

# または Visual Studio 拡張機能からインストール
```

### ビルドエラー: ファイルが見つかりません

MediScribe.NET プロジェクトを先に Release でビルドしてください：

```powershell
dotnet build ..\MediScribe.NET\MediScribe.NET.csproj -c Release
```

## 関連プロジェクト

- [MediScribe.NET](../MediScribe.NET/readme.md) - メインアプリケーション
- [MediScribe.NET.Bundle](../MediScribe.NET.Bundle/README.md) - バンドルインストーラー（推奨）

## ライセンス

MIT License
