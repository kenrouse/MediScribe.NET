using System;
using System.Text.Json;
using Vosk;

namespace MediScribe.NET.Recognizers
{
    /// <summary>
    /// Vosk エンジン用 <see cref="ISpeechRecognizer"/> 実装。
    /// 既存の Vosk リアルタイムストリーミング動作をそのまま提供する。
    /// </summary>
    public sealed class VoskSpeechRecognizer : ISpeechRecognizer
    {
        private readonly object _lock = new object();
        private Model _model;
        private VoskRecognizer _recognizer;
        private string _lastPartialText = string.Empty;

        public string EngineId => "vosk";
        public bool IsLoaded => _model != null && _recognizer != null;

        /// <summary>
        /// Vosk モデルフォルダを指定してインスタンスを生成。
        /// </summary>
        public VoskSpeechRecognizer(string modelFolderPath, float sampleRate = 16000.0f)
        {
            if (string.IsNullOrWhiteSpace(modelFolderPath))
                throw new ArgumentException("modelFolderPath is required", nameof(modelFolderPath));

            Vosk.Vosk.SetLogLevel(0);
            _model = new Model(modelFolderPath);
            _recognizer = new VoskRecognizer(_model, sampleRate);
            _recognizer.SetMaxAlternatives(0);
            _recognizer.SetWords(true);
        }

        public bool AcceptWaveform(byte[] pcm, int length, out string finalizedSegment, out string partialText)
        {
            finalizedSegment = string.Empty;
            partialText = string.Empty;

            lock (_lock)
            {
                if (_recognizer == null) return false;

                if (_recognizer.AcceptWaveform(pcm, length))
                {
                    finalizedSegment = ExtractText(_recognizer.Result());
                    if (!string.IsNullOrEmpty(finalizedSegment))
                    {
                        // 次の partial が来るまで overlay 表示が途切れないように、
                        // 確定テキストを直前 partial として保持する。
                        _lastPartialText = finalizedSegment;
                        partialText = _lastPartialText;
                        return true;
                    }
                    // 空の確定結果 (無音区間検出) → partial は直前を維持
                    partialText = _lastPartialText;
                    return false;
                }

                string p = ExtractPartial(_recognizer.PartialResult());
                if (!string.IsNullOrEmpty(p))
                {
                    _lastPartialText = p;
                }
                // 空 partial でも直前を返し続けて UI 表示を維持
                partialText = _lastPartialText;
                return false;
            }
        }

        public string Finalize()
        {
            lock (_lock)
            {
                if (_recognizer == null) return string.Empty;
                var text = ExtractText(_recognizer.FinalResult());
                _lastPartialText = string.Empty;
                return text;
            }
        }

        public void Reset()
        {
            lock (_lock)
            {
                _lastPartialText = string.Empty;
                if (_recognizer != null)
                {
                    try { _recognizer.Dispose(); } catch { }
                }
                if (_model != null)
                {
                    _recognizer = new VoskRecognizer(_model, 16000.0f);
                    _recognizer.SetMaxAlternatives(0);
                    _recognizer.SetWords(true);
                }
            }
        }

        public void Dispose()
        {
            lock (_lock)
            {
                try { _recognizer?.Dispose(); } catch { }
                try { _model?.Dispose(); } catch { }
                _recognizer = null;
                _model = null;
            }
        }

        private static string ExtractText(string json)
        {
            try
            {
                if (string.IsNullOrEmpty(json)) return string.Empty;
                using (var doc = JsonDocument.Parse(json))
                {
                    if (doc.RootElement.TryGetProperty("text", out var t))
                    {
                        var s = t.GetString() ?? string.Empty;
                        return s.Replace(" ", "").Replace("　", "");
                    }
                }
            }
            catch { }
            return string.Empty;
        }

        private static string ExtractPartial(string json)
        {
            try
            {
                if (string.IsNullOrEmpty(json)) return string.Empty;
                using (var doc = JsonDocument.Parse(json))
                {
                    if (doc.RootElement.TryGetProperty("partial", out var p))
                        return p.GetString() ?? string.Empty;
                }
            }
            catch { }
            return string.Empty;
        }
    }
}
