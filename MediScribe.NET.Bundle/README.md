# MediScribe.NET.Bundle - バンドルインストーラー

WiX Toolset を使用したバンドルインストーラープロジェクト。VC++ 再頒布可能パッケージを含む完全なインストーラーです。

## 概要

このプロジェクトは MediScribe.NET のバンドルインストーラー（EXE 形式）を生成します。MSI インストーラーに加えて、Visual C++ 2022 再頒布可能パッケージを同梱し、クリーンインストール環境でも依存関係を自動的に解決します。

> **推奨**: 一般ユーザー向け配布には、MSI 単体ではなくこのバンドルインストーラーの使用を推奨します。

## 技術スタック

| 項目 | 技術 |
|------|------|
| ビルドツール | WiX Toolset 6.0.2 |
| インストーラー形式 | WiX Bundle (EXE) |
| UI テーマ | WixStandardBootstrapperApplication (rtfLicense) |
| ローカライズ | 日本語 (ja-JP) |

## プロジェクト構造

```
MediScribe.NET.Bundle/
├── Bundle.wxs              # バンドル定義
├── ja-JP.wxl               # 日本語ローカライズ
├── MediScribe.NET.Bundle.wixproj  # プロジェクトファイル
├── Dependencies/
│   └── vc_redist.x64.exe   # VC++ 2022 再頒布可能パッケージ
└── bin/
    └── Release/
        └── MediScribe.NET.Setup.exe  # 出力ファイル
```

## ビルド方法

### 前提条件

1. **WiX Toolset 6.0.2** のインストール
2. **MediScribe.NET.Installer のビルド完了**
3. **VC++ 再頒布可能パッケージの配置**

### VC++ 再頒布可能パッケージの取得

```powershell
# Dependencies フォルダに配置
curl -L -o Dependencies\vc_redist.x64.exe https://aka.ms/vs/17/release/vc_redist.x64.exe
```

### ビルドコマンド

```powershell
# 先にメインアプリと MSI をビルド
dotnet build ..\MediScribe.NET\MediScribe.NET.csproj -c Release
dotnet build ..\MediScribe.NET.Installer\MediScribe.NET.Installer.wixproj -c Release

# バンドルインストーラーをビルド
dotnet build MediScribe.NET.Bundle.wixproj -c Release
```

### 出力ファイル

```
bin\Release\MediScribe.NET.Setup.exe
```

## バンドルの内容

### インストールチェーン

1. **Visual C++ 2022 Redistributable (x64)**
   - 既存インストールを検出してスキップ
   - サイレントインストール (`/install /quiet /norestart`)
   - `vcruntime140.dll` と `msvcp140.dll` の存在をチェック

2. **MediScribeNETSetup.msi**
   - メインアプリケーションの MSI インストーラー

### 依存関係の検出

```xml
<!-- VC++ ランタイムの存在確認 -->
<util:FileSearch Path="[SystemFolder]vcruntime140.dll" Result="exists" />
<util:FileSearch Path="[SystemFolder]msvcp140.dll" Result="exists" />
```

## バージョニング

バージョン番号はビルド日時から自動生成されます：
- 形式: `1.0.YYMM.DDHH`
- 例: 2025年12月14日 10時 → `1.0.2512.1410`

## インストーラー UI

- **テーマ**: rtfLicense（ライセンス表示付き）
- **ロゴ**: app.ico
- **ライセンス**: License.rtf
- **言語**: 日本語

## サイレントインストール

```powershell
# サイレントインストール
MediScribe.NET.Setup.exe /quiet /norestart

# ログ付きインストール
MediScribe.NET.Setup.exe /log install.log

# サイレントアンインストール
MediScribe.NET.Setup.exe /uninstall /quiet
```

## UpgradeCode

```
{2D7A1B9F-4B2E-4A0A-B4E3-9E7D6D822AAA}
```

> **重要**: UpgradeCode は変更しないでください。変更すると既存バージョンの検出・アップグレードができなくなります。

## .NET Framework について

.NET Framework 4.8 は Windows 10 バージョン 1903 以降に標準搭載されているため、バンドルには含めていません。

対応 OS:
- Windows 10 (1903 以降)
- Windows 11

## トラブルシューティング

### ビルドエラー: MSI が見つかりません

MediScribe.NET.Installer プロジェクトを先にビルドしてください：

```powershell
dotnet build ..\MediScribe.NET.Installer\MediScribe.NET.Installer.wixproj -c Release
```

### ビルドエラー: vc_redist.x64.exe が見つかりません

Dependencies フォルダに VC++ 再頒布可能パッケージを配置してください：

```powershell
curl -L -o Dependencies\vc_redist.x64.exe https://aka.ms/vs/17/release/vc_redist.x64.exe
```

### インストールエラー: VC++ のインストールに失敗

管理者権限で実行してください。または、VC++ を個別にインストールしてから MSI を使用してください。

## 関連プロジェクト

- [MediScribe.NET](../MediScribe.NET/readme.md) - メインアプリケーション
- [MediScribe.NET.Installer](../MediScribe.NET.Installer/README.md) - MSI インストーラー

## ライセンス

MIT License
