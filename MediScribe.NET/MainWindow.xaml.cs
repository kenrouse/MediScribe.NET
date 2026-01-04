using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Input;
using NAudio.Wave;
using Whisper.net;
using Whisper.net.Ggml;
using Whisper.net.LibraryLoader;
using System.Net.Http;
using System.Security.Cryptography;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Threading;
using System.Windows.Controls;
using System.Diagnostics;
using System.Collections.Concurrent;
using System.Runtime.InteropServices;
using System.Windows.Forms; // 追加: System.Windows.Forms 名前空間
using System.Management; // 追加: GPU 検出用

namespace MediScribe.NET
{
    public partial class MainWindow : Window
    {
        // 既存メソッドより前に AppendLog/共通ユーティリティを定義して参照エラー解消
        private bool _logAutoScrollEnabled = true; // 重複がある場合は上の宣言と一致 (既存宣言があればこちら削除する形で一つに統合する必要あり)
        
        // ログファイルパス
        private static readonly string _debugLogPath = System.IO.Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "MediScribe.NET",
            "debug_log.txt");
        private static readonly object _logFileLock = new object();
        
        static MainWindow()
        {
#if DEBUG
            // ログファイルのディレクトリを作成
            try
            {
                var logDir = System.IO.Path.GetDirectoryName(_debugLogPath);
                if (!Directory.Exists(logDir))
                {
                    Directory.CreateDirectory(logDir);
                }
                // 起動時にログファイルをクリア (新しいセッション)
                File.WriteAllText(_debugLogPath, $"=== MediScribe.NET Debug Log ===\r\n開始: {DateTime.Now:yyyy-MM-dd HH:mm:ss}\r\n\r\n");
            }
            catch { }
#endif
        }
        
        private void WriteToLogFile(string message)
        {
#if DEBUG
            try
            {
                lock (_logFileLock)
                {
                    File.AppendAllText(_debugLogPath, DateTime.Now.ToString("HH:mm:ss.fff") + " " + message + "\r\n");
                }
            }
            catch { }
#endif
        }
        
        private void AppendLog(string message)
        {
            if (message == null) message = string.Empty;
            
            // ファイルにも出力
            WriteToLogFile(message);
            
            if (LogText == null) return;
            Dispatcher.Invoke(() =>
            {
                bool shouldScroll = _logAutoScrollEnabled;
#if DEBUG
                // デバッグビルドではミリ秒単位で表示
                LogText.AppendText(DateTime.Now.ToString("HH:mm:ss.fff") + " " + message + Environment.NewLine);
#else
                LogText.AppendText(DateTime.Now.ToString("HH:mm:ss") + " " + message + Environment.NewLine);
#endif
                if (shouldScroll)
                {
                    LogText.CaretIndex = LogText.Text.Length;
                    LogText.ScrollToEnd();
                }
            });
        }
        private int CommonPrefixLength(string a, string b)
        {
            if (a == null || b == null) return 0;
            int len = Math.Min(a.Length, b.Length);
            for (int i = 0; i < len; i++) if (a[i] != b[i]) return i;
            return len;
        }
        private float[] ConvertPcm16ToFloat(byte[] pcm)
        {
            int samples = pcm.Length / 2;
            float[] result = new float[samples];
            for (int i = 0; i < samples; i++)
            {
                short val = BitConverter.ToInt16(pcm, i * 2);
                result[i] = val / 32768f;
            }
            return result;
        }
        private string DetectWhisperAcceleration()
        {
            try
            {
                var proc = Process.GetCurrentProcess();
                string detected = "CPU";
                foreach (ProcessModule m in proc.Modules)
                {
                    string n = m.ModuleName.ToLowerInvariant();
                    if (n.Contains("whisper-cuda") || n.Contains("cublas") || n.Contains("cudart") || n.Contains("cuda")) return "CUDA";
                    if (n.Contains("vulkan") && detected == "CPU") detected = "Vulkan";
                    if (n.Contains("coreml") && detected == "CPU") detected = "CoreML";
                    if (n.Contains("openvino") && detected == "CPU") detected = "OpenVINO";
                    if ((n.Contains("dml") || n.Contains("directml")) && detected == "CPU") detected = "DirectML";
                }
                return detected;
            }
            catch (Exception ex)
            {
                AppendLog("DetectWhisperAcceleration例外: " + ex.Message);
                return "CPU";
            }
        }
        
        /// <summary>
        /// WMI を使用して物理 GPU の存在を検出
        /// 仮想マシンや GPU 未搭載環境では false を返す
        /// </summary>
        private bool DetectPhysicalGpu()
        {
            App.LogMessage("GPU 検出開始...");
            try
            {
                bool hasNvidiaGpu = false;
                bool hasAmdGpu = false;
                bool hasIntelGpu = false;
                bool hasOtherPhysicalGpu = false;
                
                using (var searcher = new ManagementObjectSearcher("SELECT * FROM Win32_VideoController"))
                {
                    foreach (ManagementObject obj in searcher.Get())
                    {
                        string name = obj["Name"]?.ToString() ?? "";
                        string adapterCompatibility = obj["AdapterCompatibility"]?.ToString() ?? "";
                        uint? adapterRam = obj["AdapterRAM"] as uint?;
                        
                        var gpuInfo = $"GPU 検出: {name} (互換性: {adapterCompatibility}, VRAM: {adapterRam})";
                        AppendLog(gpuInfo);
                        App.LogMessage(gpuInfo);
                        
                        // 仮想ディスプレイアダプタを除外
                        string nameLower = name.ToLowerInvariant();
                        if (nameLower.Contains("microsoft basic display") ||
                            nameLower.Contains("microsoft hyper-v") ||
                            nameLower.Contains("vmware") ||
                            nameLower.Contains("virtualbox") ||
                            nameLower.Contains("parallels") ||
                            nameLower.Contains("remote desktop") ||
                            nameLower.Contains("rdp") ||
                            nameLower.Contains("aspeed") ||  // サーバー用基本アダプタ
                            nameLower.Contains("matrox"))    // サーバー用基本アダプタ
                        {
                            AppendLog($"  → 仮想/基本アダプタのためスキップ");
                            App.LogMessage($"  → 仮想/基本アダプタのためスキップ: {name}");
                            continue;
                        }
                        
                        // NVIDIA GPU を検出（CUDA 対応）
                        if (nameLower.Contains("nvidia") ||
                            nameLower.Contains("geforce") ||
                            nameLower.Contains("quadro") ||
                            nameLower.Contains("tesla"))
                        {
                            hasNvidiaGpu = true;
                            AppendLog($"  → NVIDIA GPU として認識");
                            App.LogMessage($"  → NVIDIA GPU として認識: {name}");
                            continue;
                        }
                        
                        // AMD GPU を検出
                        if (nameLower.Contains("amd") || nameLower.Contains("radeon"))
                        {
                            hasAmdGpu = true;
                            AppendLog($"  → AMD GPU として認識");
                            App.LogMessage($"  → AMD GPU として認識: {name}");
                            continue;
                        }
                        
                        // Intel GPU を検出（Iris, Arc, UHD, HD Graphics を対象）
                        if (nameLower.Contains("intel") && 
                            (nameLower.Contains("iris") || 
                             nameLower.Contains("arc") || 
                             nameLower.Contains("uhd") ||
                             (nameLower.Contains("hd") && nameLower.Contains("graphics"))))
                        {
                            hasIntelGpu = true;
                            AppendLog($"  → Intel GPU として認識");
                            App.LogMessage($"  → Intel GPU として認識: {name}");
                            continue;
                        }
                        
                        // VRAM が 512MB 以上ある場合も物理 GPU の可能性が高い
                        if (adapterRam.HasValue && adapterRam.Value >= 512 * 1024 * 1024)
                        {
                            hasOtherPhysicalGpu = true;
                            AppendLog($"  → VRAM サイズから物理 GPU として認識");
                            App.LogMessage($"  → VRAM サイズ ({adapterRam.Value / 1024 / 1024}MB) から物理 GPU として認識");
                        }
                    }
                }
                
                // 検出結果を保存
                _hasNvidiaGpu = hasNvidiaGpu;
                _hasAmdGpu = hasAmdGpu;
                _hasIntelGpu = hasIntelGpu;
                
                bool hasPhysicalGpu = hasNvidiaGpu || hasAmdGpu || hasIntelGpu || hasOtherPhysicalGpu;
                
                if (hasPhysicalGpu)
                {
                    var summary = $"GPU 検出結果: NVIDIA={hasNvidiaGpu}, AMD={hasAmdGpu}, Intel={hasIntelGpu}";
                    AppendLog(summary);
                    App.LogMessage(summary);
                }
                else
                {
                    AppendLog("物理 GPU が見つかりませんでした");
                    App.LogMessage("物理 GPU が見つかりませんでした → CPU ランタイムを使用");
                }
                
                return hasPhysicalGpu;
            }
            catch (Exception ex)
            {
                AppendLog("GPU 検出例外: " + ex.Message);
                App.LogMessage($"GPU 検出例外: {ex.GetType().Name} - {ex.Message}");
                // エラー時は安全のため CPU を使用
                return false;
            }
        }
        
        // GPU 検出結果を保持するフィールド
        private bool _hasNvidiaGpu = false;
        private bool _hasAmdGpu = false;
        private bool _hasIntelGpu = false;
        
        /// <summary>
        /// 指定されたランタイムの依存関係がシステムにインストールされているかチェック
        /// </summary>
        private bool IsRuntimeAvailable(RuntimeLibrary runtime)
        {
            try
            {
                switch (runtime)
                {
                    case RuntimeLibrary.Cuda:
                        // CUDA: nvcuda.dll が system32 に存在するかチェック
                        string cudaPath = System.IO.Path.Combine(
                            Environment.GetFolderPath(Environment.SpecialFolder.System),
                            "nvcuda.dll");
                        bool cudaAvailable = File.Exists(cudaPath);
                        AppendLog($"CUDA ランタイムチェック: {(cudaAvailable ? "利用可能" : "利用不可 (nvcuda.dll が見つかりません)")}");
                        return cudaAvailable;
                        
                    case RuntimeLibrary.Vulkan:
                        // Vulkan: vulkan-1.dll が system32 に存在するかチェック
                        string vulkanPath = System.IO.Path.Combine(
                            Environment.GetFolderPath(Environment.SpecialFolder.System),
                            "vulkan-1.dll");
                        bool vulkanAvailable = File.Exists(vulkanPath);
                        AppendLog($"Vulkan ランタイムチェック: {(vulkanAvailable ? "利用可能" : "利用不可 (vulkan-1.dll が見つかりません)")}");
                        return vulkanAvailable;
                        
                    case RuntimeLibrary.OpenVino:
                        // OpenVINO: 環境変数 INTEL_OPENVINO_DIR または openvino.dll の存在チェック
                        string openVinoDir = Environment.GetEnvironmentVariable("INTEL_OPENVINO_DIR");
                        bool openVinoEnvSet = !string.IsNullOrEmpty(openVinoDir) && Directory.Exists(openVinoDir);
                        
                        // または、PATH 内に openvino の dll があるかチェック
                        bool openVinoInPath = false;
                        string pathEnv = Environment.GetEnvironmentVariable("PATH") ?? "";
                        foreach (var dir in pathEnv.Split(';'))
                        {
                            if (!string.IsNullOrEmpty(dir))
                            {
                                try
                                {
                                    string openVinoRuntime = System.IO.Path.Combine(dir, "openvino.dll");
                                    if (File.Exists(openVinoRuntime))
                                    {
                                        openVinoInPath = true;
                                        break;
                                    }
                                }
                                catch { }
                            }
                        }
                        
                        bool openVinoAvailable = openVinoEnvSet || openVinoInPath;
                        AppendLog($"OpenVINO ランタイムチェック: {(openVinoAvailable ? "利用可能" : "利用不可 (OpenVINO Toolkit が見つかりません)")}");
                        return openVinoAvailable;
                        
                    case RuntimeLibrary.Cpu:
                        // CPU は常に利用可能
                        return true;
                        
                    default:
                        AppendLog($"未知のランタイム: {runtime}");
                        return false;
                }
            }
            catch (Exception ex)
            {
                AppendLog($"ランタイムチェック例外 ({runtime}): {ex.Message}");
                return false;
            }
        }
        
