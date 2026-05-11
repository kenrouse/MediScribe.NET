# 設定リファレンス

MediScribe.NET の設定項目について詳しく説明します。

![設定ウィンドウ](images/settings-window.png)

## 📁 設定ファイルの場所

設定は以下のファイルに JSON 形式で保存されます:
```
%LOCALAPPDATA%\MediScribe.NET\settings.json
```

## ⚙️ 設定項目一覧

### 基本設定

| 設定項目 | 型 | デフォルト | 説明 |
|----------|-----|-----------|------|
| `LogAutoScrollEnabled` | bool | `true` | ログの自動スクロール |
| `HotkeyType` | string | `"Pause"` | 音声入力ホットキー |
| `SelectedModel` | string | `"ggml-small.bin"` | 使用するモデル |
| `PreferredRuntime` | string | `"auto"` | 優先ランタイム |

### ホットキー設定

`HotkeyType` で設定可能な値:

| 値 | キー | 説明 |
|----|------|------|
| `"Shift"` | Shift キー | 左右どちらでも可 |
| `"Pause"` | Pause/Break キー | デフォルト |
| `"ScrollLock"` | ScrollLock キー | 誤操作防止 |

### ランタイム設定

`PreferredRuntime` で設定可能な値:

| 値 | 優先順位 | 説明 |
|----|----------|------|
| `"auto"` | CUDA → Vulkan → OpenVINO → CPU | 自動選択（推奨） |
| `"cuda"` | CUDA → CPU | NVIDIA GPU 優先 |
| `"vulkan"` | Vulkan → CPU | Vulkan GPU 優先 |
| `"openvino"` | OpenVINO → CPU | Intel GPU/NPU 優先 |
| `"cpu"` | CPU のみ | GPU を使用しない |

> **注意**: GPU が検出されない環境では、設定に関わらず CPU モードで動作します。

### カスタムモデル設定

`CustomModels` 配列でカスタムモデルを定義できます:

```json
{
  "CustomModels": [
    {
      "FileName": "my-custom-model.bin",
      "DisplayName": "カスタムモデル",
      "Source": "file",
      "FilePath": "C:\\Models\\my-custom-model.bin"
    },
    {
      "FileName": "remote-model.bin",
      "DisplayName": "リモートモデル",
      "Source": "url",
      "Url": "https://example.com/model.bin"
    }
  ]
}
```

| フィールド | 説明 |
|------------|------|
| `FileName` | モデルの識別名（ファイル名形式） |
| `DisplayName` | UI に表示される名前 |
| `Source` | `"file"` または `"url"` |
| `FilePath` | ローカルファイルの絶対パス（Source が "file" の場合） |
| `Url` | ダウンロード URL（Source が "url" の場合） |

## 📝 設定ファイル例

```json
{
  "LogAutoScrollEnabled": true,
  "HotkeyType": "Pause",
  "SelectedModel": "ggml-small.bin",
  "PreferredRuntime": "auto",
  "CustomModels": []
}
```

## 🔄 設定のリセット

設定を初期状態に戻すには:

1. アプリケーションを終了
2. `%LOCALAPPDATA%\MediScribe.NET\settings.json` を削除
3. アプリケーションを再起動

## 💡 推奨設定

### 高速処理優先

```json
{
  "SelectedModel": "ggml-small-q5_1.bin",
  "PreferredRuntime": "auto"
}
```

### 高精度優先

```json
{
  "SelectedModel": "ggml-large-v3-turbo.bin",
  "PreferredRuntime": "cuda"
}
```

### 医療用途

```json
{
  "SelectedModel": "ggml-whisper-small-medical-ja-q8_0.bin",
  "PreferredRuntime": "auto"
}
```

### CPU のみ（仮想マシン）

```json
{
  "PreferredRuntime": "cpu"
}
```

---

次のステップ: [モデル一覧](models.md) で使用可能なモデルを確認
