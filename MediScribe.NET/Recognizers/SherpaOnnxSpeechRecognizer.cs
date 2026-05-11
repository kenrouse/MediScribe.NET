using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using SherpaOnnx;

namespace MediScribe.NET.Recognizers
{
    /// <summary>
    /// sherpa-onnx (Next-gen Kaldi / k2) ベースの ASR 実装。
    /// ReazonSpeech-k2-v2 等のオフライン Zipformer Transducer モデルを Silero VAD で
    /// 区切りながら準リアルタイムに認識する。
    ///
    /// ハイブリッド方式:
    /// - 確定セグメント: VAD が区切った発話単位を <see cref="OfflineRecognizer"/> で decode
    /// - partial 表示  : 発話中の累積波形を一定間隔 (PartialDecodeIntervalMs) で再 decode して上書き
    ///
    /// 想定モデル構成 (フォルダ直下):
    ///   encoder*.onnx / decoder*.onnx / joiner*.onnx / tokens.txt
    ///   silero_vad.onnx (同梱無ければ親フォルダ / カレント / 実行ファイル隣を探索)
    /// </summary>
    public sealed class SherpaOnnxSpeechRecognizer : ISpeechRecognizer
    {
        private const int SampleRate = 16000;

        /// <summary>partial 再 decode の最小間隔 (ms)。</summary>
        private const int PartialDecodeIntervalMs = 600;

        /// <summary>partial 用バッファの最大長 (秒)。これを超えたら古い部分を切り捨て。</summary>
        private const float PartialBufferMaxSec = 12.0f;

        private readonly object _lock = new object();
        private OfflineRecognizer _recognizer;
        private VoiceActivityDetector _vad;
        private bool _disposed;

        // partial 用ローリングバッファ
        private readonly List<float> _partialBuffer = new List<float>(SampleRate * 8);
        private readonly Stopwatch _partialClock = new Stopwatch();
        private string _lastPartialText = string.Empty;

        public string EngineId => "sherpa-onnx";
        public bool IsLoaded => _recognizer != null && _vad != null;

        /// <summary>
        /// モデルフォルダを指定して初期化する。
        /// 以下を自動判別:
        /// - Transducer (encoder/decoder/joiner + tokens.txt) … 例: ReazonSpeech-k2-v2
        /// - NeMo CTC   (model.onnx 1 ファイル + tokens.txt) … 例: ReazonSpeech-NeMo-v2
        /// </summary>
        public SherpaOnnxSpeechRecognizer(string modelFolderPath, string vadModelPath = null, int numThreads = 2)
        {
            if (string.IsNullOrWhiteSpace(modelFolderPath) || !Directory.Exists(modelFolderPath))
                throw new DirectoryNotFoundException($"sherpa-onnx model folder not found: {modelFolderPath}");

            string tokens  = Path.Combine(modelFolderPath, "tokens.txt");
            if (!File.Exists(tokens))
                throw new FileNotFoundException("tokens.txt がモデルフォルダに見つかりません: " + modelFolderPath);

            string vadPath = ResolveVadModelPath(vadModelPath, modelFolderPath);
            if (vadPath == null)
                throw new FileNotFoundException(
                    "silero_vad.onnx が見つかりません。モデルフォルダか実行ファイル隣に配置してください。");

            var asrCfg = new OfflineRecognizerConfig();
            asrCfg.FeatConfig.SampleRate = SampleRate;
            asrCfg.FeatConfig.FeatureDim = 80;
            asrCfg.ModelConfig.Tokens     = tokens;
            asrCfg.ModelConfig.NumThreads = numThreads;
            asrCfg.ModelConfig.Provider   = "cpu";
            asrCfg.ModelConfig.Debug      = 0;
            asrCfg.DecodingMethod         = "greedy_search";

            // モデルアーキ自動判定
            string encoder = FindFirst(modelFolderPath, "encoder", "*.onnx");
            string decoder = FindFirst(modelFolderPath, "decoder", "*.onnx");
            string joiner  = FindFirst(modelFolderPath, "joiner",  "*.onnx");

            if (encoder != null && decoder != null && joiner != null)
            {
                // Transducer (Zipformer 等)
                asrCfg.ModelConfig.Transducer.Encoder = encoder;
                asrCfg.ModelConfig.Transducer.Decoder = decoder;
                asrCfg.ModelConfig.Transducer.Joiner  = joiner;
                asrCfg.ModelConfig.ModelType          = "transducer";
            }
            else
            {
                // NeMo CTC (Fast-Conformer 等): フォルダ直下の単一 *.onnx を使用
                string nemoModel = FindFirst(modelFolderPath, "model", "*.onnx")
                                   ?? Directory.EnumerateFiles(modelFolderPath, "*.onnx", SearchOption.TopDirectoryOnly)
                                              .OrderBy(p => p.Length).FirstOrDefault();
                if (nemoModel == null)
                    throw new FileNotFoundException(
                        "Transducer 3 ファイル (encoder/decoder/joiner) も NeMo *.onnx もモデルフォルダに見つかりません: " + modelFolderPath);

                asrCfg.ModelConfig.NeMoCtc.Model = nemoModel;
                asrCfg.ModelConfig.ModelType     = "nemo_ctc";
            }

            _recognizer = new OfflineRecognizer(asrCfg);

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
            if (_disposed || _vad == null || _recognizer == null || pcm == null || length <= 0)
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
                    {
                        int drop = _partialBuffer.Count - maxSamples;
                        _partialBuffer.RemoveRange(0, drop);
                    }
                }
                else
                {
                    // 無音区間では バッファはクリアするが、直近の partial テキストは保持して
                    // 確定セグメントが Pop されるまで UI で表示を継続させる。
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
                    // 次の partial decode が出るまでのギャップで「確定したばかりのテキスト」を
                    // overlay に表示し続けられるよう _lastPartialText を更新する。
                    _lastPartialText = finalizedSegment;
                }

                if (speaking && _partialBuffer.Count >= SampleRate / 4)
                {
                    if (!_partialClock.IsRunning || _partialClock.ElapsedMilliseconds >= PartialDecodeIntervalMs)
                    {
                        float[] snapshot = _partialBuffer.ToArray();
                        string text = DecodeSegment(snapshot);
                        if (!string.IsNullOrWhiteSpace(text))
                        {
                            _lastPartialText = text;
                        }
                        _partialClock.Restart();
                    }
                }

                // 確定が出ていない限り、直近の partial を返し続ける (無音中でも表示を保持)
                if (finalizedSegment.Length == 0)
                {
                    partialText = _lastPartialText;
                }

                return finalizedSegment.Length > 0;
            }
        }

        public string Finalize()
        {
            if (_disposed || _vad == null || _recognizer == null) return string.Empty;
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

                if (sb.Length == 0 && _partialBuffer.Count > SampleRate / 4)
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
                try { _recognizer?.Dispose(); } catch { }
                _vad = null;
                _recognizer = null;
            }
        }

        private string DecodeSegment(float[] samples)
        {
            if (samples == null || samples.Length == 0) return string.Empty;
            using (var stream = _recognizer.CreateStream())
            {
                stream.AcceptWaveform(SampleRate, samples);
                _recognizer.Decode(stream);
                var r = stream.Result;
                return (r?.Text ?? string.Empty).Trim();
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

        private static string FindFirst(string folder, string namePart, string pattern)
        {
            return Directory.EnumerateFiles(folder, pattern, SearchOption.TopDirectoryOnly)
                .Where(p => Path.GetFileName(p).IndexOf(namePart, StringComparison.OrdinalIgnoreCase) >= 0)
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
