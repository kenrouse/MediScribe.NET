# 音声認識モデル一覧

MediScribe.NET で使用可能な Vosk モデルの一覧です。

## 📊 モデル選択ガイド

```
速度重視 ←────────────────────→ 精度重視
   Small (48MB)         Large (1GB)
```

## 🇯🇵 標準 Vosk 日本語モデル

[Vosk](https://alphacephei.com/vosk/) 公式の日本語モデル（Apache 2.0 ライセンス）

| モデル | フォルダ名 | サイズ | 特徴 | 推奨用途 |
|--------|-----------|--------|------|----------|
| Vosk 日本語 Small | `vosk-model-small-ja-0.22` | 48 MB | 軽量・高速 | **一般的な使用（推奨）** |
| Vosk 日本語 Large | `vosk-model-ja-0.22` | 1 GB | 高精度 | 精度重視 |

## 🏥 医療用ファインチューニングモデル

医療分野の語彙でファインチューニングした Vosk 日本語モデル（GPL-2.0 ライセンス）

| モデル | フォルダ名 | サイズ | 特徴 | 推奨用途 |
|--------|-----------|--------|------|----------|
| Vosk 日本語 Medical | `vosk-model-ja-medical` | 1.7 GB | 医療用語に特化 | 医療用途 |

ソース: [kenrouse/vosk-model-ja-medical](https://huggingface.co/kenrouse/vosk-model-ja-medical)

## ➕ カスタムモデルの追加

独自の Vosk モデル（Kaldi 形式）を追加できます。
医療用語に対応したカスタムモデルの作成方法については [Vosk LM adaptation](https://alphacephei.com/vosk/lm) を参照してください。

### フォルダから追加

1. 「⚙ 設定」→「モデル管理」を開く
2. 「ファイルから追加...」をクリック
3. Vosk モデルフォルダを選択
4. 表示名を設定

### URL から追加

1. 「⚙ 設定」→「モデル管理」を開く
2. 「URLから追加...」をクリック
3. モデル ZIP のダウンロード URL を入力
4. フォルダ名と表示名を設定

### Vosk モデルのフォルダ構成

Vosk モデルは以下のフォルダ構成である必要があります:

```
vosk-model-xxx/
├── am/          (音響モデル)
├── conf/        (設定ファイル)
├── graph/       (デコードグラフ)
├── ivector/     (iVector 抽出器、オプション)
└── rescore/     (リスコアリングモデル、オプション)
```

## 📥 モデルのダウンロード

### 自動ダウンロード

モデルを選択すると自動的に ZIP をダウンロードして展開されます。
保存場所: `%LOCALAPPDATA%\MediScribe.NET\Models\`

### 手動ダウンロード

1. [Vosk Models](https://alphacephei.com/vosk/models) からダウンロード
2. ZIP を展開して `%LOCALAPPDATA%\MediScribe.NET\Models\` に配置

## 💡 選択のヒント

| 環境 | 推奨モデル |
|------|-----------|
| CPU のみ（一般 PC） | Vosk 日本語 Small |
| 高精度が必要な場合 | Vosk 日本語 Large |
| 医療用途 | Vosk 日本語 Medical |

---

次のステップ: [トラブルシューティング](troubleshooting.md) で問題解決方法を確認
