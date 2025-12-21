# クイックスタートガイド

MediScribe.NET を使い始めるための簡単なガイドです。

## 📥 インストール

### 方法1: バンドルインストーラー（推奨）

1. [Releases ページ](https://github.com/kenrouse/MediScribe.NET/releases)から `MediScribe.NET.Setup.exe` をダウンロード
2. ダウンロードしたファイルを実行
3. 画面の指示に従ってインストール

> **ポイント**: バンドルインストーラーには VC++ ランタイムが含まれているため、クリーンな環境でも動作します。

### 方法2: MSI インストーラー

VC++ 2022 再頒布可能パッケージが既にインストールされている場合:

1. `MediScribeNETSetup.msi` をダウンロード
2. ダブルクリックしてインストール

## 🚀 初回起動

1. スタートメニューから「MediScribe.NET」を起動
2. 初回起動時、音声認識モデル（約 500MB）が自動ダウンロードされます
3. 「ロード済」と表示されたら準備完了です

![初回起動画面](images/initial-window.png)

## 🎤 基本操作

### 音声入力の方法

1. **ホットキーを押しながら話す**
   - デフォルト: `Pause/Break` キー
   - キーを押している間、音声が録音されます

   ![録音中オーバーレイ](images/overlay-recording.png)

2. **キーを離す**
   - 音声認識が開始されます
   - 画面にオーバーレイが表示されます

   ![推論中オーバーレイ](images/overlay-processing.png)

3. **結果の確認**
   - 認識されたテキストが表示されます
   - 自動的にクリップボードにコピーされます

   ![認識結果表示](images/result-display.png)

4. **貼り付け**
   - 任意のアプリケーションで `Ctrl+V` で貼り付け

## ⚙️ 基本設定

「⚙ 設定」ボタンから変更できます:

| 設定 | 説明 | 推奨 |
|------|------|------|
| ホットキー | 音声入力のトリガーキー | Pause（他アプリと干渉しにくい） |
| モデル | 認識精度と速度のトレードオフ | small（バランス型） |
| ランタイム | CPU/GPU 選択 | auto（自動選択） |

## 📊 推奨モデル選択

| 用途 | 推奨モデル |
|------|-----------|
| 初めて使う方 | small |
| 高速処理が必要 | base または small Q5 |
| 高精度が必要 | medium または large-v3-turbo |
| 医療用語重視 | DMiME small Q8 |
| 日本語特化 | kotoba-whisper-v2.2 |

## ❓ 困ったときは

- [トラブルシューティング](troubleshooting.md) - よくある問題と解決方法
- [FAQ](faq.md) - よくある質問
- [GitHub Issues](https://github.com/kenrouse/MediScribe.NET/issues) - バグ報告・要望

---

次のステップ: [使い方ガイド](usage.md) で詳細な操作方法を確認
