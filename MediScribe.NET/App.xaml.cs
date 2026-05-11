using System;
using System.Collections.Generic;
using System.Configuration;
using System.Data;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows;

namespace MediScribe.NET
{
    /// <summary>
    /// App.xaml の相互作用ロジック
    /// </summary>
    public partial class App : Application
    {
        private static readonly string _crashLogPath = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "MediScribe.NET",
            "crash.log");
        
        protected override void OnStartup(StartupEventArgs e)
        {
            base.OnStartup(e);
            
            // ログディレクトリ作成
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(_crashLogPath));
            }
            catch { }
            
            // 起動時に環境情報をログ
            LogStartupInfo();
            
            // グローバル例外ハンドラーを設定
            AppDomain.CurrentDomain.UnhandledException += CurrentDomain_UnhandledException;
            DispatcherUnhandledException += App_DispatcherUnhandledException;
            TaskScheduler.UnobservedTaskException += TaskScheduler_UnobservedTaskException;
            
            // ネイティブ例外ハンドラー (SEH) - DEBUG でのクラッシュ検出用
#if DEBUG
            AppDomain.CurrentDomain.ProcessExit += (s, args) =>
            {
                LogMessage("ProcessExit イベント発生");
            };
#endif
        }
        
        private void LogStartupInfo()
        {
#if DEBUG
            try
            {
                var version = System.Reflection.Assembly.GetExecutingAssembly().GetName().Version;
                string info = $"\n{'='}\n";
                info += $"=== MediScribe.NET 起動 {DateTime.Now:yyyy-MM-dd HH:mm:ss} ===\n";
                info += $"Version: {version}\n";
                info += $"OS: {Environment.OSVersion}\n";
                info += $"64-bit OS: {Environment.Is64BitOperatingSystem}\n";
                info += $"64-bit Process: {Environment.Is64BitProcess}\n";
                info += $"CLR Version: {Environment.Version}\n";
                info += $"Process Architecture: {RuntimeInformation.ProcessArchitecture}\n";
                info += $"Machine Name: {Environment.MachineName}\n";
                info += $"Processors: {Environment.ProcessorCount}\n";
                info += "Configuration: DEBUG\n";
                info += $"{'='}\n";
                
                File.AppendAllText(_crashLogPath, info);
            }
            catch { }
#endif
        }
        
        /// <summary>
        /// 外部から呼び出し可能なログ出力メソッド (DEBUG ビルドのみ)
        /// </summary>
        [System.Diagnostics.Conditional("DEBUG")]
        public static void LogMessage(string message)
        {
            try
            {
                string entry = $"[{DateTime.Now:HH:mm:ss.fff}] {message}\r\n";
                File.AppendAllText(_crashLogPath, entry);
            }
            catch { }
        }

        private void CurrentDomain_UnhandledException(object sender, UnhandledExceptionEventArgs e)
        {
            var ex = e.ExceptionObject as Exception;
            LogCrash("AppDomain.UnhandledException", ex);
        }

        private void App_DispatcherUnhandledException(object sender, System.Windows.Threading.DispatcherUnhandledExceptionEventArgs e)
        {
            LogCrash("Dispatcher.UnhandledException", e.Exception);
            e.Handled = true; // アプリを続行させる場合は true
            MessageBox.Show($"エラーが発生しました:\n{e.Exception.Message}\n\n詳細はログファイルを確認してください。", 
                "MediScribe.NET エラー", MessageBoxButton.OK, MessageBoxImage.Error);
        }

        private void TaskScheduler_UnobservedTaskException(object sender, UnobservedTaskExceptionEventArgs e)
        {
            LogCrash("TaskScheduler.UnobservedTaskException", e.Exception);
            e.SetObserved();
        }

        private void LogCrash(string source, Exception ex)
        {
#if DEBUG
            try
            {
                string logEntry = $"\n!!! CRASH {DateTime.Now:yyyy-MM-dd HH:mm:ss} [{source}] !!!\n";
                if (ex != null)
                {
                    logEntry += $"Type: {ex.GetType().FullName}\n";
                    logEntry += $"Message: {ex.Message}\n";
                    
                    // 全ての InnerException をログ
                    var inner = ex.InnerException;
                    int depth = 1;
                    while (inner != null)
                    {
                        logEntry += $"InnerException[{depth}]: {inner.GetType().FullName} - {inner.Message}\n";
                        inner = inner.InnerException;
                        depth++;
                    }
                    
                    logEntry += $"StackTrace:\n{ex.StackTrace}\n";
                    
                    // AggregateException の場合は全ての内部例外をログ
                    if (ex is AggregateException aggEx)
                    {
                        logEntry += "=== AggregateException Details ===\n";
                        foreach (var innerEx in aggEx.Flatten().InnerExceptions)
                        {
                            logEntry += $"  - {innerEx.GetType().FullName}: {innerEx.Message}\n";
                        }
                    }
                }
                else
                {
                    logEntry += "Exception object was null\n";
                }
                logEntry += "=== END CRASH ===\n";
                
                File.AppendAllText(_crashLogPath, logEntry);
                
                // debug_log.txt にも出力
                string debugLogPath = Path.Combine(Path.GetDirectoryName(_crashLogPath), "debug_log.txt");
                File.AppendAllText(debugLogPath, $"\r\n[CRASH] {source}\r\n{logEntry}\r\n");
            }
            catch
            {
                // ログ書き込み失敗は無視
            }
#endif
        }
    }
}