        /// <summary>
        /// ランタイムリストから利用不可のランタイムを除外する
        /// </summary>
        private List<RuntimeLibrary> FilterAvailableRuntimes(List<RuntimeLibrary> runtimes)
        {
            var available = new List<RuntimeLibrary>();
            bool removedAny = false;
            
            foreach (var runtime in runtimes)
            {
                if (IsRuntimeAvailable(runtime))
                {
                    available.Add(runtime);
                }
                else
                {
                    removedAny = true;
                    App.LogMessage($"ランタイム除外: {runtime} (依存関係なし)");
                }
            }
            
            // 全て利用不可の場合は CPU をフォールバックとして追加
            if (available.Count == 0)
            {
                AppendLog("利用可能なランタイムがありません。CPU ランタイムにフォールバックします。");
                App.LogMessage("利用可能なランタイムがありません。CPU ランタイムにフォールバックします。");
                available.Add(RuntimeLibrary.Cpu);
            }
            else if (removedAny)
            {
                // 一部が除外された場合、CPU が含まれていなければ追加
                if (!available.Contains(RuntimeLibrary.Cpu))
                {
                    available.Add(RuntimeLibrary.Cpu);
                    AppendLog("フォールバック用に CPU ランタイムを追加");
                }
            }
            
            AppendLog($"フィルタ後のランタイム順序: {string.Join(", ", available)}");
            return available;
        }
        
        private void ShowBusy(string msg, string detail = null)
        {
            Dispatcher.Invoke(() =>
            {
                if (ProgressOverlay != null)
                {
                    OverlayMessage.Text = msg ?? "処理中...";
                    OverlayDetail.Text = detail ?? string.Empty;
                    OverlayProgress.IsIndeterminate = true;
                    ProgressOverlay.Visibility = Visibility.Visible;
                }
            });
        }
        private void UpdateBusyDetail(string detail, int? percent = null)
        {
            Dispatcher.Invoke(() =>
            {
                if (ProgressOverlay != null && ProgressOverlay.Visibility == Visibility.Visible)
                {
                    OverlayDetail.Text = detail ?? string.Empty;
                    if (percent.HasValue)
                    {
                        OverlayProgress.IsIndeterminate = false;
                        OverlayProgress.Value = Math.Max(0, Math.Min(100, percent.Value));
                    }
                    else
                    {
                        OverlayProgress.IsIndeterminate = true;
                    }
                }
            });
        }
        private void HideBusy()
        {
            Dispatcher.Invoke(() =>
            {
                if (ProgressOverlay != null)
                {
                    ProgressOverlay.Visibility = Visibility.Collapsed;
                }
            });
        }

        private WaveInEvent _waveIn;
        private MemoryStream _audioBuffer;
        private bool _isRecording;
        private object _lock = new object();
        private DateTime _recordingStartUtc;

        private const int WaveformSamples = 512;
        private float[] _waveformData = new float[WaveformSamples];
        private int _waveformIndex;
        private DispatcherTimer _waveformRenderTimer;
        private SolidColorBrush _normalBackground;
        private SolidColorBrush _recordingBackground = new SolidColorBrush(Color.FromRgb(255, 240, 220));
        private SolidColorBrush _transcribingBackground = new SolidColorBrush(Color.FromRgb(225, 240, 255));
        private SolidColorBrush _loadingBackground = new SolidColorBrush(Color.FromRgb(230,230,230)); // 追加: ロード中グレー
        private SolidColorBrush _idleBackground = new SolidColorBrush(Color.FromRgb(235,235,235)); // Shift未押下時のグレー背景

        private WhisperProcessor _whisperProcessor;
        private bool _modelLoaded;
        private bool _shownCpuFallbackMessage; // CPU フォールバック通知済みフラグ
        private string _currentModelFileName;
        private string _currentModelUrl;
        private string _modelPath;
        private bool _isCustomLocalModel; // カスタムモデル（ファイルソース）フラグ
        private static readonly HttpClient _httpClient = new HttpClient();
        private readonly SemaphoreSlim _modelLock = new SemaphoreSlim(1, 1);
        private Task _currentDownloadTask;
        private string _lastDownloadedFile;
        private long? _expectedRemoteSize;
        private readonly string _expectedSha256 = "";

