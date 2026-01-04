# Changelog

このファイルはプロジェクトの変更履歴を記録しています。

形式は [Keep a Changelog](https://keepachangelog.com/ja/1.1.0/) に基づいています。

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
