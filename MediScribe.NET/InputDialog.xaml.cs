using System.Windows;

namespace MediScribe.NET
{
    /// <summary>
    /// シンプルな入力ダイアログ
    /// </summary>
    public partial class InputDialog : Window
    {
        public string InputValue { get; private set; }
        
        public InputDialog(string prompt, string title = "入力", string defaultValue = "")
        {
            InitializeComponent();
            Title = title;
            PromptText.Text = prompt;
            InputTextBox.Text = defaultValue;
            InputTextBox.SelectAll();
            InputTextBox.Focus();
        }
        
        private void OkButton_Click(object sender, RoutedEventArgs e)
        {
            InputValue = InputTextBox.Text;
            DialogResult = true;
            Close();
        }
        
        private void CancelButton_Click(object sender, RoutedEventArgs e)
        {
            DialogResult = false;
            Close();
        }
        
        /// <summary>
        /// 入力ダイアログを表示
        /// </summary>
        public static string Show(string prompt, string title = "入力", string defaultValue = "", Window owner = null)
        {
            var dialog = new InputDialog(prompt, title, defaultValue);
            if (owner != null)
            {
                dialog.Owner = owner;
            }
            
            if (dialog.ShowDialog() == true)
            {
                return dialog.InputValue;
            }
            return null;
        }
    }
}