        // 追加: カスタム (日本語特化) モデル URL マップ
        private static readonly Dictionary<string, string> CustomModelUrlMap = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            { "ggml-kotoba-whisper-v2.0.bin", "https://huggingface.co/kotoba-tech/kotoba-whisper-v2.0-ggml/resolve/main/ggml-kotoba-whisper-v2.0.bin" }
        };


        // === 追加: ストリーミング用構造 ===
        private class AudioChunkTiming
        {
            public int Index;
            public byte[] RawBytes;
            public DateTime CapturedUtc;
            public DateTime EnqueuedUtc;
            public DateTime ProcessingStartUtc;
            public DateTime ProcessingEndUtc;
            public List<SegmentTiming> Segments = new List<SegmentTiming>();
            public long Samples => RawBytes?.Length / 2 ?? 0;
        }
        private class SegmentTiming
        {
            public DateTime EmitUtc;
            public string Text;
        }
        private BlockingCollection<AudioChunkTiming> _chunkQueue;
        private CancellationTokenSource _streamingCts;
        private Task _consumerTask;
        private int _chunkCounter;
        private List<AudioChunkTiming> _completedChunks = new List<AudioChunkTiming>();
        private bool _streamingActive; // フラグ
        private const int ChunkTargetMilliseconds = 1000; // 目安 1 秒
        private int _bytesPerSecond = 16000 * 2; // 16kHz * 16bit mono
        private MemoryStream _currentChunkBuffer = new MemoryStream();
        private Stopwatch _recordingSw = new Stopwatch();

        // 改善版ストリーミング用フィールド
        private bool _useImprovedStreaming = true; // 切替フラグ
        private MemoryStream _streamingAccumBuffer; // 累積音声
        private string _lastStreamingText = ""; // 直近全体推論テキスト
        private bool _streamingProcessing; // 推論中排他
        private const int OverlapMilliseconds = 1000; // 前後文脈保持用オーバーラップ
        private const double SilenceThreshold = 0.010; // RMS 閾値(簡易)
        private const int SilenceTriggerMs = 800; // この無音継続で中間推論
        private const int FinalSilenceTriggerMs = 3000; // 追加: 最終推論用無音継続閾値
        private Stopwatch _silenceSw = new Stopwatch();
        private bool _inSilence;

        // 追加: グローバル低レベルキーボードフック関連
        private IntPtr _keyboardHookHandle = IntPtr.Zero;
        private NativeMethods.LowLevelKeyboardProc _keyboardProcDelegate; // GC 防止
        // private int _shiftDownCount; // 同時押し/リピート管理 (旧)
        private bool _shiftPressed; // リピート無視して物理押下状態のみ管理
        private int _sessionOriginalLength; // セッション開始時の認識結果長

        private int _lastAutoSentLength; // 直近自動送信済みの認識結果テキスト長
        private bool _autoSendEnabled = true; // Shift 解除時自動送信フラグ
        private string _modelStorageRoot; // 追加: ユーザープロファイルモデル保存先
        private bool _noAudioInputDevices; // 追加: マイク非検出フラグ
        private bool _pendingFinalInference; // 最終推論予約フラグ追加
        private bool IsInferenceRunning => _streamingProcessing || _pendingFinalInference; // 推論進行中または最終推論待ち

        // 追加: ホットキー設定
        private enum HotkeyType { Shift, Pause, ScrollLock }
        private HotkeyType _selectedHotkey = HotkeyType.Pause;
        private bool _hotkeyPressed; // 汎用ホットキー押下状態

        // 追加: ステータスオーバーレイウィンドウ
        private StatusOverlayWindow _statusOverlay;
        
        // 追加: 設定ロード中のイベント抑制フラグ (初期化完了までtrue)
        private bool _isLoadingSettings = true;


        public MainWindow()
        {
            InitializeComponent();
            
            // タイトルバーにバージョン番号を表示
            var version = System.Reflection.Assembly.GetExecutingAssembly().GetName().Version;
            Title = $"MediScribe.NET v{version.Major}.{version.Minor}.{version.Build}.{version.Revision}";
            
            // 初期状態: ボタン無効、背景グレー
            RootGrid.Background = _loadingBackground;
            if (音声入力ボタン != null) 音声入力ボタン.IsEnabled = false;
            
            // モデル保存ディレクトリ設定（LoadAndApplySettingsより先に実行）
            try
            {
                _modelStorageRoot = System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "MediScribe.NET", "Models");
                Directory.CreateDirectory(_modelStorageRoot);
                AppendLog("モデル保存ルート: " + _modelStorageRoot);
            }
            catch (Exception exDir)
            {
                AppendLog("モデル保存ディレクトリ作成失敗: " + exDir.Message);
                _modelStorageRoot = AppDomain.CurrentDomain.BaseDirectory;
            }
            
            InitializeAudio();
            InitializeWaveform();
            _normalBackground = new SolidColorBrush(Colors.White);

            // グローバルキーボードフック設定
            SetupGlobalKeyboardHook();
            
            // 設定を読み込んで適用（モデルロードがトリガーされる）
            LoadAndApplySettings();
        }
        
        /// <summary>
        /// 設定を読み込んでUIに適用
        /// </summary>
        private void LoadAndApplySettings()
        {
            _isLoadingSettings = true;
            try
            {
                var settings = AppSettings.Instance;
            
                // ログ自動スクロール
                _logAutoScrollEnabled = settings.LogAutoScrollEnabled;
            
                // ホットキー
                switch (settings.HotkeyType)
                {
                    case "Shift":
                        _selectedHotkey = HotkeyType.Shift;
                        break;
                    case "ScrollLock":
                        _selectedHotkey = HotkeyType.ScrollLock;
                        break;
                    default:
                        _selectedHotkey = HotkeyType.Pause;
                        break;
                }
            
                // モデルリストを動的に生成
                PopulateModelComboBox();
            
                // モデル選択を復元
                if (ModelSelectCombo != null)
                {
                    bool found = false;
                    if (!string.IsNullOrEmpty(settings.SelectedModel))
                    {
                        foreach (var obj in ModelSelectCombo.Items)
                        {
                            // Separator はスキップ
                            if (obj is ComboBoxItem item && item.Tag?.ToString() == settings.SelectedModel)
                            {
                                ModelSelectCombo.SelectedItem = item;
                                found = true;
                                break;
                            }
                        }
                    }
                    
                    // 設定がない、または見つからない場合はデフォルト (最初のアイテム) を選択
                    if (!found && ModelSelectCombo.Items.Count > 0)
                    {
                        ModelSelectCombo.SelectedIndex = 0;
                    }
                }
            
                AppendLog($"設定読み込み: ログ自動スクロール={_logAutoScrollEnabled}, ホットキー={_selectedHotkey}, モデル={settings.SelectedModel}");
            }
            finally
            {
                _isLoadingSettings = false;
            }
        }
        
        /// <summary>
        /// モデルコンボボックスを動的に生成
        /// </summary>
        private void PopulateModelComboBox()
        {
            if (ModelSelectCombo == null) return;
            
            ModelSelectCombo.Items.Clear();
            
            // 標準モデルを追加
            foreach (var model in AppSettings.StandardModels)
            {
                var item = new ComboBoxItem
                {
                    Content = model.DisplayName,
                    Tag = model.FileName
                };
                ModelSelectCombo.Items.Add(item);
            }
            
            // カスタムモデルがある場合はセパレーターを追加
            var customModels = AppSettings.Instance.CustomModels;
            if (customModels != null && customModels.Count > 0)
            {
                ModelSelectCombo.Items.Add(new Separator());
                
                foreach (var customModel in customModels)
                {
                    var item = new ComboBoxItem
                    {
                        Content = customModel.DisplayName + " ★",
                        Tag = customModel.FileName
                    };
                    ModelSelectCombo.Items.Add(item);
                }
            }
        }
        
        /// <summary>
        /// 設定ボタンクリックハンドラ
        /// </summary>
        private void 設定ボタン_Click(object sender, RoutedEventArgs e)
        {
            var settingsWindow = new SettingsWindow();
            settingsWindow.Owner = this;
            
            if (settingsWindow.ShowDialog() == true && settingsWindow.SettingsChanged)
            {
                // 設定を再適用 (モデルリストも再生成される)
                LoadAndApplySettings();
            }
        }

        // ===== グローバル低レベルキーボードフック実装 =====
        private void SetupGlobalKeyboardHook()
        {
            if (_keyboardHookHandle != IntPtr.Zero) return;
            _keyboardProcDelegate = KeyboardHookCallback; // デリゲート保持
            IntPtr hInstance = NativeMethods.GetModuleHandle(IntPtr.Zero);
            _keyboardHookHandle = NativeMethods.SetWindowsHookEx(NativeMethods.WH_KEYBOARD_LL, _keyboardProcDelegate, hInstance, 0);
            if (_keyboardHookHandle == IntPtr.Zero)
            {
                AppendLog("グローバルキーボードフック設定失敗");
            }
            else
            {
                AppendLog("グローバルキーボードフック設定完了");
            }
        }

        private void ReleaseGlobalKeyboardHook()
        {
            if (_keyboardHookHandle != IntPtr.Zero)
            {
                NativeMethods.UnhookWindowsHookEx(_keyboardHookHandle);
                _keyboardHookHandle = IntPtr.Zero;
                AppendLog("グローバルキーボードフック解除");
            }
        }

        private IntPtr KeyboardHookCallback(int nCode, IntPtr wParam, IntPtr lParam)
        {
            try
            {
                if (nCode >= 0)
                {
                    int msg = wParam.ToInt32();
                    if (msg == NativeMethods.WM_KEYDOWN || msg == NativeMethods.WM_SYSKEYDOWN || msg == NativeMethods.WM_KEYUP || msg == NativeMethods.WM_SYSKEYUP)
                    {
                        var kb = (NativeMethods.KBDLLHOOKSTRUCT)Marshal.PtrToStructure(lParam, typeof(NativeMethods.KBDLLHOOKSTRUCT));
                        bool isTargetKey = IsTargetHotkey(kb.vkCode);
                        
                        if (isTargetKey)
                        {
                            bool isDownEvent = (msg == NativeMethods.WM_KEYDOWN || msg == NativeMethods.WM_SYSKEYDOWN);
                            bool isUpEvent = (msg == NativeMethods.WM_KEYUP || msg == NativeMethods.WM_SYSKEYUP);
                            
                            var now = DateTime.Now;
                            
#if DEBUG
                            // デバッグ: 全てのキーイベントをログ
                            var eventType = isDownEvent ? "DOWN" : "UP";
                            var elapsed = (now - _recordingStartTime).TotalMilliseconds;
                            WriteToLogFile($"[HOOK] {eventType} vk={kb.vkCode} flags=0x{kb.flags:X} _hotkeyPressed={_hotkeyPressed} elapsed={elapsed:F0}ms");
#endif
                            
                            if (isDownEvent)
                            {
                                // 停止タイマーが動いていればキャンセル（キーがまだ押されている）
                                lock (_stopTimerLock)
                                {
                                    if (_stopRecordingTimer != null)
                                    {
#if DEBUG
                                        WriteToLogFile("[HOOK] DOWN: cancelling stop timer");
#endif
                                        _stopRecordingTimer.Dispose();
                                        _stopRecordingTimer = null;
                                    }
                                }
                                
                                // 既にホットキーが押されている（録音中または録音開始処理中）なら無視
                                // _hotkeyPressed は同期的に設定されるので、BeginInvoke の非同期問題を回避
                                if (_hotkeyPressed)
                                {
#if DEBUG
                                    WriteToLogFile("[HOOK] DOWN ignored: _hotkeyPressed=true (recording continues)");
#endif
                                    return NativeMethods.CallNextHookEx(IntPtr.Zero, nCode, wParam, lParam);
                                }
                                
                                // 推論中は新しい録音を開始しない
                                if (IsInferenceRunning)
                                {
#if DEBUG
                                    WriteToLogFile("[HOOK] DOWN ignored: inference running");
#endif
                                    return NativeMethods.CallNextHookEx(IntPtr.Zero, nCode, wParam, lParam);
                                }
                                
                                // クールダウン: 録音停止後一定時間は新しい録音を開始しない
                                // （仮想マシンでのキーリピート対策）
                                var timeSinceStop = (now - _recordingStopTime).TotalMilliseconds;
                                if (timeSinceStop < CooldownAfterStopMs)
                                {
#if DEBUG
                                    WriteToLogFile($"[HOOK] DOWN ignored: cooldown ({timeSinceStop:F0}ms < {CooldownAfterStopMs}ms)");
#endif
                                    return NativeMethods.CallNextHookEx(IntPtr.Zero, nCode, wParam, lParam);
                                }
                                
                                // デバウンス: 最後のダウンイベントから短時間内は無視
                                if ((now - _lastHotkeyDownTime).TotalMilliseconds < HotkeyDebounceMs)
                                {
#if DEBUG
                                    WriteToLogFile($"[HOOK] DOWN ignored: debounce ({(now - _lastHotkeyDownTime).TotalMilliseconds:F0}ms < {HotkeyDebounceMs}ms)");
#endif
                                    return NativeMethods.CallNextHookEx(IntPtr.Zero, nCode, wParam, lParam);
                                }
                                
                                // 全てのチェックを通過したら、まずフラグを設定（次のイベントをブロック）
                                _hotkeyPressed = true;
                                _lastHotkeyDownTime = now;
                                _recordingStartTime = now; // 録音開始時刻を記録
                                
#if DEBUG
                                WriteToLogFile("[HOOK] DOWN accepted: starting recording");
#endif
                                
                                _shiftPressed = (_selectedHotkey == HotkeyType.Shift); // 波形表示用
                                System.Windows.Application.Current?.Dispatcher?.BeginInvoke(new Action(() =>
                                {
                                    if (WaveformHost != null) WaveformHost.Background = _waveformActiveBackground;
                                    StartRecording();
                                }));
                            }
                            else if (isUpEvent)
                            {
                                // ホットキーが押されていない状態なら無視
                                if (!_hotkeyPressed)
                                {
#if DEBUG
                                    WriteToLogFile("[HOOK] UP ignored: _hotkeyPressed=false");
#endif
                                    return NativeMethods.CallNextHookEx(IntPtr.Zero, nCode, wParam, lParam);
                                }
                                
                                _lastHotkeyUpTime = now;
                                
                                // 即座に録音停止するのではなく、遅延タイマーを設定
                                // 一定時間内に KEYDOWN が来なければ録音を停止する
                                // （VM環境でのキーリピート対策）
                                lock (_stopTimerLock)
                                {
                                    // 既にタイマーが動いていれば何もしない
                                    if (_stopRecordingTimer != null)
                                    {
#if DEBUG
                                        WriteToLogFile("[HOOK] UP ignored: stop timer already running");
#endif
                                        return NativeMethods.CallNextHookEx(IntPtr.Zero, nCode, wParam, lParam);
                                    }
                                    
#if DEBUG
                                    WriteToLogFile($"[HOOK] UP accepted: starting {KeyUpDelayMs}ms stop timer");
#endif
                                    
                                    // 遅延停止タイマーを開始
                                    _stopRecordingTimer = new System.Threading.Timer(
                                        OnStopRecordingTimerElapsed,
                                        null,
                                        KeyUpDelayMs,
                                        System.Threading.Timeout.Infinite);
                                }
                            }
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                AppendLog("KeyboardHookCallback 例外: " + ex.Message);
            }
            return NativeMethods.CallNextHookEx(IntPtr.Zero, nCode, wParam, lParam);
        }
        
        /// <summary>
        /// 遅延録音停止タイマーのコールバック
        /// 一定時間 KEYDOWN が来なかった場合に呼ばれ、録音を停止する
        /// </summary>
        private void OnStopRecordingTimerElapsed(object state)
        {
            lock (_stopTimerLock)
            {
                if (_stopRecordingTimer == null)
                {
                    // タイマーはキャンセルされた
                    return;
                }
                
                _stopRecordingTimer.Dispose();
                _stopRecordingTimer = null;
            }
            
#if DEBUG
            WriteToLogFile("[TIMER] Stop timer elapsed: stopping recording");
#endif
            
            // 録音停止時刻を記録（クールダウン用）
            _recordingStopTime = DateTime.Now;
            
            // ホットキーを離す
            _hotkeyPressed = false;
            _shiftPressed = false;
            
            System.Windows.Application.Current?.Dispatcher?.BeginInvoke(new Action(() =>
            {
                StopRecordingAndTranscribe();
                if (WaveformHost != null) WaveformHost.Background = _waveformIdleBackground;
            }));
        }

        private bool IsTargetHotkey(int vkCode)
        {
            switch (_selectedHotkey)
            {
                case HotkeyType.Shift:
                    return vkCode == NativeMethods.VK_LSHIFT || vkCode == NativeMethods.VK_RSHIFT;
                case HotkeyType.Pause:
                    return vkCode == NativeMethods.VK_PAUSE;
                case HotkeyType.ScrollLock:
                    return vkCode == NativeMethods.VK_SCROLL;
                default:
                    return false;
            }
        }

        private static class NativeMethods
        {
            public const int WH_KEYBOARD_LL = 13;
            public const int WM_KEYDOWN = 0x0100;
            public const int WM_KEYUP = 0x0101;
            public const int WM_SYSKEYDOWN = 0x0104;
            public const int WM_SYSKEYUP = 0x0105;
            public const int VK_LSHIFT = 0xA0;
            public const int VK_RSHIFT = 0xA1;
            public const int VK_PAUSE = 0x13;   // Pause/Break キー
            public const int VK_SCROLL = 0x91;  // ScrollLock キー
            [DllImport("user32.dll")]
            public static extern IntPtr GetForegroundWindow();
            [DllImport("user32.dll")]
            public static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint lpdwProcessId);
            [StructLayout(LayoutKind.Sequential)]
            public struct KBDLLHOOKSTRUCT
            {
                public int vkCode;
                public int scanCode;
                public int flags;
                public int time;
                public IntPtr dwExtraInfo;
            }

            public delegate IntPtr LowLevelKeyboardProc(int nCode, IntPtr wParam, IntPtr lParam);

            [DllImport("user32.dll", SetLastError = true)]
            public static extern IntPtr SetWindowsHookEx(int idHook, LowLevelKeyboardProc lpfn, IntPtr hMod, uint dwThreadId);

            [DllImport("user32.dll", SetLastError = true)]
            [return: MarshalAs(UnmanagedType.Bool)]
            public static extern bool UnhookWindowsHookEx(IntPtr hhk);

            [DllImport("user32.dll")]
            public static extern IntPtr CallNextHookEx(IntPtr hhk, int nCode, IntPtr wParam, IntPtr lParam);

            [DllImport("kernel32.dll", CharSet = CharSet.Auto, SetLastError = true)]
            public static extern IntPtr GetModuleHandle(IntPtr lpModuleName);
        }
        // ===== ここまで グローバル低レベルキーボードフック =====

        private async void Window_Loaded(object sender, RoutedEventArgs e)
        {
            // モデルが未選択の場合はデフォルトを選択
            if (ModelSelectCombo.SelectedIndex < 0 && ModelSelectCombo.Items.Count > 0)
            {
                ModelSelectCombo.SelectedIndex = 0;
            }
            
            var cb = this.FindName("LogAutoScrollCheckBox") as System.Windows.Controls.CheckBox;
            if (cb != null)
            {
                _logAutoScrollEnabled = cb.IsChecked == true;
            }
            
            // モデルが未ロードの場合は初期ロードを実行
            if (!_modelLoaded && !string.IsNullOrEmpty(_currentModelFileName))
            {
                await EnsureAndLoadModelAsync().ConfigureAwait(false);
            }
        }

        #region Whisper 初期化 / 録音
        private void InitializeAudio()
        {
            try
            {
                int deviceCount = WaveInEvent.DeviceCount;
                if (deviceCount <= 0)
                {
                    _noAudioInputDevices = true;
                    AppendLog("マイク入力デバイスが見つかりません。録音機能は無効です。");
                    if (音声入力ボタン != null) 音声入力ボタン.IsEnabled = false;
                    return; // WaveIn 未初期化で抜ける
                }
                _waveIn = new WaveInEvent();
                _waveIn.WaveFormat = new WaveFormat(16000, 16, 1);
                _waveIn.DataAvailable += WaveIn_DataAvailable;
                _waveIn.RecordingStopped += WaveIn_RecordingStopped;
                _audioBuffer = new MemoryStream();
            }
            catch (Exception ex)
            {
                _noAudioInputDevices = true;
                AppendLog("オーディオ初期化失敗: " + ex.Message);
                if (音声入力ボタン != null) 音声入力ボタン.IsEnabled = false;
            }
        }

        #region ステータスオーバーレイ
        /// <summary>
        /// ステータスオーバーレイを表示（フォーカスを奪わない）
        /// </summary>
        private void ShowStatusOverlay(StatusOverlayWindow.StatusType status, string detail = null)
        {
            Dispatcher.Invoke(() =>
            {
                if (_statusOverlay == null)
                {
                    _statusOverlay = new StatusOverlayWindow();
                }
                _statusOverlay.UpdateStatus(status, detail);
                _statusOverlay.ShowWithoutFocus();
            });
        }

        /// <summary>
        /// ステータスオーバーレイを非表示
        /// </summary>
        private void HideStatusOverlay()
        {
            Dispatcher.Invoke(() =>
            {
                _statusOverlay?.HideOverlay();
            });
        }

        /// <summary>
        /// ステータスオーバーレイの詳細テキストのみを更新
        /// </summary>
        private void UpdateStatusOverlayDetail(string detail)
        {
            Dispatcher.Invoke(() =>
            {
                _statusOverlay?.UpdateDetail(detail);
            });
        }
        #endregion

        private void StartRecording()
        {
            if (_noAudioInputDevices)
            {
                AppendLog("録音不可: マイクが検出されていません。");
                System.Windows.MessageBox.Show("録音できません。マイクを接続して再試行してください。", "録音エラー", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }
            if (IsInferenceRunning)
            {
                AppendLog("推論処理が完了するまで録音は再開できません。");
                return;
            }
            if (_waveIn == null)
            {
                AppendLog("録音不可: オーディオ入力が初期化されていません。");
                return;
            }
            if (_isRecording) return;
            if (!_modelLoaded)
            {
                AppendLog("モデル未ロードのため録音不可");
                return;
            }
            try
            {
                _audioBuffer.SetLength(0);
                _audioBuffer.Position = 0;
                _waveIn.StartRecording();
            }
            catch (Exception exStart)
            {
                AppendLog("録音開始失敗: " + exStart.Message);
                System.Windows.MessageBox.Show("録音開始に失敗しました: " + exStart.Message, "録音エラー", MessageBoxButton.OK, MessageBoxImage.Error);
                return;
            }
            _isRecording = true;
            _recordingStartUtc = DateTime.UtcNow;
            _recordingSw.Restart();
            RootGrid.Background = _recordingBackground;
            if (音声入力ボタン != null) 音声入力ボタン.IsEnabled = false; // 録音中は押下継続可 (MouseUpで停止)
            _sessionOriginalLength = 認識結果?.Text?.Length ?? 0;
            _lastAutoSentLength = _sessionOriginalLength;
            AppendLog("録音開始");

            // オーバーレイ表示: 音声入力中
            ShowStatusOverlay(StatusOverlayWindow.StatusType.Recording);

            _pendingFinalInference = false; // 開始でリセット

            if (_useImprovedStreaming)
            {
                // 改善版初期化
                _streamingAccumBuffer = new MemoryStream();
                _lastStreamingText = string.Empty;
                _silenceSw.Reset();
                _inSilence = false;
                _streamingActive = true;
                // 既存キュー方式は使わない
                _chunkQueue = null;
            }
            else
            {
                // 従来キュー方式
                _chunkQueue = new BlockingCollection<AudioChunkTiming>(new ConcurrentQueue<AudioChunkTiming>());
                _streamingCts = new CancellationTokenSource();
                _chunkCounter = 0;
                _completedChunks.Clear();
                _currentChunkBuffer.SetLength(0);
                _streamingActive = true;
                StartConsumerLoop();
            }
        }

        private void StopRecordingAndTranscribe()
        {
            if (!_isRecording) return;
            _waveIn.StopRecording();
            _isRecording = false;
            RootGrid.Background = _transcribingBackground;
            if (音声入力ボタン != null) 音声入力ボタン.IsEnabled = false;
            AppendLog("録音停止 → 最終推論要求");
            
            // オーバーレイ更新: 推論中
            ShowStatusOverlay(StatusOverlayWindow.StatusType.Transcribing);
            
            if (_useImprovedStreaming)
            {
                if (_streamingProcessing)
                {
                    _pendingFinalInference = true;
                    AppendLog("中間推論処理中 → 最終推論を予約");
                }
                else
                {
                    Task.Run(async () => await ProcessAccumulatedAudioAsync(final:true));
                }
            }
            else
            {
                FlushStreamingChunk(forceFinal:true);
                if (_streamingActive && _chunkQueue != null && !_chunkQueue.IsAddingCompleted)
                {
                    _chunkQueue.CompleteAdding();
                }
                Task.Run(async () =>
                {
                    if (_consumerTask != null)
                    {
                        try { await _consumerTask.ConfigureAwait(false); } catch { }
                    }
                    EmitStreamingStats();
                    // 追加: 終了後 UI 復帰
                    Dispatcher.Invoke(() =>
                    {
                        RootGrid.Background = _normalBackground;
                        if (!_noAudioInputDevices && _modelLoaded && 音声入力ボタン != null) 音声入力ボタン.IsEnabled = true;
                    });
                });
            }
        }

        // 従来方式の非ストリーミング一括処理は維持可能: ここでは重複 Process を排除
        #endregion

        #region ストリーミングコンシューマ
        private void StartConsumerLoop()
        {
            if (!_modelLoaded)
            {
                AppendLog("モデル未ロードのためストリーミング不可");
                _streamingActive = false;
                return;
            }
            _consumerTask = Task.Run(async () =>
            {
                AppendLog("ストリーミングコンシューマ開始");
                try
                {
                    foreach (var chunk in _chunkQueue.GetConsumingEnumerable(_streamingCts.Token))
                    {
                        chunk.ProcessingStartUtc = DateTime.UtcNow;
                        float[] samples = ConvertPcm16ToFloat(chunk.RawBytes);
                        try
                        {
                            var asyncEnumerable = _whisperProcessor.ProcessAsync(samples);
                            var enumerator = asyncEnumerable.GetAsyncEnumerator();
                            try
                            {
                                while (await enumerator.MoveNextAsync())
                                {
                                    var segment = enumerator.Current;
                                    string outText = segment.Text; // ひらがな変換削除
                                    var segTiming = new SegmentTiming { EmitUtc = DateTime.UtcNow, Text = outText };
                                    chunk.Segments.Add(segTiming);
                                    Dispatcher.Invoke(() =>
                                    {
                                        認識結果.AppendText(outText);
                                        認識結果.ScrollToEnd();
                                    });
                                }
                            }
                            finally
                            {
                                await enumerator.DisposeAsync();
                            }
                        }
                        catch (Exception exSeg)
                        {
                            AppendLog("チャンク推論中エラー: " + exSeg.Message);
                        }
                        chunk.ProcessingEndUtc = DateTime.UtcNow;
                        lock (_completedChunks) _completedChunks.Add(chunk);
                    }
                }
                catch (OperationCanceledException) { }
                catch (Exception ex)
                {
                    AppendLog("ストリーミングコンシューマ例外: " + ex.Message);
                }
                finally
                {
                    AppendLog("ストリーミングコンシューマ終了");
                    Dispatcher.Invoke(() => RootGrid.Background = _normalBackground);
                }
            });
        }

        private void EmitStreamingStats()
        {
            if (!_streamingActive) return;
            lock (_completedChunks)
            {
                if (_completedChunks.Count == 0)
                {
                    AppendLog("ストリーニング統計: チャンクなし");
                    return;
                }
                var sb = new StringBuilder();
                sb.AppendLine("=== ストリーミング統計 ===");
                foreach (var c in _completedChunks)
                {
                    var captureToEnqueue = (c.EnqueuedUtc - c.CapturedUtc).TotalMilliseconds;
                    var enqueueToStart = (c.ProcessingStartUtc - c.EnqueuedUtc).TotalMilliseconds;
                    var processingMs = (c.ProcessingEndUtc - c.ProcessingStartUtc).TotalMilliseconds;
                    var firstEmitMs = c.Segments.Count > 0 ? (c.Segments[0].EmitUtc - c.CapturedUtc).TotalMilliseconds : double.NaN;
                    sb.AppendLine($"Chunk#{c.Index} bytes={c.RawBytes.Length} cap→enq={captureToEnqueue:F0}ms enq→start={enqueueToStart:F0}ms proc={processingMs:F0}ms cap→firstEmit={firstEmitMs:F0}ms segs={c.Segments.Count}");
                }
                // 集計
                double avgProc = _completedChunks.Average(x => (x.ProcessingEndUtc - x.ProcessingStartUtc).TotalMilliseconds);
                double avgWait = _completedChunks.Average(x => (x.ProcessingStartUtc - x.EnqueuedUtc).TotalMilliseconds);
                double avgFirstEmit = _completedChunks.Where(x => x.Segments.Count > 0).Average(x => (x.Segments[0].EmitUtc - x.CapturedUtc).TotalMilliseconds);
                sb.AppendLine($"Avg Wait={avgWait:F0}ms Avg Proc={avgProc:F0}ms Avg FirstEmit={avgFirstEmit:F0}ms TotalChunks={_completedChunks.Count}");
                AppendLog(sb.ToString().TrimEnd());
            }
            _streamingActive = false;
        }
        #endregion

        #region モデル切替
        private async void ModelSelectCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            var item = ModelSelectCombo.SelectedItem as ComboBoxItem;
            if (item == null) return;
            string fileName = item.Tag == null ? "ggml-small.bin" : item.Tag.ToString();
            string url = GetUrlForModel(fileName);
            
            // 設定ロード中は保存をスキップ
            if (!_isLoadingSettings)
            {
                AppSettings.Instance.Update(s => s.SelectedModel = fileName);
            }
            
            await SwitchModelAsync(fileName, url).ConfigureAwait(false);
        }

        // 変更: カスタムモデル対応
        private string GetUrlForModel(string fileName)
        {
            // まず標準モデルから検索
            foreach (var model in AppSettings.StandardModels)
            {
                if (model.FileName == fileName)
                {
                    return model.Url;
                }
            }
            
            // カスタムモデルから検索
            var customModel = AppSettings.Instance.CustomModels.Find(m => m.FileName == fileName);
            if (customModel != null && customModel.Source == "url" && !string.IsNullOrEmpty(customModel.Url))
            {
                return customModel.Url;
            }
            
            // 旧形式のカスタムマップも確認
            string custom;
            if (CustomModelUrlMap.TryGetValue(fileName, out custom))
            {
                return custom;
            }
            
            return "https://huggingface.co/ggerganov/whisper.cpp/resolve/main/" + fileName;
        }
        
        /// <summary>
        /// カスタムモデルのファイルパスを取得 (file ソースの場合)
        /// </summary>
        private string GetCustomModelFilePath(string fileName)
        {
            var customModel = AppSettings.Instance.CustomModels.Find(m => m.FileName == fileName);
            if (customModel != null && customModel.Source == "file" && !string.IsNullOrEmpty(customModel.FilePath))
            {
                return customModel.FilePath;
            }
            return null;
        }

        private async Task SwitchModelAsync(string fileName, string url)
        {
            if (string.IsNullOrEmpty(_modelStorageRoot))
            {
                _modelStorageRoot = System.IO.Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                    "MediScribe.NET", "Models");
                Directory.CreateDirectory(_modelStorageRoot);
            }
            AppendLog("モデル切替要求: " + fileName);
            _currentModelFileName = fileName;
            _currentModelUrl = url;
            
            // カスタムモデル (file ソース) の場合は直接パスを使用
            string customFilePath = GetCustomModelFilePath(fileName);
            if (!string.IsNullOrEmpty(customFilePath) && File.Exists(customFilePath))
            {
                _modelPath = customFilePath;
                _isCustomLocalModel = true;
                AppendLog("カスタムモデルパス使用: " + _modelPath);
            }
            else
            {
                _modelPath = System.IO.Path.Combine(_modelStorageRoot, _currentModelFileName);
                _isCustomLocalModel = false;
            }
            
            _modelLoaded = false;
            Dispatcher.Invoke(() => {
                if (ModelStatusText != null)
                    ModelStatusText.Text = "再ロード中";
                RootGrid.Background = _loadingBackground;
                if (音声入力ボタン != null) 音声入力ボタン.IsEnabled = false;
            });
            await EnsureAndLoadModelAsync().ConfigureAwait(false);
        }
        #endregion

        #region Waveform
        private void InitializeWaveform()
        {
            _waveformRenderTimer = new DispatcherTimer();
            _waveformRenderTimer.Interval = TimeSpan.FromMilliseconds(10);
            _waveformRenderTimer.Tick += (s, e) => RenderWaveform();
            _waveformRenderTimer.Start();
        }

        private void WriteWaveformValue(float v)
        {
            float a = Math.Abs(v);
            _waveformData[_waveformIndex] = a;
            _waveformIndex = (_waveformIndex + 1) % WaveformSamples;
        }

        private SolidColorBrush _waveformIdleBackground = new SolidColorBrush(Color.FromRgb(235,235,235));
        private SolidColorBrush _waveformActiveBackground = new SolidColorBrush(Colors.White);

        private void RenderWaveform()
        {
            if (WaveformPolyline == null) return;
            // 背景制御: ホットキー未押下時はホストをグレーにし波形クリア
            if (WaveformHost != null)
            {
                WaveformHost.Background = _hotkeyPressed ? _waveformActiveBackground : _waveformIdleBackground;
            }
            if (!_hotkeyPressed)
            {
                WaveformPolyline.Points = new PointCollection();
                return;
            }
            double w = WaveformPolyline.ActualWidth;
            double h = ((FrameworkElement)WaveformPolyline.Parent).ActualHeight;
            if (w <= 0) w = 400;
            if (h <= 0) h = 80;
            var points = new PointCollection(WaveformSamples);
            for (int i = 0; i < WaveformSamples; i++)
            {
                int idx = (_waveformIndex + i) % WaveformSamples;
                double x = (double)i / (WaveformSamples - 1) * w;
                double y = h - (_waveformData[idx] * (h - 4)) - 2;
                points.Add(new Point(x, y));
            }
            WaveformPolyline.Points = points;
        }

        private void WaveIn_RecordingStopped(object sender, NAudio.Wave.StoppedEventArgs e)
        {
            if (e.Exception != null)
            {
                AppendLog("録音停止時エラー: " + e.Exception.Message);
            }
        }

        private void WaveIn_DataAvailable(object sender, WaveInEventArgs e)
        {
            lock (_lock)
            {
                _audioBuffer.Write(e.Buffer, 0, e.BytesRecorded);
            }
            int bytesPerSample = 2;
            int sampleCount = e.BytesRecorded / bytesPerSample;
            int step = Math.Max(1, sampleCount / 64);
            double rmsAcc = 0;
            for (int i = 0; i < sampleCount; i++)
            {
                short s = BitConverter.ToInt16(e.Buffer, i * 2);
                float normalized = s / 32768f;
                rmsAcc += normalized * normalized;
                if (i % step == 0)
                {
                    WriteWaveformValue(normalized);
                }
            }
            double rms = sampleCount > 0 ? Math.Sqrt(rmsAcc / sampleCount) : 0;

            if (_useImprovedStreaming && _streamingActive)
            {
                if (_streamingAccumBuffer == null) _streamingAccumBuffer = new MemoryStream();
                _streamingAccumBuffer.Write(e.Buffer, 0, e.BytesRecorded);
                if (rms < SilenceThreshold)
                {
                    if (!_inSilence)
                    {
                        _silenceSw.Restart();
                        _inSilence = true;
                    }
                }
                else
                {
                    _inSilence = false;
                }
            }
            else if (_streamingActive)
            {
                _currentChunkBuffer.Write(e.Buffer, 0, e.BytesRecorded);
                int targetBytes = (int)((ChunkTargetMilliseconds / 1000.0) * _bytesPerSecond);
                if (_currentChunkBuffer.Length >= targetBytes)
                {
                    var bytes = _currentChunkBuffer.ToArray();
                    _currentChunkBuffer.SetLength(0);
                    var chunk = new AudioChunkTiming
                    {
                        Index = Interlocked.Increment(ref _chunkCounter),
                        RawBytes = bytes,
                        CapturedUtc = DateTime.UtcNow,
                        EnqueuedUtc = DateTime.MinValue
                    };
                    try
                    {
                        chunk.EnqueuedUtc = DateTime.UtcNow;
                        _chunkQueue.Add(chunk);
                    }
                    catch (Exception exAdd)
                    {
                        AppendLog("チャンクキュー投入失敗: " + exAdd.Message);
                    }
                }
            }
        }
        #endregion // Waveform

        #region モデルファイル取得 / ロード (直列化改修)
        private async Task EnsureAndLoadModelAsync()
        {
            Dispatcher.Invoke(() => {
                RootGrid.Background = _loadingBackground;
                if (音声入力ボタン != null) 音声入力ボタン.IsEnabled = false;
            });
            ShowBusy("モデル準備中", _currentModelFileName + " を準備しています...");
            await _modelLock.WaitAsync().ConfigureAwait(false);
            try
            {
                AppendLog("モデル初期化シーケンス開始");
                await EnsureModelFileAsync().ConfigureAwait(false);
                await LoadWhisperModelInternalAsync().ConfigureAwait(false);
            }
            finally
            {
                HideBusy();
                _modelLock.Release();
            }
        }

        private async Task LoadWhisperModelInternalAsync()
        {
            try
            {
                AppendLog("Whisper モデルロード開始...");
                if (!File.Exists(_modelPath))
                {
                    AppendLog("モデルファイルが存在しません: " + _modelPath);
                    return;
                }
                if (_expectedRemoteSize.HasValue)
                {
                    long localSize = new FileInfo(_modelPath).Length;
                    if (localSize != _expectedRemoteSize.Value)
                    {
                        AppendLog("サイズ不一致検出 → ロード中止");
                        return;
                    }
                }
                if (!string.IsNullOrEmpty(_expectedSha256))
                {
                    if (!VerifySha256(_modelPath, _expectedSha256))
                    {
                        AppendLog("SHA256 不一致 → ロード中止");
                        return;
                    }
                }
                AppendLog("Process Architecture: " + RuntimeInformation.ProcessArchitecture);

                // GPU 検出
                bool hasPhysicalGpu = DetectPhysicalGpu();
                AppendLog($"物理 GPU 検出: {(hasPhysicalGpu ? "あり" : "なし (仮想環境または GPU 未搭載)")}");

                // ランタイム設定を適用
                var preferredRuntime = AppSettings.Instance.PreferredRuntime ?? "auto";
                AppendLog("ランタイム設定: " + preferredRuntime);
                
                // 既にランタイムがロードされている場合は警告
                if (RuntimeOptions.LoadedLibrary.HasValue)
                {
                    AppendLog($"注意: 既にランタイムがロード済み ({RuntimeOptions.LoadedLibrary.Value})。設定変更はアプリ再起動後に反映されます。");
                }
                
                // GPU がない場合は CPU ランタイムを強制使用
                if (!hasPhysicalGpu)
                {
                    AppendLog("GPU 未検出のため CPU ランタイムを強制使用します");
                    RuntimeOptions.RuntimeLibraryOrder = new List<RuntimeLibrary> 
                    { 
                        RuntimeLibrary.Cpu
                    };
                }
                else
                {
                    switch (preferredRuntime.ToLowerInvariant())
                    {
                        case "cuda":
                            RuntimeOptions.RuntimeLibraryOrder = new List<RuntimeLibrary> 
                            { 
                                RuntimeLibrary.Cuda,
                                RuntimeLibrary.Cpu
                            };
                            break;
                        case "vulkan":
                            RuntimeOptions.RuntimeLibraryOrder = new List<RuntimeLibrary> 
                            { 
                                RuntimeLibrary.Vulkan,
                                RuntimeLibrary.Cpu
                            };
                            break;
                        case "openvino":
                            RuntimeOptions.RuntimeLibraryOrder = new List<RuntimeLibrary> 
                            { 
                                RuntimeLibrary.OpenVino,
                                RuntimeLibrary.Cpu
                            };
                            break;
                        case "cpu":
                            RuntimeOptions.RuntimeLibraryOrder = new List<RuntimeLibrary> 
                            { 
                                RuntimeLibrary.Cpu
                            };
                            break;
                        default: // auto
                            // NVIDIA GPU がある場合は CUDA を最優先
                            if (_hasNvidiaGpu)
                            {
                                AppendLog("NVIDIA GPU 検出: CUDA ランタイムを優先使用");
                                RuntimeOptions.RuntimeLibraryOrder = new List<RuntimeLibrary> 
                                { 
                                    RuntimeLibrary.Cuda,
                                    RuntimeLibrary.Vulkan,
                                    RuntimeLibrary.OpenVino,
                                    RuntimeLibrary.Cpu
                                };
                            }
                            // Intel GPU がある場合は OpenVINO を優先
                            else if (_hasIntelGpu)
                            {
                                AppendLog("Intel GPU 検出: OpenVINO/Vulkan ランタイムを優先使用");
                                RuntimeOptions.RuntimeLibraryOrder = new List<RuntimeLibrary> 
                                { 
                                    RuntimeLibrary.OpenVino,
                                    RuntimeLibrary.Vulkan,
                                    RuntimeLibrary.Cpu
                                };
                            }
                            // AMD GPU がある場合は Vulkan を優先
                            else if (_hasAmdGpu)
                            {
                                AppendLog("AMD GPU 検出: Vulkan ランタイムを優先使用");
                                RuntimeOptions.RuntimeLibraryOrder = new List<RuntimeLibrary> 
                                { 
                                    RuntimeLibrary.Vulkan,
                                    RuntimeLibrary.Cpu
                                };
                            }
                            else
                            {
                                // その他の場合は汎用順
                                RuntimeOptions.RuntimeLibraryOrder = new List<RuntimeLibrary> 
                                { 
                                    RuntimeLibrary.Vulkan,
                                    RuntimeLibrary.OpenVino,
                                    RuntimeLibrary.Cpu
                                };
                            }
                            break;
                    }
                }
                
                // ランタイムの利用可能性をチェックし、利用不可のランタイムを除外
                AppendLog("ランタイム依存関係チェック開始...");
                var requestedRuntimes = RuntimeOptions.RuntimeLibraryOrder.ToList();
                var availableRuntimes = FilterAvailableRuntimes(requestedRuntimes);
                RuntimeOptions.RuntimeLibraryOrder = availableRuntimes;

                // クラッシュログにも記録（Release ビルドでのデバッグ用）
                App.LogMessage($"Whisper ロード開始: Model={_currentModelFileName}, GPU={hasPhysicalGpu}, Runtime={preferredRuntime}");
                App.LogMessage($"要求されたランタイム: {string.Join(", ", requestedRuntimes)}");
                App.LogMessage($"利用可能なランタイム: {string.Join(", ", RuntimeOptions.RuntimeLibraryOrder)}");

#if DEBUG
                // DEBUG: Whisper.net の内部ログを有効化
                AppendLog("Whisper.net ログを有効化中...");
                using (var whisperLog = Whisper.net.Logger.LogProvider.AddLogger((level, msg) =>
                {
                    AppendLog($"[Whisper:{level}] {msg}");
                }))
                {
#endif
                AppendLog("WhisperFactory.FromPath 呼び出し中...");
                App.LogMessage($"WhisperFactory.FromPath 呼び出し: {_modelPath}");
                WhisperFactory factory = null;
                Exception lastException = null;
                bool factoryCreated = false;
                
                // 利用可能なランタイムを順番に試行
                var runtimesToTry = RuntimeOptions.RuntimeLibraryOrder.ToList();
                foreach (var runtimeToTry in runtimesToTry)
                {
                    try
                    {
                        // 現在試行するランタイムのみを設定
                        RuntimeOptions.RuntimeLibraryOrder = new List<RuntimeLibrary> { runtimeToTry };
                        AppendLog($"ランタイム {runtimeToTry} で試行中...");
                        App.LogMessage($"ランタイム {runtimeToTry} で試行中...");
                        
                        factory = WhisperFactory.FromPath(_modelPath);
                        AppendLog($"WhisperFactory 作成成功 (ランタイム: {runtimeToTry})");
                        App.LogMessage($"WhisperFactory 作成成功 (ランタイム: {runtimeToTry})");
                        factoryCreated = true;
                        break;
                    }
                    catch (Exception exFactory)
                    {
                        lastException = exFactory;
                        var errorDetail = $"WhisperFactory 作成失敗 ({runtimeToTry}): {exFactory.GetType().Name} - {exFactory.Message}";
                        AppendLog(errorDetail);
                        App.LogMessage(errorDetail);
                        if (exFactory.InnerException != null)
                        {
                            var innerDetail = $"InnerException: {exFactory.InnerException.GetType().Name} - {exFactory.InnerException.Message}";
                            AppendLog(innerDetail);
                            App.LogMessage(innerDetail);
                        }
                        
                        // 次のランタイムを試行
                        if (runtimeToTry != RuntimeLibrary.Cpu)
                        {
                            AppendLog($"次のランタイムにフォールバック...");
                            App.LogMessage($"ランタイム {runtimeToTry} が利用不可、次のランタイムを試行");
                        }
                    }
                }
                
                // 全てのランタイムで失敗した場合
                if (!factoryCreated)
                {
                    // 最後の手段として CPU を試行（まだ試していない場合）
                    if (!runtimesToTry.Contains(RuntimeLibrary.Cpu))
                    {
                        try
                        {
                            RuntimeOptions.RuntimeLibraryOrder = new List<RuntimeLibrary> { RuntimeLibrary.Cpu };
                            AppendLog("最終フォールバック: CPU ランタイムで試行中...");
                            App.LogMessage("最終フォールバック: CPU ランタイムで試行中...");
                            factory = WhisperFactory.FromPath(_modelPath);
                            AppendLog("WhisperFactory 作成成功 (CPU フォールバック)");
                            App.LogMessage("WhisperFactory 作成成功 (CPU フォールバック)");
                            factoryCreated = true;
                        }
                        catch (Exception exCpu)
                        {
                            lastException = exCpu;
                            AppendLog($"CPU フォールバックも失敗: {exCpu.Message}");
                            App.LogMessage($"CPU フォールバックも失敗: {exCpu.Message}");
                        }
                    }
                    
                    if (!factoryCreated)
                    {
                        App.LogMessage($"全てのランタイムで WhisperFactory 作成に失敗");
                        App.LogMessage($"最終例外 StackTrace: {lastException?.StackTrace}");
                        throw lastException ?? new InvalidOperationException("WhisperFactory の作成に失敗しました。");
                    }
                }
                
                // ロードされたランタイムを取得
                string usedRuntime = "不明";
                try
                {
                    usedRuntime = RuntimeOptions.LoadedLibrary?.ToString() ?? "不明";
                    AppendLog($"ロードされたランタイム: {usedRuntime}");
                    App.LogMessage($"ロードされたランタイム: {usedRuntime}");
                }
                catch (Exception exRuntime)
                {
                    AppendLog("LoadedLibrary 取得エラー: " + exRuntime.Message);
                    App.LogMessage("LoadedLibrary 取得エラー: " + exRuntime.Message);
                }
                
                if (_whisperProcessor != null)
                {
                    try { _whisperProcessor.Dispose(); } catch { }
                }
                
                AppendLog("WhisperProcessor 作成中...");
                App.LogMessage("WhisperProcessor 作成中...");
                _whisperProcessor = factory.CreateBuilder().WithLanguage("ja").Build();
                AppendLog("WhisperProcessor 作成成功");
                App.LogMessage("WhisperProcessor 作成成功");
                
                _modelLoaded = true;
                
                // GPU があるのに CPU フォールバックになった場合の通知
                bool cpuFallbackDueToMissingRuntime = hasPhysicalGpu && 
                    (usedRuntime == "Cpu" || usedRuntime == RuntimeLibrary.Cpu.ToString());
                
                Dispatcher.Invoke(() => {
                    if (ModelStatusText != null)
                    {
                        if (cpuFallbackDueToMissingRuntime)
                        {
                            ModelStatusText.Text = $"ロード済 ({_currentModelFileName}) [CPU - GPU ランタイム未インストール]";
                        }
                        else
                        {
                            ModelStatusText.Text = $"ロード済 ({_currentModelFileName}) [{usedRuntime}]";
                        }
                    }
                    RootGrid.Background = new SolidColorBrush(Colors.White);
                    _normalBackground = (SolidColorBrush)RootGrid.Background;
                    if (音声入力ボタン != null) 音声入力ボタン.IsEnabled = true;
                    
                    // 初回起動時に GPU があるのに CPU フォールバックになった場合、情報メッセージを表示
                    if (cpuFallbackDueToMissingRuntime && !_shownCpuFallbackMessage)
                    {
                        _shownCpuFallbackMessage = true;
                        AppendLog("GPU は検出されましたが、対応するランタイム (Vulkan/OpenVINO/CUDA) がシステムにインストールされていないため、CPU モードで動作しています。");
                    }
                });
#if DEBUG
                }
#endif
                AppendLog("Whisper モデルロード完了: " + _currentModelFileName);
            }
            catch (Exception ex)
            {
                _modelLoaded = false;
                var errorMsg = $"Whisper モデルロード失敗: {ex.GetType().Name} - {ex.Message}";
                if (ex.InnerException != null)
                {
                    errorMsg += $"\nInnerException: {ex.InnerException.GetType().Name} - {ex.InnerException.Message}";
                }
                errorMsg += $"\nStackTrace: {ex.StackTrace}";
                AppendLog(errorMsg);
                
                // VC++ Redistributable不足の可能性をチェック
                bool isVcppMissing = ex.Message.Contains("Failed to load native whisper library") ||
                                     ex.Message.Contains("指定されたモジュールが見つかりません") ||
                                     ex.Message.Contains("The specified module could not be found");
                
                Dispatcher.Invoke(() => {
                    RootGrid.Background = _loadingBackground;
                    if (音声入力ボタン != null) 音声入力ボタン.IsEnabled = false;
                    if (ModelStatusText != null) ModelStatusText.Text = "ロード失敗";
                    
                    // VC++ Redistributable不足の場合は専用のエラーメッセージを表示
                    if (isVcppMissing)
                    {
                        var result = System.Windows.MessageBox.Show(
                            "Whisper のネイティブライブラリのロードに失敗しました。\n\n" +
                            "Microsoft Visual C++ 2022 再頒布可能パッケージがインストールされていない可能性があります。\n\n" +
                            "「はい」をクリックするとダウンロードページを開きます。\n" +
                            "インストール後、アプリを再起動してください。",
                            "ランタイムエラー",
                            System.Windows.MessageBoxButton.YesNo,
                            System.Windows.MessageBoxImage.Warning);
                        
                        if (result == System.Windows.MessageBoxResult.Yes)
                        {
                            try
                            {
                                System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo
                                {
                                    FileName = "https://aka.ms/vs/17/release/vc_redist.x64.exe",
                                    UseShellExecute = true
                                });
                            }
                            catch { }
                        }
                    }
                });
            }
        }

        private async Task EnsureModelFileAsync()
        {
            // カスタムローカルモデルの場合はダウンロード処理をスキップ
            if (_isCustomLocalModel)
            {
                AppendLog("カスタムローカルモデル → ダウンロード処理スキップ");
                _expectedRemoteSize = null; // サイズチェックを無効化
                return;
            }
            
            // ディレクトリ存在保証
            try { Directory.CreateDirectory(_modelStorageRoot); } catch { }
            try
            {
                var headReq = new HttpRequestMessage(HttpMethod.Head, _currentModelUrl);
                var headRes = await _httpClient.SendAsync(headReq).ConfigureAwait(false);
                if (headRes.IsSuccessStatusCode)
                {
                    _expectedRemoteSize = headRes.Content.Headers.ContentLength;
                    AppendLog("リモートサイズ取得: " + (_expectedRemoteSize.HasValue ? _expectedRemoteSize.Value.ToString() : "不明"));
                }
                else
                {
                    AppendLog("HEAD 失敗: " + headRes.StatusCode);
                }
            }
            catch (Exception exHead)
            {
                AppendLog("HEAD 例外: " + exHead.Message);
            }

            // 旧パス (インストールディレクトリ) に存在する場合はコピー試行
            string legacyPath = System.IO.Path.Combine(AppDomain.CurrentDomain.BaseDirectory, _currentModelFileName);
            if (!File.Exists(_modelPath) && File.Exists(legacyPath))
            {
                try
                {
                    AppendLog("旧パスからモデルコピー試行: " + legacyPath);
                    File.Copy(legacyPath, _modelPath, overwrite: true);
                    AppendLog("旧パスコピー成功 → " + _modelPath);
                }
                catch (Exception exCopy)
                {
                    AppendLog("旧パスコピー失敗: " + exCopy.Message);
                }
            }

            bool needDownload = true;
            if (File.Exists(_modelPath))
            {
                long localSize = new FileInfo(_modelPath).Length;
                if (_expectedRemoteSize.HasValue && localSize == _expectedRemoteSize.Value)
                {
                    if (string.IsNullOrEmpty(_expectedSha256) || VerifySha256(_modelPath, _expectedSha256))
                    {
                        AppendLog("既存モデルサイズ/ハッシュ妥当 → 再取得不要");
                        needDownload = false;
                    }
                    else
                    {
                        AppendLog("既存モデルハッシュ不一致 → 再取得");
                    }
                }
                else
                {
                    AppendLog("サイズ不一致 (ローカル: " + localSize + ", リモート: " + (_expectedRemoteSize.HasValue ? _expectedRemoteSize.Value.ToString() : "不明") + ") → 再取得");
                }
            }
            else
            {
                AppendLog("モデル未検出 → ダウンロード");
            }

            if (needDownload)
            {
                if (_currentDownloadTask == null || _currentDownloadTask.IsCompleted)
                {
                    _currentDownloadTask = DownloadModelAsync();
                }
                await _currentDownloadTask.ConfigureAwait(false);

                if (_expectedRemoteSize.HasValue)
                {
                    long finalSize = File.Exists(_modelPath) ? new FileInfo(_modelPath).Length : -1;
                    AppendLog("ダウンロード後サイズ確認: " + finalSize);
                    if (finalSize != _expectedRemoteSize.Value)
                    {
                        AppendLog("ダウンロード後サイズ不一致 → エラー扱い");
                        return;
                    }
                }
                if (!string.IsNullOrEmpty(_expectedSha256))
                {
                    if (!VerifySha256(_modelPath, _expectedSha256))
                    {
                        AppendLog("ダウンロード後ハッシュ不一致 → エラー扱い");
                        return;
                    }
                }
                _lastDownloadedFile = _modelPath;
            }
        }

        private async Task DownloadModelAsync()
        {
            string tempPath = _modelPath + ".download";
            try
            {
                AppendLog("モデルダウンロード開始: " + _currentModelUrl);
                ShowBusy("モデルダウンロード中", _currentModelFileName + " を取得中...");
                using (var response = await _httpClient.GetAsync(_currentModelUrl, HttpCompletionOption.ResponseHeadersRead).ConfigureAwait(false))
                {
                    if (!response.IsSuccessStatusCode)
                    {
                        AppendLog("モデルダウンロード失敗: HTTP " + (int)response.StatusCode);
                        return;
                    }
                    using (var src = await response.Content.ReadAsStreamAsync().ConfigureAwait(false))
                    using (var dst = new FileStream(tempPath, FileMode.Create, FileAccess.Write, FileShare.None))
                    {
                        byte[] buffer = new byte[81920];
                        int read;
                        long total = 0;
                        long? contentLength = response.Content.Headers.ContentLength;
                        DateTime lastReport = DateTime.UtcNow;
                        while ((read = await src.ReadAsync(buffer, 0, buffer.Length).ConfigureAwait(false)) > 0)
                        {
                            await dst.WriteAsync(buffer, 0, read).ConfigureAwait(false);
                            total += read;
                            if (contentLength.HasValue && (DateTime.UtcNow - lastReport).TotalMilliseconds > 250)
                            {
                                lastReport = DateTime.UtcNow;
                                int percent = (int)(total * 100 / contentLength.Value);
                                Dispatcher.Invoke(() => {
                                    UpdateBusyDetail(percent + "%", percent);
                                });
                            }
                        }
                    }
                    if (!string.IsNullOrEmpty(_expectedSha256) && !VerifySha256(tempPath, _expectedSha256))
                    {
                        AppendLog("SHA256 検証失敗 (一時ファイル)");
                        try { File.Delete(tempPath); } catch { }
                        return;
                    }
                    if (File.Exists(_modelPath))
                    {
                        try { File.Delete(_modelPath); } catch { }
                    }
                    File.Move(tempPath, _modelPath);
                    AppendLog("モデルダウンロード完了: " + _currentModelFileName);
                }
            }
            catch (Exception ex)
            {
                AppendLog("モデルダウンロード例外: " + ex.Message);
                try { if (File.Exists(tempPath)) File.Delete(tempPath); } catch { }
            }
            finally
            {
                HideBusy();
            }
        }

        private bool VerifySha256(string path, string expectedHex)
        {
            try
            {
                using (var sha = SHA256.Create())
                using (var fs = File.OpenRead(path))
                {
                    var hash = sha.ComputeHash(fs);
                    string actual = BitConverter.ToString(hash).Replace("-", "").ToLowerInvariant();
                    return actual == expectedHex.ToLowerInvariant();
                }
            }
            catch (Exception ex)
            {
                AppendLog("ハッシュ検証例外: " + ex.Message);
                return false;
            }
        }
        #endregion

        // 削除: 入力修正ボタン_Click (MedicalTextCorrector 機能不要)
        // private void 入力修正ボタン_Click(object sender, RoutedEventArgs e) { }

        private void FlushStreamingChunk(bool forceFinal)
        {
            if (!_streamingActive) return;
            if (_currentChunkBuffer == null || _currentChunkBuffer.Length == 0) return;
            try
            {
                var bytes = _currentChunkBuffer.ToArray();
                _currentChunkBuffer.SetLength(0);
                var chunk = new AudioChunkTiming
                {
                    Index = Interlocked.Increment(ref _chunkCounter),
                    RawBytes = bytes,
                    CapturedUtc = DateTime.UtcNow,
                    EnqueuedUtc = DateTime.MinValue
                };
                chunk.EnqueuedUtc = DateTime.UtcNow;
                _chunkQueue.Add(chunk);
                AppendLog(forceFinal ? "最終チャンクフラッシュ" : "未送出チャンクフラッシュ");
            }
            catch (Exception ex)
            {
                AppendLog("FlushStreamingChunk 失敗: " + ex.Message);
            }
        }

        private void TriggerIntermediateInference()
        {
            if (!_useImprovedStreaming) return;
            if (_streamingProcessing) return;
            Task.Run(async () => await ProcessAccumulatedAudioAsync(false));
        }

        private async Task ProcessAccumulatedAudioAsync(bool final)
        {
            if (!_useImprovedStreaming) return;
            if (!_modelLoaded) return;
            if (_streamingAccumBuffer == null || _streamingAccumBuffer.Length == 0)
            {
                if (final) AppendLog("最終推論スキップ: バッファ空");
                return;
            }
            // 既に処理中の場合の最終推論要求は予約のみ
            if (final && _streamingProcessing)
            {
                // 進行中なら予約のみ
                _pendingFinalInference = true;
                AppendLog("最終推論予約 (処理中)");
                return;
            }
            _streamingProcessing = true;
            if (final)
            {
                Dispatcher.Invoke(() => { RootGrid.Background = _transcribingBackground; if (音声入力ボタン != null) 音声入力ボタン.IsEnabled = false; });
            }
            byte[] pcm = _streamingAccumBuffer.ToArray();
            
            // 推論統計用: 音声長と推論開始時刻
            double audioDurationSeconds = (double)pcm.Length / _bytesPerSecond;
            var inferenceStartTime = DateTime.UtcNow;
            
            AppendLog((final ? "最終" : "中間") + "推論開始 (" + pcm.Length + " bytes, 音声長: " + audioDurationSeconds.ToString("F2") + "秒)");
            try
            {
                float[] samples = ConvertPcm16ToFloat(pcm);
                var asyncEnumerable = _whisperProcessor.ProcessAsync(samples);
                var enumerator = asyncEnumerable.GetAsyncEnumerator();
                var sb = new StringBuilder();
                try
                {
                    while (await enumerator.MoveNextAsync()) sb.Append(enumerator.Current.Text);
                }
                finally { await enumerator.DisposeAsync(); }
                string newFull = sb.ToString().Trim();
                string prev = _lastStreamingText ?? string.Empty;
                int prefixLen = CommonPrefixLength(prev, newFull);
                string delta = prefixLen < newFull.Length ? newFull.Substring(prefixLen) : string.Empty;
                if (!string.IsNullOrEmpty(delta)) Dispatcher.Invoke(() => { 認識結果.AppendText(delta); 認識結果.ScrollToEnd(); });
                _lastStreamingText = newFull;
                if (!final)
                {
                    // 中間推論統計を出力
                    var inferenceEndTime = DateTime.UtcNow;
                    double inferenceSeconds = (inferenceEndTime - inferenceStartTime).TotalSeconds;
                    double realtimeRatio = inferenceSeconds > 0 ? audioDurationSeconds / inferenceSeconds : 0;
                    AppendLog($"中間推論完了: 音声長={audioDurationSeconds:F2}秒, 推論時間={inferenceSeconds:F2}秒, リアルタイム比={realtimeRatio:F2}x");
                    
                    int bytesPerMs = _bytesPerSecond / 1000;
                    int keepBytes = bytesPerMs * OverlapMilliseconds;
                    if (_streamingAccumBuffer.Length > keepBytes)
                    {
                        var newBuf = new MemoryStream();
                        int start = Math.Max(0, pcm.Length - keepBytes);
                        byte[] tail = pcm.Skip(start).ToArray();
                        newBuf.Write(tail, 0, tail.Length);
                        _streamingAccumBuffer = newBuf;
                    }
                }
                else
                {
                    // 推論統計を出力
                    var inferenceEndTime = DateTime.UtcNow;
                    double inferenceSeconds = (inferenceEndTime - inferenceStartTime).TotalSeconds;
                    double realtimeRatio = inferenceSeconds > 0 ? audioDurationSeconds / inferenceSeconds : 0;
                    AppendLog($"最終推論完了: 音声長={audioDurationSeconds:F2}秒, 推論時間={inferenceSeconds:F2}秒, リアルタイム比={realtimeRatio:F2}x");
                    
                    if (_autoSendEnabled)
                    {
                        // UI 要素アクセスは Dispatcher 経由で取得 (クロススレッド例外回避)
                        string all = Dispatcher.Invoke(() => 認識結果?.Text ?? string.Empty);
                        int finalLen = all.Length;
                        string sessionNew = finalLen > _sessionOriginalLength ? all.Substring(_sessionOriginalLength) : all;
                        AppendLog(string.Format("[FinalSend] OriginalLen={0} FinalLen={1} SendLen={2}", _sessionOriginalLength, finalLen, sessionNew.Length));
                        if (sessionNew.Length > 0)
                        {
                            Dispatcher.Invoke(() => AutoSendFinal(sessionNew));
                            _lastAutoSentLength = finalLen;
                        }
                        else
                        {
                            AppendLog("[FinalSend] 送信対象テキストなし");
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                AppendLog((final ? "最終" : "中間") + "推論エラー: " + ex.Message);
            }
            finally
            {
                _streamingProcessing = false;
                if (!final && _pendingFinalInference)
                {
                    AppendLog("予約された最終推論を実行");
                    _pendingFinalInference = false;
                    await Task.Run(async () => await ProcessAccumulatedAudioAsync(true));
                }
                else if (final)
                {
                    _streamingActive = false;
                    Dispatcher.Invoke(() => { 
                        RootGrid.Background = _normalBackground; 
                        if (!_noAudioInputDevices && _modelLoaded && 音声入力ボタン != null) 音声入力ボタン.IsEnabled = true;
                        // オーバーレイを非表示
                        HideStatusOverlay();
                    });
                }
            }
        }

        // === 改良版最終送信 ===
        private void AutoSendFinal(string text)
        {
            if (string.IsNullOrWhiteSpace(text)) { AppendLog("[FinalSend] 空テキスト → 中止"); return; }
            IntPtr fg = NativeMethods.GetForegroundWindow();
            uint pid; uint tid = NativeMethods.GetWindowThreadProcessId(fg, out pid);
            IntPtr focusWnd = GetFocusWindowFromThread(tid, fg);
            AppendLog(string.Format("[FinalSend] Foreground hwnd=0x{0:X} focus=0x{1:X} tid={2} pid={3}", fg.ToInt64(), focusWnd.ToInt64(), tid, pid));
            AppendLog(string.Format("[FinalSend] クリップボード設定開始 (Length={0})", text.Length));

            bool clipboardSet = false; string errorMsg = null;
            for (int attempt = 1; attempt <= 5 && !clipboardSet; attempt++)
            {
                try { System.Windows.Clipboard.SetText(text); clipboardSet = true; AppendLog("[FinalSend] クリップボード設定成功 Attempt=" + attempt); AppendLog("[FinalSend] クリップボード内容: \"" + TruncateForLog(text) + "\" (Length=" + text.Length + ")"); }
                catch (Exception ex) { errorMsg = ex.Message; AppendLog("[FinalSend] クリップボード設定失敗 Attempt=" + attempt + " : " + ex.Message); Thread.Sleep(120); }
            }
            if (!clipboardSet) { AppendLog("[FinalSend] クリップボード設定最終失敗: " + errorMsg); return; }

            Task.Run(async () =>
            {
                try
                {
                    // 1. Ctrl+V 優先
                    System.Windows.Application.Current?.Dispatcher?.Invoke(() =>
                    {
                        AppendLog("[FinalSend] Ctrl+V キー送信開始 (優先)");
                        System.Windows.Forms.SendKeys.SendWait("^v"); // Ctrl + V を送信
                    });
                }
                catch (Exception ex)
                {
                    AppendLog("[FinalSend] Ctrl+V 送信例外: " + ex.Message);
                }
            });
        }

        private IntPtr GetFocusWindowFromThread(uint tid, IntPtr fallback)
        {
            try
            {
                GUITHREADINFO info = new GUITHREADINFO();
                info.cbSize = (uint)Marshal.SizeOf(typeof(GUITHREADINFO));
                if (GetGUIThreadInfo(tid, ref info))
                {
                    if (info.hwndFocus != IntPtr.Zero) return info.hwndFocus;
                    if (info.hwndCaret != IntPtr.Zero) return info.hwndCaret;
                }
            }
            catch (Exception ex) { AppendLog("[FinalSend] GetGUIThreadInfo 例外: " + ex.Message); }
            return fallback;
        }

        private string TruncateForLog(string s, int max = 200)
        {
            if (string.IsNullOrEmpty(s)) return string.Empty;
            var cleaned = s.Replace("\r", " ").Replace("\n", " ").Replace("\t", " ");
            return cleaned.Length <= max ? cleaned : cleaned.Substring(0, max) + "...(truncated)";
        }

        // Win32 定数/構造体 (追加)
        private const uint WM_PASTE = 0x0302;
        private const uint KEYEVENTF_KEYUP = 0x0002;
        private const uint KEYEVENTF_UNICODE = 0x0004;
        private const ushort VK_CONTROL = 0x11;

        [StructLayout(LayoutKind.Sequential)] private struct INPUT { public uint type; public InputUnion U; }
        [StructLayout(LayoutKind.Explicit)] private struct InputUnion { [FieldOffset(0)] public KEYBDINPUT ki; }
        [StructLayout(LayoutKind.Sequential)] private struct KEYBDINPUT { public ushort wVk; public ushort wScan; public uint dwFlags; public uint time; public IntPtr dwExtraInfo; }
        [StructLayout(LayoutKind.Sequential)] private struct GUITHREADINFO { public uint cbSize; public uint flags; public IntPtr hwndActive; public IntPtr hwndFocus; public IntPtr hwndCapture; public IntPtr hwndMenuOwner; public IntPtr hwndMoveSize; public IntPtr hwndCaret; public RECT rcCaret; }
        [StructLayout(LayoutKind.Sequential)] private struct RECT { public int left; public int top; public int right; public int bottom; }

        [DllImport("user32.dll", SetLastError = true)] private static extern uint SendInput(uint nInputs, INPUT[] pInputs, int cbSize);
        [DllImport("user32.dll")] private static extern IntPtr SendMessage(IntPtr hWnd, uint Msg, IntPtr wParam, IntPtr lParam);
        [DllImport("user32.dll")] private static extern bool GetGUIThreadInfo(uint idThread, ref GUITHREADINFO lpgui);
        [DllImport("user32.dll")] private static extern short GetAsyncKeyState(int vKey);
        private const int VK_LBUTTON = 0x01; // 左マウスボタン

        // キーリピート対策: 最後のキー操作時刻を記録
        private DateTime _lastHotkeyDownTime = DateTime.MinValue;
        private DateTime _lastHotkeyUpTime = DateTime.MinValue;
        private DateTime _recordingStartTime = DateTime.MinValue; // 録音開始時刻
        private DateTime _recordingStopTime = DateTime.MinValue;  // 録音停止時刻（クールダウン用）
        private const int HotkeyDebounceMs = 100; // 100ms以内のイベントは無視
        private const int KeyUpDelayMs = 500; // KEYUP後、この時間KEYDOWNが来なければ録音停止
        private const int CooldownAfterStopMs = 500; // 録音停止後のクールダウン（この時間内の KeyDown は無視）
        
        // 遅延録音停止用タイマー
        private System.Threading.Timer _stopRecordingTimer;
        private readonly object _stopTimerLock = new object();
        
        // マウスボタン監視用タイマー（音声入力ボタン用）
        private DispatcherTimer _mouseButtonWatchTimer;
        private bool _mouseButtonRecordingStarted = false;

        private void Window_PreviewKeyUp(object sender, System.Windows.Input.KeyEventArgs e)
        {
            // グローバルキーボードフックが有効な場合は、このイベントは無視
            // (グローバルフックで処理するため、競合を防ぐ)
            if (_keyboardHookHandle != IntPtr.Zero)
            {
                return;
            }
            
            // ホットキーに応じた判定
            bool isHotkeyUp = false;
            switch (_selectedHotkey)
            {
                case HotkeyType.Shift:
                    isHotkeyUp = (e.Key == Key.LeftShift || e.Key == Key.RightShift);
                    break;
                case HotkeyType.Pause:
                    isHotkeyUp = (e.Key == Key.Pause);
                    break;
                case HotkeyType.ScrollLock:
                    isHotkeyUp = (e.Key == Key.Scroll);
                    break;
            }

            if (isHotkeyUp)
            {
                // キーリピート対策: 直近のKeyUp/KeyDownから短時間内のイベントは無視
                var now = DateTime.Now;
                if ((now - _lastHotkeyUpTime).TotalMilliseconds < HotkeyDebounceMs)
                {
                    return; // デバウンス: 無視
                }
                _lastHotkeyUpTime = now;

                if (_isRecording)
                {
                    AppendLog("ホットキー離脱 → 録音停止要求");
                    StopRecordingAndTranscribe();
                }
                else if (_pendingFinalInference)
                {
                    AppendLog("ホットキー離脱時: 最終推論予約中 (完了後自動実行)");
                }
            }
        }

        // === 欠落した XAML イベントハンドラを復元 ===
        private void Window_PreviewKeyDown(object sender, System.Windows.Input.KeyEventArgs e)
        {
            // グローバルキーボードフックが有効な場合は、このイベントは無視
            // (グローバルフックで処理するため、競合を防ぐ)
            if (_keyboardHookHandle != IntPtr.Zero)
            {
                return;
            }
            
            // キーリピートを無視 (仮想マシン環境対策)
            if (e.IsRepeat)
            {
                return;
            }

            // ホットキーに応じた判定
            bool isHotkeyDown = false;
            switch (_selectedHotkey)
            {
                case HotkeyType.Shift:
                    isHotkeyDown = (e.Key == Key.LeftShift || e.Key == Key.RightShift);
                    break;
                case HotkeyType.Pause:
                    isHotkeyDown = (e.Key == Key.Pause);
                    break;
                case HotkeyType.ScrollLock:
                    isHotkeyDown = (e.Key == Key.Scroll);
                    break;
            }

            if (isHotkeyDown)
            {
                // キーリピート対策: 直近のKeyDownから短時間内のイベントは無視
                var now = DateTime.Now;
                if ((now - _lastHotkeyDownTime).TotalMilliseconds < HotkeyDebounceMs)
                {
                    return; // デバウンス: 無視
                }
                _lastHotkeyDownTime = now;

                if (_noAudioInputDevices)
                {
                    AppendLog("ホットキー録音開始要求を無視: マイクなし");
                    return;
                }
                if (IsInferenceRunning)
                {
                    AppendLog("ホットキー録音開始要求を待機: 推論中");
                    return;
                }
                if (!_isRecording)
                {
                    AppendLog("(PreviewKeyDown) ホットキー押下 → 録音開始");
                    StartRecording();
                }
            }
        }
        private void 音声入力ボタン_PreviewMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
#if DEBUG
            AppendLog($"[TRACE] MouseDown: Source={e.Source?.GetType().Name}, OriginalSource={e.OriginalSource?.GetType().Name}, Handled={e.Handled}");
#endif
            if (_noAudioInputDevices)
            {
                AppendLog("(MouseDown) マイクなし → 録音不可");
                System.Windows.MessageBox.Show("マイクが検出されていないため録音できません。", "録音エラー", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }
            if (IsInferenceRunning)
            {
                AppendLog("(MouseDown) 推論中のため録音開始不可");
                return;
            }
            if (!_isRecording)
            {
                AppendLog("(MouseDown) 音声入力ボタン押下 → 録音開始");
                _mouseButtonRecordingStarted = true;
                StartRecording();
                // マウスボタン監視タイマーを開始
                StartMouseButtonWatch();
            }
        }
        
        /// <summary>
        /// マウスボタン監視タイマーを開始
        /// StatusOverlayWindow の表示でマウスキャプチャが失われるため、
        /// GetAsyncKeyState でマウスボタンの状態を監視する
        /// </summary>
        private void StartMouseButtonWatch()
        {
            if (_mouseButtonWatchTimer == null)
            {
                _mouseButtonWatchTimer = new DispatcherTimer();
                _mouseButtonWatchTimer.Interval = TimeSpan.FromMilliseconds(50);
                _mouseButtonWatchTimer.Tick += MouseButtonWatchTimer_Tick;
            }
            _mouseButtonWatchTimer.Start();
#if DEBUG
            AppendLog("[TRACE] MouseButtonWatchTimer started");
#endif
        }
        
        /// <summary>
        /// マウスボタン監視タイマーを停止
        /// </summary>
        private void StopMouseButtonWatch()
        {
            if (_mouseButtonWatchTimer != null && _mouseButtonWatchTimer.IsEnabled)
            {
                _mouseButtonWatchTimer.Stop();
#if DEBUG
                AppendLog("[TRACE] MouseButtonWatchTimer stopped");
#endif
            }
            _mouseButtonRecordingStarted = false;
        }
        
        /// <summary>
        /// マウスボタン監視タイマーのTickイベント
        /// </summary>
        private void MouseButtonWatchTimer_Tick(object sender, EventArgs e)
        {
            // 左マウスボタンが押されていない場合
            short state = GetAsyncKeyState(VK_LBUTTON);
            bool isPressed = (state & 0x8000) != 0;
            
#if DEBUG
            // 毎回出すと煩雑なので、状態変化時のみログ出力（必要に応じてコメントアウト解除）
            // AppendLog($"[TRACE] MouseButtonWatch: isPressed={isPressed}, _isRecording={_isRecording}");
#endif
            
            if (!isPressed && _mouseButtonRecordingStarted && _isRecording)
            {
#if DEBUG
                AppendLog("(MouseButtonWatch) マウスボタン解放検出 → 録音停止");
#endif
                StopMouseButtonWatch();
                StopRecordingAndTranscribe();
            }
            else if (!_isRecording)
            {
                // 録音が他の理由で停止した場合はタイマーも停止
                StopMouseButtonWatch();
            }
        }
        
        private void 音声入力ボタン_LostMouseCapture(object sender, System.Windows.Input.MouseEventArgs e)
        {
#if DEBUG
            AppendLog($"[TRACE] LostMouseCapture: _isRecording={_isRecording}, sender={sender?.GetType().Name}");
#endif
            // マウスキャプチャ喪失は無視（タイマーで監視するため）
        }
        
        private void 音声入力ボタン_PreviewMouseLeftButtonUp(object sender, MouseButtonEventArgs e)
        {
#if DEBUG
            AppendLog($"[TRACE] MouseUp: Source={e.Source?.GetType().Name}, OriginalSource={e.OriginalSource?.GetType().Name}, Handled={e.Handled}, _isRecording={_isRecording}");
#endif
            // マウスキャプチャを解放（念のため）
            Mouse.Capture(null);
            
            // タイマー監視を停止
            StopMouseButtonWatch();
            
            if (_isRecording)
            {
                AppendLog("(MouseUp) 音声入力ボタン離脱 → 録音停止");
                StopRecordingAndTranscribe();
            }
        }
        private void 認識結果クリアボタン_Click(object sender, RoutedEventArgs e)
        {
            if (認識結果 != null)
            {
                認識結果.Text = string.Empty;
            }
            _lastStreamingText = string.Empty;
            AppendLog("認識結果クリア");
        }

        protected override async void OnClosed(EventArgs e)
        {
            base.OnClosed(e);
            
            // グローバルキーボードフックを先に解除
            ReleaseGlobalKeyboardHook();
            
            // マウスボタン監視タイマーを停止
            StopMouseButtonWatch();
            
            // 停止タイマーを破棄
            lock (_stopTimerLock)
            {
                if (_stopRecordingTimer != null)
                {
                    _stopRecordingTimer.Dispose();
                    _stopRecordingTimer = null;
                }
            }
            
            // 推論をキャンセル
            if (_streamingCts != null) 
            {
                _streamingCts.Cancel();
            }
            
            // 録音を停止
            if (_waveIn != null) 
            {
                try { _waveIn.StopRecording(); } catch { }
                _waveIn.Dispose();
            }
            
            // WhisperProcessor の安全な破棄（推論中の場合は DisposeAsync を使用）
            if (_whisperProcessor != null)
            {
                try
                {
                    // 推論中かどうかに関わらず DisposeAsync を使用
                    await _whisperProcessor.DisposeAsync();
                }
                catch (Exception ex)
                {
                    WriteToLogFile($"WhisperProcessor Dispose 例外: {ex.Message}");
                }
            }
            
            if (_waveformRenderTimer != null) _waveformRenderTimer.Stop();
            if (_modelLock != null) _modelLock.Dispose();
            if (_statusOverlay != null) _statusOverlay.Close();
        }
    }
}