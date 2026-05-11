# Changelog

このファイルはプロジェクトの変更履歴を記録しています。

形式は [Keep a Changelog](https://keepachangelog.com/ja/1.1.0/) に基づいています。

## [1.2.1] - 2026-05-11

### 追加

- **sherpa-onnx に NeMo CTC モデル対応**
  - `SherpaOnnxSpeechRecognizer` を Transducer / NeMo CTC の自動判別に対応
  - 標準モデルに NVIDIA Parakeet TDT-CTC ja (`sherpa-onnx-nemo-parakeet-tdt_ctc-0.6b-ja-35000-int8`, ReazonSpeech v2 35k 時間学習, 約 625MB) を追加

### 修正

- **Vosk エンジンでも疑似ストリーミング表示を強化**
  - 無音区間で部分文字列が消えていた挙動を修正し、sherpa-onnx / Whisper と同じく直前 partial を保持
  - 確定セグメント生成時に確定テキストを直前 partial として保持し、次の発話まで overlay 表示が途切れないようにした

## [1.2.0] - 2026-05-11

### 追加

- **マルチエンジン対応**
  - `ISpeechRecognizer` 抽象化レイヤを導入し、Vosk / sherpa-onnx / Whisper をモデルごとに選択可能に
  - **sherpa-onnx エンジン**: Next-gen Kaldi (k2) ベース。標準モデルとして `ReazonSpeech-k2-v2` (Zipformer Transducer, 約600MB) を追加
  - **Whisper エンジン**: Whisper.net 経由で性能比較用に再導入。`ggml-small` / `ggml-medium` / `ggml-large-v3` / `Kotoba-Whisper v2.0` を標準モデル登録
  - エンジンに応じてダウンロード形式 (.zip / .tar.bz2 / .bin) を自動判定して取得・展開
  - sherpa-onnx / Whisper 用に Silero VAD (`silero_vad.onnx`) を初回利用時に自動ダウンロード

- **疑似ストリーミング表示**
  - VAD で発話セグメントを検出しつつ、発話中の累積波形を 600〜800ms 間隔で再 decode して partial 表示
  - 確定セグメント生成後も次の partial が出るまで直前テキストを保持し、オーバーレイ上の未確定文字列が途切れないように改善

### 技術的変更

- `MediScribe.NET/Recognizers/` 配下に `ISpeechRecognizer` / `VoskSpeechRecognizer` / `SherpaOnnxSpeechRecognizer` / `WhisperSpeechRecognizer` を新設
- `AppSettings` の `StandardModels` を `(DisplayName, FileName, Url, Engine)` に拡張し `ResolveEngine` を追加
- `MainWindow.xaml.cs` の音声認識処理を抽象化レイヤ経由に置換
- `org.k2fsa.sherpa.onnx` 1.13.0 / `org.k2fsa.sherpa.onnx.runtime.win-x64` / `SharpCompress` 0.48.0 / `Whisper.net` 1.9.0 を依存追加
- インストーラー (WiX) に sherpa-onnx / Whisper.net のマネージド / ネイティブ DLL を同梱

## [1.1.2] - 2026-01-04

### 修正

- **音声入力ボタンのマウス操作改善**
  - ステータスオーバーレイ表示時にマウスキャプチャが失われる問題を修正
  - `GetAsyncKeyState` API を使用してマウスボタンの状態を監視
  - ボタン押下中にオーバーレイが表示されても正しく動作

- **ランタイムロード失敗時のフォールバック改善**
  - `WhisperFactory.FromPath()` 呼び出し時にランタイムロードが失敗した場合、自動的に次のランタイムを試行
  - 全てのランタイムで失敗した場合は CPU にフォールバック
  - フォールバック過程をログに記録

- **Intel HD Graphics の検出対応**
  - Intel GPU の検出対象に HD Graphics を追加（Iris, Arc, UHD に加えて）

### 技術的変更

- `StatusOverlayWindow` に `IsHitTestVisible="False"` を追加してマウスイベントを透過
- マウスボタン監視用の `DispatcherTimer` を追加（50ms 間隔で左ボタン状態をチェック）
- `LostMouseCapture` イベントハンドラを追加（DEBUG ログのみ）
- ランタイムロード処理を順次試行方式に変更

## [1.1.1] - 2025-12-21

### 修正

- **GPU ランタイム未インストール環境でのクラッシュを修正**
  - Vulkan Runtime や OpenVINO Toolkit がインストールされていない環境で、初回起動時にアプリがクラッシュする問題を修正
  - ランタイムの依存関係を事前チェックし、利用不可の場合は自動的に CPU モードにフォールバック
  - GPU は検出されるが対応ランタイムがない場合、ステータスバーとログに情報を表示

### 技術的変更

- `IsRuntimeAvailable()` メソッドを追加: 各ランタイム (CUDA/Vulkan/OpenVINO) の依存 DLL の存在をチェック
- `FilterAvailableRuntimes()` メソッドを追加: 利用不可のランタイムをリストから除外
- CPU フォールバック時のユーザー通知機能を追加

## [1.1.0] - 2025-12-20

### 追加

- カスタムモデルのサポート（ファイル/URL 指定）
- 設定画面の改善
- ランタイム設定（CUDA/Vulkan/OpenVINO/CPU/Auto）

### 変更

- GPU 検出ロジックの改善（NVIDIA/AMD/Intel を個別に検出）
- ランタイム選択の自動化（GPU 種別に応じた最適なランタイムを選択）

## [1.0.0] - 2025-12-15

### 追加

- 初回リリース
- Whisper.net ベースの音声認識
- ホットキー（Pause/Shift/ScrollLock）による録音制御
- 自動クリップボードコピー＆貼り付け
- 医療用語辞書（DMiME）対応
- WiX v6 ベースのインストーラー
