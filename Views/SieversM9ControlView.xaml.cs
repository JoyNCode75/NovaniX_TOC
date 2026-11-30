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
using NovaniX_TOC.ViewModels;
using System.Globalization;


namespace NovaniX_TOC.Views
{
    public partial class SieversM9ControlView : UserControl
    {
        private bool _isRecipesInitialized;

        public SieversM9ControlView()
        {
            InitializeComponent();
            Loaded += OnLoaded;
            Unloaded += OnUnloaded;
            DataContextChanged += OnDataContextChanged;
        }

        private async void OnLoaded(object sender, RoutedEventArgs e)
        {
            if (_isRecipesInitialized)
                return;

            if (DataContext is SieversM9ViewModel vm)
            {
                _isRecipesInitialized = true;
                if (vm.Recipes.Count == 0)
                {
                    await vm.InitializeRecipesAsync();
                }
                await vm.RefreshAuditTrailAsync();
            }
        }

        private void OnDataContextChanged(object sender, DependencyPropertyChangedEventArgs e)
        {
            if (e.OldValue is IDisposable oldDisposable && !ReferenceEquals(e.OldValue, e.NewValue))
            {
                oldDisposable.Dispose();
            }

            _isRecipesInitialized = false;
        }

        private void OnUnloaded(object sender, RoutedEventArgs e)
        {
            Loaded -= OnLoaded;
            Unloaded -= OnUnloaded;
            DataContextChanged -= OnDataContextChanged;
        }

        private void OnIpInputClick(object sender, MouseButtonEventArgs e)
        {
            var owner = Window.GetWindow(this);
            string current = (DataContext as SieversM9ViewModel)?.IpAddress ?? TxtIpAddress.Text;

            if (TouchInputHost.TryShowKeyboard(owner, current, out string updatedIp))
            {
                string trimmed = (updatedIp ?? string.Empty).Trim();
                TxtIpAddress.Text = trimmed;
                if (DataContext is SieversM9ViewModel vm)
                {
                    vm.IpAddress = trimmed;
                }
            }
        }

        private void OnPortInputClick(object sender, MouseButtonEventArgs e)
        {
            var owner = Window.GetWindow(this);
            string current = (DataContext as SieversM9ViewModel)?.Port.ToString(CultureInfo.InvariantCulture) ?? TxtPort.Text;

            if (TouchInputHost.TryShowNumberPad(owner, current, 1, 65535, out string updatedPort))
            {
                if (double.TryParse(updatedPort, NumberStyles.Any, CultureInfo.InvariantCulture, out double parsed))
                {
                    int port = Math.Max(1, Math.Min(65535, Convert.ToInt32(Math.Round(parsed))));
                    TxtPort.Text = port.ToString(CultureInfo.InvariantCulture);
                    if (DataContext is SieversM9ViewModel vm)
                    {
                        vm.Port = port;
                    }
                }
            }
        }

        private void OnBatchLotInputClick(object sender, MouseButtonEventArgs e)
        {
            var owner = Window.GetWindow(this);
            string current = (DataContext as SieversM9ViewModel)?.BatchLotNo ?? TxtBatchLotNo.Text;

            if (TouchInputHost.TryShowKeyboard(owner, current, out string updatedLot))
            {
                string trimmed = (updatedLot ?? string.Empty).Trim();
                TxtBatchLotNo.Text = trimmed;
                if (DataContext is SieversM9ViewModel vm)
                {
                    vm.BatchLotNo = trimmed;
                }
            }
        }
    }
}