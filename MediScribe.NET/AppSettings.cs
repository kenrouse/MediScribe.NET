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
        /// 選択中のモデルファイル名
        /// </summary>
        public string SelectedModel { get; set; } = "ggml-base.bin";
        
        /// <summary>
        /// Whisper.NET 優先ランタイム (auto, cuda, vulkan, openvino, cpu)
        /// </summary>
        public string PreferredRuntime { get; set; } = "auto";
        
        /// <summary>
        /// カスタムモデルのリスト
        /// </summary>
        public List<CustomModelInfo> CustomModels { get; set; } = new List<CustomModelInfo>();
        
        // === 標準モデル定義 ===
        
        /// <summary>
        /// 標準モデルの一覧
        /// </summary>
        public static readonly List<(string DisplayName, string FileName, string Url)> StandardModels = new List<(string, string, string)>
        {
            // 日本語医療特化モデル (kotoba-whisper-medical-ja)
            ("kotoba-whisper-v2 + DMiME (1.4GB)", "ggml-kotoba-whisper-medical-ja.bin", "https://huggingface.co/kenrouse/kotoba-whisper-medical-ja/resolve/main/ggml-kotoba-whisper-medical-ja.bin"),
            ("kotoba-whisper-v2 + DMiME Q8 (776MB)", "ggml-kotoba-whisper-medical-ja-q8_0.bin", "https://huggingface.co/kenrouse/kotoba-whisper-medical-ja/resolve/main/ggml-kotoba-whisper-medical-ja-q8_0.bin"),
            ("kotoba-whisper-v2 + DMiME Q5 (508MB)", "ggml-kotoba-whisper-medical-ja-q5_0.bin", "https://huggingface.co/kenrouse/kotoba-whisper-medical-ja/resolve/main/ggml-kotoba-whisper-medical-ja-q5_0.bin"),
            // 日本語医療特化モデル (whisper-small/medium)
            ("whisper + DMiME small (488MB)", "ggml-whisper-small-medical-ja.bin", "https://huggingface.co/kenrouse/whisper-small-medical-ja/resolve/main/ggml-whisper-small-medical-ja.bin"),
            ("whisper + DMiME small Q8 (264MB)", "ggml-whisper-small-medical-ja-q8_0.bin", "https://huggingface.co/kenrouse/whisper-small-medical-ja/resolve/main/ggml-whisper-small-medical-ja-q8_0.bin"),
            ("whisper + DMiME small Q5 (175MB)", "ggml-whisper-small-medical-ja-q5_0.bin", "https://huggingface.co/kenrouse/whisper-small-medical-ja/resolve/main/ggml-whisper-small-medical-ja-q5_0.bin"),
            ("whisper + DMiME medium (1.5GB)", "ggml-whisper-medium-medical-ja.bin", "https://huggingface.co/kenrouse/whisper-medium-medical-ja/resolve/main/ggml/ggml-whisper-medium-medical-ja.bin"),
            ("whisper + DMiME medium Q8 (823MB)", "ggml-whisper-medium-medical-ja-q8_0.bin", "https://huggingface.co/kenrouse/whisper-medium-medical-ja/resolve/main/ggml/ggml-whisper-medium-medical-ja-q8_0.bin"),
            ("whisper + DMiME medium Q5 (539MB)", "ggml-whisper-medium-medical-ja-q5_0.bin", "https://huggingface.co/kenrouse/whisper-medium-medical-ja/resolve/main/ggml/ggml-whisper-medium-medical-ja-q5_0.bin"),
            // 日本語特化モデル
            ("kotoba-whisper-v2.2 (1.5GB)", "kotoba-whisper-v2.2-ggml.bin", "https://huggingface.co/kenrouse/kotoba-whisper-v2.2-ggml/resolve/main/kotoba-whisper-v2.2-ggml.bin"),
            ("kotoba-whisper-v2.2 Q8 (818MB)", "kotoba-whisper-v2.2-ggml-q8_0.bin", "https://huggingface.co/kenrouse/kotoba-whisper-v2.2-ggml/resolve/main/kotoba-whisper-v2.2-ggml-q8_0.bin"),
            ("kotoba-whisper-v2.2 Q5 (538MB)", "kotoba-whisper-v2.2-ggml-q5_0.bin", "https://huggingface.co/kenrouse/kotoba-whisper-v2.2-ggml/resolve/main/kotoba-whisper-v2.2-ggml-q5_0.bin"),
            // Whisper 標準モデル
            ("whisper-small (488MB)", "ggml-small.bin", "https://huggingface.co/ggerganov/whisper.cpp/resolve/main/ggml-small.bin"),
            ("whisper-small Q8 (264MB)", "ggml-small-q8_0.bin", "https://huggingface.co/ggerganov/whisper.cpp/resolve/main/ggml-small-q8_0.bin"),
            ("whisper-small Q5 (190MB)", "ggml-small-q5_1.bin", "https://huggingface.co/ggerganov/whisper.cpp/resolve/main/ggml-small-q5_1.bin"),
            ("whisper-medium (1.5GB)", "ggml-medium.bin", "https://huggingface.co/ggerganov/whisper.cpp/resolve/main/ggml-medium.bin"),
            ("whisper-medium Q8 (823MB)", "ggml-medium-q8_0.bin", "https://huggingface.co/ggerganov/whisper.cpp/resolve/main/ggml-medium-q8_0.bin"),
            ("whisper-medium Q5 (539MB)", "ggml-medium-q5_0.bin", "https://huggingface.co/ggerganov/whisper.cpp/resolve/main/ggml-medium-q5_0.bin"),
            ("whisper-large-v3 (3.1GB)", "ggml-large-v3.bin", "https://huggingface.co/ggerganov/whisper.cpp/resolve/main/ggml-large-v3.bin"),
            ("whisper-large-v3 Q5 (1.1GB)", "ggml-large-v3-q5_0.bin", "https://huggingface.co/ggerganov/whisper.cpp/resolve/main/ggml-large-v3-q5_0.bin"),
            ("whisper-large-v3-turbo (1.6GB)", "ggml-large-v3-turbo.bin", "https://huggingface.co/ggerganov/whisper.cpp/resolve/main/ggml-large-v3-turbo.bin"),
            ("whisper-large-v3-turbo Q8 (874MB)", "ggml-large-v3-turbo-q8_0.bin", "https://huggingface.co/ggerganov/whisper.cpp/resolve/main/ggml-large-v3-turbo-q8_0.bin"),
            ("whisper-large-v3-turbo Q5 (574MB)", "ggml-large-v3-turbo-q5_0.bin", "https://huggingface.co/ggerganov/whisper.cpp/resolve/main/ggml-large-v3-turbo-q5_0.bin"),
        };
        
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
