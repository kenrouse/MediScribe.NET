using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using Microsoft.Win32;

namespace MediScribe.NET
{
    /// <summary>
    /// モデル一覧表示用のビューモデル
    /// </summary>
    public class ModelListItem
    {
        public string DisplayName { get; set; }
        public string FileName { get; set; }
        public string SizeText { get; set; }
        public bool CanDelete { get; set; }
        public bool IsCustom { get; set; }
        public string FilePath { get; set; }
    }
    
    /// <summary>
    /// 設定ウィンドウ
    /// </summary>
    public partial class SettingsWindow : Window
    {
        /// <summary>
        /// 設定が変更されたかどうか
        /// </summary>
        public bool SettingsChanged { get; private set; }
        
        /// <summary>
        /// モデルリストが変更されたかどうか
        /// </summary>
        public bool ModelListChanged { get; private set; }
        
        private ObservableCollection<ModelListItem> _modelItems;
        private string _modelStorageRoot;
        
        public SettingsWindow()
        {
            InitializeComponent();
            _modelStorageRoot = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "MediScribe.NET", "Models");
            LoadSettings();
            LoadModelList();
        }
        
        /// <summary>
        /// 現在の設定をUIに反映
        /// </summary>
        private void LoadSettings()
        {
            var settings = AppSettings.Instance;
            
            // ログ自動スクロール
            LogAutoScrollCheckBox.IsChecked = settings.LogAutoScrollEnabled;
            
            // ホットキー
            foreach (ComboBoxItem item in HotkeyComboBox.Items)
            {
                if (item.Tag?.ToString() == settings.HotkeyType)
                {
                    HotkeyComboBox.SelectedItem = item;
                    break;
                }
            }
            
            // デフォルト選択がない場合
            if (HotkeyComboBox.SelectedItem == null && HotkeyComboBox.Items.Count > 0)
            {
                HotkeyComboBox.SelectedIndex = 1; // Pause をデフォルト
            }
            
            // ランタイム
            foreach (ComboBoxItem item in RuntimeComboBox.Items)
            {
                if (item.Tag?.ToString() == settings.PreferredRuntime)
                {
                    RuntimeComboBox.SelectedItem = item;
                    break;
                }
            }
            
            // デフォルト選択がない場合
            if (RuntimeComboBox.SelectedItem == null && RuntimeComboBox.Items.Count > 0)
            {
                RuntimeComboBox.SelectedIndex = 0; // auto をデフォルト
            }
        }
        
        /// <summary>
        /// モデル一覧を読み込む
        /// </summary>
        private void LoadModelList()
        {
            _modelItems = new ObservableCollection<ModelListItem>();
            
            // 標準モデル
            foreach (var model in AppSettings.StandardModels)
            {
                string filePath = Path.Combine(_modelStorageRoot, model.FileName);
                string sizeText = GetFileSizeText(filePath);
                
                _modelItems.Add(new ModelListItem
                {
                    DisplayName = model.DisplayName,
                    FileName = model.FileName,
                    SizeText = sizeText,
                    CanDelete = false,
                    IsCustom = false,
                    FilePath = filePath
                });
            }
            
            // カスタムモデル
            foreach (var customModel in AppSettings.Instance.CustomModels)
            {
                string filePath = customModel.Source == "file" 
                    ? customModel.FilePath 
                    : Path.Combine(_modelStorageRoot, customModel.FileName);
                string sizeText = GetFileSizeText(filePath);
                
                _modelItems.Add(new ModelListItem
                {
                    DisplayName = customModel.DisplayName + " (カスタム)",
                    FileName = customModel.FileName,
                    SizeText = sizeText,
                    CanDelete = true,
                    IsCustom = true,
                    FilePath = filePath
                });
            }
            
            ModelListBox.ItemsSource = _modelItems;
        }
        
        /// <summary>
        /// ファイルサイズをテキストで取得
        /// </summary>
        private string GetFileSizeText(string filePath)
        {
            try
            {
                if (File.Exists(filePath))
                {
                    var fileInfo = new FileInfo(filePath);
                    long bytes = fileInfo.Length;
                    if (bytes >= 1024 * 1024 * 1024)
                        return $"{bytes / (1024.0 * 1024 * 1024):F1} GB";
                    if (bytes >= 1024 * 1024)
                        return $"{bytes / (1024.0 * 1024):F0} MB";
                    if (bytes >= 1024)
                        return $"{bytes / 1024.0:F0} KB";
                    return $"{bytes} B";
                }
            }
            catch { }
            return "未ダウンロード";
        }
        
        /// <summary>
        /// 設定を保存
        /// </summary>
        private void SaveSettings()
        {
            var settings = AppSettings.Instance;
            
            bool logAutoScrollChanged = settings.LogAutoScrollEnabled != (LogAutoScrollCheckBox.IsChecked ?? true);
            string oldHotkey = settings.HotkeyType;
            
            settings.LogAutoScrollEnabled = LogAutoScrollCheckBox.IsChecked ?? true;
            
            var selectedItem = HotkeyComboBox.SelectedItem as ComboBoxItem;
            if (selectedItem != null)
            {
                settings.HotkeyType = selectedItem.Tag?.ToString() ?? "Pause";
            }
            
            bool hotkeyChanged = oldHotkey != settings.HotkeyType;
            
            // ランタイム
            string oldRuntime = settings.PreferredRuntime;
            var runtimeItem = RuntimeComboBox.SelectedItem as ComboBoxItem;
            if (runtimeItem != null)
            {
                settings.PreferredRuntime = runtimeItem.Tag?.ToString() ?? "auto";
            }
            bool runtimeChanged = oldRuntime != settings.PreferredRuntime;
            
            settings.Save();
            
            // ランタイム変更時は再起動を促す
            if (runtimeChanged)
            {
                MessageBox.Show(
                    "ランタイム設定の変更は、アプリケーションを再起動すると反映されます。",
                    "ランタイム設定変更",
                    MessageBoxButton.OK,
                    MessageBoxImage.Information);
            }
            
            SettingsChanged = logAutoScrollChanged || hotkeyChanged || runtimeChanged || ModelListChanged;
        }
        
