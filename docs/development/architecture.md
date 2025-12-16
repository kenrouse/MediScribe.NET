# アーキテクチャ

MediScribe.NET のプロジェクト構成と技術的な概要を説明します。

## 🏗️ ソリューション構成

```
MediScribe.NET.slnx
├── MediScribe.NET/              # メインアプリケーション
├── MediScribe.NET.Installer/    # WiX MSI インストーラー
└── MediScribe.NET.Bundle/       # WiX バンドル（VC++ ランタイム付き）
```

## 📱 メインアプリケーション

### 技術スタック

| コンポーネント | 技術 |
|---------------|------|
| フレームワーク | .NET Framework 4.8 |
| UI | WPF (Windows Presentation Foundation) |
| 音声認識 | Whisper.net (Whisper.cpp のバインディング) |
| オーディオ | NAudio |
| 設定保存 | System.Text.Json |

### 主要クラス

```
MediScribe.NET/
├── App.xaml.cs                 # アプリケーションエントリーポイント
├── MainWindow.xaml.cs          # メインウィンドウ・コアロジック
├── SettingsWindow.xaml.cs      # 設定画面
├── StatusOverlayWindow.xaml.cs # ステータスオーバーレイ
├── InputDialog.xaml.cs         # 入力ダイアログ
└── AppSettings.cs              # 設定管理クラス
```

### MainWindow.xaml.cs の構造

```csharp
public partial class MainWindow : Window
{
    // ===== 音声録音 =====
    private WaveInEvent _waveIn;           // NAudio 録音
    private MemoryStream _audioBuffer;     // 音声バッファ
    
    // ===== Whisper 音声認識 =====
    private WhisperProcessor _whisperProcessor;  // 推論エンジン
    private bool _modelLoaded;                   // モデルロード状態
    
    // ===== ストリーミング処理 =====
    private MemoryStream _streamingAccumBuffer;  // 累積音声バッファ
    private bool _streamingProcessing;           // 処理中フラグ
    
    // ===== グローバルホットキー =====
    private IntPtr _keyboardHookHandle;          // キーボードフック
    private bool _hotkeyPressed;                 // ホットキー押下状態
    
    // ===== GPU 検出 =====
    private bool DetectPhysicalGpu();            // WMI による GPU 検出
}
```

## 🔊 音声処理フロー

```
┌─────────────────────────────────────────────────────────────────┐
│                         ユーザー操作                             │
│                     ホットキー押下/解放                          │
└───────────────────────────┬─────────────────────────────────────┘
                            │
                            ▼
┌─────────────────────────────────────────────────────────────────┐
│                      グローバルフック                            │
│              LowLevelKeyboardProc (WH_KEYBOARD_LL)              │
└───────────────────────────┬─────────────────────────────────────┘
                            │
              ┌─────────────┴─────────────┐
              │                           │
              ▼                           ▼
┌─────────────────────┐       ┌─────────────────────┐
│    録音開始         │       │    録音停止          │
│  StartRecording()   │       │ StopRecordingAnd    │
│                     │       │   Transcribe()      │
└─────────┬───────────┘       └─────────┬───────────┘
          │                             │
          ▼                             ▼
┌─────────────────────┐       ┌─────────────────────┐
│     NAudio          │       │   Whisper.net       │
│   WaveInEvent       │       │ WhisperProcessor    │
│   16kHz 16bit Mono  │       │   ProcessAsync()    │
└─────────┬───────────┘       └─────────┬───────────┘
          │                             │
          ▼                             ▼
┌─────────────────────┐       ┌─────────────────────┐
│   波形表示更新       │       │   認識結果出力       │
│   オーバーレイ表示   │       │  クリップボードコピー │
└─────────────────────┘       └─────────────────────┘
```

## ⚙️ 設定管理

### AppSettings クラス

```csharp
public class AppSettings
{
    // シングルトンパターン
    public static AppSettings Instance { get; }
    
    // 設定項目
    public bool LogAutoScrollEnabled { get; set; }
    public string HotkeyType { get; set; }
    public string SelectedModel { get; set; }
    public string PreferredRuntime { get; set; }
    public List<CustomModelInfo> CustomModels { get; set; }
    
    // 永続化
    public void Save();
    public static AppSettings Load();
}
```

### 設定ファイル

保存場所: `%LOCALAPPDATA%\MediScribe.NET\settings.json`

```json
{
  "LogAutoScrollEnabled": true,
  "HotkeyType": "Pause",
  "SelectedModel": "ggml-small.bin",
  "PreferredRuntime": "auto",
  "CustomModels": []
}
```

## 🖥️ GPU ランタイム選択

### 検出フロー

```
┌─────────────────────┐
│   アプリ起動        │
└─────────┬───────────┘
          │
          ▼
┌─────────────────────┐
│  DetectPhysicalGpu()│
│  WMI: Win32_Video   │
│     Controller      │
└─────────┬───────────┘
          │
    ┌─────┴─────┐
    │           │
    ▼           ▼
┌───────┐   ┌───────┐
│GPU あり│   │GPU なし│
└───┬───┘   └───┬───┘
    │           │
    ▼           ▼
┌───────────┐ ┌───────────┐
│設定に従う  │ │CPU 強制   │
│auto/cuda/ │ │           │
│vulkan/etc │ │           │
└───────────┘ └───────────┘
```

### 仮想環境の検出

以下のアダプタは仮想/基本アダプタとして除外:
- Microsoft Basic Display Adapter
- Microsoft Hyper-V Video
- VMware SVGA
- VirtualBox Graphics Adapter

## 📦 インストーラー

### WiX MSI (MediScribe.NET.Installer)

- 単体 MSI インストーラー
- .NET Framework 4.8 の検出
- アプリケーションファイルとランタイム DLL をインストール

### WiX Bundle (MediScribe.NET.Bundle)

- VC++ 2022 再頒布可能パッケージを含むバンドル
- 依存関係の自動インストール
- クリーンな環境向け

## 🔧 依存ライブラリ

### 音声認識

```
Whisper.net                      # 音声認識エンジン
├── Whisper.net.Runtime          # CPU ランタイム
├── Whisper.net.Runtime.Cuda     # NVIDIA CUDA
├── Whisper.net.Runtime.Vulkan   # Vulkan
└── Whisper.net.Runtime.OpenVino # Intel OpenVINO
```

### オーディオ処理

```
NAudio                           # オーディオ I/O
├── NAudio.Core
├── NAudio.Wasapi
├── NAudio.WinMM
└── NAudio.Asio
```

## 🔄 将来の拡張ポイント

### 予定されている機能

- 医療用語辞書のユーザー追加機能
- 多言語対応（英語、中国語など）
- 認識結果のストリーミング表示
- HL7/FHIR 形式での出力

### 拡張可能な設計

- `AppSettings.CustomModels` - カスタムモデルのプラグイン
- `IWhisperProcessor` - 将来の代替エンジン対応

---

次のステップ: [コントリビューション](contributing.md) で開発への参加方法を確認
