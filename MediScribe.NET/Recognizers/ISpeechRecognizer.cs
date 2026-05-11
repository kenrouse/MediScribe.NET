using System;

namespace MediScribe.NET.Recognizers
{
    /// <summary>
    /// 音声認識エンジンの抽象化。
    /// 16kHz / 16bit / モノラルの PCM バイトストリームを受け付け、
    /// 確定セグメントと部分結果を返す共通インターフェース。
    /// 実装: <see cref="VoskSpeechRecognizer"/>, <see cref="SherpaOnnxSpeechRecognizer"/>
    /// </summary>
    public interface ISpeechRecognizer : IDisposable
    {
        /// <summary>エンジン識別子 ("vosk" / "sherpa-onnx" 等)。</summary>
        string EngineId { get; }

        /// <summary>モデルロード済みかどうか。</summary>
        bool IsLoaded { get; }

        /// <summary>
        /// PCM チャンクを投入する。
        /// </summary>
        /// <param name="pcm">PCM16 LE モノラル 16kHz バイト列。</param>
        /// <param name="length">有効バイト数。</param>
        /// <param name="finalizedSegment">この呼び出しで確定したセグメント（無ければ空文字）。</param>
        /// <param name="partialText">現在の部分結果（無ければ空文字）。</param>
        /// <returns>finalizedSegment が出力されたかどうか。</returns>
        bool AcceptWaveform(byte[] pcm, int length, out string finalizedSegment, out string partialText);

        /// <summary>
        /// 録音停止時に呼び出し、未確定の最終結果を取り出す。
        /// </summary>
        string Finalize();

        /// <summary>
        /// セッションをリセットして次の発話に備える。
        /// </summary>
        void Reset();
    }
}
