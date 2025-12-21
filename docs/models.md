# 音声認識モデル一覧

MediScribe.NET で使用可能な Whisper モデルの一覧です。

## 📊 モデル選択ガイド

```
速度重視 ←──────────────────────────────────────────→ 精度重視
   base     small      medium     large-v3-turbo    large-v3
   60MB     488MB      1.5GB        1.6GB            3.1GB
```

## 🎯 標準モデル

Whisper 公式モデル（多言語対応）

| モデル | ファイル名 | サイズ | 特徴 | 推奨用途 |
|--------|-----------|--------|------|----------|
| small | `ggml-small.bin` | 488 MB | バランス型 | **一般的な使用（推奨）** |
| small Q8 | `ggml-small-q8_0.bin` | 264 MB | 軽量版 | メモリ節約 |
| small Q5 | `ggml-small-q5_1.bin` | 190 MB | 最軽量 | 低スペック PC |
| medium | `ggml-medium.bin` | 1.5 GB | 高精度 | 精度重視 |
| medium Q8 | `ggml-medium-q8_0.bin` | 823 MB | 軽量版 | バランス |
| medium Q5 | `ggml-medium-q5_0.bin` | 539 MB | 最軽量 | メモリ節約 |
| large-v3 | `ggml-large-v3.bin` | 3.1 GB | 最高精度 | 最高品質が必要な場合 |
| large-v3 Q5 | `ggml-large-v3-q5_0.bin` | 1.1 GB | 軽量版 | 高精度・メモリ節約 |
| large-v3-turbo | `ggml-large-v3-turbo.bin` | 1.6 GB | 高速・高精度 | **GPU 環境で推奨** |
| large-v3-turbo Q8 | `ggml-large-v3-turbo-q8_0.bin` | 874 MB | 軽量版 | GPU 環境・メモリ節約 |
| large-v3-turbo Q5 | `ggml-large-v3-turbo-q5_0.bin` | 574 MB | 最軽量 | GPU 環境・最軽量 |

## 🇯🇵 日本語特化モデル

日本語認識に最適化されたモデル

### kotoba-whisper（日本語特化）

kotoba-tech による日本語特化 Whisper モデル

| モデル | ファイル名 | サイズ | 特徴 |
|--------|-----------|--------|------|
| kotoba-whisper-v2.2 | `kotoba-whisper-v2.2-ggml.bin` | 1.5 GB | 日本語最高精度 |
| kotoba-whisper-v2.2 Q8 | `kotoba-whisper-v2.2-ggml-q8_0.bin` | 818 MB | 日本語特化・バランス |
| kotoba-whisper-v2.2 Q5 | `kotoba-whisper-v2.2-ggml-q5_0.bin` | 538 MB | 日本語特化・軽量 |

## 🏥 医療特化モデル

[DMiME 医学用語辞書](https://github.com/kenrouse/DMiME)でファインチューニングした医療用語認識特化モデル

### kotoba-whisper-v2 + DMiME（推奨）

kotoba-whisper-v2.2 をベースに医療用語でファインチューニングした最新モデル

| モデル | ファイル名 | サイズ | 特徴 | 推奨用途 |
|--------|-----------|--------|------|----------|
| kotoba-whisper-v2 + DMiME | `ggml-kotoba-whisper-medical-ja.bin` | 1.4 GB | 最高精度 | 精度重視 |
| kotoba-whisper-v2 + DMiME Q8 | `ggml-kotoba-whisper-medical-ja-q8_0.bin` | 776 MB | バランス型 | **医療用途で推奨** |
| kotoba-whisper-v2 + DMiME Q5 | `ggml-kotoba-whisper-medical-ja-q5_0.bin` | 508 MB | 軽量版 | メモリ節約 |

### whisper + DMiME small/medium

従来の Whisper small/medium ベースの医療特化モデル

| モデル | ファイル名 | サイズ | 特徴 | 推奨用途 |
|--------|-----------|--------|------|----------|
| whisper + DMiME small | `ggml-whisper-small-medical-ja.bin` | 488 MB | 医療用語特化・最高精度 | 精度重視 |
| whisper + DMiME small Q8 | `ggml-whisper-small-medical-ja-q8_0.bin` | 264 MB | 医療用語特化 | バランス |
| whisper + DMiME small Q5 | `ggml-whisper-small-medical-ja-q5_0.bin` | 175 MB | 軽量版 | 低スペック環境 |
| whisper + DMiME medium | `ggml-whisper-medium-medical-ja.bin` | 1.5 GB | 高精度 | 最高精度が必要な場合 |
| whisper + DMiME medium Q8 | `ggml-whisper-medium-medical-ja-q8_0.bin` | 823 MB | バランス | 高精度・バランス |
| whisper + DMiME medium Q5 | `ggml-whisper-medium-medical-ja-q5_0.bin` | 539 MB | 軽量版 | バランス重視 |

### 対応医療用語の例

- 診断名: 肺炎、糖尿病、高血圧、心筋梗塞
- 薬品名: アスピリン、メトホルミン、オメプラゾール
- 検査名: CT、MRI、血液検査、尿検査
- 処置名: 内視鏡、カテーテル、手術

## 📥 モデルのダウンロード

### 自動ダウンロード

モデルを選択すると自動的にダウンロードされます。
保存場所: `%LOCALAPPDATA%\MediScribe.NET\Models\`

### 手動ダウンロード

モデルを手動でダウンロードする場合:

1. [Hugging Face - whisper.cpp](https://huggingface.co/ggerganov/whisper.cpp) からダウンロード
2. `%LOCALAPPDATA%\MediScribe.NET\Models\` に配置

## ➕ カスタムモデルの追加

独自の GGML 形式モデルを追加できます:

1. 「⚙ 設定」→「モデル管理」を開く
2. 「追加」をクリック
3. ローカルファイルまたは URL を指定
4. 表示名を設定

### 対応フォーマット

- GGML 形式 (`.bin`)
- Whisper.cpp 互換形式

## 💡 選択のヒント

### 環境別推奨

| 環境 | 推奨モデル |
|------|-----------|
| GPU あり（NVIDIA） | large-v3-turbo または large-v3-turbo Q8 |
| GPU なし / CPU のみ | small Q8 または small Q5 |
| メモリ 8GB 以下 | small Q5 |
| 医療用途 | kotoba-whisper-v2 + DMiME Q8 |
| 日本語のみ使用 | kotoba-whisper-v2.2 Q5 または Q8 |

### 速度と精度のトレードオフ

| 優先 | 推奨 |
|------|------|
| 速度重視（リアルタイム性） | small Q5, small Q8 |
| バランス | small, medium Q8 |
| 精度重視 | large-v3-turbo, large-v3 |

---

次のステップ: [トラブルシューティング](troubleshooting.md) で問題解決方法を確認
