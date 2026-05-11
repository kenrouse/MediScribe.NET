using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using SherpaOnnx;
using Whisper.net;

namespace MediScribe.NET.Recognizers
{
    /// <summary>
    /// Whisper.net (ggml モデル) ベースの ASR 実装。性能比較用。
    ///
    /// ハイブリッド方式 (sherpa-onnx 実装と同パターン):
    /// - VAD (Silero) で発話セグメントを検出 → Whisper で確定 decode
    /// - 発話中の累積波形を一定間隔ごとに再 decode して partial 表示
    ///
    /// モデル: 単一の ggml-*.bin ファイル。<see cref="Models.MediScribe.NET\Models\<fileName>\<fileName>.bin"/>
    /// 形式で保存される想定 (フォルダ直下の最初の .bin を使用)。
    /// </summary>
    public sealed class WhisperSpeechRecognizer : ISpeechRecognizer
    {
        private const int SampleRate = 16000;
        private const int PartialDecodeIntervalMs = 800;
        private const float PartialBufferMaxSec = 12.0f;
        private const string Language = "ja";

        private readonly object _lock = new object();
        private WhisperFactory _factory;
        private WhisperProcessor _processor;
        private VoiceActivityDetector _vad;
        private bool _disposed;

        private readonly List<float> _partialBuffer = new List<float>(SampleRate * 8);
        private readonly Stopwatch _partialClock = new Stopwatch();
        private string _lastPartialText = string.Empty;

        public string EngineId => "whisper";
        public bool IsLoaded => _processor != null && _vad != null;

        /// <summary>
        /// モデルフォルダ (ggml-*.bin を含む) を指定して初期化。
        /// </summary>
        public WhisperSpeechRecognizer(string modelFolderOrFilePath, string vadModelPath = null)
        {
            if (string.IsNullOrWhiteSpace(modelFolderOrFilePath))
                throw new ArgumentException("modelFolderOrFilePath is required", nameof(modelFolderOrFilePath));

            string ggmlPath = ResolveGgmlPath(modelFolderOrFilePath);
            if (ggmlPath == null)
                throw new FileNotFoundException(
                    "Whisper ggml モデルファイル (*.bin) が見つかりません: " + modelFolderOrFilePath);

            string folder = File.Exists(modelFolderOrFilePath)
                ? Path.GetDirectoryName(modelFolderOrFilePath)
                : modelFolderOrFilePath;
            string vadPath = ResolveVadModelPath(vadModelPath, folder);
            if (vadPath == null)
                throw new FileNotFoundException(
                    "silero_vad.onnx が見つかりません。sherpa-onnx と同様に %LOCALAPPDATA%\\MediScribe.NET\\silero_vad.onnx に配置してください。");

            _factory = WhisperFactory.FromPath(ggmlPath);
            _processor = _factory.CreateBuilder()
                .WithLanguage(Language)
                .WithNoContext()
                .Build();

            var vadCfg = new VadModelConfig();
            vadCfg.SileroVad.Model              = vadPath;
            vadCfg.SileroVad.Threshold          = 0.5f;
            vadCfg.SileroVad.MinSilenceDuration = 0.5f;
            vadCfg.SileroVad.MinSpeechDuration  = 0.25f;
            vadCfg.SileroVad.MaxSpeechDuration  = 20.0f;
            vadCfg.SileroVad.WindowSize         = 512;
            vadCfg.SampleRate                   = SampleRate;
            vadCfg.NumThreads                   = 1;
            vadCfg.Provider                     = "cpu";
            vadCfg.Debug                        = 0;
            _vad = new VoiceActivityDetector(vadCfg, 30.0f);
        }

        public bool AcceptWaveform(byte[] pcm, int length, out string finalizedSegment, out string partialText)
        {
            finalizedSegment = string.Empty;
            partialText = string.Empty;
            if (_disposed || _vad == null || _processor == null || pcm == null || length <= 0)
                return false;

            float[] samples = PcmBytesToFloat(pcm, length);

            lock (_lock)
            {
                _vad.AcceptWaveform(samples);
                bool speaking = _vad.IsSpeechDetected();

                if (speaking)
                {
                    _partialBuffer.AddRange(samples);
                    int maxSamples = (int)(PartialBufferMaxSec * SampleRate);
                    if (_partialBuffer.Count > maxSamples)
                        _partialBuffer.RemoveRange(0, _partialBuffer.Count - maxSamples);
                }
                else
                {
                    // 無音区間でも直近の partial テキストは保持 (確定が Pop されるまで表示)
                    _partialBuffer.Clear();
                }

                var sb = new StringBuilder();
                bool hadFinal = false;
                while (!_vad.IsEmpty())
                {
                    var seg = _vad.Front();
                    _vad.Pop();
                    string text = DecodeSegment(seg.Samples);
                    if (!string.IsNullOrWhiteSpace(text))
                    {
                        if (sb.Length > 0) sb.Append(' ');
                        sb.Append(text);
                    }
                    hadFinal = true;
                }

                if (hadFinal)
                {
                    _partialBuffer.Clear();
                    finalizedSegment = sb.ToString();
                    // 確定後も次の partial decode が出るまで overlay に確定テキストを表示させる
                    _lastPartialText = finalizedSegment;
                }

                if (speaking && _partialBuffer.Count >= SampleRate / 2)
                {
                    if (!_partialClock.IsRunning || _partialClock.ElapsedMilliseconds >= PartialDecodeIntervalMs)
                    {
                        float[] snapshot = _partialBuffer.ToArray();
                        string text = DecodeSegment(snapshot);
                        if (!string.IsNullOrWhiteSpace(text))
                            _lastPartialText = text;
                        _partialClock.Restart();
                    }
                }

                if (finalizedSegment.Length == 0)
                {
                    partialText = _lastPartialText;
                }

                return finalizedSegment.Length > 0;
            }
        }

