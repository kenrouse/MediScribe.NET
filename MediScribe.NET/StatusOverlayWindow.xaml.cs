using System;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;

namespace MediScribe.NET
{
    /// <summary>
    /// 音声入力・推論中にデスクトップに表示するオーバーレイ通知ウィンドウ。
    /// フォーカスを奪わず、常に最前面に表示される。
    /// </summary>
    public partial class StatusOverlayWindow : Window
    {
        // ステータス種別
        public enum StatusType
        {
            Recording,      // 音声入力中
            Transcribing,   // 推論中
            Idle            // 待機
        }

        private static readonly SolidColorBrush RecordingColor = new SolidColorBrush(Color.FromRgb(0x4C, 0xAF, 0x50)); // 緑
        private static readonly SolidColorBrush TranscribingColor = new SolidColorBrush(Color.FromRgb(0x21, 0x96, 0xF3)); // 青
        private static readonly SolidColorBrush IdleColor = new SolidColorBrush(Color.FromRgb(0x9E, 0x9E, 0x9E)); // グレー

        public StatusOverlayWindow()
        {
            InitializeComponent();
            PositionAndSizeWindow();
        }

        /// <summary>
        /// ウィンドウをデスクトップの1/4サイズにして中央に配置
        /// </summary>
        private void PositionAndSizeWindow()
        {
            var workArea = SystemParameters.WorkArea;
            
            // デスクトップの半分幅×縦 1/4×1.1 に設定
            Width = workArea.Width / 2;
            Height = workArea.Height / 4 * 1.1;
            
            // 画面中央に配置
            Left = workArea.Left + (workArea.Width - Width) / 2;
            Top = workArea.Top + (workArea.Height - Height) / 2;
        }

        /// <summary>
        /// ウィンドウがロードされた後、フォーカスを奪わないように設定
        /// </summary>
        protected override void OnSourceInitialized(EventArgs e)
        {
            base.OnSourceInitialized(e);
            SetWindowExNoActivate();
        }

        /// <summary>
        /// WS_EX_NOACTIVATE フラグを設定してフォーカスを奪わないようにする
        /// </summary>
        private void SetWindowExNoActivate()
        {
            var hwnd = new WindowInteropHelper(this).Handle;
            int exStyle = GetWindowLong(hwnd, GWL_EXSTYLE);
            SetWindowLong(hwnd, GWL_EXSTYLE, exStyle | WS_EX_NOACTIVATE | WS_EX_TOOLWINDOW);
        }

        /// <summary>
        /// ステータスを更新
        /// </summary>
        public void UpdateStatus(StatusType status, string detail = null)
        {
            Dispatcher.Invoke(() =>
            {
                switch (status)
                {
                    case StatusType.Recording:
                        StatusText.Text = "🎤 音声入力中...";
                        StatusIndicator.Fill = RecordingColor;
                        break;
                    case StatusType.Transcribing:
                        StatusText.Text = "⏳ 文字起こし中...";
                        StatusIndicator.Fill = TranscribingColor;
                        break;
                    case StatusType.Idle:
                        StatusText.Text = "待機中";
                        StatusIndicator.Fill = IdleColor;
                        break;
                }
                
                DetailText.Text = detail ?? string.Empty;
            });
        }

        /// <summary>
        /// 詳細テキストのみを更新
        /// </summary>
        public void UpdateDetail(string detail)
        {
            Dispatcher.Invoke(() =>
            {
                DetailText.Text = detail ?? string.Empty;
            });
        }

        /// <summary>
        /// フォーカスを奪わずに表示
        /// </summary>
        public void ShowWithoutFocus()
        {
            Dispatcher.Invoke(() =>
            {
                if (!IsVisible)
                {
                    Show();
                }
            });
        }

        /// <summary>
        /// 非表示にする
        /// </summary>
        public void HideOverlay()
        {
            Dispatcher.Invoke(() =>
            {
                if (IsVisible)
                {
                    Hide();
                }
            });
        }

        #region Win32 API

        private const int GWL_EXSTYLE = -20;
        private const int WS_EX_NOACTIVATE = 0x08000000;
        private const int WS_EX_TOOLWINDOW = 0x00000080;

        [DllImport("user32.dll")]
        private static extern int GetWindowLong(IntPtr hwnd, int index);

        [DllImport("user32.dll")]
        private static extern int SetWindowLong(IntPtr hwnd, int index, int newStyle);

        #endregion
    }
}
