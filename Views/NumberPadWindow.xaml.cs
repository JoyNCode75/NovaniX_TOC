using System;
using System.Windows;
using System.Windows.Controls;

namespace NovaniX_TOC.Views
{
    public partial class NumberPadWindow : Window
    {
        public string EnteredValue { get; private set; } = string.Empty;

        public NumberPadWindow(string initialValue = "", string title = "Numeric Keypad")
        {
            InitializeComponent();
            Title = title;
            EnteredValue = initialValue ?? string.Empty;
            PreviewTextBlock.Text = string.IsNullOrEmpty(EnteredValue) ? "0" : EnteredValue;
        }

        private void OnDigitClick(object sender, RoutedEventArgs e)
        {
            if (!(sender is Button btn) || btn.Content == null)
                return;

            string token = btn.Content.ToString();
            if (token == "." && EnteredValue.Contains("."))
                return;

            EnteredValue += token;
            PreviewTextBlock.Text = EnteredValue;
        }

        private void OnBackspaceClick(object sender, RoutedEventArgs e)
        {
            if (EnteredValue.Length > 0)
            {
                EnteredValue = EnteredValue.Substring(0, EnteredValue.Length - 1);
                PreviewTextBlock.Text = string.IsNullOrEmpty(EnteredValue) ? "0" : EnteredValue;
            }
        }

        private void OnClearClick(object sender, RoutedEventArgs e)
        {
            EnteredValue = string.Empty;
            PreviewTextBlock.Text = "0";
        }

        private void OnCancelClick(object sender, RoutedEventArgs e)
        {
            DialogResult = false;
            Close();
        }

        private void OnOkClick(object sender, RoutedEventArgs e)
        {
            DialogResult = true;
            Close();
        }
    }
}