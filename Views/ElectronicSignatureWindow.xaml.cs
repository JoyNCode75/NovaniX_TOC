using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Navigation;
using System.Windows.Shapes;
using NovaniX_TOC.Security;

namespace NovaniX_TOC.Views
{
    public partial class ElectronicSignatureWindow : Window
    {
        public string EnteredUserId { get; private set; } = string.Empty;
        public string EnteredPassword { get; private set; } = string.Empty;
        public string EnteredReason { get; private set; } = string.Empty;

        public ElectronicSignatureWindow(string actionTitle, UserRole requiredRole, string defaultUserId = "")
        {
            InitializeComponent();
            TxtActionSummary.Text = $"Action: {actionTitle}  |  Required Role: {requiredRole}";
            TxtUserId.Text = defaultUserId;
        }

        private void OnTouchTextClick(object sender, MouseButtonEventArgs e)
        {
            if (!(sender is TextBox tb)) return;

            if (TouchInputHost.TryShowKeyboard(this, tb.Text, out string updated))
            {
                tb.Text = updated;
            }
        }

        private void OnConfirmClick(object sender, RoutedEventArgs e)
        {
            if (string.IsNullOrWhiteSpace(TxtUserId.Text) ||
                string.IsNullOrEmpty(PwdPassword.Password) ||
                string.IsNullOrWhiteSpace(TxtReason.Text))
            {
                MessageBox.Show("User ID, Password, Sign Reason을 모두 입력해 주세요.",
                    "Electronic Signature", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            EnteredUserId = TxtUserId.Text.Trim();
            EnteredPassword = PwdPassword.Password;
            EnteredReason = TxtReason.Text.Trim();

            DialogResult = true;
            Close();
        }

        private void OnCancelClick(object sender, RoutedEventArgs e)
        {
            DialogResult = false;
            Close();
        }
    }
}