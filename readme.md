# MediScribe.NET

医療向け音声文字起こしデスクトップアプリケーション。複数の音声認識エンジン (Vosk / sherpa-onnx / Whisper) を切り替え可能で、医療現場での記録作成を効率化します。

[![Build and Release](https://github.com/kenrouse/MediScribe.NET/actions/workflows/build-and-release.yml/badge.svg)](https://github.com/kenrouse/MediScribe.NET/actions/workflows/build-and-release.yml)

![MediScribe.NET メイン画面](docs/images/main-window.png)

## 📥 ダウンロード

**[最新リリースをダウンロード](https://github.com/kenrouse/MediScribe.NET/releases/latest)**

| ファイル | 説明 |
|---------|------|
| `MediScribe.NET.Setup.exe` | **推奨** - VC++ ランタイム付きバンドルインストーラー |
| `MediScribeNETSetup.msi` | MSI インストーラー（VC++ ランタイムが既にある環境向け） |

## ✨ 主な機能

- �️ **マルチエンジン対応** - Vosk / sherpa-onnx (ReazonSpeech-k2-v2) / Whisper (ggml) をモデルごとに選択して性能を比較可能
- ⚡ **疑似ストリーミング認識** - Silero VAD + ローリング部分 decode により、オフラインモデルでも話したそばから認識テキストを表示
- 🏥 **医療用達モデル** - Vosk 医療ファインチューニングモデル ・ Kotoba-Whisper 他
- ⌨️ **ホットキー操作** - キーを押している間だけ録音、離すと文字起こし ・ クリップボード負け送信
- 🖥️ **オーバーレイ表示** - 録音中・推論中のステータスと部分認識結果を常に確認可能
- 🔌 **オフライン動作** - 初回のモデルダウンロード以降はインターネット不要

## 📚 ドキュメント

| ドキュメント | 説明 |
|-------------|------|
| [クイックスタート](docs/quickstart.md) | インストールから初回使用まで（5分で開始）|
| [使い方ガイド](docs/usage.md) | 詳細な操作方法 |
| [設定リファレンス](docs/settings.md) | 設定項目の詳細 |
| [モデル一覧](docs/models.md) | 使用可能な音声認識モデル |
| [トラブルシューティング](docs/troubleshooting.md) | よくある問題と解決方法 |
| [FAQ](docs/faq.md) | よくある質問 |
| [ビルドガイド](docs/development/build.md) | ソースからのビルド方法 |

## 💻 動作環境

| 項目 | 要件 |
|------|------|
| OS | Windows 10 (1903以降) / Windows 11 x64 |
| ランタイム | .NET Framework 4.8（Windows 10 1903以降は標準搭載）|
| 依存関係 | Visual C++ 2022 再頒布可能パッケージ（バンドルインストーラーで自動インストール）|
| ハードウェア | 音声入力デバイス（マイク）|


## 🚀 クイックスタート

1. [最新リリース](https://github.com/kenrouse/MediScribe.NET/releases/latest)から `MediScribe.NET.Setup.exe` をダウンロード
2. インストーラーを実行
3. アプリを起動し、マイクを選択
4. Pause キーを押しながら話す → 離すと文字起こし

詳細は[クイックスタートガイド](docs/quickstart.md)を参照してください。

## 🎙️ 対応エンジン・モデル

| エンジン | 代表モデル | 特徴 |
|---|---|---|
| **Vosk** | vosk-model-small-ja-0.22 (48MB) / vosk-model-ja-0.22 (1GB) / vosk-model-ja-medical (1.7GB) | 軽量・トゥルストリーミング、医療ファインチューニング済モデルあり |
| **sherpa-onnx** | ReazonSpeech-k2-v2 (Zipformer Transducer, 約 600MB) / Parakeet TDT-CTC ja (NeMo CTC, 約 625MB) | k2/Next-gen Kaldi、Transducer / NeMo CTC を自動判別。VAD + ローリング decode による疑似ストリーミング |
| **Whisper (ggml)** | small / medium / large-v3 / Kotoba-Whisper v2.0 | 性能比較用、CPU 推論 |

全モデル一覧は[モデル一覧](docs/models.md)を参照してください。

## ⚙️ 設定

設定は「⚙ 設定」ボタンから変更できます。

| 設定項目 | 説明 | デフォルト |
|----------|------|-----------|
| ホットキー | 録音トリガーキー | Pause |
| 使用モデル | Vosk / sherpa-onnx / Whisper モデル | vosk-model-small-ja-0.22 |
| 自動スクロール | ログ自動スクロール | ON |

設定ファイル: `%LOCALAPPDATA%\MediScribe.NET\settings.json`

## 🛠️ 技術スタック

| ライブラリ | 用途 |
|------------|------|
| [Vosk](https://alphacephei.com/vosk/) | リアルタイム音声認識エンジン (Kaldi ベース) |
| [sherpa-onnx](https://github.com/k2-fsa/sherpa-onnx) | Next-gen Kaldi / k2 ベースの ONNX 音声認識エンジン |
| [Whisper.net](https://github.com/sandrohanea/whisper.net) | Whisper (ggml) 音声認識エンジン |
| [NAudio](https://github.com/naudio/NAudio) | オーディオ入出力 |
| [SharpCompress](https://github.com/adamhathcock/sharpcompress) | sherpa-onnx 配布アーカイブ (.tar.bz2) 展開 |

## 📂 プロジェクト構成

```
MediScribe.NET/              メインアプリ (WPF / .NET Framework 4.8)
MediScribe.NET.Installer/    WiX MSI インストーラー
MediScribe.NET.Bundle/       WiX バンドル (VC++ ランタイム付き)
docs/                        ドキュメント
```

詳細は各プロジェクトの README を参照:
- [MediScribe.NET](MediScribe.NET/readme.md) - アプリケーション開発者向け情報
- [MediScribe.NET.Installer](MediScribe.NET.Installer/README.md) - MSI インストーラービルド
- [MediScribe.NET.Bundle](MediScribe.NET.Bundle/README.md) - バンドルインストーラービルド

## 🔧 開発

### ビルド要件

- Visual Studio 2022 (.NET デスクトップ開発ワークロード)
- WiX Toolset 6.0.2 (インストーラービルド用)

### ビルド手順

```powershell
# アプリケーションをビルド
dotnet build MediScribe.NET -c Release

# MSI インストーラーをビルド
dotnet build MediScribe.NET.Installer -c Release

# バンドルインストーラーをビルド（推奨）
dotnet build MediScribe.NET.Bundle -c Release
```

詳細は[ビルドガイド](docs/development/build.md)を参照してください。

## 🔄 CI/CD

GitHub Actions による自動化:
- `master` ブランチへのプッシュ時に自動ビルド
- タグ (`v*`) プッシュ時にリリースドラフト作成

## 📋 バージョニング

バージョン番号はビルド日時から自動生成されます:
- 形式: `1.0.YYMM.DDHH`
- 例: 2025年12月10日 14時 → `1.0.2512.1014`

## ⚠️ 注意事項

- 医療記録として使用する前に**必ず人による確認**を行ってください
- 音声認識の精度は環境やマイクの品質に依存します

## 📄 ライセンス

MIT License

使用しているライブラリのライセンスについては各プロジェクトを参照してください。

## 🐛 バグ報告・機能要望

[GitHub Issues](https://github.com/kenrouse/MediScribe.NET/issues) で報告してください。

---

MediScribe.NET © 2024-2025 kenrouse
