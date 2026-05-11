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
using Vosk;
using MediScribe.NET.Recognizers;
using System.Net.Http;
using System.Security.Cryptography;
using System.IO.Compression;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Threading;
using System.Windows.Controls;
using System.Diagnostics;
using System.Collections.Concurrent;
using System.Runtime.InteropServices;
using System.Windows.Forms; // 追加: System.Windows.Forms 名前空間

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

        // 認識エンジン (Vosk / sherpa-onnx を抽象化)
        private ISpeechRecognizer _recognizer;
        private readonly object _voskLock = new object(); // 認識エンジン呼び出しの直列化用 (旧名維持)
        private string _currentEngine = "vosk"; // "vosk" or "sherpa-onnx"
        private bool _modelLoaded;
        private string _currentModelFileName;
        private string _currentModelUrl;
        private string _modelPath;
        private bool _isCustomLocalModel; // カスタムモデル（フォルダソース）フラグ
        private static readonly HttpClient _httpClient = new HttpClient();
        private readonly SemaphoreSlim _modelLock = new SemaphoreSlim(1, 1);
        private Task _currentDownloadTask;
        private string _lastDownloadedFile;


        // === 追加: ストリーミング用構造 ===
        private bool _streamingActive; // フラグ
        private Stopwatch _recordingSw = new Stopwatch();
        private int _confirmedTextLength; // 確定済みテキストの長さ（部分結果表示用）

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
        private bool IsInferenceRunning => _pendingFinalInference; // 最終推論待ち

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

                // 認識エンジンをリセット（新しいセッション用）
                if (_recognizer != null)
                {
                    try { _recognizer.Reset(); } catch (Exception exReset) { AppendLog("Recognizer Reset 例外: " + exReset.Message); }
                }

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
            if (音声入力ボタン != null) 音声入力ボタン.IsEnabled = false;
            _sessionOriginalLength = 認識結果?.Text?.Length ?? 0;
            _lastAutoSentLength = _sessionOriginalLength;
            AppendLog("録音開始");

            // オーバーレイ表示: 音声入力中
            ShowStatusOverlay(StatusOverlayWindow.StatusType.Recording);

            _pendingFinalInference = false;
            _streamingActive = true;
            _confirmedTextLength = 認識結果?.Text?.Length ?? 0;
        }

        private void StopRecordingAndTranscribe()
        {
            if (!_isRecording) return;
            _streamingActive = false; // DataAvailable コールバックを先に停止
            _waveIn.StopRecording();
            _isRecording = false;
            RootGrid.Background = _transcribingBackground;
            if (音声入力ボタン != null) 音声入力ボタン.IsEnabled = false;
            AppendLog("録音停止 → 最終認識結果取得");
            
            // オーバーレイ更新: 推論中
            ShowStatusOverlay(StatusOverlayWindow.StatusType.Transcribing);
            
            // 認識エンジンの最終結果を取得
            Task.Run(() =>
            {
                try
                {
                    lock (_voskLock)
                    {
                        if (_recognizer != null)
                        {
                            string finalText = _recognizer.Finalize();
                            Dispatcher.Invoke(() =>
                            {
                                string current = 認識結果.Text ?? string.Empty;
                                string confirmed = current.Substring(0, Math.Min(_confirmedTextLength, current.Length));
                                認識結果.Text = string.IsNullOrWhiteSpace(finalText)
                                    ? confirmed
                                    : confirmed + finalText;
                                _confirmedTextLength = 認識結果.Text.Length;
                                認識結果.ScrollToEnd();
                            });
                        }
                    }
                    
                    // 録音時間の統計
                    double recordingSeconds = _recordingSw.Elapsed.TotalSeconds;
                    AppendLog($"認識完了: 録音時間={recordingSeconds:F2}秒");
                    
                    if (_autoSendEnabled)
                    {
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
                catch (Exception ex)
                {
                    AppendLog("最終認識エラー: " + ex.Message);
                }
                finally
                {
                    _pendingFinalInference = false;
                    Dispatcher.Invoke(() =>
                    {
                        RootGrid.Background = _normalBackground;
                        if (!_noAudioInputDevices && _modelLoaded && 音声入力ボタン != null) 音声入力ボタン.IsEnabled = true;
                        HideStatusOverlay();
                    });
                }
            });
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
            
            return null;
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
            if (!string.IsNullOrEmpty(customFilePath) && Directory.Exists(customFilePath))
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

            // リアルタイム認識: PCM バイトを抽象エンジンに渡す
            if (_streamingActive && _recognizer != null && _recognizer.IsLoaded)
            {
                byte[] pcmChunk = new byte[e.BytesRecorded];
                Array.Copy(e.Buffer, pcmChunk, e.BytesRecorded);

                lock (_voskLock)
                {
                    if (!_streamingActive || _recognizer == null) return;

                    string finalizedSegment;
                    string partialText;
                    bool gotFinal = _recognizer.AcceptWaveform(pcmChunk, pcmChunk.Length, out finalizedSegment, out partialText);

                    if (gotFinal && !string.IsNullOrWhiteSpace(finalizedSegment))
                    {
                        Dispatcher.Invoke(() =>
                        {
                            string current = 認識結果.Text ?? string.Empty;
                            string confirmed = current.Substring(0, Math.Min(_confirmedTextLength, current.Length));
                            認識結果.Text = confirmed + finalizedSegment;
                            _confirmedTextLength = 認識結果.Text.Length;
                            認識結果.ScrollToEnd();
                            // オーバーレイはクリアせず、確定したテキストをそのまま表示し続ける
                            // (次の partial decode が出るまでのその間、疑似ストリーミング表示を維持)
                            _statusOverlay?.UpdateDetail(finalizedSegment);
                        });
                    }
                    else
                    {
                        Dispatcher.Invoke(() =>
                        {
                            string current = 認識結果.Text ?? string.Empty;
                            string confirmed = current.Substring(0, Math.Min(_confirmedTextLength, current.Length));
                            認識結果.Text = string.IsNullOrEmpty(partialText)
                                ? confirmed
                                : confirmed + partialText;
                            認識結果.ScrollToEnd();
                            _statusOverlay?.UpdateDetail(string.IsNullOrEmpty(partialText) ? "" : partialText);
                        });
                    }
                }
            }
        }
        
        /// <summary>
        /// Vosk の Result() JSON から認識テキストを抽出
        /// 形式: {"text" : "認識されたテキスト"}
        /// </summary>
        private string ExtractVoskText(string json)
        {
            try
            {
                if (string.IsNullOrEmpty(json)) return string.Empty;
                using (var doc = System.Text.Json.JsonDocument.Parse(json))
                {
                    if (doc.RootElement.TryGetProperty("text", out var textElement))
                    {
                        string text = textElement.GetString() ?? string.Empty;
                        return text.Replace(" ", "").Replace("　", "");
                    }
                }
            }
            catch { }
            return string.Empty;
        }
        
        /// <summary>
        /// Vosk の PartialResult() JSON から部分テキストを抽出
        /// 形式: {"partial" : "部分テキスト"}
        /// </summary>
        private string ExtractVoskPartialText(string json)
        {
            try
            {
                if (string.IsNullOrEmpty(json)) return string.Empty;
                using (var doc = System.Text.Json.JsonDocument.Parse(json))
                {
                    if (doc.RootElement.TryGetProperty("partial", out var partialElement))
                    {
                        return partialElement.GetString() ?? string.Empty;
                    }
                }
            }
            catch { }
            return string.Empty;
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
                _currentEngine = AppSettings.ResolveEngine(_currentModelFileName);
                AppendLog("モデル初期化シーケンス開始 (engine=" + _currentEngine + ")");
                await EnsureModelFileAsync().ConfigureAwait(false);
                if (string.Equals(_currentEngine, "sherpa-onnx", StringComparison.OrdinalIgnoreCase)
                    || string.Equals(_currentEngine, "whisper", StringComparison.OrdinalIgnoreCase))
                {
                    await EnsureSileroVadAsync().ConfigureAwait(false);
                }
                await LoadRecognizerAsync().ConfigureAwait(false);
            }
            finally
            {
                HideBusy();
                _modelLock.Release();
            }
        }

        private async Task LoadRecognizerAsync()
        {
            try
            {
                AppendLog(_currentEngine + " モデルロード開始...");
                if (!Directory.Exists(_modelPath))
                {
                    AppendLog("モデルフォルダが存在しません: " + _modelPath);
                    return;
                }

                App.LogMessage($"Recognizer ロード開始: Engine={_currentEngine} Model={_currentModelFileName}");

                // 既存の Recognizer を破棄
                if (_recognizer != null)
                {
                    try { _recognizer.Dispose(); } catch { }
                    _recognizer = null;
                }

                ISpeechRecognizer newRecognizer = null;
                await Task.Run(() =>
                {
                    if (string.Equals(_currentEngine, "sherpa-onnx", StringComparison.OrdinalIgnoreCase))
                    {
                        newRecognizer = new SherpaOnnxSpeechRecognizer(_modelPath);
                    }
                    else if (string.Equals(_currentEngine, "whisper", StringComparison.OrdinalIgnoreCase))
                    {
                        newRecognizer = new WhisperSpeechRecognizer(_modelPath);
                    }
                    else
                    {
                        newRecognizer = new VoskSpeechRecognizer(_modelPath, 16000.0f);
                    }
                }).ConfigureAwait(false);

                _recognizer = newRecognizer;
                _modelLoaded = _recognizer != null && _recognizer.IsLoaded;

                AppendLog($"{_currentEngine} Recognizer 作成成功");
                App.LogMessage($"{_currentEngine} Recognizer 作成成功");

                Dispatcher.Invoke(() => {
                    if (ModelStatusText != null)
                    {
                        ModelStatusText.Text = $"ロード済 ({_currentModelFileName})";
                    }
                    RootGrid.Background = new SolidColorBrush(Colors.White);
                    _normalBackground = (SolidColorBrush)RootGrid.Background;
                    if (音声入力ボタン != null) 音声入力ボタン.IsEnabled = true;
                });
                AppendLog("モデルロード完了: " + _currentModelFileName);
            }
            catch (Exception ex)
            {
                _modelLoaded = false;
                var errorMsg = $"モデルロード失敗 ({_currentEngine}): {ex.GetType().Name} - {ex.Message}";
                if (ex.InnerException != null)
                {
                    errorMsg += $"\nInnerException: {ex.InnerException.GetType().Name} - {ex.InnerException.Message}";
                }
                errorMsg += $"\nStackTrace: {ex.StackTrace}";
                AppendLog(errorMsg);

                Dispatcher.Invoke(() => {
                    RootGrid.Background = _loadingBackground;
                    if (音声入力ボタン != null) 音声入力ボタン.IsEnabled = false;
                    if (ModelStatusText != null) ModelStatusText.Text = "ロード失敗";
                });
            }
        }

        private async Task EnsureModelFileAsync()
        {
            // カスタムローカルモデルの場合はダウンロード処理をスキップ
            if (_isCustomLocalModel)
            {
                AppendLog("カスタムローカルモデル → ダウンロード処理スキップ");
                return;
            }
            
            if (string.IsNullOrEmpty(_currentModelUrl))
            {
                AppendLog("ダウンロード URL が未設定です");
                return;
            }
            
            // ディレクトリ存在保証
            try { Directory.CreateDirectory(_modelStorageRoot); } catch { }

            // Vosk モデルはフォルダ構成 — フォルダが存在すればダウンロード不要
            if (Directory.Exists(_modelPath))
            {
                AppendLog("既存モデルフォルダ検出 → 再取得不要: " + _modelPath);
                return;
            }
            
            AppendLog("モデルフォルダ未検出 → ダウンロード");

            if (_currentDownloadTask == null || _currentDownloadTask.IsCompleted)
            {
                _currentDownloadTask = DownloadAndExtractModelAsync();
            }
            await _currentDownloadTask.ConfigureAwait(false);
            _lastDownloadedFile = _modelPath;
        }

        private async Task DownloadAndExtractModelAsync()
        {
            string url = _currentModelUrl ?? string.Empty;
            bool isTarBz2 = url.EndsWith(".tar.bz2", StringComparison.OrdinalIgnoreCase)
                         || url.EndsWith(".tbz2", StringComparison.OrdinalIgnoreCase);
            bool isBin = url.EndsWith(".bin", StringComparison.OrdinalIgnoreCase);
            string archivePath;
            if (isBin)
            {
                // Whisper: _modelPath フォルダ直下に .bin を配置
                try { Directory.CreateDirectory(_modelPath); } catch { }
                archivePath = System.IO.Path.Combine(_modelPath, _currentModelFileName + ".bin");
            }
            else
            {
                archivePath = _modelPath + (isTarBz2 ? ".tar.bz2" : ".zip");
            }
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
                    using (var dst = new FileStream(archivePath, FileMode.Create, FileAccess.Write, FileShare.None))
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

                    if (isBin)
                    {
                        AppendLog("Whisper .bin ダウンロード完了 → " + archivePath);
                    }
                    else
                    {
                        AppendLog((isTarBz2 ? "tar.bz2" : "ZIP") + " 展開開始: " + archivePath);
                        ShowBusy("モデル展開中", "アーカイブを展開しています...");
                        await Task.Run(() =>
                        {
                            if (isTarBz2)
                            {
                                ExtractTarBz2(archivePath, _modelStorageRoot);
                            }
                            else
                            {
                                System.IO.Compression.ZipFile.ExtractToDirectory(archivePath, _modelStorageRoot);
                            }
                        }).ConfigureAwait(false);
                        AppendLog("展開完了 → " + _modelPath);
                        try { File.Delete(archivePath); } catch { }
                    }

                    AppendLog("モデルダウンロード完了: " + _currentModelFileName);
                }
            }
            catch (Exception ex)
            {
                AppendLog("モデルダウンロード例外: " + ex.Message);
                if (!isBin)
                {
                    try { if (File.Exists(archivePath)) File.Delete(archivePath); } catch { }
                }
            }
            finally
            {
                HideBusy();
            }
        }

        /// <summary>
        /// .tar.bz2 アーカイブを SharpCompress で展開する。
        /// ReaderFactory を使うことで bz2/gz/xz 等のラッパー差分を吸収する。
        /// </summary>
        private static void ExtractTarBz2(string archivePath, string destinationDir)
        {
            var options = new SharpCompress.Common.ExtractionOptions
            {
                ExtractFullPath = true,
                Overwrite = true
            };
            using (var fs = File.OpenRead(archivePath))
            using (var reader = SharpCompress.Readers.ReaderFactory.OpenReader(fs))
            {
                while (reader.MoveToNextEntry())
                {
                    if (!reader.Entry.IsDirectory)
                    {
                        SharpCompress.Readers.IReaderExtensions.WriteEntryToDirectory(reader, destinationDir, options);
                    }
                }
            }
        }

        /// <summary>
        /// silero_vad.onnx が無ければ取得する (sherpa-onnx エンジン用)。
        /// 配置先: %LOCALAPPDATA%\MediScribe.NET\silero_vad.onnx
        /// </summary>
        private async Task EnsureSileroVadAsync()
        {
            string vadDir = System.IO.Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "MediScribe.NET");
            string vadPath = System.IO.Path.Combine(vadDir, "silero_vad.onnx");
            if (File.Exists(vadPath)) return;

            try { Directory.CreateDirectory(vadDir); } catch { }

            const string vadUrl = "https://github.com/k2-fsa/sherpa-onnx/releases/download/asr-models/silero_vad.onnx";
            AppendLog("silero_vad.onnx を取得中: " + vadUrl);
            ShowBusy("VAD モデル取得中", "silero_vad.onnx をダウンロードしています...");
            try
            {
                using (var response = await _httpClient.GetAsync(vadUrl, HttpCompletionOption.ResponseHeadersRead).ConfigureAwait(false))
                {
                    if (!response.IsSuccessStatusCode)
                    {
                        AppendLog("silero_vad.onnx 取得失敗: HTTP " + (int)response.StatusCode);
                        return;
                    }
                    using (var src = await response.Content.ReadAsStreamAsync().ConfigureAwait(false))
                    using (var dst = new FileStream(vadPath, FileMode.Create, FileAccess.Write, FileShare.None))
                    {
                        await src.CopyToAsync(dst).ConfigureAwait(false);
                    }
                }
                AppendLog("silero_vad.onnx 取得完了: " + vadPath);
            }
            catch (Exception ex)
            {
                AppendLog("silero_vad.onnx 取得例外: " + ex.Message);
                try { if (File.Exists(vadPath)) File.Delete(vadPath); } catch { }
            }
            finally
            {
                HideBusy();
            }
        }
        #endregion

        // 削除: 入力修正ボタン_Click (MedicalTextCorrector 機能不要)
        // private void 入力修正ボタン_Click(object sender, RoutedEventArgs e) { }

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
            AppendLog("認識結果クリア");
        }

        protected override void OnClosed(EventArgs e)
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
            
            // 録音を停止
            if (_waveIn != null) 
            {
                try { _waveIn.StopRecording(); } catch { }
                _waveIn.Dispose();
            }
            
            // 認識エンジンの破棄
            if (_recognizer != null)
            {
                try { _recognizer.Dispose(); }
                catch (Exception ex)
                {
                    WriteToLogFile($"Recognizer Dispose 例外: {ex.Message}");
                }
                _recognizer = null;
            }
            
            if (_waveformRenderTimer != null) _waveformRenderTimer.Stop();
            if (_modelLock != null) _modelLock.Dispose();
            if (_statusOverlay != null) _statusOverlay.Close();
        }
    }
}