        public string Finalize()
        {
            if (_disposed || _vad == null || _processor == null) return string.Empty;
            lock (_lock)
            {
                _vad.Flush();
                var sb = new StringBuilder();
                while (!_vad.IsEmpty())
                {
                    var seg = _vad.Front();
                    _vad.Pop();
                    string text = DecodeSegment(seg.Samples);
                    if (!string.IsNullOrWhiteSpace(text))
                    {
                        if (sb.Length > 0) sb.Append(' ');
                        sb.Append(text);
                    }
                }

                if (sb.Length == 0 && _partialBuffer.Count > SampleRate / 2)
                {
                    string text = DecodeSegment(_partialBuffer.ToArray());
                    if (!string.IsNullOrWhiteSpace(text)) sb.Append(text);
                }

                _partialBuffer.Clear();
                _lastPartialText = string.Empty;
                return sb.ToString();
            }
        }

        public void Reset()
        {
            if (_disposed) return;
            lock (_lock)
            {
                try { _vad?.Reset(); } catch { }
                _partialBuffer.Clear();
                _lastPartialText = string.Empty;
                _partialClock.Reset();
            }
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            lock (_lock)
            {
                try { _vad?.Dispose(); } catch { }
                try { _processor?.Dispose(); } catch { }
                try { _factory?.Dispose(); } catch { }
                _vad = null;
                _processor = null;
                _factory = null;
            }
        }

        // ---------- helpers ----------

        private string DecodeSegment(float[] samples)
        {
            if (samples == null || samples.Length == 0) return string.Empty;
            try
            {
                var sb = new StringBuilder();
                var asyncEnum = _processor.ProcessAsync(samples).GetAsyncEnumerator();
                try
                {
                    while (asyncEnum.MoveNextAsync().AsTask().GetAwaiter().GetResult())
                    {
                        var seg = asyncEnum.Current;
                        if (!string.IsNullOrEmpty(seg.Text))
                            sb.Append(seg.Text);
                    }
                }
                finally
                {
                    asyncEnum.DisposeAsync().AsTask().GetAwaiter().GetResult();
                }
                return sb.ToString().Trim();
            }
            catch
            {
                return string.Empty;
            }
        }

        private static float[] PcmBytesToFloat(byte[] pcm, int length)
        {
            int n = length / 2;
            var f = new float[n];
            for (int i = 0; i < n; i++)
            {
                short s = (short)(pcm[i * 2] | (pcm[i * 2 + 1] << 8));
                f[i] = s / 32768f;
            }
            return f;
        }

        /// <summary>
        /// 入力パスがファイルなら直接、フォルダなら直下の最初の *.bin を返す。
        /// </summary>
        private static string ResolveGgmlPath(string pathOrFolder)
        {
            if (File.Exists(pathOrFolder)) return pathOrFolder;
            if (!Directory.Exists(pathOrFolder)) return null;
            return Directory.EnumerateFiles(pathOrFolder, "*.bin", SearchOption.TopDirectoryOnly)
                .OrderBy(p => p.Length)
                .FirstOrDefault();
        }

        private static string ResolveVadModelPath(string explicitPath, string modelFolder)
        {
            if (!string.IsNullOrEmpty(explicitPath) && File.Exists(explicitPath))
                return explicitPath;

            var candidates = new List<string>
            {
                Path.Combine(modelFolder, "silero_vad.onnx"),
                Path.Combine(Directory.GetParent(modelFolder)?.FullName ?? modelFolder, "silero_vad.onnx"),
                Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "silero_vad.onnx"),
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                             "MediScribe.NET", "silero_vad.onnx"),
            };
            return candidates.FirstOrDefault(File.Exists);
        }
    }
}