        private void OkButton_Click(object sender, RoutedEventArgs e)
        {
            SaveSettings();
            DialogResult = true;
            Close();
        }
        
        private void CancelButton_Click(object sender, RoutedEventArgs e)
        {
            DialogResult = false;
            Close();
        }
        
        /// <summary>
        /// ファイルからモデルを追加
        /// </summary>
        private void AddModelFromFileButton_Click(object sender, RoutedEventArgs e)
        {
            var dialog = new OpenFileDialog
            {
                Title = "Whisper モデルファイルを選択",
                Filter = "GGML モデル (*.bin)|*.bin|すべてのファイル (*.*)|*.*",
                CheckFileExists = true
            };
            
            if (dialog.ShowDialog() == true)
            {
                string filePath = dialog.FileName;
                string fileName = Path.GetFileName(filePath);
                
                // 表示名を入力
                string displayName = InputDialog.Show(
                    "モデルの表示名を入力してください:",
                    "モデル追加",
                    Path.GetFileNameWithoutExtension(fileName),
                    this);
                
                if (string.IsNullOrWhiteSpace(displayName))
                {
                    displayName = Path.GetFileNameWithoutExtension(fileName);
                }
                
                // カスタムモデルとして追加
                var customModel = new CustomModelInfo
                {
                    DisplayName = displayName,
                    FileName = fileName,
                    Source = "file",
                    FilePath = filePath
                };
                
                AppSettings.Instance.CustomModels.Add(customModel);
                AppSettings.Instance.Save();
                
                ModelListChanged = true;
                LoadModelList();
                
                MessageBox.Show($"モデル '{displayName}' を追加しました。", "モデル追加", 
                    MessageBoxButton.OK, MessageBoxImage.Information);
            }
        }
        
        /// <summary>
        /// URLからモデルを追加
        /// </summary>
        private void AddModelFromUrlButton_Click(object sender, RoutedEventArgs e)
        {
            // URL入力ダイアログ
            string url = InputDialog.Show(
                "モデルのダウンロード URL を入力してください:\n\n例: https://huggingface.co/.../model.bin",
                "URLからモデル追加",
                "",
                this);
            
            if (string.IsNullOrWhiteSpace(url))
            {
                return;
            }
            
            // URLからファイル名を推測
            string suggestedFileName;
            try
            {
                var uri = new Uri(url);
                suggestedFileName = Path.GetFileName(uri.LocalPath);
                if (string.IsNullOrEmpty(suggestedFileName) || !suggestedFileName.Contains("."))
                {
                    suggestedFileName = "custom-model.bin";
                }
            }
            catch
            {
                suggestedFileName = "custom-model.bin";
            }
            
            // ファイル名を入力
            string fileName = InputDialog.Show(
                "保存するファイル名を入力してください:",
                "ファイル名",
                suggestedFileName,
                this);
            
            if (string.IsNullOrWhiteSpace(fileName))
            {
                return;
            }
            
            // 表示名を入力
            string displayName = InputDialog.Show(
                "モデルの表示名を入力してください:",
                "モデル追加",
                Path.GetFileNameWithoutExtension(fileName),
                this);
            
            if (string.IsNullOrWhiteSpace(displayName))
            {
                displayName = Path.GetFileNameWithoutExtension(fileName);
            }
            
            // カスタムモデルとして追加
            var customModel = new CustomModelInfo
            {
                DisplayName = displayName,
                FileName = fileName,
                Source = "url",
                Url = url
            };
            
            AppSettings.Instance.CustomModels.Add(customModel);
            AppSettings.Instance.Save();
            
            ModelListChanged = true;
            LoadModelList();
            
            MessageBox.Show($"モデル '{displayName}' を追加しました。\n初回選択時に自動ダウンロードされます。", 
                "モデル追加", MessageBoxButton.OK, MessageBoxImage.Information);
        }
        
        /// <summary>
        /// モデルを削除
        /// </summary>
        private void DeleteModelButton_Click(object sender, RoutedEventArgs e)
        {
            var button = sender as Button;
            var modelItem = button?.Tag as ModelListItem;
            
            if (modelItem == null || !modelItem.CanDelete)
            {
                return;
            }
            
            var result = MessageBox.Show(
                $"モデル '{modelItem.DisplayName}' を削除しますか?\n\n※ モデルファイル自体は削除されません。",
                "モデル削除確認",
                MessageBoxButton.YesNo,
                MessageBoxImage.Question);
            
            if (result == MessageBoxResult.Yes)
            {
                // カスタムモデルリストから削除
                var settings = AppSettings.Instance;
                settings.CustomModels.RemoveAll(m => m.FileName == modelItem.FileName);
                settings.Save();
                
                ModelListChanged = true;
                LoadModelList();
            }
        }
        
        /// <summary>
        /// モデルフォルダを開く
        /// </summary>
        private void OpenModelFolderButton_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                if (!Directory.Exists(_modelStorageRoot))
                {
                    Directory.CreateDirectory(_modelStorageRoot);
                }
                Process.Start("explorer.exe", _modelStorageRoot);
            }
            catch (Exception ex)
            {
                MessageBox.Show($"フォルダを開けませんでした: {ex.Message}", "エラー",
                    MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }
    }
}
