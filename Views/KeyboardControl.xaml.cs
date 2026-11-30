using System;
using System.Windows;
using System.Windows.Controls;

namespace NovaniX_TOC.Views
{
    public partial class KeyboardControl : UserControl
    {
        private bool _isUpperCase = true;

        public event EventHandler<string> KeyTextInserted;
        public event EventHandler DoneClicked;

        public TextBox TargetTextBox { get; set; }

        public KeyboardControl()
        {
            InitializeComponent();
            UpdateLetterCase();
        }

        private void OnCharKeyClick(object sender, RoutedEventArgs e)
        {
            if (!(sender is Button btn) || btn.Content == null)
                return;

            string text = btn.Content.ToString();
            InsertText(text);
        }

        private void OnSpaceClick(object sender, RoutedEventArgs e)
        {
            InsertText(" ");
        }

        private void OnShiftClick(object sender, RoutedEventArgs e)
        {
            _isUpperCase = !_isUpperCase;
            UpdateLetterCase();
        }

        private void OnBackspaceClick(object sender, RoutedEventArgs e)
        {
            if (TargetTextBox == null)
                return;

            string current = TargetTextBox.Text ?? string.Empty;
            int caret = TargetTextBox.CaretIndex;

            if (TargetTextBox.SelectionLength > 0)
            {
                int start = TargetTextBox.SelectionStart;
                TargetTextBox.Text = current.Remove(start, TargetTextBox.SelectionLength);
                TargetTextBox.CaretIndex = start;
            }
            else if (caret > 0 && current.Length > 0)
            {
                TargetTextBox.Text = current.Remove(caret - 1, 1);
                TargetTextBox.CaretIndex = caret - 1;
            }
        }

        private void OnClearClick(object sender, RoutedEventArgs e)
        {
            if (TargetTextBox == null)
                return;

            TargetTextBox.Clear();
            TargetTextBox.CaretIndex = 0;
        }

        private void OnDoneClick(object sender, RoutedEventArgs e)
        {
            DoneClicked?.Invoke(this, EventArgs.Empty);
        }

        private void InsertText(string value)
        {
            if (string.IsNullOrEmpty(value))
                return;

            KeyTextInserted?.Invoke(this, value);

            if (TargetTextBox == null)
                return;

            string current = TargetTextBox.Text ?? string.Empty;
            int start = TargetTextBox.SelectionStart;
            int length = TargetTextBox.SelectionLength;

            if (length > 0)
            {
                current = current.Remove(start, length);
            }
            else
            {
                start = Math.Max(0, Math.Min(TargetTextBox.CaretIndex, current.Length));
            }

            TargetTextBox.Text = current.Insert(start, value);
            TargetTextBox.CaretIndex = start + value.Length;
        }

        private void UpdateLetterCase()
        {
            Button[] letters =
            {
                BtnQ, BtnW, BtnE, BtnR, BtnT, BtnY, BtnU, BtnI, BtnO, BtnP,
                BtnA, BtnS, BtnD, BtnF, BtnG, BtnH, BtnJ, BtnK, BtnL,
                BtnZ, BtnX, BtnC, BtnV, BtnB, BtnN, BtnM
            };

            foreach (Button btn in letters)
            {
                if (btn == null || btn.Content == null)
                    continue;

                string ch = btn.Content.ToString();
                btn.Content = _isUpperCase ? ch.ToUpperInvariant() : ch.ToLowerInvariant();
            }
        }
    }
}