using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace MediScribe.NET
{
    /// <summary>
    /// カスタムモデルの情報
    /// </summary>
    public class CustomModelInfo
    {
        /// <summary>
        /// 表示名
        /// </summary>
        public string DisplayName { get; set; }
        
        /// <summary>
        /// ファイル名
        /// </summary>
        public string FileName { get; set; }
        
        /// <summary>
        /// ソース種別 (file または url)
        /// </summary>
        public string Source { get; set; } = "file";
        
        /// <summary>
        /// ファイルパス (Source が file の場合)
        /// </summary>
        public string FilePath { get; set; }
        
        /// <summary>
        /// ダウンロード URL (Source が url の場合)
        /// </summary>
        public string Url { get; set; }

        /// <summary>
        /// 認識エンジン種別 ("vosk" / "sherpa-onnx")。既定は "vosk"。
        /// </summary>
        public string Engine { get; set; } = "vosk";
    }
    
    /// <summary>
    /// アプリケーション設定を管理するクラス
    /// </summary>
    public class AppSettings
    {
        private static readonly string SettingsDirectory = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "MediScribe.NET");
        
        private static readonly string SettingsFilePath = Path.Combine(SettingsDirectory, "settings.json");
        
        private static AppSettings _instance;
        private static readonly object _lock = new object();
        
        /// <summary>
        /// シングルトンインスタンス
        /// </summary>
        public static AppSettings Instance
        {
            get
            {
                if (_instance == null)
                {
                    lock (_lock)
                    {
                        if (_instance == null)
                        {
                            _instance = Load();
                        }
                    }
                }
                return _instance;
            }
        }
        
        // === 設定項目 ===
        
        /// <summary>
        /// ログ自動スクロール有効
        /// </summary>
        public bool LogAutoScrollEnabled { get; set; } = true;
        
        /// <summary>
        /// ホットキー種別 (Shift, Pause, ScrollLock)
        /// </summary>
        public string HotkeyType { get; set; } = "Pause";
        
        /// <summary>
        /// 選択中のモデルフォルダ名
        /// </summary>
        public string SelectedModel { get; set; } = "vosk-model-small-ja-0.22";
        
        /// <summary>
        /// カスタムモデルのリスト
        /// </summary>
        public List<CustomModelInfo> CustomModels { get; set; } = new List<CustomModelInfo>();
        
        // === 標準モデル定義 ===
        
        /// <summary>
        /// 標準モデルの一覧
        /// </summary>
        public static readonly List<(string DisplayName, string FileName, string Url, string Engine)> StandardModels = new List<(string, string, string, string)>
        {
            // Vosk 日本語モデル
            ("Vosk 日本語 Small (48MB)", "vosk-model-small-ja-0.22", "https://alphacephei.com/vosk/models/vosk-model-small-ja-0.22.zip", "vosk"),
            ("Vosk 日本語 Large (1GB)", "vosk-model-ja-0.22", "https://alphacephei.com/vosk/models/vosk-model-ja-0.22.zip", "vosk"),
            // 医療用ファインチューニングモデル
            ("Vosk 日本語 Medical (1.7GB)", "vosk-model-ja-medical", "https://huggingface.co/kenrouse/vosk-model-ja-medical/resolve/main/vosk-model-ja-medical.zip", "vosk"),
            // sherpa-onnx (Next-gen Kaldi) ベース ReazonSpeech-k2-v2
            ("ReazonSpeech-k2-v2 (sherpa-onnx, ~600MB)", "sherpa-onnx-zipformer-ja-reazonspeech-2024-08-01",
             "https://github.com/k2-fsa/sherpa-onnx/releases/download/asr-models/sherpa-onnx-zipformer-ja-reazonspeech-2024-08-01.tar.bz2",
             "sherpa-onnx"),
            // sherpa-onnx (NeMo CTC) ベース、NVIDIA Parakeet を ReazonSpeech v2 (35k 時間) で学習
            ("Parakeet TDT-CTC ja (sherpa-onnx NeMo, ~625MB)", "sherpa-onnx-nemo-parakeet-tdt_ctc-0.6b-ja-35000-int8",
             "https://github.com/k2-fsa/sherpa-onnx/releases/download/asr-models/sherpa-onnx-nemo-parakeet-tdt_ctc-0.6b-ja-35000-int8.tar.bz2",
             "sherpa-onnx"),
            // Whisper (性能比較用)
            ("Whisper small (ggml, ~466MB)", "ggml-small",
             "https://huggingface.co/ggerganov/whisper.cpp/resolve/main/ggml-small.bin", "whisper"),
            ("Whisper medium (ggml, ~1.5GB)", "ggml-medium",
             "https://huggingface.co/ggerganov/whisper.cpp/resolve/main/ggml-medium.bin", "whisper"),
            ("Whisper large-v3 (ggml, ~3GB)", "ggml-large-v3",
             "https://huggingface.co/ggerganov/whisper.cpp/resolve/main/ggml-large-v3.bin", "whisper"),
            ("Kotoba-Whisper v2.0 (ggml, ~1.5GB)", "ggml-kotoba-whisper-v2.0",
             "https://huggingface.co/kotoba-tech/kotoba-whisper-v2.0-ggml/resolve/main/ggml-kotoba-whisper-v2.0.bin", "whisper"),
        };

        /// <summary>
        /// 指定されたモデル ファイル名 (= フォルダ名) から認識エンジン種別を解決する。
        /// 見つからない場合は "vosk" を返す（後方互換）。
        /// </summary>
        public static string ResolveEngine(string fileName)
        {
            if (string.IsNullOrEmpty(fileName)) return "vosk";
            foreach (var m in StandardModels)
            {
                if (string.Equals(m.FileName, fileName, StringComparison.OrdinalIgnoreCase))
                    return string.IsNullOrEmpty(m.Engine) ? "vosk" : m.Engine;
            }
            var custom = Instance.CustomModels.Find(c =>
                string.Equals(c.FileName, fileName, StringComparison.OrdinalIgnoreCase));
            return string.IsNullOrEmpty(custom?.Engine) ? "vosk" : custom.Engine;
        }
        
        // === メソッド ===
        
        /// <summary>
        /// 設定をファイルから読み込む
        /// </summary>
        private static AppSettings Load()
        {
            try
            {
                if (File.Exists(SettingsFilePath))
                {
                    string json = File.ReadAllText(SettingsFilePath);
                    var settings = JsonSerializer.Deserialize<AppSettings>(json);
                    if (settings != null)
                    {
                        return settings;
                    }
                }
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"設定読み込みエラー: {ex.Message}");
            }
            
            // デフォルト設定を返す
            return new AppSettings();
        }
        
        /// <summary>
        /// 設定をファイルに保存する
        /// </summary>
        public void Save()
        {
            try
            {
                if (!Directory.Exists(SettingsDirectory))
                {
                    Directory.CreateDirectory(SettingsDirectory);
                }
                
                var options = new JsonSerializerOptions
                {
                    WriteIndented = true
                };
                string json = JsonSerializer.Serialize(this, options);
                File.WriteAllText(SettingsFilePath, json);
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"設定保存エラー: {ex.Message}");
            }
        }
        
        /// <summary>
        /// 設定を更新して保存
        /// </summary>
        public void Update(Action<AppSettings> updateAction)
        {
            lock (_lock)
            {
                updateAction(this);
                Save();
            }
        }
    }
}
